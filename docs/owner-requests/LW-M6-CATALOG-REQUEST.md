# CATALOG-REQUEST: report designer permission codes (Cloud-owned `PermissionCatalog.cs`)

Local does not edit `PermissionCatalog.cs`. Constants already exist in `Reporting/Designer/ReportDesignerPermissions.cs`; the catalog must be made to match.

| Code | Resource | Meaning | Scope |
|---|---|---|---|
| `company.reportdesigner.design` | `reportdesigner` | save, new version, unshare, disable own designs | company |
| `company.reportdesigner.run` | `reportdesigner` | list / read visible designs, run, export | company |
| `company.reportdesigner.share` | `reportdesigner` | share an own design with the company | company |

- In NO preset; Company Administrator is not widened (it gets nothing by this request).
- Running additionally requires the base report's own permission (`company.ledgerreports.export`, `company.financialstatements.export`, `company.tax.view`, ...): enforced by the producers, not by the designer.
- Expected pin/translation changes: the catalog pin test (code list and count), the AR/EN permission translations (frontend catalogue), the preset-pin tests (presets unchanged), `docs/api-contracts` permission tables.
- Until the codes exist, `Member(...)`/`CreateRoleAsync` rejects them, so the PostgreSQL designer tests use a test-only `IDesignerAccess`; after the catalog change `AccessDesignerAccess` (already written) is the production implementation and the tests can use real roles.
