using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Receivables;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.19 and 3.17 read slices: the pure rules (permission catalog placement, paging bounds, ageing bucket exactness). The authorized services are proven against PostgreSQL in ChequeReceivablesReadTests.</summary>
public class ChequeReceivablesReadUnitTests
{
    [Fact]
    public void The_two_read_permissions_are_branch_scoped_view_only_ordinary_and_held_by_no_preset_role()
    {
        foreach (var (code, resource) in new[] { (PermissionCatalog.Codes.ChequesView, "company.cheques"), (PermissionCatalog.Codes.ReceivablesView, "company.receivables") })
        {
            var p = Assert.Single(PermissionCatalog.Default.All, x => x.Code == code);
            Assert.Equal(resource, p.Resource.Key); Assert.Equal(ScopeKind.Branch, p.Resource.Scope); Assert.Equal(PermissionAction.View, p.Action);
            if (resource == "company.receivables") Assert.Single(PermissionCatalog.Default.All, x => x.Resource.Key == resource);          // view only: no write action exists
            else Assert.Equal([PermissionAction.Cancel, PermissionAction.Create, PermissionAction.Settle, PermissionAction.Stop, PermissionAction.View], PermissionCatalog.Default.All.Where(x => x.Resource.Key == resource).Select(x => x.Action).OrderBy(x => x.ToString(), StringComparer.Ordinal).ToArray());   // CU-1 (D-642) adds catalogue-only create/cancel/settle/stop to the cheque register
            Assert.False(PrivilegedAccess.IsPrivilegedPermission(code));
            Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(code));
        }
        Assert.DoesNotContain(PermissionCatalog.Codes.ChequesView, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions);
    }

    [Theory]
    [InlineData(0, 50, null)] [InlineData(100_000, 200, null)] [InlineData(-1, 50, "offset")] [InlineData(100_001, 50, "offset")] [InlineData(0, 0, "limit")] [InlineData(0, 201, "limit")]
    public void Cheque_paging_is_bounded(int offset, int limit, string? field) =>
        Assert.Equal(field, ChequeReadService.Validate(new ChequeListQuery(Offset: offset, Limit: limit))?.Field);

    [Fact]
    public void Cheque_filters_are_validated()
    {
        Assert.Equal("dueTo", ChequeReadService.Validate(new ChequeListQuery(DueFrom: new DateOnly(2026, 5, 2), DueTo: new DateOnly(2026, 5, 1)))?.Field);
        Assert.Null(ChequeReadService.Validate(new ChequeListQuery(DueFrom: new DateOnly(2026, 5, 1), DueTo: new DateOnly(2026, 5, 1))));
        Assert.Equal("state", ChequeReadService.Validate(new ChequeListQuery(State: (ChequeState)99))?.Field);
        Assert.Equal("direction", ChequeReadService.Validate(new ChequeListQuery(Direction: (ChequeDirection)7))?.Field);
    }

    [Fact]
    public void The_production_composition_names_no_receivable_or_payable_type_so_every_read_is_inert()
    {
        Assert.Empty(NoReceivableDocumentTypes.Instance.Receivable);
        Assert.Empty(NoReceivableDocumentTypes.Instance.Payable);
    }

    [Fact]
    public void Ageing_buckets_are_exact_at_every_boundary_and_never_mix_currencies()
    {
        var asOf = new DateOnly(2026, 9, 30);
        OpenItem Item(string cur, int daysLate, decimal amount, decimal allocated = 0m) =>
            new(Guid.NewGuid(), "t", null, Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.NewGuid(), cur, asOf.AddDays(-200), asOf.AddDays(-daysLate), amount, allocated);
        var items = new[] { Item("JOD", -1, 1.000001m), Item("JOD", 0, 2m), Item("JOD", 1, 3m), Item("JOD", 30, 4m), Item("JOD", 31, 5m), Item("JOD", 60, 6m), Item("JOD", 61, 7m), Item("JOD", 90, 8m), Item("JOD", 91, 9m, 0.5m), Item("USD", 15, 100m) };
        var r = AgeingCalculator.Build(items, asOf);
        var jod = r.CurrencyTotals.Single(x => x.Currency == "JOD");
        Assert.Equal([3.000001m, 7m, 11m, 15m, 8.5m], jod.Buckets);             // not due (-1 and 0 days late), 1-30, 31-60, 61-90, over 90 with the allocation taken off
        Assert.Equal(44.500001m, jod.Total);
        Assert.Equal([0m, 100m, 0m, 0m, 0m], r.CurrencyTotals.Single(x => x.Currency == "USD").Buckets);
        Assert.Equal(2, r.CurrencyTotals.Count);
    }

    [Theory]
    [InlineData("current,1-30,31-60,61-90,over_90", new[] { 30, 60, 90 })]
    [InlineData("current,1-7,over_7", new[] { 7 })]
    public void Bucket_labels_follow_the_bounds(string expected, int[] bounds) =>
        Assert.Equal(expected.Split(','), AgeingLabels.Of(bounds));
}
