# Design-system audit (task DS-A1)

One-time audit. No redesign and no code change. Tested commit: `ca63a867fff5d4576169b925a8b00046ccc21a27` (origin/main at audit time). Method: reading `src/frontend/packages/ui/src/tokens.css`, `src/frontend/apps/web/src/app.css`, `visual/visual.css`, `previews/preview.css`, `reportDesign.css` and the `.tsx` sources (grep for literal colours, sizes, inline styles, local dialogs and tables), plus the mock-based screenshots of `npm run qa:screens` (84 captured, all opened; see `docs/QA/UI-AUDIT-BACKLOG.md`). Screenshot references are `qa-artifacts/<locale>/<viewport>/<screen>--<state>.png` (git-ignored, regenerate at the commit above).

Layer: mock-based Visual QA only. Nothing here says anything about the real backend or the Windows (Tauri) shell. Only 12 screens are capturable with the mock, so every deviation outside those screens is source evidence only (marked "source only").

## 1. Inventory (as actually used)

| Area | What exists | Where |
|---|---|---|
| Tokens | Colour (brand, surface, text, status), type scale 12/13/14/15/16/17/20/24 px plus `--text-2xs` and `--text-key`, spacing `--space-1..6` (4 px base), radius sm/md/lg, two shadows, control height 38/40 px, sidebar 15rem, content max 72rem, text-size and density overrides | `packages/ui/src/tokens.css:1-125` |
| Typography | Body font stack via `--font-body`, Arabic stack via `:root:lang(ar)`; sizes through tokens except literals listed in 2.3 | `tokens.css:41,67` |
| Colours | Almost all through `var(--color-*)`; literal hex remains in about 25 lines (2.1) | `app.css`, `visual/visual.css`, `previews/preview.css` |
| Spacing | Mix of `--space-*` and about 94 `rem` literals in `app.css` (2.4) | `app.css` |
| Buttons | Global `button` rule plus `primary`, `ghost`, `danger`, `link`, `block`, `icon-button`; usage count in `apps/web/src`: primary 111, ghost 59, danger 21, link 15. No shared `Button` component, no size variants, no "secondary" name | `app.css:30-52` |
| Forms | `Field` wrapper (label, hint, error, `aria-describedby`), `.field` input/select styles, `Combobox` and `SearchPicker` in `packages/ui`; `fieldset`/`legend` styling | `components.tsx:61`, `app.css:58-110`, `packages/ui/src/Combobox.tsx` |
| Tables | `.table-wrap` + `.data-table` used in 56 places; `.jrn-grid` for the journal grid; `ResponsiveTable` exists but is used only by the DEV previews | `app.css:152-165,353-399`, `visual/cards.tsx:53` |
| Dialogs | `ConfirmDialog` plus `.dialog-backdrop/.dialog`; five hand-rolled copies (2.2) | `components.tsx:97`, `app.css:215-218` |
| Icons | Inline SVG set in `packages/ui/src/icons.tsx`; text glyphs still used for some affordances (2.5) | `icons.tsx`, `app.css:97` |
| Navigation | `AppShell` + vertical `CascadingMenu` (240 px sidebar), top bar with text links, `View` and `Favorites` menus, shared `Tabs` (used by 17 screens) | `packages/ui/src/AppShell.tsx`, `Tabs.tsx` |
| Responsive | One breakpoint 48rem (shell, tables, notes), one 40rem (`visual.css:76`), `pointer: coarse` blocks, `max-height: 34rem` for auth. No 1280/960 specific rules. Tauri minimum 960 px is not exercised by the capture layer | `app.css:277,304,477,514,552,563` |
| Feedback | `Banner` (4 kinds), `EmptyState`, `Loading` (plain text), page-level error banner; no shared error state component | `components.tsx:9,42`, `visual/cards.tsx:41` |

## 2. Deviations from the approved UI-1 system

Rule used: PHASE-UI-1 and `tokens.css` header ("Components must use these variables rather than literal values"); `docs/VISUAL-LOCALIZATION-QA.md` section 1 ("no competing components, no per-screen look-alikes").

### 2.1 Hard-coded colours (no token)
| Evidence | Deviation | Suggested token |
|---|---|---|
| `app.css:46` | Danger hover `#991b1b` | `--color-danger-strong` |
| `app.css:122-125` | Banner text colours `#7f1d1d`, `#065f46`, `#78350f`, `#1e3a8a` | `--color-*-text` per status |
| `app.css:43,45,54,147,189,204,245,246,259` | `#fff` (on-primary / white tile) repeated | `--color-on-primary`, `--color-white` |
| `app.css:183` | Auth gradient stop `#d9f3ee` | `--color-mint-strong` |
| `app.css:93,189,236,244` | `rgb(15 118 110 / .2)` focus tint, shadows and borders as `rgb()` literals (15 occurrences) | `--focus-tint`, `--shadow-*`, `--color-on-dark-border` |
| `app.css:349` | `var(--color-bg, #fff)`: `--color-bg` is not defined in tokens | use `--color-card` |
| `app.css:475-476` | `var(--color-success, #15803d)` and `var(--color-danger, #b91c1c)` with fallbacks that differ from the tokens (`#047857`) | drop fallback |
| `visual/visual.css:10,11,27,45-49,60` | Illustration and tone colours `#e9b44c`, `#eef1f8`, `#3f2a00`, `#fff` | tone tokens |
| `previews/preview.css:2,27` | `#fff7e6`, `#7a4a00` (DEV only, not in production bundle) | none needed |

