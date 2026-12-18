using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

public class ProfileValidationTests
{
    private static ProfileInput Input(string? nameAr = "شركة", string? nameEn = null, string? country = "SA", string? tax = null, string? reg = null,
        string? phone = null, string? email = null, string? website = null) =>
        new(nameAr, nameEn, null, reg, tax, country, null, null, null, null, null, phone, email, website);

    private static (bool Ok, ProfileData Data, List<FieldError> Errors) Run(ProfileInput i)
    {
        var ok = ConfigurationValidation.TryNormalizeProfile(i, out var data, out var errors);
        return (ok, data, errors);
    }

    [Fact]
    public void At_least_one_name_is_required_but_either_alone_is_enough()
    {
        Assert.Contains(Run(Input(nameAr: null, nameEn: null)).Errors, e => e.Code == "name_required");
        Assert.Contains(Run(Input(nameAr: "  ", nameEn: "")).Errors, e => e.Code == "name_required");
        Assert.True(Run(Input(nameAr: "شركة", nameEn: null)).Ok);
        Assert.True(Run(Input(nameAr: null, nameEn: "Acme")).Ok);
    }

    [Fact]
    public void The_country_is_required_has_no_default_and_must_be_a_real_ISO_code()
    {
        Assert.Contains(Run(Input(country: null)).Errors, e => e is { Field: "countryCode", Code: "required" });
        Assert.Contains(Run(Input(country: "  ")).Errors, e => e.Field == "countryCode");
        Assert.Contains(Run(Input(country: "XX")).Errors, e => e.Code == "unknown_country");
        Assert.Contains(Run(Input(country: "SAU")).Errors, e => e.Code == "unknown_country");
        Assert.Equal("DE", Run(Input(country: " de ")).Data.CountryCode);
        Assert.All(new[] { "SA", "AE", "EG", "US", "DE", "JP", "BR", "ZA" }, c => Assert.True(ConfigurationValidation.IsCountry(c)));
    }

    [Theory]
    [InlineData("DE 123.456.789")]
    [InlineData("HRB 12345 B (München)")]
    [InlineData("1234567890/001")]
    [InlineData("CNPJ 12.345.678/0001-95")]
    [InlineData("سجل ٣٤٥٦")]
    [InlineData("GB-123 4567 89 ÄÖÜ_x#y")]
    public void International_identifiers_are_not_restricted_by_character_rules(string id)
    {
        var r = Run(Input(tax: id, reg: id));
        Assert.True(r.Ok, string.Join(",", r.Errors.Select(e => e.Field + ":" + e.Code)));
        Assert.Equal(id.Normalize(System.Text.NormalizationForm.FormC), r.Data.TaxRegistrationNo);
    }

    [Fact]
    public void Control_characters_and_over_long_values_are_rejected()
    {
        Assert.Contains(Run(Input(tax: "abc\ndef")).Errors, e => e is { Field: "taxRegistrationNo", Code: "invalid_characters" });
        Assert.Contains(Run(Input(reg: new string('x', 65))).Errors, e => e.Code == "too_long");
        Assert.Contains(Run(Input(nameAr: new string('ش', 201))).Errors, e => e is { Field: "nameAr", Code: "too_long" });
        Assert.Contains(Run(Input(nameEn: "a\u0000b")).Errors, e => e.Code == "invalid_characters");
    }

    [Theory]
    [InlineData("not-an-email", false)]
    [InlineData("a@b", false)]
    [InlineData("a b@c.com", false)]
    [InlineData("info@example.com", true)]
    public void Email_syntax(string email, bool ok) => Assert.Equal(ok, Run(Input(email: email)).Ok);

    [Theory]
    [InlineData("+966 11 234 5678", true)]
    [InlineData("(020) 7946-0958", true)]
    [InlineData("12", false)]
    [InlineData("call me", false)]
    public void Phone_shape(string phone, bool ok) => Assert.Equal(ok, Run(Input(phone: phone)).Ok);

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://example.com/path", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("example.com", false)]
    [InlineData("https://user:pw@example.com", false)]
    public void Website_must_be_an_absolute_http_or_https_url_without_credentials(string url, bool ok) => Assert.Equal(ok, Run(Input(website: url)).Ok);

    [Fact]
    public void Values_are_trimmed_normalised_and_blank_becomes_null()
    {
        var r = Run(new ProfileInput("  شركة  ", "  ", "  ", " ", "\t", "sa", "  ", null, " City ", null, null, null, null, null));
        Assert.True(r.Ok);
        Assert.Equal("شركة", r.Data.NameAr);
        Assert.Null(r.Data.NameEn);
        Assert.Null(r.Data.LegalName);
        Assert.Null(r.Data.CommercialRegistrationNo);
        Assert.Equal("City", r.Data.City);
        Assert.Equal("é", Run(Input(nameAr: "é")).Data.NameAr);                 // NFC
        Assert.False(ConfigurationValidation.TryNormalizeProfile(null, out _, out _));
    }
}

