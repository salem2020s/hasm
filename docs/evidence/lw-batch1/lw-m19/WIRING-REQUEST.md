# LW-M19 WIRING-REQUEST (Cloud)

| # | item | action |
|---|---|---|
| W-1 | `Hasm.Api/LocalWork/MigrationAnalysisEndpoints.cs` | after OQ-2 and the exact-hash 0049 authorization: `app.MapMigrationAnalysisEndpoints()`; register `ControlConfigurationReader` (needs the production `IAllocatableDocumentTypes`; today `NoAllocatableDocumentTypes`, which makes every mapping line "not receivable-creating" so every receivable line fails closed), `MigrationReferenceDataReader`, an `IMigrationContextProvider` (NONE exists), `MigrationAnalysisRunner(enabled: false)`, and `ImportOptions` |
| W-2 | permission | the boundary is `company.migration.analyze` (final, D-639; the catalogue code exists on the refreshed base). Enforce it in the endpoint when wiring; the doc comment of the endpoint is updated (R-1) |
| W-3 | audit | the analysis audit event of pilot P1 is not written by this route (no audit writer reachable without wiring) |
| W-4 | contract | `docs/api-contracts/lw-migration-analysis.md` |
| W-5 | endpoint matrix | read/permission matrix row: POST analysis, 403 before 400, 409 gate answers |
