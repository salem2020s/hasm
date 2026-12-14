# LW-M14 PERMISSION-NOTES

No new permission code is used. Existing codes per route and the D-048 defaults:

- M-A / M-B reports: reads use the commercial document view with branch scoping plus the sales view per branch (sales types) and the purchasing view per branch (purchase types), applied in the SQL before paging and totals. **D-048 default:** no export permission code exists, so csv/xlsx/pdf export requires exactly the same view permissions as the read. Proposed replacement: a dedicated export code (see CLOUD-REQUESTS.md).
- M-C / M-D print: `company.printtemplates.print` plus the family's own view permission (loaded as the user through the management service); labels of master data only with the matching master-data view permission and scope (`PermissionAwarePrintLabelResolver`). Standard-template routes: `company.printtemplates.design`.
- M-E: `company.reconciliation.view` (company scope, enforced by the engine).
- M-F: `company.receivables.view`, branch scoped on the target document.
- M-G: JSON read `company.stocktracking.view` (company scope). **D-048 default:** exports additionally require `company.stockbalance.export` per warehouse, intersected with the requested warehouses; `partialScope` when anything was excluded; empty intersection = 403.
- M-H: `company.numbering.view` (company scope). Export uses the same code (D-048 default).
- M-I: the rules of `CommercialDocumentManagementService.GetAsync` for the root; other nodes masked when not viewable.

All of these are TEMPORARY fail-closed boundaries, not permanent authorizations of the new functions. Proposed new codes: see CLOUD-REQUESTS.md.
