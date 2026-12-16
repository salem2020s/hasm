using System.Collections.Immutable;
using System.Globalization;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// One compensation journal of an execution (executor plan section 4, CI): the lines of the approved plan that belong to ONE affected original posting, in the plan's own line order, with the deterministic
/// bucket number (1..n) and the source key that makes a repeat impossible (A6, TM-D12).
/// </summary>
internal sealed record CompensationJournalBucket(int BucketNo, string SourceKey, Guid PostingId, DateOnly Date, Guid? PeriodId, Guid BranchId, ImmutableArray<CompensationLine> Lines);

/// <summary>
/// Pure grouping of the approved compensation lines into journals (no database). Rules (review ruling CI-Q2, routine decision D-048):
/// <list type="bullet">
/// <item>ONE journal per affected ORIGINAL posting (<see cref="CompensationLine.PostingId"/>): each compensation is a separate adjustment document traceable 1:1 to the document it corrects (D-044). The calculator emits one
/// balanced Dr/Cr pair per posting, so date and period are single by construction (a posting whose lines differ in date or period is refused, <c>compensation_bucket_mixed</c>) and a journal never reaches the line limit.
/// Every line keeps its own branch, account, amount, date and period (TM-D8(a)); nothing is netted, merged or re-dated.</item>
/// <item>The header branch is the branch of the ORIGINAL posting's journal header when the caller supplies it, otherwise the branch of the posting's first debit line.</item>
/// <item>Bucket numbers follow (date, first line number); the source key is <c>stock-compensation:&lt;plan id&gt;:&lt;bucket&gt;</c> (a SYSTEM key, 100 characters at most; the Phase 4.2 Trial counter excludes by Automatic source plus this prefix).</item>
/// </list>
/// </summary>
internal static class CompensationJournalBuckets
{
    internal const string SourceKeyPrefix = "stock-compensation:";

    internal static string SourceKey(Guid planId, int bucketNo) => SourceKeyPrefix + planId.ToString("D") + ":" + bucketNo.ToString(CultureInfo.InvariantCulture);

    /// <summary>Groups the lines (in plan line order). Empty input gives no bucket. Throws <see cref="CostingException"/> when a line is not a positive debit XOR credit, a posting mixes dates or periods, or a group does not balance.</summary>
    internal static ImmutableArray<CompensationJournalBucket> Group(Guid planId, IReadOnlyList<CompensationLine> lines, IReadOnlyDictionary<Guid, Guid>? headerBranchByPosting = null)
    {
        foreach (var l in lines)
            if (l.Debit < 0m || l.Credit < 0m || (l.Debit > 0m) == (l.Credit > 0m)) throw new CostingException("compensation_line_invalid");
        var groups = lines.Select((l, i) => (Line: l, Index: i)).GroupBy(x => x.Line.PostingId)
            .OrderBy(g => g.Min(x => x.Line.Date)).ThenBy(g => g.Min(x => x.Index)).ToArray();
        var result = ImmutableArray.CreateBuilder<CompensationJournalBucket>(groups.Length);
        for (var n = 0; n < groups.Length; n++)
        {
            var ordered = groups[n].OrderBy(x => x.Index).Select(x => x.Line).ToImmutableArray();
            if (ordered.Select(l => (l.Date, l.PeriodId)).Distinct().Count() != 1) throw new CostingException("compensation_bucket_mixed");
            if (ordered.Sum(l => l.Debit) != ordered.Sum(l => l.Credit)) throw new CostingException("compensation_bucket_unbalanced");
            var header = headerBranchByPosting is not null && headerBranchByPosting.TryGetValue(groups[n].Key, out var b) ? b : (ordered.FirstOrDefault(l => l.Debit > 0m) ?? ordered[0]).BranchId;
            result.Add(new CompensationJournalBucket(n + 1, SourceKey(planId, n + 1), groups[n].Key, ordered[0].Date, ordered[0].PeriodId, header, ordered));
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
