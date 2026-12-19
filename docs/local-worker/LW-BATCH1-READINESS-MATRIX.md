# LW-BATCH1 readiness matrix (LW-M15..LW-M29), Cloud lead, 2026-12-15

ANSWERED (canonical): DP-04/05/14 = Q-MIG-001/002/003 ACCEPTED-CONDITIONAL; Q-R1..Q-R9 = Q-INV-005 APPROVED, Q-INV-006 ACCEPTED-CONDITIONAL (D-646), Q-INV-002; Q-FX-001/002 APPROVED, Q-FX-004/005/008 per register (Q-FX-003/006 stay OPEN); Q-CASH-004/5/6 ACCEPTED-CONDITIONAL; Q-SAL-001 APPROVED (D-634, D-637, D-640, D-646, OWNER-CONSOLIDATED-REQUEST.md reconciliation table), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Purpose: for each milestone, what Local can complete from a single refresh base, and what can NOT be delivered in advance. Status vocabulary: AVAILABLE (on `feature/batch-1-2-cloud` now, verified), IN FLIGHT (branch exists, not merged), BLOCKED-OWNER, BLOCKED-AUTH (needs exact-hash/protected authorization), NOT BUILT. Nothing here authorizes SQL, a gate or a grant. Source facts: `LW-BATCH1-RECONCILIATION.md` (D.1, C.4-C.6) re-verified against the branch head recorded below. Items marked IN FLIGHT must be merged before the base is built; the matrix is final only when none is left.

| Milestone | Source code / contracts | Permission codes | Schema | Tests / validation | Completable by Local from the base alone? | Residual (cannot be advanced now) |
|---|---|---|---|---|---|---|
| LW-M15 reserves R-2/R-3 | AVAILABLE | n/a | n/a | AVAILABLE | YES (V-1) | none |
| LW-M16 screens | AVAILABLE: routes wired (D-638), SP-1/2/3 merged (T-UI-009); 13 report contracts | receivables/cheque view codes: in no preset (catalogue exists) | n/a | design gates open (owner) | YES, one screen per unlock, V-2 | statement source 501 `statement_source_not_registered` is a valid gated screen; production statement source NOT BUILT (Q-PT-4) |
| LW-M17 | open-items export / negative-stock inert; codes D-637/D-638 AVAILABLE | AVAILABLE | n/a | N-2 (COGS), N-4, N-5 remain recorded | PARTLY: wiring and the 4.6 audit export need Cloud wiring (CU-9) and owner governance | N-2 D-214 closed; N-4 owner TR-4.6-AUDIT-EXPORT-GOVERNANCE; N-5 owner Notification Center scope |
| LW-M18 M-B | AVAILABLE; Q-QA-004 lead confirmation DONE (INTEGRATION-STATUS) | n/a | n/a | n/a | YES (V-3) | M-A remainder gated by OQ-A, D-471, D-529 (owner/Cloud design) |
| LW-M19 M-A | Local readers/runner; production context reader: IN FLIGHT (`claude/cx6-providers`, review running) | `company.migration.analyze`: AVAILABLE (D-639, merged) | system 0049 draft + generator draft; NOT authorized (exact hash owner) | PG facts need `backend.yml` registry lines (CX-2) | YES for code; endpoint stays inert until 0049 is authorized | `IAllocatableDocumentTypes` stays empty (D-322 per-company policy, DP-04 OWNER) |
| LW-M19 M-B/M-C | Local in-memory | closing.approve, reservation codes AVAILABLE; FX run codes: IN FLIGHT (`claude/cu1-codes-2`) | FX (MIGRATION-REQUEST-1) and reservations (-2): NOT BUILT, owner DP-22 / Q-FX-003/006 / Q-R1..R9 | in-memory only | inert work only | schema + costing guard: BLOCKED-OWNER then BLOCKED-AUTH |
| LW-M20 M-C | AVAILABLE | n/a | n/a | n/a | YES (V-4, named amendment) | none |
| LW-M20 M-D | needs LW-M15 integrated (CX-3) | n/a | n/a | n/a | AFTER intake | intake fold of Local branch |
| LW-M20 M-E/F | AVAILABLE, P-21 reservation recorded | n/a | n/a | Linux validation NOT VERIFIED (owner machine) | YES | M-G needs T-UPD-002 (Batch 2, NOT BUILT) |
| LW-M21 | print sources, allocation read, C1b wiring AVAILABLE | allocation codes AVAILABLE; per-family print: IN FLIGHT | 0075 exists; template migration NOT authorized | n/a | PARTLY: ports/in-memory (lead amendment V-8) | schema BLOCKED-AUTH |
| LW-M22 | sales/purchasing ports exist | IN FLIGHT | T-PUR-001 0077 absent | n/a | partly | M-G tracked items: needs T-SAL-001 integrated (D-640) |
| LW-M23 | cheque/FX arithmetic AVAILABLE | cheque write/settle/stop: IN FLIGHT | forward-fix migrations (0071) NOT drafted | posting QA needs D-214 | partly (ports) | BLOCKED-OWNER Q-CASH-005/006 |
| LW-M24 | stage/readers | migration prepare/apply codes: IN FLIGHT | stage persistence NOT drafted; 0049 NOT authorized | n/a | NOT recommended | owner DP-04/05/14 |
| LW-M25 | recurring engine, run ledger 0073 AVAILABLE | IN FLIGHT | template migration NOT authorized | n/a | in-memory scheduler port (A-M25a) | schema BLOCKED-AUTH |
| LW-M26 | bank reconciliation, recurring, print designer, allocation read wired | AVAILABLE | report designer persistence NOT BUILT | n/a | partly (gated designer state) | V-36/V-37: no reconciliation close |
| LW-M27 | cheque alerts, inbox routes wired | AVAILABLE | n/a | n/a | cheque alerts only | purchasing/sales/FX/cheque write/inter-branch alerts BLOCKED |
| LW-M28 / M29 | NOT BUILT | n/a | n/a | needs supported test-only D-214 composition: NOT EXISTING | NO | requires per-gate accounting + security reviews and the owner's explicit instruction per gate (never delegated) |

## Unavoidable sequential dependencies (cannot be resolved in advance)
1. Every exact-hash SQL authorization (system 0049/0055, company 0081/0089, FX, reservations, template, stage): the owner replies per file after the generator, independent database review and hash exist. Least disruptive solution: Local never needs these in its workspace. Local builds inert ports against in-memory implementations; Cloud integrates the authorized SQL, the wiring and the registry on `feature/batch-1-2-cloud` after intake. No second refresh is required for them.
2. D-214 gates (LW-M28/M29, posting QA): owner-reserved by design; stay fail-closed. Local records them, never builds around them.
3. Local's own commits (LW-M15 etc.) must be folded by Cloud (intake, P-12) before LW-M20 M-D; this is Cloud work after the refresh, not a Local prerequisite.
4. Owner decisions (consolidated in `docs/strategy/mig/OWNER-AUTHORIZATION-PACKAGE.md`).

## Open before the refresh base is built
IN FLIGHT items above, the PostgreSQL subset run (shard failures), independent reviews of cx6 and 0055, CX-2 registry lines. This matrix is revised, not reissued, as each lands.