public class SettingsValidationTests
{
    [Fact]
    public void Documented_defaults_apply_to_missing_values_and_the_time_zone_is_never_defaulted()
    {
        Assert.True(ConfigurationValidation.TryNormalizeSettings(new SettingsInput(null, null, null, null), out var d, out _));
        Assert.Equal(new SettingsData("ar", "yyyy-MM-dd", "latin", null), d);
        Assert.Equal(SettingsData.Defaults, d);
        Assert.Null(SettingsData.Defaults.TimeZone);
    }

    [Fact]
    public void Only_supported_values_are_accepted()
    {
        Assert.True(ConfigurationValidation.TryNormalizeSettings(new SettingsInput("en", "dd/MM/yyyy", "arabic-indic", "UTC"), out var d, out _));
        Assert.Equal("en", d.DefaultLanguage);
        Assert.False(ConfigurationValidation.TryNormalizeSettings(new SettingsInput("fr", null, null, null), out _, out var e1));
        Assert.Contains(e1, e => e.Field == "defaultLanguage");
        Assert.False(ConfigurationValidation.TryNormalizeSettings(new SettingsInput(null, "yy-m-d", null, null), out _, out _));
        Assert.False(ConfigurationValidation.TryNormalizeSettings(new SettingsInput(null, null, "roman", null), out _, out _));
        Assert.False(ConfigurationValidation.TryNormalizeSettings(null, out _, out _));
    }

    [Theory]
    [InlineData("UTC", true)]
    [InlineData("Europe/Paris", true)]
    [InlineData("Asia/Riyadh", true)]
    [InlineData("Mars/Phobos", false)]
    [InlineData("../etc/passwd", false)]
    [InlineData("UTC; DROP", false)]
    public void Time_zones_must_be_known_IANA_ids(string id, bool ok) => Assert.Equal(ok, ConfigurationValidation.IsKnownTimeZone(id));

