# UI-19 sprint: backend and contract handoff for Local (Cloud, 2026-12-19)

Status: HANDOFF LIST. Cloud changed no backend file, migration, permission or licence rule. A QA item stays OPEN while any dependency or acceptance criterion below is unsatisfied. This is NOT a list of new backend implementation tasks: each row carries one category.

Categories
- **A. Missing backend functionality**: the server cannot do it today.
- **B. Missing API contract**: the data exists server-side (or is trivially derivable) but no response field/endpoint exposes it to the client.
- **C. Existing functionality, frontend adoption**: nothing for Local; Cloud's UI agents adopt it (listed so nobody duplicates it).
- **D. Owner / Windows Preview verification**: needs a real browser, real backend or native Windows run; also in `UI19-VISUAL-QA-CHECKLIST-2026-12-19.md`.
- **E. Unresolved product decision**: owner/lead decision before anyone implements.

| # | QA | Cat. | What is needed / state | Evidence | Frontend state | Item status |
|---|---|---|---|---|---|---|
| H-1 | QA-011 | B (+ small build stamping) | `GET /api/v1/health` must return the real release `version` (set InformationalVersion/assembly version from the build, the default `1.0.0` is what is shown today), plus `buildId` and `channel` (`preview`/`release`). The Tauri bridge exposes no app-info command (`tauri.conf.json` version `0.0.0`); if the desktop client must show the installed version, the same health fields or an app-info command are needed. | `Program.cs:144` returns `Assembly.GetName().Version.ToString(3)` | `StatusBar` shows version/buildId/channel only when present, else "unavailable"; `HealthResponse` has optional `buildId`, `channel` | OPEN: display done; real values and verification pending |
| H-2 | QA-032 | B | The aggregation response needs a display name per company (AR/EN if available), only for companies the caller may see. | aggregation table renders the raw `companyId` | statement line keys humanised only | OPEN |
| H-3 | QA-026 | B | Stable, specific error codes for aggregate-report failures (today a generic "other"). | load failure used to replace the whole screen | report area keeps filters, shows reason + Retry | OPEN: precision depends on codes |
| H-4 | QA-033 | E | May a bare section header directly above a `total` line (no accounts, no subtotal) be hidden by "Hide zero rows"? The frontend keeps it (conservative). Also confirm exports follow the screen. | `visibleStatementLines` in `reportComponents.tsx` | wholly empty groups hidden; totals, checks, comparison rows kept | OPEN (partial until decided) |
| H-5 | QA-034 | C | None for Local. Scroll position, page number and un-addressed filters are not restored by Back yet; other detail/edit screens still to adopt `BackButton`. | `navHistory.tsx` | adopted on ledger, statements, cash movement, Lw16 report screens | OPEN: partial |
| H-6 | QA-005 | D | Verify server-side that the inbox count endpoint is authorised per company and never returns another company's count; `loadCompanyInboxCounts`/`inboxCompanies` is no longer used by the UI. | `NotificationCenter` | bell beside company name, no badge at 0 | OPEN until verified |
| H-7 | QA-020 | B + C | B: a server-side safe actor display name (and deleted-user flag) in revision/history responses, because names today come from `listAccessMemberNames` which needs `access.members.view`. C: commercial-document and stock-document histories still show short ids and must adopt `UserName`. | `components/UserName.tsx` | adopted in journal approvals/events, cash-document history, statement-mapping versions, flow-mode metadata | OPEN: partial |
| H-8 | QA-039 | A | An "adjustments of this entry" capability: `listJournal` cannot filter by `adjustsId` and the entry response has no children list, so "related adjustments on the original journal" cannot be shown. | `JournalEntry` header has `adjustsId` only | title, original card with link, suggested description, relation in posted details done | OPEN: partial |
| H-9 | QA-040 | A | The general-ledger export has no posting-account column; exports differ from the screen. | `account` maps to no server key | on-screen required column and header fact done | OPEN: export parity pending |
| H-10 | QA-038 | B | A machine marker plus original/reversal journal ids to localise generated reversal descriptions and navigate original to reversal. | not yet implemented in UI | not started | NOT STARTED |
| H-11 | QA-S01 | D | "أعدادات" is not in repository source (regression test added). If the owner still sees it, it comes from the installed build or server text; a screenshot is needed. | `arabicSpelling.test.ts` | n/a | NEEDS_REPRODUCTION (non-blocking) |
| H-12 | QA-S02 | B | A template-contents endpoint (accounts per chart template) for an account-by-account preview; `ChartTemplateInfo` has only key, names, count. | `ChartTemplateInfo` | preview shows name, count to create, current count, explicit Apply | OPEN: partial |
| H-13 | QA-010 | D | Kept in the Windows Preview checklist; no unrelated work waits for it. The in-app Stay/Discard dialog already guards internal navigation and the native prompt only appears on reload/close; the owner's browser-style prompt was not reproduced. A recipe is welcome but not required to proceed. | `router.ts`, `UnsavedProvider` | regression test only | OPEN (verification) |
| H-14 | QA-007 | D | Verify the real WebView2/browser chooser cancel keeps the wizard open (jsdom proves the event path only). | `wizardDialog.tsx` | fixed in jsdom | OPEN until verified on Windows |
| H-15 | QA-027 and report pickers | B + C | B: lookups/multi-select pickers for repeatable warehouse filters (`document-movement`, `daily-transactions`), `accountIds` of InterBranchClearing, `bankAccountId`, `sessionId`, `templateId`, `documentId` (no lookup endpoint today). C: remaining native selects (Stocktakes, StockDocuments, Pricing, Taxes) adopt the shared Combobox. | `reportPickers.ts`, `EntityPicker.tsx` | account selector, branch/cost-centre filters, 18 id filters adopted | OPEN: partial |
| H-16 | QA-018 / QA-021 | C | None for Local. Shared `DateInput`/`AmountInput` exist; adoption of about 45 native date inputs and the money fields is in progress. Note: no company decimal-separator setting exists, so AmountInput uses "." as the decimal mark (a settings contract would be category B/E later). `CashVouchers` sends `amount` as a JS number (float risk) in an accounting-owned path. | `DateInput.tsx`, `AmountInput.tsx` | in progress | OPEN |
| H-17 | QA-035 | C | None for Local. Learning guidance for the Lw16/Lw26 kit report screens needs a registry hook (frontend). | `learning/` | Report Center and cash movement done | OPEN: partial |

