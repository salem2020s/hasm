# UI design token reconciliation (UI roadmap slice 1a)

Baseline: owner-approved Codex "HASM Revision 3 Final" package (owner mandate 2026-12-02). Production: `src/frontend/packages/ui/src/tokens.css`.

## Method and result

The package `tokens.css` was compared with the production file (full-file `diff`, then token by token). The two files are **byte-identical** (same 1 + sections: brand, surfaces and text, status, typography, spacing, shape, interaction, layout, Arabic overrides, text-size and density preferences, reduced motion, `.ltr-value`). The package was derived from the production UI-1 tokens, so no token value needs to change and no token is renamed. Production has no dark theme and neither does the package, so only the light theme is checked.

| Token group | Tokens | Package = Production | Action |
|---|---|---|---|
| Brand | `--color-primary #0f766e`, `-primary-strong #0b5d57`, `-secondary #14b8a6`, `-sidebar #0b474a`, `-sidebar-hover #11595c`, `-sidebar-active #0f766e`, `-sidebar-text #e6f4f1`, `-sidebar-muted #9cc9c4`, `-gold #f59e0b`, `-navy #1b2a4e`, `-mint #e6f4f1` | yes | identical |
| Surfaces/text | `--color-surface #f3f6f8`, `-card #fff`, `-text #1f2937`, `-text-muted #4b5563`, `-border #d6dde3`, `-border-strong #b6c0c9` | yes | identical |
| Status | danger `#b91c1c`/`#fef2f2`, success `#047857`/`#ecfdf5`, warning `#b45309`/`#fffbeb`, info `#1d4ed8`/`#eff6ff` | yes | identical |
| Typography | `--font-body` (Segoe UI Variable Text stack; Arabic stack with Tahoma); scale 0.7/0.75/0.8125/0.875/0.9375/1/1.0625/1.25/1.5rem; weights 400/500/700; leading 1.3/1.5 (AR 1.4/1.65) | yes | identical |
| Spacing | `--space-1..6` = 0.25/0.5/0.75/1/1.5/2rem | yes | identical |
| Shape | radii 0.375/0.5/0.75rem; shadows sm/md | yes | identical |
| Focus | `--focus-ring: 0 0 0 3px #fff, 0 0 0 5px var(--color-primary)`; `--color-focus` | yes | identical |
| Density/size | `--control-height 2.375rem`, `--touch-target 2.25rem`, `--table-pad-y var(--space-2)`, `--check-size 1.125rem`, `--control-height-lg 2.5rem`; `data-text-size` large/xlarge and `data-density="comfortable"` overrides | yes | identical |
| Layout | `--sidebar-width 15rem`, `--header-height 3.25rem`, `--content-max 72rem` | yes | identical (**the universal 72rem cap on operational screens is SUPERSEDED by D-447, owner decision 2026-12-05**) |
| Motion | `--transition 120ms ease-out`; reduced-motion 0ms | yes | identical |

## Contrast (WCAG 2.x, computed from the hex values, light theme)

| Pair | Ratio | AA text (4.5) |
|---|---|---|
| text on card / surface | 14.68 / 13.52 | pass |
| text-muted on card / on surface (table headings) | 7.56 / 6.96 | pass |
| white on primary | 5.47 | pass |
| primary on card / on surface | 5.47 / 5.04 | pass |
| sidebar-text on sidebar / on sidebar-active | 9.22 / 4.84 | pass |
| sidebar-muted on sidebar | 5.74 | pass |
| danger / success / warning / info on their soft fills | 5.91 / 5.21 / 4.84 / 6.16 | pass |

## Audit 001 F-108: control-boundary contrast (documented deviation from the package)

WCAG 1.4.11 (non-text contrast) needs 3:1 for the boundary of a form control. Control borders used `--color-border-strong` (#b6c0c9, identical in the package) at only 1.85:1. A NEW token **`--color-control-border: #7f8c99`** is added and used ONLY for control boundaries; `--color-border-strong` keeps the package value #b6c0c9 for decorative rules, popovers, placeholders and the journal total rule, and `--color-border` and every text token are unchanged. The deviation from the owner baseline is therefore limited to control boundaries (same hue, darker).

Selectors switched to `--color-control-border` (`app.css` unless noted): `button` (all buttons, including the combobox toggle), `.field input` / `.field select`, `.field textarea`, `.add-company-btn` and its `:hover`, `.calc-bar-btn[aria-disabled="true"]:hover` (disabled calculator button), and `.pv-search` (`previews/preview.css`, search box). Unchanged on `--color-border-strong`: `.loading-spinner`, `.chip-off`, `.change-base`, `.add-company-btn .company-badge`, `.combobox-list`, `.combobox-empty`, `.jrn-grid tfoot`, `.calc-float`, `.tour-popover`, `.help-menu-list`, `.empty-state`, and the report row rules.

| Pair | Before | After | Need |
|---|---|---|---|
| control border on card #fff | 1.85 | 3.43 | 3.0 |
| control border on surface #f3f6f8 | 1.70 | 3.16 | 3.0 |
| control border on mint #e6f4f1 | 1.63 | 3.04 | 3.0 |
| text-muted on surface (read-only value) | 6.96 | 6.96 | 4.5 (already AA) |
| text-muted on card | 7.56 | 7.56 | 4.5 |

Test: `apps/web/src/contrastTokens.test.ts` pins both tokens and the selector split. Needs an independent visual/accessibility review.

## Non-token difference found and applied

The package `workspace.css` has no explicit table-heading rule; it keeps headings compact (12px, `--color-text-muted`, `text-align:start`) and cells with `<bdi>` values `nowrap`. Production already matches the heading style (`--text-xs`, muted, surface background). The owner-requested **table-heading no-wrap rule** is added in `apps/web/src/app.css`: `.data-table thead th, .jrn-grid thead th { white-space: nowrap; overflow-wrap: normal; word-break: keep-all }`, with `.th-wrap` as an explicit opt-out. Wide tables already scroll inside `.table-wrap`. Logical properties only, so it is the same in EN LTR and AR RTL. Test: `apps/web/src/tableHeadingCss.test.ts`.

Deviation: the package has no such rule; this is an owner instruction layered on the baseline, not a change to its look.
