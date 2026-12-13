using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.19 (cheque register) and 3.17 (open items, ageing) READ slices: the authorized read services over the merged inert data. Proven here: the BRANCH-scoped permissions (company-wide, one branch, none, another permission,
/// a company the caller does not belong to), no leakage of another branch in lists, totals, ageing or detail, bounded pagination, exact decimals, deterministic order, ageing bucket exactness at the boundaries, and that no read writes.
/// The permissions are in no preset, so the holders are created by direct role rows (the pattern of PurchaseAccountingMappingTests). Disposable cluster only.
/// </summary>
public class ChequeReceivablesReadTests : CommercialTestBase
{
    private ChequeRegisterService Reg = null!;
    private ChequeReadService Svc = null!;
    private Guid b1, b2, partyA, partyB;
    private int holders, seq, keyN;

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"rdholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"rdrole{n}", [PermissionCatalog.Codes.ConfigView]);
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

    // ------------------------------------------------------------------ cheques

    private async Task PrepareCheques(DateTimeOffset? now = null)
    {
        await Prepare();
        Reg = new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        Svc = new ChequeReadService(Rbac, Resolver, Clock);
        b1 = await NewBranchId("RC1"); b2 = await NewBranchId("RC2"); partyA = await NewCustomerId("RCA"); partyB = await NewCustomerId("RCB");
    }

    private async Task<ChequeView> Cheque(Guid branch, Guid party, DateOnly due, decimal amount = 10m, ChequeDirection dir = ChequeDirection.Incoming, string cur = "JOD")
    {
        var n = ++seq;
        return Ok(await Reg.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(dir, branch, "National Bank", $"RD-{n:0000}", party, cur, amount, new DateOnly(2026, 1, 1), due, $"rd-reg-key-{n:0000}")));
    }

    private async Task<ChequeView> Move(ChequeView c, ChequeState s) =>
        Ok(await Reg.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, new ChequeTransitionInput(s, null, $"rd-trn-key-{++keyN:0000}"))).Cheque;

    private static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string? code = null) { Assert.Equal(status, r.Status); if (code is not null) Assert.Equal(code, r.Code); }

    [PostgresFact]
    public async Task Cheque_reads_are_branch_scoped_with_no_leakage_in_lists_totals_due_soon_and_detail()
    {
        await PrepareCheques();
        var c1 = await Cheque(b1, partyA, new DateOnly(2026, 7, 1)); var c2 = await Cheque(b1, partyA, new DateOnly(2026, 7, 2)); var c3 = await Cheque(b2, partyB, new DateOnly(2026, 7, 1));
        var all = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Branch, b1);
        var only2 = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Branch, b2);
        var other = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);       // another read permission is not enough
        var asOf = new DateOnly(2026, 6, 28);

        Refused(await Svc.ListAsync(Admin.Id, Company.Id, new ChequeListQuery()), ConfigStatus.Forbidden, "forbidden");          // the administrator preset holds neither code
        Refused(await Svc.ListAsync(other.Id, Company.Id, new ChequeListQuery()), ConfigStatus.Forbidden);
        Refused(await Svc.DueSoonAsync(other.Id, Company.Id, asOf, 7, null, null, 0, 50), ConfigStatus.Forbidden);
        Refused(await Svc.GetAsync(other.Id, Company.Id, c1.Id), ConfigStatus.Forbidden);
        Refused(await Svc.ListAsync(other.Id, Company.Id, new ChequeListQuery(Limit: 0)), ConfigStatus.Forbidden);                 // L-6: permission before parameter validation (403, never 400)
        Refused(await Svc.DueSoonAsync(other.Id, Company.Id, asOf, -5, null, null, 0, 50), ConfigStatus.Forbidden);
        Assert.False(await Svc.CanViewAsync(other.Id, Company.Id)); Assert.False(await Svc.CanViewAsync(Admin.Id, Company.Id));
        Assert.True(await Svc.CanViewAsync(all.Id, Company.Id));
        Refused(await Svc.ListAsync(all.Id, Guid.NewGuid(), new ChequeListQuery()), ConfigStatus.Forbidden);                       // a company the caller does not belong to: no grant, no read

        var page = Ok(await Svc.ListAsync(all.Id, Company.Id, new ChequeListQuery()));
        Assert.Equal(3, page.Total); Assert.Equal(new[] { c1.Id, c3.Id, c2.Id }.Order().ToArray(), page.Items.Select(x => x.Id).Order().ToArray());
        var p1 = Ok(await Svc.ListAsync(only1.Id, Company.Id, new ChequeListQuery()));
        Assert.Equal(2, p1.Total); Assert.All(p1.Items, x => Assert.Equal(b1, x.BranchId));                                         // the total never counts the hidden branch
        var p2 = Ok(await Svc.ListAsync(only2.Id, Company.Id, new ChequeListQuery()));
        Assert.Equal([c3.Id], p2.Items.Select(x => x.Id)); Assert.Equal(1, p2.Total);
        Assert.Empty(Ok(await Svc.ListAsync(only2.Id, Company.Id, new ChequeListQuery(BranchId: b1))).Items);                     // asking for the hidden branch by filter gives nothing, not a refusal that reveals it
        Assert.Equal(0, Ok(await Svc.ListAsync(only2.Id, Company.Id, new ChequeListQuery(BranchId: b1))).Total);
        Assert.Empty(Ok(await Svc.ListAsync(only2.Id, Company.Id, new ChequeListQuery(PartyId: partyA))).Items);

        Assert.Equal(2, Ok(await Svc.DueSoonAsync(only1.Id, Company.Id, asOf, 7, null, null, 0, 50)).Total);
        Assert.Equal(1, Ok(await Svc.DueSoonAsync(only2.Id, Company.Id, asOf, 7, null, null, 0, 50)).Total);

        Assert.Equal(c1.Id, Ok(await Svc.GetAsync(only1.Id, Company.Id, c1.Id)).Cheque.Id);
        Refused(await Svc.GetAsync(only1.Id, Company.Id, c3.Id), ConfigStatus.NotFound, "cheque_not_found");                     // another branch answers exactly like an unknown id
        Refused(await Svc.GetAsync(only1.Id, Company.Id, Guid.NewGuid()), ConfigStatus.NotFound, "cheque_not_found");
        Assert.Equal(c3.Id, Ok(await Svc.GetAsync(all.Id, Company.Id, c3.Id)).Cheque.Id);
    }

    [PostgresFact]
    public async Task Cheque_pagination_is_bounded_ordered_by_due_date_and_reports_the_exact_total()
    {
        await PrepareCheques();
        var due = new DateOnly(2026, 8, 1);
        var made = new List<ChequeView>();
        foreach (var i in new[] { 4, 1, 3, 0, 2 }) made.Add(await Cheque(b1, partyA, due.AddDays(i)));          // registered out of order
        var viewer = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var expected = made.OrderBy(c => c.DueDate).Select(c => c.Id).ToArray();

        var first = Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Limit: 2)));
        var second = Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Offset: 2, Limit: 2)));
        var third = Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Offset: 4, Limit: 2)));
        Assert.Equal(expected, first.Items.Concat(second.Items).Concat(third.Items).Select(x => x.Id).ToArray());        // pages join without gap or overlap
        Assert.All(new[] { first, second, third }, p => Assert.Equal(5, p.Total));
        Assert.Single(third.Items);
        var beyond = Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Offset: 50, Limit: 2)));
        Assert.Empty(beyond.Items); Assert.Equal(5, beyond.Total);                                                  // a page past the end still tells the total
        Assert.Equal("limit", (await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Limit: 201))).Fields![0].Field);
        Assert.Equal("limit", (await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Limit: 0))).Fields![0].Field);
        Assert.Equal("offset", (await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Offset: -1))).Fields![0].Field);
        Assert.Equal(200, Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(Limit: 200))).Limit);
        Assert.Equal(3, Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery(DueFrom: due.AddDays(1), DueTo: due.AddDays(3)))).Total);   // inclusive range
    }

    [PostgresFact]
    public async Task Due_soon_lists_only_open_cheques_up_to_the_inclusive_horizon_with_overdue_ones_negative_and_exact_amounts()
    {
        await PrepareCheques();
        var asOf = new DateOnly(2026, 9, 10);
        var overdue = await Cheque(b1, partyA, asOf.AddDays(-3), 0.000001m);
        var today = await Cheque(b1, partyA, asOf, 123456789012.345678m);
        var edge = await Cheque(b1, partyA, asOf.AddDays(7), 5m, ChequeDirection.Outgoing);
        var beyond = await Cheque(b1, partyA, asOf.AddDays(8));
        var cancelled = await Move(await Cheque(b1, partyA, asOf.AddDays(1)), ChequeState.Cancelled);
        var collected = await Move(await Move(await Cheque(b1, partyA, asOf.AddDays(2)), ChequeState.Deposited), ChequeState.Collected);
        var deposited = await Move(await Cheque(b1, partyA, asOf.AddDays(4)), ChequeState.Deposited);                          // deposited is still open
        var viewer = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);

        var due = Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, 7, null, null, 0, 50));
        Assert.Equal(asOf.AddDays(7), due.Horizon); Assert.Equal(4, due.Total);
        Assert.Equal([overdue.Id, today.Id, deposited.Id, edge.Id], due.Items.Select(x => x.Cheque.Id));                              // ordered by due date
        Assert.Equal([-3, 0, 4, 7], due.Items.Select(x => x.DaysToDue));
        Assert.Equal(0.000001m, due.Items[0].Cheque.Amount); Assert.Equal(123456789012.345678m, due.Items[1].Cheque.Amount);     // exact decimals, no float
        Assert.DoesNotContain(due.Items, x => x.Cheque.Id == beyond.Id || x.Cheque.Id == collected.Id || x.Cheque.Id == cancelled.Id);
        Assert.Equal([edge.Id], Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, 7, null, ChequeDirection.Outgoing, 0, 50)).Items.Select(x => x.Cheque.Id));
        Assert.Single(Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, 0, null, null, 0, 1)).Items);          // days = 0: today and overdue, page of one
        Assert.Equal(2, Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, 0, null, null, 0, 50)).Total);
        Assert.Equal("days", (await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, 367, null, null, 0, 50)).Fields![0].Field);
        Assert.Equal("days", (await Svc.DueSoonAsync(viewer.Id, Company.Id, asOf, -1, null, null, 0, 50)).Fields![0].Field);
        Assert.Equal(DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime), Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, null, null, null, null, 0, 50)).AsOf);   // default: today
        var detail = Ok(await Svc.GetAsync(viewer.Id, Company.Id, deposited.Id));
        Assert.Single(detail.Transitions); Assert.Equal(ChequeState.Deposited, detail.Transitions[0].ToState);
    }

    [PostgresFact]
    public async Task Cheque_reads_write_nothing()
    {
        await PrepareCheques();
        await Cheque(b1, partyA, new DateOnly(2026, 7, 1));
        var viewer = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var before = await Sql<string>("SELECT string_agg(c.relname || ':' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text, ',' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r'");
        Ok(await Svc.ListAsync(viewer.Id, Company.Id, new ChequeListQuery())); Ok(await Svc.DueSoonAsync(viewer.Id, Company.Id, null, null, null, null, 0, 50));
        Refused(await Svc.ListAsync(Admin.Id, Company.Id, new ChequeListQuery()), ConfigStatus.Forbidden);
        Assert.Equal(before, await Sql<string>("SELECT string_agg(c.relname || ':' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text, ',' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r'"));
    }

    // ------------------------------------------------------------------ receivables

    private sealed class Types(IReadOnlyCollection<string> receivable, IReadOnlyCollection<string> payable) : IReceivableDocumentTypes
    {
        public IReadOnlyCollection<string> Receivable { get; } = receivable;
        public IReadOnlyCollection<string> Payable { get; } = payable;
    }

    private Task SetSeal(string due, string terms) => Sql($@"CREATE OR REPLACE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
            IF OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3 THEN NEW.{DD.DueDate} := {due.Replace("{Date}", "NEW." + CD.DocumentDate)}; NEW.{DD.TermsDaysSealed} := {terms}; END IF; RETURN NEW; END; $$;");

    private ReceivablesReadService Recv(IReceivableDocumentTypes? types = null) =>
        new(Rbac, new OpenItemReader(Resolver, new AllocationOpenItemAllocations(Resolver)), types ?? new Types([CommercialTestType.Name], [CommercialTestType.Other]));

    [PostgresFact]
    public async Task Open_items_and_ageing_are_branch_scoped_exact_inert_without_types_and_write_nothing()
    {
        await Prepare();
        b1 = await NewBranchId("RV1"); b2 = await NewBranchId("RV2"); partyA = await NewCustomerId("RVA"); partyB = await NewCustomerId("RVB");
        var (item, unit) = await NewItemAndUnit("RV1"); var approver = await NewApprover();
        await Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");
        await SetSeal("{Date} + 30", "30");
        var d1 = await NewApproved(b1, partyA, "rv-doc-0001", approver, CommercialTestType.Name, (item, unit, 2m));            // due 2026-07-15
        await SetSeal("{Date} + 90", "90");
        var d2 = await NewApproved(b1, partyA, "rv-doc-0002", approver, CommercialTestType.Name, (item, unit, 3m));            // due 2026-09-13
        await SetSeal("NULL", "NULL");
        var d3 = await NewApproved(b2, partyB, "rv-doc-0003", approver, CommercialTestType.Name, (item, unit, 5m));            // no due date, the other branch
        await SetSeal("{Date} + 30", "30");
        var d4 = await NewApproved(b2, partyB, "rv-doc-0004", approver, CommercialTestType.Other, (item, unit, 7m));           // payable, the other branch
        await NewDraft(b1, partyA, item, unit, "rv-draft-0001");                                                                // a draft is never an open item
        var g1 = d1.TotalGross!.Value; var g2 = d2.TotalGross!.Value; var g3 = d3.TotalGross!.Value; var g4 = d4.TotalGross!.Value;
        var all = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Branch, b1);
        var only2 = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Branch, b2);
        var cheques = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var svc = Recv();
        var docsBefore = await DocCount();
        var footprint = await Sql<string>("SELECT string_agg(c.relname || ':' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text, ',' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r'");

        // permission and input gates
        Refused(await svc.OpenItemsAsync(Admin.Id, Company.Id, "receivable", null, null, 0, 50), ConfigStatus.Forbidden, "forbidden");
        Refused(await svc.OpenItemsAsync(cheques.Id, Company.Id, "receivable", null, null, 0, 50), ConfigStatus.Forbidden);
        Refused(await svc.AgeingAsync(cheques.Id, Company.Id, "receivable", new DateOnly(2026, 8, 20), null, null, null), ConfigStatus.Forbidden);
        Refused(await svc.OpenItemsAsync(all.Id, Guid.NewGuid(), "receivable", null, null, 0, 50), ConfigStatus.Forbidden);
        Assert.Equal("kind", (await svc.OpenItemsAsync(all.Id, Company.Id, "other", null, null, 0, 50)).Fields![0].Field);
        Assert.Equal("kind", (await svc.AgeingAsync(all.Id, Company.Id, null, new DateOnly(2026, 8, 20), null, null, null)).Fields![0].Field);
        Assert.Equal("limit", (await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 0, 201)).Fields![0].Field);
        Assert.Equal("offset", (await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, -1, 50)).Fields![0].Field);
        Assert.Equal("buckets", (await svc.AgeingAsync(all.Id, Company.Id, "receivable", new DateOnly(2026, 8, 20), [60, 30], null, null)).Fields![0].Field);
        Assert.Equal("buckets", (await svc.AgeingAsync(all.Id, Company.Id, "receivable", new DateOnly(2026, 8, 20), [], null, null)).Fields![0].Field);

        // open items: company-wide sees every receivable, due date first and no due date last, exact amounts; payables are a separate kind
        var items = Ok(await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 0, 50));
        Assert.Equal([d1.Id, d2.Id, d3.Id], items.Items.Select(x => x.DocumentId)); Assert.Equal(3, items.Total);
        Assert.Equal([g1, g2, g3], items.Items.Select(x => x.Amount)); Assert.Equal([g1, g2, g3], items.Items.Select(x => x.OpenAmount));
        Assert.Equal([new DateOnly(2026, 7, 15), new DateOnly(2026, 9, 13), default], [.. items.Items.Select(x => x.DueDate ?? default)]);
        Assert.Equal([d4.Id], Ok(await svc.OpenItemsAsync(all.Id, Company.Id, "payable", null, null, 0, 50)).Items.Select(x => x.DocumentId));
        var page2 = Ok(await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 1, 1));
        Assert.Equal([d2.Id], page2.Items.Select(x => x.DocumentId)); Assert.Equal(3, page2.Total);
        Assert.Equal([d3.Id], Ok(await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", partyB, null, 0, 50)).Items.Select(x => x.DocumentId));

        // branch scope: no leakage of the other branch into lists, totals, filters or ageing
        Assert.Equal([d1.Id, d2.Id], Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 0, 50)).Items.Select(x => x.DocumentId));
        Assert.Equal(2, Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 0, 1)).Total);
        Assert.Equal([d3.Id], Ok(await svc.OpenItemsAsync(only2.Id, Company.Id, "receivable", null, null, 0, 50)).Items.Select(x => x.DocumentId));
        Assert.Empty(Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "payable", null, null, 0, 50)).Items);
        Assert.Empty(Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, b2, 0, 50)).Items);

        // ageing as of 2026-08-20: d1 is 36 days late (31-60), d2 is not due, d3 has no due date and is never aged
        var asOf = new DateOnly(2026, 8, 20);
        var full = Ok(await svc.AgeingAsync(all.Id, Company.Id, "receivable", asOf, null, null, null)).Report;
        var tot = Assert.Single(full.CurrencyTotals);
        Assert.Equal(new[] { g2, 0m, g1, 0m, 0m }, tot.Buckets.ToArray()); Assert.Equal(g3, tot.NoDueDate); Assert.Equal(g1 + g2 + g3, tot.Total);
        Assert.Equal(2, full.Rows.Count);
        var a1 = Ok(await svc.AgeingAsync(only1.Id, Company.Id, "receivable", asOf, null, null, null)).Report;
        Assert.Equal(new[] { g2, 0m, g1, 0m, 0m }, Assert.Single(a1.CurrencyTotals).Buckets.ToArray()); Assert.Equal(0m, a1.CurrencyTotals[0].NoDueDate);   // the other branch's undated document is not in the totals
        var a2 = Ok(await svc.AgeingAsync(only2.Id, Company.Id, "receivable", asOf, null, null, null)).Report;
        Assert.Equal(g3, Assert.Single(a2.CurrencyTotals).NoDueDate); Assert.All(a2.CurrencyTotals[0].Buckets, b => Assert.Equal(0m, b));
        Assert.Equal(g4, Assert.Single(Ok(await svc.AgeingAsync(all.Id, Company.Id, "payable", asOf, null, null, null)).Report.CurrencyTotals).Buckets[2]);   // 2026-07-15 + the same 36 days
        var custom = Ok(await svc.AgeingAsync(all.Id, Company.Id, "receivable", new DateOnly(2026, 7, 16), [1, 5], null, null)).Report;      // d1 is 1 day late: first band; boundary exact
        Assert.Equal(new[] { g2, g1, 0m, 0m }, custom.CurrencyTotals[0].Buckets.ToArray());
        var future = Ok(await svc.AgeingAsync(all.Id, Company.Id, "receivable", new DateOnly(2026, 6, 14), null, null, null)).Report;       // before every document date: nothing is aged
        Assert.Empty(future.Rows);

        // inert: with no registered type nothing is listed or aged, whatever the caller holds
        var inert = Recv(NoReceivableDocumentTypes.Instance);
        Assert.Empty(Ok(await inert.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 0, 50)).Items);
        Assert.Empty(Ok(await inert.AgeingAsync(all.Id, Company.Id, "payable", asOf, null, null, null)).Report.Rows);

        // no read wrote anything
        Assert.Equal(docsBefore, await DocCount());
        Assert.Equal(footprint, await Sql<string>("SELECT string_agg(c.relname || ':' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text, ',' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r'"));
    }

    /// <summary>Allocation source whose SQL and in-memory answers agree: the listed documents carry a fixed allocated total (V-19 tests).</summary>
    private sealed class FixedAllocations(IReadOnlyDictionary<Guid, decimal> fixedTotals) : IOpenItemAllocations
    {
        public Task<IReadOnlyDictionary<Guid, decimal>> TotalsAsync(Guid companyId, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default) => Task.FromResult(fixedTotals);
        public string? AllocatedSql(string documentIdSql) => $"(CASE {string.Join(" ", fixedTotals.Select(kv => $"WHEN {documentIdSql} = '{kv.Key}'::uuid THEN {kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}::numeric"))} ELSE 0::numeric END)";
    }

    [PostgresFact]
    public async Task Open_items_page_in_sql_isolate_hidden_broken_rows_and_count_exactly()
    {
        await Prepare();
        b1 = await NewBranchId("RW1"); b2 = await NewBranchId("RW2"); partyA = await NewCustomerId("RWA");
        var (item, unit) = await NewItemAndUnit("RW1"); var approver = await NewApprover();
        await Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");
        await SetSeal("{Date} + 30", "30");
        var d1 = await NewApproved(b1, partyA, "rw-doc-0001", approver, CommercialTestType.Name, (item, unit, 2m));
        var d2 = await NewApproved(b1, partyA, "rw-doc-0002", approver, CommercialTestType.Name, (item, unit, 3m));
        var d3 = await NewApproved(b1, partyA, "rw-doc-0003", approver, CommercialTestType.Name, (item, unit, 5m));      // fully allocated: not open
        var hidden = await NewApproved(b2, partyA, "rw-doc-0004", approver, CommercialTestType.Name, (item, unit, 7m));  // the broken row of the branch the caller does not hold
        var all = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Branch, b1);
        var types = new Types([CommercialTestType.Name], [CommercialTestType.Other]);
        ReceivablesReadService Svc(Dictionary<Guid, decimal> alloc) => new(Rbac, new OpenItemReader(Resolver, new FixedAllocations(alloc)), types);

        var svc = Svc(new() { [d3.Id] = d3.TotalGross!.Value, [hidden.Id] = hidden.TotalGross!.Value + 1m });          // hidden: allocated exceeds the amount
        // the branch-scoped caller never sees, counts or trips over the hidden broken row; total is the exact open count
        var p = Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 0, 1));
        Assert.Equal([d1.Id], p.Items.Select(x => x.DocumentId)); Assert.Equal(2, p.Total);
        Assert.Equal([d2.Id], Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 1, 1)).Items.Select(x => x.DocumentId));
        var past = Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 5, 10));                   // page past the end: no rows, exact total
        Assert.Empty(past.Items); Assert.Equal(2, past.Total);
        Assert.Equal(d1.TotalGross, Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, "receivable", null, null, 0, 50)).Items[0].OpenAmount);
        Assert.Equal(d1.TotalGross + d2.TotalGross, Assert.Single(Ok(await svc.AgeingAsync(only1.Id, Company.Id, "receivable", new DateOnly(2026, 8, 20), null, null, null)).Report.CurrencyTotals).Total);
        // a caller who can see the broken row fails closed, also when it is not on the requested page
        Assert.Equal(ConfigStatus.Conflict, (await svc.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 0, 1)).Status);
        Assert.Equal(ConfigStatus.Conflict, (await svc.AgeingAsync(all.Id, Company.Id, "receivable", new DateOnly(2026, 8, 20), null, null, null)).Status);
        // company-wide caller with no broken row: partially allocated item is open for the exact remainder, filters keep totals exact
        var ok = Svc(new() { [d3.Id] = d3.TotalGross!.Value, [d2.Id] = 1m });
        var all2 = Ok(await ok.OpenItemsAsync(all.Id, Company.Id, "receivable", null, null, 0, 50));
        Assert.Equal(3, all2.Total); Assert.Equal([d1.Id, d2.Id, hidden.Id], all2.Items.Select(x => x.DocumentId));
        Assert.Equal(d2.TotalGross!.Value - 1m, all2.Items[1].OpenAmount);
        Assert.Equal(1, Ok(await ok.OpenItemsAsync(all.Id, Company.Id, "receivable", null, b2, 0, 50)).Total);
    }
}
