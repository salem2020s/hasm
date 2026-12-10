using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.Ledger;

/// <summary>
/// Phase 3.14 slice S2b (docs/PHASE-3.14.md section 6, "Void and reversal only through the voucher"): the PUBLIC journal paths that cancel, edit or reverse an entry refuse an entry that a cash voucher owns (source key
/// <c>cashvoucher:&lt;id&gt;</c>, or, since S3b, a cash transfer: <c>cashtransfer:&lt;id&gt;</c>) and the reversal entry of such an entry; they are changed only through the privileged voucher-level reverse action, which uses the internal in-work methods. A service check with a stable code;
/// PostgreSQL enforces the same rule for every writer (company migration 0064), so a path that forgets this call is still refused. A no-op for every other entry.
/// </summary>
internal static class VoucherOwnedEntryProtection
{
    public const string Code = "cash_voucher_entry_protected";
    public const string KeyPrefix = "cashvoucher:";
    /// <summary>Phase 3.14 S3b: the same protection for the entry a cash TRANSFER owns (source key <c>cashtransfer:&lt;id&gt;</c>, company migration 0065) and for the reversal entry of such an entry.</summary>
    public const string TransferCode = "cash_transfer_entry_protected";
    public const string TransferKeyPrefix = "cashtransfer:";

    public static async Task GuardAsync(CompanyAuditedWork work, Guid entryId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT e.{JE.SourceKey}, o.{JE.SourceKey} FROM {JE.Table} e LEFT JOIN {JE.Table} o ON o.{JE.Id} = e.{JE.Reverses} AND e.{JE.Type} = 2 WHERE e.{JE.Id} = @id", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", entryId);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return;
        var own = r.IsDBNull(0) ? null : r.GetString(0);
        var original = r.IsDBNull(1) ? null : r.GetString(1);
        if ((own?.StartsWith(KeyPrefix, StringComparison.Ordinal) ?? false) || (original?.StartsWith(KeyPrefix, StringComparison.Ordinal) ?? false))
            throw new JournalService.Abort(ConfigStatus.Conflict, Code);
        if ((own?.StartsWith(TransferKeyPrefix, StringComparison.Ordinal) ?? false) || (original?.StartsWith(TransferKeyPrefix, StringComparison.Ordinal) ?? false))
            throw new JournalService.Abort(ConfigStatus.Conflict, TransferCode);
    }
}