### 2.2 Local re-implementations of shared components
| Evidence | Deviation |
|---|---|
| `pages/Branches.tsx:221`, `pages/Journal.tsx:88`, `pages/FiscalYears.tsx:273`, `pages/ChartOfAccounts.tsx:606` and `:636` | Five hand-written `<div role="dialog" aria-modal>` blocks beside the shared `ConfirmDialog` (`components.tsx:97`): each repeats focus, Escape and ids by hand; the Journal prompt dialog adds a form |
| `pages/LedgerReports.tsx:177-180`, `pages/FinancialStatements.tsx:124` | Hand-rolled `role="tablist"` with plain `<button role="tab">` instead of the shared `Tabs` (`packages/ui/src/Tabs.tsx`); the buttons carry no `.tab` / `.is-active` class, so the strip renders as two boxed buttons with no visible selected state (screenshots `ar/1366x768/trial-balance--default.png`, `en/1366x768/trial-balance--default.png`). Violates the permanent Tabs standard |
| `pages/Pricing.tsx:351,380,457,497,560,651` | Six tables use `className="table"`; no `.table` rule exists in any stylesheet (source only: the screen is not capturable with the mock). `data-table` is the standard |
| 27 tables in 11 files (update, PR 374: `Journal.tsx` fixed) | Still `className="table"`: Pricing 6, Taxes 4, Imports 4, FiscalClosing 3, ExchangeRates 2, PartyRoles 2, FlowModePolicy 2, ApprovalPolicies 1, CostCenterPolicies 1, AttachmentsPanel 1, CostCenters 1. Next remediation slice |
| `learning/LearningPanel.tsx:37` + `app.css:464-465` | Separate `.learning-example` table style |
| `pages/StockDocuments.tsx:24`, `NegativeStock.tsx:15`, `CommercialDocuments.tsx:21`, `Stocktakes.tsx:22`, `StockBalances.tsx:17`, `NegativeExceptionPanel.tsx:14`, `StockAdjustmentPanel.tsx:14` | Seven private number/money formatters (`money`, `num`, `qty`) beside `format.ts:56`; fraction digits differ (2 to 6) and are not currency-driven |
| `pages/AttachmentsPanel.tsx:21` | Private file-size formatter |
| `components.tsx`, `visual/cards.tsx` (`Banner`, `PageHeader`, `Card`, `Field`, `ConfirmDialog`, `EmptyState`, `MetricCard`, `ResponsiveTable`) | The components PHASE-UI-1 lists as shared live in `apps/web`, not in `packages/ui`; only shell, menu, tabs, pickers, icons, i18n and workspace code are in `packages/ui`. Consolidation target per policy section 1 is `packages/ui` |
| Buttons | No `Button` component: 111+ raw `<button className="primary">`; the `.view-menu-button`, `.fav-star`, `.jrn-remove` and `.icon-button` variants are page-local |
| Row action | "View" is an outlined button in the chart of accounts, "Open" is a plain link in the journal list (screenshots `en/1366x768/chart-of-accounts--default.png`, `en/1366x768/journal--long-text-many-rows.png`) |

### 2.3 Typography
| Evidence | Deviation |
|---|---|
| `app.css:308,338,340,539` | `font-size: 1rem` literals (touch variants) rather than `--text-heading` / `--text-md` |
| `app.css:443` | `font-size: 0.8em` (relative, outside the scale) |
| `app.css:366` | `var(--weight-normal)`: undefined (tokens define `--weight-regular`); falls back to inherited weight |
| `app.css:503` | `var(--text-small)`: undefined (tokens define `--text-sm`) |
| Top bar (`app.css:248` and `AppShell`) | Mixed treatments in one row: bold company name, grey non-interactive user name `Amal`, teal text links, bordered language button, text-glyph menu carets (`▾`) and favourites star (`☆`): `ar/1366x768/dashboard--default.png` |

