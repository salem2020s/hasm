using System.Globalization;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The deterministic idempotency key of one physical event of a commercial document (docs/PHASE-3.13.md principle 2 and section 7): <c>commdoc:&lt;document id&gt;:physical:&lt;n&gt;</c>, n the 1-based ordinal of the event on that document.
/// The key carries no company: it is unique PER COMPANY (the later event table enforces that), and a document id is globally unique anyway. The same document and ordinal always give the same key (a replay finds the original).
/// </summary>
public static class PhysicalEventKey
{
    public static string Of(Guid documentId, int ordinal)
    {
        if (documentId == Guid.Empty) throw new ArgumentException("A document id is required.", nameof(documentId));
        if (ordinal < 1) throw new ArgumentOutOfRangeException(nameof(ordinal), ordinal, "The ordinal of a physical event starts at 1.");
        return string.Create(CultureInfo.InvariantCulture, $"commdoc:{documentId:D}:physical:{ordinal}");
    }
}
