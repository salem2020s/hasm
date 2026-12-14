using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.3 S8d-2: the D-230 protection check (pure evaluator, Rule A mount evidence, Rule B disabled, unaccounted removal, remaining copies) and the reserved audit blocks.</summary>
public sealed class DestinationProtectionTests
{
    private static readonly OffMachineVerdict Remote = new(true, "kernel_network_filesystem_other_host");
    private static readonly OffMachineVerdict Local = new(false, "not_a_kernel_network_filesystem");

    private static ProtectionEvidence Good(string id = "nas") => new(id, false, true, Remote, false, true, true, true, true, true, true, true);

    [Fact]
    public void Rule_B_attestation_does_not_count_and_the_constant_is_pinned_off() => Assert.False(DestinationProtection.OffMachineAttestationCounts);

    [Fact]
    public void A_fully_evidenced_remote_destination_qualifies_and_no_destination_means_refusal()
    {
        Assert.True(DestinationProtection.Evaluate([Good()], []).Sufficient);
        var none = DestinationProtection.Evaluate([], []);
        Assert.False(none.Sufficient);
        Assert.Equal("destination_protection_missing", none.Refusal);
    }

    [Theory]
    [InlineData("retired", "destination_retired")]
    [InlineData("unreachable", "protection_unverified")]
    [InlineData("unauthenticated", "protection_unverified")]
    [InlineData("local", "destination_protection_missing")]
    [InlineData("nocopy", "protection_unverified")]
    [InlineData("unverified", "protection_unverified")]
    [InlineData("plain", "protection_unverified")]
    [InlineData("nokeys", "keys_unavailable")]
    [InlineData("stale", "protection_unverified")]
    [InlineData("unconfirmed", "protection_unverified")]
    public void Every_missing_part_fails_closed_with_a_stable_reason(string missing, string reason)
    {
        var e = Good();
        e = missing switch
        {
            "retired" => e with { Retired = true },
            "unreachable" => e with { Reachable = false },
            "unauthenticated" => e with { AuditAuthenticated = false },
            "local" => e with { OffMachine = Local },
            "nocopy" => e with { CopyExists = false },
            "unverified" => e with { IntegrityVerified = false },
            "plain" => e with { EncryptedAndSigned = false },
            "nokeys" => e with { KeysAvailable = false },
            "stale" => e with { RecoveryTestFresh = false },
            "unconfirmed" => e with { IndependenceConfirmed = false },
            _ => throw new ArgumentOutOfRangeException(nameof(missing)),
        };
        var r = DestinationProtection.Evaluate([e], []);
        Assert.False(r.Sufficient);
        Assert.Equal(reason, r.Reasons["nas"]);
    }

    [Fact]
    public void An_attestation_alone_never_makes_a_location_qualify()
    {
        var r = DestinationProtection.Evaluate([Good() with { OffMachine = Local, AttestationRecorded = true }], []);
        Assert.False(r.Sufficient);
    }

    [Fact]
    public void An_unaccounted_destination_blocks_everything()
    {
        var r = DestinationProtection.Evaluate([Good()], ["gone"]);
        Assert.False(r.Sufficient);
        Assert.Equal("destination_unaccounted", r.Refusal);
        Assert.Equal(["gone"], DestinationProtection.Unaccounted(["a", "gone", "gone"], ["a"], []));
        Assert.Empty(DestinationProtection.Unaccounted(["a", "gone"], ["a"], ["gone"]));
    }

    [Fact]
    public void Retiring_the_last_qualifying_location_is_detected_but_a_non_qualifying_one_is_free()
    {
        Assert.True(DestinationProtection.RetirementRemovesLastProtection([Good("a")], "a"));
        Assert.False(DestinationProtection.RetirementRemovesLastProtection([Good("a"), Good("b")], "a"));
        Assert.False(DestinationProtection.RetirementRemovesLastProtection([Good("a"), Good("b") with { Reachable = false }], "b"));
    }

