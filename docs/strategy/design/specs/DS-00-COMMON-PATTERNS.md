# DS-00 Common screen patterns (shared by every spec; read first)

Status: DERIVED, needs fidelity review. Consolidates what the approved baseline already fixes so that DS-01..DS-16 only state what is specific to their screen. Nothing here changes an approved design.

Baseline (authoritative, do not restate or override): `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` (sections 2-4, 6, 13, 15), `docs/DESIGN-FIDELITY-DOD.md`, `docs/PHASE-UI-1.md` (permanent Tabs standard), Revision 5 `docs/QA/design-enhancement/revision-5/specification/DESIGN-AND-ARCHITECTURE.md` and `ACCEPTANCE.md` (shell, 960x600 first usable business row), Revision 4 `REGRESSION-SPEC.md` (field sizing, header heights), owner decisions D-446/D-447 (workspace, calculator), requirement ids REQ-* in `docs/QA/design-fidelity-audit/TRACEABILITY-MATRIX.md`.

## 1. Layout at the three sizes (container = space after navigation and tool column; `ADAPTIVE_LIMITS` in `packages/ui/src/adaptiveLayout.ts`)
| Size | Navigation | Tool column (calculator side-docked default, Information Panel, Learning Mode) | Content rule |
|---|---|---|---|
| 1920x1080 | full (182 px) | docked beside the editor | operational screens use the whole remaining width (width policy `operational`); settings-like screens `bounded` (72rem, centred) |
| 1366x768 | compact (56 px) or full | docked when the editor keeps >= 560 px, else folded strip (44 px) or drawer | tables keep all business columns; rare columns go behind the existing `ColumnChooser` |
| 960x600 | compact or drawer | drawer or folded; tools never squeeze the editor below 560 px | first usable business row AND the action bar visible without page scroll (`minEditorHeight` 440 px); lines table may reflow to cards below 850 px container width |
Rules: every screen declares one width policy; list/report/document screens `operational`, setup/wizard/status screens `bounded`; no `max-width` per screen; no new tokens.

## 2. Component mapping (existing only: `packages/ui/src`)
`DataTable` (+`Pagination`, sizes 25/50/100/200, default 50, `useRowSelection`), `ListToolbar` (search 100 chars, 250 ms debounce, filters, create), `Tabs` (`invalid`/`dirty` per tab; panels stay mounted), `Field` with size role `XS/S/M/L/XL/Fluid` (`fieldSizing.ts`), `Combobox`, `SearchPicker` (server-paged lookup), `ActionMenu`, `HorizontalScrollRail`, `WorkspaceFrame`/`WorkspaceLayout`, `LanguageSwitcher`. Page-level pieces already in `apps/web/src`: unsaved guard (`useUnsaved().guard`), `AttachmentsPanel`, `DocumentActivity`/`NotificationCenter` deep links, `ExportGate` busy/rate-limit messages. A screen needing a control that does not exist stops and asks the lead (no one-off CSS).

## 3. Mandatory states (every screen implements all; message keys in the AR and EN catalogs)
loading (`DataTable.loading`, skeleton text, no layout jump); empty (explains why and the next action, never a blank table); error (`{error:<code>}` mapped to a translated message, code kept in a details line; focus returns to the failing field; input preserved); read-only (record status or licence read-only: controls disabled with a reason, data selectable and exportable); permission-denied (403 = a full-page denial with no data and no existence hint; hidden actions are NOT enough, server decides); stale (412 `revision_conflict`: banner "reload", user input kept); gated/not enabled (`501 ..._not_enabled`, D-214 closed gates: a neutral "not available" panel, never a fake working screen).
No amount is computed in the browser: totals, differences, journal previews and statuses come from the server as exact decimal strings; the client only formats (locale-aware, digits per user setting, `bdi` LTR for numbers).

## 4. Keyboard and accessibility (WCAG 2.2 AA)
Tab order follows reading order in both directions; arrow keys mirror in RTL (`Tabs` already does); `Enter` submits the focused form only from a field, never from a table; `Esc` closes dialogs and returns focus to the opener; tables are one focusable labelled region with row-level actions reachable by keyboard; every icon-only button has an accessible name; errors are announced (live region) and linked with `aria-describedby`; status never by colour alone; target size >= 24x24 px; focus visible; no keyboard trap in drawers.

## 5. RTL / LTR
Same function and same information order; layout mirrors by logical properties only; numeric columns align to the end edge; amounts, codes, dates, GUID-like references stay LTR inside `bdi`; Arabic labels may be longer: fields wrap to a new row before narrowing (REQ-FIELD-1); action order mirrors (primary at the inline-end).

## 6. Acceptance-criteria template (each spec fills the specific numbers)
A1 both locales render with no clipping, overlap or unintended scrolling at the three sizes with tools closed and with calculator+Information Panel open; A2 first business row and action bar visible at 960x600; A3 all states of section 3 reachable by a test; A4 keyboard-only completion of the main task; A5 no client-side money arithmetic; A6 unsaved input survives tab switch, tool toggle, language switch (state preservation); A7 Web and Tauri identical (no platform branch except the allowed adapters); A8 refusal codes enumerated against both message catalogs (a test lists the codes).
Test hints: Vitest component tests with mock API in `ar` and `en`; `e2e-geometry` for measurable layout; `e2e-qa` screenshots at 1920x1080, 1366x768, 960x600 in both locales opened and inspected (`docs/VISUAL-LOCALIZATION-QA.md`); `tools/verify/check-qa.js` static language rules.

## 7. Fidelity labelling used in every spec
`BASELINE-DERIVED`: layout and interaction follow approved Revision 4/5 patterns and v1.0 only. `CONTRACT-DERIVED`: field and column lists come from a committed API contract. `NEEDS FIDELITY REVIEW`: no screen-level approved Codex design exists; the independent design-fidelity reviewer must compare the production screenshots against the approved baseline patterns (not against this spec alone).
