# Protected change request: exact-type exemption of the installer step runners in PlanExecutionDisabledTests

Status: REQUEST, NOT APPLIED on any branch. The patch is a protected test change (`tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs`) and needs the owner's exact-hash authorization. Branch: `claude/lw-m12-installer` (installer split out of PR #802, OWNER-2026-12-14-INSTALLER-SPLIT).

- Patch: `docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch`
- SHA-256: `02d940ad267cb1eec0fb030594bcf6923fa6725441f2d5bc5b74cd489e53c57c`
- `git apply --check` against `origin/main` `245635ed9534186f1eb20d96dc5d00d7977f9def`: passes.
- The patch is meant to be applied in the installer PR (the stale-entry assertion needs the installer types to exist); it must NOT be applied on a branch without them.

## Why
`PlanTypeName` (`Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)`) guards that no executor of a financial compensation plan or epoch exists. It also matches two unrelated installer step runners that sequence file, ACL and service-registration steps of an installation (no accounting, no database access, no plan): `InstallExecutor` and `UninstallExecutor`. Precedent: the same test already exempts the `.Backup` namespace (the retention sweep has its own executor); this exemption is narrower (two exact full type names, no namespace).

## Exact types (enumerated by running the scan over both backend assemblies, this branch)
1. `Hasm.Infrastructure.Installer.Execution.InstallExecutor`
2. `Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor`

No other type of the Infrastructure or Api assemblies in an Installer namespace matches the pattern (nested helper types `StepFailure`, `Transaction`, `Plan`, `Refuse`, `Abort` do not match). No class is renamed.

## What the patch does
- `InstallerExecutorFullNames`: the two names, compared ordinally by `Type.FullName` (not by namespace, prefix, wildcard or simple name).
- `IsUnlistedPlanTypeName(simpleName, fullName)`: the detection predicate on names; the real scan `No_executor_type_or_entry_point_exists_in_the_backend` now calls it instead of `PlanTypeName.IsMatch(t.Name)`; every other exemption, the IL scans (constant 1154 scan, callee, static-field and pure-shape scans), the executor shape pins, the permission and database guards are untouched.
- New test `The_installer_exemption_is_exact_and_keeps_the_activation_controls_closed`: stale-entry check (each name is a real sealed class of Infrastructure whose name still matches the pattern); no unlisted pattern-matching type lives in an Installer namespace; NEGATIVE CONTROLS through the same predicate (synthetic `CompensationPlanExecutor` in an accounting namespace, the real costing executor name, an unlisted installer-namespace type `RollbackExecutor`, a prefix `InstallExecutorFactory`, the simple name `InstallExecutor` in another namespace, `UninstallExecutor` under another root, a case variant, a null full name) and positive controls for the two exact names; activation controls: no type of the `Installer.Execution` / `Installer.Uninstall` namespaces is a service of the running container and none can be resolved from it. The existing line that checks no Infrastructure type matching the pattern is registered stays unchanged and still covers them. The unwired source-scan unit tests (`UninstallPreservationTests`) stay.

## Validation done
Test project builds (0 errors). The PostgresFact tests were NOT run (PostgreSQL only through the lead). NOT VERIFIED: execution of the new test and of the modified scan on PostgreSQL.

## Residual risks
- The exemption allows the two names only; a future rename makes the entry stale and the new test fails (intended).
- An installer executor could later be wired by DI: the new container check fails then; wiring is also a separate reviewed change.
- The new activation check inspects the container, not the IL of the Api assembly; the unit source scans cover references.
- The exemption does not review the installer logic itself.

## Windows validation (merge condition)
`docs/PRE-MERGE-TARGET-VALIDATION.md`: an inert component is not exempt from target-platform validation. The installer executors run over ports; the Windows adapters (real file system with reparse-point probing, ACL apply and read-back, service registration, journal storage) DO NOT EXIST yet, so on Windows nothing of the installer is exercised: NOT VERIFIED and NOT READY. The installer PR must not merge until the adapters exist and a passing Windows run (install, upgrade, repair, uninstall, preserved-area checks, ACL read-back) is recorded.

