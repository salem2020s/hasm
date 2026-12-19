# Independent review record (fidelity audit A1-A3, no PR; audit of the integration tree)

* **Pull request:** none (audit of `origin/feature/batch-1-2-cloud`)
* **Head SHA reviewed (full 40 characters):** 0657114b9458de1f72adf4b8fb6a369e23b9beda
* **Reviewer context:** separate Cloud session (Claude Sonnet 5.5, session_01JFrf3ZBnAJiwKhccGDcYgQ), independent of the Local authors; prompt: audit A1-A3 of the design queue against the approved designs, audit only
* **Scope read:** see "Scope of reading" and "Images personally opened" below
* **Checks run (commands and results):** git fetch/ls-tree/show, grep and file reads only; no build or test was run (no test result claimed)
* **Findings:** 0 Critical, 0 High, 8 Medium, 10 Low; details per audit below (A1-M1..M3, A2-M1..M3, A3-M1..M2 and the Lows)
* **Blocker or High findings open:** none
* **NOT VERIFIED:** native Windows/Tauri, real backend, current-head rendered output, Codex R3/R4/R5 prototypes, keyboard/accessibility behaviour, test outcomes (see the NOT VERIFIED section below)
* **Verdict:** request changes

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** `ui-f1-f6/approved-voucher-en-1366x768.jpg` and the other images listed under "Images personally opened"; `cash-voucher-reference.html` read at source
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** per-finding below; G1 OPEN for A1-A3
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** only the F-4 voucher pairs and the pre-fix Journal baseline exist in the tree; the rest are production-only
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not re-measured (no browser run); source-level counts of Field size roles only
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source: audited; browser mock: earlier screenshots opened; real backend and native: NOT VERIFIED
* **Design verdict:** design gate open


- Audit type: AUDIT ONLY (no code edits, no builds, no tests run). Independent Cloud session (Claude Sonnet 5.5, session_01JFrf3ZBnAJiwKhccGDcYgQ); not the author of any audited code.
- Audited SHA: `0657114b9458de1f72adf4b8fb6a369e23b9beda` = current `origin/feature/batch-1-2-cloud` after `git fetch origin` (earlier head 56a809fd7 is superseded). Audit list read from `origin/claude/design-gap-analysis` @ `7ae47006cd60`, `docs/evidence/design/DESIGN-QUEUE-FULL-ROADMAP.md` section 3 (A1-A3).
- Presence check: every audited source file exists in the tree at the SHA above (git ls-tree): `Journal.tsx`, `ChartOfAccounts.tsx`, `CommercialDocuments.tsx`, `CashVouchers.tsx`, `CashTransfers.tsx`, `cashDocs.tsx`, `StockDocuments.tsx`, `Stocktakes.tsx`, `StockBalances.tsx`, `StockTrackingEditor.tsx`, `StocktakeTrackingEditor.tsx`, `StockTrackingBalances.tsx`, `NegativeStock.tsx`, `NegativeExceptionPanel.tsx`, `src/frontend/e2e-geometry/*`. No target is NOT PRESENT. "Present" means in the tree only: wired/validated/activated state is not claimed.
- Scope of reading: the files above (field-role counts, total rendering, container-query CSS at `app.css:474-590`), `known-gaps.json`, `harness.ts` SCREENS, `DESIGN-FIDELITY-DOD.md` G1-G8, `ui-f1-f6/README.md`, `cash-voucher-reference.html`.
- Images personally opened: `ui-f1-f6/approved-voucher-en-1366x768.jpg` (approved reference vs production), `ui-001/rm-8a-4-cash/en-1920x1080-saved-tools.png`, `ui-001/rm-8a-3-commercial/ar-1366x768-rm8a-S2.png`, `ui-001/rm-8a-2-stock/en-960x600-rm8a-S2.png`, `ui-001/rm-8a-1-stocktake/ar-960x600-rm8a-S2.png`, `ui-001/rm4-f3/f3-journal-ar-1366x768.png`, `evidence/sbs-journal-en-1920x1080-combined.png` (pre-fix baseline), `rm-8h/ar-1366x768.png`, `rm-7a/review-forms/en-960x600-cash-transfer.png`, `rm-7b/screenshots/negative-stock-ar-960x600.png`. Not opened: the other roughly 100 captures; Codex R3/R4/R5 interactive prototypes (not in the tree at this SHA).
- Evidence scope: Web, Chromium, mocked API only. Native Windows/Tauri: NOT VERIFIED. Real backend: NOT VERIFIED. Commands run: git fetch/ls-tree/show, grep, file reads only. No test or build was run, so no test result is claimed.
- Design gate: OPEN for all three audits (no complete reference-vs-production numeric side-by-side per screen, size and locale at the audited head; G1 open).

