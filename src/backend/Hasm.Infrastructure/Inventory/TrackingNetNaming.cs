namespace Hasm.Infrastructure.Inventory;

/// <summary>A lot or serial of one item and warehouse that may carry a net variance: <see cref="Key"/> is the lot code or the serial number (normalised), <see cref="Available"/> its book quantity, <see cref="Expiry"/> its EFFECTIVE expiry date (S3b), <see cref="FirstReceived"/> the date it was first received (for the non-binding suggestion only).</summary>
public sealed record NamingCandidate(string Key, decimal Available, DateOnly? Expiry, DateOnly? FirstReceived);

/// <summary>One lot or serial the counter names as carrying the net variance, with the base quantity it carries.</summary>
public sealed record NamedTracking(string Key, decimal Quantity);

/// <summary>
/// Phase 3.8C S4a (owner decision D-490, OQ-2 option (b), BINDING; agent decision D-491): the rules of the NAMING of the lots or serials that carry the NET variance of a tracked item and warehouse (pure, no database).
/// <para><b>The counter names them explicitly; no server rule picks which goods leave or arrive.</b> <see cref="Validate"/> only judges a naming the counter made and returns a stable refusal code: the naming must add up to the net EXACTLY
/// (<c>tracking_incomplete</c>), a lot cannot supply more than its book (<c>tracking_lot_insufficient</c>), an EXPIRED lot or serial never carries an outflow (<c>lot_expired</c>, S3a, by the effective expiry of S3b at the later of the
/// effective date and the posting date), a serial is named with the quantity one (<c>serial_quantity_not_whole</c>), no lot or serial is named twice (<c>tracking_duplicate</c>), a net of zero names nothing (CT25: no cost entry, no journal).
/// A surplus may name a lot or serial the register does not know yet (it is then registered by the adjustment, S1b source rule), but never an expired date.</para>
/// <para><see cref="SuggestShortage"/> is a NON-BINDING suggestion for a user interface (option (a) of OQ-2: the earliest expiry first, then the oldest receipt, then the key): it never writes, is never applied without the counter's explicit naming
/// and no surplus is ever suggested (a surplus goes to the lot the counter names, never auto-created).</para>
/// NOTE: the posting of a tracked adjustment is NOT available yet (open question OQ-8, the tracking entry table has no parent for a stock adjustment); this helper is the pure part of that slice, tested on its own.
/// </summary>
public static class TrackingNetNaming
{
    /// <summary>Null when the naming is acceptable, otherwise the stable code. <paramref name="net"/> is signed (negative = shortage); <paramref name="operativeDate"/> is the later of the effective date and the posting date.</summary>
    public static string? Validate(decimal net, bool serialItem, IReadOnlyList<NamingCandidate> registered, IReadOnlyList<NamedTracking>? named, DateOnly operativeDate)
    {
        named ??= [];
        if (net == 0) return named.Count == 0 ? null : "tracking_not_allowed";
        if (named.Count == 0) return "tracking_required";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        decimal sum = 0;
        foreach (var n in named)
        {
            if (string.IsNullOrWhiteSpace(n.Key)) return "tracking_required";
            if (!seen.Add(n.Key)) return serialItem ? "serial_duplicate" : "tracking_duplicate";
            if (n.Quantity <= 0) return "invalid_quantity";
            if (serialItem && n.Quantity != 1m) return "serial_quantity_not_whole";
            var reg = registered.FirstOrDefault(r => r.Key == n.Key);
            if (net < 0)
            {
                if (reg is null) return "tracking_not_found";
                if (TrackingExpiry.IsExpired(reg.Expiry, operativeDate)) return "lot_expired";
                if (n.Quantity > reg.Available) return "tracking_lot_insufficient";
            }
            else if (reg is not null && TrackingExpiry.IsExpired(reg.Expiry, operativeDate)) return "lot_expired";
            sum += n.Quantity;
        }
        return sum == Math.Abs(net) ? null : "tracking_incomplete";
    }

    /// <summary>
    /// NON-BINDING suggestion for a shortage (never applied server-side): walks the NOT EXPIRED lots or serials with stock by earliest expiry (no expiry last), then oldest first receipt, then key, and takes from each what it holds until the shortage is covered.
    /// Null when the stock that may leave does not cover the shortage (no suggestion, nothing partial).
    /// </summary>
    public static IReadOnlyList<NamedTracking>? SuggestShortage(decimal shortage, IReadOnlyList<NamingCandidate> candidates, DateOnly operativeDate)
    {
        if (shortage <= 0) return [];
        var order = candidates.Where(c => c.Available > 0 && !TrackingExpiry.IsExpired(c.Expiry, operativeDate))
            .OrderBy(c => c.Expiry is null ? 1 : 0).ThenBy(c => c.Expiry).ThenBy(c => c.FirstReceived is null ? 1 : 0).ThenBy(c => c.FirstReceived).ThenBy(c => c.Key, StringComparer.Ordinal);
        var result = new List<NamedTracking>(); var left = shortage;
        foreach (var c in order)
        {
            var take = Math.Min(left, c.Available);
            result.Add(new NamedTracking(c.Key, take)); left -= take;
            if (left == 0) return result;
        }
        return null;
    }
}
