using System.Globalization;
using System.Text;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>B2-RES-5: deterministic audit Detail text (fixed key=value order, invariant culture). No new event number is allocated; see ReservationAuditEvents 1134/1135 and ReservationResolutionAuditEvents 1136/1137.</summary>
public static class ReservationAuditDetails
{
    public const int MaxReasonLength = 200;

    public static string SanitizeReason(string? reason)
    {
        var sb = new StringBuilder();
        foreach (var c in reason ?? "")
        {
            if (char.IsControl(c) || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;   // Cc and Cf: bidi overrides/isolates and zero-width characters cannot spoof a reviewed reason
            sb.Append(c);
            if (sb.Length >= MaxReasonLength) break;
        }
        return sb.ToString().Trim();
    }

    private static string D(decimal v) => v.ToString("0.##########", CultureInfo.InvariantCulture);

    public static string Created(Guid itemId, Guid warehouseId, decimal quantity, DateTimeOffset expiresAtUtc) =>
        $"reservation item={itemId} warehouse={warehouseId} qty={D(quantity)} expires={expiresAtUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)}";

    public static string Released(Guid reservationId, Guid warehouseId, string? reason) =>
        $"reservation={reservationId} warehouse={warehouseId} released reason={SanitizeReason(reason)}";

    public static string ResolutionRequested(string reversalRef, Guid warehouseId, decimal shortfall, IEnumerable<Guid> reservationIds, string? reason) =>
        $"resolution_requested reversal={SanitizeReason(reversalRef)} warehouse={warehouseId} shortfall={D(shortfall)} reservations={string.Join(',', reservationIds.OrderBy(i => i))} reason={SanitizeReason(reason)}";

    public static string ResolutionApproved(Guid resolutionId, Guid approvalId, Guid warehouseId, Guid requestedBy, int released) =>
        $"resolution_approved resolution={resolutionId} approval={approvalId} warehouse={warehouseId} requested_by={requestedBy} released={released.ToString(CultureInfo.InvariantCulture)}";
}
