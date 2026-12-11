namespace Hasm.Infrastructure.Receivables;

/// <summary>One statement movement: the amount is SIGNED by the caller (the sign convention per document type is not decided; Q-R1 option 1 derives the ledger from documents and allocations only).</summary>
public sealed record StatementEntry(DateOnly Date, Guid DocumentId, string? Reference, string Currency, decimal SignedAmount);

public sealed record StatementLine(StatementEntry Entry, decimal RunningBalance);

public sealed record PartyStatement(Guid PartyId, string Currency, DateOnly From, DateOnly To, decimal Opening, IReadOnlyList<StatementLine> Lines, decimal Closing);

/// <summary>Pure statement of one party in ONE currency for a period (Phase 3.17 R2): opening = movements before the period, running balance, closing. Read-only; mixed currencies are refused (no cross-currency statement, P-FX).</summary>
public static class StatementBuilder
{
    public const string MixedCurrency = "statement_currency_mismatch";
    public const string PeriodInvalid = "statement_period_invalid";

    public static PartyStatement Build(Guid partyId, string currency, IEnumerable<StatementEntry> entries, DateOnly from, DateOnly to)
    {
        if (to < from) throw new ArgumentException(PeriodInvalid);
        var cur = currency.Trim().ToUpperInvariant();
        var all = entries.ToList();
        if (all.Any(e => !string.Equals(e.Currency.Trim(), cur, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException(MixedCurrency);
        var opening = all.Where(e => e.Date < from).Sum(e => e.SignedAmount);
        var running = opening;
        var lines = new List<StatementLine>();
        foreach (var e in all.Where(e => e.Date >= from && e.Date <= to).OrderBy(e => e.Date).ThenBy(e => e.Reference, StringComparer.Ordinal).ThenBy(e => e.DocumentId))
        {
            running += e.SignedAmount;
            lines.Add(new StatementLine(e, running));
        }
        return new PartyStatement(partyId, cur, from, to, opening, lines, running);
    }
}
