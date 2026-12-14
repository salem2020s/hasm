using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Backup.Cutover;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.3 slice 7 (D-081, D-147, D-152, D-153): the pure cutover decisions and the INERT engine. Every default refuses; the gate is closed.</summary>
public sealed class CutoverChecksTests
{
    // ---- lost tail ----
    [Fact]
    public void An_empty_lost_tail_passes_and_any_event_refuses_until_the_non_accounting_table_is_reviewed()
    {
        Assert.Null(LostTail.Classify(10, 10, []).Refusal);
        var r = LostTail.Classify(10, 12, [new(11, 1234), new(12, 1234)]);
        Assert.Equal("accounting_events_after_restore_point", r.Refusal!.Code);
        Assert.Equal("1234:2", r.Inventory);
        Assert.Empty(LostTail.KnownNonAccountingTypes);                                                          // pinned: filled only after the Q7 accounting review
        Assert.Null(LostTail.Classify(10, 11, [new(11, 7)], new HashSet<short> { 7 }).Refusal);
    }

    [Fact]
    public void A_gap_a_short_tail_or_a_restored_head_beyond_live_fails_closed()
    {
        Assert.Equal("lost_tail_unreadable", LostTail.Classify(10, 12, [new(11, 1)]).Refusal!.Code);
        Assert.Equal("lost_tail_unreadable", LostTail.Classify(10, 12, [new(11, 1), new(13, 1)]).Refusal!.Code);
        Assert.Equal("restore_set_not_a_prefix", LostTail.Classify(12, 10, []).Refusal!.Code);
    }

    [Fact]
    public void The_copy_must_be_an_authentic_prefix_of_live()
    {
        var live = new Dictionary<long, string> { [1] = "a", [2] = "b", [3] = "c" };
        Assert.Null(LostTail.RequirePrefix(new Dictionary<long, string> { [1] = "a", [2] = "b" }, live));
        Assert.Equal("restore_set_not_a_prefix", LostTail.RequirePrefix(new Dictionary<long, string> { [2] = "X" }, live)!.Code);
        Assert.Equal("restore_set_not_a_prefix", LostTail.RequirePrefix(new Dictionary<long, string> { [9] = "z" }, live)!.Code);
    }

    // ---- numbering and fiscal ----
    private static NumberSeries S(string k, long c, params (long n, bool v)[] issued) => new(k, c, issued.ToDictionary(i => i.n, i => i.v));

    [Fact]
    public void Numbering_refuses_on_any_difference_including_a_void_and_a_series_only_in_live()
    {
        Assert.Null(NumberingComparison.Compare([S("inv|b1|2026", 3, (1, false), (2, true))], [S("inv|b1|2026", 3, (1, false), (2, true))]));
        Assert.NotNull(NumberingComparison.Compare([S("k", 3)], [S("k", 2)]));
        Assert.NotNull(NumberingComparison.Compare([S("k", 3, (1, true))], [S("k", 3, (1, false))]));      // voided in the lost tail would come back un-voided
        Assert.NotNull(NumberingComparison.Compare([S("k", 1), S("only-live", 1)], [S("k", 1)]));
        Assert.NotNull(NumberingComparison.Compare([S("k", 1)], [S("k", 1), S("only-copy", 1)]));
        Assert.Equal("numbers_issued_after_restore_point", NumberingComparison.Compare([S("k", 3)], [S("k", 2)])!.Code);
    }

    [Fact]
    public void Fiscal_state_refuses_on_any_difference()
    {
        var a = new FiscalFact("period", "p1", "Closed", 2);
        Assert.Null(FiscalComparison.Compare([a], [a]));
        Assert.Equal("fiscal_state_differs", FiscalComparison.Compare([a], [a with { State = "Open" }])!.Code);
        Assert.NotNull(FiscalComparison.Compare([a], [a with { Revision = 3 }]));
        Assert.NotNull(FiscalComparison.Compare([a], []));
    }

