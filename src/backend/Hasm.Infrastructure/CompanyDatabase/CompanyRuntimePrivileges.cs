using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using BizAudit = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CoIdentity = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Identity;

namespace Hasm.Infrastructure.CompanyDatabase;

/// <summary>
/// The EXACT privileges a company runtime role holds, as code. Enforcement is by PostgreSQL permissions, not by application checks:
/// <list type="bullet">
/// <item>CONNECT on its own company database only (PUBLIC has none, so no other company database accepts it);</item>
/// <item>USAGE on schema public (no CREATE: it cannot alter the schema);</item>
/// <item>SELECT on the identity binding and the migration journal (read by the schema gate);</item>
/// <item>SELECT and INSERT on the business audit table, nothing else (no UPDATE, DELETE, TRUNCATE, REFERENCES or TRIGGER);</item>
/// <item>no ownership of anything, no role attributes, no memberships.</item>
/// </list>
/// Later phases append their business tables here (with the least privileges their services need) and re-run
/// <c>Hasm.Admin grant-company-runtime</c>; a table that is not listed is not accessible to the runtime.
/// </summary>
public static class CompanyRuntimePrivileges
{
    /// <summary>Table-level privileges, by physical table name.</summary>
    public static IReadOnlyList<(string Table, string[] Privileges)> Tables { get; } =
    [
        (CoIdentity.Table, ["SELECT"]),
        (SystemSchema.MigrationJournalTable, ["SELECT"]),
        (BizAudit.Table, ["SELECT", "INSERT"]),
        (CompanySchema.Profile.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.Settings.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.Currency.Table, ["SELECT"]),
        (CompanySchema.CompanyCurrency.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ConfigRevision.Table, ["SELECT", "INSERT"]),
        // Branches (Phase 3.1B): never DELETE/TRUNCATE (records are permanent; triggers refuse even the owner).
        (CompanySchema.Branch.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.BranchRevision.Table, ["SELECT", "INSERT"]),
        // Warehouses (Phase 3.1C): same rules as branches.
        (CompanySchema.Warehouse.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.WarehouseRevision.Table, ["SELECT", "INSERT"]),
        // Fiscal calendar (Phase 3.1D): same rules; years and periods are never deleted, history is append-only.
        (CompanySchema.FiscalYear.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.FiscalPeriod.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.FiscalHistory.Table, ["SELECT", "INSERT"]),
        (CompanySchema.FiscalReopenRequest.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Chart of Accounts (Phase 3.2A): accounts are never deleted; history is append-only.
        (CompanySchema.Account.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.AccountSettings.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.AccountRevision.Table, ["SELECT", "INSERT"]),
        // General Ledger foundation (Phase 3.2B). Numbering: counters only advance, issued numbers are never deleted, history is append-only.
        (CompanySchema.LedgerHistory.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NumberingRule.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.NumberCounter.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.NumberIssue.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ExchangeRate.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CostCenter.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ApprovalPolicy.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ApprovalDecision.Table, ["SELECT", "INSERT"]),
        // Journal (slice S5). Entries are never deleted; the event log is append-only. DELETE is granted ONLY on the line and allocation tables, whose rows PostgreSQL lets change only while
        // the parent entry is a Draft (a draft edit rewrites its lines); posted, reversed and cancelled entries keep their lines forever.
        (CompanySchema.LedgerSettings.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.JournalEntry.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.JournalLine.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.JournalAllocation.Table, ["SELECT", "INSERT", "DELETE"]),
        (CompanySchema.JournalEvent.Table, ["SELECT", "INSERT"]),
        // General Ledger completion (Phase 3.2C): policies are never deleted; the policy history is append-only.
        (CompanySchema.PolicyHistory.Table, ["SELECT", "INSERT"]),
        (CompanySchema.AccountCostCenterRule.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CostCenterBranchRule.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CostCenterBranchEligibility.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Approval stages and bindings (S2) and year-end processing (S3): append-only except the single settings row.
        (CompanySchema.ApprovalPolicyStage.Table, ["SELECT", "INSERT"]),
        (CompanySchema.DocumentApprovalBinding.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ClosingSettings.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.FiscalYearClosing.Table, ["SELECT", "INSERT"]),
        (CompanySchema.FiscalYearCarryforward.Table, ["SELECT", "INSERT"]),
        // Generic import framework (Phase 3.2D): batches are never deleted; the history is append-only. DELETE is granted ONLY on the staged rows, which PostgreSQL lets change only in the states that allow it (restaging, retention purge of a finished batch).
        (CompanySchema.ImportBatch.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ImportRow.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.ImportEvent.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ImportSettings.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Financial statement classification (Phase 3.3 S3): immutable versions, never updated or deleted.
        (CompanySchema.StatementMappingVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StatementMappingEntry.Table, ["SELECT", "INSERT"]),
        // Inventory master data (Phase 3.4): masters are never deleted (PostgreSQL refuses it); alternate units may be replaced while an item is edited (no stock history exists yet).
        (CompanySchema.InventorySettings.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.Unit.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ItemGroup.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.Item.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ItemUnit.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.ItemBarcode.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Stock movement documents (Phase 3.5): documents are never deleted (PostgreSQL refuses it); lines are rewritten only while the document is a draft; the history is append-only.
        (CompanySchema.StockDocument.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.StockDocumentLine.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.StockDocumentEvent.Table, ["SELECT", "INSERT"]),
        // Inventory costing engine (Phase 3.6): the ledger, consumptions and operations are append-only (an operation can only be marked reversed); positions and layers change only through the engine's own figures. Never deleted.
        (CompanySchema.CostOperation.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CostPosition.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CostEntry.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CostLayer.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CostConsumption.Table, ["SELECT", "INSERT"]),
        // Inventory accounting configuration (Phase 3.7A): immutable versions, never updated or deleted. Stock posting records (Phase 3.7B): append-only.
        (CompanySchema.InventoryAccountingVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.InventoryAccountingGroup.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockPosting.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockPostingLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockPostingEvent.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockPostingReversal.Table, ["SELECT", "INSERT"]),
        // Stocktake (Phase 3.8B-1): sheets are never deleted (PostgreSQL refuses it); lines are rewritten only while the sheet is a draft; the history is append-only.
        (CompanySchema.Stocktake.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.StocktakeLine.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.StocktakeEvent.Table, ["SELECT", "INSERT"]),
        // Stock adjustments (Phase 3.8B-2): the adjustment of an approved stocktake, its lines, its posting record, posting lines and reversal are all append-only.
        (CompanySchema.StockAdjustment.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockAdjustmentLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockAdjustmentPosting.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockAdjustmentPostingLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.StockAdjustmentReversal.Table, ["SELECT", "INSERT"]),
        // Negative-stock exception (Phase 3.8B-3): settings versions, eligibility flags, exception approvals, obligations, settlements and obligation reversals are all append-only.
        (CompanySchema.NegativeStockSetting.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NegativeStockItemFlag.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NegativeExceptionApproval.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NegativeObligation.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NegativeSettlement.Table, ["SELECT", "INSERT"]),
        (CompanySchema.NegativeObligationReversal.Table, ["SELECT", "INSERT"]),
        // Party registry (Phase 3.9A): local parties and the request log (outbox) are never deleted (PostgreSQL refuses it); their state advances by revision-fenced updates.
        (CompanySchema.LocalParty.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.PartyRequest.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Tax engine configuration (Phase 3.10 slice 2b): taxes, classes and rules are never deleted (PostgreSQL refuses it); rate and policy versions are append-only; assignments and rule bases may be replaced.
        (CompanySchema.TaxDefinition.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.TaxRateVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.TaxClass.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.TaxItemClass.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.TaxPartyClass.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),
        (CompanySchema.TaxRule.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.TaxRuleBase.Table, ["SELECT", "INSERT", "DELETE"]),
        (CompanySchema.TaxPolicyVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.SalesRepresentative.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.PartyRole.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.Attachment.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.ImportMappingTemplate.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PricingPolicyVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PriceList.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.PriceEntry.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.DiscountRule.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CustomerGroup.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CustomerGroupMember.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CommercialDocument.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CommercialDocumentLine.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),   // lines are replaceable ONLY while the document is a draft (PostgreSQL trigger); every replacement is audited
        (CompanySchema.CommercialDocumentEvent.Table, ["SELECT", "INSERT"]),
        (CompanySchema.DocumentLink.Table, ["SELECT", "INSERT"]),   // Phase 3.13 S2 (company 0030): links are append-only, so never UPDATE, DELETE or TRUNCATE
        (CompanySchema.DocumentShortClose.Table, ["SELECT", "INSERT"]),   // Phase 3.13 short close (D-201, company 0039): append-only, so never UPDATE, DELETE or TRUNCATE
        (CompanySchema.DocumentPhysicalEvent.Table, ["SELECT", "INSERT"]),       // Phase 3.13 S3b (company 0044): append-only physical events (no service writes them yet), so never UPDATE, DELETE or TRUNCATE
        (CompanySchema.DocumentPhysicalEventLine.Table, ["SELECT", "INSERT"]),   // the quantity lines of an event: append-only as well
        (CompanySchema.CommercialTypeRole.Table, ["SELECT", "INSERT"]),   // Phase 3.13 S3g (company 0045): the physical role of a document type, append-only (the document insert guard records the first role of a type)
        (CompanySchema.CommercialLineSource.Table, ["SELECT", "INSERT", "DELETE"]),   // Phase 3.13 S3g (company 0045): pre-approval relation; DELETE only as the draft-replacement exception (PostgreSQL trigger refuses it once the target is not a draft); never UPDATE or TRUNCATE
        (CompanySchema.PurchaseDocumentHeader.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.15 S1 (company 0046): revision-fenced while the document is a draft, never removed (PostgreSQL refuses DELETE and TRUNCATE); inert: no purchase document type is registered in production
        (CompanySchema.PurchaseDocumentLine.Table, ["SELECT", "INSERT", "DELETE"]),   // Phase 3.15 S1 (company 0046): the price set of a draft is replaced as a whole (DELETE then INSERT, draft only: PostgreSQL trigger); never UPDATE or TRUNCATE
        (CompanySchema.ItemMinStock.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),   // owner decision D-296 P3 (company 0047): per item and warehouse minimum stock level, configuration only; clearing deletes the row (audited); never TRUNCATE (PostgreSQL refuses it for everybody)
        (CompanySchema.CompanyFlowAnchor.Table, ["SELECT", "UPDATE"]),   // G7 (company 0048): immutable, one row per flow; UPDATE is held ONLY because PostgreSQL requires it for SELECT ... FOR SHARE / FOR UPDATE (the lock target); the guard refuses every actual UPDATE, DELETE, INSERT and TRUNCATE for everybody
        (CompanySchema.CommercialTypeFlow.Table, ["SELECT"]),   // G7 (company 0048): written by owner SQL only until a reviewed activation slice grants INSERT; empty today, so no document type is judged
        (CompanySchema.CompanyFlowModePolicyDraft.Table, ["SELECT", "INSERT", "UPDATE"]),   // G7 (company 0048): revision-fenced draft; never DELETE or TRUNCATE (PostgreSQL refuses both)
        (CompanySchema.CompanyFlowModePolicy.Table, ["SELECT", "INSERT"]),   // G7 (company 0048): approved versions, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE)
        (CompanySchema.CommercialAccountingDraft.Table, ["SELECT", "INSERT", "UPDATE"]),   // S4a (company 0049): revision-fenced mapping draft; never DELETE or TRUNCATE (PostgreSQL refuses them)
        (CompanySchema.CommercialAccountingDraftLine.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),   // S4a: the lines of a draft, changed only while it is a draft (PostgreSQL refuses TRUNCATE and any change of a decided draft)
        (CompanySchema.CommercialAccountingVersion.Table, ["SELECT", "INSERT"]),   // S4a: approved versions, append-only
        (CompanySchema.CommercialAccountingVersionLine.Table, ["SELECT", "INSERT"]),   // S4a: their lines, append-only
        (CompanySchema.IssueLineRecord.Table, ["SELECT", "INSERT"]),   // S4d3-5e (company 0051): the per-issued-line record, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); SELECT is also what the deferred completeness check on the physical event line table needs
        (CompanySchema.AccountingEventRecord.Table, ["SELECT", "INSERT"]),   // S4d3-5g (company 0052): the accounting event record header, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); SELECT is also what the late-link guard on the document link table needs, as the invoker
        (CompanySchema.AccountingEventRecordLine.Table, ["SELECT", "INSERT"]),   // S4d3-5g (company 0052): its attribution lines, append-only, written only in the transaction of their header
        (CompanySchema.RevenueRecognitionRecord.Table, ["SELECT", "INSERT"]),   // S4d-6c (company 0053): the revenue recognition / unbilled reconciliation record header, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); SELECT is also what the late-link and cancellation guards read
        (CompanySchema.RevenueRecognitionRecordLine.Table, ["SELECT", "INSERT"]),   // S4d-6c (company 0053): its lines, append-only, written only in the transaction of their header
        (CompanySchema.ItemLot.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S1b (company 0054): the lot register, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); nothing writes it before slice S2
        (CompanySchema.ItemSerial.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S1b (company 0054): the serial register; INSERT, and UPDATE of the state and warehouse columns ONLY (see ColumnUpdates, company 0056); never DELETE or TRUNCATE
        (CompanySchema.TrackingGate.Table, ["SELECT"]),   // Phase 3.8C S2a (company 0056): the per-company activation gate state (default OFF); SELECT ONLY, it changes through a guarded function that no runtime role may execute (PostgreSQL also refuses any other change); listed in the state tables below
        (CompanySchema.ItemTrackingLine.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S2a (company 0056): the lot and serial details of a draft stock document line, append-only per document revision (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); nothing writes it before slice S2c
        (CompanySchema.ItemTrackingEntry.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S2a (company 0056): the tracking ledger, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); the entry guard locks the serial row (FOR UPDATE), which the column-limited UPDATE below allows
        (CompanySchema.ItemTrackingBalance.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S2a (company 0056): the balance per item, warehouse and lot, never negative, never deleted; its quantity changes (column-limited UPDATE below) only together with entries (deferred check at commit)
        (CompanySchema.ItemExpiryCorrection.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S3b (company 0059): the privileged expiry correction register, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); the effective expiry of a lot or serial is the new date of its latest correction
        (CompanySchema.TrackingSettings.Table, ["SELECT", "UPDATE"]),   // Phase 3.8C S3a (company 0060): the singleton "expiring soon" window (seeded, permanent); UPDATE as a counted revision only (the guard refuses INSERT, DELETE, TRUNCATE for every writer); display only
        (CompanySchema.TrackingReassignment.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S4b (company 0061): the tracking reassignment document header; never deleted; only the status and decision columns change (column-limited UPDATE below), as a guarded transition
        (CompanySchema.TrackingReassignmentLine.Table, ["SELECT", "INSERT"]),   // Phase 3.8C S4b (company 0061): its lines, append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE)
        (CompanySchema.StocktakeTrackingCount.Table, ["SELECT", "INSERT", "DELETE"]),   // Phase 3.8C S4a (company 0063): the per-lot and per-serial count rows of a DRAFT stocktake line; a draft save replaces them (DELETE and INSERT, only while the stocktake is a draft: PostgreSQL refuses both afterwards, and every UPDATE and TRUNCATE always); no cost, journal or stock effect
        // Phase R slice R1 (company migration 0031): never DELETE or TRUNCATE (append-only guards in PostgreSQL as well). The rules of a version are written once with it.
        (CompanySchema.RetentionPolicy.Table, ["SELECT", "INSERT", "UPDATE"]),   // draft -> approved -> revoked or superseded
        (CompanySchema.RetentionRule.Table, ["SELECT", "INSERT"]),
        (CompanySchema.LegalHold.Table, ["SELECT", "INSERT", "UPDATE"]),   // placed, then released once
        // Company migration 0033: one identity per approval policy, written only THROUGH the deferred triggers of the policy and stage tables (they run as the writer). Whatever is written, the guard trigger stores
        // the fingerprint PostgreSQL computes; rows are never removed.
        (CompanySchema.ApprovalPolicyIdentity.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Phase 3.14 slice S1 (company migration 0033, provisional): cash and bank accounts are never deleted (PostgreSQL refuses it); their state advances by revision-fenced updates. The migration creates no other table.
        (CompanySchema.CashAccount.Table, ["SELECT", "INSERT", "UPDATE"]),
        // Phase 3.8D (company migration 0036, provisional): plan storage and approval, database layer. Every table is append-only (PostgreSQL refuses UPDATE, DELETE and TRUNCATE); the plan alone takes UPDATE, and its
        // trigger lets only the status transition through. The guards on the cost entry, cost operation and stock posting tables read all of these tables as the invoker, so the ordinary posting path needs SELECT on them.
        // The runtime role holds INSERT only where the plan storage and approval services write (plan, closure, lines, history, approval). It holds SELECT ONLY on the four tables of EXECUTION (execution, its journals, epoch
        // members and epoch lineage): in this checkpoint execution is disabled, and an epoch is the database's only door for back-dated cost history, so the role cannot write one (owner condition "cannot be activated or
        // called", review M1 of PR 48). INSERT on those four tables returns with the reviewed executor slice, as a grant in this catalog (no migration is needed for it).
        (CompanySchema.CompensationPlan.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CompensationPlanPosition.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CompensationPlanLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CompensationPlanEvent.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CompensationPlanApproval.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CompensationPlanExecution.Table, ["SELECT"]),
        (CompanySchema.CompensationPlanExecutionJournal.Table, ["SELECT"]),
        (CompanySchema.EpochMember.Table, ["SELECT"]),
        (CompanySchema.EpochEntryLineage.Table, ["SELECT"]),
        // Phase 3.8D threat T2, slice A1 (company migration 0037): the replay authorization registry. SELECT ONLY: the signer key table is written by the database owner alone, and the two grant tables are inert shells until
        // the insert-time and commit-time verification of slices A2 to A4 exist (a row written before them would escape them), so the runtime role gets no INSERT here. INSERT on the grant tables arrives with A2.
        (CompanySchema.ReplaySignerKey.Table, ["SELECT"]),
        (CompanySchema.ReplayExecutionGrant.Table, ["SELECT"]),
        (CompanySchema.ReplayGrantUse.Table, ["SELECT"]),
        // Phase 3.14 slice S2a (company migration 0040): cash vouchers WITHOUT posting (D-214). The voucher advances by revision-fenced updates and is never deleted; its line sets and its history are APPEND-ONLY
        // (PostgreSQL refuses UPDATE, DELETE and TRUNCATE on them, and the role does not hold them either: an edit of a draft writes a new line set, it never replaces one).
        (CompanySchema.CashVoucher.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CashVoucherLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CashVoucherEvent.Table, ["SELECT", "INSERT"]),
        // Phase 3.14 slice S3a (company migration 0041): cash transfers WITHOUT posting (D-214). The transfer advances by revision-fenced updates and is never deleted; its history is APPEND-ONLY.
        (CompanySchema.CashTransfer.Table, ["SELECT", "INSERT", "UPDATE"]),
        (CompanySchema.CashTransferEvent.Table, ["SELECT", "INSERT"]),
        // Phase 3.14 slice S2b (company migration 0064): cash voucher approval, INERT behind the D-214 gate. The review table is READ-ONLY for the runtime role (the two independent reviews are recorded on the owner connection by the offline administrative
        // command; PostgreSQL refuses UPDATE, DELETE and TRUNCATE for every writer); the approval and void rows are append-only (INSERT only, the guards refuse every other statement) and the approval insert is refused while the gate is closed.
        (CompanySchema.CashPostingReview.Table, ["SELECT"]),
        (CompanySchema.CashVoucherApproval.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CashVoucherVoid.Table, ["SELECT", "INSERT"]),
        // Phase 3.14 slice S3b (company migration 0065): cash transfer approval, INERT behind the same D-214 gate (the review table is the one of migration 0064, read-only for the runtime role); approval and void rows are append-only.
        (CompanySchema.CashTransferApproval.Table, ["SELECT", "INSERT"]),
        (CompanySchema.CashTransferVoid.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PurchaseAccountingDraft.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.15 S4a (company 0066): revision-fenced purchase mapping draft; never DELETE or TRUNCATE (PostgreSQL refuses both)
        (CompanySchema.PurchaseAccountingDraftTax.Table, ["SELECT", "INSERT", "UPDATE", "DELETE"]),   // S4a: the tax declaration rows of a draft, changed only while it is a draft (PostgreSQL guard)
        (CompanySchema.PurchaseAccountingVersion.Table, ["SELECT", "INSERT"]),   // S4a: approved versions, append-only
        (CompanySchema.PurchaseAccountingVersionTax.Table, ["SELECT", "INSERT"]),   // S4a: their tax declaration rows, append-only
        (CompanySchema.ReceiptValuation.Table, ["SELECT", "INSERT"]),   // Phase 3.15 S5 (company 0067, owner-authorized 2026-12-11): the append-only receipt valuation record; PostgreSQL refuses UPDATE, DELETE and TRUNCATE
        (CompanySchema.SalesDocumentHeader.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.16 S1 (company 0068 owner-authorized 2026-12-11): revision-fenced while the document is a draft, never removed (PostgreSQL refuses DELETE and TRUNCATE); inert: no sales document type is registered in production
        (CompanySchema.AllocationRecord.Table, ["SELECT", "INSERT"]),   // Phase 3.17 R3 (company 0070, owner-authorized 2026-12-11): append-only allocation records (request, approval, un-allocation); PostgreSQL refuses UPDATE, DELETE and TRUNCATE; inert: nothing writes it in production
        (CompanySchema.Cheque.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.19 (company 0071, owner-authorized 2026-12-11): the cheque register; UPDATE only of the state (PostgreSQL guard: one revision, rule function, same-transaction transition record); never DELETE or TRUNCATE
        (CompanySchema.ChequeTransition.Table, ["SELECT", "INSERT"]),   // Phase 3.19: the append-only transition log (PostgreSQL refuses UPDATE, DELETE and TRUNCATE)
        (CompanySchema.ChequePolicyVersion.Table, ["SELECT", "INSERT"]),   // Phase 3.19: per-company cheque policy versions, append-only; empty means disabled (fail closed)
        (CompanySchema.AttachmentQuotaLimit.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.12 remainder (company migration 0072, authorized at the exact hash by owner directive A-1 of 2026-12-13; no production activation): stored quota limit requests; a pending row is decided once by UPDATE and PostgreSQL enforces the independent approval; never DELETE or TRUNCATE
        (CompanySchema.AttachmentScan.Table, ["SELECT", "INSERT", "UPDATE"]),   // Phase 3.12 remainder: per-attachment scan state and the two-person quarantine release; revision-fenced, transitions enforced by PostgreSQL, never DELETE or TRUNCATE; inert
        (CompanySchema.AttachmentScanEvent.Table, ["SELECT", "INSERT"]),   // Phase 3.12 remainder: append-only transition history written by a trigger of the scan row (requester, reason and time of every release request survive a rejection or re-scan); never UPDATE, DELETE or TRUNCATE
        // B6 drafts (company 0073 to 0075; 0074 authorized at rev5 by owner A-2 of 2026-12-13; inert, no production activation): the recurring run ledger, bank reconciliation and print templates. Never DELETE or TRUNCATE (PostgreSQL refuses both); the only UPDATE rights are the column-level ones below.
        (CompanySchema.RecurringRun.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankStatementImport.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankStatementLine.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankLineReview.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankReconciliationSession.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankMatch.Table, ["SELECT", "INSERT"]),
        (CompanySchema.BankMatchFlag.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PrintTemplate.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PrintTemplateVersion.Table, ["SELECT", "INSERT"]),
        (CompanySchema.PrintTemplateSeal.Table, ["SELECT", "INSERT"]),
        (CompanySchema.SupplierInvoiceClearing.Table, ["SELECT", "INSERT"]),   // Phase 3.15 S6 (company 0076, exact SQL to be authorized by the owner): the append-only supplier invoice clearing register; PostgreSQL refuses UPDATE, DELETE and TRUNCATE; inert until the wiring slice writes rows
        // Company 0077 (report designer persistence (T-RPT-006); versions insert-only; never DELETE or TRUNCATE).
        (CompanySchema.ReportDesign.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ReportDesignVersion.Table, ["SELECT", "INSERT"]),
        // Company 0078 (stock reservations and the Q-R7 resolution record (D-662): SELECT is required BEFORE any code that reads the reservation table is deployed (the costing posting guard reads it in every outflow: without it every outflow raises 42501); request, approval and selected-set tables are insert-only; never DELETE or TRUNCATE).
        (CompanySchema.StockReservation.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ReservationResolutionRequest.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ReservationResolution.Table, ["SELECT", "INSERT"]),
        (CompanySchema.ReservationResolutionItem.Table, ["SELECT", "INSERT"]),
        // Company 0079 (recurring templates and the skip record (T-PRT-002); never DELETE or TRUNCATE).
        (CompanySchema.RecurringTemplate.Table, ["SELECT", "INSERT"]),
        (CompanySchema.RecurringRunSkip.Table, ["SELECT", "INSERT"]),
        // Company 0081 (FX rate sources, sourced rates and monetary classification (T-FX-001); the rate kind table is SELECT ONLY (reference vocabulary, a later kind arrives by migration); classification is insert-only; never DELETE or TRUNCATE).
        (CompanySchema.FxRateSource.Table, ["SELECT", "INSERT"]),
        (CompanySchema.FxRateKind.Table, ["SELECT"]),
        (CompanySchema.FxSourcedRate.Table, ["SELECT", "INSERT"]),
        (CompanySchema.FxAccountClassification.Table, ["SELECT", "INSERT"]),
        // Phase 3.27 M4b (company 0083): migration stage persistence. PostgreSQL guards enforce the state machine twin, the append-only log and the apply gate (apply and accept are refused until a later authorized migration); inert: nothing writes these tables in production.
        (CompanySchema.MigrationStage.Table, ["SELECT", "INSERT"]),   // UPDATE only through ColumnUpdates below (the 0073 to 0075 convention); never DELETE or TRUNCATE
        (CompanySchema.MigrationStageEvent.Table, ["SELECT", "INSERT"]),   // append-only transition log (PostgreSQL refuses UPDATE, DELETE and TRUNCATE)
        (CompanySchema.MigrationDutyProfileRequest.Table, ["SELECT", "INSERT"]),   // decided once; UPDATE only of the decision columns (ColumnUpdates below)
        (CompanySchema.MigrationDutyProfileVersion.Table, ["SELECT", "INSERT"]),   // append-only duty profile versions
        // Phase 3.27 M8 (company 0084): migration evidence retention. Append-only evidence items (references to encrypted attachments) and the append-only legal hold flag events; no purge path; inert until the wiring slice.
        (CompanySchema.MigrationEvidenceItem.Table, ["SELECT", "INSERT"]),   // append-only; PostgreSQL refuses UPDATE, DELETE and TRUNCATE
        (CompanySchema.MigrationEvidenceHold.Table, ["SELECT", "INSERT"]),   // append-only place/release events of the legal hold flag
        // Phase 3.19 forward fix B (company 0085): cheque re-presentation setting (versioned, empty means disabled), cycle transition log and stop mark. INERT: nothing writes these tables in production until the legal validation (RP-04) and the posting slice.
        (CompanySchema.ChequeRepresentSetting.Table, ["SELECT"]),   // READ ONLY for the runtime role (review L-3): nothing writes a setting today; the INSERT grant (and the Q-CASH-007 maker-checker around it) belongs to the service slice that enables re-presentation; PostgreSQL also refuses UPDATE, DELETE and TRUNCATE
        (CompanySchema.ChequeCycleTransition.Table, ["SELECT", "INSERT"]),   // append-only transitions from the first re-presentation on; PostgreSQL refuses UPDATE, DELETE and TRUNCATE
        (CompanySchema.ChequeStopMark.Table, ["SELECT", "INSERT"]),   // append-only stop annotation of an outgoing cancellation
    ];

    /// <summary>
    /// Column-level UPDATE privileges, by physical table name and the EXACT columns (physical names) that may change; the role holds no table-level UPDATE on these tables and no UPDATE on any other column of them
    /// (<see cref="FindViolationsAsync(NpgsqlConnection, string, CancellationToken)"/> reports <c>column_update_too_wide</c> otherwise). Phase 3.8C slice S2a (company 0056): the state and warehouse of a serial number
    /// (the register of migration 0054 granted none) and the quantity of a tracking balance; PostgreSQL additionally lets them change only together with a tracking entry.
    /// </summary>
    public static IReadOnlyList<(string Table, string[] Columns)> ColumnUpdates { get; } =
    [
        (CompanySchema.ItemSerial.Table, [CompanySchema.ItemSerial.State, CompanySchema.ItemSerial.WarehouseId]),
        (CompanySchema.ItemTrackingBalance.Table, [CompanySchema.ItemTrackingBalance.Quantity, CompanySchema.ItemTrackingBalance.UpdatedAtUtc]),
        // Phase 3.8C S4b (company 0061): the transition columns of a tracking reassignment; NOT its identity, warehouse, date, creator or creation time (the guard refuses those too)
        (CompanySchema.TrackingReassignment.Table, [CompanySchema.TrackingReassignment.Status, CompanySchema.TrackingReassignment.Reference, CompanySchema.TrackingReassignment.Reason, CompanySchema.TrackingReassignment.Number, CompanySchema.TrackingReassignment.FiscalYearId,
            CompanySchema.TrackingReassignment.Revision, CompanySchema.TrackingReassignment.LastEditedBy, CompanySchema.TrackingReassignment.LastEditedAtUtc, CompanySchema.TrackingReassignment.SubmittedBy, CompanySchema.TrackingReassignment.SubmittedAtUtc,
            CompanySchema.TrackingReassignment.DecidedBy, CompanySchema.TrackingReassignment.DecidedAtUtc, CompanySchema.TrackingReassignment.DecisionNote, CompanySchema.TrackingReassignment.CancelledBy, CompanySchema.TrackingReassignment.CancelledAtUtc, CompanySchema.TrackingReassignment.CancelReason]),
        // B6 drafts (company 0073 to 0075): the transition columns of a run (not its identity), the close columns of a session, the void columns of a match, the mutable columns of a print template (not its code, type or paper size)
        (CompanySchema.RecurringRun.Table, [CompanySchema.RecurringRun.Status, CompanySchema.RecurringRun.DocumentType, CompanySchema.RecurringRun.DocumentId, CompanySchema.RecurringRun.FailureReason, CompanySchema.RecurringRun.Attempt, CompanySchema.RecurringRun.ClaimedBy, CompanySchema.RecurringRun.ClaimedAtUtc, CompanySchema.RecurringRun.CompletedAtUtc, CompanySchema.RecurringRun.Revision]),
        (CompanySchema.BankReconciliationSession.Table, [CompanySchema.BankReconciliationSession.Status, CompanySchema.BankReconciliationSession.ClosedBy, CompanySchema.BankReconciliationSession.ClosedAtUtc, CompanySchema.BankReconciliationSession.ReviewedBy, CompanySchema.BankReconciliationSession.ReviewedAtUtc, CompanySchema.BankReconciliationSession.Revision]),
        (CompanySchema.BankMatch.Table, [CompanySchema.BankMatch.VoidedBy, CompanySchema.BankMatch.VoidedAtUtc]),
        (CompanySchema.BankMatchFlag.Table, [CompanySchema.BankMatchFlag.Status, CompanySchema.BankMatchFlag.ReviewedBy, CompanySchema.BankMatchFlag.ReviewedAtUtc, CompanySchema.BankMatchFlag.ReviewNote]),
        (CompanySchema.PrintTemplate.Table, [CompanySchema.PrintTemplate.NameAr, CompanySchema.PrintTemplate.NameEn, CompanySchema.PrintTemplate.IsActive, CompanySchema.PrintTemplate.Revision, CompanySchema.PrintTemplate.UpdatedAtUtc]),
        // Company 0077: the mutable columns of a report design header (not its owner, base definition or creation time)
        (CompanySchema.ReportDesign.Table, [CompanySchema.ReportDesign.NameAr, CompanySchema.ReportDesign.NameEn, CompanySchema.ReportDesign.Visibility, CompanySchema.ReportDesign.IsDisabled, CompanySchema.ReportDesign.CurrentVersion, CompanySchema.ReportDesign.Revision, CompanySchema.ReportDesign.UpdatedAtUtc]),
        // Company 0078: the release columns of a reservation (not its identity, quantity, expiry or idempotency columns; PostgreSQL guards the transitions)
        (CompanySchema.StockReservation.Table, [CompanySchema.StockReservation.Status, CompanySchema.StockReservation.ReleasedBy, CompanySchema.StockReservation.ReleasedAtUtc, CompanySchema.StockReservation.ReleaseKind, CompanySchema.StockReservation.ReleaseReason, CompanySchema.StockReservation.ResolutionRef, CompanySchema.StockReservation.Revision]),
        // Company 0079: the mutable columns of a recurring template (the rule, time zone and document type are immutable; PostgreSQL guards pause consistency and revision); the skip record is insert-only
        (CompanySchema.RecurringTemplate.Table, [CompanySchema.RecurringTemplate.EndDate, CompanySchema.RecurringTemplate.PayloadReference, CompanySchema.RecurringTemplate.IsPaused, CompanySchema.RecurringTemplate.PausedAtUtc, CompanySchema.RecurringTemplate.PausedBy, CompanySchema.RecurringTemplate.Revision, CompanySchema.RecurringTemplate.UpdatedBy, CompanySchema.RecurringTemplate.UpdatedAtUtc]),
        // Company 0081: the mutable columns of a rate source (not its code or creation stamps)
        (CompanySchema.FxRateSource.Table, [CompanySchema.FxRateSource.NameAr, CompanySchema.FxRateSource.NameEn, CompanySchema.FxRateSource.Description, CompanySchema.FxRateSource.IsActive, CompanySchema.FxRateSource.Revision, CompanySchema.FxRateSource.UpdatedAtUtc]),
        // Company 0081: the decision columns of a sourced rate: needed for the proposed-to-confirmed/rejected and confirmed-to-superseded transitions only; PostgreSQL refuses any later change of decided_by, decided_at and the decision note (review M-3) and any change of the content columns
        (CompanySchema.FxSourcedRate.Table, [CompanySchema.FxSourcedRate.Status, CompanySchema.FxSourcedRate.DecidedBy, CompanySchema.FxSourcedRate.DecidedAtUtc, CompanySchema.FxSourcedRate.DecisionNote, CompanySchema.FxSourcedRate.SupersededBy, CompanySchema.FxSourcedRate.ExchangeRateId, CompanySchema.FxSourcedRate.Revision]),
        // Company 0083: the transition columns of a migration stage (NOT Id, Kind, Profile, PreparedBy, CreatedAtUtc, and NOT the apply/accept columns AppliedBy, AcceptedBy, ApplyEvidenceDigest, BackupVerified, RecoveryRehearsed,
        // CutoverPeriodOpenAtApply, PostApplyReconciliationPassed: they are granted by the later activation migration; the guard refuses them anyway) and the decision columns of a duty profile request
        (CompanySchema.MigrationStage.Table, [CompanySchema.MigrationStage.State, CompanySchema.MigrationStage.Revision, CompanySchema.MigrationStage.CutoverDate, CompanySchema.MigrationStage.TimezoneId, CompanySchema.MigrationStage.PlanHash,
            CompanySchema.MigrationStage.EvidenceDigest, CompanySchema.MigrationStage.ApprovedBy, CompanySchema.MigrationStage.UpdatedAtUtc]),
        (CompanySchema.MigrationDutyProfileRequest.Table, [CompanySchema.MigrationDutyProfileRequest.Status, CompanySchema.MigrationDutyProfileRequest.DecidedBy, CompanySchema.MigrationDutyProfileRequest.DecidedAtUtc,
            CompanySchema.MigrationDutyProfileRequest.DecisionNote, CompanySchema.MigrationDutyProfileRequest.EligibleUsersAtDecision]),
    ];

    /// <summary>Privileges that must never reach a runtime role on the audit table or on the schema-state tables.</summary>
    internal static readonly string[] ForbiddenOnAudit = ["UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER"];
    internal static readonly string[] ForbiddenOnBranch = ["DELETE", "TRUNCATE", "REFERENCES", "TRIGGER"];
    internal static readonly string[] ForbiddenOnDraftTables = ["TRUNCATE", "REFERENCES", "TRIGGER"];
    internal static readonly string[] ForbiddenOnState = ["INSERT", "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER"];

    private static string Q(string identifier) => new NpgsqlCommandBuilder().QuoteIdentifier(identifier);

    /// <summary>Statements run on the maintenance database by the database owner: connect rights for this one database only.</summary>
    public static IReadOnlyList<string> DatabaseStatements(string physicalDatabaseName, string roleName) =>
    [
        $"REVOKE ALL ON DATABASE {Q(physicalDatabaseName)} FROM PUBLIC",
        $"REVOKE ALL ON DATABASE {Q(physicalDatabaseName)} FROM {Q(roleName)}",
        $"GRANT CONNECT ON DATABASE {Q(physicalDatabaseName)} TO {Q(roleName)}",
    ];

    /// <summary>
    /// Statements run inside the company database by the object owner. They first strip everything the role (and PUBLIC) holds and then
    /// grant the catalog, so re-running converges on exactly the catalog whatever earlier builds granted.
    /// </summary>
    public static IReadOnlyList<string> SchemaStatements(string roleName)
    {
        var role = Q(roleName);
        var list = new List<string>
        {
            "REVOKE ALL ON SCHEMA public FROM PUBLIC",
            $"REVOKE ALL ON SCHEMA public FROM {role}",
            "REVOKE ALL ON ALL TABLES IN SCHEMA public FROM PUBLIC",
            $"REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {role}",
            "REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM PUBLIC",
            $"REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM {role}",
            $"GRANT USAGE ON SCHEMA public TO {role}",
        };
        foreach (var (table, privileges) in Tables)
            list.Add($"GRANT {string.Join(", ", privileges)} ON TABLE {Q(table)} TO {role}");
        foreach (var (table, columns) in ColumnUpdates)
            list.Add($"GRANT UPDATE ({string.Join(", ", columns.Select(Q))}) ON TABLE {Q(table)} TO {role}");
        return list;
    }

    private const string ViolationSql = """
        SELECT code FROM (
          SELECT 'role_attributes' AS code FROM pg_roles WHERE rolname = @r::name AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)
          UNION ALL SELECT 'role_membership' FROM pg_auth_members m JOIN pg_roles r ON r.oid = m.member WHERE r.rolname = @r::name
          UNION ALL SELECT 'owns_database' FROM pg_database d JOIN pg_roles r ON r.oid = d.datdba WHERE d.datname = current_database() AND r.rolname = @r::name
          UNION ALL SELECT 'database_create_or_temp' WHERE has_database_privilege(@r::name, current_database(), 'CREATE') OR has_database_privilege(@r::name, current_database(), 'TEMPORARY')
          UNION ALL SELECT 'schema_create' WHERE has_schema_privilege(@r::name, 'public', 'CREATE')
          UNION ALL SELECT 'owns_objects' FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner WHERE r.rolname = @r::name AND c.relnamespace = 'public'::regnamespace
          UNION ALL SELECT 'audit_modifiable' WHERE to_regclass(@audit) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@audit), p))
          UNION ALL SELECT 'history_modifiable' WHERE to_regclass(@history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@history), p))
          UNION ALL SELECT 'branch_history_modifiable' WHERE to_regclass(@branch_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@branch_history), p))
          UNION ALL SELECT 'branch_modifiable' WHERE to_regclass(@branch) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_branch::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@branch), p))
          UNION ALL SELECT 'warehouse_history_modifiable' WHERE to_regclass(@warehouse_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@warehouse_history), p))
          UNION ALL SELECT 'warehouse_modifiable' WHERE to_regclass(@warehouse) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_branch::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@warehouse), p))
          UNION ALL SELECT 'fiscal_history_modifiable' WHERE to_regclass(@fiscal_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@fiscal_history), p))
          UNION ALL SELECT 'fiscal_modifiable' FROM unnest(@fiscal_tables::text[]) t WHERE to_regclass(t) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_branch::text[]) p WHERE has_table_privilege(@r::name, to_regclass(t), p))
          UNION ALL SELECT 'account_history_modifiable' WHERE to_regclass(@account_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@account_history), p))
          UNION ALL SELECT 'account_modifiable' FROM unnest(@account_tables::text[]) t WHERE to_regclass(t) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_branch::text[]) p WHERE has_table_privilege(@r::name, to_regclass(t), p))
          UNION ALL SELECT 'ledger_history_modifiable' WHERE to_regclass(@ledger_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@ledger_history), p))
          UNION ALL SELECT 'policy_history_modifiable' WHERE to_regclass(@policy_history) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@policy_history), p))
          UNION ALL SELECT 'ledger_modifiable' FROM unnest(@ledger_tables::text[]) t WHERE to_regclass(t) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_branch::text[]) p WHERE has_table_privilege(@r::name, to_regclass(t), p))
          UNION ALL SELECT 'journal_event_modifiable' WHERE to_regclass(@journal_event) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_audit::text[]) p WHERE has_table_privilege(@r::name, to_regclass(@journal_event), p))
          UNION ALL SELECT 'journal_draft_modifiable' FROM unnest(@journal_draft_tables::text[]) t WHERE to_regclass(t) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_draft::text[]) p WHERE has_table_privilege(@r::name, to_regclass(t), p))
          UNION ALL SELECT 'state_modifiable' FROM unnest(@state_tables::text[]) t
              WHERE to_regclass(t) IS NOT NULL AND EXISTS (SELECT 1 FROM unnest(@forbidden_state::text[]) p WHERE has_table_privilege(@r::name, to_regclass(t), p))
          UNION ALL SELECT 'update_not_in_catalog' FROM unnest(@noupd_tables::text[]) t
              WHERE to_regclass(t) IS NOT NULL AND has_any_column_privilege(@r::name, to_regclass(t), 'UPDATE')
          UNION ALL SELECT 'column_update_too_wide' FROM unnest(@cu_tables::text[], @cu_columns::text[]) AS x(tbl, cols)
              JOIN pg_attribute a ON a.attrelid = to_regclass(x.tbl) AND a.attnum > 0 AND NOT a.attisdropped
              WHERE has_column_privilege(@r::name, a.attrelid, a.attnum, 'UPDATE') AND NOT (a.attname = ANY (string_to_array(x.cols, ',')))
        ) v
        """;

    /// <summary>
    /// Reports every way <paramref name="roleName"/> holds more than the catalog allows in the connected company database
    /// (codes only; empty = least privilege). Run by the grant command with the owner account, and by the API gate with the runtime role itself.
    /// </summary>
    public static Task<IReadOnlyList<string>> FindViolationsAsync(NpgsqlConnection conn, string roleName, CancellationToken ct = default)
        => FindViolationsCoreAsync(conn, roleName, ct, null);
    internal static Task<IReadOnlyList<string>> FindViolationsAsync(NpgsqlConnection conn, string roleName, Action reserveCommand, CancellationToken ct)
        => FindViolationsCoreAsync(conn, roleName, ct, reserveCommand);
    private static async Task<IReadOnlyList<string>> FindViolationsCoreAsync(NpgsqlConnection conn, string roleName, CancellationToken ct, Action? reserveCommand)
    {
        reserveCommand?.Invoke();
        await using var cmd = new NpgsqlCommand(ViolationSql, conn);
        cmd.Parameters.AddWithValue("r", roleName);
        cmd.Parameters.AddWithValue("audit", BizAudit.Table);
        cmd.Parameters.AddWithValue("forbidden_audit", ForbiddenOnAudit);
        cmd.Parameters.AddWithValue("history", CompanySchema.ConfigRevision.Table);
        cmd.Parameters.AddWithValue("branch", CompanySchema.Branch.Table);
        cmd.Parameters.AddWithValue("branch_history", CompanySchema.BranchRevision.Table);
        cmd.Parameters.AddWithValue("forbidden_branch", ForbiddenOnBranch);
        cmd.Parameters.AddWithValue("warehouse", CompanySchema.Warehouse.Table);
        cmd.Parameters.AddWithValue("warehouse_history", CompanySchema.WarehouseRevision.Table);
        cmd.Parameters.AddWithValue("fiscal_history", CompanySchema.FiscalHistory.Table);
        cmd.Parameters.AddWithValue("account_history", CompanySchema.AccountRevision.Table);
        cmd.Parameters.AddWithValue("ledger_history", CompanySchema.LedgerHistory.Table);
        cmd.Parameters.AddWithValue("policy_history", CompanySchema.PolicyHistory.Table);
        cmd.Parameters.AddWithValue("ledger_tables", new[] { CompanySchema.NumberingRule.Table, CompanySchema.NumberCounter.Table, CompanySchema.NumberIssue.Table, CompanySchema.ExchangeRate.Table, CompanySchema.CostCenter.Table, CompanySchema.ApprovalPolicy.Table, CompanySchema.ApprovalDecision.Table, CompanySchema.LedgerSettings.Table, CompanySchema.JournalEntry.Table, CompanySchema.AccountCostCenterRule.Table, CompanySchema.CostCenterBranchRule.Table, CompanySchema.CostCenterBranchEligibility.Table, CompanySchema.ApprovalPolicyStage.Table, CompanySchema.DocumentApprovalBinding.Table, CompanySchema.ClosingSettings.Table, CompanySchema.FiscalYearClosing.Table, CompanySchema.FiscalYearCarryforward.Table });
        cmd.Parameters.AddWithValue("journal_event", CompanySchema.JournalEvent.Table);
        cmd.Parameters.AddWithValue("journal_draft_tables", new[] { CompanySchema.JournalLine.Table, CompanySchema.JournalAllocation.Table });
        cmd.Parameters.AddWithValue("forbidden_draft", ForbiddenOnDraftTables);
        cmd.Parameters.AddWithValue("account_tables", new[] { CompanySchema.Account.Table, CompanySchema.AccountSettings.Table });
        cmd.Parameters.AddWithValue("fiscal_tables", new[] { CompanySchema.FiscalYear.Table, CompanySchema.FiscalPeriod.Table, CompanySchema.FiscalReopenRequest.Table });
        cmd.Parameters.AddWithValue("state_tables", new[] { CoIdentity.Table, SystemSchema.MigrationJournalTable, CompanySchema.Currency.Table, CompanySchema.TrackingGate.Table });
        // a table the catalog lists WITHOUT UPDATE (and without a column-limited UPDATE) must not hold any UPDATE, table-level or on a single column (has_table_privilege ignores column grants)
        cmd.Parameters.AddWithValue("noupd_tables", Tables.Where(t => !t.Privileges.Contains("UPDATE") && !ColumnUpdates.Any(c => c.Table == t.Table)).Select(t => t.Table).ToArray());
        cmd.Parameters.AddWithValue("cu_tables", ColumnUpdates.Select(c => c.Table).ToArray());
        cmd.Parameters.AddWithValue("cu_columns", ColumnUpdates.Select(c => string.Join(",", c.Columns)).ToArray());
        cmd.Parameters.AddWithValue("forbidden_state", ForbiddenOnState);
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) codes.Add(r.GetString(0));
        return [.. codes];
    }

    /// <summary>True when the role holds every privilege of the catalog on every table that exists (what the API needs to work at all).</summary>
    public static Task<bool> HasRequiredAccessAsync(NpgsqlConnection conn, string roleName, CancellationToken ct = default)
        => HasRequiredAccessCoreAsync(conn, roleName, ct, null);
    internal static Task<bool> HasRequiredAccessAsync(NpgsqlConnection conn, string roleName, Action reserveCommand, CancellationToken ct)
        => HasRequiredAccessCoreAsync(conn, roleName, ct, reserveCommand);
    private static async Task<bool> HasRequiredAccessCoreAsync(NpgsqlConnection conn, string roleName, CancellationToken ct, Action? reserveCommand)
    {
        // ONE set-based command whatever the number of tables (it used to be one command per table, which charged the shared command budget of every bounded read about a hundred commands on each cold schema check):
        // every (table, privilege) pair of the catalog must exist and be held. A table the database does not have yet (a migration this backend knows but the database lacks) is reported by the schema gate, not here.
        var tables = new List<string>();
        var privileges = new List<string>();
        foreach (var (table, held) in Tables)
            foreach (var privilege in held) { tables.Add(table); privileges.Add(privilege); }
        reserveCommand?.Invoke();
        await using var cmd = new NpgsqlCommand(
            "SELECT NOT EXISTS (SELECT 1 FROM unnest(@t::text[], @p::text[]) AS x(tbl, priv) WHERE to_regclass(x.tbl) IS NULL OR NOT has_table_privilege(@r::name, to_regclass(x.tbl), x.priv))" +
            " AND NOT EXISTS (SELECT 1 FROM unnest(@cu_t::text[], @cu_c::text[]) AS y(tbl, cols) CROSS JOIN LATERAL unnest(string_to_array(y.cols, ',')) AS c(col) WHERE to_regclass(y.tbl) IS NULL OR NOT has_column_privilege(@r::name, to_regclass(y.tbl), c.col, 'UPDATE'))", conn);
        cmd.Parameters.AddWithValue("cu_t", ColumnUpdates.Select(c => c.Table).ToArray());
        cmd.Parameters.AddWithValue("cu_c", ColumnUpdates.Select(c => string.Join(",", c.Columns)).ToArray());
        cmd.Parameters.AddWithValue("r", roleName);
        cmd.Parameters.AddWithValue("t", tables.ToArray());
        cmd.Parameters.AddWithValue("p", privileges.ToArray());
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
