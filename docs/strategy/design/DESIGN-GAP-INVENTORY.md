# Design gap inventory (remaining UI screens and workflows)

Status: documentation only, prepared 2026-12-14 on the batch-0 consolidation base (`fe81059f7`). Sources: `../BATCH-1-PLAN.md`, `../BATCH-2-PLAN.md`, `../REMAINING-WORK-INVENTORY.md` (tasks T-UI-001..007, T-WIN-002/004, T-DSK-*), `docs/api-contracts/*`, `docs/QA/design-enhancement/revision-{4,5,6}`, production pages in `src/frontend/apps/web/src/pages`. Nothing here is an approval. Rules: [specs/DS-00-COMMON-PATTERNS.md](specs/DS-00-COMMON-PATTERNS.md).

## 1. What the approved baseline actually contains
- Revision 5 (owner-approved direction, 2026-12-03/04) specifies the application shell (Compact Hybrid, menus, quick access, command palette, workspace tabs), the Data Import Center / routine import wizard and a read-only Data Migration Wizard pilot (`docs/QA/design-enhancement/revision-5/`, `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md`). Revision 6 adds localization/terminology, installer-language and bundling plans (`revision-6/`). Revision 4 and `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` fix workspace, field sizing, tables, tabs, calculator, learning mode.
- NO approved Codex screen-level design exists for any posting-module, report, designer, licensing, update, backup or installer screen. For these the only inputs are the committed API contracts, the phase documents and the generic baseline. Every spec below therefore carries the label NEEDS FIDELITY REVIEW and says what it derives from. I did not inspect the Revision 5/6 interactive labs in a browser (HTML labs exist under `revision-6/Lab/` and inside `HASM-Revision-5.zip`; they are shell/import prototypes, not per-screen designs); fidelity to them is not claimed.
- Already built and out of scope here (approved pattern, production page exists): journal, cash vouchers/transfers, stock documents/stocktakes/tracking balances and editors, commercial documents list/editor, cheques and receivables read views (`pages/chequesReceivables`), exchange-rate setup (`ExchangeRates.tsx`), financial statements/ledger/cash reports, Report Center, Imports, attachments panel, notification center and document activity (`notifications/`), MFA policy, taxes, numbering, pricing.

