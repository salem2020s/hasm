# CLEARANCE-C7: Purchasing and Sales screens (DS-02 / DS-03 reconciliation delta)

Status: DESIGN CLEARANCE PROPOSAL, REVISION 3 (Cloud design authority; fixes the findings of the independent review of revision 0.1 and of the delta review of revision 2 (N-1..N-6), see section 12; second delta confirmation pending). Docs only; no product code. Not an owner approval. Nothing here is implemented, screenshotted, geometry-measured or natively verified (section 8 lists what is NOT VERIFIED). Base: `origin/feature/batch-1-2-cloud` at `58aeb372d`. House format of CLEARANCE-C5.

## 0. Register record

| Item | Value |
|---|---|
| Clearance | C7, branch `claude/design-clearance-c7` (Cloud design branch; never the integration branch) |
| Scope | Commercial documents (sales/purchase families), purchase and sales header/price editors, receipts, returns, supplier-invoice matching and clearing, GRNI report, landed cost, purchase and commercial-accounting mapping setup screens |
| References | `docs/strategy/design/specs/DS-00`, `DS-02`, `DS-03`; `PAGE-PATTERNS.md` rows 7, 8, 29 and PP-1/4/7/10; Revision 4 `current/commercial.html` with `evidence/current-{en,ar}-commercial-after.png`; `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md` (PROPOSED, no endpoint); D-446/D-447/D-477/D-396/D-400/D-565/D-640/D-214/D-254/D-096 |
| Not covered | Credit limit, credit/debit notes (contract PROPOSED, no route), quotation conversion (planner only, no route), printing from the editor (C6) |
| Tracker rows | text only in section 11; the lead registers them (this clearance never edits `docs/COORDINATION.md`) |

## 1. Verified facts (source today, `58aeb372d`)

| # | Fact | Evidence |
|---|---|---|
| F1 | Only `MapCommercialEndpoints`, `MapCommercialAccountingEndpoints`, `MapCommercialReconciliationEndpoints`, `MapTrackingReportEndpoints`, `MapDocumentFlowEndpoints` are wired. No call exists to `MapPurchaseDocumentEndpoints`, `MapSalesDocumentEndpoints`, `MapPurchaseAccountingEndpoints` (grep over `src/backend`); purchase mapping drafts stay unwired. | `Program.cs:170,184,208,219,221`; comment `Program.cs:115` |
| F2 | Contract headers `document-flow.md`, `tracking-reports.md`, `commercial-reconciliation.md` say NOT WIRED but are wired (stale). `purchase-documents.md` and `sales-documents.md` are truly unwired. | `docs/api-contracts/` vs `Program.cs` |
| F3 | Production type registry registers only `purchase_order` (PhysicalRole.None), no link pairs. Purchase types: purchase_order, goods_receipt, supplier_invoice, purchase_return. Sales types: quotation, sales_order, delivery_note, sales_invoice, sales_return. Sales is inert: GET 404 `sales_document_not_found`, PUT 409 `sales_type_not_registered`. | `CommercialEndpoints.cs:19`; `PurchaseModel.cs`; `SalesModel.cs` |
| F4 | Purchase routes: `GET /{id}`, `PUT /{id}/header` (supplierDocumentNumber 1..64, supplierDocumentDate year 2000-2100, reference 1..200, all optional), `PUT /{id}/prices` (every line once: lineNo, unitPrice, discountPercent, expectedDate PO only, evidenceReference required 1..200; server returns netUnitPrice, lineNet, priceSource, snapshotVersion, snapshotHash, verified, stale). If-Match = header revision (0 = none): 428/400 `invalid_if_match`, 412 `revision_conflict`. Permissions `company.purchasing.view|update`, `company.purchasing.pricing.update` (branch scope). | purchase-documents contract; `PurchaseDocumentEndpoints` |
| F5 | Sales routes: `GET /{id}`, `PUT /{id}/header` (reference <=200, customerReference <=64, representativeId nullable); `company.sales.view|update`; editable in Draft only (representative sealed after Draft). | sales-documents contract |
| F6 | No HTTP route exists for the GRNI report, supplier-invoice matching, clearing, purchase returns, landed cost (services only: `MasterGrniReadService`, `GrniOpenItemQuery` MaxLimit 200, supplier totals per (supplier, currency), no aging buckets, `GrniReconciliation`, `GrniCloseVerdict`, `GrniOpenItemsReport(Page, Close?, CloseDisclosed)`). The company close verdict is "not disclosed" for supplier-scoped callers. No permission code for GRNI exists (`IGrniAllSuppliersAuthority`: "no permission code invented"). `SupplierInvoiceMatchResult` carries `RefusedLine`; `InvoiceRoundingToleranceOptions(Enabled=false)`. The GRNI read service passes NO currency filter (`MasterGrniReadService.cs:68-69`) and offers only (company, scope, supplierId, offset, limit): no as-of date, no open-only parameter, no filtered grand total. | `Hasm.Infrastructure/Purchasing*` |
| F7 | UI-contract section 3 lists 61 distinct refusal codes (19 matching, 13 clearing, 14 returns, 11 landed cost, 4 direct); each grep-verified as a string literal in `Hasm.Infrastructure/Purchasing|PurchaseAccounting`; source has additional codes not in the contract (GRNI read: `grni_read_forbidden` `MasterGrniReadService.cs:53`, `grni_query_invalid_paging` `GrniOpenItemQuery.cs:9`; close verdict `grni_identity_broken`, `purchase_accounting_pending` `GrniCloseProbe.cs:5-6`); 2 test-double codes (`clearing_cap_exceeded`, `receipt_facts_missing`) are excluded. Only `period_not_open` and `tax_recoverability_not_supported` have frontend texts today (reuse `commdoc.error.period_closed`, `pm.error.tax_recoverability_not_supported`); 58 need new keys (`quantity_not_positive` reuses `error.quantity_must_be_positive`, section 5). | `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md` section 3 |
| F8 | lwm13 (`messages.lwm13.ts`, merged) covers 7 codes: purchase_document_not_found, purchase_header_required, purchase_type_not_registered, lines_mismatch, sales_document_not_found, sales_type_not_registered, representative_inactive_or_unknown. Existing: `error.duplicate_supplier_invoice_number`; `stock.error.{lot_not_found,lot_expired,lot_quantity_insufficient,serial_expired}` and `stock.field.{serial_not_found,serial_not_in_warehouse}` (the two serial texts exist ONLY under `stock.field.*`; `stock.error.serial_not_found` and `stock.error.serial_not_in_warehouse` do not exist); `commdoc.error.{document_not_draft,customer_required,period_closed,...}`. | `messages.lwm13.ts`, `messages.errors.ts`, `messages.stock.ts` |
| F9 | Sales tracked-line refusal codes (`sales_tracking_rows_required`, `sales_untracked_item_with_tracking_rows`, `sales_tracking_row_needs_exactly_one_of_lot_or_serial`, `sales_tracking_quantity_differs_from_line`, `sales_serial_quantity_must_be_one`, `sales_serial_named_twice` plus the 6 ledger codes) exist only in the pure planner `SalesTrackedLinePlanner.cs`; there is NO HTTP route to submit lot/serial rows on a sales line; the server never picks lots. `sales_return_expiry_policy_undecided` (`MasterSalesReturnApplication.cs:39,69,76`) is an undecided policy. | source |
| F10 | Company Administrator preset excludes PurchasingCodes, SalesCodes, PurchaseMappingCodes, FlowModeCodes, CommercialAccountingCodes, ReconciliationCodes, stock tracking/reassignment/expiry codes and `commercialdocs.approve/close/flow`; it holds commercialdocs view/create/update/submit/cancel. So nobody holds `company.purchasing.update` today and the frontend hides purchase types (`CommercialDocuments.tsx:92,110`): production shows "no types activated". Lot lookup `GET /stock-tracking/balances` needs `company.stocktracking.view` (company scope, privileged, no preset). `company.stockreassignment`, `company.stocktracking`, `company.stockexpiry` are catalogue entries. | `PermissionCatalog.cs:546` (Company Administrator `Except` list), codes at `PermissionCatalog.cs:140-174` |
| F11 | Route `/commercial/documents` `anyScope: company.commercialdocs.view`, `width: "operational"`; Sales/Purchases menu items are disabled "coming soon" placeholders. `REGISTERED_SCREENS` is empty; menu groups company/accounting/inventory/commercial. | `App.tsx:150,253,256,262-263`; `screenRegistry.tsx` |
| F12 | `CommercialDocuments.tsx` (916 lines): header is `RecordHead` above tabs (:433-466; D-396, shared header compaction D-400), tabs today are `lines` (:366), `links` (:406, saved doc only), `history` (:410) through the single `Tabs` (:494); sticky action bar (:496). Lines table columns: #, item, unit, quantity, line net (sealed only); no price/discount/tax entry. List/editor show RAW doc-type codes (:180, :196, :431, :438-439, :476, :802; no `commdoc.doctype` keys exist). History shows `shortId(e.actorUserId)` (:420) and the short-close list `shortId(c.createdBy)` (:897); party and link names fall back to `shortId(id)` (:165, :754). `commdoc.lines_hint` (messages.commercial.ts) says price, tax and line net are computed by the system and there is no field to type them, which is false for the purchase family (F4). 412 shows a banner with "Load latest version" replacing the form only on click. `commdoc.no_effect_note` (:205, :495) is true only while no physical/accounting effects are registered. | `CommercialDocuments.tsx` |
| F13 | DS-02/DS-03/PP-1 text says tabs "Document, Lines, History"; production is lines/links/history with RecordHead (the Revision 4 reference image shows a Document tab; removed by D-396, header compaction D-400). Header heights measured 192-272 px at 960x600 (RM-8c). RM-7c-7 (G4, sealed document at 960x600) is PARTIAL/NOT VERIFIED (C10). | `docs/evidence/design/` C10 |
| F14 | api-client has NO purchase/sales/commercial-accounting/document-flow/commercial-reconciliation methods (`index.ts:1466-1488` has commercial document CRUD, links, short-close, line-quantities). The report-kit route table `lw/routes.ts:43-46` DOES define R5 `documentFlow` and R6 `commercialReconciliation` (read-only report routes), so those two need no new route entry; only the purchase/sales/commercial-accounting adapters are missing. `lw/ops` OpsTransport supports GET/POST/PUT but `OPS_ROUTE_PREFIXES` allows only bank-reconciliation, print/templates, recurring; no `ops` source is exposed (the held Cloud request family R-C5-3). | `packages/api-client/src` |
| F15 | `StockTrackingEditor.tsx` is built (free-text lot/serial rows, paste serial list, `receipt` flag); host pattern `StockDocuments.tsx:384-393` (per-line "Tracking (n)" button and panel under the table). `DocumentFlowPage`, `TrackingReportsPage`, `CommercialReconciliationPage` (Lw16, ReportScreen kit with `initial` filter prop) exist unmounted; the flow page takes a typed 36-character id and its component accepts no `initial` prop (`DocumentFlowPage.tsx:44-45`), so D-12 needs an edit of that existing `Lw16` file (WP-C7-7, held). `FlowModePolicy.tsx` (`/company/flow-mode`, bounded, tabs Policies/History, ConfirmDialog for approve/reject/cancel) is the precedent for draft/submit/approve mapping screens. `messages.purchasemapping.ts` has `pm.error.*`, no screen. Commercial-accounting mapping routes are wired but have no contract doc, no api-client methods, no page (only 67 `ca.error.*` keys). | source |
| F16 | Commercial-accounting mapping line fields: docType, revenueTrigger (1 invoice approval, 2 delivery approval), taxTrigger (only 0 accepted; >0 gives `tax_scenario_unsupported`), discountPresentation (1 gross with discount account, 2 net), account ids. | source |
| F17 | Glossary: approved AR "Landed cost" is «التكلفة الإجمالية للوصول» (forbidden «تكلفة الوصول»). Wording reused from `lwb1.daily.type.*`. | `docs/QA/GLOSSARY.md` |
| F18 | The GRNI register is BASE-CURRENCY ONLY (D-565, Phase 3.15 S9-1): `GrniRegister.Build` drops every receipt line in another currency from the open items and reports it as the inconsistency `fx_difference_not_supported` (`GrniRegister.cs:44-49`, constant `:20-22`); `GrniRegisterReport` carries one base-currency `OpenValue` (`:25`) and `Consistent` is true only with zero inconsistencies (`:27`); the reconciliation compares it with the base-currency ledger balance and holds only if the register is consistent (`Reconcile`, `:64-65`; record `:32`). So every GRNI figure is in the base currency and foreign-currency receipts are NOT in the figures. Purchase and sales header saves advance the commercial document's own revision by one with an Updated event (`PurchaseDocumentService.cs:141-149,171,218,297`; sales mirror `SalesDocumentService.cs:107-118`); a missing If-Match is `428 precondition_required` (`PurchaseDocumentService.cs:176,235`; `SalesDocumentService.cs:126`). | source |

