# UI slice 4c: shared Pagination component, page-size preference, pilot screens

Status: implemented on `feature/ui-slice-4c-pagination-component` (Draft PR). Scope: roadmap slice 4c (`docs/UI-DESIGN-IMPLEMENTATION-ROADMAP.md`), spec section 7 "Universal Pagination", decision D-365 (UI sizes 25/50/100/200, default 50, server maximum 500 unchanged).

## What changed
- `packages/ui/src/Pagination.tsx`: `Pagination` (control), `usePagination(resetOn)` (page state), `usePageSize()` (preference), pure helpers `normalizePageSize`, `pageCount`, `pageWindow`. One implementation for Web and Tauri; no platform adapter.
- Control: range "a-b of n" (live region), first / previous / numbered / next / last buttons (inline SVG arrows, mirrored by one CSS rule under `[dir=rtl]`), "Page x of y" / «صفحة x من y», page-size selector, empty state "No records" with every control disabled. Native buttons and select: keyboard operable; `aria-current="page"`; after a user-driven page change focus moves to the current page button so a button that became disabled never drops focus.
- `usePagination`: the offset returns to 0 in the same render in which any `resetOn` value (search text, filters, sort) changes, so no request is sent for a stale offset; page-size change returns to page 1; if the server total shrinks below the current page the control moves to the last existing page (or page 1 when empty), not while a load is in flight. Selection, filter values and typed input live in the screen and are untouched.
- Preference: local key `user.pageSize` (number) mapped to the global server key `pageSize` (string `"25"|"50"|"100"|"200"`, `UserPreferenceRegistry`, PEnum, 16 bytes). No migration (registry only). Choosing the default 50 removes the row. The existing server store provides revision conflicts (If-Match), offline cache, import of the device value and sign-out cleanup (`clearWorkspacePreferences` iterates `PREFERENCE_KEYS`). The client validates the same allow-list; a stored invalid value falls back to 50; the request limit never exceeds 500.
- Pilot screens: Parties and Stock documents use the shared component (the copy-pasted Previous/Next block and the fixed page size 25 are gone). Journal and cash lists, and the other paged screens (items, balances, commercial documents, stocktakes, roles, approvals), are NOT touched (no total yet or later adoption, roadmap slice 8). No backend paging contract change.
- Strings: `pg.*` in `messages.pagination.ts` (AR and EN), `check-qa` passes.

## Tests (see the PR for counts)
Component/interaction: `packages/ui/src/Pagination.test.tsx` (EN LTR and AR RTL, first/last boundaries, page-size change, keyboard, focus, empty state, total shrinking on the last page, loading, filter reset, unsaved input and selection preserved, preference read/write/invalid/external change). Preference round trip: `ServerPreferenceStore.test.ts`. Pilot screens: `parties.test.tsx`, `stockDocuments.test.tsx`. Backend: `UserPreferenceRegistryTests` (key list and allow-list values; unit tests, no PostgreSQL, so `backend.yml` registry count is unchanged). Visual: `e2e-qa/pagination.spec.ts` (both pilot screens, AR and EN, 1920x1080, 1366x768, 960x600; first, middle and last page, page size 25).

## Visual comparison with the Revision 3 package screenshots
Compared `qa-artifacts/{ar,en}/*/pagination-*.png` with the package `pagination.png` captures (1920, 1366, 960; AR and EN). Matches: bar placement under the table with a top border, range at the inline start, the compact numbered group with filled current page, "Page x of y" and the rows selector at the end, mirrored arrows in RTL (first at the right edge in Arabic), the bar wrapping/aligning to the start at constrained widths.

Deviations (all deliberate):
1. Page-size choices are 25/50/100/200 (D-365), default 50; the prototype used 10/25/50/100 and a client-side demo.
2. Range text uses "of / من" (as specified for this slice) instead of the prototype's "/"; in Arabic the bidi algorithm shows the numbers of "51-100" right-to-left in reading order, as in the package.
3. Arrow icons are inline SVG (mirrored by CSS) instead of the prototype's text glyphs.
4. The prototype's 130 ms simulated loading state is not reproduced; the control exposes `loading` (`aria-busy`, no clamping while a request is in flight) and the screens keep their existing loading handling.
5. Gaps in the page window are "..." (decorative, hidden from assistive technology).
6. The bar is part of the card below the table and scrolls with the page; it is not sticky. At 960x600 the Stock documents table is wider than the card and scrolls horizontally inside its wrapper (existing behaviour, unchanged).
7. Digits are Western in both locales, consistent with the rest of HASM.

## Review follow-ups
- RTL arrow mirroring is now tested: `apps/web/src/paginationCss.test.ts` pins the single `[dir="rtl"] .pagebar .pg-arrow { transform: scaleX(-1) }` rule, and `e2e-qa/pagination.spec.ts` asserts the real computed transform of all four arrows (`matrix(-1, 0, 0, 1, 0, 0)` in Arabic, `none` in English). Mutation (`transform: none`) made both fail; restored.
- `loading` is not passed by Parties and Stock documents: neither list has a separate loading state (the first load shows the screen-level loader, later reloads keep the previous rows); the clamp only acts on a settled server total.

## Not run / limits
- Tauri compile check: NOT RUN here (Linux sandbox lacks the GTK/WebKit system libraries; no Rust or Tauri configuration changed; the bundle is the same shared frontend).
- PostgreSQL integration tests: not run and not added.
- Known limit (unchanged): offset paging can shift under concurrent changes.