## Full diff (identical to the patch file)
```diff
diff --git a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
index e53ee238..6c5ae330 100644
--- a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
+++ b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
@@ -68,6 +68,51 @@ public class PlanExecutionDisabledTests : JournalTestBase
 
     private static readonly Regex PlanTypeName = new(@"Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)", RegexOptions.CultureInvariant);
 
+    // the ONLY installer step runners that may match PlanTypeName: they sequence file, ACL and service steps of an installation (no accounting, no database, no plan) and are allowed by EXACT FULL TYPE NAME, never by
+    // namespace, prefix, wildcard or simple name (same precedent as the .Backup retention sweep above, but narrower). They stay unreferenced by the API and the container; Windows validation is a merge condition (docs/PRE-MERGE-TARGET-VALIDATION.md).
+    private static readonly string[] InstallerExecutorFullNames = ["Hasm.Infrastructure.Installer.Execution.InstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor"];
+
+    /// <summary>The detection predicate on names only (so negative controls need no real type): a type is named like a plan, epoch or execution AND is not one of the exact installer step runners.</summary>
+    private static bool IsUnlistedPlanTypeName(string simpleName, string? fullName) => PlanTypeName.IsMatch(simpleName) && !InstallerExecutorFullNames.Contains(fullName ?? "", StringComparer.Ordinal);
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
+            .Where(t => !t.Name.StartsWith('<') && t.Namespace?.Contains(".Installer", StringComparison.Ordinal) == true && IsUnlistedPlanTypeName(t.Name, t.FullName)).Select(t => t.FullName).ToList();
+        Assert.Empty(installerOffenders);
+        // NEGATIVE CONTROLS (the predicate the real scan uses): none of these is exempt
+        Assert.False(IsUnlistedPlanTypeName("InstallExecutor", "Hasm.Infrastructure.Installer.Execution.InstallExecutor"), "positive control: the exact listed type is not an offender");
+        Assert.False(IsUnlistedPlanTypeName("UninstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor"), "positive control: the exact listed type is not an offender");
+        Assert.True(IsUnlistedPlanTypeName("CompensationPlanExecutor", "Hasm.Infrastructure.Accounting.CompensationPlanExecutor"), "an accounting executor stays detected");
+        Assert.True(IsUnlistedPlanTypeName("CompensationPlanExecutor", "Hasm.Infrastructure.Costing.CompensationPlanExecutor"), "the real costing executor name outside the identity list stays detected");
+        Assert.True(IsUnlistedPlanTypeName("RollbackExecutor", "Hasm.Infrastructure.Installer.Execution.RollbackExecutor"), "an installer-namespace type NOT in the allow-list stays detected (no namespace exemption)");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutorFactory", "Hasm.Infrastructure.Installer.Execution.InstallExecutorFactory"), "a prefix of a listed name is not exempt");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutor", "Hasm.Infrastructure.Accounting.InstallExecutor"), "the same simple name in a different namespace stays detected");
+        Assert.True(IsUnlistedPlanTypeName("UninstallExecutor", "Hasm.Api.Installer.Uninstall.UninstallExecutor"), "the same simple name under another root namespace stays detected");
+        Assert.True(IsUnlistedPlanTypeName("InstallExecutor", "hasm.infrastructure.installer.execution.installexecutor"), "the comparison is ordinal and case sensitive");
+        Assert.True(IsUnlistedPlanTypeName("EpochExecutor", null), "a type without a full name is never exempt");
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
@@ -422,7 +467,7 @@ public class PlanExecutionDisabledTests : JournalTestBase
         var allowed = new HashSet<string> { nameof(CompensationPlanService), nameof(CompensationPlanApprovalService), nameof(CompensationPlanStore), nameof(CompensationPlanBinding), nameof(CompensationPlanInput),
             nameof(StoredCompensationPlan), nameof(CompensationPlanFingerprints), nameof(CompensationPlan), nameof(CompensationPlanResult), nameof(CompensationLine), nameof(CompensationCalculator), nameof(CompensationDateGuard) };
         // slice E1: the pure derivation types are allowed BY TYPE IDENTITY (never by name: a same-named type elsewhere is an offender) and only in the exact shape AssertPureEpochShape pins
-        var offenders = types.Where(t => PlanTypeName.IsMatch(t.Name) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
+        var offenders = types.Where(t => IsUnlistedPlanTypeName(t.Name, t.FullName) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
         Assert.Empty(offenders);
         AssertPureEpochShape();
         AssertEpochScopeShape();
```
