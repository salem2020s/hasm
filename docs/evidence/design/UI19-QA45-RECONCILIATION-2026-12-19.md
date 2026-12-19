# HASM Preview 17 QA (45 observations) — source audit at published tip 9f2728281

Read-only audit. Worktree: /tmp/claude-0/s/145477702676/scratchpad/ui-audit (detached 9f2728281). Source = src/frontend (apps/web/src, packages/ui/src, packages/api-client/src); backend read only.
Inputs read completely: QA report (554 lines) and UI-agent prompt (370 lines). Verdicts follow the traced code, not commit messages, tests or review records.
Paths are relative to src/frontend/apps/web/src unless they start with `packages/`. UNVERIFIED = not traced. No browser or Windows run was done (none available), so every UI row is at best "VALIDATION PENDING".

Verdict legend: IV = IMPLEMENTED AND VERIFIED (none can be claimed without a browser) | IVP = IMPLEMENTED — VALIDATION PENDING | PI = PARTIALLY IMPLEMENTED | MM = IMPLEMENTATION MISMATCH | NI = NOT IMPLEMENTED | BD = BACKEND DEPENDENCY | NRB = NEEDS REAL BROWSER/WINDOWS VERIFICATION | OD = OWNER DECISION

## 1. Findings that change the picture (read first)

1. **QA-021 is NOT resolved. The originally observed symptom still exists in the journal editor.**
   - `pages/Journal.tsx:43-44` `fromLine` copies the raw server decimal ("10000000.0000") straight into the editable input state.
   - `pages/Journal.tsx:158` does `setLines(e.lines…map(fromLine))` after every load or save. The draft that stays editable after Save therefore shows **10000000.0000**, unformatted.
   - On blur, `pages/Journal.tsx:221` calls `formatAmount(r.value,{minFraction:0})`. It shows 10,000,000.0000 for the 4-decimal server text and 10,000,000 for typed text.
   - `packages/ui`-independent `amountInput.ts:formatAmount` pads to `minFraction` but never trims zeros.
   - Read-only lines (`Journal.tsx:294-295`), totals (`:340`), info panel (`infoPanel/InfoPanel.tsx:50,78`) and the list (`Journal.tsx:549`) use `formatMoneyText`. That trims to the currency minor units, giving 10,000,000.00.
   - So the editor still shows 3 presentations (raw / "10,000,000" / "10,000,000.0000") against 10,000,000.00 everywhere else.
   - The shared `AmountInput.tsx` component is **used nowhere in production code**. `grep` finds only `calculator/Calculator.tsx` and `Journal.tsx` importing `amountInput.ts` helpers.
   - There are 29 plain `inputMode="decimal"` text inputs. Per file: Pricing 10, Journal 4, StockDocuments 2, CommercialDocuments 2, and 1 each in Taxes, Stocktakes, StocktakeTrackingEditor, StockTrackingEditor, StockAdjustmentPanel, PartyRoles, NegativeExceptionPanel, InventoryItems, ExchangeRates, CashVouchers, CashTransfers, ApprovalPolicies, Calculator.
   - `pages/CashVouchers.tsx:38,285,310` round-trips `String(l.amount)` and sends a JS number (float risk). This is H-20 in a path the handoff only lists for Pricing/Taxes/stock documents.
2. **Raw server decimals are shown unformatted on every Lw16/Lw26/Lw27 report screen.**
   - 61 `numeric: true` columns render `ltr(value)` (`pages/Lw16/kit/cells.tsx:5`: raw string in `<bdi>`). None uses `formatMoneyText`.
   - Examples: `Lw16/receivables-statement/ReceivablesStatementPage.tsx:12-13`, `Lw16/document-movement/DocumentMovementPage.tsx:36-38`, `Lw16/aggregation/AggregationTrialBalancePage.tsx:19-22`, `Lw16/operational-reports/OperationalReportsPage.tsx:24-27,48-49`, `Lw16/bank-reconciliation-report/BankReconciliationReportPage.tsx:14-16`, `Lw16/inter-branch/InterBranchClearingPage.tsx:12`, `Lw26/allocation-panel/AllocationPanelPage.tsx:15` (`${r.amount} ${r.currency}`), `Lw27/cheque-due-alerts/ChequeDueAlertsPage.tsx:17`.
   - Dates in the same tables are raw ISO (`ltr(l.date)`), not the company format. This is the same defect class as QA-018/021.
   - Technical UUIDs are shown in user-facing cells: `AggregationTrialBalancePage.tsx:17` companyId; `InterBranchClearingPage.tsx:10` accountId; `NumberingRegisterPage.tsx:31,55` branchId; `DocumentMovementPage.tsx:30-31` partyId/itemId; `Lw26/bank-workbench/BankWorkbenchPages.tsx:63`. The handoff lists only the aggregation company id (H-2).
