namespace Hasm.Database.IntegrationTests;

/// <summary>The four tables of company migration 0049 (Phase 3.13 S4a) and, since S4d3-5e, the table of company migration 0051 and, since S4d3-5g, the two tables of company migration 0052 and, since S4d-6c, the two tables of company migration 0053 (the runtime-privilege catalog lists it, so the placeholder list of the old-data migration tests carries it too; migration 0050 adds no table). Like <see cref="FlowModeTestTables"/>: the old-data migration tests create them as empty placeholders while the old schema is under test and drop them just before the migrator applies 0049.</summary>
internal static class CommercialAccountingTestTables
{
    internal static string[] All => [.. Pre0072, .. Since0072];

    private static string[] Pre0072 { get; } =
    [
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraft.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraftLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial.Table,   // Phase 3.8C S1b (migration 0054)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance.Table,   // Phase 3.8C S2a (migration 0056)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemExpiryCorrection.Table,   // Phase 3.8C S3b (migration 0059)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingSettings.Table,   // Phase 3.8C S3a (migration 0060)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignment.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignmentLine.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.StocktakeTrackingCount.Table,   // Phase 3.8C S4b (migration 0061), S4a (migration 0063)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingQuantityOnlyAck.Table,   // Phase 3.8C OQ-3 (migration 0062, D-488)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid.Table,   // Phase 3.14 S2b (migration 0064, D-522)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferApproval.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid.Table,   // Phase 3.14 S3b (migration 0065)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraft.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraftTax.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersion.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersionTax.Table,   // Phase 3.15 S4a (migration 0066)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation.Table,   // Phase 3.15 S5 (migration 0067, owner-authorized 2026-12-11)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader.Table,   // Phase 3.16 S1 (migration 0068, owner-authorized 2026-12-11)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord.Table,   // Phase 3.17 R3 (migration 0070)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequePolicyVersion.Table,   // Phase 3.19 (migration 0071)
    ];

    /// <summary>The tables of company migrations 0072 to 0075 (attachment scan and quota, recurring run ledger, bank reconciliation, print templates): the runtime-access check requires them, so a drill below 0072 creates them as empty placeholders.</summary>
    internal static string[] Since0072 { get; } =
    [
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentQuotaLimit.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScanEvent.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankLineReview.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatchFlag.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplate.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing.Table,   // Phase 3.15 S6 (migration 0076)
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign.Table,   // company 0077
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion.Table,   // company 0077
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation.Table,   // company 0078
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionRequest.Table,   // company 0078
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolution.Table,   // company 0078
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionItem.Table,   // company 0078
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate.Table,   // company 0079
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunSkip.Table,   // company 0079
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateSource.Table,   // company 0081
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateKind.Table,   // company 0081
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate.Table,   // company 0081
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxAccountClassification.Table,   // company 0081
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStage.Table,   // company 0083
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStageEvent.Table,   // company 0083
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileRequest.Table,   // company 0083
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationDutyProfileVersion.Table,   // company 0083
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceItem.Table,   // company 0084
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceHold.Table,   // company 0084
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeRepresentSetting.Table,   // company 0085
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeCycleTransition.Table,   // company 0085
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeStopMark.Table,   // company 0085
    ];
}
