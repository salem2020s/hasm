# Consolidated owner request for the complete LW-BATCH1 assignment (2026-12-15)

ONE package. Nothing below is authorized by this document; each row names the exact artifact or answer needed and what stays fail-closed until then. Local does NOT wait for any row: it builds inert ports and in-memory implementations; Cloud integrates authorized SQL, wiring and registry after intake (no second refresh). Detail packages: `docs/strategy/mig/OWNER-AUTHORIZATION-PACKAGE.md`, `docs/strategy/mig/0055-DESIGN-RESOLUTION.md`, `docs/local-worker/LW-BATCH1-READINESS-MATRIX.md`.

## A. Exact-hash migration authorizations (D-254, one reply per file; none requested until the generator, independent database review and PostgreSQL facts exist)
| # | Artifact | Draft hash today | State | Needed before the request is sent |
|---|---|---|---|---|
| A1 | system 0049 migration-analysis access (`migration-analyst` preset, OQ-2 option a) | `d438ba00...0b4a` | draft header "DRAFT ... NOT authorized" retained (D-641); generator draft | generator + `--check` (protected `tools/schema`), `ApprovedTriggerSwitches` entry (protected), independent DB review |
| A2 | company 0081 reversal dimension guard (PA-3) | `cae71c5a...` | draft | same + measured duration |
| A3 | company 0089 audit upload evidence (V-58, additive partial index) | `bd013e2a...` | draft | locking/duration measured on a validation run |
| A4 | system 0055 DR stores (identity R-1) | `e8705d29...` is VOID if the revised proposal is adopted | design resolved in docs; Opus security review in progress | adopted revised SQL, new hash, independent security review of the final bytes |
| A5 | FX rate source (MIGRATION-REQUEST-1), reservations (MIGRATION-REQUEST-2), recurring template, report designer persistence, stage persistence, cheque forward-fixes | none | NOT drafted | owner questions in section C first |

## B. Protected-file instructions (one consolidated instruction, requested only with the artifacts)
`.github/workflows/backend.yml` `--check` line for the new generators, `ApprovedTriggerSwitches` entry, `tools/schema` generator additions; DP-02 registry lines for Local's PostgreSQL classes (`ControlConfigurationReaderTests` 3, `MigrationReferenceDataReaderTests` 2; header total recomputed at edit time) are covered by the standing DP-02 authorization after intake and independent review, no per-edit instruction.

## C. Owner decisions (genuinely owner-reserved)
1. 0055: names of the three DR custodians; key ceremony; acceptance (or replacement) of the trust-on-first-use first-key registration residual (Opus security review M-2).
2. DP-04 (receivable control account) and D-322 per-company recognition policy: unblocks the production `IAllocatableDocumentTypes` (CX6-PROVIDERS.md).
3. Q-FX-003, Q-FX-006, DP-22 (rate evidence), PHASE-3.18-OPEN-QUESTIONS 1-5: FX schema and the FX run codes.
4. Q-R1..Q-R9 (reservations; Q-R7 interaction with negative stock): reservations schema and costing guard.
5. DP-05, DP-14 (migration stage persistence), OQ-1 of M2b, DP-24 closure.
6. Notification Center scope (`OWNER-2026-12-11-NOTIFICATION-CENTER`), TR-4.6-AUDIT-EXPORT-GOVERNANCE.
7. Q-CASH-005/006 (cheque forward-fix migrations), Q-CHQ-4/5 (cheque policy approval), V-36/V-37 (reconciliation close/reopen design).
8. D-214 gates (DP-11, Q-ACC-001): per-gate explicit instruction after per-gate accounting and security reviews bound to the exact head; required for LW-M28/M29 and posting QA. Never delegated.
9. Preset grants for the new catalogue-only codes (operational presets), each under its own exact-hash authorization; D9 research package; ui-001/win-007 design gates; native Windows/Linux/Tauri evidence on the owner machine.
10. Licensing activation blocker D-569 stays until High/Medium findings are resolved and an independent exact-head re-review exists.

## D. What the owner does operationally
The refresh commands (`LW-BATCH1-REFRESH.md`) and keeping the console log of Local's first long run (see `EXECUTION-STOP-RCA-2026-12-15.md`).
