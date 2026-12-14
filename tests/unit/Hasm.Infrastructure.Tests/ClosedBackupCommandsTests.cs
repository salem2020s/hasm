using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Tests;

/// <summary>The owner-reserved workflows refuse and audit, strictly parsed; nothing else is reachable (CUTOVER-ACT, S8d-3).</summary>
public sealed class ClosedBackupCommandsTests
{
    private static readonly string Abs = OperatingSystem.IsWindows() ? @"C:\x\y" : "/x/y";
    private static readonly string G = Guid.NewGuid().ToString("D");

    [Fact]
    public void Every_valid_shape_refuses_with_the_stable_code_and_an_audit_event()
    {
        var cases = new (string[] Args, string Code, short Event)[]
        {
            (["restore-cutover-request", Abs, G, "--recovery-key", Abs, "--signing-trust", Abs], "restore_cutover_unavailable", BackupAuditEvents.CutoverRefused),
            (["restore-cutover-request", Abs, G, "--recovery-key", Abs, "--signing-trust", Abs, "--passphrase-stdin"], "restore_cutover_unavailable", BackupAuditEvents.CutoverRefused),
            (["restore-cutover-execute", G], "restore_cutover_unavailable", BackupAuditEvents.CutoverRefused),
            (["restore-cutover-resume", G], "restore_cutover_unavailable", BackupAuditEvents.CutoverRefused),
            (["backup-destination-retire-request", "--destination", "nas", "--reason", "decommissioned"], "destination_retirement_unavailable", BackupAuditEvents.DestinationWorkflowRefused),
            (["backup-destination-retire-approve", G], "destination_retirement_unavailable", BackupAuditEvents.DestinationWorkflowRefused),
            (["backup-destination-attest", "--destination", "nas", "--reason", "offsite disk"], "attestation_unavailable", BackupAuditEvents.DestinationWorkflowRefused),
            (["backup-destination-attest-revoke", "--destination", "nas"], "attestation_unavailable", BackupAuditEvents.DestinationWorkflowRefused),
            (["backup-destination-confirm-independence", "--destination", "nas", "--reason", "separate site"], "independence_confirmation_unavailable", BackupAuditEvents.DestinationWorkflowRefused),
        };
        foreach (var (args, code, ev) in cases)
        {
            var c = ClosedBackupCommands.Parse(args, "os:admin");
            Assert.NotNull(c);
            Assert.Equal(code, c.RefusalCode); Assert.Equal(ev, c.AuditEvent);
            Assert.Contains($"reason={code}", c.AuditDetail);
            Assert.Contains("operator=os:admin", c.AuditDetail);
        }
    }

    [Fact]
    public void The_audit_detail_never_carries_a_path_or_free_text()
    {
        var c = ClosedBackupCommands.Parse(["backup-destination-retire-request", "--destination", "nas", "--reason", "secret reason text /mnt/path"], "os:admin")!;
        Assert.DoesNotContain("secret", c.AuditDetail); Assert.DoesNotContain("/mnt", c.AuditDetail);
        var r = ClosedBackupCommands.Parse(["restore-cutover-request", Abs, G, "--recovery-key", Abs, "--signing-trust", Abs], "bad operator with spaces")!;
        Assert.DoesNotContain(Abs, r.AuditDetail);
        Assert.Contains("operator=unknown", r.AuditDetail);
    }

    [Theory]
    [InlineData("restore-cutover-request", "relative", "x")]
    [InlineData("restore-cutover-execute")]
    [InlineData("restore-cutover-execute", "not-a-guid")]
    [InlineData("restore-cutover-resume", "00000000-0000-0000-0000-000000000000")]
    [InlineData("backup-destination-retire-request", "--destination", "NAS", "--reason", "x")]
    [InlineData("backup-destination-retire-request", "--destination", "nas")]
    [InlineData("backup-destination-retire-approve")]
    [InlineData("backup-destination-attest", "--destination", "nas", "--reason", " ")]
    [InlineData("backup-destination-attest-revoke", "--dest", "nas")]
    [InlineData("backup-destination-confirm-independence", "--destination", "nas")]
    [InlineData("backup-retention-apply")]
    public void An_invalid_shape_or_another_command_is_a_usage_error(params string[] args) => Assert.Null(ClosedBackupCommands.Parse(args, "os:admin"));

    [Fact]
    public void The_set_of_closed_commands_is_exact() =>
        Assert.Equal(8, ClosedBackupCommands.Names.Count);
}
