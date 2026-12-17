using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanySelection;
using Hasm.Infrastructure.Licensing.Gate;
using Hasm.Infrastructure.Licensing.State;
using Xunit;

namespace Hasm.Infrastructure.Tests;

// Q-L42 (L-5, D-595 option A, D-677): the company-selection contract, the idempotent audited store port (test double only: the system table is a migration request), and the licence write gate honouring the stored selection.
// Pure and inert: nothing is registered by a host.
public sealed class CompanySelectionTests
{
    private sealed class Facts(CompanySelectionFacts? value) : ICompanySelectionFacts
    {
        public CompanySelectionFacts? Value { get; set; } = value;
        public Task<CompanySelectionFacts?> ReadAsync(CancellationToken ct) => Task.FromResult(Value);
    }

    /// <summary>Test double of the port with the documented contract: optimistic revision, idempotency key + hash, audit in the same step.</summary>
    internal sealed class MemoryStore : ICompanySelectionStore
    {
        private StoredCompanySelection current = StoredCompanySelection.None;
        private readonly Dictionary<string, (string Hash, StoredCompanySelection Result)> keys = [];
        public List<CompanySelectionAudit> Audit { get; } = [];
        public int Writes { get; private set; }
        public Task<StoredCompanySelection> ReadAsync(CancellationToken ct) => Task.FromResult(current);
        public Task<StoreWriteResult> WriteAsync(CompanySelectionWrite w, Func<long, long, CompanySelectionAudit> audit, CancellationToken ct)
        {
            if (keys.TryGetValue(w.IdempotencyKey, out var seen)) return Task.FromResult(new StoreWriteResult(seen.Hash == w.RequestHash ? StoreWriteStatus.Replayed : StoreWriteStatus.KeyReused, seen.Result));
            if (w.ExpectedRevision != current.Revision) return Task.FromResult(new StoreWriteResult(StoreWriteStatus.RevisionConflict, current));
            var next = new StoredCompanySelection(current.Revision + 1, w.Companies, w.ActorUserId, w.AtUtc);
            Audit.Add(audit(current.Revision, next.Revision));
            keys[w.IdempotencyKey] = (w.RequestHash, next);
            current = next; Writes++;
            return Task.FromResult(new StoreWriteResult(StoreWriteStatus.Written, next));
        }
    }

    private static readonly Guid Admin = Guid.NewGuid();
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    private static (CompanySelectionService Svc, Facts Facts, MemoryStore Store, CompanySelectionSnapshotCache Cache) Make(bool licensed = true, int? max = 2, params Guid[] existing)
    {
        var facts = new Facts(new CompanySelectionFacts(licensed, max, existing.Length == 0 ? [A, B, C] : existing));
        var store = new MemoryStore(); var cache = new CompanySelectionSnapshotCache();
        return (new CompanySelectionService(facts, store, new Clock(), cache), facts, store, cache);
    }

    private static SetCompanySelectionRequest Req(IReadOnlyList<Guid>? ids = null, bool confirmed = true, string? key = "key-00000001", long? rev = 0) => new(ids ?? [A, B], confirmed, key, rev);

    // ---- read ----

    [Fact]
    public async Task Reading_over_the_limit_without_a_selection_requires_one_and_makes_nothing_writable_and_selects_nothing()
    {
        var (svc, _, store, cache) = Make();
        var r = await svc.GetAsync(default);
        Assert.True(r.Ok);
        Assert.Equal("selection_required", r.View!.State); Assert.True(r.View.SelectionRequired);
        Assert.Equal(2, r.View.Limit); Assert.Equal(3, r.View.Existing); Assert.Equal(0, r.View.Revision);
        Assert.All(r.View.Companies, c => Assert.False(c.Writable));
        Assert.Equal(0, store.Writes);                                   // no automatic selection, ever
        Assert.Empty(cache.Current!.Writable);
    }

    [Fact]
    public async Task Reading_reports_not_applicable_for_unlicensed_and_within_limit_for_a_licence_that_is_not_exceeded()
    {
        Assert.Equal("not_applicable", (await Make(licensed: false).Svc.GetAsync(default)).View!.State);          // Trial / read-only: decided by the licence policy
        var within = (await Make(true, 3).Svc.GetAsync(default)).View!;
        Assert.Equal("within_limit", within.State); Assert.False(within.SelectionRequired); Assert.All(within.Companies, c => Assert.True(c.Writable));
    }