3. **QA-018 is unresolved on the screen the owner reported (the journal).**
   - `Journal.tsx:406` (entry date) and `:532-533` (list filters) are native `<input type="date">`, so the browser shows MM/DD/YYYY. Journal reverse/prompt dialogs use native date too: `Journal.tsx:115`, `JournalReverseDialog.tsx:36`.
   - The shared `DateInput` is used only in `LedgerReports`, `FinancialStatements`, `CashMovementReport` and `Lw16/kit/ReportScreen`.
   - 40 native `type="date"` inputs remain (file:line list in §4).
   - The Journal list shows `h.entryDate` raw ISO (`Journal.tsx:547`), not `formatDateOnly`.
4. **QA-006: no Arabic font work exists.**
   - The stack is `"Segoe UI Variable Text", Tahoma, "Segoe UI", system-ui, Arial` for `:lang(ar)` (`packages/ui/src/tokens.css:40,108`). The comment says "local system fonts only (no font downloads)".
   - No `@font-face` or font files exist anywhere in `src/frontend`. No comparison document exists. Noto Sans Arabic, IBM Plex Sans Arabic, Tajawal and Cairo appear only in unrelated docs.
   - The only action is the +1 px Arabic size bump for small steps (`tokens.css:109-117`). That is QA-013, not font legibility. The visual checklist already says "font comparison … NOT done yet".
   - Segoe UI Variable is first, so Arabic glyphs on Windows come from Segoe UI Variable/Segoe UI. Tahoma is only a fallback and Arabic dots/diacritics have not been compared (UNVERIFIED).
5. **QA-009 (and probably QA-010) have a UI-side cause that is not in the handoff.**
   - `mfaParts.tsx:15` renders the provisioning secret as `<a href="otpauth://…">`. A dead handler in WebView2/browser does nothing.
   - The code comment (`mfaParts.tsx:5`) says no QR image is generated. The report says a QR page exists (UNVERIFIED which build).
   - There is no copy button and no "no handler" guidance.
   - `pages/Security.tsx:76-77` marks the page unsaved while the secret is shown (`useReportUnsaved`). `unsaved.tsx:50-53` registers `beforeunload`.
   - Hypothesis (UNVERIFIED): clicking the `otpauth:` link tries a real navigation. With the dirty guard active that raises the browser-style English "Leave site?" prompt. That would explain QA-009 and QA-010 together, and the handoff H-13 "not reproduced".
6. **QA-017 is a UI mismatch.** `pages/Currencies.tsx:140-141` still titles the card/table `currencies.enabled` ("Enabled currencies" / "العملات المفعّلة"). The table at `:148-160` lists **all** currencies, with an Enable button on disabled ones.
7. **QA-034 label mismatch.** Journal detail still says "رجوع إلى القائمة" / "Back to the list" (`pages/Journal.tsx:371`, key `jrn.back`, `messages.ledger.ts:166,729`). The owner asked for the single label رجوع/Back. Other screens keep their own labels.
   - Examples: `accounts.back` "العودة إلى دليل الحسابات", `imp.back`, `ppa.back`, `nc.back`, `cashv.back_to_list`, `stock.tracking_read.back`.
   - Shared `BackButton` (`navHistory.tsx:41-45`) is used only in LedgerReports, FinancialStatements, CashMovementReport and Lw16 ReportScreen.
8. **QA-038 has a frontend part available now.** `JournalHeader` already has `type: "normal"|"reversal"|"adjusting"`, `reversesId` and `adjustsId` (`packages/api-client/src/index.ts:507-510`). The UI uses `reversesId` nowhere (only in `fixtures/journalKit.tsx`), so the reversal entry shows no link to its original.
   - Only original→reversal and localisation of the generated text need the backend. The backend writes the English text into `description` (`JournalService.cs:490`) with no marker.
9. **QA-032 root cause is in the export header, outside the handoff.** `src/backend/Hasm.Infrastructure/Ledger/LedgerReportDocuments.cs:106` puts `h.AccountId.ToString()` in the "الحساب/Account" header line. `:108` and `:121` put `account={GUID}` in `FiltersSummary`. The PDF title stays "كشف حساب". H-2 lists only the company name and H-9 only the account column.

## 2. Table (45 observations)

