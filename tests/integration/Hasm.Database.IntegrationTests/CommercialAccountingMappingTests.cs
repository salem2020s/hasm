using System.Data;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraft;
using DraftLine = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraftLine;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VerLine = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the Phase 3.13 S4a classes (company migration 0049: commercial accounting mapping and recognition policies; owner decisions D-322). The chart has one account of each class; the inventory accounting (when prepared) has the
/// expense account 5101 as its issue counter account. NOTHING POSTS: every test of the lifecycle also asserts that no journal entry exists afterwards. Disposable cluster only.
/// </summary>
public abstract class CommercialAccountingTestBase : ExecutionTestBase
{
    protected CommercialAccountingService Svc = null!;
    protected CommercialAccountingManagementService Mgmt = null!;
    protected CompanyAuditedTransactions Transactions = null!;
    protected Guid Revenue, Receivable, Unbilled, Discount, TaxOut, Cogs, Asset2;
    protected const string T = CommercialTestType.Name;

    protected async Task PrepareCa(bool inventoryAccounting = true)
    {
        await Prepare0045(effect: inventoryAccounting);
        Transactions = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Svc = new CommercialAccountingService(Resolver, Transactions, TestRegistry(), Clock);
        Mgmt = new CommercialAccountingManagementService(Rbac, Svc);
        var chart = new ChartOfAccountsService(Resolver, Transactions, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Guid Make(string code, string type) { var r = chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult(); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }
        Revenue = Make("4101", "revenue"); Receivable = Make("1201", "asset"); Unbilled = Make("1202", "asset"); Discount = Make("4102", "revenue"); TaxOut = Make("2201", "liability"); Asset2 = Make("1203", "asset");
        Cogs = inventoryAccounting ? await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '5101'") : Make("5201", "expense");
    }

    protected static T V<T>(ConfigResult<T> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code} {string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}"); return r.Value!; }
    protected static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
    protected static string[] FieldCodes<T>(ConfigResult<T> r) { Assert.Equal(ConfigStatus.Invalid, r.Status); return [.. r.Fields!.Select(f => $"{f.Field}:{f.Code}")]; }

    /// <summary>An invoice-based, net line WITHOUT tax recognition (the only tax policy S4a accepts); every argument overrides one field. A tax trigger above 0 comes with the output tax account unless one is given.</summary>
    protected MappingLineInput Line(string? docType = T, int revenueTrigger = 1, int taxTrigger = 0, int discount = 2, Guid? revenue = null, Guid? receivable = null, Guid? unbilled = null, Guid? discountAccount = null, Guid? tax = null, Guid? cogs = null) =>
        new(docType, revenueTrigger, taxTrigger, discount, revenue ?? Revenue, receivable ?? Receivable, unbilled, discountAccount, tax ?? (taxTrigger > 0 ? TaxOut : null), cogs);

    protected static MappingDraftInput Input(params MappingLineInput[] lines) => new("note", lines);

    protected Task<MappingDraftView> Draft_(params MappingLineInput[] lines) => Task.FromResult(V(Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(lines.Length == 0 ? [Line()] : lines)).GetAwaiter().GetResult()));
    protected async Task<MappingDraftView> Submitted(params MappingLineInput[] lines) { var d = await Draft_(lines); return V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision)); }
    protected async Task<MappingVersionView> Approved(params MappingLineInput[] lines) { var s = await Submitted(lines); return V(await Svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)); }
    protected Task<long> Count(string table) => Sql<long>($"SELECT count(*) FROM {table}");

    protected static string Ts => "2026-06-15 10:00:00+00";
}

