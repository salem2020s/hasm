# Q-L22 STATUS

| Field | Value |
|---|---|
| Work item | Q-L22 (OS slice of the four install-transaction ports) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-l22-install-os-ports |
| Starting commit | local/q-l20-install-transaction (STACKED: depends on Q-L20's Cloud review; contains Q-L20 and Q-L8) |
| Functional scope | Windows adapters for IInstallFileSystem, IAclApplier, IServiceController (incl. IsRunning/Current/Start), IInstallJournal over the Q-L8 seams (WinFileSeam, WinServiceSeam, Win32Fs, IWinFs/IWinServices); fake-seam unit tests per guarantee, Windows-guarded native tests in %TEMP%. Nothing registered or wired. Real service creation NOT RUN (needs admin). |
| Shared-file reservations | src/backend/Hasm.Infrastructure/Installer/Windows/** ; tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/** ; docs/evidence/queue/Q-L22-* |
| Start UTC | 2026-12-17 |
| Status | DELIVERED |

## Delivered

Branch `local/q-l22-install-os-ports` (stacked on `local/q-l20-install-transaction`). Nothing registered, wired or changed outside `Installer/Windows/**`, the tests of that folder and these docs; no new package; no protected file.

### What exists (`src/backend/Hasm.Infrastructure/Installer/Windows/`)
- `WindowsInstallFileSystem` (IInstallFileSystem + IExistingAreaProbe): probe is null when uncertain (denied, busy, relative or UNC path, resolved location differs, listing failed); top-down ancestor reparse check; create-NEW by handle (verified, removed again if wrong); overwrite only of a plain file by handle (write at 0, then truncate, then flush); remove by handle so a link is removed, never its target; size-capped reads (null above the cap). No directory move (not in the port; same-volume no-replace rename stays an M1 follow-up).
- `WindowsAclApplier` + pure `WinAclCodec` (IAclApplier + IAclReader): works on a handle of the directory itself (no-follow, location checked), writes owner plus PROTECTED DACL only; read-back is canonical (principals as SID strings, protection flag, inheritance, conservative rights). Anything not a plain allow/deny ACE, a missing owner/DACL or malformed bytes reads as null (fail closed). The codec parses and builds the binary layouts itself with bounds checks (no OS type, so it is tested on every host). Apply refuses files, links, paths below links, unresolvable principals, empty or unprotected plans and inherited entries; nothing is changed then.
- `WindowsServiceController` (IServiceController): virtual account `NT SERVICE\<name>` only, no password parameter exists anywhere in the seam, binary path validated (inside the program root, not the root itself) and quoted; Exists/IsRunning/Current are null unless established (pending states are not guessed); bounded Start; Stop/Unregister reuse `WindowsUninstallOps`. Seam extended: `IWinServices` Create, ChangeConfig, QueryConfig, RequestStart (P/Invoke in the existing style).
- `WindowsInstallJournal` (IInstallJournal): append-only ASCII lines `seq prev payload hash`, chain re-verified on every read and append, only the exact next link accepted, flushed before success, a torn final line ignored and overwritten, any other inconsistency makes the journal unreadable (null) and blocks appends; the constructor refuses a path in the program, config, secrets, data or logs folder; no-follow open with location check.
- Seam extensions (`WinFileSeam`, `Win32Fs`): `WriteAt`, `SetLength`, `ReadSecurity`, `WriteSecurity`, `CreateDirectory`, `List`, `WinAccess.ReadSecurity/WriteSecurity`.

### Resolved question
The service SID is known BEFORE the service exists: `InstallLayout` derives it from the name for the virtual account (`ServiceAccountSid`), and `AclPlan` uses it, so ACLs applied before registration do not depend on name resolution.

### Evidence (all LOCAL EVIDENCE, flock -o, -nodeReuse:false -p:UseSharedCompilation=false)
- Linux `Installer.Windows` filter: 147 passed, 2 skipped (before native tests); `Installer` filter: 604 passed, 5 skipped (the skips are the Windows-only tests).
- Real Windows (`git archive HEAD src tests`, offline restore, `dotnet.exe test`, filter `Installer`): 607 passed, 2 failed on the first run; both failures were the test cleanup (`Directory.Delete` of a junction threw UnauthorizedAccessException and masked the result). Cleanup fixed (rmdir of the link, then the tree); `WindowsInstallOsPortsWindowsTests` re-run on Windows: 3/3 passed (real NTFS: create-new/overwrite/list/junction handling; ACL apply and read-back of a protected DACL for the current user on a temp directory; journal chain, torn tail, tamper, junction). The FULL Windows `Installer` filter was then repeated on head 75d41d54c01b (git archive copy, offline restore, `dotnet.exe test`): 609 passed, 0 failed, 0 skipped (609), including the three native tests.
- Mutation checks (5 mutants, each killed by the Installer.Windows filter): journal next-link check removed; ACL plain-directory check removed; service account check removed; overwrite truncate removed; torn-tail rule changed.
- Full `Hasm.Infrastructure.Tests` (Linux): 8550 passed, 1 failed, 5 skipped (8556). The one failure is the PRE-EXISTING `PhysicalEventSchemaDerivationTests.No_application_code_writes_or_reads_the_physical_event_tables_production_is_inert_until_the_wiring_slices` (Purchasing/SqlGrniReadSession.cs, Q-L21 by agent A); nothing of Q-L22 is involved.
- PostgreSQL via `scripts/test-pg/local-pg-test.sh --class PlanExecutionDisabledTests --class PlanExecutionEpochScopeTests --expect PlanExecutionDisabledTests=4 --expect PlanExecutionEpochScopeTests=8 --workers 1`: 12 passed, 0 skipped, 0 failed, LOCAL PG GATE PASS (the new type and method names do not match the guard regexes).

### Open points for the review (design, not defects hidden)
1. Journal home and ACL: where the journal lives (outside program/config/secrets/data/logs) and who may write it is the caller's decision; the folder ACL is not applied by this adapter. Owner/lead decision.
2. No external anchor for the chain: replacing the whole file with a valid shorter chain is not detected here; no cross-process lock.
3. Overwrite is not atomic (a crash between write and truncate leaves a mixed file); the write-ahead intent journal is the M1 follow-up from Q-L20.
4. The transaction applies ACLs with the derived SID; a non-virtual service account needs `ServiceAccountSid` supplied or it reads as non-compliant (fails closed).
5. Rights are read conservatively (a partial group counts as granted): a stricter policy match may report an over-grant that the OS does not strictly give.

### NOT RUN
- Real service creation, configuration and start (needs administrator rights): fake seam only; `Win32Services.Create/ChangeConfig/QueryConfig/RequestStart` P/Invokes are not exercised on a real SCM.
- ACL apply with SYSTEM/Administrators/service principals on a real folder (needs elevation to set a foreign owner); only the current user on a temp folder.
- Hosted CI; PostgreSQL (not touched by this change).