| QA | Verdict | Evidence (file:line) | What is missing or mismatched | Frontend task / backend dependency |
|---|---|---|---|---|
| 001 | Local-owned (installer script) | not UI | n/a | Local |
| 002 | Local-owned | not UI | n/a | Local |
| 003 | Local-owned | not UI | n/a | Local |
| 004 | NI + BD | `pages/CompanySelect.tsx:7-30` "Add New Company" is `aria-disabled`, text "not implemented". Backend: only `GET /companies` (`AccessEndpoints.cs:76`) | No company create/update/disable endpoint, so no first-run "create company" flow. Trial one-company limit enforcement unverified (`MaxCompanies` exists only in licence state). Test seeding with `CompanyCount=2` is a Local script concern | BD-1 (NEW): company lifecycle API + Trial limit. FE task F-12 after the contract exists |
| 005 | IVP | `notifications/NotificationCenter.tsx:301-310` bell + count, hidden at 0; `App.tsx:323` `key={auth.companyId}` remounts per company; no count-visibility preference left in src/messages | Count source is `summary.unread` of the active company; the server-side per-company authorisation is unverified (H-6, D) | Windows check; H-6 |
| 006 | PI (size only) / NI (font comparison) | `packages/ui/src/tokens.css:40,108-117`; no `@font-face`/font file in `src/frontend` | No comparison of the current stack vs a licensed Arabic font, no screenshots, no decision record. Only the +1 px token bump exists. No dot-legibility evidence | F-6 (comparison harness + decision). Real display needed |
| 007 | IVP + NRB | `wizardDialog.tsx:58-59` swallows the bubbling file-input `cancel` | jsdom only. Real WebView2/Windows chooser cancel not verified (H-14) | Checklist row exists |
| 008 | IVP | `pages/Notes.tsx:83,186` Back button (`u19acct.back`) behind `guardLeave` | Returns by resetting state inside the same screen, so the filtered list is kept only because filter state lives in `Notes`. Verify in browser | Checklist |
| 009 | NI (UI) | `mfaParts.tsx:5-15` dead `<a href=otpauth:>`; no QR, no copy, no guidance; `Security.tsx:76-77` dirty-while-secret; `unsaved.tsx:50-53` | Needs: copy-secret and copy-URI buttons, no-handler explanation, a locally generated QR (no external service). The secret is already in the contract, so no backend change. Remove or neutralise the navigating `<a>` | F-5. Hypothesis link to QA-010 UNVERIFIED |
| 010 | PI + NRB | `unsaved.tsx:43-53` in-app Stay/Discard guard for hash navigation; `beforeunload` only for reload/close | App-owned navigation is guarded correctly. The owner's English "Leave site?" is explained only by a hypothesis (the QA-009 `<a href=otpauth:>` click, or reload). Not reproduced | F-5 removes the likeliest trigger. Windows check (H-13) |
| 011 | IVP + BD | `statusBar/StatusBar.tsx:97-100` shows version/build/channel only if present, else "unavailable". `Program.cs:144` returns `Assembly.GetName().Version.ToString(3)` | UI done. Real build/channel metadata needs the backend (H-1) | BD H-1 (also Tauri app-info) |
| 012 | IVP | `packages/ui/src/FileInput.tsx` used in `pages/Imports.tsx:250`, `AttachmentsPanel.tsx:84`, `Lw26/bank-workbench/StatementImportPage.tsx:77`; no `type="file"` left outside FileInput (grep) | AR/EN wording per `u19acct.file_choose/none`. Screen-reader and keyboard checks pending | Checklist |
| 013 | PI + NRB | `tokens.css:109-117` Arabic +1 px for 2xs..ui. Literal sizes remain only at `app.css:433,466,468,675,939,990,994,1258` (mostly ≥1rem) | One-pixel bump only. No evidence at 100/125/150% scaling. `--text-md` was deliberately left unchanged (pinned geometry) | Real-display check; geometry specs never run (checklist) |
| 014 | IVP | `CompanyIdentity.tsx:8-31` five states, no greeting fallback; `App.tsx:323` | Wording and ellipsis visual check | Checklist |
| 015 | BD / verification | UI: `pages/MfaPolicy.tsx`, `MfaStep.tsx`; no change | Server verification of MFA-required semantics is F-owned. Not in the handoff | BD-2 (NEW row, category D) |
| 016 | IVP | `packages/ui/src/CascadingMenu.tsx:63-116,134-138` hover-opened groups tracked separately and closed; clicked groups pinned | The sidebar groups close. No code expands the **icon rail** itself on hover (`AppShell.tsx` only has width-driven drawer). If the owner's "green list" means the rail, that behaviour is not present or not reproduced (UNVERIFIED) | NRB; recipe in the checklist |
| 017 | MM (UI) + BD | `pages/Currencies.tsx:140-141` title "العملات المفعّلة" over the all-currencies table with an Enable button at `:156`. Trial `multi_currency` restriction is read only for a banner at `:54` | Title/heading mismatch. Per-currency state is shown with chips, so the fix is a rename. Whether Trial may enable a 2nd currency is not enforced or verified in the UI. The backend base-currency lock reports `checksImplemented=false` (`FiscalModel.cs:29`) | F-8 (retitle). BD-3 (NEW): verify Trial/licence enforcement of enable-currency and the base-change lock via API |
| 018 | MM | native `type="date"` ×40 (§4). `Journal.tsx:406,532-533`. Lw tables raw ISO (`ltr(l.date)`) | Journal, cash, tax, pricing, stock etc. still show the browser/OS format. Journal list `:547` raw ISO. `DateInput` adopted in 4 files only. The Journal reverse dialog also shows raw `h.entryDate` (`JournalReverseDialog.tsx:31`) | F-1 (journal+cash), F-2 (rest), F-3 (display dates) |
| 019 | PI | `packages/ui/src/WorkspaceFrame.tsx:9-83,289` splitter for the **secondary** (info/learning/calc) and bottom regions, with Esc reset, keyboard, persistence. No `type="range"` slider remains | No splitter on the sidebar navigation ("القائمة الخضراء"). No table column resizing (no resize code in `DataTable.tsx` or the report tables). Calculator/learning column parity unverified | F-9 (nav splitter), F-10 (column resize on ledger/statement tables) |
| 020 | PI + BD | `components/UserName.tsx` used in `cashDocs.tsx:89`, `StatementMapping.tsx:251`, `Journal.tsx`, `FlowModePolicy.tsx` | Short ids remain in the commercial/stock documents (`CommercialDocuments.tsx:83-84,165,266` `shortId`), `AttachmentRetention.tsx:73`, `Pricing.tsx:188,209-210,303,312,443`, `CashVouchers.tsx:37`, `ApprovalPolicies.tsx:158`, `PartyRoles.tsx:218` (raw userId text input). Names need `access.members.view`, so a restricted viewer gets no name | F-4 (adopt UserName). BD H-7 |
| 021 | **MM** | Findings §1.1-1.2 | Editor shows raw/"10,000,000"/"10,000,000.0000" vs 10,000,000.00 elsewhere; `AmountInput` unused; 29 plain decimal inputs; 61 Lw numeric columns raw; no FX/price field uses a shared engine; CashVouchers sends a JS number | F-1 (journal), F-2 (adopt AmountInput), F-7 (Lw cells). BD H-20 (+ cash vouchers) |
| 022 | NI + OD/BD | `pages/Journal.tsx:34,461,530` status filter has no default; list shows cancelled; `api-client/src/index.ts:1817` has no exclude/cancelled param; backend has none | Cancelled drafts still clutter the default list. Needs a server filter param (hide cancelled by default, "Cancelled/All" option) and the retention/physical-purge decision. A client-side hide would break paging and totals | BD-4 (NEW): list filter (cat. B) plus owner decision on retention (E). Then F-11 |
| 023 | IVP | `moneyNoWrapCss.test.ts`; commit fd68098dc; money/num/amount classes | CSS-level only. Check the real splitter-narrowed panel, and the Lw `ltr()` cells (`<bdi>` without the money class) | Checklist; F-7 adds the class |
| 024 | IVP | `infoPanel/InfoPanel.tsx:53` state-aware title via `journalStatusLabel` | Visual check only | Checklist |
| 025 | IVP | `Lw16/kit/ReportScreen.tsx:2,155` `DateInput`; aggregation spec uses it | Local validation refuses invalid ranges. Real calendar and RTL pending | Checklist |
| 026 | BD | `Lw16/kit/ReportScreen.tsx` keeps filters and shows reason + Retry | The company-specific message needs the server's specific code and the company name (H-3, H-2). Neither exists, so the user still gets a generic error | BD H-2, H-3 |
| 027 | PI | Adopted: `Combobox` in 24 files (accounts in Journal/LedgerReports/CashVouchers, branch/cost-centre report filters, currencies, etc.); `Lw16/kit/EntityPicker.tsx` for 18 id filters | Native entity `<select>`s remain (§3, 100+ selects total; entity ones listed). Free-text user id in PartyRoles. 4 "search then pick" selects | F-2b (batch conversions per §3). BD H-15 |
| 028 | NI + BD + OD | `pages/CompanySelect.tsx:7-30`; no route; `docs/COMPANY-CREATION-REQUIREMENTS.md` | No company management page. The API has `GET /api/v1/companies` only, with no create, edit, disable/reactivate or delete. The delete policy is undecided | BD-1 (shared with QA-004). OD: delete vs archive |
| 029 | NI + BD | `pages/Imports.tsx:250` `.xlsx,.csv` file input with no template link; `importFields(batch.id)` (`:496`) needs an existing batch; the "templates" in Imports are mapping templates, not blank workbooks | No XLSX template per adapter. No pre-upload field/column guide. The backend has no endpoint | BD-5 (NEW): GET template xlsx + column contract per adapter (cat. A/B). F-13 afterwards |
| 030 | NI + BD (shell) | `components.tsx:18-24` `saveBlob` = anchor click; `Lw16/kit/ReportScreen.tsx:89-90` just says "file prepared"; Tauri commands `src/desktop/src-tauri/src/lib.rs:63-71` have no save/dialog/open | No success state with file name and location. On desktop there is no native save command, so no real path, no "open folder", no cancel detection | BD-6 (NEW, desktop adapter): Tauri save-file command that returns the written path. Web interim F-14: "download started: <name>" state only |
| 031 | BD | `LedgerReportDocuments.cs` PDF generator | Server-side PDF layout. The UI has no part | BD (not in handoff: add row, cat. A) |
| 032 | BD (+MM in export header) | `LedgerReportDocuments.cs:106,108,121` GUID in header and filters. On-screen fact `LedgerReports.tsx:~290` already shows `accountText` | PDF/XLSX header carries the account GUID. No handoff row. Aggregation shows raw companyId (H-2) | BD-7 (NEW, cat. A/B): export header/title = "code — name" |
| 033 | IVP; H-4 OWNER-DECIDED; exports BD | `reportComponents.tsx:131-176` `visibleStatementLines`; `LedgerReports.tsx:258` TB row filter via `allZero` incl. comparative and change | OFF→ON→OFF restores from the same data. Standalone derived zero subtotals (gross profit etc.) stay (conservative). Exports ignore the toggle (H-18). Real P&L/BS/Trading/TB run pending | BD H-18. Checklist row exists |
| 034 | PI + MM | `navHistory.tsx:41-45`. Adopted in 4 files. `jrn.back`, `accounts.back`, `imp.back`, `ppa.back`, `nc.back`, `cashv.back_to_list` | The Journal label is not the standard one. Journal/cash/stock/commercial/party/inventory detail screens do not use `BackButton`. Page number/scroll are not restored | F-3b (label + adopt) |
| 035 | PI | `learning/pages/*.ts`: 19 page definitions (no Reports-kit, Imports, Branches, Warehouses, Pricing, Taxes, Stock balances/stocktakes, Commercial documents, Notes, Security, Lw16/26/27 screens) | Report Center and cash movement covered. About 35 screens have no guidance (full list: UNVERIFIED, requires screen-registry vs `pageIds` diff) | F-15 (inventory + fill). H-17 |
| 036 | IVP | `pages/ReportCenter.tsx:16-17` `?tab=` / `?kind=`; `LedgerReports.tsx:24`; `FinancialStatements.tsx` tab by kind | Real-browser navigation, refresh and Back from different active tabs pending. Favourites/quick commands using the same contract are UNVERIFIED | Checklist |
| 037 | IVP (+small MM) | `pages/JournalReverseDialog.tsx:28-55` original card, swapped preview, note | Dialog date shows raw ISO (`:31`) and the reversal date is a native date input (`:36`). Server semantics unchanged | F-1b with the date work |
| 038 | NI | grep: `reversesId` unused in UI. Backend `JournalService.cs:490` stores "Reversal of …" | Neither the localised label nor links. Link reversal→original is FE-only now. Original→reversal and the localised label need a marker/child list (H-10) | F-16 (reversal/adjustment relation row + link via `reversesId`/`adjustsId`). BD H-10 |
| 039 | PI + BD | `pages/Journal.tsx:168-180,371` title + original card + suggested number | "Adjustments of this entry" on the original needs the backend (H-8). Description suggestion is done | BD H-8 |
| 040 | IVP (+ export BD) | `LedgerReports.tsx:31,304,310` `account` column required and shown by default with `u19acct.col_posting_account`; fact row shows the account | The report **title** stays "كشف حساب" (the account appears in the fact row, not in the header string the report asked for). Export has no account column (H-9) and the export header shows the GUID (QA-032) | BD H-9 + BD-7 |
| 041 | IVP | `packages/ui/src/icons.tsx:22` `SettingsIcon` `data-icon="gear"`, used in `App.tsx` and `Home.tsx` | Visual check (normal/collapsed, RTL) | Checklist |
| S01 | IVP | `arabicSpelling.test.ts`; no "أعدادات" in src | Not in source. The owner's build may be older | H-11 |
| S02 | PI + BD | `pages/ChartOfAccounts.tsx:399` template chooser | Preview shows name and counts only, not accounts. Needs a template-contents endpoint | BD H-12 |
| S03 | IVP + BD | `Journal.tsx:264-268,348-352` difference text and chip; Submit button (`:436`) is not disabled | Explanation and exact difference exist. Server rejection of direct unbalanced submit/post is not proven (a negative test is F-owned, not in the handoff) | BD-8 (NEW, cat. D): server negative test |
| S04 | OD / D | no UI | H-19 | H-19 |

