# Q-L8 STATUS

- Work item: Q-L8 (installer Windows OS-slice adapters, revised 2026-12-17)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L8 implementer agent under the Local lead
- Working branch: local/q-l8-installer-os-slice
- Starting commit: d7e04ea9576cc75835033b67fcd5c60b445d1e04 (origin/feature/batch-1-2-cloud)
- Functional scope: handle-based Windows adapters for the two reviewed head ports IUninstallOps (UninstallPlanner.cs) and IInstallConfigFiles (InstallSettingsBuilder.cs); OS calls behind injected seams; Linux fake-seam unit tests; Windows-guarded integration test (evidence only). No plan execution enabled.
- Shared-file reservations: none. NEW files only under src/backend/Hasm.Infrastructure/Installer/Windows/ and tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/
- Start (UTC): 2026-12-17T02:09Z
- Status: ACTIVE

## Duplicate check (done before implementation)
- git grep IUninstallOps / IInstallConfigFiles on the start commit: implemented only by test fakes (tests/unit/Hasm.Infrastructure.Tests/InstallerOps1CTests.cs: Files, HookFiles, Fs). No production implementation.
- src/backend/Hasm.Infrastructure/Installer has no Windows folder and no OS adapter (AclAllowList, AclPlan, ExistingFolderGate, InstallLayout, InstallSettingsBuilder, LayoutCheck, PostgresPreflight, PreservationRules, PreservedSet, SettingsContentGuard, UninstallPlanner, WindowsPathRules). Q-C9 (C22/C25) integrated code provides planners and ports only, not equivalent adapters.
- Conclusion: no equivalent exists; implement.
