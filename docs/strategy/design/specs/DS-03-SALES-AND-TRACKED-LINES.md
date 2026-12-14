# DS-03 Sales documents and tracked-item (lot/serial/expiry) line entry

Delta of PP-1 in [../PAGE-PATTERNS.md](../PAGE-PATTERNS.md), row 8; justified delta reference because the tracked-line disclosure is a new interaction. Local must not copy `apps/web/src/previews/SalesInvoices.tsx` or `visual/` (`ModuleHero`, `ResponsiveTable`): development-only previews, not baseline. Label: CONTRACT-DERIVED (`sales-documents.md`, `docs/PHASE-3.8C-DESIGN.md`, `tracking-reassignment.md`, `expiry-correction.md`), BASELINE-DERIVED (commercial documents editor and stock tracking editors already built), derived, needs fidelity review. Nearest approved analogue: Revision 4 commercial pages (`current/commercial.html`, `evidence/current-*-commercial-after.png`) and the built stock tracking editors; the tracked-line disclosure has none (G1 OPEN there). Task: T-UI-005. Sales types are INERT in production (`404 sales_document_not_found` on GET and `409 sales_type_not_registered` on PUT until activated; `sales-documents.md`): the screen exists in code behind the gated state.

## 1. Reuse and Tab "Sales"
Sales quotation/order/delivery note/invoice/return use the EXISTING commercial documents list and editor (`CommercialDocuments.tsx`: Document, Lines, History; `Pagination`). New: Tab "Sales" and tracked-line entry.

Tab "Sales" (header; `PUT /{id}/header`, `If-Match` header revision, 0 = none)
Fields: reference `M`, customer reference `M`, representative `Combobox` L (`representativeId`, nullable, clear = null). No price, total or cost field exists in this header (server refuses them). Read-only strip: document type, branch, party, currency, status, header audit (created/updated by/at). Save/Cancel stay visible from every tab; 412 = reload banner.

## 2. Tracked-item line entry (inside the Lines tab, line row detail)
For an item flagged lot, serial and/or expiry the line shows a "Tracking" disclosure: quantity must be distributed over existing lots/serials:
- Lot-tracked: rows (lot picker `SearchPicker` over valid lots of the item and source warehouse, quantity `S`); shows lot expiry and state badge (valid / expiring soon / expired) from the server.
- Serial-tracked: serial multi-select (= NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): MultiSelectPicker; fallback = `SearchPicker` adding to a removable `DataTable` list) with count = line quantity shown beside the required count (information only; server verifies).
- Expired stock: expired lots are listed but disabled with the reason; there is no override control (CQ-4/CQ-5; disposal is a privileged separate flow, not here).
- Quantity field uses the F-5 adaptive quantity exception (v1.0 section "Adaptive quantity field exception").
Server decides availability and picks nothing silently (no automatic FEFO unless the server later offers it: not designed here).

## 3. Corrections surfaces (separate small screens, existing patterns)
Tracking reassignment document (quantity-only, zero-net discrepancy correction, `tracking-reassignment.md`) and privileged expiry correction (`expiry-correction.md`, append-only register row) are Draft/Approve documents following the stock-document pattern (list + editor with History tab); privileged actions show a step-up/independent-approval notice per D-096.

## 4. Acceptance (plus DS-00 A1-A11)
Permission `company.sales.view` (none anywhere = 403 page); acceptance: tracked quantity mismatch shown as server refusal with focus on the line; expired lot unselectable; both locales at three sizes with tracking disclosure open and the action bar visible; tracked entry preserved across tab switches.
Traceability: SRS 9.1/9.4 (lots, serials, expiry), 5.x sales; D-256 CQ-4/5/13-16, D-485, D-483.