## 3. Shared-component adoption gaps (file:line)

**Native `<select>` that should be a searchable `Combobox`/`EntityPicker`** (selection of an entity from a data list; static enum selects are fine):
- Branch: `pages/Journal.tsx:298` (line branch), `:408` (header), `ApprovalPolicies.tsx:64`, `CommercialDocuments.tsx:186,442`, `chequesReceivables/readViews.tsx:161`.
- Cost centre: `pages/Journal.tsx:312`.
- Currency: `pages/Journal.tsx:291`, `ChartOfAccounts.tsx:676`.
- Warehouse: `Stocktakes.tsx:142,404`, `StockDocuments.tsx:138,494,499`, `StockBalances.tsx:207,257,328`, `StockTrackingBalances.tsx:63`.
- Item ("search then pick"): `Stocktakes.tsx:472`, `StockDocuments.tsx:581`, `StockBalances.tsx:322`, `CommercialDocuments.tsx:601`.
- Party: `CashVouchers.tsx:546`, `CommercialDocuments.tsx:566`, `PartyRoles.tsx:170,174`.
- Unit: `InventoryItems.tsx:328,348,370,378,478`, `StockDocuments.tsx:379`, `CommercialDocuments.tsx:382`, `Stocktakes.tsx:342`.
- Item group: `InventoryItems.tsx:140,309`, `InventoryGroups.tsx:210`, `InventoryAccounting.tsx:133`.
- Tax class: `Taxes.tsx:274,277,280`, `TaxClassPicker.tsx:53`.
- Fiscal year/period: `LedgerReports.tsx:202,207`, `FinancialStatements.tsx:145,150`, `FiscalClosing.tsx:113`.
- Doc types / templates: `ApprovalPolicies.tsx:58`, `ChartOfAccounts.tsx:399` (template).
- User: `PartyRoles.tsx:218` is a free-text user-id input. This is the "unchecked free text" the report forbids; it needs a user picker (BD: a lookup endpoint needing `access.members.view`).

