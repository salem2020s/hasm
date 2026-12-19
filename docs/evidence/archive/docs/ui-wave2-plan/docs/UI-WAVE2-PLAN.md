# UI-MOD Wave 2 plan (planning only; approves and decides nothing)

Inputs read 2026-12-12: `docs/UI-UX-MODERNIZATION-BATCH.md` (origin/docs/ui-modernization-batch), Wave 1 evidence README (origin/claude/ui-mod-wave1-fixes), review records (origin/docs/review-ui-mod-wave1), REMEDIATION-ROADMAP, known-gaps.json, e2e specs on origin/main. Every slice starts from merged PR #756 (never from main before it): Codex's reservation rows are void while Codex is unavailable, but #756 touches CashVouchers, ChartOfAccounts, LowStockWidget, WorkspaceFrame/app.css, so branch from the merged state. Scope is `src/frontend/**` only (plus evidence under `docs/QA/design-fidelity-audit/evidence/<slice>/` and the tracker row). Re-verify each row against main first (P-5). Rows already delivered in code: RM-7c-6, RM-7c-8, RM-8a-1 (Stocktake), RM-8a-2 (Stock Documents), RM-8a-4 (Cash Voucher), RM-8d (tab strip gate), shared `RecordHead` exists in `components.tsx`.

## Slices (ordered)
| # | Slice | Exact scope / files | Acceptance (measured, AR+EN) | Tests | CPU |
|---|---|---|---|---|---|
| 1 | W2-A4 sealed existing commercial doc G4 (RM-7c-7 / RM-8a-3) | `pages/CommercialDocuments.tsx`, `app.css` (before the "Mobile web slice 3" marker), catalogs only if a new label is needed. Compact the sealed summary/identity or make it collapsible so a complete first line row sits above `commercial-actions` | At 960x600 a complete first line row above the bar at scroll 0 in tool states none, calc, calc+learning+info (AR RTL and EN LTR); 1366x768 and 1920x1080 unchanged (row above bar); summary values, totals, focus and draft preserved across tab switches; zero page-level h-scroll; first row not hidden by sticky bar | vitest `commercialDocuments*.test.tsx`; adapt `e2e-qa/workbookCommercial.spec.ts` line 119 (drop the `height >= 768` guard) and `sealedSummary.spec.ts`; geometry gate unchanged | M: one workbookCommercial + sealedSummary run (about 3 sizes x 2 locales) |
| 2 | W2-L3 panel-width row clipping (L3-CLIP, G5) | `WorkspaceFrame.tsx`/tool panel markup, `app.css` tool-panel section | Information Panel last line never cut at the section divider at journal 1366x768 EN and chart 960x600 EN; panel scrolls with keyboard reach; no clipping in 3 sizes x 2 locales x tool states | new assertion in `e2e-qa/toolColumn.spec.ts` (scrollHeight vs clientHeight of last text line) plus `journalCombined.spec.ts`; vitest only if markup changes | M |
| 3 | W2-L1 activity placement (L1-ACT) | `CashVouchers.tsx`, `Journal*`, `CashTransfers.tsx`, `CommercialDocuments.tsx`, `StockDocuments.tsx`, `Stocktakes.tsx`, shared `DocumentActivity` | Needs owner decision first. Then one placement on all six screens; 960x600 first row not worse than slice 1/6 baselines | vitest per screen; workbook specs for all six | H (touches 6 screens; run all workbook*.spec once) |
| 4 | W2-A5 field roles G6 remainder | Pages where `Field` has no `data-field-size` and no recorded exception (audit with the `unroledFields` metric, `fieldSizing` specs); includes Low (1) retention record and attachment pickers | `unroledFields` = 0 on each audited screen at the 3 sizes; DF-05 pin NOT edited by this slice (A13) | existing `*FieldSizing.spec.ts` extended; vitest | M (per screen spec) |
| 5 | W2-A6/A7 record-header parity | A6 residual: `workbookStocktake/Stock/Cash` first-paint specs already pass; add the missing commercial first-paint (slice 1). A7: verify then extract/align `RecordHead` (`components.tsx`, `app.css`) | Header height per role within +-2 px across Journal, Cash, Stock Documents, Stocktake, Commercial at 3 sizes AR/EN; journal header <=134 EN/138 AR retained | new `e2e-qa/recordHeaderParity.spec.ts`; vitest for RecordHead | H (5 screens x 3 sizes x 2 locales). After slices 1 and 3 |
| 6 | W2-A8 R3/R4 residue (no owner-choice parts) | Tool column: height = content, title "Workspace tools", width slider 240..640 behaviour (`WorkspaceFrame.tsx`, `toolColumn.spec.ts`) | Column height equals content; title string AR+EN; slider range 240..640 and persistence; combined states preserved (G7) | `toolColumn.spec.ts`, `workspace.spec.ts`, geometry gate | M. Overlaps slice 2 files: do together or after |
| 7 | CV-REF | No code. Owner or design track must supply a cash voucher reference; then a G1 comparison | n/a | none | none |
| 8 | A13 pins (DESCRIBE ONLY; owner applies label `ci-change-approved`) | `e2e-geometry/known-gaps.json`, `tools/verify/tests/known-gaps.test.js`, `geometry.spec.ts`. Candidates: DF-06 journal grid 52rem minimum (A3 closed) once the journal grid reflows; no pin exists for G4 commercial, so slice 1 needs none unless a pin is added | Separate final commit, flagged protected; pin replaced by the TARGET assertion in the same PR | geometry gate (heavy) | H, last, only after the owner label |

