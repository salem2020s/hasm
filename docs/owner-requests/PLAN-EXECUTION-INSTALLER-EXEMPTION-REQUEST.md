# Protected change request: exact-type exemption of the installer step runners in PlanExecutionDisabledTests

Status: REQUEST, NOT APPLIED on any branch. The patch is a protected test change (`tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs`) and needs the owner's exact-hash authorization. Branch: `claude/lw-m12-installer` (installer split out of PR #802, OWNER-2026-12-14-INSTALLER-SPLIT).

- Patch: `docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch`
- SHA-256: `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e`
- `git apply --check`: passes against current `origin/main` and against the installer branch (the target blob is identical on both). Revision 3 after two independent Opus reviews (`docs/review-records/installer-exemption-patch-review.md`; revisions 1 `02d940ad...` and 2 `db27a3e4...` were returned with changes).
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
- Behaviour pin (R2 findings): the exempt types and all their nested types (closures, state classes) are walked with the existing `CalleesOf`, TRANSITIVELY through every method of the Infrastructure assembly that lives in a `Hasm.Infrastructure.Installer[.*]` namespace (and the compiler-generated `<>z__` collection types of that assembly). Every callee found must be in `System.*` (excluding `System.IO`, `.Net`, `.Data`, `.Reflection`, `.Diagnostics`, `.Runtime.Loader`, `.Runtime.InteropServices`, and excluding `Type.GetType(string)`, `Activator`, `AppDomain`, `Delegate`/`MulticastDelegate` (DynamicInvoke), `AppContext`, `Environment`, `GC`) or in an Installer namespace of the Infrastructure assembly (an Installer-named type of another assembly is rejected). Reaching Npgsql, accounting, costing, plan, Backup or Updates code, directly or through an Installer helper such as `PostgresPreflight`, fails the test. Calls through the port interfaces have no body and end the walk: their implementations are the Windows adapters (not existing yet).
- Result of the scan on the REAL types (executed, see Validation): it passes. The only callees with a NULL namespace are the compiler-generated `<>z__ReadOnlyList<string>..ctor` from collection expressions in `UninstallExecutor.Run` and `InstallExecutor+Transaction.ValidateFiles` (Infrastructure assembly); they are permitted only when the name starts with `<>z__` and the type is in the Infrastructure assembly (a look-alike from another assembly or a non-compiler-generated global-namespace name is rejected; with that allowance removed the test fails on exactly those two callers, reproduced). No real callee reaches `PostgresPreflight` or any Npgsql, accounting or costing code today.
- Controls: positive (more than 50 callees seen, both Installer and System); predicate negatives for Npgsql, Costing, Backup, Updates, CompanyDatabase, `Hasm.Infrastructure.InstallerExtras`, `SystemX`, `System.Net.Http`, `System.IO`, `System.Data.Common`, `System.Reflection`, `System.Diagnostics`, `System.Runtime.InteropServices`, `Activator`, `AppDomain`, `Delegate`, `Type.GetType(string)`, null; synthetic compiled samples (Npgsql call, Costing call, `Type.GetType`, `Activator`, `DynamicInvoke`, `AppDomain`) are detected by the real `CalleesOf`; a forbidden call reached through a helper method is found by the transitive walk and missed by a non-following walk.
- New test `The_installer_exemption_is_exact_and_keeps_the_activation_controls_closed` (the fifth `[PostgresFact]`): stale-entry check; no unlisted pattern-matching type in an Installer namespace; negative controls (accounting-namespace `CompensationPlanExecutor`, the costing name, unlisted installer type `RollbackExecutor`, prefix, same simple name elsewhere, other root, case variant, null full name, same full name in `Hasm.Api`, no assembly) and positive controls for the two names; the callee pin above; and the container check that no installer Execution or Uninstall type is a service or resolvable.

## Validation done
Test project built with the patch applied (0 errors). The pure part of the new test (`AssertInstallerExemptionIsExactPure`, everything except the container check) was EXECUTED against the real built installer types through a scratch `[Fact]` (not committed): passes (1/1); a mutation removing the `<>z__` allowance fails it on the two real callers. The PostgresFact tests themselves, and the container check, were NOT run (PostgreSQL only through the lead). NOT VERIFIED: execution of the new test and of the modified scan on PostgreSQL.