**Native `type="date"` (40; shared `DateInput` required):**
- `Stocktakes.tsx:144,145,407`; `Taxes.tsx:154,283,284`; `CashTransfers.tsx:303`; `StocktakeTrackingEditor.tsx:46,47`; `Pricing.tsx:498,499,599,600,658`; `Journal.tsx:115,406,532,533`.
- `ExchangeRates.tsx:52`; `StockDocuments.tsx:140,141,502,545`; `StockAdjustmentPanel.tsx:137`; `StockBalances.tsx:209,254,255,330,331,366`; `CashVouchers.tsx:475`; `StockTrackingEditor.tsx:93,94`.
- `chequesReceivables/Cheques.tsx:109`; `chequesReceivables/Receivables.tsx:55`; `NegativeStock.tsx:234`; `StockTrackingBalances.tsx:64`; `AttachmentRetention.tsx:226`; `CommercialDocuments.tsx:448`; `JournalReverseDialog.tsx:36`.

**Plain-text money/rate inputs that bypass `AmountInput`:** 29 `inputMode="decimal"` inputs listed in finding 1. Journal: `Journal.tsx:294,295,317` (allocation amount) + blur formatting only. `CashVouchers.tsx:385`, `CashTransfers`, `ExchangeRates` (FX rate: max precision rule needed), Pricing ×10, Taxes, stock editors.