Items with no backend dependency and fully closed in source (still subject to the visual checklist): QA-036, QA-041, QA-016 (already correct in source), QA-014, QA-023, QA-019 splitter, QA-013/006 (Arabic token scale, pending e2e/geometry), QA-037, QA-024, QA-S03, QA-008, QA-012, QA-025, QA-035 (partial as above).

## Additions after the clarified Preview 17 documents (revision 2) and owner decision H-4

| ID | QA | Cat | What is needed | Notes |
|---|---|---|---|---|
| H-18 | QA-033 (H-4, OWNER-DECIDED) | A | Statement and trial-balance exports accept the hide-zero choice and apply the same rule (hide all-zero rows and empty groups with their zero subtotals and bare headers; keep nonzero/offsetting rows and grand totals; never recompute). Today the screen applies the rule, exports return the complete result. | Frontend rule: `visibleStatementLines` in `reportComponents.tsx`; the server needs the per-line `level` it already sends. Print uses the screen table. |
| H-19 | QA-S04 | D/E | Not a frontend defect. Verify the control-account policy for manual entries to 2101 against a purchase/payment fixture (GL vs AP sub-ledger). Record the existing decision; do not block current manual entries. | Local/owner verification only. |
| H-20 | QA-021 | B | Pricing, Taxes, stock-document receipts and stock-adjustment surplus convert text to JS numbers before sending. Exact decimal strings in these request types are needed before the shared `AmountInput` can be adopted there. | API-client/wire contract. |
| H-21 | QA-018 | C | None for Local. Native date inputs remain in Journal, CashVouchers, CashTransfers (frontend task, queued). | |

## Rows from the 45-observation reconciliation (BD-1..BD-11; details in `UI19-QA45-RECONCILIATION-2026-12-19.md` section 5)

Categories as above (A missing backend functionality, B missing API contract, D owner/Windows verification, E product decision). Not every row is a new backend task: BD-2, BD-3 and BD-8 are verification only.

| ID | QA | Cat | Need |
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
