using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using IV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;
using IG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingGroup;
using Kc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialIssueCounter;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5d (no migration; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, D-336 OQ-2, D-354): the inventory accounting SERVICE accepts, validates and returns the commercial issue counter account KC, with the SAME stable codes as the database guard of migration 0050; it REFUSES to set KC
/// while the COGS clearing is not composed in (production); and the pairing consistency <c>cogs_pairing_inconsistent</c> runs at version approval only under the flag and only when K or KC changes. Disposable cluster only.
/// </summary>
public abstract class InventoryAccountingClearingTestBase : CommercialAccountingTestBase
{
    protected ChartOfAccountsService Chart = null!;
    protected InventoryAccountingService On = null!;                      // the clearing composed in (test composition only)
    protected InventoryAccountingManagementService OnMgmt = null!;
    protected ICommercialDocumentTypeRegistry Pairs = null!;
    protected Guid Stock, Receipt, K;                                    // the version 1 of PrepareCa: 1301 asset, 2101 liability, 5101 expense (the issue counter K)
    protected const string Delivery = "zz_delivery", Invoice = "zz_invoice";

    protected async Task PrepareKc()
    {
        await PrepareCa();
        Chart = new ChartOfAccountsService(Resolver, Transactions, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Pairs = new CommercialDocumentTypeRegistry([Delivery, Invoice, T], [(Delivery, Invoice, CommercialLinkKind.Invoices)], null, [(Delivery, PhysicalRole.ExecutesAlways), (Invoice, PhysicalRole.ExecutesInDirectMode), (T, PhysicalRole.None)]);
        On = new InventoryAccountingService(Resolver, Transactions, Clock, new CommercialClearingOptions(true), Pairs);
        OnMgmt = new InventoryAccountingManagementService(Rbac, On);
        var v = await Acc.GetAsync(Company.Id);
        (Stock, Receipt, K) = (v.DefaultInventoryAccountId!.Value, v.ReceiptCounterAccountId!.Value, v.IssueCounterAccountId!.Value);
    }

    protected async Task<Guid> Make(string code, string type, bool group = false) { var r = await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, group, null, null)); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }

    protected async Task<Guid> ItemGroup(string code) { var r = await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput(code, "x", "Group " + code, null, null)); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }

    /// <summary>The current configuration as an input (every save is a complete version), with the given overrides.</summary>
    protected async Task<InventoryAccountingInput> Cfg(Guid? kc = null, Guid? issue = null, Guid? receipt = null, Guid? def = null, Guid? adj = null, Guid? obl = null, Guid? vari = null, params (Guid Group, Guid Account)[] groups) =>
        new(def ?? Stock, receipt ?? Receipt, issue ?? K, [.. groups.Select(g => new InventoryAccountingGroupInput(g.Group, g.Account))], null, adj, obl, vari, kc);

    protected async Task<long> Versions() => await Sql<long>($"SELECT count(*) FROM {IV.Table}");
    protected async Task<long> SavedEvents() => await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {InventoryAccountingAuditEvents.Saved}");
    protected static string[] Fields<T>(ConfigResult<T> r) { Assert.Equal(ConfigStatus.Invalid, r.Status); return [.. r.Fields!.Select(f => $"{f.Field}:{f.Code}")]; }

    protected const string KcField = "commercialIssueCounterAccountId";

    /// <summary>The same version, written by direct SQL as the database owner: nothing can bypass the deferred guard of migration 0050 (children after the version row).</summary>
    protected async Task<(string? State, string Message)> Guard(Guid? kc, Guid? issue = null, Guid? receipt = null, Guid? def = null, Guid? adj = null, Guid? obl = null, Guid? vari = null, params (Guid Group, Guid Account)[] groups)
    {
        var id = Guid.NewGuid();
        static string N(Guid? g) => g is { } v ? $"'{v}'" : "NULL";
        var no = await Sql<long>($"SELECT (COALESCE(max({IV.VersionNo}), 0) + 1)::bigint FROM {IV.Table}");
        var sqls = new List<string> { $"INSERT INTO {IV.Table} ({IV.Id}, {IV.VersionNo}, {IV.CreatedAtUtc}, {IV.CreatedBy}, {IV.DefaultAccountId}, {IV.ReceiptCounterAccountId}, {IV.IssueCounterAccountId}, {IV.GroupCount}, {IV.ContentHash}, {IV.AdjustmentCounterAccountId}, {IV.ObligationAccountId}, {IV.VarianceAccountId}, {Kc.AccountId}) " +
            $"VALUES ('{id}', {no}, now(), '{Admin.Id}', {N(def ?? Stock)}, {N(receipt ?? Receipt)}, {N(issue ?? K)}, {groups.Length}, '{new string('c', 64)}', {N(adj)}, {N(obl)}, {N(vari)}, {N(kc)})" };
        sqls.AddRange(groups.Select(g => $"INSERT INTO {IG.Table} ({IG.VersionId}, {IG.GroupId}, {IG.AccountId}) VALUES ('{id}', '{g.Group}', '{g.Account}')"));
        return await Tx([.. sqls]);
    }
}

