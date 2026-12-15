# LW-V3 plan (initial eligible tranche)

Task: LW-V3. Base HEAD at start: c73d06c20e1d9c54bc91c9dd43c542b78846b0a4, clean tree. Pinned Cloud parent 2187a07a; V3 planning source 27b0904f. V2 work is already in this base; no V2 commit is replayed.
Docs read: TASK.md, V3-EXECUTION-LEDGER (72 IDs), V3-AUTONOMOUS-EXECUTION, V3-UI-REMEDIATION, V3-V2-INTAKE-RECONCILIATION.
The ledger is planning context, not permission. Write scope is the kit allowlist only. No push, no network, no real install/backup, no PG.

Order: V3-I01 Linux package (T-LNX-001/004) -> V3-I02 scheduler (T-PRT-002) -> V3-I03 cost statement (T-INV-010) -> V3-I04 picker remediation (T-UI-002/003/004/006 residual) -> V3-I05 operations guide (T-QA-007).
All other ledger rows are BLOCKED: not in the initial allowlist (see STATE.md).

Environment finding: the workspace is not restored (no obj/ directories), so `dotnet test --no-restore` prints a trivial build line and runs no tests. See NEEDS.md N-1.
