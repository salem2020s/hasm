# Design backlog reconciliation: C5 to C9 (and C10 onward) against the current tree

Status: documentation only, Cloud design authority (analysis, no product code, no design approval). Base: `origin/feature/batch-1-2-cloud` @ `056470aee`; backlog revision 5 (`origin/claude/design-clearance-4b`). Verification level: SOURCE-LEVEL (file reads and grep of the checked-out tree). No build, test, browser or PostgreSQL was run. Anything not read from source is marked NOT VERIFIED. Nothing here decides an accounting rule, permission code or route: every code and route below is quoted from source. `docs/COORDINATION.md` is not touched.

## 0. Headline corrections to the backlog (rows C5 to C9 are stale in several places)
| # | Backlog statement (rev 5) | Verified today | Evidence |
|---|---|---|---|
| S-1 | C5: "write/settle/allocation routes DO NOT EXIST" | Cheque write routes EXIST: `POST /api/v1/company/cheques` and `POST /api/v1/company/cheques/{id}/transitions`; allocation writes are mapped. All answer 501 while the gate is closed (`cheque_writes_not_enabled`). | `Hasm.Api/Company/ChequeWriteEndpoints.cs:40-43,47-48`; gate registered CLOSED `:21`; `Program.cs:163,215` |
| S-2 | C5: "inter-branch mapping answer OPEN" and contract "NOT WIRED" | Inter-branch clearing-balance READ route is wired; the AR-35/P11 account mapping stays owner-open. The contract file header still says NOT WIRED (stale). | `Program.cs:207`; `InterBranchEndpoints.cs:30-31`; `docs/api-contracts/inter-branch-clearing-balance.md:3` (stale) |
| S-3 | C6: "designer write routes NOT mapped (company 0078 unauthorized)" | Designer routes are MAPPED (definitions, designs list/get, save, new version, share, disable, run, export) through `MapHasmReportEndpoints`. Migration `0077_company_report_designer.sql` is in the tree (0078 is now stock reservations). BUT no production composition registers `SqlReportDesignStore` (grep finds no registration), so every route answers 501 `report_designer_not_enabled` for a permitted caller. | `ReportDesignerEndpoints.cs:54-66,43,74`; `OperationalReportEndpoints.cs:31-33`; `Program.cs:208`; migration dir listing |
| S-4 | Numbering "0078 designers, 0081/0082/0083" | Company migrations 0001-0082 are in the tree (0076 supplier-invoice clearing register, 0077 report designer, 0078 stock reservations, 0079 recurring template, 0080 reversal dimension guard, 0081 FX rate sources, 0082 audit upload evidence). System migrations end at 0048. 0083-0087 and system 0049-0055 are NOT in the tree (drafts / design inputs). Whether each of 0076-0082 carries a recorded owner exact-hash authorization: NOT VERIFIED here (authorization packages r2-r8 are "reconciliation records, not authorizations": `docs/strategy/mig/final/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r8.md:3`). | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/`; `.../SystemDatabase/Migrations/`; `docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md:5,18-35` |
| S-5 | C9: "licence status route PROPOSED" | Still true: contract says "no endpoint exists"; `Hasm.Api` has no licensing route. | `docs/api-contracts/licence-status.md:3`; grep of `Hasm.Api` for a licence route: none |
| S-6 | C9/row 13: security-notice inbox | READ routes are WIRED (`GET /api/v1/me/security-notices`, `/unread-count`); no api-client method and no page; write side and mark-read not built. | `Preferences/SecurityNoticeEndpoints.cs:18-20`; `docs/api-contracts/security-notices.md:3`; no `securityNotice` in `packages/api-client/src/index.ts` (grep) |
| S-7 | C5/C8 read pages | Cheques and Receivables ARE routed in the shell (`App.tsx:136-137`, menu `:234-235`), Exchange Rates routed (`:122`, menu `:212`). But the codes `company.cheques.view`, `company.receivables.view` are in NO preset role, so no non-owner user can reach them today. | `PermissionCatalog.cs:204,207,525-526,546` |
| S-8 | `REGISTERED_SCREENS` | Still EMPTY (C1 not implemented). | `apps/web/src/screenRegistry.tsx:33` |
| S-9 | Role administration (row 16) "no role page exists" | Backend role/member/assignment routes exist (`access.roles` catalog entry). Frontend api-client has ONLY `listAccessRoles` (read). No role page. | `Access/AccessEndpoints.cs:85-95`; `PermissionCatalog.cs:82`; `api-client/src/index.ts:1214` |

## 1. C5 Cheque and receivable write/settlement; inter-branch screens
| Aspect | Finding |
|---|---|
| Status | PARTIALLY executable. Read lists BUILT and routed; write designs can be authored now; no write UI can be exercised (gate closed). |
| Real evidence | Read: `ChequeReadEndpoints.cs:32-35` (list, due-soon, detail), `ReceivablesReadEndpoints.cs:34-36` (open-items, ageing); api-client `index.ts:1522-1526`; pages `apps/web/src/pages/chequesReceivables/{Cheques,Receivables,readViews}.tsx`. Write: `ChequeWriteEndpoints.cs:40-43` (register, transition); body `RegisterBody`/`TransitionBody` `:36-37`; closed gate `ClosedChequeWriteGate` `:21`. Permissions: `company.cheques` {View, Register, Transition} branch scope `PermissionCatalog.cs:204`; register/transition codes are in `Cu1Codes` (catalog-only, in no preset: `:530`). Allocation writes: `LocalWork/AllocationEndpoints.cs:39-42` (501 while gated). Cash vouchers/transfers (full lifecycle) `CashVoucherEndpoints.cs:35-43`, `CashTransferEndpoints.cs:33-41`; pages `CashVouchers.tsx`, `CashTransfers.tsx` exist. |
| Governing designs | `PAGE-PATTERNS` PP-2/PP-7/PP-12 (rows 6a, 6b, 9, 27 at `docs/strategy/design/PAGE-PATTERNS.md:41,62`); `DS-17` (allocation host); `docs/api-contracts/cheques-receivables-read.md`, `cheque-report.md`, `lw-allocation-writes.md` (header says UNMAPPED: stale, see C34-DOC). No approved Codex screen design for cheque write/settle (DESIGN-GAP-INVENTORY row 9: list views A, write M). |
| Executable now (design-only / pure) | (a) Cheque register dialog and transition dialog design from the REAL request bodies and state set in `ChequeWriteEndpoints.cs` and the cheque state machine in `Hasm.Infrastructure` (state names to be read from source by the clearance author; NOT VERIFIED here). (b) Pure TS helpers: cheque transition-availability table, amount/date input builders (`Amount()` accepts decimal-point text up to 40 chars; `Day()` `yyyy-MM-dd`: `:50-54`), refusal-code to message map for the 501/403/404/412/428 order stated at `:30-33`. (c) api-client write adapters (new files) behind the closed gate, tested with the fake transport. (d) Receivables ageing/open-items already built: only fidelity re-check. |
| Blocked | D-214 posting gate closed (cheque write 501); preset grants for `company.cheques.register/transition` and `company.cheques.view`/`company.receivables.view` (Sitting A, owner); Q-CASH-005/006 re-presentation and outgoing Returned/Stopped need migration 0083 (draft `docs/strategy/mig/design-inputs/0083-cheque-represent-outgoing-states.md`, not in tree, owner exact-hash authorization); inter-branch mapping AR-35/DP-07/P11 (owner). No stop/settle-approve permission code exists (`PermissionCatalog.cs:203` comment: owner questions). |
| Owner questions | OQ-C5-1 Preset grants for cheques/receivables codes (who gets register vs transition). OQ-C5-2 Q-CASH-005/006 state set for re-present and outgoing return/stop (migration 0083). OQ-C5-3 P11 inter-branch clearing-account mapping and approver. OQ-C5-4 Settle/stop approval permission (no code today). All already registered; none new. |
| Recommended order | Author C5 as CONDITIONAL clearance (same shape as C4): read-side fidelity items now, write dialogs specified but HELD behind gates G-A.. (gate opened, preset grants, 0083 if re-present is in scope). Rank 3 below. |

## 2. C6 Report designer and print template designer (DS-09, DS-10)
| Aspect | Finding |
|---|---|
| Status | PARTIAL backend (routes mapped, store not composed), list pages built, designer screens ABSENT. |
| Real evidence | Designer routes `ReportDesignerEndpoints.cs:56-66`; DI of the service `:28-35` resolves `IReportDesignStore` only when registered, handlers answer 501 otherwise (`:43,74,106-113`); implementations exist (`ReportDesignStore.cs:65` in-memory, `Sql/SqlReportDesignStore.cs:16`) but no production registration found (grep). Catalog `company.reportdesigner` {Design, Run, Share} privileged company scope `PermissionCatalog.cs:232`; codes in `Cu1Codes` (no preset: `:530`). Print templates: routes `PrintTemplateEndpoints.cs:27-35` (list, create, get, version, check, publish, retire, reactivate), print `PrintEndpoints.cs:22-23`, standard templates `Program.cs:212`; migration `0075_company_print_templates.sql` in tree; api-client adapter `packages/api-client/src/lw/ops/printTemplates.ts` (+ test); designer api-client adapter: ONLY the route constant `lw/routes.ts:85` (no ops file). Pages: `Lw26/report-designs/ReportDesignsPage.tsx` (list), `Lw26/print-library/{PrintLibraryPage,StandardTemplatesPage}.tsx`. |
| Governing designs | `DS-09-REPORT-DESIGNER.md`, `DS-10-PRINT-TEMPLATE-DESIGNER-AND-PREVIEW.md`, PP-13, PP-2, PP-7; contracts `report-designer.md`, `print-templates.md`, `print-sources-{commercial,operations}.md`. Labelled derived (no approved Codex screen design). |
| Executable now | (a) Re-validate DS-09/DS-10 against the real route set (the backlog premise "routes NOT mapped" is false for the designer; refresh the specs' status lines). (b) api-client designer ops adapter (new file, mirror of `printTemplates.ts`) and pure helpers (design JSON model builders, 70,000-byte body limit `ReportDesignerEndpoints.cs:43`). (c) Print template editor design with the check/publish/retire/reactivate flow, fully specifiable against mapped routes. (d) Shared print preview design. |
| Blocked | Designer: production composition of a real store plus audit (`SqlReportDesignStore` registration) is a backend/Cloud decision; codes `company.reportdesigner.*` in no preset (owner Sitting A). Authorization record for migration 0077 / 0075: NOT VERIFIED. Print template write codes: not re-verified here (NOT VERIFIED). |
| Owner questions | OQ-C6-1 preset grants for designer Design/Run/Share (Q-RPT-005 already decided as privileged; grants not). No new question. |
| Recommended order | Rank 2 (immediately startable as a clearance): both are API-complete enough for a full design; ship gate = backend store composition + preset grant. |

## 3. C7 Purchasing, Sales/tracked lines (DS-02, DS-03)
| Aspect | Finding |
|---|---|
| Status | ABSENT UI; backend partial. |
| Real evidence | Commercial routes mapped `Program.cs:168` (`MapCommercialEndpoints`) and `:182` (`MapCommercialAccountingEndpoints`), tracking `:179`, reconciliation `:205`, document flow `:218`; migrations 0066 purchase accounting mapping, 0067 receipt valuation, 0068 sales foundation, 0076 supplier-invoice clearing register, 0056-0063 tracking. `CommercialDocuments.tsx` is the only frontend commercial page and is reserved (row 215 / RM-7c-7 per C4 clearance). Contracts `purchase-documents.md`, `purchase-accounting.md`, `sales-documents.md` (header "inert"), `tracking-reassignment.md`, `expiry-correction.md`. |
| Governing designs | `DS-02-PURCHASING.md`, `DS-03-SALES-AND-TRACKED-LINES.md`, PP-1/PP-4, `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md`, `docs/PHASE-3.8C-DESIGN.md`. |
| Executable now | Reconcile DS-02/03 line-by-line with the mapped commercial route table and current `CommercialDocuments.tsx` (read-only analysis); pure helpers for tracked-line entry (lot/serial/expiry validation expressed from the contract); GRNI report page design if the report producer exists (NOT VERIFIED; grep `GRNI` before authoring). |
| Blocked | D-214 closed (document posting inert); Q-SAL-004 contract; D3 owner decision (tracked-item sales are Release 1: `docs/INTEGRATION-STATUS.md:483`) needs the sales backend slice; the `CommercialDocuments.tsx` Codex reservation (UI-MOD-BATCH-1). |
| Owner questions | None new. OQ-C7-1 (already registered): activation of D-214 for purchasing/sales posting. |
| Recommended order | Rank 5: reconciliation delta of DS-02/03 only; no new screen clearance until routes are exercisable. |

## 4. C8 FX closing-rate confirmation, revaluation, differences
| Aspect | Finding |
|---|---|
| Status | Exchange-rate master BUILT; everything else ABSENT in the API. |
| Real evidence | Routes `ExchangeRateEndpoints.cs:19-23` (overview, history, resolve, enter); page `ExchangeRates.tsx:103` and api-client `index.ts:1600-1605`. Domain services exist without routes: `ClosingRateConfirmation.cs`, `FxClosingRateResolver.cs`, `MasterFxClosingRateReadService.cs`, `MasterFxRemeasurementPreparation.cs` (grep shows NO match in `Hasm.Api`: no HTTP exposure). Catalog: `company.exchangerates.closing.approve` `PermissionCatalog.cs:222`, `company.fxrevaluation` {Request, Approve} `:229`, `company.fxclassification.configure` `:230`; the first is in `PermPrereqCodes` (`:531`), the latter two in `Cu1Codes` (`:530`): no preset. Migration `0081_company_fx_rate_sources.sql` merged (four tables: rate kinds, sources, sourced rates, classification; its header states the revaluation run, carrying-value and settlement-difference tables are NOT in it). No `api-contracts` file for FX closing/revaluation (Gap inventory row 10). |
| Governing designs | PP-11/PP-4 (derived), `docs/PHASE-3.18.md` section 6 and F10, `docs/strategy/mig/0082-FX-RESOLUTIONS.md`, `FX-CLOSING-RATE-RECONCILIATION-2026-12-15.md`, `FXQ-6-RESOLUTION-2026-12-15.md`. |
| Executable now | Design of the closing-rate confirmation (maker-checker, PP-6) and the revaluation preview/approval from the domain service signatures plus `PHASE-3.18.md` s6; requires reading the service inputs/outputs first (NOT VERIFIED here). An API contract PROPOSAL for Cloud backend (routes (c)-(f)) is a legitimate Cloud design deliverable. Pure helpers: rate/amount formatting only through existing exact-decimal utilities. |
| Blocked | No HTTP routes; no contract; revaluation run/carrying-value tables need further migrations (FX-1, FX-4 slices (d), (e)) and D-214; Q-FX-008 and Q-FX-006 (exchangeability, several official rates: no code) open with owner; presentation-currency translation FX-5 out of scope. |
| Owner questions | OQ-C8-1 Q-FX-008 (backlog), OQ-C8-2 Q-FX-006 (external legal source evidence). Registered already. |
| Recommended order | Rank 6: after the routes/contract exist. A contract proposal can start now but is Cloud backend work, not a UI clearance. |

## 5. C9 Licensing, update, migration wizard, installer wizard, security-notice inbox, role administration
| Sub-item | State and evidence | Executable now | Blocked by |
|---|---|---|---|
| Licensing screens (row 11) | No route (`licence-status.md:3`); backend projection `Hasm.Infrastructure/Licensing/*` (verifier, allow-list) exists; D-569 blocker; migration system 0055 (status_token) is LAST and gated | Banner/status-page design from the contract JSON shape (`licence-status.md`: model, state, capability, limits, usage, notices) as a proposal | D-569 (owner), L6 endpoint slice, system 0055 |
| Update (row 12) | CLI only (`docs/PHASE-4.4.md`), no HTTP contract; Tauri updater not verified (NOT VERIFIED) | none beyond a UI-contract request (T-UPD-003) | T-UPD-003 contract |
| Data migration wizard (row 14, DS-14) | Only template routes mapped (`MigrationTemplateEndpoints.cs:23-24`, `Program.cs:206`); analysis endpoint class exists but NOT mapped (`lw-migration-analysis.md:3` "NOT WIRED"; no `Map...Analysis` in `Program.cs`); stage SQL (0084/0086) not in tree; catalog `company.migration` {Analyze, Prepare, Approve, Apply, Accept} `PermissionCatalog.cs:218`; Revision 5 lab = approved DIRECTION for the ten-step flow (`DS-14` s2) | Read-only pilot design is already DS-14; a delta review against the final `ImportWizard` plus template-download step (templates ARE wired) | Owner topic R5-OD3, analysis route mapping, M4b SQL (0084) authorization |
| Installer/first-run wizard (row 15, DS-15) | `DS-15` exists, Revision 6 INSTALLER-LANGUAGE-PLAN approved concept; frontend language step design is shared-frontend work | First-run language step (DS-15 s1) is design-complete against Revision 6; implementation is Local/Codex | Installer review (Q-L8 BLOCKED per `COORDINATION.md:337`), T-WIN-002/004 |
| Security-notice inbox (row 13) | Read routes WIRED (`SecurityNoticeEndpoints.cs:18-20`), contract `security-notices.md`; Codex branch `origin/codex/privileged-approval-read-design`; no api-client or page | api-client read methods (new file) and inbox page design on the shell indicator; bilingual texts come from the server catalog (`textAr/textEn`) so no new strings are invented | Mark-read GRANT (D-597, V-40) and notice writers not built; privileged-approval inbox needs the Codex read design merged |
| Role administration (row 16) | Backend list/create/set-permissions/deactivate/members/assignments routes (`AccessEndpoints.cs:85-95`; MFA-fresh policy on writes `:87-88,91,94,98`); frontend read method only (`index.ts:1214`); catalog `access.roles` `PermissionCatalog.cs:82` | Full role/permission matrix page design (PP-2/PP-5/PP-6) against REAL routes: the premise "no page exists" is true but the backend is complete; the design can start now | Preset roles (Sitting A, D-254 pattern, `docs/INTEGRATION-STATUS.md:344`); privilege classification display rules (privileged resources) need the preset plan `X4-PRESET-ROLES-PLAN.md`; no owner decision needed for the screen shape |
Owner questions (all pre-registered): D-569 licensing activation; R5-OD3 migration pilot scope; Sitting A preset grants; Q-UPD-001/Q-IDN-005 trust model for update/identity. None new.
Recommended order inside C9: role administration (immediately startable), then security-notice inbox, then migration wizard delta, then licensing/update (blocked), installer (blocked).

## 6. C10 and later (status, from backlog rev 5 plus verification)
| Id | Item | Status today | Evidence / note |
|---|---|---|---|
| C10 | RM-8 residual (F-1..F-6 pins, tab-strip in geometry gate, first-paint re-verification, R5 command remainders) | READY for Cloud design-fidelity review; implementation sits in unmerged `origin/codex/ui-f1-f6` (head `d1dec44d`, 15 commits, per `docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md`); review branch `origin/codex/ui-f1-f6-design-review` exists; `origin/codex/file-import-visual-fixture` hunk already inside it | A branch comparison was NOT run here (head not re-verified). Blockers: protected `known-gaps.json` pin needs the owner label (V-51); RM-8e R5-2b and R5-B3 BLOCKED-by-API; RM-8a-4 cash voucher fit BLOCKED-by-owner (CV-REF) |
| Not specifiable | Backup/restore UI (row 17), offline drafts (row 18), tax screens (row 21), per-user language and Languages admin (rows 23-24) | UNCHANGED; no contract or owner answer found | DESIGN-GAP-INVENTORY rows 17-18; DP-16/DP-25, Q-DSK-001 (`docs/strategy/design/DESIGN-GAP-INVENTORY.md:29-30`) |
| C1..C4 | Cleared (revision 5) | unchanged by this analysis | `REGISTERED_SCREENS` still empty (`screenRegistry.tsx:33`): C1 implementation is the first end-to-end unblocker |

## 7. Parts executable now without waiting for backend (consolidated)
1. Role administration screen design (C9-a) against mapped `/api/v1/access/*` routes.
2. Report designer + print template designer clearance (C6) against mapped routes (premise corrected); ship gate = store composition and preset grant.
3. Cheque register/transition dialog design as a CONDITIONAL clearance (C5), plus pure helpers and api-client write adapters (new files, closed gate).
4. Security-notice inbox design and api-client read methods (C9-b).
5. DS-02/03 delta reconciliation against mapped commercial routes (C7).
6. FX closing-rate/revaluation API CONTRACT PROPOSAL (Cloud backend) so the later UI clearance has a contract (C8).
7. Contract-header corrections: `inter-branch-clearing-balance.md:3`, `lw-allocation-writes.md:3` (already tracked as C34-DOC), designer contract status line.

## 8. Blockers table
| Blocker | Items affected | Owner or other? |
|---|---|---|
| D-214 posting gates closed (cheque write, allocation writes, voucher/transfer posting, document posting) | C5, C7, C8 write paths, C4 | OWNER (activation) |
| Preset grants (Sitting A, D-254) for cheques, receivables, designer, FX, migration, role admin codes | C5, C6, C8, C9 | OWNER |
| Migration exact-hash authorizations not recorded as verified here: 0083 (cheque re-presentation), 0084 (stage persistence), 0085 (runtime INSERT grant), 0086 (evidence retention), 0087 (audit evidence source), system 0049-0055 | C5, C9, C8 (FX-1/FX-4 tables) | OWNER (migration) |
| Production store composition for the report designer | C6 | Cloud backend |
| API routes missing: FX closing/revaluation, licence status, migration analysis (mapping), update | C8, C9 | Cloud backend (+ owner for D-569) |
| Codex reservation `UI-MOD-BATCH-1` (`CommercialDocuments.tsx`, `kit/**`, shell files) | C3/C4/C7 hosts, C1 | Lead (ownership-transfer proposal in progress) |
| P11 inter-branch mapping (AR-35/DP-07); Q-FX-008; Q-FX-006; Q-CASH-005/006; R5-OD3 | C5, C8, C9 | OWNER |

## 9. Ranked next clearances
| Rank | Clearance | Can start immediately? | Why |
|---|---|---|---|
| 1 | C9-a Role/permission administration screen | YES | Backend complete (`AccessEndpoints.cs:85-98`); only a read client exists; no owner decision for the screen shape; unblocks all preset-driven access |
| 2 | C6 Report designer + print template designer (DS-09/DS-10 refresh) | YES (design); ship HELD on store composition + preset grant | Routes mapped; premise corrected; large functional gain once composed |
| 3 | C5 Cheque register/transition dialogs (conditional) | YES (design, pure helpers, adapters) ; ship HELD on D-214 gate + presets + 0083 if re-present is in scope | Routes exist today; read pages already routed |
| 4 | C9-b Security-notice inbox | YES | Read routes wired; needs only api-client methods and design; mark-read held |
| 5 | C7 DS-02/03 reconciliation delta | YES (analysis) | Prevents drift before sales/purchasing posting opens |
| 6 | C8 FX contract proposal then clearance | Contract proposal YES; UI clearance NO | No HTTP routes |
| 7 | C9-c Migration wizard delta (DS-14) | PARTIAL (template step only) | Analysis route unmapped, stage SQL not in tree |
| 8 | C10 Codex `ui-f1-f6` fidelity review | YES (review) | Branch exists; protected pin separate |
| 9 | C9 licensing / update / installer | NO | D-569, T-UPD-003, installer review |

## 10. Items marked NOT VERIFIED in this document
Owner authorization state of each merged migration 0076-0082; presence of a cheque state-machine definition and its state names; GRNI report producer; print-template permission codes; Tauri updater; heads of the Codex branches (taken from `RM-8-READY-2026-12-14.md`, not re-fetched); that `SqlReportDesignStore` is registered nowhere outside `src/backend` (grep covered `src/backend` only).
