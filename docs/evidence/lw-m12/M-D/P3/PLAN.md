# M-D / P3 plan: support bundle contents data source

`Diagnostics/SupportBundleDataSource.cs` collects `ComponentHealthInput` (injected port) and `SchemaLevelInput` (system and company scopes from the migration journal, read-only transaction, integers only) and feeds the existing `SupportBundleSections.BuildEntries`. Not wired. Tests: unit `SupportBundleDataSourceTests`, PG class `SupportBundleDataSourceDatabaseTests` (expect 5). Admin wiring as `ADMIN-WIRING.patch` (request only).