## 2. What this clearance authorizes and cannot

Authorizes: the design delta below as the reference for Local work packages (section 6); the listed AR/EN strings as drafts under `lwb1.c7.*` (family verified unused; `lwb1.trk.*` and `lwb1.flow.*` already exist and are avoided).

Cannot: activate any route, register a type, approve any posting effect, change D-214, create permissions, claim an accounting rule, or edit reserved files from a releasable package. Every item that needs a missing route is a request (section 10) and stays HELD.

## 3. Ship gates and decisions

Ship gates (all must hold before a mount PR):
- G-A purchase/sales endpoints wired in `Program.cs` and the contracts corrected (R-C7-4).
- G-B at least one holder of the relevant permission exists (OQ-C7-2) and types are registered, which needs the D-214 owner decision (OQ-C7-1).
- G-C catalogue merge (WP-C1-1) done before any `lwb1.c7` import.
- G-D adapter wiring: allow-list prefixes and an `ops` source (R-C7-4).
- G-E R-C5-5 (scrolling body plus fixed action bar) for the money-entry panels.
- G-F the server contract a held body needs is published and wired: R-C7-1 (GRNI, with filtered total, close-code and inconsistency list), R-C7-2 (matching), R-C7-3 (returns, landed cost), R-C7-5 (line tracking), R-C7-6 (actor names), R-C7-7 (commercial-accounting), plus the owner answers it depends on (OQ-C7-3 for tracked-line entry, OQ-C7-4 for sales returns). WP-C7-4 bodies name the exact contracts they need (section 6).
- G-G independent design fidelity review (CLAUDE.md governance) with side-by-side screenshots, both locales, three sizes, three tool states.

Decisions (design authority, routine, reversible):
- D-1 Tab rule evaluated honestly. DS-02/03/PP-1 name Document/Lines/History tabs; production has RecordHead above `lines|links|history` (F12/F13). The reference header group is replaced by RecordHead under D-396, so the delta adds NO Document tab. The family tabs CONFORM to DS-02 and DS-03: Tab "Purchase" (DS-02 section 1), Tab "Sales" (DS-03 section 1) and Tab "Matching" (DS-02 section 2). Tab order for a saved document: `lines`, `purchase` or `sales` (only for documents of that family), `matching` (supplier invoice only, in separate invoice mode and only when several groups exist, as the contract says), `links`, `allocations` (only when C4 ships it), `history`. Justification for the Sales tab (revision 1 had made it a record-foot disclosure; the independent review did not accept that deviation and revision 2 conforms): the Sales header is a separate resource with its own header revision (`If-Match`), its own permission (`company.sales.update`, branch scope) and its own save step, plus a read-only strip with header audit; it must not share a visual group with the commercial-document header in RecordHead, which compacts for sealed documents (`CommercialDocuments.tsx:434`). It is built like the Purchase tab, so the two families follow ONE rule. No placeholder tabs: each tab exists only for its family and state.
- D-2 Purchase and Sales sections are editable only when status is Draft (server `document_not_draft`); otherwise read-only with the stated reason; hidden for documents of other families.
- D-3 Save is one action with a sequential server sequence and explicit revision propagation (F18): (1) commercial document PUT with the held document revision; (2) purchase/sales header PUT with If-Match = the HEADER revision (0 = create; absent gives `428 precondition_required`, malformed gives `400 invalid_if_match`, stale gives `412 revision_conflict`); this step also advances the commercial document's own revision by one and appends an Updated event; (3) purchase prices PUT (purchase family only) with If-Match = the header revision RETURNED by step 2 (never computed by the client); every line of the document is sent exactly once (`lines_mismatch` otherwise), and lines whose item, unit or quantity changed in step 1 come back `stale` and must be re-priced. When only prices changed (steps 1 and 2 have nothing to send), step 2 is SKIPPED and step 3 uses the header revision HELD from the last read; step 3 also advances the commercial document's own revision by one (`PurchaseDocumentService.cs:297`, `MarkEditedAsync` with an Updated event), as steps 1 and 2 do, so the final re-read is mandatory in every path. After the sequence, successful or partial, the client re-reads the document and the family details and replaces its held revisions; otherwise the next save, Submit or Withdraw gets a guaranteed 412. No rollback; a partial failure shows `lwb1.c7.pur.partialSave` naming the step that failed and the steps already saved. No client money arithmetic: netUnitPrice/lineNet/stale/verified are shown exactly as returned. The sales header has steps 1 and 2 only.
- D-4 Raw document-type codes are replaced everywhere (every site listed in section 4.1) by the 9 document-type labels (4 existing `lwb1.daily.type.*` keys reused, 5 new `lwb1.c7.doctype.*`) plus an unknown fallback that shows the code.
- D-5 No raw actor id anywhere: History (:420), the short-close list (:897) and the Sales tab header audit show a display name when the contract provides it, else `lwb1.c7.hist.unknownActor` (request R-C7-6 for display names). Id fallbacks for party and link names (:165, :754) show `lwb1.c7.common.unknownParty` and `lwb1.c7.common.unknownDocument`, never an id.
- D-6 Tracked-line entry is CONDITIONAL on OQ-C7-3. The DS-03 section 2 target (lot picker with expiry badges, expired lots disabled, serial multi-select with count) stays the target if the owner grants sales users the privileged lot read (`company.stocktracking.view`). Only if the owner answers "free text is enough" does the fallback apply: the built `StockTrackingEditor` through a per-line "Tracking (n)" button and panel (StockDocuments precedent), free text, `receipt=false` on sales. Until OQ-C7-3 is answered this clearance decides neither; the layout of the panel (button, panel under the table, serial count only, no client lot-quantity sums) is common to both. BLOCKED on a line-tracking contract (R-C7-5), sales type registration, D-640/T-SAL-001.
- D-7 Returns and landed-cost forms are money entry: NON-MODAL in-page panels (C5 D-9), not PP-7 modals. Check is a server dry-run with the persistent label `lwb1.c7.common.previewOnly`; it mutates nothing and writes no audit. Approve availability follows server state only.
- D-8 Supplier-invoice matching shows the server result per line including `refusedLine`; no tolerance control (rounding tolerance disabled, F6).
- D-9 GRNI report CONFORMS to DS-02 section 3 and contract section 1 (revision 1 wrongly asked for currency columns and per-currency totals; corrected by the review): columns receipt document (link), line no, supplier, open quantity, open value; ONE footer total (D-565: the register is base-currency only, so one total is semantically valid; it must be SERVER-provided for the filtered set, R-C7-1; the browser never sums `SupplierTotals`); per-supplier subtotal view toggle; consistency banner listing the inconsistency codes when the register is inconsistent; reconciliation block; filters supplier (Combobox) and "open only" (both per the contract; the read service today has only `supplierId`, so "open only" is part of R-C7-1). NO currency column, NO currency filter, NO per-currency totals, NO as-of date, NO received/valuation/cleared columns (none exists in `GrniOpenItem`). A persistent note states that figures are in the base currency and foreign-currency receipts are excluded, with the excluded-line count when the server provides it. `CloseDisclosed=false` shows the "not disclosed" state instead of a verdict; paging <=200; no aging columns (not in source). The fx code in the GRNI context has its own text (`lwb1.c7.grni.err.fx_difference_not_supported`: the receipt is in a foreign currency and not in this register). Consequence under D-565 (`GrniRegister.cs:48` adds the fx inconsistency; `Consistent` is then false, `:27`; the reconciliation never holds, `:64-65`; the close verdict carries `grni_identity_broken`): whenever any foreign-currency line exists the register is INCONSISTENT. The screen presents this, as returned by the server and without any client rule, as (a) the fx code listed in the consistency banner with its GRNI-specific text, (b) the banner shown together with the persistent base-currency note and the excluded-line count (never the note alone as a neutral exclusion), and (c) for the fx cause the banner line uses `lwb1.c7.grni.inconsistentFx` (resolved by later currency support, not by a user correction) instead of the generic `lwb1.c7.grni.inconsistent` call to resolve the causes; the generic text stays for the other four causes. The reconciliation block and close verdict are shown as returned (breaks / `grni_identity_broken`), with no softening.
- D-10 `commdoc.no_effect_note` must be revised when physical or accounting effects register (as R-C5-4); until then unchanged. Sales and Purchases nav items stay "coming soon"; no placeholder screens.
- D-11 Setup screens (purchase mapping drafts; commercial-accounting mapping drafts) are composed like `FlowModePolicy` (Tabs Policies/History, draft/submit/approve/reject/cancel, ConfirmDialog only for non-numeric reason entry); PAGE-PATTERNS row 29 (PP-5 bounded form) is wrong for a draft/approve workflow and is corrected here. Trigger labels need accounting meaning review (OQ-C7-6).
- D-12 Flow deep link: the document editor links to the flow page by passing the id through `ReportScreen initial`; no typing of a GUID. This needs an `initial` prop on the existing `Lw16` `DocumentFlowPage` (F15), listed as the held work package WP-C7-7.

