# PERMISSION-REQUEST (DATA-04, T-RPT-005): export of the same-currency trial-balance aggregation

PermissionCatalog is a protected file: NOT edited. Request, ONCE, for the lead and the owner:

1. A catalogue code for the aggregation export (proposal: `company.aggregation.export`, COMPANY scope, ordinary or privileged per the owner, in no preset), checked per company exactly like `company.ledgerreports.export`; a company where the caller does not hold it is absent without a trace.
2. A decision on the audit company of a multi-company file (`ReportExportRequest` carries one company id): either one audit event per included company (proposed) or an owner-approved aggregate event.

Delivered and inert: `Reporting/AggregationReportDocuments.Document(view)` (rows, total = sum, partial-scope notice, CSV/XLSX/PDF through the shared exporter once enabled). The route `GET /api/v1/aggregation/trial-balance?format=...` answers `501 aggregation_export_not_enabled` BEFORE any company is read (query parameters `format`, `columns`, `lang` are accepted only to give that answer). When the code is registered and decided, the only remaining wiring is: filter the caller's companies by the new code, build the view, `AggregationReportDocuments.Document`, `ExportGate` admission and the export service.
