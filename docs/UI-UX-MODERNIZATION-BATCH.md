# UI-MOD-BATCH-1: HASM Complete UI/UX Modernization Batch (Codex, ONE consolidated PR)

Status: COORDINATION DOCUMENT (docs only; no code). Base commit `5cb22548d9c62cee29be79ee72126758eb7882fb` (origin/main at writing, 2026-12-11). Governing rules: CLAUDE.md sections "Permanent Claude and Codex development collaboration", "Permanent Design Fidelity Governance", "Mandatory UI/UX Design Specification v1.0"; `docs/COORDINATION.md`; `docs/DESIGN-FIDELITY-DOD.md`; `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md` (RM). Nothing here approves, merges or verifies anything. Statuses were read from the repository on the date above; every row must be re-checked against `origin/main` by Codex before work starts (P-5) and a stale row is corrected, not trusted.

## 0. Workflow (Local-First Large-Batch)
One branch `codex/ui-modernization`, one local worktree, many local commits, checkpoint pushes to that branch (no PR, no hosted CI while it is a checkpoint branch), ONE Draft PR opened only when the batch is complete and `REVIEW_REQUESTED` is announced. Fragmented UI PRs are not opened for batch items. An item that turns out to be blocked is recorded and skipped; the batch ships what is verified (a blocked item is a tracker row, not a reason to hold the PR).

## 1. SCOPE (de-duplicated; ID = batch item; Src = source; Status; API = contract needed that does NOT exist on main)
Status vocabulary: NS not started; PART partly (code on main, gap named); BLK-B blocked on backend; BLK-O blocked on owner decision; DEFER-MIG = "UI deferred until the migration is authorized and merged" (backend only on a branch-only DRAFT migration; never build UI on unauthorized schema).