### 2.4 Spacing, sizing and tokens
| Evidence | Deviation |
|---|---|
| `app.css:12,20,223,253,255,384,386,392,393,452,461,508,545` | `rem` literals (0.125, 0.25, 0.375, 0.5, 0.625, 0.75, 1.25, 1.5 rem) where `--space-1..5` exist; `--space-*` has no 0.625/0.375/1.25 step, so literals are partly structural |
| `app.css:20` vs `app.css:250` | `.content` is defined twice with different max-width (60rem, then `--content-max` 72rem) and `margin-inline: auto` is overridden by `margin-inline: 0` at line 250: content hugs the sidebar side and leaves the rest empty at 1920 px (backlog F-001) |
| `app.css:13,194,246` | Logo heights 32/48/34 px; `app.css:203,256,265,290` icon sizes 18/16/22 px literals; no `--icon-*` tokens |
| `app.css:408,410,423` | `--region-size` has fallbacks at the point of use and is set from JS; `--workspace-footer-height` is set by `WorkspaceFrame` (per the comment at `app.css:423`). Both are JS-set, not missing; document them as such, nothing to add |
| `app.css:369,387,422` | `--color-focus` used but not defined; fallback `currentColor`; two other focus styles exist (`app.css:52` 3 px outline, `:134` 2 px) |
| `visual.css` and `app.css` | Inline `style=` in 7 places, all for computed tree indentation or progress width: `pages/ChartOfAccounts.tsx:163`, `StatementMapping.tsx:158`, `InventoryGroups.tsx:83`, `InventoryAccounting.tsx:124`, `LedgerReports.tsx:269`, `CostCenters.tsx:134`, `Home.tsx:86` (acceptable for data-driven values, but the indentation is applied to an inline `<bdi dir="ltr">`, whose padding lands on the inline-end side of the start-aligned cell and so does not indent the text; padding on the `td` does: backlog F-005) |
| Page width | `.table-wrap` tables overflow inside cards at 1366 px: journal line grid `min-width: 64rem` (`app.css:354`) hides the last columns |

### 2.5 Icons and mirroring
| Evidence | Deviation |
|---|---|
| `app.css:97` | Error glyph `⚠` injected by `content:` text, not the SVG icon set |
| `AppViewMenu.tsx`, `favorites/Favorites.tsx:91`, `infoPanel` header | `▾`, `▸`, `×`, `☆` text glyphs for menu carets, panel collapse and close; the learning panel collapse glyph `▸` is not mirrored in RTL (`ar/1366x768/learning-panel--default.png`) |
| `app.css:322,325`, `packages/ui/src/Combobox.tsx:209` | The caret already uses `inset-inline-end` and the input padding is logical, but the input has `dir="auto"`: an empty input (placeholder) or Latin text resolves to LTR, so its padding is on the physical right while the caret sits at the left of the RTL container and is drawn over the Arabic placeholder (`ar/1366x768/journal-new-entry--dialog.png`) |

### 2.6 Responsive behaviour
Only one structural breakpoint (48rem). Not covered by captures: 1280x800, narrow, 960x600 (policy requires them for responsive screens). Source shows the shell collapses to a drawer below 48rem and tables scroll inside `.table-wrap`; unverified visually.

## 3. Proposed consolidation order (small reviewed slices; no wholesale redesign)

1. **Tokens first** (no visual change): add missing tokens (`--color-on-primary`, status text colours, `--color-danger-strong`, focus tint, icon sizes, `--color-focus`, `--weight-normal`/`--text-small` aliases or fix the two typos; document the JS-set `--region-size` and `--workspace-footer-height`) and replace literals in `app.css`/`visual.css`. Add a stylelint-style test that rejects new hex or `rgb()` literals outside `tokens.css`.
2. **Layout defect**: remove the duplicate `.content` rule so one max-width and one alignment apply (backlog F-001); decide centred or start-aligned and record it.
3. **Move shared components to `packages/ui`**: `Banner`, `PageHeader`, `Card`, `Field`, `EmptyState`, `Loading`, then a new shared `ErrorState` (title, cause, retry) and `Button`. Keep import paths via re-exports to keep slices small.
4. **Dialogs**: one `Dialog` primitive (focus trap, Escape, ids, backdrop) in `packages/ui`; migrate the five local dialogs and `ConfirmDialog` to it.
5. **Tabs**: migrate `LedgerReports.tsx` and `FinancialStatements.tsx` to the shared `Tabs` (visible selected state, keyboard, mirrored arrows).
6. **Tables and numbers**: one `DataTable` wrapper (`.table-wrap` + `.data-table`, ltr-value and no-wrap for dates and amounts, sticky header option); fix `Pricing.tsx` class; one `formatAmount(currency)` used by all pages (fraction digits per currency; decimal policy needs an owner answer, not an agent decision).
7. **Combobox/select RTL arrow** (remove the `dir="auto"` direction mismatch: reserve caret space on both sides, or inherit the page direction and isolate only the typed value) and top-bar item treatment (shared `TopBar` item variants; SVG caret icons instead of text glyphs).
8. **Responsive coverage**: extend `qa:screens` (reviewed change) with 1280x800, narrow and 960x600, then verify the 48rem rules.

Each slice follows `docs/VISUAL-LOCALIZATION-QA.md` section 2 (screenshots in both locales, opened and reviewed). Slices 1 and 2 carry no accounting behaviour; slice 6 touches number display only and needs the owner's decimals decision (see backlog F-009).
