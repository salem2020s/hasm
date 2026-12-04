# R4-5 evidence: shared list toolbar (tracker rows R4-F09, R4-F03, R4-5)

Branch `feature/r4-5-list-toolbar` (from `origin/main` 91078659). Decision D-389. Measured or observed in this session only; nothing here is an approved visual baseline.

## What was built
- `packages/ui/src/ListToolbar.tsx` (exported from `@hasm/ui`): search (with Clear on the input's own line) and tools, with debounced bounded search (250 ms, Enter/blur apply at once, `maxLength` 100 plus a slice), Clear, tools (`ColumnChooser`) and an optional single Create slot, then the existing `CollapsibleFilters`. It owns no query, total or range.
- Adopted by Journal, Cash vouchers, Cash transfers, Commercial documents, Parties and Stock documents. Parties now uses `requireTotal` (Stock documents already did; the tracker row was out of date for it). The 250 ms load delay of Parties and Stock documents was removed (the toolbar debounces).
- CSS: `.list-toolbar` block in `app.css` before the "Mobile web slice 3" marker; tokens only, logical properties. Messages: `lt.clear` (AR, EN) in `messages.pagination.ts`.

## Deliberate limits (D-389)
- Create stays in the page heading in all six screens (design allows it; keeps tour anchors and e2e selectors); the slot is unit-tested only.
- No Sort and no Export: none of these lists has a supported sort/export endpoint, so there is no count or export surface that could outlive a permission revocation.
- Cash lists get folded filters without a remembered flag (`persistId` is an allow-listed preference key).
- Journal keeps its explicit Apply submit; Clear also discards typed-but-unapplied values.
- Observed, not changed: at 960x600 the Journal and Commercial tables scroll horizontally inside their region (the last column is partly clipped at scroll start); the table markup and `DataTable` are untouched by this slice.

## Tests actually run (this worktree)
See the PR description for the final counts. New: `packages/ui/src/ListToolbar.test.tsx` (11: debounce and bound, Enter/blur, stale response, Clear semantics with column choice and unsaved note retained, Clear while folded, single status region and no sort/export, Create slot, keyboard and AR RTL / EN LTR, clamp after delete, Clear resets the page when the screen's own keys did not change); per-screen Clear tests in `parties.test.tsx`, `stockDocuments.test.tsx`, `commercialDocuments.test.tsx`, `paginationJournalCash.test.tsx` (journal, cash vouchers, cash transfers); `paginationRaces.test.tsx` missing-total case widened from three lists to all six.
- Mutation checks (each made tests fail, then reverted): no debounce, no length bound, Clear outside the always-visible row, Clear always shown, Clear without `onClear`, Clear without `pager.reset()` (caught by the page-reset test), Parties without `requireTotal` (caught by the widened missing-total test).

## Screenshots (opened and inspected)
`e2e-qa/pagination.spec.ts` gained `list toolbar default, applied (folded) and cleared` for the six screens: 36 tests, 138 screenshots (AR and EN at 1920x1080, 1366x768, 960x600), all opened (as 2x2 sheets per screen, locale and size) and inspected. Stock documents sheets are kept here: `stock-documents-{ar,en}-{1920x1080,1366x768,960x600}.jpg` (top-left default, top-right applied, bottom-left applied and folded, bottom-right cleared). Observed: search and Clear on one row with the Columns tool at the end, mirrored in RTL; Clear stays visible while the filters are folded; no overlap or clipping from the toolbar at any size; filter-only screens show Clear above the Filters bar only while something is applied.