## 4. Design delta per screen

### 4.1 Commercial documents list and editor (`CommercialDocuments.tsx`; HELD edits; this section is the brief of `C7-H1` and lists EVERY site)
- Raw document-type codes to replace with the label helper (unknown shows `lwb1.c7.doctype.unknown` with the code): :180 list type-filter options; :196 list type column; :431 RecordHead identity summary (`form.docType`); :438-439 editor type select options; :476 PageHeader description (`doc.docType`); :802 link-source combobox label (`c.docType`).
- Raw ids to replace (every `shortId(` site of the file, re-verified in revision 3): :84 `branchLabel` fallback (branch not in the loaded list): `lwb1.c7.common.unknownBranch`; :266 party fallback `code` and `name` (`shortId(d.partyId)`; it feeds the RecordHead identity at :431 through `form.party?.name`): `lwb1.c7.common.unknownParty`, never an id; :270 item code fallback and unit code fallback (`shortId(l.itemId)`, `shortId(...)`): `lwb1.c7.common.unknownItem` and `lwb1.c7.common.unknownUnit`; :526 unit code fallback (`codes.get(id) ?? shortId(id)`): `lwb1.c7.common.unknownUnit`; :420 history actor, :897 short-close `createdBy` (both D-5); :165 `partyName` fallback and :754 `otherLabel` fallback (D-5 texts); :802 the `shortId(c.id)` fallback becomes `commdoc.unnumbered`.
- List: long labels truncate with a title and never clip the status column. Width `operational` (D-446/D-447): uses available workspace, no 72 rem cap. Semantic sizing: type filter S, status filter S, search L.
- Editor: identity and Save/Cancel stay visible from every tab; first line row and the sticky action bar visible at 960x600 (closes RM-7c-7 G4 once measured).
- Lines tab: price/discount entry is NOT added to the generic lines table; prices are in the Purchase tab (F4) keyed by line number; the Purchase tab line table repeats item name and line number read-only. The Lines-tab hint is family-specific: for the purchase family `commdoc.lines_hint` (false there: prices ARE entered) is replaced by `lwb1.c7.pur.linesHint`, which says only where prices are entered and that figures are shown as the system returns them; it makes NO claim how entered prices feed the sealed totals (the quote strategy is not part of the slice, `PurchaseModel.cs:7`). The sales family keeps `commdoc.lines_hint` (true there).
- History: actor display per D-5.

### 4.2 Purchase tab (new component, HELD mount)
Fields and roles: supplier document number M (<=64), supplier document date S (year 2000-2100), reference L (<=200), all optional. Lines grid: lineNo (read-only XS), item (read-only Fluid), unit price S, discount percent XS, expected date S (purchase_order only; other types hide it, not disable), evidence reference L (required 1..200 per line), returned read-only: net unit price, line net, price source, verified/stale badge, snapshot version. Header fields need `company.purchasing.update`; price entry needs BOTH `company.purchasing.update` AND `company.purchasing.pricing.update` (`PurchaseDocumentManagementService.cs:35`); without both, the price fields are read-only with the reason (`lwb1.c7.pur.pricePermission`). Stale: badge `lwb1.c7.pur.stale` plus text; never auto-refresh. Errors are mapped per section 5 and linked to the field (`aria-describedby`, error summary focus).

### 4.3 Sales tab (conforms to DS-03 section 1; HELD mount)
Tab "Sales" for sales-family documents, built like the Purchase tab. Fields: reference M, customer reference M, representative Combobox L (nullable; clear gives null; inactive or unknown gives `representative_inactive_or_unknown`, already in lwm13). Read-only strip: document type, branch, party, currency, status, header audit (created/updated by and at; names per D-5, which needs R-C7-6, else `lwb1.c7.hist.unknownActor`). No price, total or cost field exists (`lwb1.c7.sal.noPrice`). Draft only; sealed after Draft with the reason. Save/Cancel visible from every tab; 412 shows the reload banner. Own header revision and permission (`company.sales.update`).