## Residual risks
- The exemption allows the two names only; a future rename makes the entry stale and the new test fails (intended).
- An installer executor could later be wired by DI: the new container check fails then; wiring is also a separate reviewed change.
- The activation check inspects the container, not the IL of the Api assembly; wiring that bypasses DI from another assembly (for example a future Windows host or Tauri sidecar constructing the executors directly) is NOT covered by this patch and must be a separately reviewed change; the unit source scans cover references in the scanned source only.
- The callee pin is transitive through the Installer namespaces of the Infrastructure assembly, but ends at port interfaces and at any non-Installer code it accepts (`System.*` outside the banned list): it is a pin of reachable namespaces, not a proof of absence of side effects, and the Windows adapters behind the ports are outside it.
- The exemption does not review the installer logic itself.

## Windows validation (merge condition)
`docs/PRE-MERGE-TARGET-VALIDATION.md`: an inert component is not exempt from target-platform validation. The installer executors run over ports; the Windows adapters (real file system with reparse-point probing, ACL apply and read-back, service registration, journal storage) DO NOT EXIST yet, so on Windows nothing of the installer is exercised: NOT VERIFIED and NOT READY. The installer PR must not merge until the adapters exist and a passing Windows run (install, upgrade, repair, uninstall, preserved-area checks, ACL read-back) is recorded.

