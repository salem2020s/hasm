# Field, form and toolbar contracts

## Size the value, then allocate the row

Use the approved Field, Combobox and SearchPicker. A field declares a semantic role once. Put the width on its labeled wrapper, let the input fill that wrapper and keep hint/error text inside it. Resolve logical sizes in rem after applying the user's text setting. A date picker needs space for its calendar affordance. A localized status select needs its longest label and arrow. Neither belongs in a fixed three-character currency slot.

| Category | Min / preferred / max (rem) | Typical assignments |
|---|---|---|
| XS | 4.5 / 6 / 8 | Three-letter currency or short unit code. Upgrade if an option includes the full name. |
| S | 9 / 10.5 / 13 | Native date, short status, percentage. Validate calendar icon, longest translated status and sign. |
| M | 12 / 16 / 22 | Document reference, search, ungrouped quantity, normal branch selector. |
| L | 16 / 23 / 30 | Grouped money, exchange rate with precision, standard name picker. |
| XL | 20 / 32 / 42 | Bilingual account, customer or item name, longer selected option combining code and name. |
| Fluid | 16 / remaining row / 64 | Notes, descriptions, narrative errors. At constrained widths use a whole row. |

These are allocation targets. Apply min(100%, minimum) to the wrapper, reserve adornment space and let a field wrap to a fresh row before narrowing it. Allow a short memo to share the header. Keep narrative textareas vertically resizable. Use a two-column bilingual name pair only when both inputs stay readable. Never change width while typing. Width cannot impose maxlength, decimal scale or trimming.

Chromium text measurements in verification/widths.csv include 20 samples in the actual frontend control font. A 28-digit ungrouped stock quantity required 228 of the 230 available pixels in English at M. Grouped quantities, signs, steppers or a larger text preference require L or a full-width edit detail. The tested English long account name used 389 of 486 pixels at XL. The Arabic equivalent used 377. The journal date used a native control in all 24 viewport/tool comparisons. Other width probes used plain inputs. Recheck native date, select arrows, numerals and Windows fonts on target hardware. Label width and placeholder width are separate from value width.

Sources for bounds include Inventory/StockDocumentModel.cs and StocktakeModel.cs (up to 18 integer and 10 fractional digits), commercial money formatting in CommercialDocuments.tsx and the shared number-formatting policy. Party codes accept up to 30 characters, display names 200 and notes 1000 in Parties.tsx. Journal description accepts 500. Valid strings longer than the preferred size remain selectable, scrollable and editable to either end. Display the full selected picker label in the option list or adjacent wrapping text, including for keyboard users. Copy the underlying exact value. Localize display through the existing formatter and isolate mixed-direction values with bdi. Do not round a value to fit its column.

## Adaptive operational forms

Use flowing rows of labeled groups. Align the control edges within each row. Place labels above controls and let a translated label wrap. Use the existing error IDs and aria-describedby. Keep source order equal to reading and keyboard order. Reserve error space only when a message exists. Render one error for a bilingual pair that requires either name. Keep a required parent-picker instruction long enough to understand. Long errors may increase height without covering the next row.

Journal Option A keeps date, branch, description and entry lines together. Give description remaining space. Keep the document number or new-draft identity and status visible with the permitted actions. Attach debit and credit per currency to the command area. Use the posted/server base total only when available. Never sum unlike currencies. Keep line-entry grid focus and cell values through reflow. The lab pins the action/total bar above the measured workspace footer. With many currency groups, cap that bar and offer an accessible totals detail to keep the current currency and Save reachable. Validate this case before release.

Use available content width, measured after sidebars, splitters and panels. Keep WorkspaceFrame's stable main node, rail, drawer, modal focus return and bottom-region height cap. At narrow widths place date and branch before description. Long grids scroll inside their own labeled region. Keep sticky actions clear of the Calculator, page zoom and browser safe areas. A disclosure can hold optional notes or a short history. Its title exposes any error within, and error navigation opens it. Create, submit, approve and post retain their individual permissions, confirmations and disabled-state explanations.

## Shared list toolbar and Pagination

Order the search, common filters and allowed sort together. Position Create at the action end of the same wrapping toolbar, or in the existing heading when that preserves visibility. One Create control per scope. The next row contains secondary filters behind the existing CollapsibleFilters control. Keep the applied-filter summary, clear action and relevant count visible when folded. Clear resets only this list's search and filters and returns to the first page. Preserve column choice and unrelated workspace state. Hide Clear or disable it meaningfully when there is nothing to reset.

Use one page-state owner for query, filter, sort, offset/cursor, limit and return position. Debounce literal text search, cancel superseded reads and reject stale responses by query identity. Reset to page one after filter/sort changes. Opening a record and returning restores the same query and focused row where still available. Announce loading and the resulting range once. Recover from deletion of a final-page row by clamping and refetching. Support retry with the previous query.

The approved pagination.js is exercised directly in revision3/refined.html. It keeps first/previous/numbered/next/last, mirrored arrows, range, page size and focus recovery. Client-side rows are demonstration data. Production requires authorized server filtering, stable ordering plus a unique tiebreaker and paging. The approved example shows 10/25/50/100. Current shared Pagination offers 25/50/100/200, defaults to 50 and caps the requested limit at 500. Preserve the implemented contract and endpoint-specific clamps. O-3 remains listed in the design specification. At the reconciled main revision, Journal, Cash vouchers, Cash transfers, Parties, Stock documents and Commercial documents use shared Pagination and require a server total. Preserve useLatestRequest, requireTotal and endpoint scope. For other feeds lacking an exact total, use a known range and supported navigation. Disable impossible controls. Show sort only for supported ordered queries and Export only for an authorized endpoint. Exports follow the full filtered result, chosen columns and server limits. A report's financial total is for its declared scope across pages.

## Density and tokens

Adopt role width tokens in packages/ui alongside the existing approved palette and spacing scale. Prototype CSS selectors bind specific fields for comparison only. Reusable implementation should expose role and size on Field. Use var(--color-mint), --color-primary-strong, --color-primary, --color-card, --color-danger and --focus-ring from tokens.css. Use the current --color-control-border (#7f8c99) for input boundaries. Retain the approved Segoe/Tahoma stacks and Arabic leading.

| Preference | Control minimum | Table vertical padding per side | Form / tab rhythm |
|---|---|---|---|
| Standard (proposed new-user default) | 2.375rem | .5rem | .75rem horizontal group gap, .5rem row gap, existing tab height |
| Compact | at least 2.375rem for text inputs | .25rem | .5rem group gap, reduce card padding by one spacing step, 2.25rem minimum tab target |
| Comfortable | 2.75rem or existing larger text-size override | .75rem | 1rem group gap, .75rem row gap, 2.75rem tab target |

Width correction, keyboard focus, draft preservation and error access apply at every density. Density is optional. Keep controls at least 44 CSS pixels on coarse pointers, maintain approved font size, and test 200% zoom. Apply larger text overrides last so a density setting cannot shrink them. Current DisplayPreferences.ts supports compact (default) and comfortable. Preserve stored comfortable; preserve the rendered spacing of legacy compact when introducing the new model. A versioned decoder should map a legacy compact display to its visually equivalent Standard, while keeping an explicit historical choice if product adopts different migration semantics. Only a user selecting the new Compact should get tighter rows. Distinguish an absent record from an explicit value where the old store removed defaults. Use the existing authenticated preference registry and conflict/restart handling. Keep learning settings, panel state and business drafts independent.
