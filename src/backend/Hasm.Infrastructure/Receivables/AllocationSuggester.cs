namespace Hasm.Infrastructure.Receivables;

/// <summary>One proposed line: allocate <see cref="Amount"/> to <see cref="DocumentId"/> (a PROPOSAL, never applied by itself).</summary>
public sealed record AllocationSuggestionLine(Guid DocumentId, decimal Amount);

/// <summary>The proposal: the lines (oldest due date first), the part of the source that stays unallocated, and the documents left out with the reason.</summary>
public sealed record AllocationSuggestion(IReadOnlyList<AllocationSuggestionLine> Lines, decimal Unallocated, IReadOnlyList<(Guid DocumentId, string Reason)> Skipped, IReadOnlyList<Guid> Undated);

/// <summary>
/// The PURE suggestion function of SRS 10 ("by due date"; docs/PHASE-3.17.md section 5, R3): given the open amount of a source (voucher or credit document), its party and currency, and the open items, it proposes allocations oldest due date first, ties by
/// document number then id (deterministic), the last item partially. It reads nothing and writes nothing, never applies itself (the proposal goes through request and independent approval), and invents no rule: an item of another party or currency is
/// skipped (<c>party_mismatch</c>, <c>currency_mismatch</c>), an item with no sealed due date is listed in the separate <see cref="AllocationSuggestion.Undated"/> category (owner decision Q-R3-1: it stays available for authorized MANUAL allocation, is never proposed automatically, and no due date is ever invented), an item with nothing open is skipped (<c>nothing_open</c>).
/// </summary>
public static class AllocationSuggester
{
    public static AllocationSuggestion Suggest(decimal sourceOpen, Guid partyId, string currency, IReadOnlyCollection<OpenItem> items)
    {
        var skipped = new List<(Guid, string)>(); var undated = new List<Guid>();
        var eligible = new List<OpenItem>();
        foreach (var item in items)
        {
            if (item.PartyId != partyId) skipped.Add((item.DocumentId, "party_mismatch"));
            else if (!string.Equals(item.Currency, currency, StringComparison.OrdinalIgnoreCase)) skipped.Add((item.DocumentId, "currency_mismatch"));
            else if (item.OpenAmount <= 0m) skipped.Add((item.DocumentId, "nothing_open"));
            else if (item.DueDate is null) undated.Add(item.DocumentId);
            else eligible.Add(item);
        }
        var remaining = Math.Max(sourceOpen, 0m);
        var lines = new List<AllocationSuggestionLine>();
        foreach (var item in eligible.OrderBy(i => i.DueDate).ThenBy(i => i.OfficialNumber, StringComparer.Ordinal).ThenBy(i => i.DocumentId))
        {
            if (remaining <= 0m) break;
            var take = Math.Min(remaining, item.OpenAmount);
            lines.Add(new AllocationSuggestionLine(item.DocumentId, take));
            remaining -= take;
        }
        return new AllocationSuggestion(lines, remaining, skipped, undated);
    }
}