public class InventoryAccountingClearingServiceTests : InventoryAccountingClearingTestBase
{
    [PostgresFact]
    public async Task With_the_flag_off_and_in_the_production_composition_KC_cannot_be_set_and_nothing_is_written()
    {
        await PrepareKc();
        var kc = await Make("1390", "asset");
        var before = (await Versions(), await SavedEvents());
        var production = new InventoryAccountingService(Resolver, Transactions, Clock);                       // a service built without options: the same default as the production flag (false)
        Assert.False(production.ClearingEnabled);
        Assert.False(new InventoryAccountingService(Resolver, Transactions, Clock, CommercialClearingOptions.Production, Pairs).ClearingEnabled);
        foreach (var svc in new[] { Acc, production, new InventoryAccountingService(Resolver, Transactions, Clock, new CommercialClearingOptions(false), Pairs) })
        {
            Assert.Equal([$"{KcField}:cogs_clearing_not_supported"], Fields(await svc.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(kc))));
            Assert.Equal([$"{KcField}:cogs_clearing_not_supported"], Fields(await svc.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(Guid.NewGuid()))));      // the flag is judged before anything else about the account
        }
        Assert.Equal(before, (await Versions(), await SavedEvents()));                                          // no version, no audit event
        Assert.Null((await Acc.GetAsync(Company.Id)).CommercialIssueCounterAccountId);
        // a save WITHOUT KC is exactly as before: a new version with KC null, the unchanged check still works
        var v2 = V(await Acc.SaveAsync(Admin.Id, Company.Id, 1, (await Cfg()) with { Note = "no kc" }));
        Assert.Equal((2, null), (v2.Version!.VersionNo, v2.CommercialIssueCounterAccountId));
        Assert.Equal(2, V(await Acc.SaveAsync(Admin.Id, Company.Id, 2, (await Cfg()) with { Note = "no kc" })).Version!.VersionNo);   // identical: nothing new
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {IV.Table} WHERE {Kc.AccountId} IS NOT NULL"));
    }

    [PostgresFact]
    public async Task Every_KC_refusal_of_the_service_has_the_same_stable_code_as_the_database_guard()
    {
        await PrepareKc();
        var group = await Make("1391", "asset", group: true);
        var inactive = await Make("1392", "asset");
        V(await Chart.DeactivateAsync(Admin.Id, Company.Id, inactive, 1));
        var revenue = Revenue;
        var usd = Guid.NewGuid();
        await Sql($"INSERT INTO {A.Table} ({A.Id}, {A.Code}, {A.NameEn}, {A.Type}, {A.Nature}, {A.Statement}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode}, {A.Revision}, {A.CreatedAtUtc}, {A.UpdatedAtUtc}) VALUES ('{usd}', '1393', 'usd', 1, 1, 1, false, true, 3, 'USD', 1, now(), now())");
        var assetK = await Make("1394", "asset"); var assetR = await Make("1395", "asset"); var assetAdj = await Make("1396", "asset"); var assetG = await Make("1397", "asset"); var assetV = await Make("1389", "asset");
        var g1 = await ItemGroup("KG1");
        var good = await Make("1398", "asset");

        // (expected code, KC, overrides of the other accounts): the service judges them with the flag ON; the database guard judges the identical version row at commit
        var cases = new (string Code, Guid Kc, Guid? Issue, Guid? Receipt, Guid? Def, Guid? Adj, Guid? Obl, Guid? Vari, (Guid, Guid)[] Groups)[]
        {
            ("kc_account_not_postable", group, null, null, null, null, null, null, []),
            ("kc_account_not_postable", inactive, null, null, null, null, null, null, []),
            ("kc_account_not_asset", revenue, null, null, null, null, null, null, []),
            ("kc_account_not_asset", Receipt, null, null, null, null, null, null, []),
            ("kc_account_currency_not_base", usd, null, null, null, null, null, null, []),
            ("kc_equals_issue_counter", assetK, assetK, null, null, null, null, null, []),
            ("kc_equals_receipt_counter", assetR, null, assetR, null, null, null, null, []),
            ("kc_equals_configured_account", Stock, null, null, null, null, null, null, []),                                  // the default inventory account
            ("kc_equals_configured_account", assetAdj, null, null, null, assetAdj, null, null, []),
            ("kc_equals_configured_account", assetV, null, null, null, null, null, assetV, []),                               // the variance account V
            ("kc_equals_inventory_account", assetG, null, null, null, null, null, null, [(g1, assetG)]),
        };
        foreach (var c in cases)
        {
            var input = await Cfg(c.Kc, c.Issue, c.Receipt, c.Def, c.Adj, c.Obl, c.Vari, c.Groups.Select(x => (x.Item1, x.Item2)).ToArray());
            var expected = c.Code;
            var service = Fields(await On.SaveAsync(Admin.Id, Company.Id, 1, input));
            Assert.Contains($"{KcField}:{expected}", service);
            var guard = await Guard(c.Kc, c.Issue, c.Receipt, c.Def, c.Adj, c.Obl, c.Vari, c.Groups.Select(x => (x.Item1, x.Item2)).ToArray());
            Assert.Equal(("P0001", expected), (guard.State, guard.Message));                                                 // the SAME stable code, raised by the deferred guard of 0050
        }
        Assert.Equal((1L, 1L), (await Versions(), await SavedEvents()));                                                    // every service refusal wrote nothing; every guard refusal rolled back
        // a not-found KC is a service refusal with the guard's code (the database answers with the foreign key instead)
        Assert.Contains($"{KcField}:kc_account_not_postable", Fields(await On.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(Guid.NewGuid()))));
        Assert.Contains($"{KcField}:kc_account_not_postable", Fields(await On.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(Guid.Empty))));
        Assert.Equal("23503", (await Guard(Guid.NewGuid())).State);
        // the accepted configuration is accepted by BOTH
        Assert.Equal((null, ""), await Guard(good));
        Assert.Equal(2L, await Versions());
        var saved = V(await On.SaveAsync(Admin.Id, Company.Id, 2, await Cfg(good)));
        Assert.Equal((3, good), (saved.Version!.VersionNo, saved.CommercialIssueCounterAccountId));
    }

    [PostgresFact]
    public async Task KC_equal_to_a_cogs_account_is_judged_by_the_shared_rule_and_a_valid_KC_round_trips_with_audit_hash_and_concurrency()
    {
        await PrepareKc();
        // KC equal to a COGS account C: UNREACHABLE through the service today (C must be an expense account, KC an asset account, so the class refusal comes first); the fail-closed rule is judged by the shared function itself
        var assetK = await Make("1401", "asset");
        var other = await Make("1402", "asset");
        var row = new InventoryAccountingService.AccountRow(assetK, (int)AccountType.Asset, false, true, (int)AccountCurrencyPolicy.Base, null);
        Assert.Equal("kc_equals_cogs_account", InventoryAccountingService.KcRefusal(await Cfg(assetK, issue: other), assetK, new Dictionary<Guid, Guid>(), row, "JOD", [assetK]));
        Assert.Null(InventoryAccountingService.KcRefusal(await Cfg(assetK, issue: other), assetK, new Dictionary<Guid, Guid>(), row, "JOD", [Cogs]));
        Assert.Equal(1L, await Versions());
        // a valid KC: stored, returned, audited, part of the hash; the same save again is a no-op; a stale version is a conflict
        var kc = await Make("1403", "asset");
        var before = await SavedEvents();
        var v2 = V(await On.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(kc, issue: other)));
        Assert.Equal((2, kc, other), (v2.Version!.VersionNo, v2.CommercialIssueCounterAccountId, v2.IssueCounterAccountId));
        Assert.Equal(kc, (await On.GetAsync(Company.Id)).CommercialIssueCounterAccountId);
        Assert.Equal(kc, (await On.GetAsync(Company.Id, 2)).CommercialIssueCounterAccountId);
        Assert.Null((await On.GetAsync(Company.Id, 1)).CommercialIssueCounterAccountId);                                      // earlier versions untouched
        Assert.Equal(before + 1, await SavedEvents());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {InventoryAccountingAuditEvents.Saved} AND {Audit_.Detail} LIKE '%commercialIssueCounter={kc}%'"));
        Assert.NotEqual((await On.GetAsync(Company.Id, 1)).Version!.ContentHash, v2.Version.ContentHash);
        Assert.Equal(2, V(await On.SaveAsync(Admin.Id, Company.Id, 2, await Cfg(kc, issue: other))).Version!.VersionNo);   // unchanged
        Assert.Equal(before + 1, await SavedEvents());
        var stale = await On.SaveAsync(Admin.Id, Company.Id, 1, (await Cfg(kc, issue: other)) with { Note = "stale" });
        Assert.Equal((ConfigStatus.PreconditionFailed, "accounting_version_conflict"), (stale.Status, stale.Code));
        Assert.Equal(ConfigStatus.PreconditionRequired, (await On.SaveAsync(Admin.Id, Company.Id, null, await Cfg(kc, issue: other))).Status);
        // removing KC later is an ordinary new version (nothing refuses it because of the clearing)
        var v3 = V(await On.SaveAsync(Admin.Id, Company.Id, 2, await Cfg(null, issue: other)));
        Assert.Equal((3, null), (v3.Version!.VersionNo, v3.CommercialIssueCounterAccountId));
    }

    [PostgresFact]
    public async Task The_permission_is_the_existing_configure_permission_and_a_denied_user_changes_nothing()
    {
        await PrepareKc();
        var kc = await Make("1410", "asset");
        var before = (await Versions(), await SavedEvents());
        Refused(await OnMgmt.SaveAsync(Submitter.Id, Company.Id, 1, await Cfg(kc)), ConfigStatus.Forbidden, "forbidden");        // holds no inventory accounting permission
        var (viewer, _) = await Member([PermissionCatalog.Codes.InventoryAccountingView], ScopeKind.Company, null);
        Refused(await OnMgmt.SaveAsync(viewer.Id, Company.Id, 1, await Cfg(kc)), ConfigStatus.Forbidden, "forbidden");           // view is not enough
        Assert.Equal(before, (await Versions(), await SavedEvents()));
        Assert.True(OnMgmt.ClearingEnabled);
        Assert.Equal(kc, V(await OnMgmt.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(kc))).CommercialIssueCounterAccountId);   // the administrator preset holds it: no new permission exists
        Assert.Equal(kc, V(await OnMgmt.GetAsync(viewer.Id, Company.Id)).CommercialIssueCounterAccountId);                     // a viewer reads it
    }

    private static T Ok<T>(ConfigResult<T> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code} {string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}"); return r.Value!; }
    private static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));
}