## Owner decisions (listed, not decided)
1. L1-ACT: which single placement for document activity (History tab like cash voucher, or above the tabs elsewhere).
2. A8: navigation width 240 vs 182 px; R3 vs R5 tool column 320 vs 205 px (BLK-O).
3. CV-REF: whether to commission or supply a cash voucher editor reference.
4. A13: label `ci-change-approved` and which pins to retire.
5. Slice 1: whether a collapsible sealed header (new interaction) is acceptable versus a fixed compact summary.
6. A14-HDR header delivery (E4-SEC-3) stays deferred to the installer slice.

## Order and parallelism
Order: 1 -> 2 -> 6 (or 2+6 merged) -> 4 -> 3 -> 5 -> 8. Run Playwright per slice only for the touched specs via `scripts/ops/local-ci.sh --only <check>`; whole smoke and geometry once on the integrated head. Heavy runs: slices 3, 5, 8 and the final integration; run them one at a time, never alongside each other.

Conflict matrix (X = shares files, do not run in parallel; blank = safe):
| | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|
| 1 Commercial G4 | | | X (CommercialDocuments) | X (CommercialDocuments) | X | |
| 2 Panel clipping | | | | | | X (WorkspaceFrame, app.css tool section) |
| 3 Activity placement | X | | | X (page files) | X | |
| 4 Field roles | X | | X | | X | |
| 5 Header parity | X | | X | X | | |
| 6 Tool column | | X | | | | |
`app.css` is shared by all: new CSS goes in a distinct block per slice and merges keep both sides. Safe parallel pairs for Sonnet implementers: (1 + 2), (4 on non-commercial pages + 2), (1 + 6). Slices 3 and 5 run alone, after 1.

## Must NOT be started
BLK-B: D1 valuation/cost-of-sales (subtotal UI only after the contract is confirmed), D3 sales S5, D4 purchase S11, D5 branch/cost-centre/tax/export reports, D6 multi-company reports, D8 bank reconciliation/recurring/print designer, D9 approval inbox/security notices, D10 update/installer UI (also BLK-O). DEFER-MIG: D2 attachment usage-alert (company 0072 draft), D4 receipt valuation/matcher, D7 cheque register (0071 draft; cheque, open items and ageing remain design-only). BLK-O: A10 (RM-8f), A8 navigation width and tool column 320/205, E4 installer questions. D11 native Windows/Tauri evidence stays NOT VERIFIED. N1 (README says "old calculator Bottom button" but the BEFORE panes show only Float; drop the phrase) and N2 (CV-REF names no slice; name the design-track task when assigned) are docs-only follow-ups for the next touch of the Wave 1 evidence README and batch tracker, not Wave 2 code slices. The batch tracker row A14 Status cell should read PART instead of NS (review 2 L1).
