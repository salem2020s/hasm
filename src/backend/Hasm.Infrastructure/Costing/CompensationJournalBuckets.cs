using System.Collections.Immutable;
using System.Globalization;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// One compensation journal of an execution (executor plan section 4, CI): the lines of the approved plan that share one date and period, in the plan's own line order, with the deterministic
/// bucket number (1..n) and the source key that makes a repeat impossible (A6, TM-D12).
/// </summary>
internal sealed record CompensationJournalBucket(int BucketNo, string SourceKey, DateOnly Date, Guid? PeriodId, Guid BranchId, ImmutableArray<CompensationLine> Lines);

/// <summary>
/// Pure grouping of the approved compensation lines into journals (no database). Rules, and the only choices made here:
/// <list type="bullet">
/// <item>One journal per (entry date, period): TM-D8(a) "one entry per affected period, dated at the affected original operation"; a journal carries one date, so lines of different dates never share one.
/// Every line keeps its own branch and account (D-044, TM-D8(a)); nothing is netted, merged or re-dated.</item>
/// <item>Each affected original posting contributes a Dr/Cr pair of equal amounts (the calculator), so every journal balances; a group that does not balance is refused (<c>compensation_bucket_unbalanced</c>).</item>
/// <item>The journal header branch is the branch of the group's first line (the header needs one branch; line branches are preserved). Proposed default, recorded as owner-facing question CI-Q2.</item>
/// <item>Bucket numbers follow the order (date, period id, first line number); the source key is <c>stock-compensation:&lt;plan id&gt;:&lt;bucket&gt;</c> (a SYSTEM key, 100 characters at most).</item>
/// </list>
/// </summary>
internal static class CompensationJournalBuckets
{
    internal const string SourceKeyPrefix = "stock-compensation:";

    internal static string SourceKey(Guid planId, int bucketNo) => SourceKeyPrefix + planId.ToString("D") + ":" + bucketNo.ToString(CultureInfo.InvariantCulture);

    /// <summary>Groups the lines (in plan line order). Empty input gives no bucket. Throws <see cref="CostingException"/> when a line is not a positive debit XOR credit or a group does not balance.</summary>
    internal static ImmutableArray<CompensationJournalBucket> Group(Guid planId, IReadOnlyList<CompensationLine> lines)
    {
        foreach (var l in lines)
            if (l.Debit < 0m || l.Credit < 0m || (l.Debit > 0m) == (l.Credit > 0m)) throw new CostingException("compensation_line_invalid");
        var groups = lines.Select((l, i) => (Line: l, Index: i))
            .GroupBy(x => (x.Line.Date, x.Line.PeriodId))
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.PeriodId?.ToString("D") ?? "", StringComparer.Ordinal).ThenBy(g => g.Min(x => x.Index))
            .ToArray();
        var result = ImmutableArray.CreateBuilder<CompensationJournalBucket>(groups.Length);
        for (var n = 0; n < groups.Length; n++)
        {
            var ordered = groups[n].OrderBy(x => x.Index).Select(x => x.Line).ToImmutableArray();
            if (ordered.Sum(l => l.Debit) != ordered.Sum(l => l.Credit)) throw new CostingException("compensation_bucket_unbalanced");
            result.Add(new CompensationJournalBucket(n + 1, SourceKey(planId, n + 1), groups[n].Key.Date, groups[n].Key.PeriodId, ordered[0].BranchId, ordered));
        }
        return result.MoveToImmutable();
    }

    /// <summary>Whether the lines a journal really holds (account, branch, base debit, base credit) are exactly the bucket's lines as a multiset (scale ignored): the check made before commit (executor plan CI).</summary>
    internal static bool Equal(CompensationJournalBucket bucket, IEnumerable<(Guid Account, Guid Branch, decimal Debit, decimal Credit)> journalLines)
    {
        static string K((Guid Account, Guid Branch, decimal Debit, decimal Credit) l) =>
            l.Account.ToString("D") + "|" + l.Branch.ToString("D") + "|" + l.Debit.ToString("0.############################", CultureInfo.InvariantCulture) + "|" + l.Credit.ToString("0.############################", CultureInfo.InvariantCulture);
        var expected = bucket.Lines.Select(l => K((l.AccountId, l.BranchId, l.Debit, l.Credit))).Order(StringComparer.Ordinal);
        return expected.SequenceEqual(journalLines.Select(K).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }
}
