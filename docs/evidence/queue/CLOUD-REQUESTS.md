# Queue Cloud requests (Local, branch local/q-l3-linux-validation)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L3-1 | T-LNX-006 | Run the real-API part of the Linux validation where a sanctioned throwaway PostgreSQL exists (Cloud VM wrapper or the owner's real Linux host): install the built package as root, `check-postgres.sh` against the throwaway server, start `hasm-api.service`, run `scripts/linux/V3-health-smoke.sh` and `curl /api/v1/health/ready`, `nginx -t` on the filled template | `docs/runbooks/linux/INSTALL.md` steps 2-7 | Local has no sanctioned entry that starts the API against a throwaway cluster (local-pg-test.sh runs test classes only; root and hand-started clusters are forbidden), and nginx is absent |

## Q-L8 (branch local/q-l8-installer-os-slice)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L8-1 | Q-L8 | DI/Admin wiring decision: the adapters are NOT registered anywhere and plan execution stays disabled. When Cloud enables execution, construct `new WindowsInstallConfigFiles(new Win32Fs())` and `new WindowsUninstallOps(new Win32Fs(), new Win32Services(), layout.ServiceName)` (namespace `Hasm.Infrastructure.Installer.Windows`) in the Admin composition. | `src/backend/Hasm.Admin/Program.cs` (and DI), not touched | Cloud-owned wiring; execution enablement is a Cloud/owner decision |
| Q-L8-2 | Q-L8 | Independent security review (Opus) of the OS slice: no-follow handle opens, resolved-location check via GetFinalPathNameByHandle, delete-by-handle (FileDispositionInfo) of links, create-new race handling, P/Invoke signatures and struct sizes, SCM rights used (connect; query/stop/delete per call). | `src/backend/Hasm.Infrastructure/Installer/Windows/*.cs` | new native-adjacent code; Windows evidence is a non-elevated run on one host only |
| Q-L8-3 | Q-L8 | Decide the remaining OS ports of the branch design that this item did not cover (ACL apply/read, journal storage, atomic directory rename, program-file create/overwrite): none exists in head ports, so nothing was built. | `docs/evidence/lw-m12/M-D/NEEDS.md` items 2, 5, 7 | out of the revised Q-L8 scope (two reviewed head ports only) |
| Q-L8-4 | Q-L8 | Elevated / real-service validation is NOT RUN: StopService/UnregisterService against a real installed test service, and delete under locked files or AV interference. Needs an owner-authorized elevated Windows run with a dedicated disposable service. | guarded tests in `tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/WindowsInstallAdaptersWindowsTests.cs` | the guarded run used only a non-existent service name |