    [Fact]
    public void No_financial_rounding_or_precision_setting_exists_in_this_phase()
    {
        var names = typeof(SettingsData).GetProperties().Select(p => p.Name).Concat(typeof(SettingsInput).GetProperties().Select(p => p.Name));
        Assert.DoesNotContain(names, n => n.Contains("Decimal", StringComparison.OrdinalIgnoreCase) || n.Contains("Round", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Precision", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_company_name_falls_back_to_the_other_language()
    {
        Assert.Equal("الأمل", CompanyNames.Display("الأمل", "Amal", "ar"));
        Assert.Equal("Amal", CompanyNames.Display("الأمل", "Amal", "en"));
        Assert.Equal("الأمل", CompanyNames.Display("الأمل", null, "en"));
        Assert.Equal("Amal", CompanyNames.Display(null, "Amal", "ar"));
        Assert.Equal("Amal", CompanyNames.Display(" ", "Amal", "ar"));
        Assert.Null(CompanyNames.Display(null, null, "en"));
    }
}

public class EntitlementAndLockContractTests
{
    [Fact]
    public void Trial_allows_only_one_enabled_currency_and_lists_every_approved_restriction()
    {
        var p = TrialEntitlementPolicy.Instance;
        Assert.Equal("trial", p.Edition);
        Assert.Equal(1, p.MaxEnabledCurrencies);
        var byKey = p.Restrictions.ToDictionary(r => r.Key);
        Assert.Equal(1, byKey["companies"].Limit);
        Assert.Equal(2, byKey["users"].Limit);
        Assert.Equal(1, byKey["branches"].Limit);
        Assert.Equal(1, byKey["warehouses"].Limit);
        Assert.Equal(100, byKey["posted_business_transactions"].Limit);
        Assert.Equal(Enforcement.Enforced, byKey["multi_currency"].Enforcement);
    }

    [Fact]
    public void Restrictions_that_are_not_yet_enforced_are_declared_so_and_never_silently_allowed()
    {
        var notEnforced = TrialEntitlementPolicy.Instance.Restrictions.Where(r => r.Enforcement == Enforcement.NotEnforced).Select(r => r.Key).Order().ToArray();
        Assert.Equal(["companies", "posted_business_transactions", "users"], notEnforced);   // branches (3.1B) and warehouses (3.1C) are enforced
        Assert.All(TrialEntitlementPolicy.Instance.Restrictions.Where(r => r.Enforcement == Enforcement.NotEnforced), r => Assert.False(string.IsNullOrWhiteSpace(r.Note)));
    }

    [Fact]
    public void There_is_no_allow_all_policy_in_the_production_assembly()
    {
        var policies = typeof(IEntitlementPolicy).Assembly.GetTypes().Where(t => typeof(IEntitlementPolicy).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false }).ToList();
        Assert.Equal([typeof(TrialEntitlementPolicy)], policies);
    }

    [Fact]
    public async Task Every_required_financial_domain_starts_unimplemented_and_a_registered_probe_replaces_only_its_own_domain()
    {
        var guard = new FinancialHistoryGuard();
        Assert.Equal(FinancialHistoryGuard.RequiredDomains.Order(), guard.UnimplementedDomains);
        var info = await guard.EvaluateAsync(Guid.NewGuid(), null!, null!, default);
        Assert.False(info.Locked);
        Assert.False(info.ChecksImplemented);                                                    // "unlocked" is never presented as "safe"

        var real = new FinancialHistoryGuard([new StubProbe("general_ledger", implemented: true, history: true)]);
        Assert.DoesNotContain("general_ledger", real.UnimplementedDomains);
        Assert.Contains("inventory_valuation", real.UnimplementedDomains);
        Assert.True((await real.EvaluateAsync(Guid.NewGuid(), null!, null!, default)).Locked);
    }

    [Fact]
    public void An_unknown_probe_domain_cannot_hide_a_required_one()
    {
        var guard = new FinancialHistoryGuard([new StubProbe("something_else", true, false)]);
        Assert.Equal(FinancialHistoryGuard.RequiredDomains.Order(), guard.UnimplementedDomains);
    }

    private sealed class StubProbe(string domain, bool implemented, bool history) : IFinancialHistoryProbe
    {
        public string Domain => domain;
        public bool Implemented => implemented;
        public Task<bool> HasHistoryAsync(Guid companyId, Npgsql.NpgsqlConnection c, Npgsql.NpgsqlTransaction t, CancellationToken ct) => Task.FromResult(history);
    }
}

public class ConfigurationSchemaContractTests
{
    private static readonly string[] ApprovedTables =
    [
        // Phase 3.8D step 4 (migration 0036, provisional): compensation plans, their closure, lines, history, approval and execution, and the epoch membership and lineage of the costing ledger (append-only; a plan exists only for an approved stock document, and nothing executes one yet)
        CompanySchema.CompensationPlan.Table, CompanySchema.CompensationPlanPosition.Table, CompanySchema.CompensationPlanLine.Table, CompanySchema.CompensationPlanEvent.Table, CompanySchema.CompensationPlanApproval.Table,
        CompanySchema.CompensationPlanExecution.Table, CompanySchema.CompensationPlanExecutionJournal.Table, CompanySchema.EpochMember.Table, CompanySchema.EpochEntryLineage.Table,
        CompanySchema.RetentionPolicy.Table, CompanySchema.RetentionRule.Table, CompanySchema.LegalHold.Table,   // Phase R slice R1 (migration 0031): retention policy versions, their rules and legal holds for removed attachments (nothing is deleted)
        CompanySchema.ApprovalPolicyIdentity.Table,   // Phase 3.13 (migration 0033): one fingerprint per approval policy, kept true by triggers (duplicate active policies are refused)
        CompanySchema.Identity.Table, CompanySchema.BusinessAudit.Table, CompanySchema.Profile.Table, CompanySchema.Settings.Table,
        CompanySchema.Currency.Table, CompanySchema.CompanyCurrency.Table, CompanySchema.ConfigRevision.Table,
        CompanySchema.Branch.Table, CompanySchema.BranchRevision.Table,   // Phase 3.1B (migration 0004)
        CompanySchema.Warehouse.Table, CompanySchema.WarehouseRevision.Table,   // Phase 3.1C (migration 0005)
        CompanySchema.FiscalYear.Table, CompanySchema.FiscalPeriod.Table, CompanySchema.FiscalHistory.Table, CompanySchema.FiscalReopenRequest.Table,   // Phase 3.1D (migration 0006): calendar structure and reopen requests, no financial data
        CompanySchema.Account.Table, CompanySchema.AccountSettings.Table, CompanySchema.AccountRevision.Table,   // Phase 3.2A (migration 0007): the chart of accounts is master data, not financial history
        CompanySchema.LedgerHistory.Table, CompanySchema.NumberingRule.Table, CompanySchema.NumberCounter.Table, CompanySchema.NumberIssue.Table, CompanySchema.ExchangeRate.Table, CompanySchema.CostCenter.Table, CompanySchema.ApprovalPolicy.Table, CompanySchema.ApprovalDecision.Table,
        CompanySchema.LedgerSettings.Table, CompanySchema.JournalEntry.Table, CompanySchema.JournalLine.Table, CompanySchema.JournalAllocation.Table, CompanySchema.JournalEvent.Table,   // Phase 3.2B S1-S5 (migration 0008): numbering, exchange rates, cost centers, approvals and the journal; no journal or balance exists yet
        CompanySchema.PolicyHistory.Table, CompanySchema.AccountCostCenterRule.Table, CompanySchema.CostCenterBranchRule.Table, CompanySchema.CostCenterBranchEligibility.Table,   // Phase 3.2C S1 (migration 0009): cost-center accounting policies (configuration, not financial history)
        CompanySchema.ApprovalPolicyStage.Table, CompanySchema.DocumentApprovalBinding.Table,   // Phase 3.2C S2: ordered approval stages and the plan snapshot of a submitted document
        CompanySchema.ClosingSettings.Table, CompanySchema.FiscalYearClosing.Table, CompanySchema.FiscalYearCarryforward.Table,   // Phase 3.2C S3: year-end closing and opening balances (all link to posted journal entries)
        CompanySchema.ImportBatch.Table, CompanySchema.ImportRow.Table, CompanySchema.ImportEvent.Table, CompanySchema.ImportSettings.Table,   // Phase 3.2D (migration 0010): import STAGING only (never business or financial data; an adapter applies through its own domain services and probes)
        CompanySchema.StockDocument.Table, CompanySchema.StockDocumentLine.Table, CompanySchema.StockDocumentEvent.Table,   // Phase 3.5 (migration 0013): stock movement DOCUMENTS up to approval (no quantity, movement ledger, cost or accounting table)
        CompanySchema.LocalParty.Table, CompanySchema.PartyRequest.Table,   // Phase 3.9A (migration 0021): company-local party records and the request log of the party registry (no balance, account or financial record)
        CompanySchema.TaxDefinition.Table, CompanySchema.TaxRateVersion.Table, CompanySchema.TaxClass.Table, CompanySchema.TaxItemClass.Table, CompanySchema.TaxPartyClass.Table, CompanySchema.TaxRule.Table, CompanySchema.TaxRuleBase.Table, CompanySchema.TaxPolicyVersion.Table, CompanySchema.SalesRepresentative.Table, CompanySchema.PartyRole.Table, CompanySchema.Attachment.Table, CompanySchema.ImportMappingTemplate.Table, CompanySchema.PricingPolicyVersion.Table, CompanySchema.PriceList.Table, CompanySchema.PriceEntry.Table, CompanySchema.DiscountRule.Table, CompanySchema.CustomerGroup.Table, CompanySchema.CustomerGroupMember.Table, CompanySchema.CommercialDocument.Table, CompanySchema.CommercialDocumentLine.Table, CompanySchema.CommercialDocumentEvent.Table, CompanySchema.DocumentLink.Table,   // (3.13 S2 migration 0030: DocumentLink) Phase 3.10 slice 2b (migration 0022): tax engine CONFIGURATION (taxes, dated rates, classes, rules, rounding policy); no document, amount or journal
        CompanySchema.Stocktake.Table, CompanySchema.StocktakeLine.Table, CompanySchema.StocktakeEvent.Table,   // Phase 3.8B-1 (migration 0018): stocktake sheets (count, book snapshot, variance); no movement, cost or accounting record
        CompanySchema.StockAdjustment.Table, CompanySchema.StockAdjustmentLine.Table, CompanySchema.StockAdjustmentPosting.Table, CompanySchema.StockAdjustmentPostingLine.Table, CompanySchema.StockAdjustmentReversal.Table,   // Phase 3.8B-2 (migration 0019): the adjustment of an approved stocktake, its posting and reversal (append-only; stock and value move only through the costing engine)
        CompanySchema.NegativeStockSetting.Table, CompanySchema.NegativeStockItemFlag.Table, CompanySchema.NegativeExceptionApproval.Table, CompanySchema.NegativeObligation.Table, CompanySchema.NegativeSettlement.Table, CompanySchema.NegativeObligationReversal.Table,   // Phase 3.8B-3 (migration 0020): the negative-stock exception (append-only; the cost position never goes negative)
        CompanySchema.InventoryAccountingVersion.Table, CompanySchema.InventoryAccountingGroup.Table, CompanySchema.StockPosting.Table, CompanySchema.StockPostingLine.Table, CompanySchema.StockPostingEvent.Table, CompanySchema.StockPostingReversal.Table,   // Phase 3.7A (migration 0015): the versioned inventory-accounting configuration (immutable)
        CompanySchema.CostOperation.Table, CompanySchema.CostPosition.Table, CompanySchema.CostEntry.Table, CompanySchema.CostLayer.Table, CompanySchema.CostConsumption.Table,   // Phase 3.6 (migration 0014): the COSTING ENGINE's own ledger, layers and positions (written only by the engine inside a caller's transaction; no document, screen or job writes them yet)
        CompanySchema.InventorySettings.Table, CompanySchema.Unit.Table, CompanySchema.ItemGroup.Table, CompanySchema.Item.Table, CompanySchema.ItemUnit.Table, CompanySchema.ItemBarcode.Table,   // Phase 3.4 (migration 0012): inventory MASTER DATA only (no stock, quantity, cost or accounting table)
        CompanySchema.StatementMappingVersion.Table, CompanySchema.StatementMappingEntry.Table,   // Phase 3.3 S3 (migration 0011): the versioned classification of accounts into financial-statement sections (presentation metadata, no financial data)
        CompanySchema.ReplaySignerKey.Table, CompanySchema.ReplayExecutionGrant.Table, CompanySchema.ReplayGrantUse.Table,   // Phase 3.8D threat T2 slice A1 (migration 0037): the replay signer key registry (public keys only) and the empty grant shells; no balance, no ledger table, no financial record
        CompanySchema.CashAccount.Table,   // Phase 3.14 S1 (migration 0033, provisional number): the cash and bank account master; configuration only, no balance, no ledger table
        // Phase 3.14 S2a (migration 0040): cash vouchers WITHOUT posting (D-214): a draft, a submitted draft or a cancelled one, its append-only line sets and history. No journal entry, number, balance or ledger table; a voucher is
        // not financial history (nothing is approved or posted), and PostgreSQL refuses to write or submit one whose currency is not the base currency. The slice that enables posting does so through the journal, whose probe locks.
        CompanySchema.CashVoucher.Table, CompanySchema.CashVoucherLine.Table, CompanySchema.CashVoucherEvent.Table,
        // Phase 3.14 S3a (migration 0041): cash transfers WITHOUT posting (D-214), same reading as the vouchers: a draft, a submitted draft or a cancelled one and its append-only history; no journal, number, balance or ledger table.
        CompanySchema.CashTransfer.Table, CompanySchema.CashTransferEvent.Table,
        CompanySchema.DocumentShortClose.Table,   // Phase 3.13 short close (D-201, migration 0039): an append-only record of a quantity that will not be fulfilled or invoiced; quantities only, no amount, no currency, no stock or ledger effect (like DocumentLink)
        CompanySchema.DocumentPhysicalEvent.Table, CompanySchema.DocumentPhysicalEventLine.Table,   // Phase 3.13 S3b (migration 0044): append-only physical events of commercial documents, quantities only: the ids of the stock document and of the costing operation are references, no cost, price or amount is stored here; no service writes them yet
        CompanySchema.CommercialTypeRole.Table, CompanySchema.CommercialLineSource.Table,   // Phase 3.13 S3g (migration 0045): the physical role of a document type (append-only) and the pre-approval line sources (draft-only); quantities and ids only, no amount, no stock or ledger effect
        CompanySchema.CompanyFlowAnchor.Table, CompanySchema.CommercialTypeFlow.Table, CompanySchema.CompanyFlowModePolicyDraft.Table, CompanySchema.CompanyFlowModePolicy.Table,   // Phase 3.13 G7 (migration 0048): the company mode policy per business flow: execution modes, flags, texts and ids only, no amount, currency, balance or ledger effect
        CompanySchema.CommercialAccountingDraft.Table, CompanySchema.CommercialAccountingDraftLine.Table, CompanySchema.CommercialAccountingVersion.Table, CompanySchema.CommercialAccountingVersionLine.Table,   // Phase 3.13 S4a (migration 0049): the commercial accounting mapping and recognition policies: trigger values, account ids and document types only, no amount, balance or ledger effect (nothing posts)
        CompanySchema.IssueLineRecord.Table,   // Phase 3.13 S4d3-5e (migration 0051): the per-issued-line record of the commercial issue: ids, the cost holder, two flags and the issued cost COPIED from the stock posting line of the same issue; a row exists only together with its stock posting and journal (both covered by the existing inventory and ledger probes), so it adds no history of its own
        CompanySchema.AccountingEventRecord.Table, CompanySchema.AccountingEventRecordLine.Table,   // Phase 3.13 S4d3-5g (migration 0052): the accounting event record of the cost of goods sold reclassification and its attribution lines: ids, attempt numbers, quantities and amounts COPIED from the issue records and the reclassification journal of the same event; a row exists only together with its journal (covered by the existing ledger probe), so it adds no history of its own
        CompanySchema.RevenueRecognitionRecord.Table, CompanySchema.RevenueRecognitionRecordLine.Table,   // Phase 3.13 S4d-6c (migration 0053): the revenue recognition / unbilled reconciliation record: amounts and quantities COPIED from the planner result and the journal of the same event; an outcome 1 row exists only together with its journal (covered by the existing ledger probe) and an outcome 2 row has no journal and only zero amounts, so the table adds no financial history of its own
        CompanySchema.ItemLot.Table, CompanySchema.ItemSerial.Table,   // Phase 3.8C S1b (migration 0054): the lot and serial registers, empty and unwritten until slice S2
        CompanySchema.TrackingGate.Table, CompanySchema.ItemTrackingLine.Table, CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingBalance.Table,   // Phase 3.8C S2a (migration 0056): the activation gate state (one row, OFF), the tracking details of draft stock document lines, the append-only tracking ledger and the lot balances: ids, codes and quantities only, no cost, price or ledger effect; unwritten until slice S2c
        CompanySchema.ItemExpiryCorrection.Table,   // Phase 3.8C S3b (migration 0059): the append-only privileged expiry correction register (dates, a reason and the user; no amount, no balance, no financial history)
        CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table,   // Phase 3.8C S4b (migration 0061, D-485): the quantity-only tracking reassignment document and its lines (no amount, no cost, no journal, no financial history)
        CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table,   // Phase 3.14 S2b (migration 0064, D-522): the two independent reviews that open the D-214 gate (read-only for the runtime role), the append-only approval of a voucher (approver, revision, official number, entry link) and its void row; INERT while the gate is closed; the voucher ledger effect is the journal entry (the journal probe covers the base-currency lock), these rows are its link and carry no amount of their own beyond the copied voucher total
        CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table,   // Phase 3.14 S3b (migration 0065): the append-only approval of a cash transfer (approver, revision, official number, entry link, amount copied from the transfer) and its void row; INERT while the D-214 gate is closed; the ledger effect is the journal entry (the journal probe covers the base-currency lock)
        CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table,   // Phase 3.15 S4a (migration 0066): the purchase accounting mapping: account ids, tax ids and recoverability codes only, no amount, balance or ledger effect (nothing posts)
        CompanySchema.ReceiptValuation.Table,   // Phase 3.15 S5 (migration 0067, owner-authorized 2026-12-11): the receipt valuation record: amounts COPIED from the stock posting line of the same receipt plus the sealed derivation inputs; a row exists only together with its stock posting (covered by the existing stock and journal probes)
        CompanySchema.AllocationRecord.Table,   // Phase 3.17 R3 (migration 0070, owner-authorized SQL bytes): append-only allocation records (inert; nothing writes it in production, no posting)
        CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table,   // Phase 3.19 (migration 0071, owner-authorized SQL bytes 2026-12-11): the cheque register, its append-only transition log and the per-company policy versions (inert; no posting, no cash or ledger effect)
        CompanySchema.SalesDocumentHeader.Table,   // Phase 3.16 S1 (migration 0068, owner-authorized 2026-12-11): reference texts and a representative id of a sales document; no amount, price, balance or ledger effect
        CompanySchema.AttachmentQuotaLimit.Table, CompanySchema.AttachmentScan.Table, CompanySchema.AttachmentScanEvent.Table,   // Phase 3.12 remainder (company 0072, authorized at the exact hash by owner A-1 of 2026-12-13): stored quota limit versions and the per-attachment scan state; no amount, balance, journal or financial history
        CompanySchema.RecurringRun.Table,   // B6 draft (migration 0073, owner-authorized SQL bytes): the recurring run ledger (run identity, status and document link; no amount, no ledger effect of its own: the generated document is posted through the existing services)
        CompanySchema.BankStatementImport.Table, CompanySchema.BankStatementLine.Table, CompanySchema.BankLineReview.Table, CompanySchema.BankReconciliationSession.Table, CompanySchema.BankMatch.Table, CompanySchema.BankMatchFlag.Table,   // B6 draft (migration 0074, owner-authorized SQL bytes): bank statement import, lines (copied statement amounts, evidence only), reviews, reconciliation sessions, matches and flags; reconciliation never posts or changes a ledger balance
        CompanySchema.PrintTemplate.Table, CompanySchema.PrintTemplateVersion.Table, CompanySchema.PrintTemplateSeal.Table,   // B6 draft (migration 0075, owner-authorized SQL bytes): print templates, their versions and seals (presentation only, no amount, no ledger effect)
        CompanySchema.SupplierInvoiceClearing.Table,   // Phase 3.15 S6 (migration 0076, exact SQL to be authorized by the owner): the append-only supplier invoice clearing register: quantities and base amounts COPIED from the sealed invoice line and the receipt valuation, the journal entry id and the declared GRNI account; inert until the wiring slice
        CompanySchema.MigrationEvidenceItem.Table, CompanySchema.MigrationEvidenceHold.Table,   // company 0084 (Phase 3.27 M8 migration evidence retention: append-only references to encrypted attachments and the legal hold flag; no amount, no balance, no posting, no financial history)
        CompanySchema.ChequeRepresentSetting.Table, CompanySchema.ChequeCycleTransition.Table, CompanySchema.ChequeStopMark.Table,   // company 0085 (cheque forward fix B; INERT and DEFAULT OFF: no amount, no balance, no posting, no financial history)
        CompanySchema.MigrationStage.Table, CompanySchema.MigrationStageEvent.Table, CompanySchema.MigrationDutyProfileRequest.Table, CompanySchema.MigrationDutyProfileVersion.Table,   // company 0083 (Phase 3.27 M4b migration stage persistence; INERT, apply and accept refused by the database; no amount, no balance, no posting, no financial history)
        CompanySchema.FxRateSource.Table, CompanySchema.FxRateKind.Table, CompanySchema.FxSourcedRate.Table, CompanySchema.FxAccountClassification.Table,   // company 0081
        CompanySchema.RecurringTemplate.Table, CompanySchema.RecurringRunSkip.Table,   // company 0079
        CompanySchema.StockReservation.Table, CompanySchema.ReservationResolutionRequest.Table, CompanySchema.ReservationResolution.Table, CompanySchema.ReservationResolutionItem.Table,   // company 0078
        CompanySchema.ReportDesign.Table, CompanySchema.ReportDesignVersion.Table,   // company 0077
        CompanySchema.StocktakeTrackingCount.Table,   // Phase 3.8C S4a (migration 0063, D-491): the per-lot and per-serial count rows of a DRAFT stocktake line (no cost, journal or stock effect)
        CompanySchema.TrackingQuantityOnlyAck.Table,   // Phase 3.8C OQ-3 (migration 0062, D-488): the append-only, single-row company acknowledgement that serial tracking is quantity-only (a person, a reason and a time; no amount, no balance, no financial history; no runtime privilege)
        CompanySchema.TrackingSettings.Table,   // Phase 3.8C S3a (migration 0060): the singleton "expiring soon" window (a display setting in days, no amount, no balance, no financial history)
        CompanySchema.ItemMinStock.Table,   // owner decision D-296 P3 (migration 0047): per item and warehouse minimum stock level, configuration only (no balance, reservation, movement or journal effect); not financial history
        CompanySchema.PurchaseDocumentHeader.Table, CompanySchema.PurchaseDocumentLine.Table,   // Phase 3.15 S1 (migration 0046): the supplier document data and the ENTERED, sealed prices of a DRAFT purchase document (inert: no purchase type is registered in production); no journal, stock, GRNI, payable or balance effect, not financial history
    ];

    /// <summary>
    /// The base-currency lock contract can only stay safe if no financial table appears without a registered probe. A new company table must
    /// be added to this list deliberately, and the PR adding it must register an <c>IFinancialHistoryProbe</c> for its domain.
    /// </summary>
    [Fact]
    public void Company_migrations_create_only_the_approved_tables_until_financial_probes_exist()
    {
        var sql = string.Join("\n", MigrationScript.LoadEmbeddedCompany().Select(s => Regex.Replace(s.Sql, "--[^\n]*", "")));
        var created = Regex.Matches(sql, @"CREATE\s+TABLE\s+(?:public\.)?(\w+)", RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value).Order().ToArray();
        Assert.Equal(ApprovedTables.Order(), created);
    }

    [Fact]
    public void Migration_0003_seeds_a_valid_currency_reference_and_no_company_data()
    {
        var sql = MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == 3).Sql;
        var rows = Regex.Matches(sql, @"^\s*\('(?<c>[A-Z]{3})', '(?<n>\d{3})', '(?<name>[^']|'')+', (?<m>\d|NULL), true, 1\)", RegexOptions.Multiline).ToList();
        Assert.True(rows.Count >= 150);
        Assert.Equal(rows.Count, rows.Select(r => r.Groups["c"].Value).Distinct().Count());
        Assert.Equal(rows.Count, rows.Select(r => r.Groups["n"].Value).Distinct().Count());
        Assert.Equal("NULL", rows.Single(r => r.Groups["c"].Value == "XDR").Groups["m"].Value);                  // undefined exponent is not invented
        Assert.Equal("3", rows.Single(r => r.Groups["c"].Value == "KWD").Groups["m"].Value);
        Assert.Equal("0", rows.Single(r => r.Groups["c"].Value == "JPY").Groups["m"].Value);
        Assert.DoesNotContain("INSERT INTO " + CompanySchema.Profile.Table, sql);
        Assert.DoesNotContain("INSERT INTO " + CompanySchema.Settings.Table, sql);
        Assert.DoesNotContain("INSERT INTO " + CompanySchema.CompanyCurrency.Table, sql);
        Assert.DoesNotMatch(@"(?i)decimal|round", Regex.Replace(sql, "--[^\n]*", ""));                            // no precision/rounding behaviour in this phase
    }

    [Fact]
    public void Migration_0003_protects_history_and_references_the_audit_event()
    {
        var sql = MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == 3).Sql;
        Assert.Contains("configuration revisions are append-only", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {CompanySchema.ConfigRevision.Table}", sql);
        Assert.Contains($"REFERENCES {CompanySchema.BusinessAudit.Table}", sql);
        Assert.DoesNotContain("GRANT", sql);                                                                       // privileges come from grant-company-runtime only
    }

    [Fact]
    public void System_migration_0006_extends_the_registry_nullably_and_monotonically()
    {
        var sql = MigrationScript.LoadEmbedded().Single(s => s.Version == 6).Sql;
        Assert.Contains($"ADD COLUMN {SystemSchema.Company.DisplayNameAr} varchar(200) NULL", sql);
        Assert.Contains($"ADD COLUMN {SystemSchema.Company.DisplayNameEn} varchar(200) NULL", sql);
        Assert.Contains($"{SystemSchema.Company.DisplayNameRevision} bigint NOT NULL DEFAULT 0", sql);
        Assert.Contains("ENABLE TRIGGER", sql);                                                                    // the preset-role guard is restored
    }

    private static readonly string[] BranchCodes = ["company.branches.view", "company.branches.update", "company.branchstructure.create", "company.branchstructure.activate", "company.branchstructure.designate"];
    private static readonly string[] WarehouseCodes = ["company.warehouses.view", "company.warehouses.update", "company.warehousestructure.create", "company.warehousestructure.activate"];
    private static readonly string[] FiscalCodes = ["company.fiscalyears.view", "company.fiscalyears.create", "company.fiscalyears.close", "company.fiscalperiods.close", "company.fiscalperiods.finalclose", "company.fiscalperiods.reopen", "company.fiscalreopen.view", "company.fiscalreopen.create"];
    private static readonly string[] AccountCodes = ["company.accounts.view", "company.accounts.create", "company.accounts.update", "company.accounts.activate", "company.accounts.recode", "company.accounts.restructure", "company.accounts.configure"];

    [Fact]
    public void Company_administration_permissions_are_in_the_catalog_and_scoped_to_the_company()
    {
        string[] codes = ["company.profile.view", "company.profile.update", "company.settings.view", "company.settings.update", "company.currencies.view", "company.currencies.update", "company.config.view"];
        foreach (var c in codes)
        {
            Assert.True(PermissionCatalog.Default.TryGet(c, out var p), c);
            Assert.Equal(ScopeKind.Company, p.Resource.Scope);
        }
        Assert.Equal(codes.Concat(BranchCodes).Concat(WarehouseCodes).Concat(FiscalCodes).Concat(AccountCodes).Concat(["company.numbering.view", "company.numbering.configure", "company.exchangerates.view", "company.exchangerates.create", "company.costcenterpolicies.view", "company.costcenterpolicies.configure", "company.fiscalclosing.view", "company.fiscalclosing.configure", "company.fiscalclosing.create", "company.fiscalclosing.reverse", "company.costcenters.view", "company.costcenters.create", "company.costcenters.update", "company.costcenters.activate", "company.costcenters.recode", "company.costcenters.restructure", "company.approvalpolicies.view", "company.approvalpolicies.create", "company.approvalpolicies.update", "company.approvalpolicies.activate", "company.journal.view", "company.journal.create", "company.journal.update", "company.journal.submit", "company.journal.post", "company.journal.reverse", "company.journalsoftclosed.post", "company.journalrate.override", "company.ledgersettings.view", "company.ledgersettings.configure", "company.ledgerreports.view", "company.ledgerreports.export", "company.imports.view", "company.imports.upload", "company.imports.configure", "company.imports.submit", "company.imports.apply", "company.imports.cancel", "company.financialstatements.view", "company.financialstatements.export", "company.statementmapping.view", "company.statementmapping.configure", "company.units.view", "company.units.create", "company.units.update", "company.units.activate", "company.itemgroups.view", "company.itemgroups.create", "company.itemgroups.update", "company.itemgroups.activate", "company.items.view", "company.items.create", "company.items.update", "company.items.activate", "company.barcodes.create", "company.barcodes.activate", "company.inventorysettings.view", "company.inventorysettings.configure", "company.stockdocs.view", "company.stockdocs.create", "company.stockdocs.update", "company.stockdocs.submit", "company.stockdocs.approve", "company.stockdocs.cancel", "company.stockdocs.post", "company.stockdocs.reverse", "company.stockdocs.negativeexception", "company.stockbalance.view", "company.stocktake.view", "company.stocktake.create", "company.stocktake.update", "company.stocktake.submit", "company.stocktake.approve", "company.stocktake.cancel", "company.parties.view", "company.parties.create", "company.parties.update", "company.parties.submit", "company.parties.configure", "company.tax.view", "company.tax.configure", "company.partyroles.view", "company.partyroles.configure", "company.salesreps.view", "company.salesreps.configure", "company.attachments.view", "company.attachments.upload", "company.attachments.delete", "company.attachmentssensitive.view", "company.attachmentssensitive.upload", "company.attachmentretention.view", "company.attachmentretention.configure", "company.attachmentretention.hold", "company.attachmentretention.execute", "company.pricing.view", "company.pricing.configure", "company.pricing.override", "company.commercialdocs.view", "company.commercialdocs.create", "company.commercialdocs.update", "company.commercialdocs.submit", "company.commercialdocs.cancel", "company.inventoryaccounting.view", "company.inventoryaccounting.configure"]).Order(), PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions.Where(c => c.StartsWith("company.")).Order());
        Assert.Equal(["company.config.view"], PresetRoles.Definitions[PresetRoles.AccessAuditorId].Permissions.Where(c => c.StartsWith("company.")));
        Assert.DoesNotContain(PresetRoles.Definitions[PresetRoles.AccessManagerId].Permissions, c => c.StartsWith("company."));
    }

    [Fact]
    public void Audit_event_types_of_configuration_are_in_the_business_range_and_unique()
    {
        var types = typeof(ConfigAuditEvents).GetFields().Select(f => (short)f.GetRawConstantValue()!).ToList();
        Assert.All(types, t => Assert.True(t >= 1000));
        Assert.Equal(types.Count, types.Distinct().Count());
    }
}
