# LW-M17 WIRING-REQUEST (Cloud)

| # | item | action |
|---|---|---|
| W-1 | `Hasm.Api/LocalWork/OpenItemsExportEndpoints.cs` | call `app.MapOpenItemsExportEndpoints()` next to `MapReceivablesStatementEndpoints` (Program.cs / OperationalReportEndpoints.cs:36); register `OpenItemsExportService` (scoped, needs `AccessService`, `OpenItemReader`, `IReceivableDocumentTypes`) |
| W-2 | contract | route `GET /api/v1/company/receivables/open-items/export`, params `kind` (required), `asOf` (only today UTC is accepted, else 400 on `asOf`; M-1), `partyId`, `branchId`, `format` (required), `columns`, `lang`; reportId `receivables-open-items` or `payables-open-items`; file `<kind>-open-items-<asOf>.<ext>`; refusals as the ageing export; the file lists complete open items (open amount > 0) per party and currency, one Total row per currency |
| W-4 | `Inbox/NotificationSettings/NegativeStockObligationAlertSource.cs` | register `NegativeStockManagementObligationReader` as `INegativeObligationReader` and the source as `IInboxAlertSource` (key `negative_stock_obligation`, link `/inventory/negative-stock`); add the key to `notification-center.md`; AR/EN labels for the alert are UI work |
| W-3 | endpoint matrix | add the route to the read-permission matrix (`company.receivables.view`, 403 before 400) |
