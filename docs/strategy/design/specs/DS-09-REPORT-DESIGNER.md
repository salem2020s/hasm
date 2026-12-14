# DS-09 Report designer (list/library screen and designer workbench)

Instance of PP-13 (structured designer, new interaction) in [../PAGE-PATTERNS.md](../PAGE-PATTERNS.md), row 2. Label: CONTRACT-DERIVED (`report-designer.md`), derived, needs fidelity review (no approved analogue beyond the shell/table baseline; G1 OPEN). Route status: gated, every route answers `501 report_designer_not_enabled` until a design store is registered. Task: T-UI-003 (2 units). Availability: until a real design store is registered every route answers `501 report_designer_not_enabled`: the UI shows the gated panel; permissions `company.reportdesigner.{design,run,share}`.

## 1. Screen A: designs library
`DataTable` of `GET /designs` (own + shared): name, base report, version, owner, shared flag, disabled flag, updated. Row actions (ActionMenu): Open, Run, Export, Share/Unshare (owner only), Disable (owner only; history never deleted). Create = pick base report from `GET /definitions` (the nine reports listed in the contract). Filters: base report, shared, mine.

## 2. Screen B: designer workbench
Header: design name (AR/EN), base report (immutable after first version), version, revision, sticky bar Save as new version / Run / Export / Cancel. Tabs: **Columns** (ordered list of base columns and formulas, AR/EN titles, subtotal toggle only for Money/Integer/Exact; max 40), **Formulas** (max 10; name `S` `^[a-z][A-Za-z0-9_]{0,39}$`, AR title, EN title, expression `Fluid` multiline LTR monospace; inline server check results; closed grammar, exact decimal), **Grouping & sorting** (groupBy max 3 from Text/Code/Date/Boolean/Integer; sort max 4), **Filters** (defaults per `GET /definitions` parameter kinds), **Chart** (bar/line/pie, category, 1..4 series; pie exactly 1; grouped: category = groupBy[0] and series need subtotal; the configuration form uses existing fields; chart RENDERING = NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): ChartView; fallback = the preview shows the result `DataTable` only and chart rendering is DEFERRED with a tracker row), **Preview** (run result). Tab indicators: `invalid` when server/shape errors exist, `dirty` when changed.
Layout: 1920 workbench left (60%) + live preview right; 1366 preview below as a tab; 960 only tabs (Preview is a tab). Column ordering by keyboard (Alt+Arrow equivalent buttons "Move up/down"; drag-and-drop optional extra, never the only way).

## 3. Rules shown, never enforced client-side
Formula validity, limits, sharing and ownership: the client shows counts against limits but the server decides; `412 revision_conflict` banner with `currentRevision` and "reload"; another user's private design = 404 page.

## 4. Acceptance
No formula evaluated in the browser; exports go through the shared export admission (`429`/`409` messages); preview rows use `kind` detail/subtotal/total with distinct text styles (not colour only); column titles are optional (`titleAr?`, `titleEn?`) but formulas need both AR and EN titles: the UI marks exactly what the contract requires; keyboard reorder; both locales at three sizes.
