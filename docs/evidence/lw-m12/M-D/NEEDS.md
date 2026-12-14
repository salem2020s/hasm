# NEEDS (M-D, LW-M11 scope)

| Phase | Item | Needed | Done instead | How Cloud can unblock |
|---|---|---|---|---|
| P1/P2 | Real Windows adapters (ACL apply/read, service control, handle-based exclusive create, atomic directory rename) | Windows slice and Windows CI | in-memory fakes only; every Windows behaviour NOT VERIFIED | build `IInstallFileSystem`/`IAclApplier`/`IServiceController`/`IInstallJournal` adapters; run the list below on Windows |
| P1 | `WindowsServiceHost.IsProtectedAncestor` reuse | it lives in Hasm.Api; Infrastructure cannot reference it | `AclPolicy` Ancestor evaluation in the post-check (same E2 rule as data) | move the rule to Infrastructure or call it from the adapter |
| P1 | `LayoutCheck.Run` reuse | it is file/JSON based | `AclPolicy.EvaluateAll` is used for the read-only post-check | none needed |
| P1 | Journal location and anchor | owner/E5 decision (outside preserved dirs; `JournalAnchor`) | `IInstallJournal` port; no anchor supplied (freshness unproven, as `PreservedSet` documents) | decide storage and anchoring |
| P1/P2 | MSI/WiX job, E5 key custody, licensing step, wizard, PostgreSQL bundling, explicit data-removal step (owner Q6) | owner/Cloud (protected workflow, decisions) | not built; no key material and no data-removal path exist (source-scan tests) | owner decisions |
| P3 | `Hasm.Admin` wiring of the support bundle | `Hasm.Admin/Program.cs` is Cloud-owned; `git apply` unavailable here | hand-written `P3/ADMIN-WIRING.patch`, NOT verified by application; no test-expectation change is needed | apply and run Admin tests; decide TR-4.6-BUNDLE-AUDIT-APPROVAL first (the command stops being "no database") |
| P3 | Company list for the bundle | registry call in Admin | patch uses the system scope only | extend the patch with the company registry listing |
| P3 | Runtime-role least-privilege test | existing patterns for a restricted role on the journal | not written (admin credential used in tests) | add a test with the runtime role (it has SELECT on `migration_journal`) |
| P4 | BackgroundService | no `Microsoft.Extensions.Hosting` reference, no new packages | hosted-service-shaped class (`StartAsync`/`StopAsync`) | host wraps it or the package is approved |
| P4 | Alert wiring | host composition (`Program.cs`) | `AddHasmAlertDispatch` not called | see WIRING-REQUEST.md |

## What Windows must verify (later real-adapter slice)
1. Exclusive create-new of directories and files by handle, no reparse traversal, refusal when something exists.
2. Atomic ACL application with owner and inheritance break, and read-back equal to `AclPlan` (`AclPolicy.Evaluate` compliant) for DataRoot, the four areas and the program tree; no CREATOR OWNER/ALL APPLICATION PACKAGES inheritance.
3. Rollback on a real failure at each step leaves the machine as before (including ACLs on directories the run did not create: never changed).
4. Service registration under `NT SERVICE\HASM`, stop/configure/unregister semantics, refusing to start on invalid configuration (E2 log-directory rule).
5. Atomic rename of the program root to `<root>.removed` on the same volume while files are open or locked; behaviour when the rename fails (AV/lock); cleanup of the moved tree.
6. Install-uninstall-reinstall keeps `config`, `secrets`, `data`, `logs` byte-identical on NTFS, including alternate data streams and long paths.
7. Journal storage outside the preserved areas, append atomicity and an external anchor.

## Proposed tracker text (not edited here)
- `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 10 "fail-safe tests for the custom actions": install transaction and uninstall executor orchestration implemented over ports with table-driven fail injection (LW-M12 M-D P1/P2); Windows adapters NOT VERIFIED.
- `docs/PHASE-4.6.md` TR-4.6-BUNDLE-CONTENTS: data source implemented and PostgreSQL-tested (`SupportBundleDataSourceDatabaseTests`); Admin wiring pending patch and TR-4.6-BUNDLE-AUDIT-APPROVAL.
- `docs/PHASE-4.6.md` S6: dispatch worker implemented inert; wiring pending host.