**Displays showing raw server dates/decimals instead of the company format** (besides §1): `Stocktakes.tsx:155` `d.countDate`; `Taxes.tsx:147,261` effectiveFrom/validFrom; `Pricing.tsx:478,583`; `StockDocuments.tsx:442,461`; `StockBalances.tsx:347`; `StockTrackingBalances.tsx:69,133`; `NegativeStock.tsx:159`; `Security.tsx:55`; `CommercialDocuments.tsx:785,898` raw `l.quantity`.

## 4. The nine "not implemented" frontend items

| QA | UI work existing | Missing against the report's acceptance text |
|---|---|---|
| 004 | Disabled "Add company" tile (`CompanySelect.tsx`) | The first-run create-company screen, Trial-limit messages and the empty-state flow. Blocked on the backend API (BD-1) |
| 009 | Secret block with dead link (`mfaParts.tsx`) | QR, copy buttons, the no-handler guidance, a localised secure-use text. Frontend-only (F-5) |
| 015 | none | Display of the required-vs-enrolled-vs-verified distinction after F confirms the semantics |
| 017 | Banner/chips exist | Title/heading fix (F-8). Entitlement checks are server-side |
| 022 | none | Default hiding of cancelled drafts + "Cancelled/All" filter. Needs the server param and the retention decision |
| 028 | none | Company-management page (list, create, edit, disable/enable, guarded delete). Needs BD-1 and an owner decision |
| 029 | none | "Download Excel template" per import type and the instructions. Needs BD-5 |
| 030 | "File prepared" text on Lw16 screens only | Completion/path confirmation, open-file/folder. Needs BD-6 on desktop; Web interim only |
| 031 | none (PDF is server-side) | Not a UI item |

