# Q-L8 STATUS

- Work item: Q-L8 (installer Windows OS-slice adapters, revised 2026-12-17)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L8 implementer agent under the Local lead
- Working branch: local/q-l8-installer-os-slice
- Starting commit: d7e04ea9576cc75835033b67fcd5c60b445d1e04 (origin/feature/batch-1-2-cloud)
- Functional scope: handle-based Windows adapters for the two reviewed head ports IUninstallOps (UninstallPlanner.cs) and IInstallConfigFiles (InstallSettingsBuilder.cs); OS calls behind injected seams; Linux fake-seam unit tests; Windows-guarded integration test (evidence only). No plan execution enabled.
- Shared-file reservations: none. NEW files only under src/backend/Hasm.Infrastructure/Installer/Windows/ and tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/
- Start (UTC): 2026-12-17T02:09Z
- Status: DELIVERED (Linux fake-seam tests and a real-Windows non-elevated run executed; elevated/real-service NOT RUN)

## Duplicate check (done before implementation)
- git grep IUninstallOps / IInstallConfigFiles on the start commit: implemented only by test fakes (tests/unit/Hasm.Infrastructure.Tests/InstallerOps1CTests.cs: Files, HookFiles, Fs). No production implementation.
- src/backend/Hasm.Infrastructure/Installer has no Windows folder and no OS adapter (AclAllowList, AclPlan, ExistingFolderGate, InstallLayout, InstallSettingsBuilder, LayoutCheck, PostgresPreflight, PreservationRules, PreservedSet, SettingsContentGuard, UninstallPlanner, WindowsPathRules). Q-C9 (C22/C25) integrated code provides planners and ports only, not equivalent adapters.
- Conclusion: no equivalent exists; implement.

## Delivered (9 new code files (5 source, 4 test; corrected per review L6), no existing file edited)
- src/backend/Hasm.Infrastructure/Installer/Windows/: WinFileSeam.cs (IWinFs/IWinFileHandle seam, path helpers), Win32Fs.cs (kernel32 P/Invoke, no new package), WinServiceSeam.cs (IWinServices, Win32Services advapi32), WindowsInstallConfigFiles.cs (IInstallConfigFiles + shared delete-by-handle), WindowsUninstallOps.cs (IUninstallOps).
- tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/: FakeWinFs.cs, WindowsInstallConfigFilesTests.cs, WindowsUninstallOpsTests.cs, WindowsInstallAdaptersWindowsTests.cs (WindowsOnlyFact: skipped with a reason off Windows).
- Execution stays disabled: nothing registered in DI or Admin, no existing Installer file, UninstallExecutor, PlanExecutionDisabledTests or signing touched. No refusal codes invented: failures are IOException / UnauthorizedAccess / InvalidOperation (mapped by the existing runner) or the ports' own InstallPartialCreateException / AlreadyExisted.
- Semantics: opens are no-follow on the leaf (FILE_FLAG_OPEN_REPARSE_POINT); the resolved location of the open handle (GetFinalPathNameByHandle) must equal the requested path, else an ancestor link was crossed and the operation refuses; delete is FileDispositionInfo on the handle of the link itself; CreateNew is CREATE_NEW with no sharing, pre-checks ancestors, and if a link appears after the pre-check removes the file it created through it; Exists is false only on a positive not-found; ProbeReparse returns null for a missing/unopenable leaf or ancestor, an unacceptable path or an unverifiable location.

## Executed
- Linux: `flock -o /tmp/hasm-q-heavy.lock dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore -nodeReuse:false -p:UseSharedCompilation=false --filter FullyQualifiedName~Installer` : Passed 502, Skipped 2 (the two Windows-only tests), Failed 0, Total 504. New tests: 49 (47 run on Linux + 2 Windows-only skipped).
- Linux, full project (same flags, no filter): Passed 8371, Skipped 2, Failed 0, Total 8373.
- Real Windows (owner host, .NET SDK 10.0.405, `dotnet.exe`): source copied with `git archive HEAD` of this branch into %USERPROFILE%\AppData\Local\Temp\hasm-q8 (scratch copy, not the owner checkout); `dotnet restore tests\unit\Hasm.Infrastructure.Tests --source %USERPROFILE%\.nuget\packages` (local cache only, no network, succeeded); `dotnet test tests\unit\Hasm.Infrastructure.Tests --no-restore --filter FullyQualifiedName~Installer.Windows` : Passed 49, Skipped 0, Failed 0. The two guarded tests ran and passed on NTFS (create-new exclusive, junction at an ancestor and at the leaf, link deleted without touching target, ProbeReparse facts, not-empty directory refusal, StopService/UnregisterService for a non-existent service name = read-only SCM queries). Not elevated; own temp directories only (removed by the tests).

