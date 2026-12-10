using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraft;
using DraftTax = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraftTax;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Rule = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingRule;
using TD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TaxDefinition;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersion;
using VerTax = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersionTax;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the Phase 3.15 S4a classes (company migration 0066: purchase accounting mapping; D-313 Q-P1 A). The chart has one account of each class; the inventory accounting (prepared by the 0045 fixture) has the asset 1301 as
/// its default inventory account. NOTHING POSTS: tests of the lifecycle also assert that no journal entry exists afterwards. Disposable cluster only.
/// </summary>
public abstract class PurchaseMappingTestBase : ExecutionTestBase
{
    protected PurchaseAccountingService Svc = null!;
    protected PurchaseAccountingManagementService Mgmt = null!;
    protected CompanyAuditedTransactions Transactions = null!;
    protected ChartOfAccountsService Chart = null!;
    protected Guid Grni, ReturnClr, ChargeClr, InTax, InTax2, TaxA, TaxB;

    protected async Task PrepareMap(bool stocked = true)
    {
        await Prepare0045(effect: stocked);
        Transactions = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Svc = new PurchaseAccountingService(Resolver, Transactions, Clock);
        Mgmt = new PurchaseAccountingManagementService(Rbac, Svc);
        Chart = new ChartOfAccountsService(Resolver, Transactions, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Grni = Make("2301", "liability"); ReturnClr = Make("2302", "liability"); ChargeClr = Make("2303", "liability"); InTax = Make("1204", "asset"); InTax2 = Make("1205", "asset");
        TaxA = await NewTax("VATA"); TaxB = await NewTax("VATB");
    }

    protected Guid Make(string code, string type, bool group = false, string? policy = null, string? currency = null)
    {
        var r = Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, group, policy, currency)).GetAwaiter().GetResult();
        Assert.True(r.IsOk, r.Code);
        return r.Value!.Id;
    }

    protected async Task<Guid> NewTax(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {TD.Table} ({TD.Id}, {TD.Code}, {TD.NameAr}, {TD.NameEn}, {TD.IsActive}, {TD.Revision}, {TD.CreatedBy}, {TD.CreatedAtUtc}, {TD.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'ضريبة', 'Tax {code}', true, 1, '{Admin.Id}', now(), now())");
        return id;
    }

    protected static T V<T>(ConfigResult<T> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code} {string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}"); return r.Value!; }
    protected static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
    protected static string[] FieldCodes<T>(ConfigResult<T> r) { Assert.Equal(ConfigStatus.Invalid, r.Status); return [.. r.Fields!.Select(f => $"{f.Field}:{f.Code}")]; }

    protected PurchaseMappingDraftInput Input(Guid? grni = null, Guid? ret = null, Guid? charge = null, params PurchaseTaxDeclarationInput[] taxes) => new("note", grni ?? Grni, ret, charge, taxes);
    protected PurchaseMappingDraftInput Full() => Input(Grni, ReturnClr, ChargeClr, new(TaxA, TaxRecoverability.FullyRecoverable, InTax), new(TaxB, TaxRecoverability.ZeroRatedOrExempt, null));
    protected Task<PurchaseMappingDraftView> Drafted(PurchaseMappingDraftInput? input = null) => Task.FromResult(V(Svc.CreateDraftAsync(Admin.Id, Company.Id, input ?? Full()).GetAwaiter().GetResult()));
    protected async Task<PurchaseMappingDraftView> Submitted(PurchaseMappingDraftInput? input = null) { var d = await Drafted(input); return V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision)); }
    protected async Task<PurchaseMappingVersionView> Approved(PurchaseMappingDraftInput? input = null) { var s = await Submitted(input); return V(await Svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)); }
    protected Task<long> Count(string table) => Sql<long>($"SELECT count(*) FROM {table}");
    protected async Task<string?> RuleOf(Guid account) => await Sql<object>($"SELECT {Rule.FnAccount}('{account}')") as string;
}