public class InventoryAccountingPairingTests : InventoryAccountingClearingTestBase
{
    private CommercialAccountingService PairedMapping() => new(Resolver, Transactions, Pairs, Clock);

    /// <summary>Approves ONE commercial accounting version under the paired registry: the delivery type declares C (the current K), the invoice type declares C only when asked.</summary>
    private async Task ApproveMapping(Guid cogs, bool invoiceDeclares)
    {
        var svc = PairedMapping();
        var lines = new[] { Line(Delivery, 2, unbilled: Unbilled, cogs: cogs), Line(Invoice, 1, cogs: invoiceDeclares ? cogs : null) };
        var d = V(await svc.CreateDraftAsync(Admin.Id, Company.Id, Input(lines)));
        var s = V(await svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        V(await svc.ApproveAsync(Approver.Id, Company.Id, d.Id, s.Revision));
    }

    [PostgresFact]
    public async Task With_the_flag_on_a_K_change_that_leaves_a_delivery_and_its_invoice_inconsistent_is_refused_and_with_the_flag_off_the_same_save_succeeds()
    {
        await PrepareKc();
        await ApproveMapping(K, invoiceDeclares: false);                                                                      // delivery C = K (5101), invoice none: consistent today (both "equal")
        var newK = await Make("5102", "expense");
        var before = (await Versions(), await SavedEvents());
        // flag ON: K moves, the delivery's C now DIFFERS from K while the invoice declares none: inconsistent, on the K field, nothing written
        Assert.Equal(["issueCounterAccountId:cogs_pairing_inconsistent"], Fields(await On.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(issue: newK))));
        Assert.Equal(before, (await Versions(), await SavedEvents()));
        // flag OFF (production composition and an explicit false): the pairing check CANNOT refuse this configuration, the save is accepted exactly as before this slice
        var off = new InventoryAccountingService(Resolver, Transactions, Clock, new CommercialClearingOptions(false), Pairs);
        Assert.Equal(2, V(await off.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(issue: newK))).Version!.VersionNo);
    }

    [PostgresFact]
    public async Task The_pairing_check_runs_only_when_K_or_KC_changes_and_a_consistent_pair_or_no_pair_never_refuses()
    {
        await PrepareKc();
        await ApproveMapping(K, invoiceDeclares: false);
        var kc = await Make("1420", "asset");
        // K unchanged, only the note changes: not checked (a pair that would be inconsistent under another K is irrelevant)
        Assert.Equal(2, V(await On.SaveAsync(Admin.Id, Company.Id, 1, (await Cfg()) with { Note = "note only" })).Version!.VersionNo);
        // KC changes with K unchanged: the check runs on the unchanged K, where delivery and invoice are consistent
        Assert.Equal(3, V(await On.SaveAsync(Admin.Id, Company.Id, 2, await Cfg(kc))).Version!.VersionNo);
        // both types declare C (= the current K), then K moves: both now differ from the new K, so the pair is consistent
        await ApproveMapping(K, invoiceDeclares: true);
        var newK = await Make("5103", "expense");
        Assert.Equal(4, V(await On.SaveAsync(Admin.Id, Company.Id, 3, await Cfg(kc, issue: newK))).Version!.VersionNo);
        // removing K while a C is declared: the judge reports the unknown counter (field of K)
        Assert.Equal(["issueCounterAccountId:cogs_issue_counter_unknown"], Fields(await On.SaveAsync(Admin.Id, Company.Id, 4, (await Cfg(kc)) with { IssueCounterAccountId = null })));
        // no registry (production wiring) or no pair: nothing to judge
        var noRegistry = new InventoryAccountingService(Resolver, Transactions, Clock, new CommercialClearingOptions(true), null);
        Assert.Equal(5, V(await noRegistry.SaveAsync(Admin.Id, Company.Id, 4, await Cfg(kc, issue: K))).Version!.VersionNo);
    }

    [PostgresFact]
    public async Task Without_any_pair_or_mapping_the_pairing_check_cannot_refuse_any_configuration_possible_today()
    {
        await PrepareKc();
        // today's reachable states: no mapping at all, or a mapping whose every C equals K and a registry without delivery/invoice pairs; K moving or KC unset never refuses
        var newK = await Make("5104", "expense");
        Assert.Equal(2, V(await On.SaveAsync(Admin.Id, Company.Id, 1, await Cfg(issue: newK))).Version!.VersionNo);          // flag ON, no mapping
        await Approved(Line(cogs: newK));                                                                                     // the test type has no pair
        var third = await Make("5105", "expense");
        Assert.Equal(3, V(await On.SaveAsync(Admin.Id, Company.Id, 2, await Cfg(issue: third))).Version!.VersionNo);         // flag ON, C != new K, no paired type: judged nothing
        Assert.Null(InventoryAccountingService.PairingRefusal(new CommercialDocumentTypeRegistry([T], null, null, [(T, PhysicalRole.None)]), [], third));
        Assert.Null(InventoryAccountingService.PairingRefusal(Pairs, [], null));                                                // no mapping: delivery none, invoice none
    }

}

