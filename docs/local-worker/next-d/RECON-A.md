# LB-MASTER-03-FULL reconciliation, HALF A (Cloud preparation, 2026-12-16)

Scope of this half: T-SEC-005, T-LNX-001..006, T-QA-005..008, T-UI-002..006, and every other Local-capable task found in `docs/strategy/REMAINING-WORK-INVENTORY.md` that is not in half B (T-AR-004, T-RPT-001/002, T-PRT-001/003, T-CDF-004/005 + Notification Center, T-ADM-004/005). Half B is `RECON-B.md`. The integrated table is `RECONCILIATION.md`.

Base for source facts: `origin/feature/batch-1-2-cloud` @ `48e77c73e` (PROVISIONAL package base; see OWNER-LAUNCH). Delivery state read (read only) from `origin/local/lb-next` @ `5f15237460ae4ccb83bb3e3a6cec305f1f501d64`, `origin/local/lb-launch`, `origin/local/LW-V3`. Inventory rows are dated 2026-12-14 and were CHECKED against source below; where a row was not source-checked it says so.

## 0. Findings that change the picture (read first)

1. **LB-MASTER-02-FULL is already delivered on `origin/local/lb-next`** (`5f1523746`, "all 33 slices delivered (LOCAL EVIDENCE)"; `docs/evidence/lb-next/FINAL.md`: 19 new PG classes, 89 tests all executed, 0 skipped, 0 failed; unit project 7920 passed). It is not reviewed and not integrated into the package base. Everything below treats its 33 slices as ALREADY DELIVERED (LOCAL EVIDENCE) and never re-specifies them.
2. **The existing admission checker (`hasm_console_lb_next.py`, `manifest_error`) cannot admit a package outside six backend module prefixes.** It hard-codes `NEXT_IDS = P-REC,P-RPT,P-RES,P-FXS,P-PUR,P-SAL,P-QA`, accepts only exact `.cs` paths under `Recurring/`, `Reporting/Designer/`, `Inventory/Reservations/`, `Ledger/FxRates/`, `Purchasing/`, `Sales/` plus the two test projects, and refuses a manifest unless all seven phases are present (`full LB-NEXT package required`). After 02-FULL, every genuine production residue inside those six prefixes is Cloud-owned, owner-blocked or dependency-blocked (section 3). Therefore a comprehensive, non-artificial 03-FULL cannot pass the unmodified checker. The package is specified in full and validated against the checker with a minimal, documented extension (`CHECKER-EXTENSION.md`, `checker-extension.patch`); the extension is a launcher change that needs the lead's and owner's decision and is NOT applied by this preparation.
3. **Frontend and scripts lanes use the existing LW-V4 mechanism where it fits** (`docs/local-worker/v4/V4-PHASE-MANIFEST.json`, owner scope file, `Invoke-HasmV4OwnerBridge.ps1`): LW-V4-P1 (T-UI-002) and LW-V4-P2 (T-UI-004 part) are already RESERVED-AT-PIN to Claude Local (`docs/COORDINATION.md` rows LW-V4-P1/P2) and are therefore NOT in this package.
4. Several inventory rows are stale against source: T-LNX-001/002/004 say "none exist" but `deploy/linux/*` and `scripts/linux/*` were delivered by LW-M20 (`4102b1465`, 2026-12-15); T-QA-008 says "stale" but was refreshed (`3e5a1aaa3`, `b3bf91560`); most of T-UI-002/004/006 exists as `pages/Lw16`, `pages/Lw26`, `pages/Lw27`.

## 1. Classification of every half A task

Legend: READY (Local may implement now, in this package), PARTIAL (part delivered; the remainder named is READY), DELIVERED, DEP-BLOCKED (named dependency not met; fail-closed or alternate work), OWNER-BLOCKED, CLOUD (Cloud-owned), CODEX, ASSIGNED (reserved elsewhere).

