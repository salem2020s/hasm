using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hasm.Infrastructure.Pricing;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// The server-sealed purchase price of one line (plan section 4, <c>purchase-pricing-snapshot-v1</c>): canonical (scale-normalized, culture-independent, fixed property order) JSON of the ENTERED values and of the
/// server-computed results, and the SHA-256 of that JSON. Source <c>entered</c> is the only source: no supplier price list exists and none is invented. The arithmetic is the one of the sale path
/// (<see cref="PricingEngine"/>: net unit price = round(price x (1 - discount / 100)), line net = round(net x quantity), the company's pricing decimals) so a purchase and a sale never round differently.
/// <see cref="Verify"/> recomputes everything from the stored values and cross-checks the stored columns: TAMPER-EVIDENCE, not authentication (that is the audit chain's job).
/// </summary>
public static class PurchasePricingSnapshots
{
    public const string Version = "purchase-pricing-snapshot-v1";
    /// <summary>The only price source of this slice (persisted; never renumber).</summary>
    public const short SourceEntered = 1;
    public const string SourceName = "entered";
    private const string RuleRef = "purchase-entered";

    /// <summary>What is sealed for a line: the values the server took from the document line (never from the client) and the values the actor entered.</summary>
    public sealed record Entry(Guid DocumentId, int LineNo, Guid SupplierId, Guid ItemId, Guid UnitId, decimal Quantity, string Currency, DateOnly DocumentDate, decimal UnitPrice, decimal DiscountPercent, DateOnly? ExpectedDate, string Evidence, Guid Actor);

    public sealed record Sealed(string Json, string Hash, decimal NetUnitPrice, decimal LineNet);

    /// <summary>The columns of a stored line that the snapshot must agree with.</summary>
    public sealed record Stored(Guid DocumentId, int LineNo, Guid SupplierId, Guid ItemId, Guid UnitId, decimal Quantity, string Currency, decimal UnitPrice, decimal DiscountPercent, DateOnly? ExpectedDate, decimal NetUnitPrice, decimal LineNet,
        short PriceSource, string Evidence, string SnapshotVersion, string Snapshot, string SnapshotHash, Guid SealedBy);

    private sealed class CanonicalDecimal : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => decimal.Parse(reader.GetString()!, CultureInfo.InvariantCulture);
        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
            writer.WriteStringValue((value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture));
    }
    // the encoder is pinned (only the characters JSON requires are escaped; no runtime-dependent escaping of '+', '<' or non-ASCII text), so a stored snapshot re-serializes identically on every runtime
    private static readonly JsonSerializerOptions Canonical = new() { Converters = { new CanonicalDecimal() }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Day(DateOnly? d) => d is { } v ? v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";

    /// <summary>The company policy with the margin control off: a purchase has no sale margin (the policy's decimals are the only part used).</summary>
    private static PricingPolicy Arithmetic(int priceDecimals, int moneyDecimals) => new(priceDecimals, moneyDecimals);

    private static PricingResult Calculate(int priceDecimals, int moneyDecimals, string currency, DateOnly date, Guid item, Guid unit, decimal quantity, decimal price, decimal discount) =>
        PricingEngine.Calculate(Arithmetic(priceDecimals, moneyDecimals), new PricingRequest(date, currency, item, null, unit, quantity),
            new ResolvedPricing(price, RuleRef, discount, discount > 0m ? RuleRef : null, []));

    /// <summary>Computes the net and the line net with the engine (a refusal is a <see cref="PricingException"/> with the engine's code) and seals the canonical content.</summary>
    public static Sealed Seal(Entry e, int priceDecimals, int moneyDecimals)
    {
        var result = Calculate(priceDecimals, moneyDecimals, e.Currency, e.DocumentDate, e.ItemId, e.UnitId, e.Quantity, e.UnitPrice, e.DiscountPercent);
        var json = Json(e, priceDecimals, moneyDecimals, result.NetUnitPrice, result.LineNet);
        return new(json, HashOf(json), result.NetUnitPrice, result.LineNet);
    }

    private static string Json(Entry e, int priceDecimals, int moneyDecimals, decimal net, decimal lineNet) =>
        JsonSerializer.Serialize(new
        {
            Version,
            Source = SourceName,
            e.DocumentId,
            e.LineNo,
            e.SupplierId,
            e.ItemId,
            e.UnitId,
            e.Quantity,
            Currency = e.Currency.Trim().ToUpperInvariant(),
            DocumentDate = Day(e.DocumentDate),
            PriceDecimals = priceDecimals,
            MoneyDecimals = moneyDecimals,
            e.UnitPrice,
            e.DiscountPercent,
            NetUnitPrice = net,
            LineNet = lineNet,
            ExpectedDate = Day(e.ExpectedDate),
            Evidence = e.Evidence,
            e.Actor,
        }, Canonical);

    public static string HashOf(string json) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();

    /// <summary>
    /// True only when the version and source are known, the stored hash matches the stored JSON, the JSON agrees with every stored column, and recomputing the net and the line net from the JSON's own values
    /// reproduces the JSON AND the columns. A malformed snapshot is invalid evidence, never a crash.
    /// </summary>
    public static bool Verify(Stored s)
    {
        try
        {
            if (s.SnapshotVersion != Version || s.PriceSource != SourceEntered) return false;
            if (!string.Equals(HashOf(s.Snapshot), s.SnapshotHash, StringComparison.Ordinal)) return false;
            using var doc = JsonDocument.Parse(s.Snapshot);
            var r = doc.RootElement;
            string Str(string n) => r.GetProperty(n).GetString()!;
            decimal Dec(string n) => decimal.Parse(Str(n), CultureInfo.InvariantCulture);
            if (Str("Version") != Version || Str("Source") != SourceName) return false;
            var documentId = r.GetProperty("DocumentId").GetGuid(); var supplier = r.GetProperty("SupplierId").GetGuid(); var item = r.GetProperty("ItemId").GetGuid(); var unit = r.GetProperty("UnitId").GetGuid(); var actor = r.GetProperty("Actor").GetGuid();
            var lineNo = r.GetProperty("LineNo").GetInt32(); var pd = r.GetProperty("PriceDecimals").GetInt32(); var md = r.GetProperty("MoneyDecimals").GetInt32();
            var qty = Dec("Quantity"); var price = Dec("UnitPrice"); var disc = Dec("DiscountPercent"); var net = Dec("NetUnitPrice"); var lineNet = Dec("LineNet");
            var currency = Str("Currency"); var date = DateOnly.ParseExact(Str("DocumentDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            DateOnly? expected = Str("ExpectedDate") is { Length: > 0 } x ? DateOnly.ParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
            var evidence = Str("Evidence");
            if (documentId != s.DocumentId || lineNo != s.LineNo || supplier != s.SupplierId || item != s.ItemId || unit != s.UnitId || qty != s.Quantity || currency != s.Currency.Trim().ToUpperInvariant() || price != s.UnitPrice || disc != s.DiscountPercent
                || expected != s.ExpectedDate || net != s.NetUnitPrice || lineNet != s.LineNet || evidence != s.Evidence || actor != s.SealedBy) return false;
            var again = Calculate(pd, md, currency, date, item, unit, qty, price, disc);
            if (again.NetUnitPrice != net || again.LineNet != lineNet) return false;
            return string.Equals(Json(new Entry(documentId, lineNo, supplier, item, unit, qty, currency, date, price, disc, expected, evidence, actor), pd, md, again.NetUnitPrice, again.LineNet), s.Snapshot, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is PricingException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException or OverflowException) { return false; }
    }
}
