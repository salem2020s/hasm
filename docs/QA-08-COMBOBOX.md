# QA-08: shared searchable Combobox

Owner-approved global UX requirement (manual QA 2026-11-29, section 5.1): selection fields let users type letters or codes to find options, never accept arbitrary values. One component, `Combobox` in `src/frontend/packages/ui`, used identically by Web and Tauri.

## API (`@hasm/ui`)

`<Combobox id label options value onChange clearable disabled required invalid describedBy placeholder emptyText selectedLabel testId />`

- `options: { value, label, code?, labelAr?, labelEn?, searchText?, disabled? }[]`; `label` is already in the current locale, `code` is shown as `code — label` and ranked first, the other fields only widen search.
- Controlled: `value` ("" = none), `onChange(value, option | null)`. Called only with a listed option or "" (clear button). Free text is never committed; Escape, Tab and blur restore the selection text.
- `normalizeSearch` (exported): case, Latin accents, Arabic diacritics and tatweel, alef/hamza forms, ta marbuta, Arabic-Indic and Persian digits. All typed tokens must match (any order); ranking: code prefix, label prefix, other.
- ARIA 1.2: `role=combobox`, `aria-expanded/controls/autocomplete/activedescendant`, `role=listbox/option`, `aria-selected`, `aria-setsize/posinset`, polite result count.
- Keys: type, ArrowUp/Down (open and move, disabled skipped), Home/End/PageUp/PageDown (open), Enter (picks; never submits while open), Escape (closes only the list), Tab (no commit). IME composition respected.
- Large lists: windowed above 100 rows (36px rows, 44px on touch), debounced filter above 1500 options.
- Styling: tokens and logical properties in `app.css` (`.combobox*`), mobile 44px targets. Messages `combobox.*` in `messages.base.ts` (English defaults if absent).
- Use for large or dynamic lists. Short fixed enumerations (type, status, nature) stay native `<select>`. Server-paged lists keep `SearchPicker`.

## Rolled out (this slice)

Company profile country; regional settings time zone; currencies (base and additional currency pickers); chart of accounts parent selector (account editor and move dialog); cash vouchers (the cash-account field, the counter account of every line, the list filter by account) and cash transfers (source, target and the list filter by account), D-418. Then, D-420: the cash accounts screen (list filter by branch and the editor branch field), the cost centers editor (branch and parent) and the cost center policies screen (the account to require a cost center for, and the cost center).

## Candidate screens for later slices

Not changed here. Journal account selector (`Journal.tsx`, deferred: another PR edits that file), customers and suppliers (Parties, party roles), items (InventoryItems, StockDocuments, Stocktakes, Pricing), warehouses, branches, cost centers (CostCenters, CostCenterPolicies), tax codes and classes (Taxes, TaxClassPicker), units, cash accounts, exchange rates currency pair, ledger report filters (account, party), statement mapping accounts, fiscal closing accounts, account currency (`ac-currency`).
