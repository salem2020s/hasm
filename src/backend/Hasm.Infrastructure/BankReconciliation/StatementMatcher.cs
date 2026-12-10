namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>Phase 3.20(b): pure, unwired matching suggestions. Signed amounts (positive = money in). No persistence, no posting, no preset tolerance: the caller passes every parameter explicitly.</summary>
public sealed record StatementLine(Guid Id, DateOnly Date, decimal Amount, string Currency, string? Reference);

/// <summary>A bank-bound ledger line; <see cref="RemainingAmount"/> is what is not yet matched (same sign as the line; zero means fully matched).</summary>
public sealed record LedgerCandidate(Guid Id, DateOnly Date, decimal RemainingAmount, string Currency, string? Reference);

public sealed record MatchParameters(int DateWindowDays, int MaxGroupSize, bool AllowPartial)
{
    public bool IsValid => DateWindowDays >= 0 && MaxGroupSize is >= 1 and <= 6;
}

public enum MatchKind { OneToOne = 1, OneToMany = 2, Partial = 3 }

/// <summary>One suggestion. <see cref="Difference"/> = statement amount minus matched total: zero for exact kinds and visible (never written off) for partial.</summary>
public sealed record MatchSuggestion(Guid StatementLineId, IReadOnlyList<Guid> LedgerLineIds, MatchKind Kind, decimal MatchedTotal, decimal Difference, bool ReferenceAgrees);

public static class StatementMatcher
{
    /// <summary>Suggests matches. Each ledger line appears in at most one suggestion and only up to its remaining amount (a partial suggestion never exceeds the statement amount). Deterministic: statement lines by date then id; reference-agreeing and nearest-date candidates first. Statement lines with no suggestion are simply absent (the difference stays visible to the caller).</summary>
    public static IReadOnlyList<MatchSuggestion> Suggest(IEnumerable<StatementLine> statement, IEnumerable<LedgerCandidate> ledger, MatchParameters p)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (!p.IsValid) throw new ArgumentException("Invalid match parameters.", nameof(p));
        var pool = ledger.Where(l => l.RemainingAmount != 0).ToList();
        var used = new HashSet<Guid>();
        var result = new List<MatchSuggestion>();
        foreach (var s in statement.Where(x => x.Amount != 0).OrderBy(x => x.Date).ThenBy(x => x.Id))
        {
            var cands = pool.Where(l => !used.Contains(l.Id) && l.Currency == s.Currency
                    && Math.Sign(l.RemainingAmount) == Math.Sign(s.Amount)
                    && Math.Abs(l.Date.DayNumber - s.Date.DayNumber) <= p.DateWindowDays)
                .OrderByDescending(l => RefAgrees(s, l)).ThenBy(l => Math.Abs(l.Date.DayNumber - s.Date.DayNumber)).ThenBy(l => l.Id).ToList();
            var one = cands.FirstOrDefault(l => l.RemainingAmount == s.Amount);
            if (one is not null) { Take(result, used, s, [one], MatchKind.OneToOne); continue; }
            var group = p.MaxGroupSize >= 2 ? FindSubset(cands, s.Amount, p.MaxGroupSize) : null;
            if (group is not null) { Take(result, used, s, group, MatchKind.OneToMany); continue; }
            if (p.AllowPartial)
            {
                var part = cands.FirstOrDefault(l => RefAgrees(s, l) && Math.Abs(l.RemainingAmount) < Math.Abs(s.Amount));
                if (part is not null) Take(result, used, s, [part], MatchKind.Partial);
            }
        }
        return result;
    }

    private static bool RefAgrees(StatementLine s, LedgerCandidate l) =>
        !string.IsNullOrWhiteSpace(s.Reference) && string.Equals(s.Reference.Trim(), l.Reference?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void Take(List<MatchSuggestion> result, HashSet<Guid> used, StatementLine s, IReadOnlyList<LedgerCandidate> lines, MatchKind kind)
    {
        foreach (var l in lines) used.Add(l.Id);
        var total = lines.Sum(l => l.RemainingAmount);
        result.Add(new MatchSuggestion(s.Id, lines.Select(l => l.Id).ToList(), kind, total, s.Amount - total, lines.All(l => RefAgrees(s, l))));
    }

    // Bounded depth-first search (at most 6 lines, candidates capped at 30 to bound the cost); first hit in candidate order wins.
    private static IReadOnlyList<LedgerCandidate>? FindSubset(List<LedgerCandidate> cands, decimal target, int max)
    {
        var c = cands.Take(30).ToList();
        var chosen = new List<LedgerCandidate>();
        bool Go(int start, decimal rest)
        {
            if (rest == 0 && chosen.Count >= 2) return true;
            if (chosen.Count == max) return false;
            for (var i = start; i < c.Count; i++)
            {
                chosen.Add(c[i]);
                if (Go(i + 1, rest - c[i].RemainingAmount)) return true;
                chosen.RemoveAt(chosen.Count - 1);
            }
            return false;
        }
        return Go(0, target) ? chosen.ToList() : null;
    }
}