## A1 Journal, Chart of Accounts, Commercial documents (governing: Option A, F-1..F-6, G1-G8)
Verdict: REQUEST CHANGES (Medium) for the design gate; no Critical/High found at source level.
- A1-M1 Medium. Journal lines drop to a stacked card layout when the `journal-lines` container is 850 px or less (`src/frontend/apps/web/src/app.css:510-540`). At 1366x768 with the calculator docked the editor is about 858 px, so the card layout is reached; `docs/evidence/ui-001/rm4-f3/f3-journal-ar-1366x768.png` shows account, description and debit/credit stacked per line, where Option A is a single-row table grid (reference `sbs-journal-*` left half). G4 (one editable row visible) holds, but G1 parity at 1366 is not shown and the layout is dense and unlike the reference. Fix for Local: capture reference vs production at 1366x768 in none/calc/combined, AR and EN; either keep the grid down to the 858 px editor width or record an owner-approved responsive exception with numbers.
- A1-M2 Medium (G1, C10-D4). No current-head Journal, Chart of Accounts or Commercial editor screenshots exist for all 3 sizes x 2 locales x tool states paired with the reference. `evidence/sbs-journal-*` and `prod-journal-*` show the pre-RM-5 baseline (bottom calculator, "main 0f5c9bb5"); `rm4-f3` has a Journal at 1366 only; commercial has `rm-8a-3` S2 shots of an approved-document editor only. Fix: produce the numeric side-by-side per the DoD at the head and attach to the PR body.
- A1-M3 Medium (G3/G4/G5/G6/G7). The CI geometry gate covers only four screens: `harness.ts:27-32` SCREENS = journal, accounts, commercial (list route `#/commercial/documents`), settings. The Commercial document editor and Chart of Accounts editor dialogs are not geometry-gated. Fix: add the commercial editor route and the accounts editor states to SCREENS (needs the protected-file path decision; Cloud/owner, not Local).
- A1-L1 Low. `e2e-geometry/known-gaps.json` entry `DF-06-journal-grid-minimum` still says the grid keeps a 52rem minimum; `app.css:474-477` no longer sets one and no DF-06 assertion was found in `geometry.spec.ts` (grep `DF-06|jrnGridMinWidth` in specs returned nothing; harness only measures it). Stale/unasserted pin: reconcile or delete with the owner register (protected area: Cloud).
- A1-L2 Low (G6). `CommercialDocuments.tsx:560` `<Field id="cd-party">` has no size role; DF-05 pins roledFields=3 for the list only.
- A1-L3 Low. `rm-8a-3` AR 1366: the totals line (net, tax, grand total) is one long run that wraps past the heading row; recommend a compact totals block with the grand total emphasised (spec v1.0 document-totals pattern; same prominence concern as A2-M1).
- Positive (verified at source): Journal 8/8, Chart of Accounts 18/18 Field elements carry a `size` role; calculator is side-docked in AR (inline-end, left) and EN in the shots I opened (DF-01 fixed).

## A2 Cash vouchers and cash transfers (governing: F-4 reference `ui-f1-f6/cash-voucher-reference.html`)
Verdict: REQUEST CHANGES (Medium); open parts depend on OQ-C10-1.
- A2-M1 Medium (F-4, total prominence). Reference line 73 shows `<strong>Total</strong> 125.003 JOD` as a body-size paragraph directly under the fields. Production renders it inside `<p className="hint">` (`CashVouchers.tsx:477-481`), i.e. muted help-size text (`app.css:153` `.hint`) merged with branch and currency ("Total: 150.000 JOD · Branch: MAIN — Main · Currency: JOD", visible in `rm-8a-4-cash/en-1920x1080-saved-tools.png` and the approved-voucher 1366 comparison). The monetary total is the primary figure of the voucher and is demoted. Fix: own element, body size, bold amount (LTR `bdi`), branch/currency on a separate muted line; add a geometry assertion for it.
- A2-M2 Medium (G1, G7). Cash transfer editor has no production screenshots at 1920x1080/1366x768 or with tools; only `rm-7a/review-forms/*-960x600-cash-transfer.png` (new transfer, no tools). F-2 claims Editor/History tabs for saved transfers (`CashTransfers.tsx:75` uses `Tabs hideSingleTab`); the saved state is not shown in any capture I found. Fix: capture saved transfer (Editor and History) in AR/EN at the three sizes with tools.
- A2-M3 Medium (G3/G4/G5/G7). Neither cash editor is in the geometry gate (`harness.ts` SCREENS); gates rest on workbook e2e plus hand-measured `approved-geometry.json`.
- A2-L1 Low. Cash transfer has no RecordHead/record identity block (voucher does, `CashVouchers.tsx`; `CashTransfers.tsx` imports no `RecordHead`) so the record identity pattern is inconsistent between the two cash editors. The 960x600 shot shows a plain "New transfer" card with Close/Save under a long note area and no sticky bar; confirm against the intended v1.0 editor pattern.
- A2-L2 Low. At 1920 saved voucher (`en-1920x1080-saved-tools.png`) the action footnote "No entry, official number or balance effect..." sits directly against the page heading "Receipt and payment vouchers" below it (about 12 px, y 588 to 613) with no section separation; the editor visually runs into the list heading.
- A2-L3 Low (F-4 deviation). List column "Reference" instead of the reference's "Number", documented in F-4 README as the API has no official number. Documented deviation is not an accepted deviation: the design owner should confirm.
- Positive: all 13 voucher and 7 transfer Fields carry size roles; kind/account fields read-only on saved vouchers; tabs Lines/History match the reference; Close/Save/Submit/Cancel outside tab panels.

