using System.Text;
using Hasm.Infrastructure.Backup.Cutover;

namespace Hasm.Infrastructure.Tests;

/// <summary>D-147 (slice 7): the epoch-start format (version 1 pinned), the inter-epoch chain, the binding to cutover rows and the prefix rule. Pure; no file or database.</summary>
public sealed class AuditEpochsTests
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("test-checkpoint-key-0123456789abcdef");
    private static readonly Guid C1 = Guid.Parse("11111111-1111-1111-1111-111111111111"), A1 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static EpochStart E(int n, string parentMac, Guid? c = null) => new(1, "business:co", n, n - 1, 40, "h40", parentMac, c ?? C1, A1, "Verified", "");

    [Fact]
    public void Format_version_1_is_pinned_by_a_golden_canonical_text_and_mac()
    {
        var s = E(1, "m0");
        Assert.Equal("hasm-epoch-start\n1\nbusiness:co\n1\n0\n40\nh40\nm0\n11111111-1111-1111-1111-111111111111\n22222222-2222-2222-2222-222222222222\nVerified\n", Encoding.UTF8.GetString(s.Canonical()));
        Assert.Equal("d8bc06ca57c200b8f727c9d41a8ce966341a3c1d8f90fbc0fe727398dcb26c35", s.Mac(Key));
        Assert.Equal(s.Mac(Key), s.Mac(Key));
        Assert.NotEqual(s.Mac(Key), (s with { RestoredSeq = 41 }).Mac(Key));
        Assert.NotEqual(s.Mac(Key), s.Mac(Encoding.UTF8.GetBytes("other-key")));
    }

    [Fact]
    public void Validation_rejects_an_unknown_version_a_wrong_parent_and_a_field_with_a_line_break()
    {
        Assert.Null(E(1, "m0").Validate());
        Assert.Equal("epoch_version_unknown", (E(1, "m0") with { Version = 2 }).Validate());
        Assert.Equal("epoch_number_invalid", (E(1, "m0") with { ParentEpoch = 5 }).Validate());
        Assert.Equal("epoch_number_invalid", (E(1, "m0") with { Epoch = 0, ParentEpoch = -1 }).Validate());
        Assert.Equal("epoch_field_invalid", (E(1, "m0") with { ParentFailureCodes = "a\nb" }).Validate());
    }

    [Fact]
    public void The_chain_detects_a_removed_replaced_reordered_or_forged_epoch()
    {
        var e1 = E(1, "m0"); var s1 = new StoredEpoch(e1, e1.Mac(Key));
        var e2 = E(2, "m1"); var s2 = new StoredEpoch(e2, e2.Mac(Key));
        var last = new Dictionary<int, string> { [0] = "m0", [1] = "m1" };
        Assert.Null(AuditEpochs.VerifyChain([s1, s2], Key, last));
        Assert.Null(AuditEpochs.VerifyChain([s2, s1], Key, last));                                                // reordered storage is fine: order is by number
        Assert.Equal("epoch_gap", AuditEpochs.VerifyChain([s2], Key, last));                                       // epoch 1 removed
        Assert.Equal("epoch_mac_invalid", AuditEpochs.VerifyChain([s1 with { Mac = new string('0', 64) }], Key, last));
        var forged = e1 with { RestoredHash = "forged" };
        Assert.Equal("epoch_mac_invalid", AuditEpochs.VerifyChain([new StoredEpoch(forged, s1.Mac)], Key, last));
        Assert.Equal("epoch_chain_broken", AuditEpochs.VerifyChain([s1, s2], Key, new Dictionary<int, string> { [0] = "m0", [1] = "different" }));
        Assert.Equal("epoch_chain_broken", AuditEpochs.VerifyChain([s1], Key, new Dictionary<int, string>()));
        Assert.Equal("epoch_mac_invalid", AuditEpochs.VerifyChain([s1], Encoding.UTF8.GetBytes("wrong"), last));
    }

    [Fact]
    public void An_epoch_is_valid_only_when_bound_to_a_completed_cutover_and_a_matching_2026_event()
    {
        var e1 = E(1, "m0"); var s1 = new StoredEpoch(e1, e1.Mac(Key));
        var ev = new List<(Guid, Guid, long, string)> { (C1, A1, 40, "h40") };
        Assert.Null(AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string> { [C1] = "Completed" }, ev));
        Assert.Null(AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string> { [C1] = "RolledBack" }, ev));
        Assert.Equal("epoch_unbound", AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string> { [C1] = "Switching" }, ev));
        Assert.Equal("epoch_unbound", AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string>(), ev));
        Assert.Equal("epoch_unbound", AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string> { [C1] = "Completed" }, []));
        Assert.Equal("epoch_unbound", AuditEpochs.VerifyBinding([s1], new Dictionary<Guid, string> { [C1] = "Completed" }, [(C1, A1, 41, "h40")]));
    }

    [Fact]
    public void The_prefix_rule_accepts_equal_refuses_diverging_and_an_unprovable_prefix()
    {
        var restored = new Dictionary<long, string> { [10] = "a", [20] = "b", [40] = "c" };
        Assert.Null(AuditEpochs.CheckPrefix(restored, 40, new Dictionary<long, string> { [10] = "a", [40] = "c", [90] = "later" }));   // a parent checkpoint above seq_r is ignored
        Assert.Equal("restore_set_not_a_prefix", AuditEpochs.CheckPrefix(restored, 40, new Dictionary<long, string> { [20] = "X" }));
        Assert.Equal("restore_set_not_a_prefix", AuditEpochs.CheckPrefix(restored, 40, new Dictionary<long, string> { [30] = "z" }));      // the copy has no hash there
        Assert.Equal("restore_prefix_unprovable", AuditEpochs.CheckPrefix(restored, 40, new Dictionary<long, string> { [90] = "later" }));
        Assert.Equal("restore_prefix_unprovable", AuditEpochs.CheckPrefix(restored, 40, new Dictionary<long, string>()));
    }

    [Fact]
    public void A_failed_earlier_epoch_keeps_the_overall_verdict_failed()
    {
        Assert.Equal("Verified", AuditEpochs.Overall(["Verified", "Verified"]));
        Assert.Equal("Failed", AuditEpochs.Overall(["Failed", "Verified"]));
        Assert.Equal("Failed", AuditEpochs.Overall(["Verified", "Tampered"]));
    }
}
