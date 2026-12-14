# Protected change request: exact-type exemption of the installer step runners in PlanExecutionDisabledTests

Status: REQUEST, NOT APPLIED on any branch. The patch is a protected test change (`tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs`) and needs the owner's exact-hash authorization. Branch: `claude/lw-m12-installer` (installer split out of PR #802, OWNER-2026-12-14-INSTALLER-SPLIT).

- Patch: `docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch`
- SHA-256: `db27a3e499eb443b374d7764e4380a4d61e623c359187bc67f688ee00d22d0e4`
- `git apply --check`: passes against current `origin/main` and against the installer branch (the target blob is identical on both). Revision 2 after the independent Opus review (`docs/review-records/installer-exemption-patch-review.md`, request changes on revision 1 `02d940ad...`).
- Sequencing: the test patch (this file, owner exact-hash authorization), the registry commit below and the installer types land TOGETHER in the installer PR; never on `main` or #802 alone (the stale-entry check fails without the types; the types fail the existing scan without the patch).
- Registry commit (SEPARATE, not part of the test patch; DP-02 routine, raise-only): `.github/workflows/backend.yml` `PlanExecutionDisabledTests: 4 -> 5` (the patch adds one `[PostgresFact]`) and the registry header 3397 -> 3398; `ci-guard --base origin/main` reports no weakening. Discovery and execution are checked by the hosted Backend workflow only (NOT VERIFIED here).
- The patch is meant to be applied in the installer PR (the stale-entry assertion needs the installer types to exist); it must NOT be applied on a branch without them.

## Why
`PlanTypeName` (`Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)`) guards that no executor of a financial compensation plan or epoch exists. It also matches two unrelated installer step runners that sequence file, ACL and service-registration steps of an installation (no accounting, no database access, no plan): `InstallExecutor` and `UninstallExecutor`. Precedent: the same test already exempts the `.Backup` namespace (the retention sweep has its own executor); this exemption is narrower (two exact full type names, no namespace).

## Exact types (enumerated by running the scan over both backend assemblies, this branch)
1. `Hasm.Infrastructure.Installer.Execution.InstallExecutor`
2. `Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor`

No other type of the Infrastructure or Api assemblies in an Installer namespace matches the pattern (nested helper types `StepFailure`, `Transaction`, `Plan`, `Refuse`, `Abort` do not match). No class is renamed.

## What the patch does (revision 2)
- `InstallerExecutorFullNames`: the two names, compared ordinally by `Type.FullName` AND only when the type is declared in the `Hasm.Infrastructure` assembly (`IsUnlistedPlanTypeName(simpleName, fullName, assembly)`): the same full name in `Hasm.Api` or any other assembly is still an offender. Not by namespace, prefix, wildcard or simple name. The real scan `No_executor_type_or_entry_point_exists_in_the_backend` calls it instead of `PlanTypeName.IsMatch(t.Name)`; every other exemption, the IL scans, shape pins, permission and database guards are untouched (one modified line plus additions).
- Behaviour pin (finding M2): with the existing `CalleesOf` mechanism, every callee of the two exempt types and of all their nested types (closures, state classes) must be in `System.*` (excluding `System.IO`, `System.Net`, `System.Data`, `System.Reflection`, `System.Diagnostics`, `System.Runtime.Loader`, `System.Runtime.InteropServices`) or `Hasm.Infrastructure.Installer[.*]`. So no Npgsql, accounting, costing, plan, Backup or Updates code can hide behind the name exemption. Positive control: the scan sees more than 50 callees including Installer and System ones. Negative controls: the predicate rejects Npgsql, Costing, Backup, Updates, CompanyDatabase, the look-alike `Hasm.Infrastructure.InstallerExtras`, `SystemX`, `System.Net.Http`, `System.IO`, `System.Data.Common`, `System.Reflection`, `System.Diagnostics`, null; and two synthetic sample methods (one calling `Npgsql.NpgsqlConnection`, one calling a Costing guard) are detected by the real `CalleesOf`. Reflection harness result today: the callees of the exempt types are only `System`, `System.Collections(.Generic)`, `System.Linq`, `System.Runtime.CompilerServices`, `System.Security.Cryptography`, `System.Text` and the `Hasm.Infrastructure.Installer(.Execution/.Uninstall)` types.
- New test `The_installer_exemption_is_exact_and_keeps_the_activation_controls_closed` (the fifth `[PostgresFact]`): stale-entry check; no unlisted pattern-matching type in an Installer namespace; negative controls (accounting-namespace `CompensationPlanExecutor`, the costing name, unlisted installer type `RollbackExecutor`, prefix, same simple name elsewhere, other root, case variant, null full name, same full name in `Hasm.Api`, no assembly) and positive controls for the two names; the callee pin above; and the container check that no installer Execution or Uninstall type is a service or resolvable.

