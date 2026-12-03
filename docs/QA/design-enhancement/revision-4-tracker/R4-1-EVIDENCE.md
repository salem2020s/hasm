# R4-1 evidence: field size roles and journal header pilot

Branch `feature/r4-1-field-size-roles` (PR #447, not merged). Decision D-381. Measured with Playwright (Chrome, `qa:screens` setup, mock API with synthetic data, fixed clock, device pixel ratio 1, 16 px root) by `src/frontend/e2e-qa/fieldSizing.spec.ts`. BEFORE = `origin/main` at `b7e45980` (journal header was `repeat(auto-fit, minmax(11rem, 1fr))`, equal tracks); AFTER = this branch. Widths are the labelled wrappers (`.field`) in CSS px. "Rows visible" counts the two blank entry lines of a new entry that sit fully above the workspace footer. "Tools" = View menu: calculator docked, learning panel, or both.

## Measured geometry (before to after)

| Locale | Viewport | Tools | Header h (px) | Date w | Branch w | Description w | Rows visible | One row |
|---|---|---|---|---|---|---|---|---|
| AR | 1920x1080 | closed | 138 to 138 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| AR | 1920x1080 | calculator | 138 to 138 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| AR | 1920x1080 | learning | 138 to 138 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| AR | 1920x1080 | combined | 138 to 138 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| AR | 1366x768 | closed | 138 to 138 | 343 to 168 | 343 to 256 | 343 to 612 | 2/2 to 2/2 | y to y |
| AR | 1366x768 | calculator | 138 to 138 | 343 to 168 | 343 to 256 | 343 to 612 | 2/2 to 2/2 | y to y |
| AR | 1366x768 | learning | 138 to 138 | 234 to 144 | 234 to 192 | 234 to 374 | 2/2 to 2/2 | y to y |
| AR | 1366x768 | combined | 138 to 138 | 234 to 144 | 234 to 192 | 234 to 374 | 2/2 to 2/2 | y to y |
| AR | 960x600 | closed | 138 to 138 | 207 to 144 | 207 to 192 | 207 to 294 | 2/2 to 2/2 | y to y |
| AR | 960x600 | calculator | 138 to 138 | 207 to 144 | 207 to 192 | 207 to 294 | 0/2 to 0/2 | y to y |
| AR | 960x600 | learning | 208 to 208 | 248 to 144 | 248 to 192 | 248 to 512 | 2/2 to 2/2 | n to n |
| AR | 960x600 | combined | 208 to 208 | 248 to 144 | 248 to 192 | 248 to 512 | 0/2 to 0/2 | n to n |
| EN | 1920x1080 | closed | 134 to 134 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| EN | 1920x1080 | calculator | 134 to 134 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| EN | 1920x1080 | learning | 134 to 134 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| EN | 1920x1080 | combined | 134 to 134 | 351 to 168 | 351 to 256 | 351 to 638 | 2/2 to 2/2 | y to y |
| EN | 1366x768 | closed | 134 to 134 | 343 to 168 | 343 to 256 | 343 to 612 | 2/2 to 2/2 | y to y |
| EN | 1366x768 | calculator | 134 to 134 | 343 to 168 | 343 to 256 | 343 to 612 | 2/2 to 2/2 | y to y |
| EN | 1366x768 | learning | 134 to 134 | 234 to 144 | 234 to 192 | 234 to 374 | 2/2 to 2/2 | y to y |
| EN | 1366x768 | combined | 134 to 134 | 234 to 144 | 234 to 192 | 234 to 374 | 2/2 to 2/2 | y to y |
| EN | 960x600 | closed | 134 to 134 | 207 to 144 | 207 to 192 | 207 to 294 | 2/2 to 2/2 | y to y |
| EN | 960x600 | calculator | 134 to 134 | 207 to 144 | 207 to 192 | 207 to 294 | 0/2 to 0/2 | y to y |
| EN | 960x600 | learning | 201 to 201 | 248 to 144 | 248 to 192 | 248 to 512 | 1/2 to 1/2 | n to n |
| EN | 960x600 | combined | 201 to 201 | 248 to 144 | 248 to 192 | 248 to 512 | 0/2 to 0/2 | n to n |

Reading the table:

- 1366x768, tools closed: date 168 px and description 612 px in both languages (target 168 / 612 within 2 px), header 134 px EN / 138 px AR (target at most 134 / 138, equal to before); date, branch and description share one row. The spec asserts this and fails otherwise.
- Header height and visible rows are unchanged everywhere: the pilot corrects widths, it does not reduce height. The tracker's expectation of a header about 67/70 px shorter at 960x600 combined is NOT met. There the row is 512 px wide, the Fluid minimum is 16 rem (256 px) and the design says a constrained description takes a whole row, so the description wraps (201 EN / 208 AR, as before). The reduction depends on a narrower design choice (for example a smaller Fluid minimum or a compact branch); not decided here.
- At 960x600 with tools closed the row is 654 px. Below 48 rem the roles wrap on their minimum (container query), so date 144, branch 192 and description 294 stay in one row (134 / 138, as before). Without that rule the same window wrapped to 201 / 208 (seen in an earlier run of this slice, then fixed). The date is 144 px (role S minimum, 9 rem), not 168 px, in rows narrower than 48 rem.
- With the learning panel open at 1366x768 the row is narrower: date 144, branch 192, description 374 (all inside the role bounds).
- No horizontal page scroll in any of the 24 states (asserted).

## Phone width (390x844)

The journal row is 340 px wide (21 rem), below the 30 rem container threshold: every field fills its own line (non-Fluid fields `flex: 1 1 100%`, no max width), the same stacked full-width layout as on main. Measured, EN and AR: date, branch and description are each 340 px wide, aligned to the row edges, stacked in that order, no horizontal scroll (asserted by `fieldSizing.spec.ts`). Before this rule (review M1) the date sat alone at 144 px, the branch at 192 px and the description full width, which is ragged in RTL. Screenshots: `evidence/r4-1/phone-390x844-en-after.png`, `phone-390x844-ar-after.png` (both opened and inspected).

## Value and keyboard checks (all 6 locale/viewport combinations)

- A 500-character description is inserted in 50-character steps: no wrapper width changes at any step (maximum delta 0 px), the full value is kept, and after removing one character (the existing `maxlength` 500 is unchanged and still applies) the value is edited at its end and at its start. Tab from the branch reaches the description.
- The jsdom unit test cannot see layout; the e2e 500-character test above is the real no-width-change guarantee.
- 18-integer/10-fraction stock quantity: covered by a component test in an M-role Field (`123456789012345678.1234567890`, typing appends, value never altered, no `maxlength`, no inline width). Stock screens themselves are not converted in this slice.

## Screenshots

`evidence/r4-1/` (cropped to the top of the page, 48 colours, each under 25 KB): `en-1366x768-closed-before.png`, `en-1366x768-closed-after.png`, `ar-1366x768-closed-before.png`, `ar-1366x768-closed-after.png`, `en-960x600-closed-after.png`, `ar-960x600-combined-after.png` (calculator and learning panel open). All six were opened and inspected: after, the date is a compact field, the branch a medium select and the description fills the rest of the row (EN left to right, AR right to left, labels and required markers intact); before, the three fields are equal wide tracks; the 960x600 combined view shows the description on its own row under date and branch with the sticky Save bar above the calculator.

## Master forms

None converted. Parties, Cash accounts, Inventory items, Stocktakes and similar forms use the `.fields` auto-fit grid with spanning bilingual name pairs, parent-account pickers and long hints. A flex role on a grid cell would change alignment and spans on each of those screens, and the per-screen AR/EN visual QA needed exceeds this slice, so they are follow-ups (D-381 (d)). `Field`, `Combobox` and `SearchPicker` already accept `size`. Explicit cases for the follow-ups: date adornment (S), bilingual name pair (XL, two inputs only when both stay readable), parent-account picker (XL or a Fluid row), long hints and errors (stay inside the wrapper, which grows in height).
