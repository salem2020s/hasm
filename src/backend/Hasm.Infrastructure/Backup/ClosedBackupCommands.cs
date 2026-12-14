using System.Text.RegularExpressions;
using Hasm.Infrastructure.Backup.Cutover;

namespace Hasm.Infrastructure.Backup;

/// <summary>What a closed command does: refuse with a stable code and write one audit event (the detail carries codes and the operator only, never a path or free text).</summary>
public sealed record ClosedCommand(string Command, string RefusalCode, short AuditEvent, string AuditDetail);

/// <summary>
/// The administrative commands of the OWNER-RESERVED, not yet activated workflows (Phase 4.3): the live company restore cutover (slice 7; CUTOVER-ACT; D-144) and the privileged destination
/// workflows of S8d-3 (retirement, attestation, physical-independence confirmation; D-230, D-264, D-265). They are parsed strictly (so a typing mistake is a usage error, not a silent success) and then
/// ALWAYS refuse: none of them reads a backup set, touches a database or a file, or files an approval. The refusal is audited. They stay refusals until a separately authorised activation PR
/// (cutover) or until the Phase 4.1 operations and authorization-table rows for them exist (destination workflows, which needs a migration the lead must allocate first; see docs/owner-requests).
/// </summary>
public static partial class ClosedBackupCommands
{
    [GeneratedRegex(@"^[a-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)] private static partial Regex DestinationId();
    [GeneratedRegex(@"^[A-Za-z0-9._@:\-]{1,64}\z", RegexOptions.CultureInvariant)] private static partial Regex Token();

    public static readonly IReadOnlyList<string> Names =
    [
        "restore-cutover-request", "restore-cutover-execute", "restore-cutover-resume",
        "backup-destination-retire-request", "backup-destination-retire-approve", "backup-destination-attest", "backup-destination-attest-revoke", "backup-destination-confirm-independence",
    ];

    public static bool IsClosed(string? command) => command is not null && Names.Contains(command);

    /// <summary>Strict usage check and the refusal to perform; null when the arguments are not valid for the command (a usage error).</summary>
    public static ClosedCommand? Parse(string[] args, string operatorName)
    {
        if (args.Length == 0 || !IsClosed(args[0])) return null;
        var op = Token().IsMatch(operatorName) ? operatorName : "unknown";
        switch (args[0])
        {
            case "restore-cutover-request":
                // restore-cutover-request <set-dir> <company-id> --recovery-key <file> --signing-trust <file> [--passphrase-stdin]
                if (args.Length < 7 || !Path.IsPathFullyQualified(args[1]) || !Guid.TryParse(args[2], out var cid) || cid == Guid.Empty
                    || args[3] != "--recovery-key" || !Path.IsPathFullyQualified(args[4]) || args[5] != "--signing-trust" || !Path.IsPathFullyQualified(args[6])
                    || (args.Length == 8 ? args[7] != "--passphrase-stdin" : args.Length != 7)) return null;
                return CutoverCommand(args[0], op, $"company={cid:D}");
            case "restore-cutover-execute" or "restore-cutover-resume":
                if (args.Length != 2 || !Guid.TryParse(args[1], out var rid) || rid == Guid.Empty) return null;
                return CutoverCommand(args[0], op, $"request={rid:D}");
            case "backup-destination-retire-request":
                // --destination <id> --reason <text>
                if (args.Length != 5 || args[1] != "--destination" || !DestinationId().IsMatch(args[2]) || args[3] != "--reason" || string.IsNullOrWhiteSpace(args[4])) return null;
                return Workflow(args[0], "destination_retirement_unavailable", op, args[2]);
            case "backup-destination-retire-approve":
                if (args.Length != 2 || !Guid.TryParse(args[1], out var aid) || aid == Guid.Empty) return null;
                return Workflow(args[0], "destination_retirement_unavailable", op, $"request={aid:D}");
            case "backup-destination-attest":
                if (args.Length != 5 || args[1] != "--destination" || !DestinationId().IsMatch(args[2]) || args[3] != "--reason" || string.IsNullOrWhiteSpace(args[4])) return null;
                return Workflow(args[0], "attestation_unavailable", op, args[2]);
            case "backup-destination-attest-revoke":
                if (args.Length != 3 || args[1] != "--destination" || !DestinationId().IsMatch(args[2])) return null;
                return Workflow(args[0], "attestation_unavailable", op, args[2]);
            case "backup-destination-confirm-independence":
                if (args.Length != 5 || args[1] != "--destination" || !DestinationId().IsMatch(args[2]) || args[3] != "--reason" || string.IsNullOrWhiteSpace(args[4])) return null;
                return Workflow(args[0], "independence_confirmation_unavailable", op, args[2]);
            default: return null;
        }
    }

    private static ClosedCommand CutoverCommand(string command, string op, string subject) =>
        new(command, CutoverGate.RefusalCode, BackupAuditEvents.CutoverRefused, $"restore cutover refused operator={op} command={command} {subject} reason={CutoverGate.RefusalCode}");

    private static ClosedCommand Workflow(string command, string code, string op, string subject) =>
        new(command, code, BackupAuditEvents.DestinationWorkflowRefused, $"destination workflow refused operator={op} command={command} {(subject.StartsWith("request=", StringComparison.Ordinal) ? subject : "destination=" + subject)} reason={code}");

}
