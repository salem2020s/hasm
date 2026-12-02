# Number formatting policy (owner decision 2026-12-02, section 5; decision D-340)

Scope: DISPLAY of numbers in the shared React frontend (Web and Tauri, one implementation). Display formatting never alters stored amounts, accounting calculations or existing rounding contracts (pricing, tax, posting, costing stay on the server). Nothing here adds an API call, a setting or a migration.

## 1. The central module

`src/frontend/apps/web/src/format.ts` (the existing display-format module, extended; no second system). One engine works on the exact decimal STRING as the API sends it (no JS float arithmetic on amounts) and is reached only through the typed functions below. `reportComponents.tsx` (`Amount`, `AmountCell`) already routes through it.

| Policy class | Function | Precision source | Trailing zeros | Example |
|---|---|---|---|---|
| Money | `formatMoneyText(v, f, {code, minorUnits})`, `formatAmountText(text, f, minDecimals)`, `currencyDecimals` | Ledger amounts (journal, ledger, statements): minor units of the CURRENCY: `minorUnits` of the company currency (`GET /company/currencies`, `CompanyCurrency.minorUnits`) when known, else the ISO 4217 table `isoMinorUnits`. COMMERCIAL line amounts and tax amounts: the company policy that rounded them, the `moneyDecimals` (0-6) of the pricing policy (`PricingPolicy.moneyDecimals`, `GET /company/pricing/policy`, also in each pricing snapshot and resolution `policy`) and of the tax policy (`TaxPolicy.moneyDecimals`, `GET /company/taxes/policy`); see Q-2 | padded to the minor units, extra zeros removed | JOD `125.5000` -> `125.500`; USD `100.0000` -> `100.00`; JPY -> `100` |
| Quantity | `formatQuantityText(v, f, unitDecimals)` | `decimals` of the unit of measure (`InventoryUnit.decimals`, `StockItemUnit.decimals`) | padded to the unit decimals, extra zeros removed | `5.0000` (3) -> `5.000` |
| Unit cost / unit price | `formatUnitCostText(v, f, decimals)` | its OWN scale, independent of the currency: pricing policy `priceDecimals` when the screen has it, else 2 as a minimum; every significant decimal is kept | extra zeros removed | `12.345600` -> `12.3456` |
| Exchange rate | `formatRateText(v, f)` | the server digits (up to 10 decimals) | never trimmed | `0.7100000000` stays |
| Percentage | `formatPercentText(v, f, minDecimals)` | significant decimals (rates 4 decimals on the server) | removed | `12.5000` -> `12.5%`, `100.0000` -> `100%` |
| Count / integer | `formatCountText(v, f)` | none | n/a | `1234567` -> `1,234,567` |

Common rules:
* **Display rounding mode: none.** Only trailing zeros beyond the configured precision are removed and missing ones are added. A non-zero digit is never dropped: a value with more decimals than the configured precision shows ALL of them (so a configuration or data mismatch is visible, never silently rounded). Parsing the shown text back at the stored precision gives the stored value (property-tested, `numberPolicy.test.ts`).
* **Missing precision falls back safely:** unknown unit decimals -> all significant decimals as received; unknown currency -> ISO default 2 (and still never drops a digit); `null`/`undefined`/NaN -> empty text; non-numeric text -> returned unchanged.
* **Thousands and decimal separators:** "," groups, "." is the decimal mark, for both `ar` and `en` (this is what the app does today). **Digits:** Latin by default; Arabic-Indic when the company setting `numeralSystem = arabic-indic` (`applyNumerals`, digits only, separators unchanged). The UI language does not change the digits.
* **Negative:** a real minus U+2212 (`MINUS`, same as the PDF export), no parentheses (the accounting screens use the minus plus the negative style today). **Zero:** shown padded (`0.000`), muted by the report components, no sign for negative zero, never hidden.
* **RTL:** every number is its own left-to-right isolate (`<bdi dir="ltr">`, `.ltr-value`/`.num` cells), never one isolate around several values (the journal balance line and the information-panel base totals now isolate each value and the currency code separately); amounts that must not wrap use `nowrap`.
* **Huge values:** string based, so any size is exact (15 integer digits is the server maximum).
* A JS `number` input is accepted only for legacy call sites (converted by its shortest decimal text); new code passes the API string.
* **What the real backend sends** (read from `*Endpoints.cs`): journal, ledger report, statements and year-end amounts are `decimal.ToString("0.0000")`, always 4 decimals, regardless of the currency (JOD 3, USD 2); exchange rates have 10. So the 4 decimals in the journal (F-009) were the raw API text shown unformatted, the mock is faithful. The trial balance already showed the currency decimals; the journal now does the same.

## 2. Decisions taken and owner-visible questions

