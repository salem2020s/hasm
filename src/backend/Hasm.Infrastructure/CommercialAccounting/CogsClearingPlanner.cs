namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable refusal codes of the pure COGS clearing planner (design `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md` C3/C4; data, not error codes). The judgement refusals of S4d3-3 are NOT here.</summary>
public static class CogsClearingRefusals
{
    /// <summary>An invoice link quantity above the not-yet-recognised quantity of its delivery line (executed minus the quantity already taken from K).</summary>
    public const string InvoiceExceedsUnrecognised = "cogs_invoice_exceeds_unrecognised";
    /// <summary>The cumulative returned quantity of a delivery line would exceed its executed quantity (refused on the COGS side whatever the stock-in decides, F-L3).</summary>
    public const string ReturnExceedsExecuted = "cogs_return_exceeds_executed";
    /// <summary>The stock-in credit T differs from the attributed cost of the returned quantity beyond the tolerance (OQ-4).</summary>
    public const string ReturnValueMismatch = "cogs_return_value_mismatch";
    /// <summary>The COGS account C of the event equals the account holding the line's cost (its recorded cost holder): the clearing cannot be planned. Design code of C4: the mapping at the revenue event no longer differs from the issue (equal-account timing judgement is S4d3-3, which should refuse earlier).</summary>
    public const string AccountChanged = "cogs_account_changed";
}

/// <summary>
/// The state of ONE delivery line (or direct-mode invoice line) as read by the caller, before the event being planned. <paramref name="KConsumedQuantity"/> is the quantity whose cost already left the holder account (invoice links plus earlier not-yet-recognised returns; in shape 1 it equals the executed quantity because the reclass cleared the cost at the issue);
/// <paramref name="AttributedCost"/> is the cost already cleared from the holder for that quantity; <paramref name="ReturnedQuantity"/> is the cumulative returned quantity of every kind.
/// </summary>
public sealed record CogsDeliveryLineState(string LineKey, decimal IssuedCost, decimal ExecutedQuantity, decimal KConsumedQuantity, decimal AttributedCost, decimal ReturnedQuantity, Guid HolderAccountId, bool ReclassRequired);

/// <summary>One invoice link (delivery line to invoice line) of a revenue-event document; <paramref name="CogsAccountId"/> is the COGS account C of the mapping version effective at the event.</summary>
public sealed record CogsLinkInput(string LinkKey, CogsDeliveryLineState Line, decimal Quantity, Guid CogsAccountId);

/// <summary>One returned delivery line. <paramref name="StockInCredit"/> is T, the amount the return's stock-in journal credited for this line (READ, never recomputed); <paramref name="ReturnAccountId"/> is R, the account that credit went to; <paramref name="CogsAccountId"/> is C (required when the line is <see cref="CogsDeliveryLineState.ReclassRequired"/>).</summary>
public sealed record CogsReturnInput(string ReturnKey, CogsDeliveryLineState Line, decimal Quantity, decimal StockInCredit, Guid ReturnAccountId, Guid? CogsAccountId);

/// <summary>One journal line of a plan: exactly one of debit and credit is positive.</summary>
public sealed record CogsPlanLine(Guid AccountId, decimal Debit, decimal Credit);

/// <summary>What one input event consumed: its quantity, the part taken from the holder (K) and the amount of the other part (the recognised part of a return; zero for links).</summary>
public sealed record CogsAttribution(string Key, string LineKey, decimal Quantity, decimal KQuantity, decimal KAmount, decimal OtherAmount, bool Final);

/// <summary>The result: balanced lines (empty = "no journal required", never an empty journal), the attributions for the event record, or a refusal code (then no lines).</summary>
public sealed record CogsPlan(IReadOnlyList<CogsPlanLine> Lines, IReadOnlyList<CogsAttribution> Attributions, string? Refusal)
{
    public bool IsRefused => Refusal is not null;
    public bool NoJournalRequired => Refusal is null && Lines.Count == 0;
    internal static CogsPlan Refuse(string code) => new([], [], code);
}