/// <summary>The service lifecycle, its validation, the account rules and its authorization (company migration 0066). Posts nothing.</summary>
public class PurchaseAccountingServiceTests : PurchaseMappingTestBase
{
    [PostgresFact]
    public async Task Nothing_is_seeded_and_the_full_lifecycle_creates_an_independently_approved_hashed_version_without_any_journal_entry()
    {
        await PrepareMap();
        foreach (var t in new[] { Draft.Table, DraftTax.Table, Ver.Table, VerTax.Table }) Assert.Equal(0L, await Count(t));   // no seed, no default
        Refused(await Mgmt.EffectiveAsync(Admin.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
        var journals = await Count(JE.Table);
        var d = V(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Full()));
        Assert.Equal((PurchaseMappingDraftStatus.Draft, 1L, 2), (d.Status, d.Revision, d.Taxes.Count));
        var e = V(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, 1, Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxA, 1, InTax)) with { Note = "  edited " }));
        Assert.Equal(("edited", 2L, 1, (Guid?)null), (e.Note, e.Revision, e.Taxes.Count, e.ReturnClearingAccountId));
        var s = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, 2));
        var v = V(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, s.Revision));
        Assert.Equal((1, Approver.Id), (v.Version, v.ApprovedBy));
        Assert.Equal(PurchaseAccountingHash.Compute(1, "edited", Grni, null, null, v.Taxes), v.ContentHash);
        var eff = Assert.Single(await Svc.ListVersionsAsync(Company.Id));
        Assert.Equal((v.Id, v.ContentHash, Grni, 1), (eff.Id, eff.ContentHash, eff.GrniAccountId, eff.Taxes.Count));
        Assert.Equal(PurchaseMappingDraftStatus.Approved, (await Svc.GetDraftAsync(Company.Id, d.Id))!.Status);
        Assert.Equal(journals, await Count(JE.Table));                                                       // posts nothing
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} BETWEEN 2320 AND 2325"));   // drafted, edited, submitted, approved
    }

    [PostgresFact]
    public async Task A_mapping_without_any_tax_row_is_allowed_and_the_second_version_is_the_effective_one()
    {
        await PrepareMap();
        var v1 = await Approved(Input());
        Assert.Equal(0, v1.Taxes.Count);
        var v2 = await Approved(Full());
        Assert.Equal(2, v2.Version);
        var list = await Svc.ListVersionsAsync(Company.Id);
        Assert.Equal([2, 1], list.Select(x => x.Version));
        Assert.Equal(PurchaseAccountingHash.Compute(2, "note", Grni, ReturnClr, ChargeClr, list[0].Taxes), list[0].ContentHash);
    }

    [PostgresFact]
    public async Task The_approver_is_never_the_creator_the_last_editor_or_the_submitter()
    {
        await PrepareMap();
        var s = await Submitted();
        Refused(await Svc.ApproveAsync(Admin.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "approver_not_independent");   // creator, editor and submitter
        var d = await Drafted();
        var edited = V(await Svc.UpdateDraftAsync(Approver.Id, Company.Id, d.Id, d.Revision, Full()));                              // the approver edits: now he is the last editor
        var sub = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, edited.Revision));
        Refused(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, sub.Revision), ConfigStatus.Conflict, "approver_not_independent");
        var d2 = await Drafted();
        var s2 = V(await Svc.SubmitAsync(Submitter.Id, Company.Id, d2.Id, d2.Revision));                                            // created by the administrator, submitted by somebody else
        Refused(await Svc.ApproveAsync(Submitter.Id, Company.Id, s2.Id, s2.Revision), ConfigStatus.Conflict, "approver_not_independent");
        Assert.Equal(1, V(await Svc.ApproveAsync(Submitter.Id, Company.Id, d.Id, sub.Revision)).Version);                           // a third person may
        Assert.Equal(1L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task Revision_fences_and_the_lifecycle_states_are_enforced_and_reject_and_cancel_keep_the_history()
    {
        await PrepareMap();
        var d = await Drafted();
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, null, Full()), ConfigStatus.PreconditionRequired, "precondition_required");
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, 7, Full()), ConfigStatus.PreconditionFailed, "revision_conflict");
        Refused(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision), ConfigStatus.Conflict, "mapping_draft_not_submitted");   // not submitted yet
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, Guid.NewGuid(), 1, Full()), ConfigStatus.NotFound, "mapping_draft_not_found");
        var s = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Refused(await Svc.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, s.Revision, Full()), ConfigStatus.Conflict, "mapping_draft_not_editable");
        Assert.Equal(ConfigStatus.Invalid, (await Svc.RejectAsync(Approver.Id, Company.Id, d.Id, s.Revision, " ")).Status);
        var r = V(await Svc.RejectAsync(Approver.Id, Company.Id, d.Id, s.Revision, "wrong GRNI account"));
        Assert.Equal((PurchaseMappingDraftStatus.Rejected, "wrong GRNI account"), (r.Status, r.DecisionReason));
        Refused(await Svc.ApproveAsync(Approver.Id, Company.Id, d.Id, r.Revision), ConfigStatus.Conflict, "mapping_draft_not_submitted");   // a rejected mapping never becomes a version
        var c = await Drafted();
        Assert.Equal(PurchaseMappingDraftStatus.Cancelled, V(await Svc.CancelAsync(Admin.Id, Company.Id, c.Id, c.Revision)).Status);
        var c2 = await Submitted();
        Assert.Equal(PurchaseMappingDraftStatus.Cancelled, V(await Svc.CancelAsync(Admin.Id, Company.Id, c2.Id, c2.Revision)).Status);   // a submitted draft may be cancelled
        Assert.Equal((0L, 3L), (await Count(Ver.Table), await Count(Draft.Table)));                                                       // nothing deleted: the rejected and the two cancelled drafts remain
        Assert.Equal(0L, await Count(JE.Table));
    }

    [PostgresFact]
    public async Task Every_account_rule_is_refused_with_its_stable_code_through_the_service_and_the_rule_function()
    {
        await PrepareMap();
        var group = Make("2300", "liability", group: true);
        var dead = Make("2399", "liability"); Assert.True((await Chart.DeactivateAsync(Admin.Id, Company.Id, dead, 1)).IsOk);
        var foreign = Make("2310", "liability", policy: "specific", currency: "usd");
        var inventory = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '1301'");   // the default inventory account of the configured inventory accounting
        var gl = Make("1190", "asset");
        V(await new CashAccountService(Resolver, Transactions, new Hasm.Infrastructure.Security.EnvelopeEncryptor(new Hasm.Infrastructure.Security.InMemoryKekRing("k1", TestIdentityKeys.Master)), new SwitchableCashProbe(), Clock)
            .CreateAsync(Admin.Id, Company.Id, new CashAccountInput("cashbox", "box", "الصندوق", "Cashbox", Branch, gl, null, null, null)));
        var control = Make("2150", "liability");
        var roles = new PartyRoleService(Resolver, Transactions, Clock);
        V(await roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(Party, PartyRoleKind.Supplier, PartyPaymentMode.Credit, 30, null, control, null)));
        string[] Codes(ConfigResult<PurchaseMappingDraftView> r) => FieldCodes(r);
        async Task<string[]> ForGrni(Guid account) => Codes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(account)));
        Assert.Equal(["grniAccountId:account_not_postable"], await ForGrni(group));
        Assert.Equal(["grniAccountId:account_inactive"], await ForGrni(dead));
        Assert.Equal(["grniAccountId:account_currency_not_base"], await ForGrni(foreign));
        Assert.Equal(["grniAccountId:account_is_inventory"], await ForGrni(inventory));
        Assert.Equal(["grniAccountId:account_is_cash_bank"], await ForGrni(gl));
        Assert.Equal(["grniAccountId:account_is_party_control"], await ForGrni(control));
        Assert.Equal(["grniAccountId:account_not_found"], await ForGrni(Guid.NewGuid()));
        Assert.Equal(["returnClearingAccountId:account_is_inventory", "chargeClearingAccountId:account_is_cash_bank"], Codes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, inventory, gl))));
        Assert.Equal(["taxes[0].inputTaxAccountId:account_is_party_control"], Codes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxA, 1, control)))));
        // the SAME rule function judges them in the database (the guards call it too)
        Assert.Equal(["account_not_postable", "account_inactive", "account_currency_not_base", "account_is_inventory", "account_is_cash_bank", "account_is_party_control", "account_not_found"],
            new[] { await RuleOf(group), await RuleOf(dead), await RuleOf(foreign), await RuleOf(inventory), await RuleOf(gl), await RuleOf(control), await RuleOf(Guid.NewGuid()) });
        Assert.Null(await RuleOf(Grni));
        Assert.Equal(0L, await Count(Draft.Table));
    }

    [PostgresFact]
    public async Task An_account_that_was_ever_an_inventory_account_of_any_version_stays_refused()
    {
        await PrepareMap(stocked: false);   // no stock yet, so the default inventory account may still move
        var inventory = Make("1301", "asset"); var other = Make("1302", "asset"); var liability = Make("2101", "liability"); var counter = Make("5101", "expense");
        var inv = new InventoryAccountingService(Resolver, Transactions, Clock);
        Assert.Null(await RuleOf(inventory));   // before any inventory accounting exists nothing is an inventory account
        var v1 = await inv.SaveAsync(Admin.Id, Company.Id, 0, new InventoryAccountingInput(inventory, liability, counter, [], null));
        Assert.True(v1.IsOk, $"{v1.Status} {v1.Code}");
        Assert.Equal("account_is_inventory", await RuleOf(inventory));
        var saved = await inv.SaveAsync(Admin.Id, Company.Id, 1, new InventoryAccountingInput(other, liability, counter, [], null));
        Assert.True(saved.IsOk, $"{saved.Status} {saved.Code} {string.Join(",", saved.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}");   // version 2 moves the default inventory account
        Assert.Equal("account_is_inventory", await RuleOf(inventory));   // the retired one is still refused (conservative, owner question Q5)
        Assert.Equal("account_is_inventory", await RuleOf(other));
    }

    [PostgresFact]
    public async Task The_accounts_are_checked_again_at_submit_and_at_approval_because_the_chart_may_change()
    {
        await PrepareMap();
        var d = await Drafted(Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxA, 1, InTax)));
        Assert.True((await Chart.DeactivateAsync(Admin.Id, Company.Id, InTax, 1)).IsOk);
        Assert.Equal(["taxes[0].inputTaxAccountId:account_inactive"], FieldCodes(await Svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision)));
        var d2 = await Drafted(Input(Grni));
        var s = V(await Svc.SubmitAsync(Admin.Id, Company.Id, d2.Id, d2.Revision));
        Assert.True((await Chart.DeactivateAsync(Admin.Id, Company.Id, Grni, 1)).IsOk);
        Assert.Equal(["grniAccountId:account_inactive"], FieldCodes(await Svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)));
        Assert.Equal(0L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task Tax_declarations_are_a_closed_set_non_recoverable_and_partly_recoverable_are_refused_and_the_tax_must_be_active()
    {
        await PrepareMap();
        Assert.Equal(["taxes[0].recoverability:tax_recoverability_not_supported"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxA, 3, null)))));
        Assert.Equal(["taxes[0].recoverability:tax_recoverability_not_supported"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxA, 4, InTax)))));
        Assert.Equal(["taxes[0].taxId:tax_not_found"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, null, null, new PurchaseTaxDeclarationInput(Guid.NewGuid(), 2, null)))));
        await Sql($"UPDATE {TD.Table} SET {TD.IsActive} = false, {TD.Revision} = {TD.Revision} + 1, {TD.UpdatedAtUtc} = now() WHERE {TD.Id} = '{TaxB}'");
        Assert.Equal(["taxes[0].taxId:tax_not_active"], FieldCodes(await Svc.CreateDraftAsync(Admin.Id, Company.Id, Input(Grni, null, null, new PurchaseTaxDeclarationInput(TaxB, 2, null)))));
        Assert.Equal(0L, await Count(Draft.Table));
    }

    [PostgresFact]
    public async Task Concurrent_approvals_race_for_the_next_version_number_and_exactly_one_wins()
    {
        await PrepareMap();
        var a = await Submitted(); var b = await Submitted();
        var results = await Task.WhenAll(Svc.ApproveAsync(Approver.Id, Company.Id, a.Id, a.Revision), Svc.ApproveAsync(Approver.Id, Company.Id, b.Id, b.Revision));
        var versions = await Count(Ver.Table);
        Assert.Equal(results.Count(r => r.IsOk), (int)versions);                                                   // every success is exactly one version, no more
        Assert.InRange(versions, 1, 2);                                                                            // serialized: both may commit (versions 1 and 2) or the loser is refused with version_conflict
        foreach (var r in results.Where(r => !r.IsOk)) Assert.Equal("version_conflict", r.Code);
        Assert.Equal(await Sql<long>($"SELECT max({Ver.Version})::bigint FROM {Ver.Table}"), versions);                   // contiguous
    }

    private int holders;
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"pmholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"pmrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    [PostgresFact]
    public async Task Every_operation_needs_its_company_scoped_permission_and_the_administrator_preset_holds_none()
    {
        await PrepareMap();
        var s = await Submitted();
        Refused(await Mgmt.ListDraftsAsync(Admin.Id, Company.Id, null), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.CreateDraftAsync(Admin.Id, Company.Id, Full()), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");
        var viewer = await Holder([PermissionCatalog.Codes.PurchaseMappingsView], ScopeKind.Company, null);
        var maker = await Holder([PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsConfigure], ScopeKind.Company, null);
        var checker = await Holder([PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsApprove], ScopeKind.Company, null);
        Assert.Single(V(await Mgmt.ListDraftsAsync(viewer.Id, Company.Id, "submitted")));
        Assert.Equal(ConfigStatus.Invalid, (await Mgmt.ListDraftsAsync(viewer.Id, Company.Id, "nope")).Status);
        Refused(await Mgmt.CreateDraftAsync(viewer.Id, Company.Id, Full()), ConfigStatus.Forbidden, "forbidden");
        Refused(await Mgmt.EffectiveAsync(viewer.Id, Company.Id), ConfigStatus.NotFound, "purchase_mapping_not_configured");   // nothing configured: never a guess
        var d = V(await Mgmt.CreateDraftAsync(maker.Id, Company.Id, Full()));
        var sub = V(await Mgmt.SubmitAsync(maker.Id, Company.Id, d.Id, d.Revision));
        Refused(await Mgmt.ApproveAsync(maker.Id, Company.Id, d.Id, sub.Revision), ConfigStatus.Forbidden, "forbidden");        // configure is not approve
        Refused(await Mgmt.RejectAsync(maker.Id, Company.Id, d.Id, sub.Revision, "x"), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(1, V(await Mgmt.ApproveAsync(checker.Id, Company.Id, d.Id, sub.Revision)).Version);
        Assert.Equal(1, V(await Mgmt.EffectiveAsync(viewer.Id, Company.Id)).Version);
        var branchOnly = await Holder([PermissionCatalog.Codes.PurchaseMappingsView], ScopeKind.Branch, Branch);                  // a branch-scoped grant is never enough for a company-scoped resource
        Refused(await Mgmt.ListVersionsAsync(branchOnly.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
    }
}

/// <summary>The guards of migration 0066 by DIRECT SQL as the owner (nobody can bypass them): the draft, its tax rows, the append-only version and tax rows, the commit-time hash and tax-row equality, the account rules and the tax rules.</summary>
public class PurchaseAccountingSchemaTests : PurchaseMappingTestBase
{
    private string DraftSql(Guid id, Guid by, Guid? grni = null, Guid? ret = null, Guid? charge = null)
    {
        string N(Guid? g) => g is { } v ? $"'{v}'" : "NULL";
        return $"INSERT INTO {Draft.Table} ({Draft.Id}, {Draft.Status}, {Draft.Revision}, {Draft.Note}, {Draft.GrniAccountId}, {Draft.ReturnClearingAccountId}, {Draft.ChargeClearingAccountId}, {Draft.CreatedBy}, {Draft.CreatedAtUtc}, {Draft.LastEditedBy}, {Draft.UpdatedAtUtc}) " +
            $"VALUES ('{id}', 1, 1, NULL, {N(grni ?? Grni)}, {N(ret)}, {N(charge)}, '{by}', now(), '{by}', now())";
    }

    private static string Touch(Guid draft, Guid? editor = null) => $"UPDATE {Draft.Table} SET {Draft.LastEditedBy} = {(editor is null ? Draft.LastEditedBy : $"'{editor}'")}, {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";
    private static string Submit(Guid draft, Guid by) => $"UPDATE {Draft.Table} SET {Draft.Status} = 2, {Draft.SubmittedBy} = '{by}', {Draft.SubmittedAtUtc} = '{Ts}', {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";
    private static string Approve(Guid draft, Guid by) => $"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{by}', {Draft.DecidedAtUtc} = '{Ts}', {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft}'";
    private static string TaxSql(string table, Guid parent, Guid tax, int recov, Guid? account) =>
        table == DraftTax.Table
            ? $"INSERT INTO {table} ({DraftTax.DraftId}, {DraftTax.TaxId}, {DraftTax.Recoverability}, {DraftTax.InputTaxAccountId}) VALUES ('{parent}', '{tax}', {recov}, {(account is { } a ? $"'{a}'" : "NULL")})"
            : $"INSERT INTO {table} ({VerTax.VersionId}, {VerTax.TaxId}, {VerTax.Recoverability}, {VerTax.InputTaxAccountId}) VALUES ('{parent}', '{tax}', {recov}, {(account is { } b ? $"'{b}'" : "NULL")})";
    private static string Ts => "2026-06-15 10:00:00+00";

    [PostgresFact]
    public async Task The_draft_moves_only_along_its_lifecycle_is_never_deleted_and_its_check_constraints_hold()
    {
        await PrepareMap();
        var id = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(id, Admin.Id))).State);
        Assert.Equal(Guard, (await Tx(DraftSql(Guid.NewGuid(), Admin.Id).Replace("1, 1, NULL,", "2, 1, NULL,"))).State);                     // a new draft is a draft at revision 1
        Assert.Equal(Check, (await Tx(DraftSql(Guid.NewGuid(), Admin.Id, ret: Grni))).State);                                                  // GRNI and return clearing differ (CHECK)
        Assert.Equal(Check, (await Tx(DraftSql(Guid.NewGuid(), Admin.Id, ret: ReturnClr, charge: ReturnClr))).State);                          // the two clearing accounts differ
        Assert.Equal(Check, (await Tx(DraftSql(Guid.NewGuid(), Admin.Id, charge: Grni))).State);
        Assert.Equal(Guard, (await Tx(Submit(id, Admin.Id), $"UPDATE {Draft.Table} SET {Draft.Status} = 1, {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{id}'")).State);   // submitted never goes back
        Assert.Equal(Guard, (await Tx($"DELETE FROM {Draft.Table}")).State);
        Assert.Contains((await Tx($"TRUNCATE {Draft.Table}")).State, new[] { Guard, "0A000" });
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = '{Ts}', {Draft.Revision} = {Draft.Revision} + 5 WHERE {Draft.Id} = '{id}'")).State);   // revision rises by one, status cannot jump
        Assert.Equal(Guard, (await Tx(Submit(id, Admin.Id), $"UPDATE {Draft.Table} SET {Draft.GrniAccountId} = '{ReturnClr}', {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{id}'")).State);   // the accounts of a submitted draft are frozen
        Assert.Equal(Guard, (await Tx(Submit(id, Admin.Id), Approve(id, Admin.Id))).State);                                                    // approver differs from creator, editor and submitter
    }

    [PostgresFact]
    public async Task The_tax_rows_of_a_draft_change_only_while_it_is_a_draft_and_only_in_the_transaction_that_wrote_the_draft_row()
    {
        await PrepareMap();
        var id = Guid.NewGuid();
        Assert.Null((await Tx(DraftSql(id, Admin.Id), TaxSql(DraftTax.Table, id, TaxA, 1, InTax))).State);                                     // inserted with the draft row
        Assert.Equal(Guard, (await Tx(TaxSql(DraftTax.Table, id, TaxB, 2, null))).State);                                                      // the draft row was not written in this transaction
        Assert.Null((await Tx(Touch(id), TaxSql(DraftTax.Table, id, TaxB, 2, null))).State);
        Assert.Equal(Guard, (await Tx(Touch(id), $"UPDATE {DraftTax.Table} SET {DraftTax.TaxId} = '{TaxB}' WHERE {DraftTax.DraftId} = '{id}' AND {DraftTax.TaxId} = '{TaxA}'")).State);   // a row keeps its tax
        Assert.Equal(Check, (await Tx(Touch(id), $"DELETE FROM {DraftTax.Table} WHERE {DraftTax.DraftId} = '{id}'", TaxSql(DraftTax.Table, id, TaxA, 3, InTax))).State);   // 3 (non-recoverable) is not in the closed set
        Assert.Equal(Check, (await Tx(Touch(id), $"DELETE FROM {DraftTax.Table} WHERE {DraftTax.DraftId} = '{id}'", TaxSql(DraftTax.Table, id, TaxA, 1, null))).State);   // recoverable needs the account
        Assert.Equal(Check, (await Tx(Touch(id), $"DELETE FROM {DraftTax.Table} WHERE {DraftTax.DraftId} = '{id}'", TaxSql(DraftTax.Table, id, TaxA, 2, InTax))).State);   // exempt carries none
        Assert.Equal(Guard, (await Tx(Submit(id, Admin.Id), $"DELETE FROM {DraftTax.Table} WHERE {DraftTax.DraftId} = '{id}'")).State);        // frozen once submitted
        Assert.Contains((await Tx($"TRUNCATE {DraftTax.Table}")).State, new[] { Guard, "0A000" });
    }

    /// <summary>A version written by owner SQL with the audit-event guard switched off for the transaction (the event cannot be forged), so the COMMIT-time guard and the tax guard can be judged on their own.</summary>
    private async Task<(string? State, string Message)> RawVersion(Func<Guid, IEnumerable<string>> taxes, string? hash = null, int taxCount = 1, Guid? grni = null, bool disableGuard = true, string[]? draftTaxSql = null)
    {
        var draft = Guid.NewGuid(); var version = Guid.NewGuid();
        var next = (await Count(Ver.Table)) + 1;
        var sqls = new List<string> { DraftSql(draft, Admin.Id, grni) };
        sqls.AddRange(draftTaxSql is { Length: > 0 } ? draftTaxSql.Select(s => s.Replace("@draft", draft.ToString())) : [TaxSql(DraftTax.Table, draft, TaxA, 1, InTax)]);
        sqls.AddRange([Submit(draft, Admin.Id), Approve(draft, Approver.Id)]);
        if (disableGuard) sqls.Add($"ALTER TABLE {Ver.Table} DISABLE TRIGGER {Ver.TrGuard}");
        sqls.Add($"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.Version}, {Ver.DraftId}, {Ver.Note}, {Ver.GrniAccountId}, {Ver.CreatedBy}, {Ver.LastEditedBy}, {Ver.SubmittedBy}, {Ver.SubmittedAtUtc}, {Ver.ApprovedBy}, {Ver.ApprovedAtUtc}, {Ver.TaxCount}, {Ver.ContentHash}, {Ver.AuditEventId}) " +
            $"VALUES ('{version}', {next}, '{draft}', NULL, '{grni ?? Grni}', '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', '{Ts}', '{Approver.Id}', '{Ts}', {taxCount}, '{hash ?? new string('a', 64)}', gen_random_uuid())");
        sqls.AddRange(taxes(version));
        sqls.Add("SET CONSTRAINTS ALL IMMEDIATE");
        if (disableGuard) sqls.Add($"ALTER TABLE {Ver.Table} ENABLE TRIGGER {Ver.TrGuard}");
        return await Tx([.. sqls]);
    }

    private string Hash(int version, params PurchaseTaxDeclarationView[] taxes) => PurchaseAccountingHash.Compute(version, null, Grni, null, null, taxes);

    [PostgresFact]
    public async Task The_commit_time_guard_refuses_a_wrong_hash_a_wrong_count_and_tax_rows_that_are_not_the_rows_of_the_approved_draft()
    {
        await PrepareMap();
        var row = new PurchaseTaxDeclarationView(TaxA, 1, InTax);
        var ok = Hash(1, row);
        Assert.Null((await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: ok)).State);                                        // control: right hash, right row
        Assert.Equal(Guard, (await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: new string('b', 64))).State);              // the stored hash is not the hash of the content
        Assert.Equal(Guard, (await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: Hash(2, row), taxCount: 2)).State);        // wrong count
        Assert.Equal(Guard, (await RawVersion(v => [], hash: Hash(2, row))).State);                                                            // a version without the draft's tax row
        Assert.Equal(Guard, (await RawVersion(v => [TaxSql(VerTax.Table, v, TaxB, 2, null)], hash: Hash(2, new PurchaseTaxDeclarationView(TaxB, 2, null)))).State);   // a row that is not the draft's row
        Assert.Equal(Guard, (await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax2)], hash: Hash(2, new PurchaseTaxDeclarationView(TaxA, 1, InTax2)))).State);   // same tax, other account than the draft's
    }

    [PostgresFact]
    public async Task The_tax_row_guard_refuses_an_account_that_breaks_a_rule_an_account_equal_to_a_header_account_and_an_inactive_tax()
    {
        await PrepareMap();
        var inventory = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '1301'");
        async Task<(string? State, string Message)> WithAccount(Guid account, Guid? tax = null)
        {
            var t = tax ?? TaxA;
            var row = new PurchaseTaxDeclarationView(t, 1, account);
            return await RawVersion(v => [TaxSql(VerTax.Table, v, t, 1, account)], hash: Hash(1, row), draftTaxSql: [TaxSql(DraftTax.Table, Guid.Empty, t, 1, account).Replace(Guid.Empty.ToString(), "@draft")]);
        }
        Assert.Null((await WithAccount(InTax)).State);                                                                                         // control
        var r1 = await WithAccount(inventory);
        Assert.Equal((Guard, "account_is_inventory"), (r1.State, r1.Message));
        var r2 = await WithAccount(Grni);
        Assert.Equal((Guard, "accounts_must_differ"), (r2.State, r2.Message));                                                                 // an input tax account is never the GRNI account of its own version
        var r3 = await WithAccount(Guid.NewGuid());
        Assert.Contains(r3.State, new[] { "23503" });                                                                                          // the foreign key to the chart
        await Sql($"UPDATE {TD.Table} SET {TD.IsActive} = false, {TD.Revision} = {TD.Revision} + 1, {TD.UpdatedAtUtc} = now() WHERE {TD.Id} = '{TaxB}'");
        var r4 = await WithAccount(InTax, TaxB);
        Assert.Equal((Guard, "tax_not_active"), (r4.State, r4.Message));
    }

    [PostgresFact]
    public async Task The_version_guard_refuses_a_header_account_that_breaks_a_rule_before_anything_else_is_judged()
    {
        await PrepareMap();
        var inventory = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '1301'");
        var r = await RawVersion(v => [], taxCount: 0, grni: inventory, disableGuard: false, hash: PurchaseAccountingHash.Compute(1, null, inventory, null, null, []), draftTaxSql: ["SELECT 1"]);
        Assert.Equal((Guard, "account_is_inventory"), (r.State, r.Message));
        var r2 = await RawVersion(v => [], taxCount: 0, disableGuard: false, hash: Hash(1), draftTaxSql: ["SELECT 1"]);
        Assert.Equal((Guard, "a version names its approval audit event"), (r2.State, r2.Message));                                            // a clean mapping then fails only on the missing (forged) audit event
        Assert.Equal(0L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task H1_an_approved_version_never_gains_an_unapproved_tax_row_neither_after_an_early_constraint_check_nor_through_a_forged_transaction_id()
    {
        await PrepareMap();
        // (a) SET CONSTRAINTS ALL IMMEDIATE fires the commit check right after the version insert; a row added afterwards is refused by the row guard (it is not a row of the approved draft)
        var noTaxes = await RawVersion(v => ["SET CONSTRAINTS ALL IMMEDIATE", TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: Hash(1), taxCount: 0, draftTaxSql: ["SELECT 1"]);
        Assert.Equal((Guard, "a version tax row is a row of its approved draft"), (noTaxes.State, noTaxes.Message));
        // a row of the draft beyond the counted rows is refused too
        var row = new PurchaseTaxDeclarationView(TaxA, 1, InTax);
        var surplus = await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: Hash(1), taxCount: 0);
        Assert.Equal(Guard, surplus.State);
        Assert.Null((await RawVersion(v => [TaxSql(VerTax.Table, v, TaxA, 1, InTax)], hash: Hash(1, row))).State);   // control: the counted row of the draft
        // (b) a version written with a future transaction id is refused by the version guard before anything else
        var draft = Guid.NewGuid();
        var future = await Tx(DraftSql(draft, Admin.Id), Submit(draft, Admin.Id), Approve(draft, Approver.Id),
            $"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.Version}, {Ver.DraftId}, {Ver.GrniAccountId}, {Ver.CreatedBy}, {Ver.LastEditedBy}, {Ver.SubmittedBy}, {Ver.SubmittedAtUtc}, {Ver.ApprovedBy}, {Ver.ApprovedAtUtc}, {Ver.TaxCount}, {Ver.ContentHash}, {Ver.AuditEventId}, {Ver.TxId}) " +
            $"VALUES (gen_random_uuid(), 2, '{draft}', '{Grni}', '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', '{Ts}', '{Approver.Id}', '{Ts}', 0, '{new string('a', 64)}', gen_random_uuid(), txid_current() + 1000000)");
        Assert.Equal((Guard, "a version carries the id of the transaction that writes it"), (future.State, future.Message));
    }

    [PostgresFact]
    public async Task Versions_and_their_tax_rows_are_append_only_even_for_the_owner_and_contiguity_and_the_draft_binding_are_enforced()
    {
        await PrepareMap();
        var v1 = await Approved(Full());
        foreach (var sql in new[] { $"UPDATE {Ver.Table} SET {Ver.Note} = 'x'", $"DELETE FROM {Ver.Table}", $"UPDATE {VerTax.Table} SET {VerTax.Recoverability} = 2", $"DELETE FROM {VerTax.Table}" }) Assert.Equal(Guard, (await Tx(sql)).State);
        Assert.Contains((await Tx($"TRUNCATE {Ver.Table}")).State, new[] { Guard, "0A000" });
        Assert.Contains((await Tx($"TRUNCATE {VerTax.Table}")).State, new[] { Guard, "0A000" });
        Assert.Equal(Guard, (await Tx(TaxSql(VerTax.Table, v1.Id, Guid.NewGuid(), 2, null))).State);                                            // a tax row is written only in the transaction that wrote its version
        var d = Guid.NewGuid();
        Assert.Equal(Guard, (await Tx(DraftSql(d, Admin.Id), $"INSERT INTO {Ver.Table} ({Ver.Id}, {Ver.Version}, {Ver.DraftId}, {Ver.GrniAccountId}, {Ver.CreatedBy}, {Ver.LastEditedBy}, {Ver.SubmittedBy}, {Ver.SubmittedAtUtc}, {Ver.ApprovedBy}, {Ver.ApprovedAtUtc}, {Ver.TaxCount}, {Ver.ContentHash}, {Ver.AuditEventId}) " +
            $"VALUES (gen_random_uuid(), 2, '{d}', '{Grni}', '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', '{Ts}', '{Approver.Id}', '{Ts}', 0, '{new string('a', 64)}', gen_random_uuid())")).State);   // the draft is not approved
        Assert.Equal(1L, await Count(Ver.Table));
    }

    [PostgresFact]
    public async Task Nothing_posts_no_journal_exists_and_no_table_holds_an_amount()
    {
        await PrepareMap();
        await Approved(Full());
        Assert.Equal(0L, await Count(JE.Table));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name IN ('{Draft.Table}', '{DraftTax.Table}', '{Ver.Table}', '{VerTax.Table}') AND data_type = 'numeric'"));   // no amount anywhere
    }
}

/// <summary>The runtime role (least privilege) uses the new tables without a missing grant and cannot rewrite history. Needs the real distinct PostgreSQL roles of the CI service.</summary>
public class PurchaseAccountingRuntimeRoleTests : PurchaseMappingTestBase
{
    protected override bool RolesRequired => true;

    private async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_runs_the_whole_lifecycle_through_the_guards_and_cannot_change_versions_or_delete_drafts()
    {
        await PrepareMap();
        await using var rt = await AsRuntime();
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        var v = await Approved(Full());                                                                                                        // the service connects as the runtime role: the rule function, the guards and the deferred hash trigger run under it
        Assert.Equal(1, v.Version);
        Assert.Equal("42501", await Try(rt, $"UPDATE {Ver.Table} SET {Ver.Note} = 'x'"));
        Assert.Equal("42501", await Try(rt, $"DELETE FROM {Ver.Table}"));
        Assert.Equal("42501", await Try(rt, $"TRUNCATE {Ver.Table}"));
        Assert.Equal("42501", await Try(rt, $"UPDATE {VerTax.Table} SET {VerTax.Recoverability} = 2"));
        Assert.Equal("42501", await Try(rt, $"DELETE FROM {VerTax.Table}"));
        Assert.Equal("42501", await Try(rt, $"DELETE FROM {Draft.Table}"));
        Assert.Equal("42501", await Try(rt, $"TRUNCATE {Draft.Table}"));
        Assert.Equal("42501", await Try(rt, $"TRUNCATE {DraftTax.Table}"));
    }
}