    [Fact]
    public async Task An_unreadable_licence_state_or_registry_fails_closed_on_both_operations()
    {
        var (svc, facts, store, _) = Make();
        facts.Value = null;
        var g = await svc.GetAsync(default); Assert.Equal(WritableSelectionOutcome.Unavailable, g.Outcome); Assert.Equal("company_selection_unavailable", g.Code);
        var s = await svc.SetAsync(Admin, Req(), default); Assert.Equal(WritableSelectionOutcome.Unavailable, s.Outcome);
        Assert.Equal(0, store.Writes);
    }

    // ---- write ----

    [Fact]
    public async Task An_explicit_confirmed_selection_is_stored_sorted_audited_and_the_other_companies_stay_listed_but_read_only()
    {
        var (svc, _, store, cache) = Make();
        var r = await svc.SetAsync(Admin, Req([B, A]), default);
        Assert.True(r.Ok);
        Assert.Equal("selection_active", r.View!.State); Assert.Equal(1, r.View.Revision); Assert.Equal(Admin, r.View.SelectedBy); Assert.Equal(Now, r.View.SelectedAtUtc);
        Assert.Equal(new[] { A, B }.OrderBy(g => g), r.View.Companies.Where(c => c.Writable).Select(c => c.Id).OrderBy(g => g));
        Assert.False(r.View.Companies.Single(c => c.Id == C).Writable);
        Assert.Equal(3, r.View.Companies.Count);                          // nothing is hidden or removed
        var audit = Assert.Single(store.Audit);
        Assert.Equal("company_selection_set", audit.Action); Assert.Equal(Admin, audit.ActorUserId); Assert.Equal(0, audit.FromRevision); Assert.Equal(1, audit.ToRevision);
        Assert.Empty(audit.Before); Assert.Equal(2, audit.After.Count); Assert.Equal(2, audit.Limit); Assert.Equal(3, audit.Existing);
        Assert.Equal(1, cache.Current!.Revision);
    }