## Validation done
Test project builds (0 errors). The pure parts (name predicate controls, callee namespaces of the exempt types) were reproduced with a reflection harness over the built assemblies; the PostgresFact tests themselves were NOT run (PostgreSQL only through the lead). NOT VERIFIED: execution of the new test and of the modified scan on PostgreSQL.

## Residual risks
- The exemption allows the two names only; a future rename makes the entry stale and the new test fails (intended).
- An installer executor could later be wired by DI: the new container check fails then; wiring is also a separate reviewed change.
- The activation check inspects the container, not the IL of the Api assembly; wiring that bypasses DI from another assembly (for example a future Windows host or Tauri sidecar constructing the executors directly) is NOT covered by this patch and must be a separately reviewed change; the unit source scans cover references in the scanned source only.
- The callee pin allows any `System.*` call outside the banned namespaces and any `Hasm.Infrastructure.Installer.*` helper, so a later change inside the Installer namespaces (for example a PostgreSQL call added to `PostgresPreflight`) is only caught if a banned namespace is reached directly.
- The exemption does not review the installer logic itself.

## Windows validation (merge condition)
`docs/PRE-MERGE-TARGET-VALIDATION.md`: an inert component is not exempt from target-platform validation. The installer executors run over ports; the Windows adapters (real file system with reparse-point probing, ACL apply and read-back, service registration, journal storage) DO NOT EXIST yet, so on Windows nothing of the installer is exercised: NOT VERIFIED and NOT READY. The installer PR must not merge until the adapters exist and a passing Windows run (install, upgrade, repair, uninstall, preserved-area checks, ACL read-back) is recorded.