    [Fact]
    public void Remaining_copies_refuses_removal_from_the_last_holder_of_a_kept_run()
    {
        var held = new Dictionary<string, IReadOnlySet<string>> { ["r1"] = new HashSet<string> { "a", "b" }, ["r2"] = new HashSet<string> { "a" } };
        Assert.Equal("remaining_copies_insufficient", DestinationProtection.RemainingCopies("a", held));
        Assert.Null(DestinationProtection.RemainingCopies("b", held));
    }

    private const string Info =
        "22 1 8:1 / / rw - ext4 /dev/sda1 rw\n" +
        "40 22 0:35 / /mnt/nas rw,relatime shared:1 - nfs4 nas.example:/export rw,vers=4.2,addr=192.0.2.10,clientaddr=192.0.2.5\n" +
        "41 22 0:36 / /mnt/self rw - nfs4 localhost:/x rw,addr=127.0.0.1\n" +
        "42 22 0:37 / /mnt/fuse rw - fuse.sshfs other:/x rw,addr=192.0.2.99\n" +
        "43 22 0:38 / /mnt/noaddr rw - cifs //h/s rw\n" +
        "44 22 0:39 / /mnt/with\\040space rw - nfs4 nas:/y rw,addr=192.0.2.10\n" +
        "45 22 0:40 / /mnt/mapped rw - nfs4 x:/y rw,addr=::ffff:127.0.0.1\n" +
        "46 22 0:41 / /mnt/ifc rw - nfs4 x:/y rw,addr=192.0.2.5%eth0\n";

    [Theory]
    [InlineData("/mnt/nas/backups", true, "kernel_network_filesystem_other_host")]
    [InlineData("/mnt/self/b", false, "server_is_this_machine")]
    [InlineData("/mnt/fuse/b", false, "not_a_kernel_network_filesystem")]
    [InlineData("/mnt/noaddr/b", false, "server_address_missing")]
    [InlineData("/var/backups", false, "not_a_kernel_network_filesystem")]
    [InlineData("/mnt/with space/b", true, "kernel_network_filesystem_other_host")]
    [InlineData("/mnt/mapped/b", false, "server_is_this_machine")]
    [InlineData("/mnt/ifc/b", false, "server_is_this_machine")]
    [InlineData("/mnt/nasty/b", false, "not_a_kernel_network_filesystem")]
    public void Rule_A_reads_only_the_kernel_server_address(string path, bool qualifies, string reason)
    {
        var v = OffMachineRule.EvaluateLinux(path, MountInfo.Parse(Info), ["192.0.2.5", "10.0.0.1"]);
        Assert.Equal(qualifies, v.Qualifies);
        Assert.Equal(reason, v.Reason);
    }

    [Fact]
    public void An_unparseable_server_or_local_address_fails_closed()
    {
        var mounts = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=not-an-ip\n");
        Assert.Equal("server_address_unparseable", OffMachineRule.EvaluateLinux("/m/x", mounts, []).Reason);
        var ok = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=192.0.2.10\n");
        Assert.Equal("local_address_unparseable", OffMachineRule.EvaluateLinux("/m/x", ok, ["garbage"]).Reason);
        Assert.Equal("mount_not_found", OffMachineRule.EvaluateLinux("/m/x", [], []).Reason);
    }

    [Fact]
    public void The_reserved_audit_blocks_are_distinct_and_in_range()
    {
        var all = typeof(BackupAuditEvents).GetFields().Where(f => f.FieldType == typeof(short)).Select(f => (short)f.GetValue(null)!).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal(2020, BackupAuditEvents.CutoverRequested);
        Assert.Equal(2029, BackupAuditEvents.RestoreInertScopedAssignmentsRevoked);
        Assert.Equal(2044, BackupAuditEvents.DestinationRetirementRequested);
        Assert.Equal(2049, BackupAuditEvents.DestinationIndependenceConfirmed);
    }
}
