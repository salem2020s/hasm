# PERMISSION NOTES

No new permission code was introduced. Existing codes used:

- M-A `company.reconciliation.view` (company scope)
- M-B `company.imports.upload` (company scope) - D-048 DEFAULT: the proposed `company.migration.*` codes are not in the catalog until M4. The routes read no company data (static templates). Cloud may swap to `company.migration.*` later.
- M-C `company.ledgerreports.view` (branch scoped; a partial grant yields `partialScope: true` and `netsToZero: null`)
- M-D `company.purchasing.view`, `company.purchasing.update`, `company.purchasing.pricing.update` (branch scoped; prices need update AND pricing.update)
- M-E `company.purchasemappings.view`, `.configure`, `.approve` (company scope)
- M-F `company.sales.view`, `company.sales.update` (branch scoped)

No preset role holds the M-D, M-E, M-F codes (tests grant them by direct role-permission rows).