| task | class | evidence | what remains / package treatment |
|---|---|---|---|
| T-SEC-005 | CLOUD / OWNER-BLOCKED (no Local residue) | `docs/strategy/SEC-005-STATUS.md` (D-655): V-25, V-26, V-54, V-55, V-19, F5/F6/F7, L4 DONE with tests; V-58 needs a NEW company migration (individual owner hash authorization R-2); L3 needs the Cloud permission catalog; "Local lows, launcher lows" are in `scripts/ops/local-sdk/**` (protected-adjacent, owner-frozen); Q-SEC-001 protected | Nothing for Local. Not selected. |
| T-LNX-001 | DELIVERED (static) | `deploy/linux/hasm-api.service`, `*.env.example`, `scripts/linux/build-package.sh`, `install-layout.sh` (`4102b1465`); `tests/unit/Hasm.Infrastructure.Tests/Lw20/LinuxDeploymentFilesTests.cs`; `scripts/linux/tests/test-linux-package.sh` | NOT VERIFIED on real Linux (T-LNX-006, owner or Cloud VM). Optional hardening pins (slice M3-LNX-02). |
| T-LNX-002 | DELIVERED (static) | `deploy/linux/nginx-hasm.conf.template`, `scripts/linux/check-postgres.sh` | same |
| T-LNX-003 | CLOUD | route and `Program.cs` reservation | health contract text only (alternate slice M3-LNX-03 drafts the smoke expectations, no route) |
| T-LNX-004 | DELIVERED (static) | `deploy/linux/hasm-tmpfiles.conf`, `hasm-backup*.service/timer` | same as 001 |
| T-LNX-005 | PARTIAL / DEP-BLOCKED | `docs/runbooks/linux/INSTALL.md` states "Upgrade and rollback (M-G) wait for the update contract (UPD-002)"; `scripts/linux/V3-health-smoke.sh` exists (smoke part delivered); upgrade apply engine has `UnbuiltPrerequisites` open (`docs/COORDINATION.md` LW-LB-1) | Runbook and staging-only scripts can be drafted against the recorded contract; the apply path stays fail-closed text. Slice M3-LNX-01 (ALTERNATE, no waiting). |
| T-LNX-006 | OWNER-BLOCKED | pre-merge rule: real Linux server | out of package |
| T-QA-005 | PARTIAL | `src/frontend/e2e-fullstack/specs/e2e-019-preferences.spec.ts` (real API preferences), `e2e-013-journal-reverse-pagination`; no assistance-guide/Learning Mode scenario (`docs/VERIFICATION-BACKLOG.md` V-7) | READY: assistance-guide and Learning Mode persistence scenario (M3-QA-01). |
| T-QA-006 | PARTIAL | 21.8: `CompanyRestoreIsolationTests` (trial path only, `docs/RELEASE1-ACCEPTANCE.md`); 21.9: `src/frontend/apps/web/src/formsMenu.test.tsx` (component level); 21.10: `PhysicalNamingAcceptanceTests`, `OldSchemaRestoreDrillTests`, `PhysicalEventSchemaTests` | READY: 21.9 real-browser scenario (M3-QA-02), 21.10 gap-closure class on the restore path (M3-QA-03). DEP-BLOCKED: 21.8 paid (non-trial) path (restore approvals, T-BKP, Cloud). |
| T-QA-007 | PARTIAL | `docs/user-guide/DRAFT-V3-OPERATIONS-{EN,AR}.md`, `docs/admin-guide/README.md`, `docs/runbooks/linux/INSTALL.md`, `docs/WINDOWS-UPGRADE-*` | READY: drafts for sections that already have final behaviour (backup/restore, operations/alerts); DEP-BLOCKED: licensing, updates (LIC-003, UPD). Sign-off and language review stay Cloud. (M3-DOC-01, 02) |
| T-QA-008 | DELIVERED | `docs/RELEASE1-TRACEABILITY.md` refreshed 2026-12-14/15 (`b3bf91560`, `3e5a1aaa3`, D-657) | Re-refresh belongs to the integration step after 02-FULL and this package merge (Cloud). Not selected. |
| T-UI-002 | ASSIGNED (LW-V4-P1) + PARTIAL | reserved at pin in `docs/COORDINATION.md`; screens exist under `pages/Lw16/**` | not in this package |
| T-UI-003 | PARTIAL | `pages/Lw26/report-designs/**`, `pages/Lw26/print-library/**` exist; designer editors and shared print preview (DS-09, DS-10) absent; `packages/ui` has no OutlineTree/ChartView (SP-5/SP-6 not built; fallbacks specified in `docs/strategy/design/README.md`) | READY with documented fallbacks (M3-UI-03, M3-UI-04); backend routes RPT-006/PRT-001 unwired (Cloud) means real-backend E2E is DEP-BLOCKED. |
| T-UI-004 | ASSIGNED (LW-V4-P2) + PARTIAL | `pages/Lw26/bank-workbench`, `recurring-runs`, `allocation-panel` exist; bank reconciliation session workbench PP-12 G1 OPEN | not in this package |
| T-UI-005 | READY (screens), real-backend DEP-BLOCKED | endpoints exist: `src/backend/Hasm.Api/Company/PurchaseDocumentEndpoints.cs`, `SalesDocumentEndpoints.cs` (route mapping call sites not wired in `Program.cs`: Cloud); no purchasing/sales page under `apps/web/src` or client under `packages/api-client/src`; specs `docs/strategy/design/specs/DS-02-PURCHASING.md`, `DS-03-SALES-AND-TRACKED-LINES.md`; contracts `docs/api-contracts/purchase-documents.md`, `sales-documents.md` | M3-UI-01 (purchasing), M3-UI-02 (sales). Cheque write / receivable settlement screens: DEP-BLOCKED (CASH-005 inert routes), carried as fail-closed screen slice only if contract exists (not selected). |
| T-UI-006 | PARTIAL / OWNER-BLOCKED | exists: `ExchangeRates.tsx`, `pages/chequesReceivables/*`, `pages/Lw16/inter-branch`, `pages/Lw27/cheque-due-alerts`; 3.22 branch screens depend on Q-ACC-010/011 (owner); NC settings screen depends on half B NC S8 | NC settings screen is integrated into half B's NC lane (B owns the contract); rest not selected |
| T-UI-001, T-UI-007, T-UI-008, T-UI-009 | CLOUD / CODEX | inventory exec C | not Local |

