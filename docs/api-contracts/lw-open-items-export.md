# Contract: receivables and payables open-items export (LW-M17 M-B, T-AR-004)

Status: IMPLEMENTED as functions only (`OpenItemsReportDocuments`, `OpenItemsExportService`, endpoint class `Hasm.Api/LocalWork/OpenItemsExportEndpoints.cs`). NOT WIRED, NOT OPERATIONAL (Cloud wires it, see `docs/evidence/lw-batch1/lw-m17/WIRING-REQUEST.md`).

## GET /api/v1/company/receivables/open-items/export
Read-only, non-posting, `Cache-Control: no-store`, company only from the session.
Order of checks: 401 -> 409 `company_not_selected` -> `company.receivables.view` held anywhere (403 `forbidden`, BEFORE any parameter) -> unknown or malformed parameter (400 `invalid_request` with `fields`; missing `format` is 400 `format_required`) -> the service authorizes again (branch scoped view; a hidden branch is never listed or totalled) -> export admission (429 `export_busy|export_rate_limited`, 409 `export_too_large`, 400 `unsupported_format|invalid_columns`, one audit record per file: the shared export service).
Parameters: `kind` (`receivable`|`payable`, required), `asOf` (`yyyy-MM-dd`, default today UTC; shown in the header only, open amounts are the current ones), `partyId`, `branchId`, `format` (`csv`|`xlsx`|`pdf`, required), `columns`, `lang` (`ar`|`en`).
File `<kind>-open-items-<asOf>.<ext>`; `reportId` `receivables-open-items` / `payables-open-items`. Columns: `partyId`, `number`, `docType`, `documentDate`, `dueDate`, `currency`, `amount`, `allocated`, `openAmount`, `documentId` (not default). Rows: one Detail per open item (open amount above zero) ordered by party, currency, due date (none last), number, id; then one Total row per currency (currencies are never added). An item that breaks an open-item rule fails the export closed with 409 `invariant_violation`.
No new permission or error code. Production registers no receivable or payable document types, so the file is empty until the 3.15/3.16 registrations exist.