### A. Design-fidelity remediation (no new API)
| ID | Item | Src | Status | New API |
|---|---|---|---|---|
| A1 | UI-REC-1 reconciliation of production vs Revision 3/4/5 + owner decisions; output = prioritised gap list that re-baselines this table | issue 554, COORD | PART (verify what PR 553 delivered) | no |
| A2 | RM-5/RM-8g/RM-8h-M2 unified calculator (D-497): side dock default, floating window, no desktop bottom dock, default position must not cover entry fields (Branch 960x600; Debit/Credit 1366x768) | issues 556, 631, 559 | PART (verify main) | no |
| A3 | RM-6b journal editor in combined tool states (row + Save visible at 960x600 with tools; DF-04, REQ-JRN-1/2; header <=134 EN/138 AR) | issue 557 | PART | no |
| A4 | RM-7c-7 sealed existing commercial document G4 at 960x600 (first line row needs page scroll) | roadmap RM-7c-7 | DONE on branch claude/ui-wave2 (PR 758, pending merge): the vertical requirement already held on main; the horizontal fit (Remove cut off, AR quantity 31 px, no tool open) was a real defect, fixed with the lines wrapper as its own container (card layout when the table does not fit) and asserted AR+EN in the three tool states; 1366/1920 unchanged. Evidence `docs/QA/design-fidelity-audit/evidence/ui-wave2-a4/` | no |
| A5 | RM-7c-6 `CommercialDocuments.tsx` field roles (PR 692 lineage; verify merged/closed) and RM-7c-8 cash movement 960x600 table clip; any remaining RM-7 field-role gaps (G6: every `Field` has a role or recorded exception) | roadmap, COORD | PART: slice 4 on claude/ui-wave2 (PR 758): 6 role-less fields given a role (five pickers L/L/L/L/M, approval stage row S), register of 27 exceptions with exact counts (28 after the AST-based detection of the follow-up branch `claude/ui-wave2-followups`, which found PinnedCommandsDialog.tsx: one checkbox row, registered); pricing quote picker 30 rem (L max); other pickers source-verified only | no |
| A6 | RM-8a-1..4 document headers at 960x600 (24 baseline samples, 0 met), RM-8a-2 Stock Documents first-paint fit (PR 610 lineage) | issue 559, roadmap | Wave 3 reverified with shared record-header geometry | no |
| A7 | RM-8c shared record-header pattern (after A6) | roadmap | Wave 3 implemented and locally verified | no |
| A8 | RM-8b/RM-8d remaining R3/R4 discrepancies; R3 tool column rows (column height = content, title "Workspace tools", width slider 240..640, navigation 240 vs 182 px) | roadmap tracker | Wave 3 verified content height, title and persisted slider. Navigation 240/182 and tool column 320/205 remain BLK-O. | no |
| D9/D10 | `access` privileged changes and `PUT access/mfa-policy` (hardening 2, D-574, audit 5.2 SA-01/SA-03) | the clients cannot send `approvalRequestId` yet (`packages/api-client` `putMfaPolicy` sends `{policy, roleIds}`; there is no role/membership/assignment UI): an MFA-policy downgrade and every privileged access change fails closed with `approval_required` until a Codex UI item adds the approval-id input (approvals are filed and approved offline by the administrative tool); the refusal texts exist in both languages (`messages.errors.ts`) | open (UI item for the Codex track; review L-1 of BATCH-4) |
| A9 | RM-8e R5-B4 routine import wizard (independent feature) | roadmap | Merged wizard reverified in Wave 3 | verify existing import API (`ImportEndpoints`) |
| A10 | RM-8f | roadmap | BLK-O (skip) | n/a |
| A11 | UI-SCROLL-551: accessible bidirectional scrolling everywhere (shared `HorizontalScroll` primitive exists; adopt in remaining tables/forms/reports; scroll regions keyboard reachable with accessible name) | issue 551 | PART | no |
| A12 | UI-FIX-1 pinned-commands dialog height limit, Save reachable at 1366x768 and 960x600 | issue 563 | Merged dialog reverified in Wave 3 | no |
| A13 | Geometry/visual gate pins closed by A2/A3/A4 (`e2e-geometry/known-gaps.json`, `tools/verify/tests/known-gaps.test.js`): separate FINAL commit, flagged; owner applies `ci-change-approved` | COORD (f) | process | no |
| A14 | SEC-SA-08 (security audit 5.2, Low): Web client hosting headers. The API serves no static files, so the requirement belongs to the Web client delivery (deployment guide/installer hosting config, and a build sidecar `dist-hosting/content-security-policy.txt` plus the `vite preview` header (no index.html meta: it would make Web and Tauri index.html differ)): `Content-Security-Policy` with `default-src 'self'`, `frame-ancestors 'none'` (a meta CSP cannot set `frame-ancestors`, so the header form is required in the guide), `X-Frame-Options: DENY`; the desktop CSP (`tauri.conf.json`) stays. Verify no inline-script/style breakage in the whole Playwright smoke suite | `docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md` SA-08, D-567 | NS | no |

### B. Learning copy and localization QA
| ID | Item | Src | Status | New API |
|---|---|---|---|---|
| B1 | Issue 639 remaining Lows: re-audit the per-page copy in `learning/pages` (17 pages; review spot-checked 4 of 8 requested); generic intro headings must be ABSENT, not renamed; content starts with what the screen does (owner clarification 2026-12-08); no AI/Academy; contextual field help | issue 639, PR 643 review | Wave 3 re-audited all 17 bilingual openings | no |
| B2 | Glossary/language QA of every touched screen, both catalogs, `tools/verify/check-qa.js`; locale-aware numerals/dates | VISUAL-LOCALIZATION-QA | continuous | no |