* Q-1 (owner-visible, current behaviour kept): with Arabic-Indic digits the display modules use Latin separators ("١,٢٣٤.٥٠٠"), while the INPUT formatter (`amountInput.formatAmount`) uses Arabic separators (U+066C / U+066B). The glossary and QA documents do not decide; no change in this slice.
* Q-2 (company policy, resolved as a source, one owner question left): the owner decision says money precision follows "the applicable configured currency AND company policy". A company money-precision policy ALREADY exists: `PricingPolicy.moneyDecimals` (0-6, the scale of a line amount; `priceDecimals` 0-6 is the scale of a unit price; both round half away from zero once, `PricingModel.cs:27`) and `TaxPolicy.moneyDecimals` (tax amounts). They are stored rounding contracts of the commercial documents, so a commercial document display must follow them, never contradict them: once Q-2a is answered, slice 2 would use `moneyDecimals` of the policy version (NOT decided: adopting it for display is pending Q-2a)  in the document's snapshot (else the current policy) for line and total amounts, `priceDecimals` for unit prices (class Unit cost), and the currency minor units for ledger amounts (journal, reports). The engine never drops a digit, so a value stored with more decimals than the shown minimum is still shown in full. OPEN owner question Q-2a: the policy `moneyDecimals` is company-wide while currency minor units are per currency (e.g. policy 2 on a JOD document, JOD has 3). Which one governs the DISPLAY of a commercial document in a currency with different minor units (proposal: the larger of the two, so nothing the ledger can hold is hidden)? Until answered, slice 2 does not change commercial displays beyond grouping. A separate "company display policy" (symbol/code placement, extra display digits) does not exist and is not invented (future configuration, owner-approved design and migration needed).
* Q-3: the reports use the ISO table (`isoMinorUnits`) because they do not read the company currencies; the journal uses the configured `minorUnits`. They coincide for the shipped currency dataset; if a company could ever configure different minor units, the reports would need the currency lookup (one extra existing call).
* Q-5 (recorded limitation): a user who cannot view currencies gets no `minorUnits` and no base currency, so the typed totals of a NEW draft with a blank line currency show the ISO default of 2 decimals (JOD `125.5` as `125.50`); only trailing zeros differ, no digit is lost, saved entries are unaffected.
* Q-6 (recorded limitation, slice 2, D-343): stock VALUES, totals and the GL reconciliation figures (`rec.ledgerValue`, account `ledgerBalance`) on the stock screens use the Unit cost class (own scale, 2-decimal minimum, no digit dropped), NOT the Money class, because those screens do not read the company currencies (extension of Q-4 to monetary stock values). For a JOD company the reconciliation therefore shows `125.50` where the trial balance shows `125.500`; only trailing zeros differ. Moving them to Money needs the currency lookup (slice 3). Likewise the base quantity of a posted document line in the posting table shows significant decimals only (no unit decimals on that table), while the editor pads to the base unit decimals when the item units are known.
* Q-4: unit cost / unit price default minimum of 2 decimals is a presentation default (configurable per call through `decimals`), not an accounting rule.

## 3. Guard

`numberPolicy.test.ts` flags any `toLocaleString(`, `toFixed(`, `toPrecision(` or `Intl.NumberFormat` in `apps/web/src` outside `format.ts` unless the file is in the allow-list, which records the EXACT occurrence count per file (a new use inside a listed file fails). It also fails for a call of the legacy float-based `formatMoney(`/`formatNumber(` in any file but the four listed with exact counts. Both lists may only shrink (the test fails when they grow or an entry is stale), and the first names the migrating slice per file.

## 4. Inventory of private formatters and migration order

| Order | File:line | Today | Target class |
|---|---|---|---|
| done (slice 1) | `pages/Journal.tsx` list base total, entry totals, read-only lines, balance line | raw 4-decimal API text / `formatAmount minFraction 4` | Money (currency decimals) |
| done (slice 1) | `infoPanel/InfoPanel.tsx` typed and server totals | `formatAmount minFraction 4` | Money |
| done (slice 1) | `pages/LedgerReports.tsx` trial balance, general ledger / account statement | already `AmountCell` + `isoMinorUnits`; rate column raw | Money (unchanged), Exchange rate (`formatRateText`) |
| done earlier | `pages/FinancialStatements.tsx`, `reportComponents.tsx` | `formatAmountText` | Money |
| done (slice 2, D-343) | `pages/StockDocuments.tsx:24,30,377` (`money`, `trimNumber`, total preview) | `toLocaleString 2-6 digits, no grouping`, float `toFixed(10)` | Unit cost (values, see Q-6) / Quantity |
| done (slice 2, D-343) | `pages/NegativeStock.tsx:14-15`, `NegativeExceptionPanel.tsx:14`, `StockAdjustmentPanel.tsx:14`, `StockBalances.tsx:17`, `Stocktakes.tsx:22,24`, `widgets/LowStockWidget.tsx:10` | `String(Number(n.toFixed(10)))` | Quantity (unit decimals), Unit cost |
| blocked (Q-2a) | `pages/CommercialDocuments.tsx:21` | `toLocaleString 2-6 digits` | Money by policy `moneyDecimals` (Q-2, Q-2a), Unit cost by `priceDecimals` |
| 3 | `pages/cashDocs.tsx:22` (`showMoney`), `pages/Home.tsx:72`, `previews/*` | `formatMoney`/`formatNumber` with JS numbers | Money / Count (string input) |
| 3 | tax amounts: tax policy `moneyDecimals`; `pages/Taxes.tsx:76`, tax rate and discount tables, `pages/Pricing.tsx`, `pages/ExchangeRates.tsx` rate columns | raw numbers/strings | Percentage, Exchange rate, Unit cost |
| 3 | `pages/AttachmentsPanel.tsx:21` | file size `toFixed(1)` | Count/size helper (not a monetary class) |
| later | `pages/Security.tsx:41`, `MfaPolicy.tsx:162`, `ExchangeRates.tsx:142` | date `toLocaleString` | Date policy (not numbers; separate slice) |
| stays | `numberInput.ts:23` | input precision check | input parsing, not display |

Legacy `formatMoney(number, code, f, minor)` and `formatNumber(number, f, decimals)` remain for the previews and cash documents until slice 3.
