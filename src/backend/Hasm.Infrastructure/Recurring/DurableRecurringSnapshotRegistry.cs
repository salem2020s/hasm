using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Recurring;

/// <summary>
/// N-2 storage port for the cycle snapshot hash: ONE insert-only row per (template, cycle), written once, never updated or deleted. The SQL implementation needs a new table that the authorized 0073/0079 schemas do not have
/// (see docs/evidence/lbm-n2n3/REQUEST-snapshot-persistence-migration.md); until that migration is authorized nothing implements it except the in-memory reference below. The write must run in the claim's company-scoped transaction.
/// </summary>
public interface IRecurringSnapshotLedger
{
    /// <summary>Inserts the hash when no row exists for (template, cycle) and returns it with <c>Inserted = true</c>; otherwise returns the stored hash with <c>Inserted = false</c>. Atomic (INSERT ... ON CONFLICT DO NOTHING, then read).</summary>
    Task<(bool Inserted, string StoredSha256)> InsertIfAbsentAsync(Guid templateId, int cycleIndex, string sha256, CancellationToken ct);
}

/// <summary>Durable <see cref="IRecurringSnapshotRegistry"/> over <see cref="IRecurringSnapshotLedger"/>. Fails closed: a malformed hash or an unexpected ledger answer is reported as Changed, never as a match. Storage exceptions propagate.</summary>
public sealed partial class DurableRecurringSnapshotRegistry(IRecurringSnapshotLedger ledger) : IRecurringSnapshotRegistry
{
    [GeneratedRegex("^[0-9a-f]{64}$")] private static partial Regex Sha256Shape();

    public async Task<RecurringSnapshotCheck> RecordOrVerifyAsync(Guid templateId, int cycleIndex, string sha256, CancellationToken ct)
    {
        if (templateId == Guid.Empty || cycleIndex < 0 || sha256 is null || !Sha256Shape().IsMatch(sha256)) return RecurringSnapshotCheck.Changed;
        var (inserted, stored) = await ledger.InsertIfAbsentAsync(templateId, cycleIndex, sha256, ct);
        if (inserted) return stored == sha256 ? RecurringSnapshotCheck.Recorded : RecurringSnapshotCheck.Changed;
        return string.Equals(stored, sha256, StringComparison.Ordinal) ? RecurringSnapshotCheck.Matches : RecurringSnapshotCheck.Changed;
    }
}

/// <summary>In-memory reference of the proposed insert-only table (primary key (template, cycle), no update). Not durable.</summary>
public sealed class InMemoryRecurringSnapshotLedger : IRecurringSnapshotLedger
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid, int), string> _rows = new();
    public int RowCount { get { lock (_gate) return _rows.Count; } }

    public Task<(bool Inserted, string StoredSha256)> InsertIfAbsentAsync(Guid templateId, int cycleIndex, string sha256, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_rows.TryGetValue((templateId, cycleIndex), out var s)) return Task.FromResult((false, s));
            _rows[(templateId, cycleIndex)] = sha256; return Task.FromResult((true, sha256));
        }
    }
}
