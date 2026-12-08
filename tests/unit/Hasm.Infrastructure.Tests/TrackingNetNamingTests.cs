using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.8C S4a (D-490 option (b), D-491): the pure rules of the NAMING of the lots or serials that carry the net variance, and the non-binding suggestion (never a server rule).</summary>
public class TrackingNetNamingTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static NamingCandidate Lot(string key, decimal qty, string? exp = null, string? received = null) => new(key, qty, exp is null ? null : DateOnly.Parse(exp), received is null ? null : DateOnly.Parse(received));
    private static NamedTracking N(string key, decimal q) => new(key, q);
    private static readonly IReadOnlyList<NamingCandidate> Stock = [Lot("A", 5m, "2027-01-01", "2026-01-01"), Lot("B", 5m, "2026-12-30", "2026-02-01"), Lot("C", 5m, null, "2025-01-01"), Lot("OLD", 5m, "2026-12-08", "2024-01-01")];

    [Fact] public void A_zero_net_names_nothing() { Assert.Null(TrackingNetNaming.Validate(0m, false, Stock, [], Today)); Assert.Equal("tracking_not_allowed", TrackingNetNaming.Validate(0m, false, Stock, [N("A", 1m)], Today)); }
    [Fact] public void A_net_without_a_naming_is_refused() => Assert.Equal("tracking_required", TrackingNetNaming.Validate(-2m, false, Stock, null, Today));
    [Fact] public void The_naming_must_add_up_to_the_net_exactly_both_ways()
    {
        Assert.Null(TrackingNetNaming.Validate(-3m, false, Stock, [N("A", 1m), N("B", 2m)], Today));
        Assert.Equal("tracking_incomplete", TrackingNetNaming.Validate(-3m, false, Stock, [N("A", 1m), N("B", 1m)], Today));
        Assert.Equal("tracking_incomplete", TrackingNetNaming.Validate(-3m, false, Stock, [N("A", 2m), N("B", 2m)], Today));
        Assert.Equal("tracking_incomplete", TrackingNetNaming.Validate(2.5m, false, Stock, [N("A", 2.4m)], Today));
        Assert.Null(TrackingNetNaming.Validate(2.5m, false, Stock, [N("NEW", 2.5m)], Today));
    }
    [Fact] public void A_lot_cannot_supply_more_than_its_book_and_must_be_known_for_a_shortage()
    {
        Assert.Equal("tracking_lot_insufficient", TrackingNetNaming.Validate(-6m, false, Stock, [N("A", 6m)], Today));
        Assert.Equal("tracking_not_found", TrackingNetNaming.Validate(-1m, false, Stock, [N("UNKNOWN", 1m)], Today));
    }
    [Fact] public void An_expired_lot_never_carries_an_outflow_and_the_boundary_day_is_expired()
    {
        Assert.Equal("lot_expired", TrackingNetNaming.Validate(-1m, false, Stock, [N("OLD", 1m)], Today));
        Assert.Null(TrackingNetNaming.Validate(-1m, false, Stock, [N("B", 1m)], Today));
        Assert.Equal("lot_expired", TrackingNetNaming.Validate(-1m, false, Stock, [N("B", 1m)], new DateOnly(2026, 12, 30)));          // the operative date is the LATER of the effective and the posting date
    }
    [Fact] public void A_surplus_into_an_expired_registered_lot_is_refused_and_a_new_lot_is_allowed()
    {
        Assert.Equal("lot_expired", TrackingNetNaming.Validate(1m, false, Stock, [N("OLD", 1m)], Today));
        Assert.Null(TrackingNetNaming.Validate(1m, false, Stock, [N("FRESH", 1m)], Today));
    }
    [Fact] public void Serials_are_named_with_quantity_one_and_never_twice()
    {
        var serials = new[] { Lot("S1", 1m), Lot("S2", 1m) };
        Assert.Null(TrackingNetNaming.Validate(-2m, true, serials, [N("S1", 1m), N("S2", 1m)], Today));
        Assert.Equal("serial_quantity_not_whole", TrackingNetNaming.Validate(-2m, true, serials, [N("S1", 2m)], Today));
        Assert.Equal("serial_duplicate", TrackingNetNaming.Validate(-2m, true, serials, [N("S1", 1m), N("S1", 1m)], Today));
        Assert.Equal("tracking_duplicate", TrackingNetNaming.Validate(-2m, false, Stock, [N("A", 1m), N("A", 1m)], Today));
        Assert.Equal("invalid_quantity", TrackingNetNaming.Validate(-1m, false, Stock, [N("A", 0m), N("B", 1m)], Today));
    }
    [Fact] public void The_suggestion_is_earliest_expiry_first_then_oldest_receipt_skips_expired_and_never_covers_a_surplus()
    {
        var s = TrackingNetNaming.SuggestShortage(7m, Stock, Today)!;
        Assert.Equal(["B:5", "A:2"], s.Select(x => $"{x.Key}:{x.Quantity}"));                                       // B expires first (OLD is expired and skipped), then A, the lot without expiry last
        Assert.Null(TrackingNetNaming.Validate(-7m, false, Stock, s, Today));                                         // a suggestion is always a valid naming
        Assert.Equal(["B:5", "A:5", "C:5"], TrackingNetNaming.SuggestShortage(15m, Stock, Today)!.Select(x => $"{x.Key}:{x.Quantity}"));
        Assert.Null(TrackingNetNaming.SuggestShortage(16m, Stock, Today));                                           // the expired lot cannot make up the difference: no partial suggestion
        Assert.Empty(TrackingNetNaming.SuggestShortage(0m, Stock, Today)!);
        Assert.Empty(TrackingNetNaming.SuggestShortage(-3m, Stock, Today)!);                                         // a surplus is never suggested
    }
    [Fact] public void The_suggestion_is_deterministic_on_ties()
    {
        var tie = new[] { Lot("Z", 1m, "2027-01-01", "2026-01-01"), Lot("M", 1m, "2027-01-01", "2026-01-01"), Lot("N", 1m, "2027-01-01", "2025-06-01") };
        Assert.Equal(["N", "M"], TrackingNetNaming.SuggestShortage(2m, tie, Today)!.Select(x => x.Key));
        Assert.Equal(["N", "M"], TrackingNetNaming.SuggestShortage(2m, [.. tie.Reverse()], Today)!.Select(x => x.Key));
    }
}