## Full diff (identical to the patch file)
```diff
diff --git a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
index e53ee238..0146aacc 100644
--- a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
+++ b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
@@ -68,6 +68,93 @@ public class PlanExecutionDisabledTests : JournalTestBase
 
     private static readonly Regex PlanTypeName = new(@"Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)", RegexOptions.CultureInvariant);
 
+    // the ONLY installer step runners that may match PlanTypeName: they sequence file, ACL and service steps of an installation (no accounting, no database, no plan) and are allowed by EXACT FULL TYPE NAME, never by
+    // namespace, prefix, wildcard or simple name (same precedent as the .Backup retention sweep above, but narrower). They stay unreferenced by the API and the container; Windows validation is a merge condition (docs/PRE-MERGE-TARGET-VALIDATION.md).
+    private static readonly string[] InstallerExecutorFullNames = ["Hasm.Infrastructure.Installer.Execution.InstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor"];
+
+    /// <summary>The detection predicate on names only (so negative controls need no real type): a type is named like a plan, epoch or execution AND is not one of the exact installer step runners.</summary>
+    private static readonly Assembly Infra = typeof(CompensationPlanService).Assembly;
+
+    private static bool IsUnlistedPlanTypeName(string simpleName, string? fullName, Assembly? assembly) =>
+        PlanTypeName.IsMatch(simpleName) && !(assembly == Infra && InstallerExecutorFullNames.Contains(fullName ?? "", StringComparer.Ordinal));
+
+    // BEHAVIOUR pin of the exempt types (and everything nested in them, closures included): they may call only System.* (without IO, network, data, reflection, diagnostics, loader) and the Hasm.Infrastructure.Installer
+    // namespaces. No Npgsql, no accounting, costing, plan, Backup or Updates code can hide behind the name exemption. Same CalleesOf mechanism as the pure epoch types (T2).
+    private static bool IsPermittedInstallerCallee(string? ns)
+    {
+        if (ns is null) return false;
+        if (ns == "Hasm.Infrastructure.Installer" || ns.StartsWith("Hasm.Infrastructure.Installer.", StringComparison.Ordinal)) return true;
+        if (ns != "System" && !ns.StartsWith("System.", StringComparison.Ordinal)) return false;
+        foreach (var banned in new[] { "System.IO", "System.Net", "System.Data", "System.Reflection", "System.Diagnostics", "System.Runtime.Loader", "System.Runtime.InteropServices" })
+            if (ns == banned || ns.StartsWith(banned + ".", StringComparison.Ordinal)) return false;
+        return true;
+    }
+
+    private static class InstallerCalleeSample
+    {
+        internal static void CallsTheDatabaseDriver() { Npgsql.NpgsqlConnection.ClearAllPools(); }
+        internal static void CallsAccounting() { CompensationDateGuard.ValidateDates(null!, null!); }   // never executed: only its compiled call is scanned
+    }
+
+    [PostgresFact]
+    public async Task The_installer_exemption_is_exact_and_keeps_the_activation_controls_closed()
+    {
+        // stale-entry check: every listed name is a real, non-generic class of the Infrastructure assembly (a rename or removal makes the entry stale and fails here instead of silently widening anything)
+        var infrastructure = typeof(CompensationPlanService).Assembly;
+        foreach (var name in InstallerExecutorFullNames)
+        {
+            var type = infrastructure.GetType(name, throwOnError: false);
+            Assert.True(type is { IsClass: true, IsSealed: true } && type.FullName == name, "stale installer allow-list entry: " + name);
+            Assert.True(PlanTypeName.IsMatch(type!.Name), "the entry is no longer needed (its name no longer matches the plan pattern): " + name);
+        }
+        Assert.Equal(InstallerExecutorFullNames.Length, InstallerExecutorFullNames.Distinct(StringComparer.Ordinal).Count());
+        // exactly the listed types are exempt: no further type of the backend assemblies named like a plan lives in an Installer namespace unlisted
+        var installerOffenders = new[] { infrastructure, typeof(Program).Assembly }.SelectMany(a => a.GetTypes())
+            .Where(t => !t.Name.StartsWith('<') && t.Namespace?.Contains(".Installer", StringComparison.Ordinal) == true && IsUnlistedPlanTypeName(t.Name, t.FullName, t.Assembly)).Select(t => t.FullName).ToList();
+        Assert.Empty(installerOffenders);
+        // NEGATIVE CONTROLS (the predicate the real scan uses): none of these is exempt
+        Assert.False(IsUnlistedPlanTypeName("InstallExecutor", "Hasm.Infrastructure.Installer.Execution.InstallExecutor", Infra), "positive control: the exact listed type is not an offender");
+        Assert.False(IsUnlistedPlanTypeName("UninstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor", Infra), "positive control: the exact listed type is not an offender");
+        Assert.True(IsUnlistedPlanTypeName("CompensationPlanExecutor", "Hasm.Infrastructure.Accounting.CompensationPlanExecutor", Infra), "an accounting executor stays detected");
+        Assert.True(IsUnlistedPlanTypeName("CompensationPlanExecutor", "Hasm.Infrastructure.Costing.CompensationPlanExecutor", Infra), "the real costing executor name outside the identity list stays detected");
+        Assert.True(IsUnlistedPlanTypeName("RollbackExecutor", "Hasm.Infrastructure.Installer.Execution.RollbackExecutor", Infra), "an installer-namespace type NOT in the allow-list stays detected (no namespace exemption)");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutorFactory", "Hasm.Infrastructure.Installer.Execution.InstallExecutorFactory", Infra), "a prefix of a listed name is not exempt");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutor", "Hasm.Infrastructure.Accounting.InstallExecutor", Infra), "the same simple name in a different namespace stays detected");
+        Assert.True(IsUnlistedPlanTypeName("UninstallExecutor", "Hasm.Api.Installer.Uninstall.UninstallExecutor", Infra), "the same simple name under another root namespace stays detected");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutor", "hasm.infrastructure.installer.execution.installexecutor", Infra), "the comparison is ordinal and case sensitive");
+        Assert.True(IsUnlistedPlanTypeName("EpochExecutor", null, Infra), "a type without a full name is never exempt");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutor", "Hasm.Infrastructure.Installer.Execution.InstallExecutor", typeof(Program).Assembly), "the same full name declared in another assembly (Hasm.Api) is not exempt");
+        Assert.True(IsUnlistedPlanTypeName("UninstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor", null), "no assembly, no exemption");
+        // BEHAVIOUR pin: the callees of the exempt types and of everything nested in them stay inside System.* and the Installer namespaces
+        var exempt = infrastructure.GetTypes().Where(t => InstallerExecutorFullNames.Any(n => t.FullName == n || (t.FullName ?? "").StartsWith(n + "+", StringComparison.Ordinal))).ToList();
+        Assert.True(exempt.Count >= 4, "the exempt types and their nested types are found");
+        var all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
+        var callees = exempt.SelectMany(t => t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all))).SelectMany(CalleesOf).ToList();
+        Assert.True(callees.Count > 50 && callees.Any(c => c.DeclaringType?.Namespace == "Hasm.Infrastructure.Installer") && callees.Any(c => c.DeclaringType?.Namespace == "System"), "positive control: the scan sees the calls the executors are known to make");
+        var badCallees = callees.Where(c => !IsPermittedInstallerCallee(c.DeclaringType?.Namespace)).Select(c => c.DeclaringType?.FullName + "." + c.Name).Distinct().ToList();
+        Assert.True(badCallees.Count == 0, "the installer executors call outside System.* and Hasm.Infrastructure.Installer.*: " + string.Join("; ", badCallees));
+        // negative controls: the predicate and the scan detect database, accounting and look-alike namespaces
+        foreach (var bad in new[] { "Npgsql", "Hasm.Infrastructure.Costing", "Hasm.Infrastructure.Backup", "Hasm.Infrastructure.Updates", "Hasm.Infrastructure.CompanyDatabase", "Hasm.Infrastructure.InstallerExtras", "Hasm.Infrastructure", "SystemX", "System.Net.Http", "System.IO", "System.Data.Common", "System.Reflection", "System.Diagnostics" })
+            Assert.False(IsPermittedInstallerCallee(bad), bad);
+        Assert.False(IsPermittedInstallerCallee(null));
+        foreach (var good in new[] { "System", "System.Linq", "System.Security.Cryptography", "Hasm.Infrastructure.Installer", "Hasm.Infrastructure.Installer.Execution" })
+            Assert.True(IsPermittedInstallerCallee(good), good);
+        foreach (var name in new[] { nameof(InstallerCalleeSample.CallsTheDatabaseDriver), nameof(InstallerCalleeSample.CallsAccounting) })
+        {
+            var sample = typeof(InstallerCalleeSample).GetMethod(name, all)!;
+            Assert.Contains(CalleesOf(sample), c => !IsPermittedInstallerCallee(c.DeclaringType?.Namespace));
+        }
+        // activation controls stay closed: the container cannot produce the executors, their ports or their request types (the unwired source-scan tests of the unit project stay as they are)
+        await Start();
+        var provider = factory!.Services;
+        var registered = provider.GetRequiredService<IServiceProviderIsService>();
+        foreach (var type in infrastructure.GetTypes().Where(t => t.Namespace?.StartsWith("Hasm.Infrastructure.Installer.Execution", StringComparison.Ordinal) == true || t.Namespace?.StartsWith("Hasm.Infrastructure.Installer.Uninstall", StringComparison.Ordinal) == true))
+        {
+            Assert.False(registered.IsService(type), "registered in the container: " + type.FullName);
+            Assert.Null(provider.GetService(type));
+        }
+    }
+
     // the ONLY types named like a plan, epoch or execution that may exist besides the services above: values and one static function (slice E1), allowed by identity
     private static readonly Type[] PureEpochTypes = [typeof(EpochSchedule), typeof(EpochScheduleResult), typeof(EpochOperationPlan), typeof(EpochEntryPlan), typeof(EpochLineagePlan), typeof(EpochRole),
         typeof(EpochContent), typeof(EpochContentResult), typeof(EpochEntryContent), typeof(EpochConsumption), typeof(EpochLayerCreation), typeof(EpochLayerKey), typeof(EpochLayerRemaining), typeof(EpochPositionTotal), typeof(EpochLayerState),
@@ -422,7 +509,7 @@ public class PlanExecutionDisabledTests : JournalTestBase
         var allowed = new HashSet<string> { nameof(CompensationPlanService), nameof(CompensationPlanApprovalService), nameof(CompensationPlanStore), nameof(CompensationPlanBinding), nameof(CompensationPlanInput),
             nameof(StoredCompensationPlan), nameof(CompensationPlanFingerprints), nameof(CompensationPlan), nameof(CompensationPlanResult), nameof(CompensationLine), nameof(CompensationCalculator), nameof(CompensationDateGuard) };
         // slice E1: the pure derivation types are allowed BY TYPE IDENTITY (never by name: a same-named type elsewhere is an offender) and only in the exact shape AssertPureEpochShape pins
-        var offenders = types.Where(t => PlanTypeName.IsMatch(t.Name) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
+        var offenders = types.Where(t => IsUnlistedPlanTypeName(t.Name, t.FullName, t.Assembly) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
         Assert.Empty(offenders);
         AssertPureEpochShape();
         AssertEpochScopeShape();
```