## 5. Backend / API dependencies

**Already in the handoff (not repeated):** H-1..H-20 as listed in `UI19-BACKEND-HANDOFF-2026-12-19.md`.

**New rows needed in the handoff:**

| New | QA | Cat. | Need |
|---|---|---|---|
| BD-1 | 004, 028 | A (+E for hard delete) | Company lifecycle API: create (Trial limit 1, entitlement message code), update, disable/reactivate; no hard delete until the owner's retention/backup policy. Company list with state for authorised members. Today only `GET /api/v1/companies` exists. A fresh install seeded with no company is also a Local/installer item |
| BD-2 | 015 | D | Verify MFA-required semantics with an unenrolled user and a direct protected endpoint. The UI only displays what the server says |
| BD-3 | 017 | D/B | Verify the Trial/licence `multi_currency` restriction on `enable currency` by API, and that the base-currency lock runs on posted/reversed entries. Expose a per-currency `canEnable` reason if enforcement exists, so the UI does not guess |
| BD-4 | 022 | B + E | `listJournal` filter: `excludeCancelled` (default hide) or `status=active` with correct paging/totals; the owner decision on retention/purge (E) |
| BD-5 | 029 | A | Per-adapter blank XLSX template endpoint plus a column contract (name, required, type, example) derived from the real parser, usable before a batch exists |
| BD-6 | 030 | A (desktop shell) | Tauri save-file command (native save dialog, writes bytes, returns the actual path, signals cancel/failure) and an optional open-folder action. Today no dialog/fs commands exist in `lib.rs:63-71` |
| BD-7 | 032, 040 | A | Account statement PDF/XLSX/CSV header must carry the account code + name (`LedgerReportDocuments.cs:106,108,121` write the GUID in the header and in the filter summary), and the title/subtitle should name the account. Same for any export that prints a company id |
| BD-8 | S03 | D | Server negative test that Submit/Post of an unbalanced entry is rejected via API |
| BD-9 | 020 | B | Safe actor name for the commercial/stock/attachment-retention histories, plus a user lookup for `PartyRoles` (replaces the free-text user id) |
| BD-10 | 031 | A | PDF generator layout (column widths, RTL, no wrapping of numbers/dates/JV ids, repeated headers). Missing from the handoff (only the QA-031 line in the UI prompt) |
| BD-11 | 021 | B | Per-currency `minorUnits` plus the maximum accepted fraction digits per field type (price/FX/quantity) in the lookup contracts, so `AmountInput` stops guessing. Companion to H-20 |

## 6. Prioritised corrective frontend tasks (small, independent)