## A3 Stock documents, stocktakes, stock balances, tracking editors, negative stock (governing: PP-1/PP-2, v1.0)
Verdict: REQUEST CHANGES (Medium); no Critical/High at source level.
- A3-M1 Medium (G3/G4/G5/G6/G7 uncovered). None of the A3 screens are in the geometry gate (`harness.ts` SCREENS). Confirms C10 section 3 (G3/G4/G5 uncovered). Evidence is per-slice hand screenshots only.
- A3-M2 Medium (G1 completeness). Production captures: Stock documents `rm-8a-2` and Stocktake `rm-8a-1` (S2 combined state, 6 each); StockBalances and Negative stock only at 960x600 with no tools (`rm-7b/screenshots`); tracking editors only 1366x768 gate on/off (`s5-tracking-ui`); StockTrackingBalances/NegativeExceptionPanel not seen. No approved reference exists for these screens in the tree ("no separate Stock Document editor artwork", `rm-8a-2/README.md`); PP-1/PP-2 pattern compliance was therefore checked at source level only and is not verified against an image. Fix: per-screen 3 sizes x 2 locales x none/combined captures and a recorded reference-pattern mapping.
- A3-L1 Low. `NegativeStock.tsx:83-84` two checkbox `Field`s (`neg-enabled`, `neg-second`) have no `size` role and no recorded G6 exception (3 of 5 sized).
- A3-L2 Low. `rm-8a-2/en-960x600`: "To warehouse" select text clipped ("W2 — Second wareho"), and the item cell shows the label "APPLE — Apple" above an input whose placeholder repeats it. Truncated selects need a title/wider role (L) or tooltip.
- A3-L3 Low. `rm-8a-1/ar-960x600` stocktake lines: the leftmost column header is clipped at the rail edge ("الدفتري (أ"); the shared rail permits scrolling (RM-8a-2 states End/Home work) but the header should truncate with ellipsis or wrap.
- A3-L4 Low. `rm-7b/negative-stock-ar-960x600.png`: label "غير مفعّل (لا نسخة)" status line sits left of the heading column without a label, reading as stray text; add a labelled status row.
- Positive: StockDocuments 19/19, Stocktakes 15/15, StockBalances 13/13, StockTrackingEditor 6/6, StockTrackingBalances 5/5 Fields sized; first editable row above sticky actions at scroll 0 in the six measured S2 states (screens inspected: EN and AR 960x600).

## Counts (real, this audit only)
- A1: 0 Critical, 0 High, 3 Medium, 3 Low.
- A2: 0 Critical, 0 High, 3 Medium, 3 Low.
- A3: 0 Critical, 0 High, 2 Medium, 4 Low.
- Total: 0 Critical, 0 High, 8 Medium, 10 Low.

## Open Critical/High
None found at source level. The design gate stays open for all of A1-A3 (G1 side-by-side incomplete).

## NOT VERIFIED
Native Windows/Tauri rendering; real-backend behaviour; current-head rendered output (all screenshots are earlier captures by Local/Codex at unknown commits, not regenerated by me); AR text correctness beyond what is visible in the opened images; Codex R3/R4/R5 prototypes (not in tree); accessibility/keyboard behaviour (not exercised); unit and e2e test outcomes (not run).