### 4.4 Receipts, returns, matching, clearing (HELD, no route today)
Layout: Matching is the DS-02 section 2 TAB inside the supplier invoice (separate mode, several groups only; D-1): header summary (supplier, clearing date, period state, currency) above a table of receipt document (link), line no, quantity, server-expected value, entered net, difference, tax, final-residual flag; Check (dry-run; read-only journal preview Dr GRNI / Cr supplier control and input tax; 1920 side by side, 960 below) and Approve in the fixed action bar. Returns and landed cost are bounded-by-content NON-MODAL in-page panels under the document (D-7, an explicit and justified departure from DS-02's dialog wording: the calculator-usability rule D-446 and the C5 M-3 precedent); both take server-provided figures. Return panel fields, strictly from contract section 4 and DS-02 section 4 (no other input exists; the earlier "reason" field was invented and is removed): original receipt or direct-invoice line (Combobox L, returnable lines only; `lwb1.c7.ret.original`); returned quantity S (`lwb1.c7.ret.quantity`); pool radio Uninvoiced goods / Invoiced goods with NO default (`lwb1.c7.ret.pool`, `poolUninvoiced`, `poolInvoiced`, `choosePool`); when invoiced: the purchase invoice line (Combobox L, ALWAYS asked; `lwb1.c7.ret.invoiceLine`) and the credit note amount including tax (M; `lwb1.c7.ret.credit`; server-validated against cost plus tax, never computed in the browser); the statutory policy as READ-ONLY company-setting state (`lwb1.c7.ret.policy` with `policyConfirmed` / `policyUnconfirmed`; not a checkbox). On `return_lineage_ambiguous` the panel keeps all input and highlights the pool choice. The D-6 tracking button for tracked items is conditional on OQ-C7-3 and R-C7-5 and is not part of the contract field list. A free-text return reason, if the owner wants one, is a contract question, not a design decision (not requested: no source field). Matching result table: line, expected vs invoiced quantity, value, tax, matches flag, refusal text. Journal preview shows account names only if the contract provides them (R-C7-2); never raw account ids.

### 4.5 GRNI report (HELD, no route; conforms to DS-02 section 3 and contract section 1, D-9)
`ReportScreen` kit. Filters: supplier (Combobox L), "open only". Table columns: receipt document (link), line no, supplier, open quantity, open value; ONE footer total provided by the server for the filtered set (R-C7-1); per-supplier subtotal view toggle (from `SupplierTotals`, read as returned); persistent base-currency note, with the excluded foreign-currency line count (`lwb1.c7.grni.baseOnly`, `lwb1.c7.grni.excludedNote`); consistency banner listing the inconsistency codes (D-9: the fx cause uses `lwb1.c7.grni.inconsistentFx` and the banner always appears together with the base-currency note; the read service exposes them only through the close verdict today: R-C7-1 adds a per-line list); reconciliation block (ledger balance credit positive, register open value, difference, holds yes/no, never colour alone); close verdict card with close codes `grni_identity_broken` and `purchase_accounting_pending` and the pending-entry count, or the not-disclosed state; paging with the 200 cap; refusal texts for `grni_read_forbidden` and `grni_query_invalid_paging`.

### 4.6 Landed cost (HELD, no route)
Non-modal panel: allocation base selection and cost lines as returned by the contract; Check/Approve as in D-7; term AR «التكلفة الإجمالية للوصول».

### 4.7 Mapping setup screens (HELD)
Purchase mapping and commercial-accounting mapping per D-11. Fields per F16: docType (Combobox S), revenueTrigger, taxTrigger (only "none" offered, matches server), discountPresentation, accounts (Combobox L by name).

## 5. Strings (drafts; `tools/verify/check-qa.js` run)

Result (revision 3): 185 drafted keys (121 UI `lwb1.c7.*` including the GRNI context keys, plus 64 `lwb1.c7.err.*`; revision 3 added `unknownBranch`, `unknownItem`, `unknownUnit`, `ret.quantity`, `grni.inconsistentFx`) written to a scratch catalogue generated from the tables below, `node tools/verify/check-qa.js` printed `check-qa OK` (exit 0), scratch file removed, `git status` clean. The brief's earlier deduplication scan (value-identical to existing catalogues) was repeated: remaining single-word coincidences (tab labels, "Total", "Check", "Difference", base-unit words) are kept as screen-owned keys; the clear semantic duplicates were removed. Manual scan against `qa/glossary.ts` forbiddenAr and forbiddenEn: 0 hits. Key uniqueness verified by key. S = reuses shipped wording, N = new wording needing editorial review (AR editorial review pending; no human sign-off is claimed).

Reuse map (existing keys used INSTEAD of new ones, review L-2): document types `lwb1.daily.type.{supplier_invoice,purchase_return,sales_invoice,sales_return}`; "Reference" `lwb1.stmt.reference`; quantity not positive `error.quantity_must_be_positive` (code `quantity_not_positive` maps to it); "Line" `lwb1.mov.lineNo`; open quantity `neg.open_qty`; open value `neg.open_value`; unit price `pricing.unit_price`; net unit price `pricing.quote.net_unit`; representative `pr.representative`; supplier column and supplier filter use ONE key `lwb1.c7.grni.colSupplier`; "Difference" is the one key `lwb1.c7.common.difference` (GRNI reconciliation and matching). Terminology: the supplier invoice is called "Purchase invoice" (AR «فاتورة مشتريات») everywhere, including returns and matching. Refusal reuse: `commdoc.error.period_closed`, `pm.error.tax_recoverability_not_supported`, `error.duplicate_supplier_invoice_number`, `stock.error.{lot_not_found,lot_expired,lot_quantity_insufficient,serial_expired}`, `stock.field.{serial_not_found,serial_not_in_warehouse}`, `commdoc.error.document_not_draft`, `commdoc.error.customer_required`, lwm13 (7 codes). The 59 new refusal keys of revision 0.1 become 58 (quantity_not_positive reused): 61 contract codes minus 2 reused (period_not_open, tax_recoverability_not_supported) minus 1 (quantity_not_positive), plus 4 GRNI inconsistency codes, plus `fallback` and `gated501` = 64.

### 5.1 UI strings

| Key | AR | EN | S/N |
|---|---|---|---|
| `lwb1.c7.doctype.purchase_order` | أمر شراء | Purchase order | N |
| `lwb1.c7.doctype.goods_receipt` | استلام بضاعة | Goods receipt | N |
| `lwb1.c7.doctype.quotation` | عرض سعر | Quotation | N |
| `lwb1.c7.doctype.sales_order` | أمر بيع | Sales order | N |
| `lwb1.c7.doctype.delivery_note` | إشعار تسليم | Delivery note | N |
| `lwb1.c7.doctype.unknown` | نوع مستند غير معروف: {code} | Unknown document type: {code} | N |
| `lwb1.c7.common.previewOnly` | معاينة فقط: لم يُسجَّل شيء. | Preview only: nothing was recorded. | N |
| `lwb1.c7.common.receiptDoc` | مستند الاستلام | Receipt document | N |
| `lwb1.c7.common.codeDetails` | الرمز: {code} | Code: {code} | N |
| `lwb1.c7.common.notAvailable` | غير متاح: {reason} | Not available: {reason} | N |
| `lwb1.c7.common.difference` | الفرق | Difference | S |
| `lwb1.c7.hist.unknownActor` | مستخدم غير معروف | Unknown user | N |
| `lwb1.c7.common.unknownParty` | طرف غير معروف | Unknown party | N |
| `lwb1.c7.common.unknownDocument` | مستند غير معروف | Unknown document | N |
| `lwb1.c7.common.unknownBranch` | فرع غير معروف | Unknown branch | N |
| `lwb1.c7.common.unknownItem` | صنف غير معروف | Unknown item | N |
| `lwb1.c7.common.unknownUnit` | وحدة غير معروفة | Unknown unit | N |
| `lwb1.c7.pur.tab` | المشتريات | Purchasing | S |
| `lwb1.c7.pur.sectionHeader` | بيانات مستند المورّد | Supplier document details | N |
| `lwb1.c7.pur.supplierDocNo` | رقم مستند المورّد | Supplier document number | N |
| `lwb1.c7.pur.supplierDocDate` | تاريخ مستند المورّد | Supplier document date | N |
| `lwb1.c7.pur.sectionPrices` | الأسعار المُدخلة | Entered prices | N |
| `lwb1.c7.pur.discountPct` | نسبة الخصم | Discount percent | N |
| `lwb1.c7.pur.expectedDate` | التاريخ المتوقع | Expected date | N |
| `lwb1.c7.pur.evidence` | مرجع إثبات السعر | Price evidence reference | N |
| `lwb1.c7.pur.priceSource` | مصدر السعر | Price source | N |
| `lwb1.c7.pur.verified` | موثّق | Verified | N |
| `lwb1.c7.pur.notVerified` | غير موثّق | Not verified | N |
| `lwb1.c7.pur.stale` | قديم | Stale | N |
| `lwb1.c7.pur.staleNote` | تغيّرت المادة أو الوحدة أو الكمية لهذا السطر بعد تسعيره؛ السعر القديم لا يُعتدّ به. أدخل السعر من جديد. | The item, unit or quantity of this line changed after it was priced; a stale price is not evidence. Enter the price again. | N |
| `lwb1.c7.pur.headerFirst` | احفظ بيانات مستند المورّد قبل إدخال الأسعار. | Save the supplier document details before entering prices. | N |
| `lwb1.c7.pur.notDraft` | تُعدَّل بيانات المشتريات في حالة المسودة فقط. | Purchasing details can be edited only while the document is a draft. | N |
| `lwb1.c7.pur.linesHint` | الأسعار تُدخل في تبويب المشتريات؛ والإجماليات وصافي السطر تُعرض كما يعيدها النظام. | Prices are entered in the Purchasing tab; totals and line net are shown as the system returns them. | N |
| `lwb1.c7.pur.pricePermission` | إدخال الأسعار يتطلب صلاحية إدخال أسعار المشتريات. | Entering prices needs the purchase price entry permission. | N |
| `lwb1.c7.pur.partialSave` | حُفظ جزء من التعديلات: {done}. لم يُحفظ: {failed}. | Part of your changes was saved: {done}. Not saved: {failed}. | N |
| `lwb1.c7.pur.noEffect` | حفظ بيانات المشتريات أو الأسعار لا يحرّك مخزوناً ولا يُنشئ قيداً محاسبياً. | Saving purchasing details or prices moves no stock and creates no accounting entry. | S |
| `lwb1.c7.sal.tab` | المبيعات | Sales | S |
| `lwb1.c7.pur.gated` | مستندات الشراء غير مفعّلة بعد؛ لا يمكن إنشاؤها أو تعديلها. | Purchase documents are not enabled yet; they cannot be created or edited. | N |
| `lwb1.c7.sal.customerRef` | مرجع العميل | Customer reference | N |
| `lwb1.c7.sal.sectionHeader` | بيانات المبيعات | Sales details | N |
| `lwb1.c7.sal.repNone` | بلا مندوب | No representative | N |
| `lwb1.c7.sal.notDraft` | تُعدَّل بيانات المبيعات في حالة المسودة فقط. | Sales details can be edited only while the document is a draft. | N |
| `lwb1.c7.sal.noPrice` | لا حقل هنا للسعر أو الإجمالي أو التكلفة؛ يحسبها النظام. | There is no price, total or cost field here; the system computes them. | N |
| `lwb1.c7.sal.gated` | مستندات البيع غير مفعّلة بعد؛ لا يمكن إنشاؤها أو تعديلها. | Sales documents are not enabled yet; they cannot be created or edited. | N |
| `lwb1.c7.trl.hint` | سمِّ دفعات أو أرقاماً تسلسلية موجودة فعلاً في مستودع الصرف؛ لا يختار النظام شيئاً بدلاً منك. | Name lots or serial numbers that already exist in the source warehouse; the system never picks one for you. | N |
| `lwb1.c7.trl.serialCount` | عدد الأرقام التسلسلية المُسمّاة: {n} | Serial numbers named: {n} | N |
| `lwb1.c7.trl.expiredNote` | لا تُصرف الدفعات ولا الأرقام التسلسلية المنتهية الصلاحية، ولا يوجد تجاوز لذلك. | Expired lots and serial numbers cannot be sold and there is no override. | N |
| `lwb1.c7.trl.err.sales_tracking_rows_required` | المادة متتبَّعة؛ أضف تفاصيل التتبع للسطر. | The item is tracked; add tracking details for the line. | N |
| `lwb1.c7.trl.err.sales_untracked_item_with_tracking_rows` | المادة غير متتبَّعة؛ احذف تفاصيل التتبع من السطر. | The item is not tracked; remove the tracking details from the line. | N |
| `lwb1.c7.trl.err.sales_tracking_row_needs_exactly_one_of_lot_or_serial` | كل صف تتبع يسمّي دفعة واحدة أو رقماً تسلسلياً واحداً، لا الاثنين ولا لا شيء. | Each tracking row names one lot or one serial number, not both and not neither. | N |
| `lwb1.c7.trl.err.sales_tracking_quantity_differs_from_line` | كمية التتبع لا تساوي كمية السطر. | The tracked quantity differs from the line quantity. | N |
| `lwb1.c7.trl.err.sales_serial_quantity_must_be_one` | كمية الرقم التسلسلي الواحد تساوي واحداً. | The quantity of one serial number must be one. | N |
| `lwb1.c7.trl.err.sales_serial_named_twice` | رقم تسلسلي مذكور أكثر من مرة. | A serial number is named more than once. | N |
| `lwb1.c7.grni.title` | بضاعة مستلمة غير مفوترة | Goods received not invoiced | N |
| `lwb1.c7.grni.subtitle` | بنود الاستلام التي لم تُفوتر بعد أو فُوترت جزئياً، بالعملة الأساسية. للعرض فقط. | Receipt lines not invoiced yet, or only partly, in the base currency. Read only. | N |
| `lwb1.c7.grni.colSupplier` | المورّد | Supplier | S |
| `lwb1.c7.grni.totals` | الإجمالي لكل مورّد | Open amount per supplier | N |
| `lwb1.c7.grni.footerTotal` | الإجمالي | Total | N |
| `lwb1.c7.grni.filterOpenOnly` | البنود المفتوحة فقط | Open items only | N |
| `lwb1.c7.grni.baseOnly` | الأرقام هنا بالعملة الأساسية فقط؛ استلامات العملات الأجنبية غير مشمولة فيها. | Figures here are in the base currency only; receipts in a foreign currency are not included. | N |
| `lwb1.c7.grni.excludedNote` | بنود استلام بعملة أجنبية مستبعدة من هذه الأرقام: {n} | Receipt lines in a foreign currency excluded from these figures: {n} | N |
| `lwb1.c7.grni.itemCount` | عدد البنود المفتوحة: {n} | Open items: {n} | N |
| `lwb1.c7.grni.reconTitle` | مطابقة الدفتر | Ledger reconciliation | N |
| `lwb1.c7.grni.reconLedger` | رصيد الدفتر (الدائن موجب) | Ledger balance (credit positive) | N |
| `lwb1.c7.grni.reconRegister` | القيمة المفتوحة في السجل | Open value in the register | N |
| `lwb1.c7.grni.reconHolds` | المطابقة سليمة | The reconciliation holds | N |
| `lwb1.c7.grni.reconBreaks` | المطابقة غير سليمة | The reconciliation does not hold | N |
| `lwb1.c7.grni.pending` | قيود مشتريات معلّقة: {n} | Pending purchasing entries: {n} | N |
| `lwb1.c7.grni.closeClear` | يمكن إغلاق الفترة من جهة هذا السجل. | The period may close as far as this register is concerned. | N |
| `lwb1.c7.grni.closeBlocked` | لا يمكن إغلاق الفترة من جهة هذا السجل. | The period cannot close as far as this register is concerned. | N |
| `lwb1.c7.grni.close.grni_identity_broken` | رصيد الدفتر لا يساوي القيمة المفتوحة في السجل. | The ledger balance does not equal the open value in the register. | N |
| `lwb1.c7.grni.close.purchase_accounting_pending` | توجد قيود مشتريات معلّقة لم تُرحَّل بعد. | Purchasing entries are pending and not yet posted. | N |
| `lwb1.c7.grni.err.grni_read_forbidden` | لا تملك صلاحية قراءة هذا التقرير. | You may not read this report. | N |
| `lwb1.c7.grni.err.grni_query_invalid_paging` | معاملات الصفحات غير صالحة. | The paging parameters are not valid. | N |
| `lwb1.c7.grni.err.fx_difference_not_supported` | استلام بعملة أجنبية: غير مُدرج في هذا السجل الذي يقتصر على العملة الأساسية. | A receipt in a foreign currency: it is not in this register, which covers the base currency only. | N |
| `lwb1.c7.grni.closeNotDisclosed` | نتيجة الشركة الإجمالية لا تظهر إلا لمن يحق له قراءة جميع الموردين. | The company-wide result is shown only to someone who may read all suppliers. | N |
| `lwb1.c7.grni.inconsistent` | السجل غير متّسق؛ لا تعتمد هذه الأرقام قبل معالجة الأسباب المذكورة. | The register is inconsistent; do not rely on these figures before the listed causes are resolved. | N |
| `lwb1.c7.grni.inconsistentFx` | يتضمن السجل بنود استلام بعملة أجنبية؛ هذا السبب لا يُعالَج بتصحيح من المستخدم، بل عند توفّر دعم العملات الأجنبية في إصدار لاحق. | The register contains foreign-currency receipt lines. This cause is not resolved by a user correction; it is resolved when foreign-currency support becomes available in a later release. | N |
| `lwb1.c7.grni.empty` | لا توجد بنود مفتوحة. | There are no open items. | N |
| `lwb1.c7.grni.gated` | تقرير البضاعة المستلمة غير المفوترة غير متاح بعد. | The goods received not invoiced report is not available yet. | N |
| `lwb1.c7.mat.tab` | المطابقة | Matching | N |
| `lwb1.c7.mat.clearingDate` | تاريخ التسوية | Clearing date | N |
| `lwb1.c7.mat.periodState` | حالة الفترة | Period state | N |
| `lwb1.c7.mat.colReceiptLine` | سطر الاستلام | Receipt line | N |
| `lwb1.c7.mat.colExpected` | القيمة المتوقعة (من النظام) | Expected value (from the system) | N |
| `lwb1.c7.mat.colEntered` | الصافي المُدخل | Entered net | N |
| `lwb1.c7.mat.colFinal` | المتبقي النهائي | Final residual | N |
| `lwb1.c7.mat.statusMatches` | مطابق | Matches | N |
| `lwb1.c7.mat.statusDiffers` | غير مطابق | Differs | N |
| `lwb1.c7.mat.check` | فحص | Check | N |
| `lwb1.c7.mat.lastCheck` | نتيجة آخر فحص | Last check result | N |
| `lwb1.c7.mat.proposedEntry` | القيد المقترح | Proposed entry | N |
| `lwb1.c7.mat.reloadRetry` | إعادة التحميل والمحاولة | Reload and retry | N |
| `lwb1.c7.ret.original` | سطر الاستلام أو فاتورة المشتريات الأصلي | Original receipt or purchase invoice line | N |
| `lwb1.c7.ret.quantity` | الكمية المرتجعة | Returned quantity | N |
| `lwb1.c7.ret.pool` | نوع البضاعة المرتجعة | Goods being returned | N |
| `lwb1.c7.ret.poolUninvoiced` | بضاعة غير مفوترة | Uninvoiced goods | N |
| `lwb1.c7.ret.poolInvoiced` | بضاعة مفوترة | Invoiced goods | N |
| `lwb1.c7.ret.invoiceLine` | سطر فاتورة المشتريات | Purchase invoice line | N |
| `lwb1.c7.ret.credit` | مبلغ إشعار الدائن شاملاً الضريبة | Credit note amount including tax | N |
| `lwb1.c7.ret.policy` | تأكيد السياسة النظامية (إعداد الشركة) | Statutory policy confirmation (company setting) | N |
| `lwb1.c7.ret.policyConfirmed` | مؤكَّدة | Confirmed | N |
| `lwb1.c7.ret.policyUnconfirmed` | غير مؤكَّدة | Not confirmed | N |
| `lwb1.c7.ret.choosePool` | اختر نوع البضاعة المرتجعة وسطر فاتورة المشتريات؛ لا يوجد اختيار افتراضي. | Choose the goods type and the purchase invoice line; there is no default. | N |
| `lwb1.c7.lc.title` | التكلفة الإجمالية للوصول | Landed cost | S |
| `lwb1.c7.lc.charge` | مبلغ المصروف | Charge amount | N |
| `lwb1.c7.lc.base` | أساس التوزيع | Allocation base | N |
| `lwb1.c7.lc.baseValue` | القيمة | Value | N |
| `lwb1.c7.lc.baseQuantity` | الكمية | Quantity | S |
| `lwb1.c7.lc.baseExplicit` | حصص صريحة | Explicit shares | N |
| `lwb1.c7.lc.share` | الحصة | Share | N |
| `lwb1.c7.lc.resulting` | المبلغ الناتج | Resulting amount | N |
| `lwb1.c7.lc.atReceiptOnly` | تُوزَّع المصروفات عند الاستلام فقط؛ لا تُوزَّع هنا مصروفات تصل بعد الاستلام. | Charges are allocated at receipt only; charges arriving after receipt are not allocated here. | N |
| `lwb1.c7.field.supplier_required` | يجب أن يكون الطرف مورّداً نشطاً. | The party must be an active supplier. | N |
| `lwb1.c7.field.supplier_document_number_invalid` | رقم مستند المورّد من 1 إلى 64 حرفاً بلا أحرف تحكّم. | The supplier document number is 1 to 64 characters with no control characters. | N |
| `lwb1.c7.field.supplier_document_date_invalid` | تاريخ مستند المورّد يجب أن يقع بين سنتي 2000 و2100. | The supplier document date must fall between the years 2000 and 2100. | N |
| `lwb1.c7.field.reference_invalid` | المرجع من 1 إلى 200 حرف بلا أحرف تحكّم. | The reference is 1 to 200 characters with no control characters. | N |
| `lwb1.c7.field.evidence_reference_invalid` | مرجع إثبات السعر من 1 إلى 200 حرف بلا أحرف تحكّم. | The price evidence reference is 1 to 200 characters with no control characters. | N |
| `lwb1.c7.field.expected_date_not_allowed` | التاريخ المتوقع مسموح في أمر الشراء فقط. | The expected date is allowed on a purchase order only. | N |
| `lwb1.c7.field.customer_reference_invalid` | مرجع العميل من 1 إلى 64 حرفاً بلا أحرف تحكّم. | The customer reference is 1 to 64 characters with no control characters. | N |
| `lwb1.c7.field.representative_invalid` | المندوب المحدد غير صالح. | The selected representative is not valid. | N |
### 5.2 Refusal strings (key = `lwb1.c7.err.<server code>`)

| Key | AR | EN | S/N |
|---|---|---|---|
| `lwb1.c7.err.value_differs_from_receipt_valuation` | قيمة الفاتورة تختلف عن تقييم الاستلام؛ لا يوجد هامش سماح. | The invoice value differs from the receipt valuation; there is no tolerance. | N |
| `lwb1.c7.err.quantity_exceeds_received` | الكمية المفوترة تتجاوز الكمية المستلمة. | The invoiced quantity exceeds the received quantity. | N |
| `lwb1.c7.err.tax_differs_from_order` | ضريبة الفاتورة تختلف عن ضريبة الأمر. | The invoice tax differs from the tax of the order. | N |
| `lwb1.c7.err.tax_recoverability_undeclared` | لم يُصرَّح بقابلية استرداد هذه الضريبة. | The recoverability of this tax has not been declared. | N |
| `lwb1.c7.err.tax_account_missing` | حساب الضريبة غير مهيأ. | The tax account is not configured. | N |
| `lwb1.c7.err.fx_difference_not_supported` | المبالغ بعملة أجنبية وفروق سعر الصرف غير مدعومة بعد. | Foreign-currency amounts and exchange rate differences are not supported yet. | N |
| `lwb1.c7.err.party_differs_from_receipt` | مورّد الفاتورة يختلف عن مورّد الاستلام. | The invoice supplier differs from the receipt supplier. | N |
| `lwb1.c7.err.currency_differs_from_receipt` | عملة الفاتورة تختلف عن عملة الاستلام. | The invoice currency differs from the receipt currency. | N |
| `lwb1.c7.err.receipt_line_not_valued` | سطر الاستلام لم يُقيَّم بعد. | The receipt line has not been valued yet. | N |
| `lwb1.c7.err.duplicate_receipt_line` | سطر الاستلام مذكور أكثر من مرة. | The receipt line is named more than once. | N |
| `lwb1.c7.err.purchase_accounting_mapping_missing` | الربط المحاسبي للمشتريات غير معتمد. | The purchase accounting mapping is not approved. | N |
| `lwb1.c7.err.supplier_control_account_missing` | حساب مراقبة المورّد غير مهيأ. | The supplier control account is not configured. | N |
| `lwb1.c7.err.net_amount_not_positive` | الصافي المُدخل يجب أن يكون أكبر من صفر. | The entered net must be greater than zero. | N |
| `lwb1.c7.err.invoice_has_no_lines` | الفاتورة بلا سطور. | The invoice has no lines. | N |
| `lwb1.c7.err.receipt_line_inconsistent` | بيانات سطر الاستلام غير متّسقة؛ راجع السجل. | The receipt line data is inconsistent; check the register. | N |
| `lwb1.c7.err.cleared_value_exceeds_retained_valuation` | القيمة المُسوّاة تتجاوز التقييم المحتفَظ به. | The cleared value exceeds the retained valuation. | N |
| `lwb1.c7.err.cleared_tax_exceeds_expected_tax` | الضريبة المُسوّاة تتجاوز الضريبة المتوقعة. | The cleared tax exceeds the expected tax. | N |
| `lwb1.c7.err.expected_tax_source_not_configured` | مصدر الضريبة المتوقعة غير مهيأ. | The expected tax source is not configured. | N |
| `lwb1.c7.err.clearing_before_receipt_recognition` | تاريخ التسوية يسبق إثبات الاستلام. | The clearing date is before the receipt was recognised. | N |
| `lwb1.c7.err.clearing_period_before_receipt_period` | فترة التسوية تسبق فترة الاستلام. | The clearing period is before the receipt period. | N |
| `lwb1.c7.err.clearing_period_not_open` | فترة التسوية غير مفتوحة. | The clearing period is not open. | N |
| `lwb1.c7.err.receipt_recognition_unknown` | تعذّر تحديد إثبات الاستلام. | The recognition of the receipt cannot be determined. | N |
| `lwb1.c7.err.partial_invoice_policy_not_verified` | سياسة الفوترة الجزئية لم يُتحقق منها بعد. | The partial invoicing policy has not been verified yet. | N |
| `lwb1.c7.err.partial_invoice_tax_policy_unresolved` | سياسة الضريبة في الفوترة الجزئية غير محسومة. | The tax policy for partial invoicing is unresolved. | N |
| `lwb1.c7.err.clearing_register_changed_concurrently` | تغيّر سجل التسوية أثناء العملية. أعد التحميل ثم حاول مجدداً؛ ما أدخلته محفوظ في الشاشة. | The clearing register changed meanwhile. Reload and try again; what you entered stays on screen. | N |
| `lwb1.c7.err.return_kind_not_enabled` | هذا النوع من المرتجعات غير مفعّل. | This kind of return is not enabled. | N |
| `lwb1.c7.err.return_recorded_kind_not_enabled` | نوع المرتجع المسجَّل غير مفعّل. | The recorded kind of return is not enabled. | N |
| `lwb1.c7.err.invoice_line_number_invalid` | رقم سطر الفاتورة غير صالح. | The invoice line number is not valid. | N |
| `lwb1.c7.err.clearing_date_outside_period` | تاريخ التسوية خارج الفترة. | The clearing date is outside the period. | N |
| `lwb1.c7.err.tax_differs_from_expected_source` | الضريبة تختلف عن المصدر المتوقع. | The tax differs from the expected source. | N |
| `lwb1.c7.err.original_document_required` | يلزم تحديد المستند الأصلي. | The original document is required. | N |
| `lwb1.c7.err.purchase_return_cost_not_provable` | تعذّر إثبات تكلفة المرتجع. | The cost of the return cannot be proven. | N |
| `lwb1.c7.err.purchase_return_statutory_policy_unconfirmed` | السياسة النظامية للمرتجعات غير مؤكَّدة في إعدادات الشركة. | The statutory policy for returns is not confirmed in the company settings. | N |
| `lwb1.c7.err.quantity_exceeds_returnable` | الكمية تتجاوز الكمية القابلة للإرجاع. | The quantity exceeds the returnable quantity. | N |
| `lwb1.c7.err.purchase_return_credit_differs_from_cost` | مبلغ إشعار الدائن لا يساوي التكلفة مضافاً إليها الضريبة. | The credit note amount differs from the cost plus tax. | N |
| `lwb1.c7.err.purchase_return_credit_not_applicable_uninvoiced` | لا ينطبق إشعار دائن على بضاعة غير مفوترة. | A credit note does not apply to uninvoiced goods. | N |
| `lwb1.c7.err.purchase_return_spans_invoiced_and_uninvoiced` | المرتجع يشمل بضاعة مفوترة وغير مفوترة؛ افصلهما في مرتجعين. | The return covers invoiced and uninvoiced goods; split it into two returns. | N |
| `lwb1.c7.err.original_line_inconsistent` | بيانات السطر الأصلي غير متّسقة. | The original line data is inconsistent. | N |
| `lwb1.c7.err.return_lineage_ambiguous` | تعذّر تحديد ما إذا كانت البضاعة مفوترة؛ اختر النوع وسطر فاتورة المشتريات. | It cannot be determined whether the goods were invoiced; choose the type and the purchase invoice line. | N |
| `lwb1.c7.err.return_lineage_does_not_match_original` | المرجع المختار لا يطابق السطر الأصلي. | The chosen reference does not match the original line. | N |
| `lwb1.c7.err.return_lineage_invoice_reference_missing` | اختر سطر فاتورة المشتريات للبضاعة المفوترة. | Choose the purchase invoice line for invoiced goods. | N |
| `lwb1.c7.err.return_lineage_uninvoiced_with_invoice_reference` | بضاعة غير مفوترة لا تحمل مرجع فاتورة؛ احذف سطر الفاتورة. | Uninvoiced goods carry no invoice reference; remove the invoice line. | N |
| `lwb1.c7.err.return_lineage_target_cannot_take_quantity` | الهدف المختار لا يتسع لهذه الكمية. | The chosen target cannot take this quantity. | N |
| `lwb1.c7.err.charge_type_not_capitalisable` | نوع المصروف لا يُرسمل في التكلفة. | This charge type cannot be capitalised. | N |
| `lwb1.c7.err.charge_source_document_missing` | مستند مصدر المصروف غير موجود. | The source document of the charge is missing. | N |
| `lwb1.c7.err.charge_exceeds_source_document` | المصروف يتجاوز مستند مصدره. | The charge exceeds its source document. | N |
| `lwb1.c7.err.late_charge_not_supported` | المصروفات المتأخرة بعد الاستلام غير مدعومة. | Charges arriving after receipt are not supported. | N |
| `lwb1.c7.err.allocation_base_mixed_units` | أساس الكمية يتطلب وحدة واحدة لجميع السطور. | The quantity base needs one unit for all lines. | N |
| `lwb1.c7.err.no_allocable_line` | لا يوجد سطر يمكن توزيع المصروف عليه. | There is no line the charge can be allocated to. | N |
| `lwb1.c7.err.reduction_exceeds_line_amount` | التخفيض يتجاوز مبلغ السطر. | The reduction exceeds the line amount. | N |
| `lwb1.c7.err.explicit_shares_do_not_sum_to_charge` | مجموع الحصص الصريحة لا يساوي المصروف. | The explicit shares do not add up to the charge. | N |
| `lwb1.c7.err.charge_on_settling_receipt` | لا يُسجَّل مصروف على استلام تمّت تسويته. | A charge cannot be recorded on a receipt that is already settled. | N |
| `lwb1.c7.err.amount_not_in_minor_units` | المبلغ لا يتوافق مع أصغر وحدة للعملة. | The amount does not fit the smallest unit of the currency. | N |
| `lwb1.c7.err.at_receipt_charge_spans_receipts` | المصروف عند الاستلام يمتد على أكثر من استلام واحد. | The at-receipt charge spans more than one receipt. | N |
| `lwb1.c7.err.invoice_level_discount_requires_landed_cost_contract` | خصم مستوى الفاتورة يتطلب عقد التكلفة الإجمالية للوصول. | An invoice-level discount needs the landed cost contract. | N |
| `lwb1.c7.err.invoice_rounding_difference_not_supported` | فرق التقريب في الفاتورة غير مدعوم. | An invoice rounding difference is not supported. | N |
| `lwb1.c7.err.amount_negative` | المبلغ لا يمكن أن يكون سالباً. | The amount cannot be negative. | N |
| `lwb1.c7.err.inventory_account_missing` | حساب المخزون غير مهيأ. | The inventory account is not configured. | N |
| `lwb1.c7.err.cleared_quantity_exceeds_received` | الكمية المُسوّاة تتجاوز الكمية المستلمة. | The cleared quantity exceeds the received quantity. | N |
| `lwb1.c7.err.cleared_value_exceeds_valuation` | القيمة المُسوّاة تتجاوز تقييم الاستلام. | The cleared value exceeds the receipt valuation. | N |
| `lwb1.c7.err.negative_figure` | يوجد رقم سالب في السجل. | The register contains a negative figure. | N |
| `lwb1.c7.err.quantity_fully_cleared_but_value_left` | الكمية سُوّيت بالكامل وبقيت قيمة غير مسوّاة. | The quantity is fully cleared but value is left. | N |
| `lwb1.c7.err.fallback` | تعذّر إكمال العملية. الرمز: {code} | The operation could not be completed. Code: {code} | N |
| `lwb1.c7.err.gated501` | هذه الميزة غير مفعّلة بعد. | This feature is not enabled yet. | N |
## 6. Local work packages

Releasable now (WP-C7-1, WP-C7-2a and WP-C7-2b, i.e. saveSequence and the refusal map; the rest HELD) after the lead registers `C7-W1` with exact new-file paths (proposed: `pages/Lw13/purchase-sales/`, `packages/api-client/src/lw/ops/purchaseDocuments.ts`, `salesDocuments.ts` plus tests; GRNI view under `pages/Lw16/grni/`). New files only; no reserved-file edit. WP-C7-1 does NOT touch `packages/api-client/src/lw/ops/index.ts` (export) or `clientTransport.ts` (`OPS_ROUTE_PREFIXES`): both are existing files that belong to gate G-D; its tests import the new modules directly with the fake transport (`fakeTransport.testutil.ts`). The proposed new paths do not exist today (checked with `git ls-files`).

| WP | Content | Status |
|---|---|---|
| WP-C7-1 | api-client adapters for purchase/sales documents with fake-transport tests. Negative tests required: non-GUID id, `%2e%2e`, `?` in id, missing or negative revision (a missing If-Match case mirrors the server `428 precondition_required`), decimal strings round-trip unchanged, caps 64/200, year 2000-2100, every line exactly once | RELEASABLE after C7-W1 is registered (does not depend on any review finding) |
| WP-C7-2a | Pure helpers (no JSX), only: docTypeLabel, purchaseInput builder, visibility rules | RELEASABLE after C7-W1 |
| WP-C7-2b | saveSequence (D-3 with revision propagation) and the refusal-code map (code to key, fallback; GRNI context keys; `stock.field.serial_*`; `error.quantity_must_be_positive`) | `saveSequence`: RELEASABLE after C7-W1 (the N-3 rule is now in D-3; a delta confirmation of this one sentence suffices); the refusal-code map: RELEASABLE after C7-W1 |
| WP-C7-3 | Catalogue file `messages.lwb1.purchasesales.ts` with section 5 keys | merge HELD with WP-C1-1 (G-C); also HELD for the delta review |
| WP-C7-4 | Body components (Purchase tab, Sales tab, Matching tab, return/landed panels, GRNI view) | HELD: G-A, G-B, G-D, G-E and G-F; Purchase/Sales tabs need none beyond G-A/B/D; Matching needs R-C7-2; GRNI needs R-C7-1; returns and landed cost need R-C7-3 and OQ-C7-4 (sales returns); tracked-line entry needs R-C7-5 and OQ-C7-3 |
| WP-C7-5 | `CommercialDocuments.tsx` edits (RM-7c-7 G4 closure, type labels, raw ids, family hint, actor display; section 4.1) | HELD: reserved file, lead row `C7-H1` |
| WP-C7-6 | Route and menu mounts | HELD: all ship gates |
| WP-C7-7 | `initial` prop on `pages/Lw16/document-flow/DocumentFlowPage.tsx` for the D-12 deep link (existing file, row 254 area) | HELD: reserved/existing file, needs a lead row |

## 7. Acceptance criteria (measurable; each at 1920x1080, 1366x768, 960x600; AR RTL and EN LTR; tool states closed, calc, calc+learning+info)

- C7-G1 Widths per DS-00: content 1738/1412 (1920), 1184/858 (1366), 778/578 (960) closed/tool column open; operational screens use them, no 72 rem cap; settings screens stay bounded.
- C7-G2 Field roles: supplierDocNo M, supplierDocDate S, purchase reference L, unitPrice S, discount XS/S, expectedDate S, evidence L, sales reference M, customerRef M, representative L; widths within `fieldSizing.ts` ranges (XS 4.5-8, S 9-13, M 12-22, L 16-30, XL 20-42, Fluid 16-64 rem).
- C7-G3 No page horizontal scroll; tables reflow via the existing `responsiveRows` mechanism (no new breakpoint); no clipping of type labels.
- C7-G4 First line row and action bar visible at 960x600 with RecordHead; tab and Save/Cancel remain reachable from every tab.
- C7-G11 GRNI: no currency column or filter exists; the base-currency note is visible whenever the register is shown; the footer total equals the server total for the same filter (test with a fake server value that differs from the sum of the visible rows: the screen shows the server value).
- C7-G5 No `dialog:modal`, no `inert` on the workspace while money-entry panels are open; calculator Insert goes only to the focused editable numeric field.
- C7-G6 State preservation across tab, tool and language switch (inputs, selection, filters, focus).
- C7-G7 WCAG 2.2 AA: labels programmatically associated, error summary receives focus on failed Save, errors linked by `aria-describedby`, focus visible and not obscured by the sticky bar (2.4.11), target size >=24 px (2.5.8), status badges not colour-only, tab keyboard model per shared `Tabs`.
- C7-G8 A8 enumerates all refusal codes (61 plus source-only additions incl. the GRNI read and close codes) against both catalogues; any code without text shows `lwb1.c7.err.fallback` with the code in details.
- C7-G9 Pricing and totals shown exactly as the server returned; no client arithmetic (test: values with 6+ decimals round-trip unchanged).
- C7-G10 Check (dry-run) writes nothing: test asserts no audit row and no state change; label `previewOnly` always visible.

## 8. Evidence Local must attach

Source-level (typecheck, production build, shared component tests incl. AR RTL and EN LTR, `check-qa`), mock browser (screenshots both locales at the three sizes and three tool states, opened and inspected, with side-by-side against the Revision 4 commercial reference), real-backend (only after G-A), native Windows/Tauri (NOT VERIFIED until native evidence exists). Reported separately. NOT VERIFIED today: all implementation, screenshots, geometry, native behaviour, AR editorial review; the check-qa result covers only the scratch catalogue of section 5.

## 9. OWNER QUESTIONS (one consolidated section)

- OQ-C7-1 (registered) D-214 posting activation and registration of the remaining purchase/sales document types: needed before any screen beyond purchase_order can function. Default until answered: fail-closed, screens HELD.
- OQ-C7-2 Which roles hold `company.purchasing.view|update`, `company.purchasing.pricing.update` (privileged, branch scope) and `company.sales.view|update` (Sitting A, D-254). Today nobody does (F10).
- OQ-C7-3 May sales users read lots (privileged `company.stocktracking.view`) or is free-text entry with server refusals enough? Recommendation: free text plus server refusals.
- OQ-C7-4 Sales-return expiry policy is undecided in source (`sales_return_expiry_policy_undecided`): accounting decision.
- OQ-C7-6 Accounting-meaning wording review of revenue/tax trigger and discount-presentation labels.
Routine (design authority, recorded here): Sales fields conform to DS-03's Sales tab (D-1; no deviation remains); label wording EN "Purchase invoice" / AR «فاتورة مشتريات» used for the supplier invoice everywhere; GRNI read authority is a backend request (R-C7-1), not an owner question. D-6 (tracked-line entry) is not decided before OQ-C7-3 is answered.

## 10. Requests (Cloud/backend/lead)

- R-C7-1 GRNI report route, permission and contract with supplier/account display names, plus: the grand total of the filtered set (one base-currency total; the browser never sums), the "open only" parameter, the per-line inconsistency list and the count of excluded foreign-currency lines (read service today exposes only `supplierId`, offset, limit; inconsistencies only through the close verdict), and the texts' codes `grni_read_forbidden`, `grni_query_invalid_paging`, `grni_identity_broken`, `purchase_accounting_pending`.
- R-C7-2 Matching Check/Approve routes (with `refusedLine`, `matches` flag, journal preview with account names).
- R-C7-3 Purchase-return and landed-cost routes.
- R-C7-4 Wire purchase/sales endpoints; add allow-list prefixes and an `ops` source in the api-client; correct stale contract headers (F2).
- R-C7-5 Sales/purchase line tracking contract and lot lookup.
- R-C7-6 Actor display names in document history.
- R-C7-7 Commercial-accounting contract document and api-client methods; add source-only refusal codes to the contract.
- R-C5-5 (existing) scrolling body plus fixed action bar for panels.

## 11. Proposed tracker rows (text only; lead registers)

- C7-W1 Local: WP-C7-1 and WP-C7-2a new files (paths section 6), base `58aeb372d`, releasable after registration. Reconcile row 361 (Q-L11): its scope lists a "sales docs" adapter, but `origin/local/q-l11-ops-adapters` delivered none, so there is no file collision; `pages/Lw13/` is a new folder outside rows 249 and 254 and `pages/Lw16/grni/` is inside row 254 (Local V4); the lead sets the final scope.
- C7-W2b Local: WP-C7-2b saveSequence and refusal map, HELD until the delta review.
- C7-W3 Local: WP-C7-3 catalogue, merge HELD behind WP-C1-1 and the delta review.
- C7-H1 Local: `CommercialDocuments.tsx` edits (RM-7c-7), HELD, needs Cloud brief = this clearance section 4.1.
- C7-M Local: mounts, HELD behind ship gates.
- C7-W7 Local: WP-C7-7 DocumentFlowPage `initial` prop, HELD (existing Lw16 file).

## 12. Labels and revision history

Labels: `track:claude` design, `ui-task`, `api-contract` for R-C7-n.

| Rev | Date | Author | Change |
|---|---|---|---|
| 0.1 | 2026-12-17 | Cloud design (sub-agent) | First draft; independent review (record on `claude/c7-review`, head `ad521908f`, verdict request changes: 1 High, 6 Medium, 8 Low) |
| 2 | 2026-12-17 | Cloud design (sub-agent) | Fixes every finding of the first review; delta review done (record on `claude/c7-delta-review`, head `1d24ba5b0`: 0 Critical, 0 High, 1 Medium N-1, 5 Low N-2..N-6; all 15 first-review findings closed). |
| 3 | 2026-12-17 | Cloud design (sub-agent) | Fixes N-1..N-6, each re-verified against source and DS-02/contract; second delta confirmation pending. |

Finding-by-fix (revision 3, delta review N-1..N-6):

| Finding | Fix (where) |
|---|---|
| N-1 return panel (Medium) | 4.4 rebuilt from contract section 4 and DS-02 section 4: original line, quantity, pool radio (no default), invoice line, credit amount, read-only statutory state; invented "reason" removed (confirmed absent from both sources); new key `ret.quantity`; WP-C7-4 return panel stays HELD by its gates |
| N-2 raw-id sites | 4.1 adds :84, :266, :270, :526 (all four confirmed in `CommercialDocuments.tsx`); keys `unknownBranch`, `unknownItem`, `unknownUnit` added |
| N-3 save order | D-3: step 2 skipped when only prices changed (held header revision used); step 3 also advances the commercial revision; re-read mandatory in every path |
| N-4 GRNI fx banner | D-9 and 4.5: under D-565 any fx line makes the register inconsistent (`GrniRegister.cs:27,48,64-65`); fx code in the banner with its text, banner always with the base-currency note, fx cause text `grni.inconsistentFx` says it is not user-correctable |
| N-5 citations and count | F18 now `:25`, `:27`, `:64-65` (record `:32`); F7 says 58 new keys; key count recomputed 185 (121 UI + 64 err) |
| N-6 WP-C7-1 boundary | Section 6 states `lw/ops/index.ts` and `clientTransport.ts` are not touched (G-D); tests import new modules directly |
| Release status | WP-C7-1, WP-C7-2a, refusal map and `saveSequence` releasable after C7-W1 registration; everything else held |

Finding-by-fix (revision 2):

| Finding | Fix (where) |
|---|---|
| H-1 GRNI base-currency only | Re-verified (`GrniRegister.cs:20-24,44-49`, `MasterGrniReadService.cs:68`): new fact F18; D-9 and 4.5 rewritten: no currency column, filter or per-currency totals; one server-provided footer total (R-C7-1, never client sums); persistent base-currency note plus excluded-line count; own GRNI-context fx text `grni.err.fx_difference_not_supported`, generic fx text made context-neutral; acceptance C7-G11 |
| M-1 GRNI columns and filters | 4.5 conforms to DS-02 section 3 and contract section 1 (line no, open only, supplier; no as-of, no received/valuation/cleared); close codes and read/paging codes get texts; per-line inconsistency list added to R-C7-1 |
| M-2 Sales header | Not provable as conformant (separate revision, permission, save step; DS-03 strip incl. audit): D-1 and 4.3 conform to DS-03's Sales tab; reference field size M; dangling OQ-C7-5 removed; `sal.tab` now used |
| M-3 Matching | D-1 and 4.4: Matching is the DS-02 section 2 tab (supplier invoice, separate mode, several groups); returns and landed-cost non-modal panels flagged as an explicit departure with rationale |
| M-4 Save sequence | D-3 rewritten (revision propagation, re-read, `lines_mismatch`, stale lines, 428 vs 400 vs 412); F18; sales mirror confirmed in `SalesDocumentService.cs:107-118,126,144` (no longer an assumption) |
| M-5 lines_hint | 4.1 family-specific `lwb1.c7.pur.linesHint`, no claim about quote strategy; F12 states the false hint |
| M-6 raw codes and ids | 4.1 lists :165, :180, :196, :420, :431, :438-439, :476, :754, :802, :897; D-4, D-5 updated; new fallback keys |
| L-1 serial keys | F8 and reuse map use `stock.field.serial_not_found` / `serial_not_in_warehouse` |
| L-2 duplicates | Reuse map in section 5 (daily types, stmt.reference, quantity message, GRNI and pricing words, duplicate GRNI/matching keys merged, "Purchase invoice" terminology unified) |
| L-3 gates | G-F added; WP-C7-4 names its contracts and owner answers |
| L-4 permissions | 4.2: price entry needs both permissions |
| L-5 F14, D-12 | F14 corrected (R5/R6 routes exist); F15, D-12 and WP-C7-7 for the `DocumentFlowPage` edit |
| L-6 citations | D-396 for the Document-tab removal (D-400 only for compaction); preset at `PermissionCatalog.cs:546` |
| L-7 D-6 | D-6 conditional on OQ-C7-3; DS-03 picker remains the target |
| L-8 Q-L11 overlap | Section 11 row C7-W1 reconciles row 361 |
| Release split | WP-C7-1 and WP-C7-2a releasable; saveSequence and refusal map (2b), catalogue, bodies, edits and mounts held until the delta review |