    [Fact]
    public async Task Confirmation_the_idempotency_key_and_the_revision_precondition_are_mandatory_and_nothing_is_stored_without_them()
    {
        var (svc, _, store, _) = Make();
        Assert.Equal(WritableSelectionOutcome.ConfirmationRequired, (await svc.SetAsync(Admin, Req(confirmed: false), default)).Outcome);
        Assert.Equal("selection_confirmation_required", (await svc.SetAsync(Admin, Req(confirmed: false), default)).Code);
        foreach (var bad in new[] { null, "", "short", "has space in it", new string('k', 65) })
            Assert.Equal("idempotency_key_invalid", (await svc.SetAsync(Admin, Req(key: bad), default)).Code);
        var pre = await svc.SetAsync(Admin, Req(rev: null), default); Assert.Equal(WritableSelectionOutcome.PreconditionRequired, pre.Outcome); Assert.Equal("precondition_required", pre.Code);
        Assert.Equal(WritableSelectionOutcome.PreconditionRequired, (await svc.SetAsync(Admin, Req(rev: -1), default)).Outcome);
        Assert.Equal(WritableSelectionOutcome.Forbidden, (await svc.SetAsync(Guid.Empty, Req(), default)).Outcome);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task An_invalid_selection_is_refused_with_the_existing_over_limit_code()
    {
        var (svc, _, store, _) = Make();
        foreach (var ids in new IReadOnlyList<Guid>[] { [], [A, B, C], [A, A], [A, Guid.NewGuid()] })
        {
            var r = await svc.SetAsync(Admin, Req(ids), default);
            Assert.Equal(WritableSelectionOutcome.SelectionInvalid, r.Outcome); Assert.Equal(OverLimitSelection.SelectionInvalid, r.Code);
        }
        Assert.Equal((await svc.SetAsync(Admin, new SetCompanySelectionRequest(null, true, "key-00000001", 0), default)).Code, "over_limit_selection_invalid");
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task A_selection_is_refused_when_none_is_required()
    {
        foreach (var (licensed, max) in new[] { (false, (int?)2), (true, (int?)3), (true, (int?)null) })
        {
            var (svc, _, store, _) = Make(licensed, max);
            var r = await svc.SetAsync(Admin, Req(), default);
            Assert.Equal(WritableSelectionOutcome.NotRequired, r.Outcome); Assert.Equal("company_selection_not_required", r.Code);
            Assert.Equal(0, store.Writes);
        }
    }

    [Fact]
    public async Task A_stale_revision_conflicts_and_the_same_key_replays_without_a_second_write_or_audit_while_a_changed_body_with_the_key_is_refused()
    {
        var (svc, _, store, _) = Make();
        Assert.True((await svc.SetAsync(Admin, Req([A, B], key: "key-00000001", rev: 0), default)).Ok);
        var replay = await svc.SetAsync(Admin, Req([B, A], key: "key-00000001", rev: 0), default);   // same set, any order, same key
        Assert.True(replay.Ok); Assert.Equal(1, replay.View!.Revision);
        Assert.Equal(1, store.Writes); Assert.Single(store.Audit);
        var reused = await svc.SetAsync(Admin, Req([A, C], key: "key-00000001", rev: 0), default);
        Assert.Equal(WritableSelectionOutcome.KeyReused, reused.Outcome); Assert.Equal("idempotency_key_reused", reused.Code);
        var stale = await svc.SetAsync(Admin, Req([A, C], key: "key-00000002", rev: 0), default);
        Assert.Equal(WritableSelectionOutcome.RevisionConflict, stale.Outcome); Assert.Equal("revision_conflict", stale.Code); Assert.Equal(1, stale.View!.Revision);
        var ok = await svc.SetAsync(Admin, Req([A, C], key: "key-00000002", rev: 1), default);
        Assert.True(ok.Ok); Assert.Equal(2, ok.View!.Revision);
        var second = store.Audit[1]; Assert.Equal(1, second.FromRevision); Assert.Equal(2, second.Before.Count);   // the before-set is audited
    }

    [Fact]
    public async Task A_stored_selection_that_lists_deleted_companies_or_exceeds_a_lowered_limit_is_cleaned_or_invalid_and_never_widened()
    {
        var (svc, facts, _, _) = Make(true, 2, A, B, C);
        await svc.SetAsync(Admin, Req([A, B]), default);
        facts.Value = new CompanySelectionFacts(true, 2, [A, C, Guid.NewGuid()]);                       // B was dropped, a new company appeared
        var v = (await svc.GetAsync(default)).View!;
        Assert.Equal("selection_active", v.State); Assert.Equal([A], v.Companies.Where(c => c.Writable).Select(c => c.Id));
        facts.Value = new CompanySelectionFacts(true, 1, [A, C]);                                       // lowered to 1 and B is gone: only A still counts, so the cleaned selection (A) fits
        var cleaned = (await svc.GetAsync(default)).View!;
        Assert.Equal("selection_active", cleaned.State); Assert.Equal([A], cleaned.Companies.Where(c => c.Writable).Select(c => c.Id));
        facts.Value = new CompanySelectionFacts(true, 1, [A, B, C]);                                    // the licence was lowered below the stored selection
        var w = (await svc.GetAsync(default)).View!;
        Assert.Equal("selection_invalid", w.State); Assert.True(w.SelectionRequired); Assert.All(w.Companies, c => Assert.False(c.Writable));
    }

    // ---- the licence write gate honours the stored selection ----

    private static IWriteScopeGate Gate(CompanySelectionSnapshotCache cache, Guid seated) =>
        new LicenceWriteScopeGate(() => (GateFixtures.Licensed(2, 1), new UsageSnapshot(3, 1, 1, 1, 0, true)), new CompanySelectionGateSource(cache, new GateFixtures.Selection([], [], [seated], [seated])));

    [Fact]
    public async Task The_gate_refuses_every_company_until_the_customer_selects_then_admits_only_the_selected_ones_and_never_refuses_reads()
    {
        var (svc, _, _, cache) = Make();
        var seated = Guid.NewGuid();
        await svc.GetAsync(default);
        var gate = Gate(cache, seated);
        Assert.Equal("company_not_writable_over_limit", gate.Admit(new(LicensedOperation.BusinessDataWrite, A, seated)).Code);   // nothing selected: nothing writable
        Assert.True(gate.Admit(new(LicensedOperation.Read, A, seated)).Allowed);
        Assert.True(gate.Admit(new(LicensedOperation.Export, C, seated)).Allowed);
        Assert.True(gate.Admit(new(LicensedOperation.Backup, C, seated)).Allowed);
        await svc.SetAsync(Admin, Req([A, B]), default);
        Assert.True(gate.Admit(new(LicensedOperation.BusinessDataWrite, A, seated)).Allowed);
        Assert.True(gate.Admit(new(LicensedOperation.CountedPosting, B, seated)).Allowed);
        Assert.Equal("company_not_writable_over_limit", gate.Admit(new(LicensedOperation.BusinessDataWrite, C, seated)).Code);
        Assert.True(gate.Admit(new(LicensedOperation.Report, C, seated)).Allowed);                // the other company stays reportable
    }

    [Fact]
    public void The_gate_fails_closed_when_no_selection_snapshot_was_ever_published()
    {
        var seated = Guid.NewGuid();
        var d = Gate(new CompanySelectionSnapshotCache(), seated).Admit(new(LicensedOperation.BusinessDataWrite, A, seated));
        Assert.False(d.Allowed); Assert.Equal("license_read_only", d.Code);
        Assert.True(Gate(new CompanySelectionSnapshotCache(), seated).Admit(new(LicensedOperation.Read, A, seated)).Allowed);
    }

    [Fact]
    public async Task Within_the_limit_the_gate_admits_every_company_without_any_selection()
    {
        var (svc, _, _, cache) = Make(true, 3);
        await svc.GetAsync(default);
        var seated = Guid.NewGuid();
        var gate = new LicenceWriteScopeGate(() => (GateFixtures.Licensed(3, 1), new UsageSnapshot(3, 1, 1, 1, 0, true)), new CompanySelectionGateSource(cache, new GateFixtures.Selection([], [], [seated], [seated])));
        Assert.All(new[] { A, B, C }, c => Assert.True(gate.Admit(new(LicensedOperation.BusinessDataWrite, c, seated)).Allowed));
    }

    // ---- pins ----

    [Fact]
    public void The_acceptance_rule_equals_the_licensing_rule_it_mirrors()
    {
        var rnd = new Random(7); var pool = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();
        for (var i = 0; i < 400; i++)
        {
            var existing = pool.Take(rnd.Next(0, 6)).ToList();
            var proposed = Enumerable.Range(0, rnd.Next(0, 5)).Select(_ => rnd.Next(0, 8) < 6 ? pool[rnd.Next(0, 5)] : Guid.NewGuid()).ToList();
            var limit = rnd.Next(-1, 5);
            var expected = OverLimitSelection.IsAcceptableSelection(limit, existing, proposed);
            Assert.Equal(expected, OverLimitRules.IsAcceptable(limit, existing, proposed));
        }
        Assert.False(OverLimitRules.IsAcceptable(1, null, []));
        Assert.False(OverLimitRules.IsAcceptable(1, [A], null));
    }

    private static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root); return root!;
    }

    [Fact]
    public void The_neutral_namespace_never_references_the_licensing_namespace_and_no_host_registers_the_selection_api()
    {
        var dir = Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "CompanySelection");
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs")) Assert.DoesNotContain("Hasm.Infrastructure.Licensing", File.ReadAllText(f));
        var reg = new Regex(@"\bAdd(Singleton|Scoped|Transient|Keyed\w*)\s*<[^>]*\b(ICompanySelectionApi|CompanySelectionService|ICompanySelectionStore|ICompanySelectionFacts)\b");
        foreach (var host in new[] { "Hasm.Api", "Hasm.Admin" })
            foreach (var f in Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend", host), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                Assert.DoesNotMatch(reg, File.ReadAllText(f));
        var core = string.Join("\n", Directory.EnumerateFiles(dir, "*.cs").Select(File.ReadAllText));
        foreach (var banned in new[] { "Npgsql", "File.", "Directory.", "HttpClient", "Process.", "IServiceCollection" }) Assert.DoesNotContain(banned, core);
    }
}