## 2. Inventory (reference: A = approved Codex/owner design exists, C = committed contract/phase doc only, M = missing)
| # | Screen / workflow | Task, batch, milestone | Requirement / contract | Approved design reference | Status | Spec |
|---|---|---|---|---|---|---|
| 1 | Report screens (operational, tax, valuation, statement, ageing, cheque, aggregation, movement, daily, bank-rec report, tracking/expiry, numbering, document flow, commercial reconciliation, inter-branch balance) | T-UI-002, B2 P4, after B1 M1/M6 | `docs/api-contracts/{operational-reports,stock-valuation-export,receivables-statement,cheque-report,aggregation,document-movement-report,daily-transaction-report,bank-reconciliation-report,tracking-reports,numbering-register,document-flow,commercial-reconciliation,inter-branch-clearing-balance}.md`; `docs/REPORTING-REQUIREMENTS.md` | A for table/report pattern only (v1.0 s6, existing ReportCenter/FinancialStatements). M for per-report screens | C | DS-01 |
| 2 | Report designer (2 screens) | T-UI-003 | `api-contracts/report-designer.md` | M | C | DS-09 |
| 3 | Print template designer (2) + shared print preview | T-UI-003 | `print-templates.md`, `print-sources-*.md` | M | C | DS-10 |
| 4 | Bank reconciliation (2 screens) | T-UI-004 | `bank-reconciliation.md` | M | C | DS-05 |
| 5 | Recurring documents run management (1) | T-UI-004 | `recurring-documents.md` | M | C (no template/schedule table: screen limited) | DS-06 |
| 6 | Allocation (1) and inter-branch screens | T-UI-004 / T-UI-006 | `allocation-read.md`, `inter-branch-clearing-balance.md`; P11 mapping OPEN | M | C (read only) | DS-07 |
| 7 | Purchasing: supplier invoice matching, GRNI report, returns, landed cost | T-UI-005 | `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md`, `purchase-documents.md`, `purchase-accounting.md` | M (contract written for Codex, no design) | C | DS-02 |
| 8 | Sales documents and tracked-item (lot/serial) line entry | T-UI-005 | `sales-documents.md` (inert), `docs/PHASE-3.8C-DESIGN.md`, `tracking-reassignment.md`, `expiry-correction.md` | M; stock-side tracking editors exist | C | DS-03 |
| 9 | Cheque write / settlement and cheque alerts (list views exist) | T-UI-005/006 | `cheques-receivables-read.md`, `cheque-report.md`; `docs/PHASE-3.19.md` slice g | list views A (built); write/settle M. Write routes DO NOT EXIST yet | C partial | DS-04 |
| 10 | FX: closing-rate confirmation, revaluation run preview/approval, difference reports (3.18 g); exchange-rate list exists | T-UI-006 | `docs/PHASE-3.18.md` s6, F10; no API contract file; Q-FX-008 | M | C partial (APIs (c)-(f) unbuilt) | DS-08 |
| 11 | Licensing screens (status+Trial usage, activation online/offline, offline import, transfer/release, seats, banners) | T-UI-007, after LIC-003 | `api-contracts/licence-status.md`, `PHASE-4.2-LICENSING-ARCHITECTURE.md` s7.7, COORDINATION UI-LIC-1; D-569 blocker | M | C | DS-11 |
| 12 | Update (check, preflight report, apply progress, rollback) | T-UI-007 / T-UPD-003 | `docs/PHASE-4.4.md` (CLI only; no HTTP contract) | M | partial: UI contract not written (T-UPD-003) | DS-12 |
| 13 | Security-notice and privileged-approval inbox (CT-2-F6) | T-UI-007 | `security-notices.md`, `privileged-access-approval.md`, `notification-center.md`; branch `origin/codex/privileged-approval-read-design` (MFA-policy dialog only; not inspected beyond its file list) | A for NC (built); M for security notices/system approvals | C | DS-13 |
| 14 | Data migration wizard File > Migrate (M11, 2 units) | T-UI-007 | `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md`, `DATA-MIGRATION-WIZARD-DESIGN-PILOT.md`, `data-migration-templates.md`; owner topics T6/T8 OPEN | A (Revision 5 direction, read-only pilot scope) | C + A | DS-14 |
| 15 | First-run language/profile step; integrated install/config wizard content (T-WIN-002/004) | T-WIN-002/004, T-UI-007 | `revision-6/INSTALLER-LANGUAGE-PLAN.md`, `PHASE-4.5-E4-INSTALLER-LAYOUT.md`, DP-23 | A for language concept only (Revision 6, "not approved scope" per its own plan); NSIS pages cannot use HASM tokens | C | DS-15 |
| 16 | Role / permission / preset administration screens | none scheduled in a T-UI task (gap) ; Sitting A presets | `privileged-access-approval.md`, `X4-PRESET-ROLES-PLAN.md`; no role page exists on this base (grep of `pages/*.tsx`) | M | C; owner Sitting A open | DS-16 |
| 17 | Backup / restore / retention operations UI | BATCH-2 T-BKP-*, RELEASE1-ACCEPTANCE G | `docs/PHASE-4.3.md` (admin CLI); no HTTP contract, no owner answer (DP-16/DP-25) | M | MISSING, not specifiable | - |
| 18 | Desktop offline drafts / offline queue (4.7) | T-DSK-001..003 | Q-DSK-001 open; no contract | M | MISSING, not specifiable | - |
| 19 | Data Import Center / routine import wizard, shell menus, quick access, command palette, workspace tabs | Revision 5 workstreams A/B (`revision-5-tracker`) | `revision-5/IMPLEMENTATION-CHECKLIST.md`, command workbook | A (approved direction; partly built R5-1a/b, R5-2a, R5-5a, R5-B1..B3) | covered by Revision 5; no new design | - |
| 20 | UI fidelity closure (F-3, RM-5-F3, RM-8a..e) | T-UI-001 | `docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md` | A | covered by audit roadmap | - |
| 21 | Tax screens (3.12/tax settings) beyond existing `Taxes.tsx` | T-TAX-001 fail-closed | Q-TAX open | M | MISSING, owner-blocked | - |
| 22 | Print preview inside document screens (reuse of DS-10 contract) | T-UI-003 | `print-templates.md` | M | covered by DS-10 | DS-10 |

## 3. Counts
22 rows: rows 1-16 and 22 are covered by 16 specs (DS-01..DS-16; row 22 is folded into DS-10) plus the common-patterns file DS-00; 2 rows missing and not specifiable (17 backup UI, 18 offline drafts), 1 owner-blocked (21 tax), 3 already covered by approved Revision 5 / audit roadmap (19, 20) with no new design. Every produced spec is `NEEDS FIDELITY REVIEW`; DS-14 additionally derives from an approved Revision 5 direction.

## 4. Missing artifacts (named)
1. Screen-level approved Codex design for any of rows 1-13 (none exists in `revision-5/`, `revision-6/`, `revision-4/`).
2. Backup/restore operations contract and owner answers (DP-16, DP-25): no HTTP API contract exists.
3. Offline-drafts contract (Q-DSK-001 / 4.7-Q1).
4. Update UI contract (T-UPD-003 writes it).
5. FX endpoints for slices 3.18 (c)-(f) and a contract file; Q-FX-008.
6. Cheque write/settle and allocation write routes (permissions not in catalog, reserve R-1); sales/purchase document types unregistered in production (D-214 closed).
7. Rendered Revision 5/6 lab screenshots were not opened in this run (binary archives; not extracted); the interactive lab cannot be run here.
