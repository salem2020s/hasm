using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationAuditDetailsTests
{
    private static readonly Guid A = new(1, 0, 0, new byte[8]), B = new(2, 0, 0, new byte[8]);
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact] public void Event_numbers_pinned() { Assert.Equal(1134, ReservationAuditEvents.Created); Assert.Equal(1135, ReservationAuditEvents.Released); Assert.Equal(1136, ReservationResolutionAuditEvents.Requested); Assert.Equal(1137, ReservationResolutionAuditEvents.Approved); }
    [Fact] public void Created_is_deterministic_and_fixed_order() { var t = ReservationAuditDetails.Created(A, B, 2.50m, T); Assert.Equal(t, ReservationAuditDetails.Created(A, B, 2.5m, T)); Assert.Equal($"reservation item={A} warehouse={B} qty=2.5 expires=2026-12-15T10:00:00.0000000Z", t); }
    [Fact] public void Released_text() { Assert.Equal($"reservation={A} warehouse={B} released reason=done", ReservationAuditDetails.Released(A, B, "done")); }
    [Fact] public void Control_characters_stripped() { Assert.Equal("ab", ReservationAuditDetails.SanitizeReason("a\r\n\tb")); }
    [Fact] public void Reason_length_bounded() { Assert.Equal(200, ReservationAuditDetails.SanitizeReason(new string('x', 500)).Length); }
    [Fact] public void Resolution_requested_orders_ids() { var t = ReservationAuditDetails.ResolutionRequested("REV1", B, 3m, [B, A], "why"); Assert.Contains($"reservations={A},{B}", t); Assert.StartsWith("resolution_requested reversal=REV1", t); }
    [Fact] public void Resolution_approved_text() { Assert.Equal($"resolution_approved resolution={A} approval={B} warehouse={B} requested_by={A} released=2", ReservationAuditDetails.ResolutionApproved(A, B, B, A, 2)); }
    [Fact] public void Null_reason_is_empty() { Assert.Equal("", ReservationAuditDetails.SanitizeReason(null)); }
    [Theory] [InlineData("\u202Eabc")] [InlineData("a\u202Ab")] [InlineData("a\u2066b\u2069")] [InlineData("a\u200Bb")] [InlineData("a\u200Db")] [InlineData("\uFEFFab")] [InlineData("a\u200Eb\u200F")]
    public void Bidi_and_zero_width_characters_are_stripped(string raw) { var o = ReservationAuditDetails.SanitizeReason(raw); Assert.Equal(raw.Where(c => !char.IsControl(c) && c is not ('\u202A' or '\u202B' or '\u202C' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069' or '\u200B' or '\u200C' or '\u200D' or '\uFEFF' or '\u200E' or '\u200F')).Aggregate("", (s, c) => s + c), o); }
    [Fact] public void Arabic_text_survives_sanitising() { Assert.Equal("سبب الحجز", ReservationAuditDetails.SanitizeReason("سبب الحجز")); }
}