| # | Task | Files | QA |
|---|---|---|---|
| F-1 | Journal amounts: format the editable debit/credit/allocation values to ONE presentation. `fromLine` and `blurAmount` use `formatMoneyText`-equivalent trimming with the line currency's minor units (read 10,000,000.00 in view and edit; never drop non-zero digits). Convert the debit/credit inputs to `AmountInput`, or add a `trimZeros` mode to `formatAmount`. Replace the native date (`:406,532,533,115`) with `DateInput`, and the reverse dialog date | `pages/Journal.tsx`, `amountInput.ts`, `JournalReverseDialog.tsx`, `AmountInput.tsx` | 021, 018, 037 |
| F-2 | Adopt `AmountInput` in CashVouchers, CashTransfers, ExchangeRates (rate precision), Taxes, Pricing, stock editors. Stop the JS-number payloads where the API accepts a string (CashVouchers `:38,285,310`); where the wire type is a number, record it under H-20 | listed pages | 021 |
| F-2b | Convert the entity selects to `Combobox`/`EntityPicker` in batches: stock (warehouse/unit/item pick), commercial documents (branch/party/unit), inventory (unit/group), tax class, Journal branch/currency/cost-centre | §3 files | 027 |
| F-3 | Replace the remaining native dates with `DateInput` (§3 list, batch by screen) | §3 | 018 |
| F-3a | Display dates in the company format: Lw16/26/27 date cells, Journal list `:547`, Stocktakes/Taxes/Pricing/Stock displays | cells + pages above | 018 |
| F-3b | One "رجوع/Back" label and `BackButton` on detail/edit screens (journal, cash vouchers/transfers, stock docs, commercial docs, parties, inventory, import wizard) | those pages | 034 |
| F-4 | Adopt `UserName` in commercial documents, stock documents, attachment retention, approval policies. Replace the `PartyRoles` user-id text input after BD-9 | listed | 020 |
| F-5 | MFA enrolment block: remove the navigating `otpauth:` anchor; add copy secret/URI buttons, guidance text when no authenticator app handles the link, and a local QR (a QR library, no external service); the secret never reaches logs or storage. Re-test the Leave-site prompt with Windows WebView2 | `mfaParts.tsx`, `Security.tsx`, `MfaStep.tsx` | 009, 010 |
| F-6 | Arabic font evaluation: add a sample page or test harness in the e2e-qa folder that renders the same AR sample (ب ت ث ن ي, الإعدادات, mixed numerals, long account names) in the current stack and in Noto Sans Arabic/IBM Plex Sans Arabic/Tajawal/Cairo (licence check required before bundling; a bundled font changes the "no font downloads" policy in `tokens.css:39`). Output is a decision record. No production font change until the owner reviews the screenshots | tokens.css, e2e-qa | 006 |
| F-7 | Lw16/Lw26/Lw27 table cells: `ltr()` → `money`/`date` cells using `formatMoneyText`/`formatDateOnly`, with the money no-wrap class. Where the contract has no currency, use the currency column of the row or ISO minor units | `pages/Lw16/kit/cells.tsx` + page specs | 021, 018, 023 |
| F-8 | Currencies: rename the card/table title and caption to the all-currencies wording | `pages/Currencies.tsx`, `messages.base.ts` | 017 |
| F-9 | Navigation sidebar splitter (reuse `Splitter` in `WorkspaceFrame.tsx`) with min/max, persistence and reset | `packages/ui/src/WorkspaceFrame.tsx`, AppShell | 019 |
| F-10 | Column resize for ledger/statement/report tables (account-name column first) | `DataTable.tsx`, `reportComponents.tsx` | 019 |
| F-12 | First-run "create company" screen + company management page (after BD-1) | `CompanySelect.tsx`, new route | 004, 028 |
| F-13 | Import: "Download template" button and the field guide, after BD-5 | `Imports.tsx` | 029 |
| F-14 | Download confirmation: "download started: <file>" on Web (never claim the path). Desktop path after BD-6 | `components.tsx` `saveBlob`, `ReportScreen` | 030 |
| F-15 | Learning coverage: diff `screenRegistry.tsx` routes against `learning/pages` page ids and fill the gaps (Reports-kit screens first) | `learning/pages/*` | 035 |
| F-16 | Reversal/adjustment relation row with a link from `reversesId`/`adjustsId` on the entry screen (no description rewrite). Localised text only after H-10 | `pages/Journal.tsx` | 038, 039 |
| F-17 | Account statement title: build the header text "كشف حساب <code> — <name>" on the screen (`ReportShell` title) | `LedgerReports.tsx` | 040, 032 |
| F-18 | Journal Submit: disable (or keep enabled with the existing explanation) per the owner's choice; keep the server authoritative | `Journal.tsx:436` | S03 |

## 7. Items that must stay NRB/Windows pending

QA-007 (real chooser cancel), QA-010 (hypothesis in finding 5, owner recipe), QA-016 (rail vs group hover), QA-006/013 (scaling 100/125/150), QA-019 (drag/RTL), QA-036 (navigation), QA-033 (real P&L/BS/Trading/TB), QA-005 (per-company count), QA-041 (icon rendering), QA-014/011/024/025/037/039/040 (visual). Nothing in this audit is claimed as verified in a browser.

## 8. Could not trace (UNVERIFIED)

- Whether favourites/quick commands/notifications use the same `?tab=`/`?kind=` contract (QA-036).
- Exact list of screens lacking learning guidance (QA-035): the count of 19 definitions is certain, the screen-by-screen diff is not done.
- Whether the owner's "green list" expanding on hover is the icon rail or the group accordion (QA-016).
- Whether the Trial multi-currency restriction is enforced server-side (QA-017).
- Whether a QR image exists in some other build (the source says none is generated).