/// <summary>
/// PURE planner of the COGS clearing journals (Phase 3.13 S4d3-2; no database, no wiring, nothing activated). Attribution is CUMULATIVE per delivery line: the amount of an event that consumes quantity q from the holder K is
/// round(issued cost x (consumed + q) / executed) minus the amount already attributed, capped at the remaining cost; the event that brings the consumed quantity to the executed quantity takes the whole remaining cost (the residual), so a rounding
/// difference lands exactly once and the attributed total never exceeds the issued cost. The same rule serves invoice links and the not-yet-recognised part of returns (H-L1). Several events on one delivery line within one plan are processed in
/// ordinal order of their key, carrying the running state. Journals aggregate per account pair, ordered by (debit account, credit account). Malformed input throws; business refusals are returned as stable codes.
/// </summary>
public static class CogsClearingPlanner
{
    /// <summary>Dr C / Cr K for the attributed cost of each link (K = the recorded cost holder). Links of a line recorded as not reclass-required add no line (an <c>issue_on_company_k</c> delivery is invoiced without a reclass).</summary>
    public static CogsPlan PlanReclass(IReadOnlyList<CogsLinkInput> links, int minorUnits)
    {
        ArgumentNullException.ThrowIfNull(links);
        CheckMinor(minorUnits);
        if (links.Select(l => l.LinkKey).Distinct(StringComparer.Ordinal).Count() != links.Count) throw new ArgumentException("Duplicate link keys.", nameof(links));
        var state = new Dictionary<string, CogsDeliveryLineState>(StringComparer.Ordinal);
        var pairs = new SortedDictionary<(Guid, Guid), decimal>(PairComparer.Instance);
        var attributions = new List<CogsAttribution>();
        foreach (var link in links.OrderBy(l => l.LinkKey, StringComparer.Ordinal))
        {
            Check(link.LinkKey, link.Line, link.Quantity, minorUnits);
            var cur = Seed(state, link.Line);
            if (!cur.ReclassRequired) { attributions.Add(new(link.LinkKey, cur.LineKey, link.Quantity, 0m, 0m, 0m, false)); continue; }
            if (link.CogsAccountId == Guid.Empty) throw new ArgumentException("A COGS account is required.", nameof(links));
            if (link.CogsAccountId == cur.HolderAccountId) return CogsPlan.Refuse(CogsClearingRefusals.AccountChanged);
            if (link.Quantity > cur.ExecutedQuantity - cur.KConsumedQuantity) return CogsPlan.Refuse(CogsClearingRefusals.InvoiceExceedsUnrecognised);
            var (amount, final, next) = Attribute(cur, link.Quantity, minorUnits);
            state[cur.LineKey] = next;
            Add(pairs, link.CogsAccountId, cur.HolderAccountId, amount);
            attributions.Add(new(link.LinkKey, cur.LineKey, link.Quantity, link.Quantity, amount, 0m, final));
        }
        return Finish(pairs, attributions);
    }