## Full diff (identical to the patch file)
```diff
diff --git a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
index e53ee238..0cc80ecc 100644
--- a/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
+++ b/tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs
@@ -68,6 +68,153 @@ public class PlanExecutionDisabledTests : JournalTestBase
 
     private static readonly Regex PlanTypeName = new(@"Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)", RegexOptions.CultureInvariant);
 
+    // the ONLY installer step runners that may match PlanTypeName: they sequence file, ACL and service steps of an installation (no accounting, no database, no plan) and are allowed by EXACT FULL TYPE NAME in the
+    // Hasm.Infrastructure assembly, never by namespace, prefix, wildcard or simple name (same precedent as the .Backup retention sweep above, but narrower). The behaviour pin below keeps them that way. They stay
+    // unreferenced by the API and the container; Windows validation is a merge condition (docs/PRE-MERGE-TARGET-VALIDATION.md).
+    private static readonly string[] InstallerExecutorFullNames = ["Hasm.Infrastructure.Installer.Execution.InstallExecutor", "Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor"];
+
+    private static readonly Assembly Infra = typeof(CompensationPlanService).Assembly;
+
+    /// <summary>The detection predicate on names only (so negative controls need no real type): a type is named like a plan, epoch or execution AND is not one of the exact installer step runners of the Infrastructure assembly.</summary>
+    private static bool IsUnlistedPlanTypeName(string simpleName, string? fullName, Assembly? assembly) =>
+        PlanTypeName.IsMatch(simpleName) && !(assembly == Infra && InstallerExecutorFullNames.Contains(fullName ?? "", StringComparer.Ordinal));
+
+    // BEHAVIOUR pin of the exempt types (and everything nested in them, closures included). Every callee, followed TRANSITIVELY through the methods of the Infrastructure assembly that live in the Installer namespaces
+    // (and the compiler-generated <>z__ collection types of that assembly), must be in System.* (without IO, network, data, reflection, diagnostics, loader, interop, and without Type.GetType(string), Activator,
+    // Delegate.DynamicInvoke, AppDomain) or in the Hasm.Infrastructure.Installer namespaces of the Infrastructure assembly. Npgsql, accounting, costing, plan, Backup or Updates code cannot be reached, directly or
+    // through an Installer helper. Calls through the port interfaces have no body here and are the business of the adapters (Windows slice). Same CalleesOf mechanism as the pure epoch types (T2).
+    private static readonly string[] BannedSystemNamespaces = ["System.IO", "System.Net", "System.Data", "System.Reflection", "System.Diagnostics", "System.Runtime.Loader", "System.Runtime.InteropServices"];
+
+    internal static bool IsPermittedInstallerCallee(string? ns, string? declaringTypeName, string methodName, bool firstParameterIsString, bool inInfrastructure)
+    {
+        if (declaringTypeName is null) return false;
+        if (inInfrastructure && ns is null) return declaringTypeName.StartsWith("<>z__", StringComparison.Ordinal);        // compiler-generated collection-expression types: their own callees are pinned by the walk
+        if (ns is null) return false;
+        if (ns == "Hasm.Infrastructure.Installer" || ns.StartsWith("Hasm.Infrastructure.Installer.", StringComparison.Ordinal)) return inInfrastructure;
+        if (ns != "System" && !ns.StartsWith("System.", StringComparison.Ordinal)) return false;
+        foreach (var banned in BannedSystemNamespaces) if (ns == banned || ns.StartsWith(banned + ".", StringComparison.Ordinal)) return false;
+        if (ns == "System")
+        {
+            if (declaringTypeName is "Activator" or "AppDomain" or "Delegate" or "MulticastDelegate" or "AppContext" or "Environment" or "GC" or "GCHandle") return false;
+            if (declaringTypeName == "Type" && methodName == "GetType" && firstParameterIsString) return false;
+        }
+        return true;
+    }
+
+    private static bool IsPermittedInstallerCallee(MethodBase c) =>
+        IsPermittedInstallerCallee(c.DeclaringType?.Namespace, c.DeclaringType?.Name, c.Name, c.GetParameters().FirstOrDefault()?.ParameterType == typeof(string), c.DeclaringType?.Assembly == Infra);
+
+    /// <summary>All callees reachable from the start methods, following into the methods that <paramref name="follow"/> accepts (a method without a body ends the walk). Each result carries the method it was found in.</summary>
+    private static List<(MethodBase From, MethodBase Callee)> TransitiveCallees(IEnumerable<MethodBase> start, Func<MethodBase, bool> follow)
+    {
+        var seen = new HashSet<MethodBase>(start);
+        var queue = new Queue<MethodBase>(seen);
+        var found = new List<(MethodBase, MethodBase)>();
+        while (queue.Count > 0)
+        {
+            var m = queue.Dequeue();
+            foreach (var c in CalleesOf(m))
+            {
+                found.Add((m, c));
+                if (follow(c) && seen.Add(c)) queue.Enqueue(c);
+            }
+        }
+        return found;
+    }
+
+    private const BindingFlags AllDeclared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
+    private static IEnumerable<MethodBase> MethodsOf(Type t) => t.GetMethods(AllDeclared).Cast<MethodBase>().Concat(t.GetConstructors(AllDeclared));
+    private static bool FollowsInsideInstaller(MethodBase c) =>
+        c.DeclaringType is { } d && d.Assembly == Infra && (d.Namespace is null ? d.Name.StartsWith("<>z__", StringComparison.Ordinal) : d.Namespace == "Hasm.Infrastructure.Installer" || d.Namespace.StartsWith("Hasm.Infrastructure.Installer.", StringComparison.Ordinal));
+
+    // synthetic samples of the scan (never executed: only their compiled calls are read); SampleHelper stands for an Installer helper that reaches a forbidden namespace
+    private static class InstallerCalleeSample
+    {
+        internal static void CallsTheDatabaseDriver() { Npgsql.NpgsqlConnection.ClearAllPools(); }
+        internal static void CallsAccounting() { CompensationDateGuard.ValidateDates(null!, null!); }
+        internal static void CallsTypeGetType() { _ = Type.GetType("x"); }
+        internal static void CallsActivator() { _ = Activator.CreateInstance(typeof(object)); }
+        internal static void CallsDynamicInvoke() { Func<int> f = () => 1; _ = f.DynamicInvoke(); }
+        internal static void CallsAppDomain() { _ = AppDomain.CurrentDomain; }
+        internal static void ReachesNpgsqlThroughAHelper() { SampleHelper(); }
+        internal static void SampleHelper() { Npgsql.NpgsqlConnection.ClearAllPools(); }
+        internal static void OnlyPermitted() { _ = string.Concat("a", "b"); _ = new List<int>().Count; }
+    }
+
+    internal static void AssertInstallerExemptionIsExactPure()
+    {
+        // stale-entry check: every listed name is a real sealed class of the Infrastructure assembly whose name still matches the pattern (a rename or removal makes the entry stale and fails here instead of silently widening anything)
+        foreach (var name in InstallerExecutorFullNames)
+        {
+            var type = Infra.GetType(name, throwOnError: false);
+            Assert.True(type is { IsClass: true, IsSealed: true } && type.FullName == name, "stale installer allow-list entry: " + name);
+            Assert.True(PlanTypeName.IsMatch(type!.Name), "the entry is no longer needed (its name no longer matches the plan pattern): " + name);
+        }
+        Assert.Equal(InstallerExecutorFullNames.Length, InstallerExecutorFullNames.Distinct(StringComparer.Ordinal).Count());
+        // exactly the listed types are exempt: no further type of the backend assemblies named like a plan lives in an Installer namespace unlisted
+        var installerOffenders = new[] { Infra, typeof(Program).Assembly }.SelectMany(a => a.GetTypes())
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
+
+        // BEHAVIOUR pin: the transitive callees of the exempt types and of everything nested in them
+        var exempt = Infra.GetTypes().Where(t => InstallerExecutorFullNames.Any(n => t.FullName == n || (t.FullName ?? "").StartsWith(n + "+", StringComparison.Ordinal))).ToList();
+        Assert.True(exempt.Count >= 4, "the exempt types and their nested types are found");
+        var walk = TransitiveCallees(exempt.SelectMany(MethodsOf), FollowsInsideInstaller);
+        Assert.True(walk.Count > 50 && walk.Any(w => w.Callee.DeclaringType?.Namespace == "Hasm.Infrastructure.Installer") && walk.Any(w => w.Callee.DeclaringType?.Namespace == "System"), "positive control: the scan sees the calls the executors are known to make");
+        var bad = walk.Where(w => !IsPermittedInstallerCallee(w.Callee)).Select(w => (w.From.DeclaringType?.FullName + "." + w.From.Name) + " -> " + (w.Callee.DeclaringType?.FullName ?? "(no type)") + "." + w.Callee.Name).Distinct().ToList();
+        Assert.True(bad.Count == 0, "the installer executors reach code outside System.* and Hasm.Infrastructure.Installer.*: " + string.Join("; ", bad));
+        // negative controls of the predicate
+        foreach (var (ns, type) in new[] { ("Npgsql", "NpgsqlConnection"), ("Hasm.Infrastructure.Costing", "CompensationDateGuard"), ("Hasm.Infrastructure.Backup", "X"), ("Hasm.Infrastructure.Updates", "X"), ("Hasm.Infrastructure.CompanyDatabase", "X"),
+                     ("Hasm.Infrastructure.InstallerExtras", "X"), ("Hasm.Infrastructure", "X"), ("SystemX", "X"), ("System.Net.Http", "HttpClient"), ("System.IO", "File"), ("System.Data.Common", "DbConnection"), ("System.Reflection", "MethodInfo"),
+                     ("System.Diagnostics", "Process"), ("System.Runtime.InteropServices", "Marshal"), ("System", "Activator"), ("System", "AppDomain"), ("System", "Delegate"), ("System", "MulticastDelegate"), ((string?)null, "X")})
+            Assert.False(IsPermittedInstallerCallee(ns, type, "M", false, true), ns + "." + type);
+        Assert.False(IsPermittedInstallerCallee("System", "Type", "GetType", true, true), "Type.GetType(string)");
+        Assert.True(IsPermittedInstallerCallee("System", "Type", "GetTypeFromHandle", false, true), "typeof() is fine");
+        Assert.False(IsPermittedInstallerCallee("Hasm.Infrastructure.Installer", "PathFacts", "M", false, false), "an Installer-named type of another assembly is not permitted");
+        Assert.True(IsPermittedInstallerCallee(null, "<>z__ReadOnlyList`1", ".ctor", false, true), "compiler-generated collection type of the Infrastructure assembly");
+        Assert.False(IsPermittedInstallerCallee(null, "<>z__ReadOnlyList`1", ".ctor", false, false), "a <>z__ look-alike from another assembly is rejected");
+        Assert.False(IsPermittedInstallerCallee(null, "ReadOnlyList", ".ctor", false, true), "a global-namespace type that is not compiler-generated is rejected");
+        Assert.False(IsPermittedInstallerCallee(null, "<>c__DisplayClass1", ".ctor", false, true), "other compiler-generated global-namespace names are rejected");
+        foreach (var good in new[] { ("System", "String"), ("System.Linq", "Enumerable"), ("System.Security.Cryptography", "SHA256"), ("System.Collections.Generic", "List`1"), ("Hasm.Infrastructure.Installer", "PreservationRules"), ("Hasm.Infrastructure.Installer.Execution", "InstallPorts") })
+            Assert.True(IsPermittedInstallerCallee(good.Item1, good.Item2, "M", false, true), good.Item1 + "." + good.Item2);
+        // negative controls of the scan on real compiled code: every sample is detected, the clean one is not, and a forbidden call reached through a helper is found by the transitive walk (but not by the direct one)
+        foreach (var name in new[] { nameof(InstallerCalleeSample.CallsTheDatabaseDriver), nameof(InstallerCalleeSample.CallsAccounting), nameof(InstallerCalleeSample.CallsTypeGetType), nameof(InstallerCalleeSample.CallsActivator),
+                     nameof(InstallerCalleeSample.CallsDynamicInvoke), nameof(InstallerCalleeSample.CallsAppDomain) })
+            Assert.Contains(CalleesOf(typeof(InstallerCalleeSample).GetMethod(name, AllDeclared)!), c => !IsPermittedInstallerCallee(c));
+        var viaHelper = typeof(InstallerCalleeSample).GetMethod(nameof(InstallerCalleeSample.ReachesNpgsqlThroughAHelper), AllDeclared)!;
+        Assert.DoesNotContain(TransitiveCallees([viaHelper], _ => false), w => !IsPermittedInstallerCallee(w.Callee) && w.Callee.DeclaringType?.Namespace == "Npgsql");
+        Assert.Contains(TransitiveCallees([viaHelper], c => c.DeclaringType == typeof(InstallerCalleeSample)), w => !IsPermittedInstallerCallee(w.Callee) && w.Callee.DeclaringType?.Namespace == "Npgsql");
+        Assert.DoesNotContain(CalleesOf(typeof(InstallerCalleeSample).GetMethod(nameof(InstallerCalleeSample.OnlyPermitted), AllDeclared)!), c => !IsPermittedInstallerCallee(c));
+    }
+
+    [PostgresFact]
+    public async Task The_installer_exemption_is_exact_and_keeps_the_activation_controls_closed()
+    {
+        AssertInstallerExemptionIsExactPure();
+        // activation controls stay closed: the container cannot produce the executors, their ports or their request types (the unwired source-scan tests of the unit project stay as they are)
+        await Start();
+        var provider = factory!.Services;
+        var registered = provider.GetRequiredService<IServiceProviderIsService>();
+        foreach (var type in Infra.GetTypes().Where(t => t.Namespace?.StartsWith("Hasm.Infrastructure.Installer.Execution", StringComparison.Ordinal) == true || t.Namespace?.StartsWith("Hasm.Infrastructure.Installer.Uninstall", StringComparison.Ordinal) == true))
+        {
+            Assert.False(registered.IsService(type), "registered in the container: " + type.FullName);
+            Assert.Null(provider.GetService(type));
+        }
+    }
+
     // the ONLY types named like a plan, epoch or execution that may exist besides the services above: values and one static function (slice E1), allowed by identity
     private static readonly Type[] PureEpochTypes = [typeof(EpochSchedule), typeof(EpochScheduleResult), typeof(EpochOperationPlan), typeof(EpochEntryPlan), typeof(EpochLineagePlan), typeof(EpochRole),
         typeof(EpochContent), typeof(EpochContentResult), typeof(EpochEntryContent), typeof(EpochConsumption), typeof(EpochLayerCreation), typeof(EpochLayerKey), typeof(EpochLayerRemaining), typeof(EpochPositionTotal), typeof(EpochLayerState),
@@ -422,7 +569,7 @@ public class PlanExecutionDisabledTests : JournalTestBase
         var allowed = new HashSet<string> { nameof(CompensationPlanService), nameof(CompensationPlanApprovalService), nameof(CompensationPlanStore), nameof(CompensationPlanBinding), nameof(CompensationPlanInput),
             nameof(StoredCompensationPlan), nameof(CompensationPlanFingerprints), nameof(CompensationPlan), nameof(CompensationPlanResult), nameof(CompensationLine), nameof(CompensationCalculator), nameof(CompensationDateGuard) };
         // slice E1: the pure derivation types are allowed BY TYPE IDENTITY (never by name: a same-named type elsewhere is an offender) and only in the exact shape AssertPureEpochShape pins
-        var offenders = types.Where(t => PlanTypeName.IsMatch(t.Name) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
+        var offenders = types.Where(t => IsUnlistedPlanTypeName(t.Name, t.FullName, t.Assembly) && !allowed.Contains(t.Name) && !PureEpochTypes.Contains(t) && !EpochScopeTypes.Contains(t) && !ExecutorTypes.Contains(t) && !t.Name.StartsWith("DocumentState", StringComparison.Ordinal)).Select(t => t.FullName).ToList();
         Assert.Empty(offenders);
         AssertPureEpochShape();
         AssertEpochScopeShape();
```