### C. Tracking UI follow-ups (issue 628; PR 682 closed; code on main partly)
| ID | Item | Status | New API |
|---|---|---|---|
| C1 | D8 (Medium) 960x600 tracking panel nested in the horizontally scrolling Lines table (render the selected line's editor outside `DataTable`, keep line identity and toggle) | Wave 3 verified the existing external tracking panel and line toggle | no |
| C2 | D9 Reason/Note inputs collapse at 960x600 in stocktake editor; narrow Note reach (keyboard reach of the scroll region) | Wave 3 verified Reason/Note widths and Note keyboard reach | no |
| C3 | D3 item picker blank on loaded lines; D5 codes (e.g. PHONE-X) break mid-code in narrow cells (no mid-word breaking) | Wave 3 verified loaded item identification and one-line codes | no |
| C4 | Fresh AR/EN evidence at 3 sizes incl. gate-off profiles; tracking settings tab, balance and trace views complete against contract (COORD section (i)) | Wave 3 reverified 12 bilingual gate-on/off profiles | exists (see 2) |

### D. Backend-left UI (feature screens)
| ID | Item (phase) | Status | Backend state on main / branch |
|---|---|---|---|
| D1 | Stock movement report subtotals UI (3.8E) | PART | `GET /api/v1/company/stock-balances/movement` exists; subtotal DTO CONFIRMED and HTTP projection fixed 2026-12-11 (see contract row); valuation and cost-of-sales statement still open backend (3.8E in progress): those screens BLK-B |
| D2 | Attachment usage-alert screen (3.12) | PART | `GET /api/v1/company/attachments/usage` and `/capabilities` exist; quota/malware/stored limits only on branch `feature/3.12-remainder-local` (company 0072 DRAFT, not authorized): alert screen = DEFER-MIG |
| D3 | Sales screens S5 (3.16) | BLK-B | generic `commercial-documents` routes exist; sales gate only on branch `feature/3.16-sales-local` (not merged; ROADMAP 3.16 "Not started"): UI deferred until backend merged |
| D4 | Purchase screens S11 (3.15) | BLK-B | purchasing S3-S12 not started in ROADMAP; S5 receipt valuation (company 0067) and S6 matcher only on branches/draft PR 734 (unauthorized): DEFER-MIG |
| D5 | Report screens 3.23 operational reports; definitions/export | BLK-B | `GET /api/v1/company/reports/definitions|period|trial-balance|general-ledger|reconciliation|cash-movement` and `/statements/*` exist (ReportCenter, LedgerReports, FinancialStatements, CashMovement UIs exist); branch/cost-centre summaries, tax report, export: no endpoint |
| D6 | Multi-company aggregation reports 3.24 (OD-1: simple aggregation only) | BLK-B | no backend; depends 3.18 and 3.23 |
| D7 | Cheque register and open items/ageing | Wave 3 read views implemented. Writes remain DEFER-MIG. | Read APIs merged in #757. Cheque registration and transitions are outside the authorized Wave 3 scope. |
| D8 | Bank reconciliation 3.20, recurring documents 3.21, print-template designer 3.26 | BLK-B | ROADMAP "Not started"; no endpoints |
| D9 | Identity/security notice screens 4.1 (S4+ approval inbox, second-admin notices) | BLK-B | S4a merged on system 0045 server side; consumer rows and S5-S8 open; `api/v1/access` and `admin/users` exist; no approval-request UI contract recorded |
| D10 | Update UI 4.4 and installer UI 4.5 | BLK-B | ROADMAP 4.4 not started; 4.5 only E-slices (internal preview); E4 owner questions pending (INTEGRATION-STATUS OWNER-2026-12-10-E4-S1-OPEN-QUESTIONS): BLK-O |
| D11 | RM-9 evidence pack, RM-10 native Windows/Tauri evidence | NS | native evidence NOT VERIFIABLE by agents: record NOT VERIFIED |

### E. Notification Center UI (PROPOSED, owner 2026-12-11, D-576; plan `docs/PHASE-NOTIFICATION-CENTER.md`; the lead confirms these rows in COORDINATION)
| ID | Item | Status | Backend state |
|---|---|---|---|
| E1 | Shell indicator (count, accessible name, not colour-only) + notification panel with shared `Tabs` (Approvals, My requests, Security, Alerts), shared `DataTable`/`Pagination`, ETag polling (60 s visible, on focus), AR/EN, 3 sizes, focus return (NC S5) | BLK-B | needs NC S1/S2 contract (`/api/v1/company/inbox`, `/inbox/summary`, `/inbox/my-requests`, `/api/v1/me/inbox/companies`); not on main |
| E2 | Deep links and document activity panel in document screens (NC S6) | BLK-B | needs NC S3 `/documents/{kind}/{id}/activity` |
| E3 | Optional inline approve/reject from the panel calling the EXISTING source endpoints (If-Match, MFA-fresh refusals mirrored) | BLK-B | source endpoints exist on main; waits for E1 |
| E4 | Security tab content (notice text from numeric code, AR/EN, mark read) | DEFER-MIG | NC S4 = 4.1 S5, system 0047 authorized but not merged |

Count: 14 (A) + 2 (B) + 4 (C) + 11 (D) = 31 batch items. Wave-1 dependency-ready (no new API): A1-A9, A11-A14, B1, B2, C1-C4 (19). D1 partly; D2-D10 deferred or blocked per the rows.

### Wave 1 review follow-ups (independent review `codex-ui-mod-wave1-review-1`, 2026-12-12)
| ID | Follow-up | Owner slice | Status |
|---|---|---|---|
| A14-HDR | HTTP `Content-Security-Policy` with `frame-ancestors 'none'` and `X-Frame-Options: DENY` for the hosted Web client: partly delivered by A14 (policy as HTTP header on `vite preview` and a `dist-hosting/content-security-policy.txt` sidecar; no index.html meta, which would make the Web and Tauri index.html differ); the installed-host header delivery is deferred; tracker row E4-SEC-3 in `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md`; condition: delivered by the E4 installer/hosting slice and verified on the installed host | E4 installer/hosting | DEFERRED |
| L1-ACT | Document activity placement: only the cash voucher shows it in the History tab; Journal, Cash transfers, Commercial, Stock documents and Stocktakes keep it above the tabs. Decide one placement for all document screens | next UI wave | OPEN |
| L3-CLIP | Pre-existing on main: in the Workspace tools panel the Panel width slider row pushes the Information Panel so its last line is clipped at the section divider (journal 1366x768 EN, chart 960x600 EN); G5 no-clipping to be tracked and fixed | next UI wave | OPEN |
| L3-CLIP-L1 | L3-CLIP residual (UI Wave 2, review L-1): the last line of the Information Panel section is still cut at rest (journal EN 1366 scrollHeight 374 vs clientHeight 199; accounts EN 960 156 vs 128). The cut is the approved 28vh cap (RG-4) with a scroll cue; removing it is a design decision: owner/design decision to raise or remove the approved 28vh cap RG-4 (or compact the calculator, D-497). Not decided by the agents | OWNER/DESIGN | OPEN |
| CV-REF | No approved standalone cash voucher editor artwork exists (rm-8a-4 README); Wave 1 cash voucher evidence at 1366x768 and 1920x1080 is production-only, reference not available | owner or design track to supply a reference | OPEN |
| L11-QTY | Sealed commercial document at 1366x768 with a tool docked: the quantity input is 68 px (EN) / 74 px (AR), below the S-role minimum of 144 px (pre-existing and documented in UI Wave 2 slice 2, review L-11; geometry NOT changed by the follow-up branch). Acceptance: quantity width >= the S-role minimum at that size and state, OR a documented adaptive exception approved by the design owner | commercial document layout slice (next UI wave, with A6/A7 document headers) | OPEN |

## 2. API CONTRACTS (agreed BEFORE work; Claude owns backend/API, Codex owns frontend)
Rule: the frontend mirrors DTO shapes and refusal codes only and never re-implements a rule; a new or changed contract is recorded in `docs/COORDINATION.md` (sections (i), (j) pattern) plus an `api-contract` issue BEFORE Codex builds against it. Paths read from `src/backend/Hasm.Api/**` on the base commit; DTO field detail is in the cited COORDINATION section or the endpoint file, not re-copied here.
| Item | Endpoints on main (read) | Planned / missing | Contract record |
|---|---|---|---|
| C1-C4 tracking | `/api/v1/company/stock-tracking` settings GET/PUT (If-Match), `balances`, `trace/lot`, `trace/serial`, `trace/line`; stock-document `tracking[]` on lines; item picker flags `isLot/isSerial/hasExpiry` | none | COORD (i) (D-488, D-489, D-521); permissions in no preset |
| D1 | `stock-balances`: `warehouses`, `items`, `movement`, `ledger`, `reconciliation` | RESOLVED 2026-12-11 (Claude, no migration): `movement` returns `totals`, `totalsUnitCode`, `rows`, `groups[{totals,unitCode}]`, `warehouses[{totals,unitCode}]`, `items[{totals,unitCode}]` (3.8E RR-1 remaining c, D-328). The HTTP projection had dropped `totalsUnitCode` and `groups[].unitCode` (the service record carried them), so the UI always showed the unit-unavailable hint; both are now emitted and `api-client` types gain the optional `warehouses`/`items` subtotals. A warehouse/item subtotal table UI is NOT built (needs Codex design); valuation/cost-of-sales endpoints still missing (BLK-B) | done |
| D2 | `attachments`: `capabilities`, `usage`, `{id}/content`, `{id}/remove`, `maintenance/*`; `attachment-retention`: `capabilities`, `policies` (+approve/revoke), `holds` (+release), `preview` | quota/alert/malware endpoints: none on main | after 0072 authorized+merged |
| D3/D4 | `commercial-documents`: list/create/get/types/approvals/update/submit/withdraw/approve/reject/cancel/links/line-quantities/short-close(s); `commercial-accounting` (drafts, versions, effective, cogs-reclass/recreate; contract COORD (j)) | sales/purchase document-type specifics, sales gate, receipt valuation, matcher routes: none merged | after backend merged |
| D5/D6 | `reports/definitions|period|trial-balance|general-ledger|reconciliation|cash-movement`; `statements/*` | branch/cost-centre summaries, tax report, export, aggregation: none | missing; owner decisions OD-1 apply |
| D7 | Cheque register, due soon, detail, open items and ageing GET routes | Registration, transitions and receivables writes remain gated | [Merged read contract](api-contracts/cheques-receivables-read.md) |
| D8 | none | all | not planned |
| D9/D10 | `admin/users`, `access`, auth routes | approval inbox, update, installer: none | missing |
| A9 | `ImportEndpoints`, including upload, staging, mapping, dry run, approval, application and results | No additional route required for the existing routine wizard | [Wave 3 verification](QA/design-fidelity-audit/evidence/ui-mod-wave3/README.md) |
| E1-E4 (proposed) | source approve/reject routes; `me/preferences` | NC inbox, summary, my-requests, companies, activity, security notices | Claude writes it (NC S1-S3) before Codex starts; `api-contract` issue |
Contract gaps total: 9 items without a usable contract on main (D1 partial, D2, D3, D4, D5, D6, D7, D8, D9/D10).

## 3. OWNERSHIP AND RESERVATIONS
- Reserved to CODEX for the batch: `src/frontend/**` (apps/web, packages/ui, packages/api-client UI-side types), `src/frontend/e2e-qa/**`, `src/frontend/e2e-geometry/**` (harness; `known-gaps.json` is protected: see A13), `src/desktop` UI parts, `docs/QA/design-fidelity-audit/evidence/**`, UI sections of the roadmap tracker, decision ids D-500..D-519 (UI track).
- Reserved to CLAUDE: `src/backend/**`, migrations, `tools/**`, `scripts/**`, `.github/**`, `docs/` outside UI docs, Tauri host/Rust, API-mirroring error-code/type entries (small, listed in a Claude row and merged into the branch at a checkpoint).
- During the batch Claude agents edit NO reserved frontend file; a backend change that needs one is a request through COORDINATION + issue.
- Conflict prevention: start only on the registered base; branch `codex/ui-modernization`; merge `origin/main` into it (never rebase, never force-push) at agreed checkpoints: batch start, after each wave, before REVIEW_REQUESTED; each merge SHA repeats local gates. Shared hot files (`app.css` new CSS before the "Mobile web slice 3" marker, `WorkspaceFrame.tsx`, `adaptiveLayout.ts`, `App.tsx` route table, `messages*.ts` catalogs): Codex only during the batch; if a backend PR must touch a catalog key, Claude adds it in a separate new file or asks via the register, and on merge conflicts ALL rows/keys of both sides are kept. New catalog keys in both AR and EN; no key reused or renamed silently.
- Protected files (`.github/**`, `tools/verify/**`, pins) are never changed by this batch except A13 under the recorded owner label.

## 4. INTEGRATION AND REVIEW
1. Codex implements locally and runs the full local gates before each checkpoint push: frontend typecheck, vitest (web, api-client, ui), production build, `tools/verify/check-qa.js`, Playwright smoke and geometry via `scripts/ops/local-ci.sh --only ...`, Tauri compile check; screenshots AR RTL + EN LTR at 1920x1080, 1366x768, 960x600 with tool states `closed`, `calc`, `calc+learning+info`, evidence per `docs/DESIGN-FIDELITY-DOD.md` section 5 (reference, production, side-by-side, measurements; source/mock/real-backend/native kept separate). Codex personally inspects the approved references first.
2. Checkpoints are pushed to `codex/ui-modernization`; no PR, no hosted CI.
3. When complete (or when the remaining items are all recorded as blocked), Codex posts `[HASM-SYNC] state=REVIEW_REQUESTED task=UI-MOD-BATCH-1 head=<sha7> to=claude` in the register and the issue, merges main, and the lead opens the single Draft PR.
4. Claude (lead) commissions the independent design-fidelity + functional review of the FULL diff against `origin/main` (Sonnet by default; Opus only for accounting/security-relevant parts), who personally opens references and production screenshots; runs and monitors the mandatory final hosted CI on the exact head (`verify-head.js`), resolves findings with Codex (CHANGES_REQUESTED loop), and performs the merge under the Autonomous merge policy. Codex never merges.
5. A PR touching protected files merges only under the recorded owner instruction covering exactly that change.

## 5. ACCEPTANCE CRITERIA AND DEFINITION OF DONE
Objective, measured (numbers in the PR body, not "screenshot captured"):
1. Gates G1-G8 of DESIGN-FIDELITY-DOD pass for every touched screen: G3 content width / available >= 0.95 on operational screens; G4 at least one editable row + primary action + action bar visible at all sizes/tool states; G5 zero page-level horizontal scroll, zero clipping/overlap; G6 every operational `Field` has a role; G2 calculator side dock default, switching preserves state; G7 combined tool states preserve input, selection, filters, focus.
2. Traceability checklist (DoD section 4) complete: one row per requirement; DONE / DEFERRED (tracker row naming the slice) / N/A with reason.
3. AR RTL and EN LTR identical in function; every string in both catalogs; no mid-word breaks; every scrolling region keyboard reachable with accessible name; WCAG 2.2 AA (focus visible, not hidden by sticky bars, returned after dialogs).
4. Green locally AND on the exact PR head: typecheck, production build, vitest suites (counts never lowered), `check-qa.js`, whole Playwright smoke, geometry/visual gates, Tauri compile check, `verify-head.js` for the head SHA.
5. Shared components only (`Combobox` for growing lists, `Pagination`, `DataTable`, `Tabs` only for several meaningful groups); no per-screen colours/sizes/one-off CSS.
6. No server rule re-implemented in the UI; no UI built on an unmerged or unauthorized contract/migration.
7. Independent review record (`docs/review-records/`) with the Design fidelity section completed after the reviewer inspected references and production screenshots; zero Critical/High/Medium open; Lows fixed or recorded.
8. Evidence layers separate; native Windows/Tauri acceptance stays NOT VERIFIED unless native evidence exists.
DoD = all criteria met for every item with status other than BLK/DEFER, each BLK/DEFER row carries a tracker row, `docs/COORDINATION.md` and the roadmap tracker updated, PR merged by Claude with verified `main` post-merge.

### Sequencing (waves; dependency-ready first)
- Wave 0: A1 reconciliation, re-check of every row against main, A12.
- Wave 1 (shared causes): A2 calculator, A3 journal, A11 scroll adoption.
- Wave 2 (page-level, after wave 1): A4, A5, A6 then A7, C1-C4, A8 (non-BLK-O parts), A9.
- Wave 3: B1/B2 copy and localization sweep; D1 subtotal UI once the contract is confirmed.
- Wave 4: evidence pack A13/D11 (RM-9), full gates, REVIEW_REQUESTED.
- Later batches (not this one): D2-D10 after their backend/migrations are authorized and merged.

## 6. RISKS
Hot-file collisions with backend-side catalog or route edits (mitigated by section 3); shared-cause fixes (calculator, tool column) regress finished screens (mitigated by geometry gates and wave order); batch size makes review heavy (mitigated by per-wave checkpoint commits with evidence folders and a traceability table); locally green but CI-different (Playwright platform differences): final hosted CI is mandatory; owner-gated pins (A13) and OWNER choices (A8, D10) can delay items: skip, record, ship the rest; main moves during a long batch: scheduled main merges; no Windows host: native evidence NOT VERIFIED; item statuses above may be stale (re-verify, P-5).