    /// <summary>
    /// Return rows. A return consumes the not-yet-recognised quantity first (cost still in the holder): that part is Dr R / Cr H with the cumulative capped amount; the rest (recognised goods) is Dr R / Cr C with T minus the K part, so the rows always sum to T (OQ-4;
    /// a rounding difference lands in C). A line that is not reclass-required returns entirely against its holder: Dr R / Cr H for T. A part whose R equals the account to credit posts no line (H-L2). The cumulative returned quantity above executed is refused.
    /// T is compared with the proportional cost (tolerance: a currency amount supplied by the caller); the comparison is against the cumulative proportional cost of the returned quantity and the K residual is exempt only by its own deviation (F-M1). A small negative C part (a rounding difference of the K residual) becomes a reverse line Dr C / Cr K within the tolerance.
    /// </summary>
    public static CogsPlan PlanReturn(IReadOnlyList<CogsReturnInput> returns, int minorUnits, decimal tolerance)
    {
        ArgumentNullException.ThrowIfNull(returns);
        CheckMinor(minorUnits);
        if (tolerance < 0m) throw new ArgumentOutOfRangeException(nameof(tolerance));
        if (returns.Select(r => r.ReturnKey).Distinct(StringComparer.Ordinal).Count() != returns.Count) throw new ArgumentException("Duplicate return keys.", nameof(returns));
        var state = new Dictionary<string, CogsDeliveryLineState>(StringComparer.Ordinal);
        var pairs = new SortedDictionary<(Guid, Guid), decimal>(PairComparer.Instance);
        var attributions = new List<CogsAttribution>();
        foreach (var r in returns.OrderBy(x => x.ReturnKey, StringComparer.Ordinal))
        {
            Check(r.ReturnKey, r.Line, r.Quantity, minorUnits);
            if (r.StockInCredit < 0m || Round(r.StockInCredit, minorUnits) != r.StockInCredit || r.ReturnAccountId == Guid.Empty) throw new ArgumentException("A stock-in credit (a whole number of minor units) and a return account are required.", nameof(returns));
            var cur = Seed(state, r.Line);
            if (cur.ReturnedQuantity + r.Quantity > cur.ExecutedQuantity) return CogsPlan.Refuse(CogsClearingRefusals.ReturnExceedsExecuted);
            var t = r.StockInCredit;
            var proportional = Round(cur.IssuedCost * (cur.ReturnedQuantity + r.Quantity) / cur.ExecutedQuantity, minorUnits) - Round(cur.IssuedCost * cur.ReturnedQuantity / cur.ExecutedQuantity, minorUnits);
            if (!cur.ReclassRequired)
            {
                if (Math.Abs(t - proportional) > tolerance) return CogsPlan.Refuse(CogsClearingRefusals.ReturnValueMismatch);
                Add(pairs, r.ReturnAccountId, cur.HolderAccountId, t);
                state[cur.LineKey] = cur with { ReturnedQuantity = cur.ReturnedQuantity + r.Quantity };
                attributions.Add(new(r.ReturnKey, cur.LineKey, r.Quantity, 0m, 0m, t, cur.ReturnedQuantity + r.Quantity >= cur.ExecutedQuantity));
                continue;
            }
            if (r.CogsAccountId is not { } c || c == Guid.Empty) throw new ArgumentException("A COGS account is required for a reclass-required line.", nameof(returns));
            if (c == cur.HolderAccountId) return CogsPlan.Refuse(CogsClearingRefusals.AccountChanged);
            var kQty = Math.Min(r.Quantity, cur.ExecutedQuantity - cur.KConsumedQuantity);
            var kAmount = 0m; var kFinal = false; var next = cur;
            if (kQty > 0m) (kAmount, kFinal, next) = Attribute(cur, kQty, minorUnits);
            var cAmount = t - kAmount;   // may be slightly negative: a rounding difference of the K residual, then a reverse line Dr C / Cr K
            // T is compared with the CUMULATIVE proportional cost of the returned quantity (so repeated recognised returns can never over-credit C beyond the issued cost); the K residual is exempt only by its own deviation (F-M1)
            var kDrift = kFinal ? Math.Abs(kAmount - (Round(cur.IssuedCost * (cur.KConsumedQuantity + kQty) / cur.ExecutedQuantity, minorUnits) - cur.AttributedCost)) : 0m;
            if (Math.Abs(t - proportional) > tolerance + kDrift) return CogsPlan.Refuse(CogsClearingRefusals.ReturnValueMismatch);
            if (cAmount >= 0m) { Add(pairs, r.ReturnAccountId, cur.HolderAccountId, kAmount); Add(pairs, r.ReturnAccountId, c, cAmount); }
            else { Add(pairs, r.ReturnAccountId, cur.HolderAccountId, t); Add(pairs, c, cur.HolderAccountId, -cAmount); }   // Dr R T and Dr C |diff| = Cr K kAmount
            state[cur.LineKey] = next with { ReturnedQuantity = cur.ReturnedQuantity + r.Quantity };
            attributions.Add(new(r.ReturnKey, cur.LineKey, r.Quantity, kQty, kAmount, cAmount, kFinal));
        }
        return Finish(pairs, attributions);
    }

