namespace Hasm.Infrastructure.Receivables;

/// <summary>
/// Ageing bucket boundaries (Phase 3.17 R2, owner answer Q-R7 = A, D-530): a DISPLAY configuration, not an accounting rule. <see cref="UpperBoundsDays"/> are strictly ascending positive day counts of days PAST DUE; with
/// the default 30, 60, 90 the columns are: not yet due (due on or after the as-of date), 1-30, 31-60, 61-90 and over 90 days past due. Items with no sealed due date are never placed in a bucket.
/// </summary>
public sealed record AgeingBuckets(IReadOnlyList<int> UpperBoundsDays)
{
    public const int MaxBounds = 12;
    public static AgeingBuckets Default { get; } = new([30, 60, 90]);

    /// <summary>The refusal code of an invalid configuration, or null when valid.</summary>
    public string? Validate()
    {
        if (UpperBoundsDays.Count is 0 or > MaxBounds) return "ageing_buckets_invalid";
        for (var i = 0; i < UpperBoundsDays.Count; i++)
            if (UpperBoundsDays[i] <= 0 || (i > 0 && UpperBoundsDays[i] <= UpperBoundsDays[i - 1])) return "ageing_buckets_invalid";
        return null;
    }

    /// <summary>Bucket index of a document due at <paramref name="due"/> as of <paramref name="asOf"/>: 0 = not yet due, 1 .. n = the n-th overdue band, n + 1 = beyond the last bound.</summary>
    public int IndexOf(DateOnly due, DateOnly asOf)
    {
        var late = asOf.DayNumber - due.DayNumber;
        if (late <= 0) return 0;
        for (var i = 0; i < UpperBoundsDays.Count; i++) if (late <= UpperBoundsDays[i]) return i + 1;
        return UpperBoundsDays.Count + 1;
    }
}

/// <summary>One ageing row: a party in one currency. Amounts are never summed across currencies. <see cref="Buckets"/> has bounds + 2 entries (not yet due, the bands, beyond the last); <see cref="NoDueDate"/> is listed separately, not aged.</summary>
public sealed record AgeingRow(Guid PartyId, string Currency, IReadOnlyList<decimal> Buckets, decimal NoDueDate)
{
    public decimal Total => Buckets.Sum() + NoDueDate;
}

public sealed record AgeingReport(DateOnly AsOf, AgeingBuckets Config, IReadOnlyList<AgeingRow> Rows, IReadOnlyList<AgeingRow> CurrencyTotals);

/// <summary>Pure, deterministic ageing as of a date (Phase 3.17 R2). Read-only: no posting, no allocation, no stored state.</summary>
public static class AgeingCalculator
{
    /// <summary>
    /// Builds the report. Items dated after <paramref name="asOf"/> and items with nothing open are left out. An invalid configuration or an inconsistent item raises <see cref="OpenItemException"/> / <see cref="ArgumentException"/>
    /// (fail closed). Rows are ordered by currency, then party id; currency totals carry the empty party id.
    /// </summary>
    public static AgeingReport Build(IEnumerable<OpenItem> items, DateOnly asOf, AgeingBuckets? config = null)
    {
        config ??= AgeingBuckets.Default;
        if (config.Validate() is { } bad) throw new ArgumentException(bad, nameof(config));
        var width = config.UpperBoundsDays.Count + 2;
        var rows = new SortedDictionary<(string Currency, Guid Party), (decimal[] B, decimal N)>(Comparer<(string Currency, Guid Party)>.Create((a, b) =>
            { var c = string.CompareOrdinal(a.Currency, b.Currency); return c != 0 ? c : a.Party.CompareTo(b.Party); }));
        foreach (var item in items)
        {
            if (OpenItemRules.Check(item) is { } code) throw new OpenItemException(code, item.DocumentId);
            if (item.DocumentDate > asOf || item.OpenAmount == 0m) continue;
            var key = (item.Currency.Trim().ToUpperInvariant(), item.PartyId);
            if (!rows.TryGetValue(key, out var cell)) rows[key] = cell = (new decimal[width], 0m);
            if (item.DueDate is { } due) cell.B[config.IndexOf(due, asOf)] += item.OpenAmount; else cell.N += item.OpenAmount;
            rows[key] = cell;
        }
        var list = rows.Select(kv => new AgeingRow(kv.Key.Party, kv.Key.Currency, kv.Value.B, kv.Value.N)).ToList();
        var totals = list.GroupBy(r => r.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new AgeingRow(Guid.Empty, g.Key, [.. Enumerable.Range(0, width).Select(i => g.Sum(r => r.Buckets[i]))], g.Sum(r => r.NoDueDate))).ToList();
        return new AgeingReport(asOf, config, list, totals);
    }
}