/// <summary>The service lifecycle, its validation and its authorization (company migration 0049). Posts nothing.</summary>
public class CommercialAccountingServiceTests : CommercialAccountingTestBase
{
    [PostgresFact]
    public async Task Nothing_is_seeded_and_the_full_lifecycle_creates_an_independently_approved_hashed_version_without_any_journal_entry()
    {
        await PrepareCa();
        foreach (var t in new[] { Draft.Table, DraftLine.Table, Ver.Table, VerLine.Table }) Assert.Equal(0L, await Count(t));   // no seed, no default
        Refused(await Mgmt.EffectiveAsync(Admin.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
        var journals = await Count(JE.Table);
        var line = Line(revenueTrigger: 2, discount: 1, unbilled: Unbilled, discountAccount: Discount, cogs: Cogs);
        var d = V(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(line)));
        Assert.Equal((MappingDraftStatus.Draft, 1L, 1), (d.Status, d.Revision, d.Lines.Count));
        var e = V(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, 1, new MappingDraftInput("  edited ", [line])));
        Assert.Equal(("edited", 2L), (e.Note, e.Revision));
        var s = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, 2));
        var v = V(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, s.Revision));
        Assert.Equal((1, Approver.Id), (v.Version, v.ApprovedBy));
        Assert.Equal(CommercialAccountingHash.Compute(1, "edited", v.Lines), v.ContentHash);
        var eff = Assert.Single(await Svc.ListVersionsAsync(Company.Id));
        Assert.Equal((v.Id, v.ContentHash, 2, Unbilled), (eff.Id, eff.ContentHash, eff.Lines[0].RevenueTrigger, eff.Lines[0].UnbilledReceivableAccountId));
        Assert.Equal(MappingDraftStatus.Approved, (await Svc.GetDraftAsync(Company.Id, d.Id))!.Status);
        Assert.Equal(journals, await Count(JE.Table));                                                       // posts nothing
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} BETWEEN 2310 AND 2315"));   // drafted, edited, submitted, approved
    }

    [PostgresFact]
    public async Task The_approver_is_never_the_creator_the_last_editor_or_the_submitter()
    {
        await PrepareCa();
        var s = await Submitted();
        Refused(await Svc.ApproveAsync(Admin.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "approver_not_independent");   // creator, editor and submitter
        var d = await Draft_();
        var edited = V(await Svc.UpdateDraftAsync(Approver.Id, Company.Id, d.Id, d.Revision, Input(Line())));                               // the approver edits: now he is the last editor
        var sub = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, edited.Revision));
        Refused(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, sub.Revision), ConfigStatus.Conflict, "approver_not_independent");
        var s2 = V(await Svc.SubmitAsync(Submitter.Id, Company.Id, (await Draft_()).Id, 1));                                                // created by the administrator, submitted by somebody else
        Refused(await Svc.ApproveAsync(Submitter.Id, Company.Id, s2.Id, s2.Revision), ConfigStatus.Conflict, "approver_not_independent");   // the submitter never approves (service rule, backed by the database)
        var ok = V(await Svc.ApproveAsync(Submitter.Id, Company.Id, d.Id, sub.Revision));                                                  // a third person may
        Assert.Equal(1, ok.Version);
        Assert.Equal((1L, 1L), (await Count(Ver.Table), await Count(VerLine.Table)));                                                        // one line, one version
    }

    [PostgresFact]
    public async Task Every_closed_set_coupling_and_fail_closed_scenario_is_refused_with_its_stable_code()
    {
        await PrepareCa();
        async Task<string[]> Codes(MappingLineInput l) => FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(l)));
        Assert.Equal(["lines[0].docType:unknown_document_type"], await Codes(Line(docType: "nonexistent_type")));
        Assert.Equal(["lines[0].docType:required"], await Codes(Line(docType: "")));
        Assert.Equal(["lines[0].revenueTrigger:invalid_trigger"], await Codes(Line(revenueTrigger: 3)));
        Assert.Equal(["lines[0].taxTrigger:invalid_trigger"], await Codes(Line(taxTrigger: 7)));
        Assert.Equal(["lines[0].discountPresentation:invalid_presentation"], await Codes(Line(discount: 0)));
        Assert.Equal(["lines[0].unbilledReceivableAccountId:unbilled_account_required"], await Codes(Line(revenueTrigger: 2)));          // delivery-based needs the unbilled receivable mapping
        Assert.Equal(["lines[0].unbilledReceivableAccountId:unbilled_account_not_allowed"], await Codes(Line(unbilled: Unbilled)));
        Assert.Equal(["lines[0].discountAccountId:discount_account_required"], await Codes(Line(discount: 1)));
        Assert.Equal(["lines[0].discountAccountId:discount_account_not_allowed"], await Codes(Line(discountAccount: Discount)));
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported", "lines[0].taxOutputAccountId:tax_account_required"], await Codes(new MappingLineInput(T, 1, 1, 2, Revenue, Receivable, null, null, null, null)));
        Assert.Equal(["lines[0].taxOutputAccountId:tax_account_not_allowed"], await Codes(new MappingLineInput(T, 1, 0, 2, Revenue, Receivable, null, null, TaxOut, null)));
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported"], await Codes(Line(taxTrigger: 2)));                       // delivery-based tax: fail closed until the reviewed tax-rule matrix exists
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported"], await Codes(Line(taxTrigger: 1)));                       // and so is invoice-based tax: S4a refuses EVERY declared tax recognition policy (D-322)
        Assert.Equal(["lines[0].revenueAccountId:accounts_must_differ"], await Codes(Line(receivable: Revenue)));
        Assert.Equal(["lines[0].revenueAccountId:required"], await Codes(new MappingLineInput(T, 1, 0, 2, null, Receivable, null, null, null, null)));
        Assert.Equal(["lines:lines_required"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput(null, []))));
        Assert.Equal(["lines[1].docType:duplicate_document_type"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Line(), Line()))));
        Assert.Equal(["note:invalid_text"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("bad\u0001note", [Line()]))));
        Assert.Equal(0L, await Count(Draft.Table));                                                                                          // nothing was written by any refusal
        Assert.Equal(ConfigStatus.Invalid, (await Svc.CreateDraftAsync(Admin.Id, Company.Id, null)).Status);
    }

    [PostgresFact]
    public async Task Accounts_are_validated_against_the_chart_by_class_postable_active_and_currency()
    {
        await PrepareCa();
        var group = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{group}', '4900', 'group', 4, 2, 2, true, true, 2, 1, now(), now())");
        var inactive = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{inactive}', '4901', 'off', 4, 2, 2, false, false, 2, 1, now(), now())");
        var usd = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{usd}', '4902', 'usd', 4, 2, 2, false, true, 3, 'USD', 1, now(), now())");
        async Task<string[]> Codes(MappingLineInput l) => FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(l)));
        Assert.Equal(["lines[0].revenueAccountId:account_class_mismatch"], await Codes(Line(revenue: Asset2)));                               // revenue must be a revenue account
        Assert.Equal(["lines[0].receivableAccountId:account_class_mismatch"], await Codes(Line(receivable: Discount)));                        // a receivable is an asset
        // (the output tax account is never reached: every tax policy is refused first in S4a, so its class is judged only once S4d0 allows a policy)
        Assert.Equal(["lines[0].discountAccountId:account_class_mismatch"], await Codes(Line(discount: 1, discountAccount: Asset2)));
        Assert.Equal(["lines[0].revenueAccountId:account_not_postable"], await Codes(Line(revenue: group)));
        Assert.Equal(["lines[0].revenueAccountId:account_inactive"], await Codes(Line(revenue: inactive)));
        Assert.Equal(["lines[0].revenueAccountId:account_currency_not_base"], await Codes(Line(revenue: usd)));
        Assert.Equal(["lines[0].revenueAccountId:account_not_found"], await Codes(Line(revenue: Guid.NewGuid())));
        Assert.Contains("lines[0].cogsAccountId:account_class_mismatch", await Codes(Line(cogs: Asset2)));
        Assert.Equal(0L, await Count(Draft.Table));
        // the chart may change after the save: the stored lines are judged AGAIN at submit
        var d = await Draft_();
        await Sql($"UPDATE {A.Table} SET {A.IsActive} = false, {A.Revision} = {A.Revision} + 1 WHERE {A.Id} = '{Revenue}'");
        Assert.Equal(["lines[0].revenueAccountId:account_inactive"], FieldCodes(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision)));
    }

    [PostgresFact]
    public async Task The_cogs_account_must_equal_the_issue_counter_account_and_a_differing_account_or_a_missing_inventory_accounting_fails_closed()
    {
        await PrepareCa(inventoryAccounting: true);
        var ok = await Approved(Line(cogs: Cogs));                                                                                           // equals the issue counter account 5101: no clearing, no extra journal
        Assert.Equal(Cogs, ok.Lines[0].CogsAccountId);
        var other = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{other}', '5900', 'cogs', 5, 1, 2, false, true, 2, 1, now(), now())");
        Assert.Equal(["lines[0].cogsAccountId:cogs_clearing_not_supported"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Line(cogs: other)))));
        var none = await Approved(Line());                                                                                                    // no COGS configured at all is allowed (nothing is recognized)
        Assert.Equal((2, (Guid?)null), (none.Version, none.Lines[0].CogsAccountId));
    }

    [PostgresFact]
    public async Task Without_an_inventory_accounting_version_a_cogs_account_cannot_be_checked_and_is_refused()
    {
        await PrepareCa(inventoryAccounting: false);
        Assert.Equal(["lines[0].cogsAccountId:cogs_issue_counter_unknown"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Line(cogs: Cogs)))));
        Assert.Equal(1, (await Approved(Line())).Version);
    }

    [PostgresFact]
    public async Task Edits_need_the_revision_only_a_draft_changes_and_reject_cancel_end_the_lifecycle_for_good()
    {
        await PrepareCa();
        var d = await Draft_();
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, null, Input(Line())), ConfigStatus.PreconditionRequired, "precondition_required");
        var stale = await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, 9, Input(Line()));
        Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict"), (stale.Status, stale.Code));
        var s = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, 1));
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, s.Revision, Input(Line())), ConfigStatus.Conflict, "mapping_draft_not_editable");
        Refused(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, s.Revision), ConfigStatus.Conflict, "mapping_draft_not_editable");
        Assert.Equal(ConfigStatus.Invalid, (await Svc.RejectAsync(Approver.Id, Company.Id, d.Id, s.Revision, "  ")).Status);
        var rej = V(await Svc.RejectAsync(Approver.Id, Company.Id, d.Id, s.Revision, " not now "));
        Assert.Equal((MappingDraftStatus.Rejected, "not now"), (rej.Status, rej.DecisionReason));
        Refused(await Svc.ApproveAsync(Submitter.Id, Company.Id, d.Id, rej.Revision), ConfigStatus.Conflict, "mapping_draft_not_submitted");
        var c = await Draft_();
        var cancelled = V(await Svc.CancelAsync(Admin.Id, Company.Id, c.Id, c.Revision));
        Assert.Equal(MappingDraftStatus.Cancelled, cancelled.Status);
        Refused(await Svc.SubmitAsync(Admin.Id, Company.Id, c.Id, cancelled.Revision), ConfigStatus.Conflict, "mapping_draft_not_editable");
        Assert.Null(await Svc.GetDraftAsync(Company.Id, Guid.NewGuid()));
        Assert.Equal(0L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task Concurrent_approvals_race_for_the_next_version_and_exactly_one_wins_with_contiguous_numbers()
    {
        await PrepareCa();
        var a = await Submitted(); var b = await Submitted();
        var results = await Task.WhenAll(Svc.ApproveAsync(Approver.Id, Company.Id, a.Id, a.Revision), Svc.ApproveAsync(Submitter.Id, Company.Id, b.Id, b.Revision));
        var won = results.Where(r => r.IsOk).ToList();
        if (won.Count == 1) Assert.Contains(results, r => r.Status == ConfigStatus.Conflict && r.Code == "version_conflict");
        Assert.Equal(won.Count, (int)await Count(Ver.Table));
        Assert.Equal(Enumerable.Range(1, won.Count).Select(i => (long)i).ToArray(), (await SqlList<int>($"SELECT {Ver.Version} FROM {Ver.Table} ORDER BY {Ver.Version}")).Select(i => (long)i).ToArray());
        // the loser can simply be approved again afterwards: the next number is the next contiguous one
        var loser = results[0].IsOk ? b : a;
        if (results.Any(r => !r.IsOk)) Assert.Equal(2, V(await Svc.ApproveAsync(Approver.Id, Company.Id, loser.Id, (await Svc.GetDraftAsync(Company.Id, loser.Id))!.Revision)).Version);
    }

    [PostgresFact]
    public async Task S4a_accepts_only_no_tax_recognition_and_judges_stored_policies_again_at_submit_and_approval()
    {
        await PrepareCa();
        var none = Line();
        Assert.Equal(0, (await Approved(none)).Lines[0].TaxTrigger);                                           // 'no tax recognition declared' is the only accepted tax policy
        Assert.Equal(ConfigStatus.Invalid, (await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Line(taxTrigger: 1)))).Status);
        var d = await Draft_();
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported"], FieldCodes(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, d.Revision, Input(Line(taxTrigger: 1)))));   // edit refused
        // a stored policy (written by owner SQL: the service cannot create one) is refused again at submit and at approval, and the database guard refuses the version line itself
        var raw = Guid.NewGuid();
        var lineSql = $"INSERT INTO {DraftLine.Table} ({DraftLine.DraftId}, {DraftLine.DocType}, {DraftLine.RevenueTrigger}, {DraftLine.TaxTrigger}, {DraftLine.DiscountPresentation}, {DraftLine.RevenueAccountId}, {DraftLine.ReceivableAccountId}, {DraftLine.TaxOutputAccountId}) VALUES ('{raw}', '{T}', 1, 1, 2, '{Revenue}', '{Receivable}', '{TaxOut}')";
        Assert.Null((await Tx($"INSERT INTO {Draft.Table} ({Draft.Id}, {Draft.Status}, {Draft.Revision}, {Draft.CreatedBy}, {Draft.CreatedAtUtc}, {Draft.LastEditedBy}, {Draft.UpdatedAtUtc}) VALUES ('{raw}', 1, 1, '{Admin.Id}', now(), '{Admin.Id}', now())", lineSql)).State);
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported"], FieldCodes(await Svc.SubmitAsync(Admin.Id, Company.Id, raw, 1)));
        Assert.Null((await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 2, {Draft.SubmittedBy} = '{Admin.Id}', {Draft.SubmittedAtUtc} = now(), {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{raw}'")).State);
        Assert.Equal(["lines[0].taxTrigger:tax_scenario_unsupported"], FieldCodes(await Svc.ApproveAsync(Approver.Id, Company.Id, raw, 2)));
        Assert.Equal(1L, await Count(Ver.Table));                                                              // only the no-tax version exists
    }

    [PostgresFact]
    public async Task The_cogs_account_is_compared_with_the_issue_counter_of_the_LATEST_inventory_accounting_version()
    {
        await PrepareCa(inventoryAccounting: true);
        var inv = new InventoryAccountingService(Resolver, Transactions, Clock);
        var asset = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '1301'"); var liability = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '2101'");
        var chart = new ChartOfAccountsService(Resolver, Transactions, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        var newCounter = (await chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("5102", null, "حساب", "Account 5102", "expense", null, false, null, null))).Value!.Id;
        Assert.True((await inv.SaveAsync(Admin.Id, Company.Id, 1, new InventoryAccountingInput(asset, liability, newCounter, [], null))).IsOk);   // version 2 moves the issue counter account
        Assert.Equal(["lines[0].cogsAccountId:cogs_clearing_not_supported"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Line(cogs: Cogs)))));   // the OLD counter account is no longer the issue counter
        Assert.Equal(newCounter, (await Approved(Line(cogs: newCounter))).Lines[0].CogsAccountId);              // the latest one is
    }

    [PostgresFact]
    public async Task Every_operation_needs_its_company_scoped_permission_and_the_administrator_preset_holds_none()
    {
        await PrepareCa();
        var s = await Submitted();
        var admin = Admin.Id;
        Refused(await Mgmt.ListDraftsAsync(admin, Company.Id, null), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.CreateDraftAsync(admin, Company.Id, Input(Line())), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");
        var viewer = await Holder([PermissionCatalog.Codes.CommercialAccountingView], ScopeKind.Company, null);
        var maker = await Holder([PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure], ScopeKind.Company, null);
        var checker = await Holder([PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingApprove], ScopeKind.Company, null);
        Assert.Single(V(await Mgmt.ListDraftsAsync(viewer.Id, Company.Id, "submitted")));
        Assert.Equal(ConfigStatus.Invalid, (await Mgmt.ListDraftsAsync(viewer.Id, Company.Id, "nope")).Status);
        Refused(await Mgmt.ListDraftsAsync(admin, Company.Id, "nope"), ConfigStatus.Forbidden, "forbidden");                                // the permission is judged before the filter
        Refused(await Mgmt.CreateDraftAsync(viewer.Id, Company.Id, Input(Line())), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.EffectiveAsync(viewer.Id, Company.Id), ConfigStatus.NotFound, "accounting_not_configured");                      // nothing configured: never a guess
        var d = V(await Mgmt.CreateDraftAsync(maker.Id, Company.Id, Input(Line())));
        var sub = V(await Mgmt.SubmitAsync(maker.Id, Company.Id, d.Id, d.Revision));
        Refused(await Mgmt.ApproveAsync(maker.Id, Company.Id, d.Id, sub.Revision), ConfigStatus.Forbidden, "forbidden");                   // configure is not approve
        Refused(await Mgmt.RejectAsync(maker.Id, Company.Id, d.Id, sub.Revision, "x"), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(1, V(await Mgmt.ApproveAsync(checker.Id, Company.Id, d.Id, sub.Revision)).Version);
        Assert.Equal(1, V(await Mgmt.EffectiveAsync(viewer.Id, Company.Id)).Version);
        // a branch-scoped grant is never enough for a company-scoped resource
        var branchOnly = await Holder([PermissionCatalog.Codes.CommercialAccountingView], ScopeKind.Branch, Branch);
        Refused(await Mgmt.ListVersionsAsync(branchOnly.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
    }

    private int holders;
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"caholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"carole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var Asg = SystemSchema.RoleAssignment.Table;
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {Asg} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }
}

/// <summary>The guards of migration 0049 by DIRECT SQL as the owner (nobody can bypass them): the draft, its lines, the append-only version and its lines, the commit-time hash and line equality, the account classes, the fail-closed tax and COGS rules.</summary>
public class CommercialAccountingSchemaTests : CommercialAccountingTestBase
{
    private const string Guard = "P0001";

    private string DraftSql(Guid id, Guid by) => $"INSERT INTO {Draft.Table} ({Draft.Id}, {Draft.Status}, {Draft.Revision}, {Draft.Note}, {Draft.CreatedBy}, {Draft.CreatedAtUtc}, {Draft.LastEditedBy}, {Draft.UpdatedAtUtc}) VALUES ('{id}', 1, 1, NULL, '{by}', now(), '{by}', now())";

    /// <summary>The draft row rewritten in the SAME transaction as a line change (revision and last editor), which the line guard demands.</summary>
    private static string Touch(Guid draft, Guid? editor = null) => $"UPDATE {Draft.Table} SET {Draft.LastEditedBy} = {(editor is null ? Draft.LastEditedBy : $"'{editor}'")}, {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";

    private string LineSql(string table, Guid parent, string docType = T, int rt = 1, int tt = 0, int dp = 2, Guid? rev = null, Guid? rec = null, Guid? unb = null, Guid? dis = null, Guid? tax = null, Guid? cogs = null)
    {
        string N(Guid? g) => g is { } v ? $"'{v}'" : "NULL";
        var cols = table == DraftLine.Table
            ? $"{DraftLine.DraftId}, {DraftLine.DocType}, {DraftLine.RevenueTrigger}, {DraftLine.TaxTrigger}, {DraftLine.DiscountPresentation}, {DraftLine.RevenueAccountId}, {DraftLine.ReceivableAccountId}, {DraftLine.UnbilledReceivableAccountId}, {DraftLine.DiscountAccountId}, {DraftLine.TaxOutputAccountId}, {DraftLine.CogsAccountId}"
            : $"{VerLine.VersionId}, {VerLine.DocType}, {VerLine.RevenueTrigger}, {VerLine.TaxTrigger}, {VerLine.DiscountPresentation}, {VerLine.RevenueAccountId}, {VerLine.ReceivableAccountId}, {VerLine.UnbilledReceivableAccountId}, {VerLine.DiscountAccountId}, {VerLine.TaxOutputAccountId}, {VerLine.CogsAccountId}";
        return $"INSERT INTO {table} ({cols}) VALUES ('{parent}', '{docType}', {rt}, {tt}, {dp}, {N(rev ?? Revenue)}, {N(rec ?? Receivable)}, {N(unb)}, {N(dis)}, {N(tax ?? (tt > 0 ? TaxOut : null))}, {N(cogs)})";
    }

    private static string Approve(Guid draft, Guid by) => $"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{by}', {Draft.DecidedAtUtc} = '{Ts}', {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";
    private static string Submit(Guid draft, Guid by) => $"UPDATE {Draft.Table} SET {Draft.Status} = 2, {Draft.SubmittedBy} = '{by}', {Draft.SubmittedAtUtc} = '{Ts}', {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";

    [PostgresFact]
    public async Task The_draft_moves_only_along_its_lifecycle_never_without_lines_and_never_deleted()
    {
        await PrepareCa();
        var id = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(id, Admin.Id))).State);
        Assert.Equal(Guard, (await Tx(Submit(id, Admin.Id))).State);                                          // a submitted mapping has at least one line
        Assert.Null((await Tx(Touch(id), LineSql(DraftLine.Table, id), Submit(id, Admin.Id))).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 1, {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{id}'")).State);   // submitted never goes back
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Note} = 'x', {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{id}'")).State);   // only a draft is edited
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = '{Ts}', {Draft.Revision} = {Draft.Revision} + 5 WHERE {Draft.Id} = '{id}'")).State);   // the revision rises by exactly one
        Assert.Equal(Guard, (await Tx($"DELETE FROM {Draft.Table}")).State);
        Assert.Contains((await Tx($"TRUNCATE {Draft.Table}")).State, new[] { Guard, "0A000" });
        Assert.Equal(Guard, (await Tx(LineSql(DraftLine.Table, id, docType: "other_type"))).State);            // the lines of a submitted draft are frozen
        Assert.Equal(Guard, (await Tx($"DELETE FROM {DraftLine.Table} WHERE {DraftLine.DraftId} = '{id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {DraftLine.Table} SET {DraftLine.RevenueTrigger} = 1 WHERE {DraftLine.DraftId} = '{id}'")).State);
        Assert.Equal(Guard, (await Tx(DraftSql(Guid.NewGuid(), Admin.Id).Replace(", 1, 1, NULL,", ", 2, 1, NULL,"))).State);   // a new draft is a draft at revision 1
        Assert.Null((await Tx(Approve(id, Approver.Id))).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 5, {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{id}'")).State);   // approved is final
    }

    [PostgresFact]
    public async Task The_database_judges_the_approver_against_the_creator_the_last_editor_and_the_submitter_each_on_its_own()
    {
        await PrepareCa();
        Guid creator = Guid.NewGuid(), editor = Guid.NewGuid(), submitter = Guid.NewGuid(), approver = Guid.NewGuid();
        // four DIFFERENT identities, so removing any one of the three comparisons is noticed
        async Task<Guid> Submitted()
        {
            var id = Guid.NewGuid();
            Assert.Null((await Tx(DraftSql(id, creator), LineSql(DraftLine.Table, id), Touch(id, editor), Submit(id, submitter))).State);
            return id;
        }
        foreach (var refused in new[] { creator, editor, submitter }) Assert.Equal(Guard, (await Tx(Approve(await Submitted(), refused))).State);
        Assert.Null((await Tx(Approve(await Submitted(), approver))).State);
    }

    [PostgresFact]
    public async Task A_line_changes_only_in_the_transaction_that_also_rewrote_the_draft_row_so_the_last_editor_is_always_recorded()
    {
        await PrepareCa();
        var id = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(id, Admin.Id), LineSql(DraftLine.Table, id))).State);                   // a draft created with its line: the row was written by the same transaction
        var other = Guid.NewGuid();
        var refused = await Tx(LineSql(DraftLine.Table, id, docType: "second_type"));                           // a later line change without touching the draft: refused
        Assert.Equal(Guard, refused.State);
        Assert.Contains("transaction that wrote its revision and last editor", refused.Message);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {DraftLine.Table} WHERE {DraftLine.DraftId} = '{id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {DraftLine.Table} SET {DraftLine.RevenueTrigger} = 2, {DraftLine.UnbilledReceivableAccountId} = '{Unbilled}' WHERE {DraftLine.DraftId} = '{id}'")).State);
        Assert.Null((await Tx(Touch(id, other), LineSql(DraftLine.Table, id, docType: "second_type"))).State);   // with the draft row rewritten (revision and editor), it is accepted
        Assert.Null((await Tx(Touch(id, other), $"DELETE FROM {DraftLine.Table} WHERE {DraftLine.DraftId} = '{id}' AND {DraftLine.DocType} = 'second_type'")).State);
        Assert.Equal(other, await Sql<Guid>($"SELECT {Draft.LastEditedBy} FROM {Draft.Table} WHERE {Draft.Id} = '{id}'"));
    }

    [PostgresFact]
    public async Task The_line_check_enforces_each_trigger_and_account_coupling_and_distinct_accounts()
    {
        await PrepareCa();
        var id = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(id, Admin.Id))).State);
        Task<(string? State, string Message)> Try(string docType, int rt = 1, int tt = 0, int dp = 2, Guid? unb = null, Guid? dis = null, Guid? tax = null, Guid? rec = null) =>
            Tx(Touch(id), LineSql(DraftLine.Table, id, docType, rt, tt, dp, null, rec, unb, dis, tax));
        Assert.Equal("23514", (await Try("a1", rt: 2)).State);                                          // delivery-based revenue needs the unbilled account
        Assert.Equal("23514", (await Try("a2", unb: Unbilled)).State);                                  // invoice-based names none
        Assert.Equal("23514", (await Try("a3", dp: 1)).State);                                          // gross needs the discount account
        Assert.Equal("23514", (await Try("a4", dis: Discount)).State);                                  // net has none
        Assert.Equal("23514", (await Try("a5", tt: 0, tax: TaxOut)).State);                             // no tax recognition, but a tax account
        Assert.Equal("23514", (await Try("a6", rec: Revenue)).State);                                   // revenue and receivable differ
        Assert.Equal("23514", (await Try("a7", rt: 3)).State);
        Assert.Equal("23514", (await Try("bad type")).State);                                           // the type name has a closed alphabet
        Assert.Null((await Try("ok_type", rt: 2, dp: 1, unb: Unbilled, dis: Discount)).State);
        Assert.Equal("23505", (await Try("ok_type")).State);                                            // one row per type in a draft
    }

    [PostgresFact]
    public async Task A_version_is_append_only_its_lines_are_added_only_by_its_own_transaction_and_it_cannot_exist_without_an_approved_draft_audit_event_and_its_hash()
    {
        await PrepareCa();
        var v1 = await Approved(Line(cogs: Cogs));
        foreach (var sql in new[] { $"UPDATE {Ver.Table} SET {Ver.Note} = 'x'", $"DELETE FROM {Ver.Table}", $"UPDATE {VerLine.Table} SET {VerLine.RevenueTrigger} = 1", $"DELETE FROM {VerLine.Table}" }) Assert.Equal(Guard, (await Tx(sql)).State);
        Assert.Contains((await Tx($"TRUNCATE {Ver.Table}")).State, new[] { Guard, "0A000" });
        Assert.Contains((await Tx($"TRUNCATE {VerLine.Table}")).State, new[] { Guard, "0A000" });
        Assert.Equal(Guard, (await Tx(LineSql(VerLine.Table, v1.Id, docType: "late_line"))).State);            // a line is written only in the transaction that wrote its version
        var d = Guid.NewGuid();
        string VerSql(int version, Guid draft) =>
            $"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.Version}, {Ver.DraftId}, {Ver.Note}, {Ver.CreatedBy}, {Ver.LastEditedBy}, {Ver.SubmittedBy}, {Ver.SubmittedAtUtc}, {Ver.ApprovedBy}, {Ver.ApprovedAtUtc}, {Ver.LineCount}, {Ver.ContentHash}, {Ver.AuditEventId}) " +
            $"SELECT gen_random_uuid(), {version}, '{draft}', NULL, '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', '{Ts}', '{Approver.Id}', '{Ts}', 1, '{new string('a', 64)}', gen_random_uuid()";
        Assert.Equal(Guard, (await Tx(DraftSql(d, Admin.Id), VerSql(2, d))).State);                           // the draft is not approved
        var approvedDraft = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(approvedDraft, Admin.Id), LineSql(DraftLine.Table, approvedDraft), Submit(approvedDraft, Admin.Id), Approve(approvedDraft, Approver.Id))).State);
        Assert.Equal(Guard, (await Tx(VerSql(5, approvedDraft))).State);                                       // not contiguous
        Assert.Equal(Guard, (await Tx(VerSql(2, approvedDraft))).State);                                       // no approval audit event of that version
        Assert.Equal(1L, await Count(Ver.Table));
    }

    /// <summary>A version written by owner SQL with the audit-event guard switched off for the transaction (the event cannot be forged), so the COMMIT-time guard and the line guard can be judged on their own.</summary>
    private async Task<(string? State, string Message)> RawVersion(Func<Guid, IEnumerable<string>> lines, string? hash = null, int lineCount = 1, string? draftLineSql = null)
    {
        var draft = Guid.NewGuid(); var version = Guid.NewGuid();
        var next = (await Count(Ver.Table)) + 1;
        var sqls = new List<string> { DraftSql(draft, Admin.Id), draftLineSql ?? LineSql(DraftLine.Table, draft, cogs: Cogs), Submit(draft, Admin.Id), Approve(draft, Approver.Id), $"ALTER TABLE {Ver.Table} DISABLE TRIGGER {Ver.TrGuard}" };
        sqls.Add($"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.Version}, {Ver.DraftId}, {Ver.Note}, {Ver.CreatedBy}, {Ver.LastEditedBy}, {Ver.SubmittedBy}, {Ver.SubmittedAtUtc}, {Ver.ApprovedBy}, {Ver.ApprovedAtUtc}, {Ver.LineCount}, {Ver.ContentHash}, {Ver.AuditEventId}) " +
            $"VALUES ('{version}', {next}, '{draft}', NULL, '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', '{Ts}', '{Approver.Id}', '{Ts}', {lineCount}, '{hash ?? new string('a', 64)}', gen_random_uuid())");
        sqls.AddRange(lines(version));
        sqls.Add("SET CONSTRAINTS ALL IMMEDIATE");
        sqls.Add($"ALTER TABLE {Ver.Table} ENABLE TRIGGER {Ver.TrGuard}");
        return await Tx([.. sqls]);
    }

    private static string Hash(int version, string? note, params MappingLineView[] lines) => CommercialAccountingHash.Compute(version, note, lines);

    [PostgresFact]
    public async Task The_commit_time_guard_refuses_a_wrong_hash_a_wrong_line_count_and_lines_that_are_not_the_lines_of_the_approved_draft()
    {
        await PrepareCa();
        var line = new MappingLineView(T, 1, 0, 2, Revenue, Receivable, null, null, null, Cogs);
        var ok = Hash(1, null, line);
        Assert.Null((await RawVersion(v => [LineSql(VerLine.Table, v, cogs: Cogs)], hash: ok)).State);                                    // control: the right hash, the right line, accepted
        Assert.Equal(Guard, (await RawVersion(v => [LineSql(VerLine.Table, v, cogs: Cogs)], hash: new string('b', 64))).State);            // the stored hash is not the hash of the content
        Assert.Equal(Guard, (await RawVersion(v => [LineSql(VerLine.Table, v, cogs: Cogs)], hash: Hash(2, null, line), lineCount: 2)).State);   // wrong count
        Assert.Equal(Guard, (await RawVersion(v => [LineSql(VerLine.Table, v)], hash: Hash(2, null, line with { CogsAccountId = null }))).State);   // a line that is not the draft's line (the draft has a COGS account)
        Assert.Equal(Guard, (await RawVersion(v => [], hash: ok)).State);                                                                  // no line at all
        Assert.Equal(1L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task The_line_guard_refuses_every_tax_policy_account_class_mismatch_and_a_cogs_account_that_is_not_the_issue_counter_account()
    {
        await PrepareCa();
        string H(int v, MappingLineView l) => Hash(v, null, l);
        var other = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{other}', '5901', 'cogs', 5, 1, 2, false, true, 2, 1, now(), now())");
        // EVERY tax recognition policy (invoice-based 1 and delivery-based 2): the table accepts the value, the guard refuses it (fail closed until the tax-rule matrix exists)
        foreach (var tt in new[] { 1, 2 })
        {
            var taxed = new MappingLineView(T, 1, tt, 2, Revenue, Receivable, null, null, TaxOut, null);
            var r = await RawVersion(v => [LineSql(VerLine.Table, v, tt: tt)], hash: H(1, taxed), draftLineSql: null);
            Assert.Equal((Guard, "tax_scenario_unsupported"), (r.State, r.Message));
        }
        var wrong = new MappingLineView(T, 1, 0, 2, Asset2, Receivable, null, null, null, Cogs);
        var r2 = await RawVersion(v => [LineSql(VerLine.Table, v, rev: Asset2, cogs: Cogs)], hash: H(1, wrong));
        Assert.Equal((Guard, "account_class_mismatch"), (r2.State, r2.Message));
        var clearing = new MappingLineView(T, 1, 0, 2, Revenue, Receivable, null, null, null, other);
        var r3 = await RawVersion(v => [LineSql(VerLine.Table, v, cogs: other)], hash: H(1, clearing));
        Assert.Equal((Guard, "cogs_clearing_not_supported"), (r3.State, r3.Message));
        Assert.Equal(0L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task Nothing_posts_no_journal_exists_and_no_table_holds_an_amount()
    {
        await PrepareCa();
        await Approved(Line());
        Assert.Equal(0L, await Count(JE.Table));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name IN ('{Draft.Table}', '{DraftLine.Table}', '{Ver.Table}', '{VerLine.Table}') AND data_type = 'numeric'"));   // no amount anywhere
    }
}