    private static (decimal Amount, bool Final, CogsDeliveryLineState Next) Attribute(CogsDeliveryLineState s, decimal qty, int minor)
    {
        var cum = s.KConsumedQuantity + qty;
        var remaining = s.IssuedCost - s.AttributedCost;
        var final = cum >= s.ExecutedQuantity;
        var amount = final ? remaining : Math.Min(Math.Max(Round(s.IssuedCost * cum / s.ExecutedQuantity, minor) - s.AttributedCost, 0m), remaining);
        return (amount, final, s with { KConsumedQuantity = cum, AttributedCost = s.AttributedCost + amount });
    }

    private static CogsDeliveryLineState Seed(Dictionary<string, CogsDeliveryLineState> state, CogsDeliveryLineState line)
    {
        if (!state.TryGetValue(line.LineKey, out var cur)) { state[line.LineKey] = cur = line; return cur; }
        if (cur.IssuedCost != line.IssuedCost || cur.ExecutedQuantity != line.ExecutedQuantity || cur.HolderAccountId != line.HolderAccountId || cur.ReclassRequired != line.ReclassRequired)
            throw new ArgumentException("Inconsistent state for one delivery line.", nameof(line));
        return cur;
    }

    private static void Check(string key, CogsDeliveryLineState l, decimal qty, int minor)
    {
        if (string.IsNullOrEmpty(key) || l is null || string.IsNullOrEmpty(l.LineKey)) throw new ArgumentException("Keys are required.");
        if (qty <= 0m || l.ExecutedQuantity <= 0m || l.IssuedCost < 0m || l.KConsumedQuantity < 0m || l.KConsumedQuantity > l.ExecutedQuantity || l.ReturnedQuantity < 0m
            || Round(l.IssuedCost, minor) != l.IssuedCost || Round(l.AttributedCost, minor) != l.AttributedCost || l.AttributedCost < 0m || l.AttributedCost > l.IssuedCost || l.HolderAccountId == Guid.Empty) throw new ArgumentException("Invalid delivery line state or quantity.");
        // the state must be the cumulative rule's own result: the attributed cost is the rounded proportional cost of the consumed quantity, the whole cost once all is consumed
        var expectedAttributed = l.KConsumedQuantity >= l.ExecutedQuantity ? l.IssuedCost : Round(l.IssuedCost * l.KConsumedQuantity / l.ExecutedQuantity, minor);
        if (l.AttributedCost != expectedAttributed) throw new ArgumentException("Inconsistent attributed cost for the consumed quantity.");
    }

    private static void CheckMinor(int m) { if (m is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(m)); }
    private static decimal Round(decimal v, int minor) => decimal.Round(v, minor, MidpointRounding.AwayFromZero);

    private static void Add(SortedDictionary<(Guid, Guid), decimal> pairs, Guid debit, Guid credit, decimal amount)
    {
        if (amount <= 0m || debit == credit) return;   // zero: no line; same account on both sides: no journal for that part
        pairs[(debit, credit)] = pairs.GetValueOrDefault((debit, credit)) + amount;
    }

    private static CogsPlan Finish(SortedDictionary<(Guid, Guid), decimal> pairs, List<CogsAttribution> attributions)
    {
        var lines = new List<CogsPlanLine>();
        foreach (var ((debit, credit), amount) in pairs) { lines.Add(new(debit, amount, 0m)); lines.Add(new(credit, 0m, amount)); }
        if (lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit)) throw new InvalidOperationException("The COGS plan is unbalanced.");
        return new(lines, attributions, null);
    }

    private sealed class PairComparer : IComparer<(Guid, Guid)>
    {
        public static readonly PairComparer Instance = new();
        public int Compare((Guid, Guid) x, (Guid, Guid) y) { var c = x.Item1.CompareTo(y.Item1); return c != 0 ? c : x.Item2.CompareTo(y.Item2); }
    }
}
