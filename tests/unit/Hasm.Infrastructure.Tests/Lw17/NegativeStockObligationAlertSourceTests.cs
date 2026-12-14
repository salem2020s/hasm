using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Inbox.NotificationSettings;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M17 M-D: the negative-stock obligation alert source mirrors the caller's own obligation list, never adds items, orders deterministically and is bounded.</summary>
public class NegativeStockObligationAlertSourceTests
{
    private sealed class FakeReader(ConfigResult<IReadOnlyList<NegativeObligationView>> result) : INegativeObligationReader
    {
        public Task<ConfigResult<IReadOnlyList<NegativeObligationView>>> OpenObligationsAsync(Guid userId, Guid companyId, CancellationToken ct) => Task.FromResult(result);
    }

    private static NegativeObligationView Ob(long seq, decimal openQty, int age, string? number = "SD-1") =>
        new(Guid.NewGuid(), seq, Guid.NewGuid(), "ITM", "صنف", "Item", Guid.NewGuid(), Guid.NewGuid(), number, 1, "2026-06-01", 10m, 100m, openQty, openQty * 10m, 1, null, 1, age,
            Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), []);

    private static EffectivePermissions Perms() => new(PermissionCatalog.Default, []);

    private static ConfigResult<IReadOnlyList<NegativeObligationView>> Ok(params NegativeObligationView[] v) => ConfigResult<IReadOnlyList<NegativeObligationView>>.Ok(v);

    [Fact]
    public async Task One_alert_per_open_obligation_oldest_first_with_the_list_fields_only()
    {
        var a = Ob(1, 2m, 3); var b = Ob(2, 1.5m, 40); var settled = Ob(3, 0m, 99);
        var r = await new NegativeStockObligationAlertSource(new FakeReader(Ok(a, b, settled))).AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), Perms(), CancellationToken.None);
        Assert.False(r.Truncated);
        Assert.Equal([b.Id.ToString("N"), a.Id.ToString("N")], r.Items.Select(x => x.Key));
        var f = r.Items[0].Fields;
        Assert.Equal("1.5", f["openQuantity"]);
        Assert.Equal("40", f["ageDays"]);
        Assert.Equal("/inventory/negative-stock", r.Items[0].Link);
        Assert.Equal(NegativeStockObligationAlertSource.SourceKey, r.Items[0].Source);
        Assert.DoesNotContain("journalEntryId", f.Keys);
    }

    [Fact]
    public async Task A_refused_caller_gets_no_alert_and_no_error()
    {
        var denied = ConfigResult<IReadOnlyList<NegativeObligationView>>.Fail(ConfigStatus.Forbidden, "forbidden");
        var r = await new NegativeStockObligationAlertSource(new FakeReader(denied)).AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), Perms(), CancellationToken.None);
        Assert.Empty(r.Items);
        Assert.False(r.Truncated);
    }

    [Fact]
    public async Task The_result_is_bounded_and_reported_truncated()
    {
        var many = Enumerable.Range(1, InboxLimits.ScanPerSource + 5).Select(i => Ob(i, 1m, i)).ToArray();
        var r = await new NegativeStockObligationAlertSource(new FakeReader(Ok(many))).AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), Perms(), CancellationToken.None);
        Assert.Equal(InboxLimits.ScanPerSource, r.Items.Count);
        Assert.True(r.Truncated);
    }

    [Fact]
    public async Task Output_is_deterministic_for_equal_ages()
    {
        var items = new[] { Ob(5, 1m, 7), Ob(2, 1m, 7), Ob(9, 1m, 7) };
        var s = new NegativeStockObligationAlertSource(new FakeReader(Ok(items)));
        var one = (await s.AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), Perms(), CancellationToken.None)).Items.Select(x => x.Key).ToList();
        var two = (await s.AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), Perms(), CancellationToken.None)).Items.Select(x => x.Key).ToList();
        Assert.Equal(one, two);
        Assert.Equal([items[1].Id.ToString("N"), items[0].Id.ToString("N"), items[2].Id.ToString("N")], one);
    }
}