## NOT RUN
- Elevated / real installed service stop and unregister, deletion under locked files or antivirus interference, long paths, alternate data streams on disk, reparse tags other than junction (symlinks need privilege): not run.
- ACL apply, journal storage and atomic directory rename ports of the unintegrated branch: out of the revised scope, not built.
- Hosted CI, independent review: Cloud.

## Adversarial self-review (findings fixed or recorded)
- TOCTOU between ancestor check and create: closed by the post-create resolved-location check (+ removal of what was created); covered by two fake-seam tests and the Windows test.
- Delete: kind, location and delete all on one handle; no path re-resolution between them.
- Handle leaks: every open is in using; every test asserts zero open handles.
- Recorded limits (not defects): a subst or mapped drive or 8.3 alias makes the resolved path differ and is refused (fail closed); a read-only attribute makes the delete fail (reported as IOException); StopService does not re-query after its very last stop request (times out one poll early).

## Review Lows follow-up (review q-l8-installer-os-slice-review-2026-12-17)
Status: ACTIVE (2026-12-17T09:18:01Z, Local lead; integration merged in at 8778874d3505). Scope: L1 (fake-seam tests for the redundant ancestor/link checks), L2 (Exists PathNotFound test), L3 (StopService: wait while StartPending, send the stop control once), L6 (file-count correction). L4 (POSIX delete disposition) and L5 (explicit DACL, partial-file recovery) are design changes recorded for Windows validation, not changed here. Files: `src/backend/Hasm.Infrastructure/Installer/Windows/**`, its tests, this STATUS.
Result (2026-12-17T09:45:49Z): Status DELIVERED (Lows follow-up; head: the commit carrying this line).
- L3 fixed (`WindowsUninstallOps.StopService`): StartPending is waited for within the bounded polls, and no stop control is sent while the service is starting. The stop control is sent once; ERROR_SERVICE_CANNOT_ACCEPT_CTRL (1061) is treated as "not yet" and repeated on a later poll; any other refusal, and the timeout, fail closed. New constant `ErrorServiceCannotAcceptCtrl = 1061`.
- L1 tests: an ancestor resolved elsewhere without a reparse flag (probe, M3); a leaf resolved elsewhere with every ancestor in place (probe, M4); in CreateNew, an ancestor resolved elsewhere, a junction or a file is refused before any CreateNew open (M5, M9; asserts zero create attempts and nothing at the target). L2 test: Exists with a missing parent returns false (M7). Fake seam additions: `FinalPathOverride`, `StopSequence`, `StopAtQuery`.
- L6: file count corrected above.
- L4 (classic delete disposition: a file held with FILE_SHARE_DELETE stays delete-pending) and L5 (no explicit security descriptor; a crash between create and write leaves a partial file reported as `settings_exists`): NOT changed. Both fail closed today. A change needs a design decision plus native Windows validation (FileDispositionInfoEx POSIX semantics; an explicit DACL once the `config\` ACL slice exists). Recorded as Cloud request rows.
- Tests (executed): Linux `Installer.Windows` 56 passed, 2 skipped (Windows-guarded). Real Windows (owner host, `dotnet.exe` 10.0.405, `git archive HEAD` copy in %TEMP%, offline restore from the local NuGet cache): 58/58 passed, 0 skipped. Mutation: 6 mutants (M3, M4, M5, M7, L3 StartPending wait, L3 stop-once), each fails exactly 1 test.
- Evidence privacy: local user paths in `docs/evidence/queue/**` on this branch replaced with placeholders (as on Q-L4).