public class InventoryAccountingClearingApiTests : InventoryAccountingTestBase
{
    private const string Base = "/api/v1/company/inventory/accounting";

    [PostgresFact]
    public async Task The_production_API_hides_the_clearing_flag_returns_a_null_KC_and_refuses_to_set_it()
    {
        await StartApi();
        await PrepareAccounting();
        var cookie = await SignIn(Admin);
        var kc = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1380", null, "حساب", "Account 1380", "asset", null, false, null, null))).Id;
        var first = await Send(HttpMethod.Get, Base, cookie: cookie);
        Assert.False(first.Json.GetProperty("clearingEnabled").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, first.Json.GetProperty("configuration").GetProperty("commercialIssueCounterAccountId").ValueKind);
        var body = new { defaultInventoryAccountId = Stock.Id, receiptCounterAccountId = Goods.Id, issueCounterAccountId = Cogs.Id, groups = Array.Empty<object>(), note = "x", commercialIssueCounterAccountId = kc };
        var refused = await Send(HttpMethod.Put, Base, body, cookie, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("cogs_clearing_not_supported", refused.Json.ToString());
        Assert.Equal(0L, await Rows(CompanySchema.InventoryAccountingVersion.Table));
        var plain = new { defaultInventoryAccountId = Stock.Id, receiptCounterAccountId = Goods.Id, issueCounterAccountId = Cogs.Id, groups = Array.Empty<object>(), note = "x" };
        var ok = await Send(HttpMethod.Put, Base, plain, cookie, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.OK, ok.Status);                                                                              // without KC the API behaves as before
        Assert.Equal(System.Text.Json.JsonValueKind.Null, ok.Json.GetProperty("commercialIssueCounterAccountId").ValueKind);
        var (viewer, _) = await Member([PermissionCatalog.Codes.InventoryAccountingView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Put, Base, body, await SignIn(viewer), ifMatch: "\"1\"")).Status);   // permission denied before the flag is even judged
    }
}
