using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>N-9/F6: a design created with <c>createDisabled</c> exists ONLY disabled (revision 2, version 1); the default create is unchanged (enabled, revision 1).</summary>
public class ReportDesignCreateDisabledTests
{
    private static readonly Guid Co = Guid.NewGuid(), Owner = Guid.NewGuid();
    private static ReportDesignBody Body(string name) => ReportDesignCodec.TryParse(
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"general-ledger\",\"nameAr\":\"تصميمي\",\"nameEn\":\"{name}\",\"filters\":{{\"accountId\":\"11111111-1111-1111-1111-111111111111\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"debit\"}}]}}", out _) ?? throw new InvalidOperationException();

    [Fact]
    public async Task Created_disabled_is_disabled_at_revision_two_in_the_same_call()
    {
        var store = new InMemoryReportDesignStore();
        var body = Body("A"); var json = ReportDesignCodec.Canonical(body);
        var (h, v) = await store.CreateAsync(Co, Owner, body, json, ReportDesignCodec.Sha256(json), DateTimeOffset.UtcNow, default, createDisabled: true);
        Assert.True(h.Disabled); Assert.Equal(2, h.Revision); Assert.Equal(1, h.CurrentVersion); Assert.Equal(ReportDesignVisibility.Private, h.Visibility);
        Assert.Equal(1, v.Number);
        Assert.True((await store.GetAsync(Co, h.Id, default))!.Disabled);
        Assert.True((await store.SetDisabledAsync(Co, h.Id, 2, false, default)).IsOk);   // the next revision fence is 2: identical to the former two-call import
    }

    [Fact]
    public async Task The_default_create_is_unchanged_enabled_at_revision_one()
    {
        var store = new InMemoryReportDesignStore();
        var body = Body("B"); var json = ReportDesignCodec.Canonical(body);
        var (h, _) = await store.CreateAsync(Co, Owner, body, json, ReportDesignCodec.Sha256(json), DateTimeOffset.UtcNow, default);
        Assert.False(h.Disabled); Assert.Equal(1, h.Revision);
    }

    [Fact]
    public async Task A_rule_violation_while_creating_disabled_leaves_nothing_behind()
    {
        var store = new InMemoryReportDesignStore();
        var body = Body("C");
        await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => store.CreateAsync(Co, Owner, body, ReportDesignCodec.Canonical(body), new string('0', 64), DateTimeOffset.UtcNow, default, createDisabled: true));
        Assert.Empty(await store.ListAsync(Co, default));
    }
}