    // ---- acknowledgement and payload ----
    [Fact]
    public void The_acknowledgement_must_match_exactly_and_the_payload_hash_changes_with_every_fact()
    {
        var company = Guid.NewGuid(); const string run = "20260301T020000Z-00000001";
        Assert.Null(CutoverPayload.CheckAcknowledgement(company, run, company.ToString("D"), run, "replace live company data"));
        Assert.NotNull(CutoverPayload.CheckAcknowledgement(company, run, company.ToString("D"), run, "Replace live company data"));
        Assert.NotNull(CutoverPayload.CheckAcknowledgement(company, run, company.ToString("D"), run, "replace live company data "));
        Assert.NotNull(CutoverPayload.CheckAcknowledgement(company, run, Guid.NewGuid().ToString("D"), run, "replace live company data"));
        var f = new CutoverPayload.Facts(company, "m", run, "tag", 12, 5, "h5", "Verified", 9, "h9", "1:4", CutoverPayload.AcknowledgementHash(company.ToString("D"), run, CutoverPayload.AcknowledgementPhrase));
        var h = CutoverPayload.Hash(f);
        Assert.Equal(64, h.Length);
        Assert.Equal(h, CutoverPayload.Hash(f with { }));
        foreach (var changed in new[] { f with { ManifestSha256 = "x" }, f with { CopyMigrationLevel = 13 }, f with { RestoredHeadSeq = 6 }, f with { LiveHeadHash = "y" }, f with { LostTailInventory = "1:5" }, f with { AcknowledgementSha256 = "z" } })
            Assert.NotEqual(h, CutoverPayload.Hash(changed));
        Assert.Equal("unencrypted_set_refused", CutoverPayload.RequireEncrypted(false)!.Code);
        Assert.Null(CutoverPayload.RequireEncrypted(true));
    }

    // ---- scoped assignments (D-152) ----
    private static readonly Guid B1 = Guid.NewGuid(), B2 = Guid.NewGuid(), Cc1 = Guid.NewGuid(), CcChild = Guid.NewGuid(), CcMoved = Guid.NewGuid();

