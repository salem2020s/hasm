using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateOpenMarkerGuardTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hasm-guard-" + Guid.NewGuid().ToString("N"));

    public UpdateOpenMarkerGuardTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    [Fact]
    public void No_marker_means_no_refusal_and_a_missing_directory_is_not_open()
    {
        Assert.False(UpdateOpenMarkerGuard.IsOpen(dir));
        Assert.Null(UpdateOpenMarkerGuard.Check(dir));
        UpdateOpenMarkerGuard.Require(dir);
        Assert.False(UpdateOpenMarkerGuard.IsOpen(Path.Combine(dir, "absent")));
    }

    [Fact]
    public void An_open_marker_refuses_with_update_in_progress_and_is_neither_changed_nor_removed()
    {
        var marker = Path.Combine(dir, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, "abc123\n");
        Assert.Equal("update_in_progress", UpdateOpenMarkerGuard.Check(dir));
        var ex = Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(dir));
        Assert.Equal("update_in_progress", ex.Code);
        Assert.Equal("abc123\n", File.ReadAllText(marker));
    }

    [Fact]
    public void The_refusal_ends_when_the_marker_is_released()
    {
        var marker = Path.Combine(dir, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, "abc123\n");
        Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(dir));
        File.Delete(marker);
        UpdateOpenMarkerGuard.Require(dir);
    }

    [Fact]
    public void A_relative_state_directory_is_refused()
    {
        Assert.ThrowsAny<Exception>(() => UpdateOpenMarkerGuard.IsOpen("relative/dir"));
    }

    [Fact]
    public void The_guard_marker_name_is_the_one_the_open_marker_step_writes()
    {
        Assert.Equal("update.open", UpdateFileSteps.MarkerName);
    }

    [Fact]
    public void A_state_path_that_is_not_a_readable_directory_fails_closed_with_update_state_unreadable()
    {
        var file = Path.Combine(dir, "not-a-directory");
        File.WriteAllText(file, "x");
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(file)).Code);
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(file)).Code);
    }

    private sealed class FakeFs : UpdateOpenMarkerGuard.IStateFileSystem
    {
        public readonly HashSet<string> Dirs = [], Files = []; public readonly HashSet<string> Unlistable = [];
        public readonly Dictionary<string, List<string>> Entries = [];                           // directory -> entry names (also names of dirs the caller cannot traverse)
        public bool DirectoryExists(string p) => Dirs.Contains(p);
        public bool FileExists(string p) => Files.Contains(p);
        public IReadOnlyList<string> EntryNames(string d) => Unlistable.Contains(d) ? throw new UnauthorizedAccessException() : Entries.GetValueOrDefault(d) ?? [];
    }

    [Fact]
    public void D3_an_inaccessible_state_directory_or_ancestor_fails_closed_and_only_a_proven_absence_means_not_open()
    {
        var parent = Path.GetFullPath(Path.Combine(dir, "p")); var state = Path.Combine(parent, "state");
        // Directory.Exists answers false for a path the caller may not traverse, but the parent lists it: it exists -> unreadable
        var fs = new FakeFs(); fs.Dirs.Add(parent); fs.Entries[parent] = ["state"];
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(state, fs)).Code);
        // an inaccessible ANCESTOR: the nearest existing directory lists the first missing component
        var deep = Path.Combine(state, "x", "y");
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(deep, fs)).Code);
        // proven absence (the parent lists nothing of that name) is not open
        var absent = new FakeFs(); absent.Dirs.Add(parent); absent.Entries[parent] = ["other"];
        Assert.False(UpdateOpenMarkerGuard.IsOpen(state, absent));
        // the parent itself cannot be listed
        var locked = new FakeFs(); locked.Dirs.Add(parent); locked.Unlistable.Add(parent);
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(state, locked)).Code);
        // an existing, listable state directory with and without the marker
        var ok = new FakeFs(); ok.Dirs.Add(state); ok.Entries[state] = [];
        Assert.False(UpdateOpenMarkerGuard.IsOpen(state, ok));
        ok.Files.Add(Path.Combine(state, UpdateFileSteps.MarkerName));
        Assert.True(UpdateOpenMarkerGuard.IsOpen(state, ok));
    }

    [Fact]
    public void E4_a_path_without_any_existing_ancestor_fails_closed()
    {
        var fs = new FakeFs();                                                           // not even the root exists (an absent or inaccessible drive or share)
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(Path.GetFullPath(Path.Combine(dir, "p", "state")), fs)).Code);
    }

    /// <summary>F-1: a REQUIRED, NON-NULLABLE <see cref="UpdateWindowLockHolder"/> parameter (no default, annotation not nullable).</summary>
    internal static bool IsRequiredNonNullableHolder(System.Reflection.ParameterInfo p) =>
        p.ParameterType == typeof(UpdateWindowLockHolder) && !p.HasDefaultValue && new System.Reflection.NullabilityInfoContext().Create(p).WriteState == System.Reflection.NullabilityState.NotNull;

    private static void Good(UpdateWindowLockHolder holder) { }
    private static void Nullable(UpdateWindowLockHolder? holder) { }
    private static void Defaulted(UpdateWindowLockHolder? holder = null) { }
    private static void Other(string holder) { }

    [Fact]
    public void F1_the_holder_requirement_predicate_accepts_only_a_required_non_nullable_parameter()
    {
        System.Reflection.ParameterInfo P(string method) => typeof(UpdateOpenMarkerGuardTests).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetParameters()[0];
        Assert.True(IsRequiredNonNullableHolder(P(nameof(Good))));
        Assert.False(IsRequiredNonNullableHolder(P(nameof(Nullable))));
        Assert.False(IsRequiredNonNullableHolder(P(nameof(Defaulted))));
        Assert.False(IsRequiredNonNullableHolder(P(nameof(Other))));
    }

    [Fact]
    public void E3_the_apply_stays_fail_closed_without_a_window_lock_holder_until_CreateAsync_requires_one()
    {
        // The readiness item may be removed ONLY together with a CreateAsync that REQUIRES a non-nullable holder (like approval and audit). Plan() without a holder has no lock steps.
        var removed = !UpdateApplyReadiness.UnbuiltPrerequisites.Contains("run_retention_restore_provisioning_locks");
        var create = typeof(UpdateDatabasePorts).GetMethod(nameof(UpdateDatabasePorts.CreateAsync))!;
        var requires = create.GetParameters().Any(IsRequiredNonNullableHolder);
        Assert.True(!removed || requires, "run_retention_restore_provisioning_locks was removed from the readiness list but CreateAsync does not require a non-nullable window lock holder");
    }

    [Fact]
    public void D1_every_ApprovalRouting_AdminCommands_key_is_classified_exactly_once_and_every_Program_cs_case_label_is_covered()
    {
        var admin = Hasm.Infrastructure.Approvals.ApprovalRouting.AdminCommands.Keys.ToHashSet(StringComparer.Ordinal);
        Assert.True(admin.Count >= 82);
        var guarded = UpdateOpenMarkerGuard.GuardRequired; var readOnly = UpdateOpenMarkerGuard.ReadOnly; var own = UpdateOpenMarkerGuard.UpdateOwn;
        Assert.Equal(guarded.Count, guarded.Distinct().Count());
        Assert.Empty(guarded.Intersect(readOnly.Keys)); Assert.Empty(guarded.Intersect(own.Keys)); Assert.Empty(readOnly.Keys.Intersect(own.Keys));
        Assert.All(readOnly.Concat(own), kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value)));                     // a stated reason for every exemption
        var classified = guarded.Concat(readOnly.Keys).Concat(own.Keys).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(admin.OrderBy(c => c, StringComparer.Ordinal), classified.OrderBy(c => c, StringComparer.Ordinal));    // a new command fails until classified; a stale name fails too
        Assert.Contains("provision-company", guarded);                                                                      // creates and migrates a company database
        Assert.Contains("backup-retention-plan", guarded);                                                                  // E-1: writes system audit event 2014 and the checkpoint
        Assert.DoesNotContain("backup-retention-plan", readOnly.Keys);
        foreach (var k in new[] { "audit-keygen", "encryption-keygen", "backup-recovery-keygen", "identity-tag", "identity-retag", "update-preflight" }) Assert.Contains(k, guarded);
        Assert.Contains("identity-verify", readOnly.Keys);
        // cross-check: every `case "<command>"` label of Program.cs is a classified command (the dispatch cannot add a command outside the register)
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        var labels = System.Text.RegularExpressions.Regex.Matches(program, "case \"([a-z][a-z0-9-]*)\"").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(labels);
        Assert.Empty(labels.Except(classified));
        foreach (var w in UpdateOpenMarkerGuard.WiredCommands) Assert.Contains(w, guarded);
    }

    [Fact]
    public void C01_every_GuardRequired_command_is_refused_by_the_gate_while_an_update_is_open_and_nothing_else_is()
    {
        var marker = Path.Combine(dir, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, "abc123\n");
        foreach (var c in UpdateOpenMarkerGuard.GuardRequired)
        {
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, false));
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, true));
        }
        foreach (var c in UpdateOpenMarkerGuard.ReadOnly.Keys.Concat(UpdateOpenMarkerGuard.UpdateOwn.Keys)) Assert.Null(UpdateMarkerCommandGate.Evaluate(c, dir, true));
        Assert.Null(UpdateMarkerCommandGate.Evaluate("not-a-command", dir, true));
        Assert.Equal("abc123\n", File.ReadAllText(marker));                                   // the marker is never taken over or removed
        File.Delete(marker);
        foreach (var c in UpdateOpenMarkerGuard.GuardRequired) Assert.Null(UpdateMarkerCommandGate.Evaluate(c, dir, true));
    }

    [Fact]
    public void C01_gate_is_fail_closed_for_unreadable_relative_or_missing_state_when_the_switch_is_on()
    {
        var file = Path.Combine(dir, "afile"); File.WriteAllText(file, "x");
        Assert.Equal("update_state_unreadable", UpdateMarkerCommandGate.Evaluate("backup-run", file, false));
        Assert.Equal("update_state_unreadable", UpdateMarkerCommandGate.Evaluate("backup-run", "relative/state", false));
        Assert.Equal("update_state_dir_not_configured", UpdateMarkerCommandGate.Evaluate("backup-run", null, true));
        Assert.Equal("update_state_dir_not_configured", UpdateMarkerCommandGate.Evaluate("backup-run", "  ", true));
        Assert.Null(UpdateMarkerCommandGate.Evaluate("backup-run", null, false));              // no update state configured: nothing to protect
        Assert.Null(UpdateMarkerCommandGate.Evaluate("backup-status", null, true));            // read-only is never refused here
    }

    [Fact]
    public void C01_Program_cs_runs_the_gate_before_ANY_command_dispatch_and_the_state_directory_is_from_configuration()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs")).Replace("\r\n", "\n");
        var gate = program.IndexOf("UpdateMarkerCommandGate.Evaluate(command, configuration[UpdateMarkerCommandGate.StateDirectoryKey]", StringComparison.Ordinal);
        Assert.True(gate > 0);
        // mutation check: the gate must precede the first dispatch of every kind (if-chain commands, update commands, the switch)
        foreach (var later in new[] { "if (command == \"audit-keygen\")", "UpdateApplyCommands.Run(args", "HasmDatabaseOptions.FromConfiguration(configuration)", "switch (command)", "if (command == \"encryption-keygen\")", "if (command == \"support-bundle\")" })
            Assert.True(gate < program.IndexOf(later, StringComparison.Ordinal), later);
        Assert.Equal(UpdateOpenMarkerGuard.GuardRequired, UpdateOpenMarkerGuard.WiredCommands);
        Assert.Empty(UpdateOpenMarkerGuard.PendingCommands);
        Assert.DoesNotContain("UpdateOpenMarkerGuard.Require(args", program);                      // never a free argument
        Assert.DoesNotContain("update_open_marker_in_other_commands", UpdateApplyReadiness.UnbuiltPrerequisites);
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
