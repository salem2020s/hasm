# UI roadmap slice 3a: shared table component and journal editor Option A

Scope (bounded): (a) one shared table component in `packages/ui` used first by the journal lines grid; (b) the journal editor presented as the package's Option A (the default and, per `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` section 5, the only built layout). No backend, migration or accounting change. Baseline: the Codex Revision 3 Final package, read as untrusted reference data (journal editor in `index.html`/`workspace.js`/`workspace.css`/`adaptive.css`, screenshots `*-journal-0-closed.png`); nothing was copied, it is reimplemented on the HASM architecture.

## Gap list (main before this slice versus the package)

| Area | Package (Option A, "Compact") | Main before | Action |
|---|---|---|---|
| Lines grid | sticky head, no-wrap headings, numeric columns at the end edge, empty/loading handled by the table | `.table-wrap` + `.data-table` hand-written inside Journal.tsx; headings no-wrap (1a); no shared sticky head, sort, empty or loading support | NEW shared `DataTable` (+ `useRowSelection`) in `packages/ui`, used by the lines grid |
| Document card | title + status pill at the card header | status only in the page description | status chip in the card header |
| Header fields | Date, Branch, Description in one row | stacked | one responsive row (grid) |
| Add line | in the lines card header bar | button below the table | moved to the card header (same handler and `data-tour`) |
| Totals / balance | totals bar always visible under the lines | per-currency totals (tfoot, kept) and the server balance line (saved entries only) | live difference bar with an equal/differs chip (display only) |
| Save/Cancel | sticky footer, always visible | in-flow `.actions` | sticky action bar (`jrn-actions`, above the workspace footer) |
| Second layout "B Structured" | present in the prototype | not built (spec section 5: not built unless the owner asks) | none; there is no layout preference to default, see Deviations |
| Already matching | shared Combobox for the account, explicit column sizing, focusable labelled scroll region, row headers, remove per line, terminology (slice 1b), calculator insertion contract (slice 5), Information Panel, pagination of the list (slice 4c) | unchanged | |

## What changed

- `packages/ui/src/DataTable.tsx`: scroll wrapper (`role=group`, labelled, `tabIndex=0`), sticky header (default), density (`compact`/`comfortable` token classes), optional sort indication (`aria-sort`, header button, only where the screen passes `onSortChange`; the component never sorts), empty and loading rows spanning all columns, `numeric` columns aligned with logical `text-align: end` (amounts stay LTR `bdi`), optional `useRowSelection`. No catalog strings: labels come from the screen.
- `apps/web`: `Card` takes optional `actions`; Journal.tsx uses `DataTable`, the card-header status chip and Add line, the difference bar and the sticky action bar; 3 new AR/EN strings (`jrn.difference`, `jrn.diff_equal`, `jrn.diff_unequal`); CSS in `app.css` (logical properties only, placed before the mobile slice block).
- Unchanged by design: all journal business logic (validation, balancing, currencies, dimensions, approvals, permissions, revisions, unsaved-input guard, calculator opt-in, terminology). The difference bar is display only and shows a chip only for a single-currency draft; with several currencies it lists each difference without a verdict because balance is decided in the base currency by the server.

## Deviations from the package (and why)

1. Layout B and a layout choice: not built (approved spec section 5). No layout preference is stored or read, so "default for users with no stored choice" holds trivially; a test asserts a stray stored value changes nothing.
2. Cancel edits: the package has a Cancel button in the footer. Main keeps "Back to the list" in the page header (guarded by the existing unsaved-changes prompt); a second discard path would be new behavior.
3. Narrow windows: the package turns rows into stacked cards under 850px. Main keeps the grid with horizontal scrolling inside the focusable wrapper (QA-17); a card mode is a separate slice.
4. Branch and "Allocation and rate" stay as columns (the package folds them into a "Line details" disclosure); removing columns would hide existing functionality.
5. Header card title keeps the existing glossary string (بيانات القيد / Entry details).
6. The sticky header lives inside the wrapper (max height `min(65vh, 40rem)`), not the page, so a very long entry scrolls inside the grid.

## Review round 1 fixes (PR 425 review)

- Sticky bar vs keyboard focus: the editor measures the bar (`--sticky-bar-height`, removed on leaving) and `:root` scroll padding is footer height plus bar height. `e2e-qa/journalEditor.spec.ts` Tabs through six lines in EN/AR at every viewport and asserts no focused line control ends below the bar's top; the check was proven by mutation (removing the padding rule fails it at 960x600).
- Docked calculator: the bar's offset is the measured workspace footer height, so it sits above the docked calculator region (checked in `calculator-journal--docked` at 960x600).
- The equal/differs chip shows only for a single base-currency draft (the server's criterion); a foreign-currency draft lists its difference with the currency code and no verdict.
- `journalStickyCss.test.ts` pins the sticky rule and the scroll-padding rule.

## Tests

See the PR description for the commands and counts actually run.
