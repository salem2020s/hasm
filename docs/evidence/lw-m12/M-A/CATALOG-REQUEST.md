# CATALOG-REQUEST (M-A): register four permissions in `PermissionCatalog.cs` (Cloud-owned)

Codes (constants already in `PrintTemplatePermissions`): `company.printtemplates.design`, `company.printtemplates.publish`, `company.printtemplates.retire`, `company.printtemplates.print`.
Resource scope: company level. In NO preset role. The endpoints stay `501 print_not_enabled` until ALL FOUR are registered (`SessionPrintAccess.Enabled`). Suggested privileged classification: publish and retire (change what documents look like); print is ordinary. Cloud decides.
