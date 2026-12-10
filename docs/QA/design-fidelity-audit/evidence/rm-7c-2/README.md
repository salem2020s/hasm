# RM-7c-2 evidence: CashMovementReport semantic field roles

Scope: `src/frontend/apps/web/src/pages/CashMovementReport.tsx`, 3 `<Field>` elements that had no `size` role. No CSS, token or shared-component change; no behaviour change.

| Field (id) | Control | Role | Reason (same semantics as PRs 688, 690, 691; compare `LedgerReports.tsx`: rep-account L, rep-from and rep-to S) |
|---|---|---|---|
| `cashmov-account` | searchable Combobox of cash/bank accounts (code, name) | L | account selector, long text |
| `cashmov-from` | date | S | date |
| `cashmov-to` | date | S | date |

The "exclude closing entries" checkbox is a plain `div.field`, not a `Field`; unchanged. Script check: 3 `<Field` elements, 0 without `size=`.

## Traceability
- Requirement: roadmap RM-7 (every `Field` has a role; dates S, selects M, ids L, notes Fluid), D-447 semantic field sizing, DF-05.
- Test: `cashMovementReport.test.tsx`, new case "gives every filter field its semantic size role", asserted per field (account l, from s, to s) in AR and EN (24 tests in the file pass).
- Capture: existing `e2e-qa/cashMovement.spec.ts` (8 cases: AR/EN x 1920x1080, 1366x768, 960x600, 390x844; all pass on the PR head and on main). Files here: `pr-head/` and `main/`, named `<locale>-<viewport>-<state>.png`, states `filters` and `cashbox-result` (the mock returns 2 lines, opening 1,000.000, closing 950.000).

## Measurements (PR head vs main, read from the images; 16 px root)
- Date inputs: 208 px wide (S) on the head vs about 255 to 319 px on main (EN 1920 main: 255 px; 960 AR main: 319 px). At 1920 EN the row is account + From + To + checkbox on one row, same row count as main.
- Account Combobox: same width as main (about 256 px at 1920); long option text is ellipsised ("BOX - Main cashbox (C...") on head and main alike; the full value is in the result header.
- No clipping, overlap or page-level horizontal scroll in the head images opened; Show and the three download buttons stay visible below the filters at 960x600 in both locales.

## Images opened and inspected
Head: ar-960x600-filters, ar-1920x1080-filters, ar-1366x768-cashbox-result, en-1920x1080-cashbox-result, en-960x600-cashbox-result. Main: ar-960x600-filters, en-1920x1080-cashbox-result, en-960x600-cashbox-result. The other images come from the same run with the same assertions (no horizontal scroll, source label on every line) and were NOT individually opened.

## Observations (none caused by this change; identical on main)
- 960x600 result state: the screenshot is 818 px (EN) / 844 px (AR) tall, i.e. the page scrolls vertically, and the result table is wider than the workspace, so Debit, Credit and Running balance are reachable only by scrolling the table wrapper. The filters state fits 600 px with Show and downloads visible; in the result state the first table rows are visible. Measured at 960x600: table scrollWidth 855 (AR) / 958 (EN) vs wrapper 654. Tracked as RM-7c-8 (Medium, OPEN) in the roadmap and `docs/COORDINATION.md`; not fixed in this PR.
- Evidence layer: browser (mock API) and jsdom only. Real backend and native Windows/Tauri: NOT VERIFIED.