    [Fact]
    public void Inert_assignments_are_revoked_effective_ones_stay_and_an_unreadable_live_refuses()
    {
        var effective = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Branch, B1, 2, false);
        var staleEpoch = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Branch, B2, 1, false);
        var inactive = new ScopedAssignment(Guid.NewGuid(), ScopeKind.CostCenter, Cc1, 1, false);
        var missing = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Warehouse, Guid.NewGuid(), 1, false);
        var already = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Branch, B2, 1, true);
        var live = new[] { new ScopeEntity(ScopeKind.Branch, B1, 2, true), new ScopeEntity(ScopeKind.Branch, B2, 2, true), new ScopeEntity(ScopeKind.CostCenter, Cc1, 1, false) };
        var plan = ScopedAssignmentRevocation.Plan([effective, staleEpoch, inactive, missing, already], live);
        Assert.Null(plan.Refusal);
        Assert.Equivalent(new[] { staleEpoch.Id, inactive.Id, missing.Id }, plan.Revoke);
        Assert.DoesNotContain(effective.Id, plan.Revoke);
        Assert.DoesNotContain(already.Id, plan.Revoke);
        Assert.Equal("live_epoch_unreadable", ScopedAssignmentRevocation.Plan([effective], null).Refusal!.Code);
        Assert.Empty(ScopedAssignmentRevocation.Plan([], live).Revoke);
    }

    [Fact]
    public void No_revival_catches_an_assignment_that_is_effective_only_in_the_switched_database()
    {
        var a = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Branch, B1, 1, false);
        var live = new[] { new ScopeEntity(ScopeKind.Branch, B1, 2, true) };         // live bumped the epoch: inert
        var copy = new[] { new ScopeEntity(ScopeKind.Branch, B1, 1, true) };         // the copy still has the old epoch
        Assert.Equal("scoped_assignment_revived", ScopedAssignmentRevocation.NoRevival([a], live, copy)!.Code);
        Assert.Null(ScopedAssignmentRevocation.NoRevival([a with { Revoked = true }], live, copy));
        Assert.Null(ScopedAssignmentRevocation.NoRevival([a], copy, copy));
    }

    [Fact]
    public void A_cost_center_grant_that_would_cover_more_in_the_copy_than_in_live_is_refused()
    {
        var grant = new ScopedAssignment(Guid.NewGuid(), ScopeKind.CostCenter, Cc1, 1, false);
        var live = new[] { new ScopeEntity(ScopeKind.CostCenter, Cc1, 1, true), new ScopeEntity(ScopeKind.CostCenter, CcChild, 1, true, Cc1), new ScopeEntity(ScopeKind.CostCenter, CcMoved, 1, true) };
        var same = new[] { new ScopeEntity(ScopeKind.CostCenter, Cc1, 1, true), new ScopeEntity(ScopeKind.CostCenter, CcChild, 1, true, Cc1), new ScopeEntity(ScopeKind.CostCenter, CcMoved, 1, true) };
        var widened = new[] { new ScopeEntity(ScopeKind.CostCenter, Cc1, 1, true), new ScopeEntity(ScopeKind.CostCenter, CcChild, 1, true, Cc1), new ScopeEntity(ScopeKind.CostCenter, CcMoved, 1, true, CcChild) };
        Assert.Null(ScopedAssignmentRevocation.CostCenterWidening([grant], live, same));
        Assert.Equal("cost_center_scope_widened", ScopedAssignmentRevocation.CostCenterWidening([grant], live, widened)!.Code);
        var cyc = new[] { new ScopeEntity(ScopeKind.CostCenter, Cc1, 1, true, CcChild), new ScopeEntity(ScopeKind.CostCenter, CcChild, 1, true, Cc1) };
        Assert.Null(ScopedAssignmentRevocation.CostCenterWidening([grant], cyc, cyc));                         // a corrupt cycle terminates
    }

    // ---- gate, engine, resume ----
    private sealed class Fake : ICutoverOperations, ICutoverJournal
    {
        public List<string> Calls = [];
        public List<(CutoverStep, bool)> Journal = [];
        public string? Fail; public CutoverStep? FailSwitch;
        string? R(string name) { Calls.Add(name); return Fail == name ? "boom_" + name : null; }
        public Task<string?> ClaimApprovalAsync(CancellationToken ct) => Task.FromResult(R("claim"));
        public Task<string?> BlockCompanyAsync(CancellationToken ct) => Task.FromResult(R("block"));
        public Task<string?> VerifyLiveChainAsync(CancellationToken ct) => Task.FromResult(R("chain"));
        public Task<string?> SafetyBackupAsync(CancellationToken ct) => Task.FromResult(R("backup"));
        public Task<string?> QuiescedChecksAsync(CancellationToken ct) => Task.FromResult(R("checks"));
        public Task<string?> RevokeInertAssignmentsAsync(CancellationToken ct) => Task.FromResult(R("revoke"));
        public Task<string?> SwitchAsync(CutoverStep step, CancellationToken ct) { Calls.Add("switch:" + step); return Task.FromResult<string?>(FailSwitch == step ? "boom_switch" : null); }
        public Task<string?> GrantRuntimeAsync(CancellationToken ct) => Task.FromResult(R("grant"));
        public Task<string?> PostChecksAsync(CancellationToken ct) => Task.FromResult(R("post"));
        public Task<string?> StartEpochAsync(CancellationToken ct) => Task.FromResult(R("epoch"));
        public Task ReverseSwitchAsync(IReadOnlyList<CutoverStep> done, CancellationToken ct) { Calls.Add("reverse:" + done.Count); return Task.CompletedTask; }
        public Task UnblockAsync(CancellationToken ct) { Calls.Add("unblock"); return Task.CompletedTask; }
        public Task MarkReadyAsync(CancellationToken ct) { Calls.Add("ready"); return Task.CompletedTask; }
        public Task RecordAsync(CutoverStep step, bool done, CancellationToken ct) { Journal.Add((step, done)); return Task.CompletedTask; }
    }

    [Fact]
    public async Task With_the_gate_closed_the_engine_does_nothing_at_all()
    {
        Assert.False(RestoreSafeguards.CutoverAvailable);
        var f = new Fake();
        var ex = await Assert.ThrowsAsync<BackupException>(() => CutoverEngine.ExecuteAsync(f, f, null, default));
        Assert.Equal("restore_cutover_unavailable", ex.Code);
        Assert.Empty(f.Calls); Assert.Empty(f.Journal);
        Assert.Equal("restore_cutover_unavailable", Assert.Throws<BackupException>(() => CutoverEngine.Resume(new(true, true, true, true, true), null)).Code);
    }

    [Fact]
    public async Task Through_the_test_seam_a_full_run_follows_the_documented_order_and_completes()
    {
        var f = new Fake();
        var r = await CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default);
        Assert.Equal(CutoverOutcome.Completed, r.Outcome);
        Assert.Equal(["claim", "block", "chain", "backup", "checks", "revoke", "switch:DbLiveToRetained", "switch:DbCopyToLive", "switch:RetainedGrantsRevoked", "switch:FolderLiveToRetained", "switch:FolderStagingToLive", "grant", "post", "epoch", "ready"], f.Calls);
        Assert.All(f.Journal.GroupBy(j => j.Item1), g => Assert.Equal([false, true], g.Select(x => x.Item2)));      // intent then done, for every step
    }

    [Theory]
    [InlineData("block"), InlineData("chain"), InlineData("backup"), InlineData("checks"), InlineData("revoke")]
    public async Task A_failure_before_the_switch_changes_nothing_live_unblocks_and_never_reaches_the_switch(string failing)
    {
        var f = new Fake { Fail = failing };
        var r = await CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default);
        Assert.Equal(CutoverOutcome.Refused, r.Outcome);
        Assert.Equal("boom_" + failing, r.Code);
        Assert.DoesNotContain(f.Calls, c => c.StartsWith("switch:"));
        Assert.Equal("unblock", f.Calls[^1]);
        Assert.Contains(CutoverStep.Claimed, r.Done);                                                              // the approval stays consumed
    }

    [Fact]
    public async Task A_failed_claim_does_not_unblock_a_company_it_never_blocked()
    {
        var f = new Fake { Fail = "claim" };
        var r = await CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default);
        Assert.Equal(CutoverOutcome.Refused, r.Outcome);
        Assert.Equal(["claim"], f.Calls);
    }

    [Theory]
    [InlineData("grant"), InlineData("post"), InlineData("epoch")]
    public async Task A_failure_after_the_switch_reverses_it_and_does_not_rotate_the_epoch(string failing)
    {
        var f = new Fake { Fail = failing };
        var r = await CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default);
        Assert.Equal(CutoverOutcome.Reversed, r.Outcome);
        Assert.Contains("reverse:5", f.Calls);
        Assert.Equal("unblock", f.Calls[^1]);
        Assert.DoesNotContain("ready", f.Calls);
        if (failing != "epoch") Assert.DoesNotContain("epoch", f.Calls);
    }

    [Fact]
    public async Task A_failed_switch_step_reverses_only_the_steps_already_done()
    {
        var f = new Fake { FailSwitch = CutoverStep.RetainedGrantsRevoked };
        var r = await CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default);
        Assert.Equal(CutoverOutcome.Reversed, r.Outcome);
        Assert.Contains("reverse:2", f.Calls);
    }

    [Fact]
    public void Resume_goes_back_until_the_renames_are_complete_and_forward_after()
    {
        Assert.Equal(ResumeDirection.Nothing, CutoverResume.Decide(new(false, false, false, false, false)));
        Assert.Equal(ResumeDirection.Back, CutoverResume.Decide(new(false, false, false, true, false)));         // connections off, nothing renamed
        Assert.Equal(ResumeDirection.Back, CutoverResume.Decide(new(false, true, false, true, false)));          // half a rename pair
        Assert.Equal(ResumeDirection.Forward, CutoverResume.Decide(new(true, true, false, true, false)));
        Assert.Equal(ResumeDirection.Forward, CutoverResume.Decide(new(true, true, true, false, true)));
        Assert.Equal(ResumeDirection.Back, CutoverEngine.Resume(new(false, true, false, true, false), CutoverTestSeam.ForTests()));
    }

    [Fact]
    public void Only_tests_create_the_cutover_seam_and_the_gate_constant_is_pinned_closed()
    {
        var src = Path.Combine(RepositoryRoot(), "src");
        var users = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && File.ReadAllText(f).Contains("CutoverTestSeam.ForTests", StringComparison.Ordinal)).ToList();
        Assert.Empty(users);
        Assert.False(RestoreSafeguards.CutoverAvailable);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".git")) && !File.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