## 2. Other Local-capable tasks discovered (exec L or M, not in half B)

| task | class | evidence |
|---|---|---|
| T-INV-003 reservations contract and slices | DELIVERED (adapter and PG proof) / CLOUD wiring | 02-FULL P-RES (M2-RES-05/06), Part B adapter `Master2ReservationMinimumAdapter.cs`; wiring R-M2-02 Cloud |
| T-INV-010 3.8E cost-of-sales statement | DEP-BLOCKED | needs posted COGS (ACC-002 gate, D-214) |
| T-AR-003 credit-limit wiring, statement entry source | CLOUD (wiring, approval seam) | `CreditLimitEvaluator.cs`, `CreditNoteSkeleton.cs` unwired; wiring is Cloud (inventory row exec M, "wire" slices) |
| T-AR-007 branch reports (backend) | OWNER-BLOCKED | Q-ACC-010, Q-ACC-011 |
| T-CASH-002, T-CASH-003 | CLOUD / permission codes (Cloud) | Cheque link service wiring needs codes (inventory column "Y: codes") |
| T-PRT-002 recurring scheduler, template migration | DELIVERED adapters (02-FULL P-REC) / CLOUD scheduler hosting + migration | `Master2RecurringDraftAdapter.cs`, hosted service touches 4.5 host |
| T-PUR-001/002, T-SAL-001/002/003 | DEP-BLOCKED (D-214 closed; engine cost read N-23; Q-S9) | 02-FULL FINAL.md Table 2 (M2-PUR-05, M2-SAL-05 reconciled out) |
| T-SAL-004 | OWNER-BLOCKED (R-1, Q-SAL-004) | inventory |
| T-RPT-006 designer code | DEP-BLOCKED (migration Cloud) | Part B/02-FULL deliver adapters; persistence migration Cloud |
| T-RPT-005, T-RPT-007 | OWNER-BLOCKED | inventory (D1 decision, mixed currency) |
| T-FX-001..004 | CLOUD / OWNER-BLOCKED (migration class B, OA-23) | 02-FULL FINAL Table 2 |
| T-MIG-001, T-MIG-005 | CLOUD migration chain / DEP-BLOCKED | hash generator absent; M7 behind M1..M5 |
| T-QA-001 (E2E for newly wired routes), T-QA-002, T-QA-003 | DEP-BLOCKED | needs RPT-004 wiring and gates opened (Cloud); stays the alternate pool for the next package |
| T-UPD-003 update UI contracts | DEP-BLOCKED | UPD-002 |
| T-ACC-010 attachments drill | CLOUD / owner | 0072 activation |
| T-CDF-002 | CLOUD design, tests Local | design absent |
| T-IDN-004 | CLOUD | key-retire approvals (security) |
| T-WIN-001/007 | CLOUD (real Windows validation) | |

## 3. Residue inside the six admitted module prefixes after 02-FULL

| module | candidate | class |
|---|---|---|
| Recurring | M2-REC-03 | CLOUD (02-FULL FINAL) |
| Reporting/Designer | designer audit adapter, ids 1114..1117 | CLOUD (N-14) |
| Inventory/Reservations | none | all planned items delivered |
| Ledger/FxRates | M2-FXS-01/06 | OWNER-BLOCKED (OA-23) |
| Purchasing | M2-PUR-05 engine issue cost | DEP-BLOCKED (N-23, Cloud costing read) |
| Sales | M2-SAL-05 remainder | DEP-BLOCKED (D-214 closed, N8) |
Conclusion: there is no genuine executable production work left in the six prefixes; any admission through the unmodified checker would be filler.

## 4. Selected for the package (half A)

READY or PARTIAL-with-READY-remainder items, no duplication of delivered or reserved work:
- P-E2E: M3-QA-01 (T-QA-005), M3-QA-02 and M3-QA-03 (T-QA-006).
- P-DOC: M3-DOC-01, M3-DOC-02 (T-QA-007 drafts where behaviour is final).
- P-LNX (alternate pool): M3-LNX-01 (T-LNX-005 staged), M3-LNX-02 (hardening pins), M3-LNX-03 (smoke expectations for T-LNX-003).
- P-UIC: M3-UI-01 purchasing, M3-UI-02 sales (T-UI-005).
- P-UID: M3-UI-03 report designer editor, M3-UI-04 print template designer and shared preview (T-UI-003).
Details: `SLICES-A.md`.
