using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory;

/// <summary>1 receipt, 2 issue, 3 transfer (persisted; never renumber).</summary>
public enum StockDocType : short { Receipt = 1, Issue = 2, Transfer = 3 }

/// <summary>1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled (persisted; enforced by PostgreSQL).</summary>
public enum StockDocStatus : short { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Cancelled = 5 }

/// <summary>1 created, 2 updated, 3 submitted, 4 withdrawn, 5 approved, 6 rejected, 7 cancelled.</summary>
public enum StockEventKind : short { Created = 1, Updated = 2, Submitted = 3, Withdrawn = 4, Approved = 5, Rejected = 6, Cancelled = 7 }

/// <summary>Business audit event types of stock documents (1140-1149 of the business stream).</summary>
public static class StockAuditEvents
{
    public const short Base = 1139;                     // event type = Base + StockEventKind
    public static short Of(StockEventKind kind) => (short)(Base + (short)kind);
}

/// <summary>
/// Phase 3.8C S2c (API contract: docs/COORDINATION.md section (i)): one tracking detail row of a line of a TRACKED item: a lot row (<see cref="LotCode"/> with <see cref="BaseQuantity"/>; an item with ONLY the expiry flag names its date batch by
/// <see cref="ExpiryDate"/> alone, the lot code being that date, CQ-8) or a serial row (<see cref="Serial"/>, quantity one). Dates are "yyyy-MM-dd".
/// </summary>
public sealed record StockTrackingInput(string? LotCode, decimal? BaseQuantity, string? ExpiryDate, string? ManufacturingDate, string? Serial);

/// <summary>A stored tracking detail row of a line (the current revision of the document).</summary>
public sealed record StockTrackingView(string? LotCode, decimal BaseQuantity, string? ExpiryDate, string? ManufacturingDate, string? Serial);

public sealed record StockLineInput(Guid? ItemId, Guid? UnitId, decimal? Quantity, string? Notes, IReadOnlyList<StockTrackingInput>? Tracking = null);

/// <summary><see cref="DocType"/> is required on creation and can never change; the warehouses must fit the type (receipt: target; issue: source; transfer: both).</summary>
public sealed record StockDocumentInput(int? DocType, Guid? SourceWarehouseId, Guid? TargetWarehouseId, string? DocumentDate, string? Reference, string? Notes, IReadOnlyList<StockLineInput>? Lines);

public sealed record StockLineView(int LineNo, Guid ItemId, string ItemCode, string? ItemNameAr, string? ItemNameEn, Guid UnitId, string UnitCode, decimal Quantity, decimal Factor, decimal BaseQuantity,
    string BaseUnitCode, string? Notes, IReadOnlyList<StockTrackingView>? Tracking = null, bool IsLot = false, bool IsSerial = false, bool HasExpiry = false);

public sealed record StockEventView(long Id, int Kind, int? FromStatus, int ToStatus, Guid ActorUserId, DateTimeOffset AtUtc, string? Note);

public sealed record StockDocumentView(
    Guid Id, int DocType, int Status, Guid BranchId, Guid? SourceWarehouseId, Guid? TargetWarehouseId, string DocumentDate, string? Reference, string? Notes, string? Number, Guid? FiscalYearId,
    Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid? SubmittedBy, DateTimeOffset? SubmittedAtUtc, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionNote,
    Guid? CancelledBy, DateTimeOffset? CancelledAtUtc, string? CancelReason, long Revision, DateTimeOffset UpdatedAtUtc, IReadOnlyList<StockLineView> Lines, IReadOnlyList<StockEventView> Events);

public sealed record StockDocumentSummary(Guid Id, int DocType, int Status, string? Number, string DocumentDate, Guid BranchId, Guid? SourceWarehouseId, Guid? TargetWarehouseId, string? Reference, int LineCount, long Revision,
    DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public sealed record StockWarehouseRef(Guid Id, Guid BranchId, string Code, string? NameAr, string? NameEn, bool IsActive);
public sealed record StockUnitRef(Guid Id, string Code, string? NameAr, string? NameEn, int Decimals, decimal Factor, bool IsBase);
/// <summary>An item the document editor may pick: active, a stock item (not a service), with its base and alternate units and their exact factors to the base unit. A item tracked by lot, serial or expiry is offered only while the per-company tracking gate is ON; the server-owned flags <see cref="IsLot"/>, <see cref="IsSerial"/>, <see cref="HasExpiry"/> (from the item master) tell the UI which tracking rows the line needs (S5 contract addendum, D-521).</summary>
public sealed record StockItemRef(Guid Id, string Code, string? NameAr, string? NameEn, IReadOnlyList<StockUnitRef> Units, bool IsLot = false, bool IsSerial = false, bool HasExpiry = false);

public sealed record StockDocumentFilter(int? DocType, int? Status, Guid? WarehouseId, string? From, string? To, string? Search, IReadOnlyCollection<Guid>? VisibleWarehouses, int Offset, int Limit);
public sealed record StockDocumentPage(IReadOnlyList<StockDocumentSummary> Items, long Total);

/// <summary>Pure validation (no database): the shape of a document and its lines.</summary>
public static class StockDocumentValidation
{
    public const int MaxLines = 500;

    public sealed record Header(StockDocType Type, Guid? Source, Guid? Target, DateOnly Date, string? Reference, string? Notes);
    /// <summary>A normalised tracking detail: <see cref="Lot"/> (upper case, trimmed) or <see cref="Serial"/> (exactly one, except an expiry-date batch, which has neither: its lot code is the date) with its base quantity (a serial: one).</summary>
    public sealed record TrackingRow(string? Lot, string? Serial, decimal Quantity, DateOnly? Expiry, DateOnly? Manufactured);
    public sealed record Line(Guid ItemId, Guid UnitId, decimal Quantity, string? Notes, IReadOnlyList<TrackingRow>? Tracking = null);
    public const int MaxTrackingRowsPerLine = 5000;
    public const int MaxLotCodeLength = 50;
    public const int MaxSerialLength = 100;

    private static string? Clean(string? v)
    {
        if (v is null) return null;
        var t = v.Trim().Normalize(NormalizationForm.FormC);
        return t.Length == 0 ? null : t;
    }

    private static string? Text(string? raw, string field, int max, List<FieldError> errors)
    {
        var v = Clean(raw);
        if (v is null) return null;
        if (v.Length > max) errors.Add(new(field, "too_long"));
        else if (v.Any(char.IsControl)) errors.Add(new(field, "invalid_characters"));
        return v;
    }

    /// <summary>Quantities are exact decimals: positive, at most 10 decimals and 18 integer digits (numeric(28,10)).</summary>
    public static bool IsValidQuantity(decimal q) => q > 0 && InventoryValidation.IsValidFactor(q);

    public static bool TryNormalize(StockDocumentInput? input, StockDocType? existingType, out Header header, out List<Line> lines, out List<FieldError> errors)
    {
        errors = [];
        lines = [];
        header = default!;
        if (input is null) { errors.Add(new("body", "required")); return false; }
        StockDocType type = default;
        if (existingType is { } et)
        {
            if (input.DocType is { } t && t != (int)et) errors.Add(new("docType", "immutable"));
            type = et;
        }
        else if (input.DocType is 1 or 2 or 3) type = (StockDocType)input.DocType.Value;
        else errors.Add(new("docType", input.DocType is null ? "required" : "invalid"));
        var source = input.SourceWarehouseId == Guid.Empty ? null : input.SourceWarehouseId;
        var target = input.TargetWarehouseId == Guid.Empty ? null : input.TargetWarehouseId;
        if (errors.Count == 0)
        {
            if (type != StockDocType.Receipt && source is null) errors.Add(new("sourceWarehouseId", "required"));
            if (type != StockDocType.Issue && target is null) errors.Add(new("targetWarehouseId", "required"));
            if (type == StockDocType.Receipt && source is not null) errors.Add(new("sourceWarehouseId", "not_allowed"));
            if (type == StockDocType.Issue && target is not null) errors.Add(new("targetWarehouseId", "not_allowed"));
            if (type == StockDocType.Transfer && source is not null && source == target) errors.Add(new("targetWarehouseId", "same_warehouse"));
        }
        DateOnly date = default;
        if (Clean(input.DocumentDate) is not { } d) errors.Add(new("documentDate", "required"));
        else if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) errors.Add(new("documentDate", "invalid_date"));
        var reference = Text(input.Reference, "reference", 100, errors);
        var notes = Text(input.Notes, "notes", 1000, errors);
        var supplied = input.Lines ?? [];
        if (supplied.Count == 0) errors.Add(new("lines", "required"));
        else if (supplied.Count > MaxLines) errors.Add(new("lines", "too_many"));
        else
            for (var i = 0; i < supplied.Count; i++)
            {
                var l = supplied[i];
                var f = $"lines[{i}]";
                if (l.ItemId is null || l.ItemId == Guid.Empty) errors.Add(new(f + ".itemId", "required"));
                if (l.UnitId is null || l.UnitId == Guid.Empty) errors.Add(new(f + ".unitId", "required"));
                if (l.Quantity is null) errors.Add(new(f + ".quantity", "required"));
                else if (!IsValidQuantity(l.Quantity.Value)) errors.Add(new(f + ".quantity", "invalid_quantity"));
                var ln = Text(l.Notes, f + ".notes", 200, errors);
                var before = errors.Count;
                var tracking = NormalizeTracking(l.Tracking, f, errors);
                if (l.ItemId is { } item && l.UnitId is { } unit && l.Quantity is { } q && IsValidQuantity(q) && errors.Count == before) lines.Add(new Line(item, unit, q, ln, tracking));
            }
        if (errors.Count > 0) return false;
        header = new Header(type, source, target, date, reference, notes);
        return true;
    }

    private static string? Code(string? raw, int max, string field, List<FieldError> errors)
    {
        var v = Clean(raw)?.ToUpperInvariant();                                      // codes are stored trimmed and upper case (company migration 0054)
        if (v is null) return null;
        if (v.Length > max) errors.Add(new(field, "too_long"));
        else if (v.Any(char.IsControl)) errors.Add(new(field, "invalid_characters"));
        return v;
    }

    private static DateOnly? Day(string? raw, string field, List<FieldError> errors)
    {
        if (Clean(raw) is not { } d) return null;
        if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)) { errors.Add(new(field, "invalid_date")); return null; }
        return date;
    }

    /// <summary>Pure shape rules of the tracking detail rows of ONE line (the item flags and the quantity sums are checked against the real data in <c>ResolveLines</c>). Absent or empty gives null.</summary>
    private static IReadOnlyList<TrackingRow>? NormalizeTracking(IReadOnlyList<StockTrackingInput>? rows, string line, List<FieldError> errors)
    {
        if (rows is null || rows.Count == 0) return null;
        if (rows.Count > MaxTrackingRowsPerLine) { errors.Add(new(line + ".tracking", "too_many")); return null; }
        var result = new List<TrackingRow>();
        for (var m = 0; m < rows.Count; m++)
        {
            var r = rows[m];
            var f = $"{line}.tracking[{m}]";
            var lot = Code(r.LotCode, MaxLotCodeLength, f + ".lotCode", errors);
            var serial = Code(r.Serial, MaxSerialLength, f + ".serial", errors);
            var expiry = Day(r.ExpiryDate, f + ".expiryDate", errors);
            var made = Day(r.ManufacturingDate, f + ".manufacturingDate", errors);
            if (lot is not null && serial is not null) { errors.Add(new(f, "tracking_kind_mismatch")); continue; }
            if (lot is null && serial is null && expiry is null) { errors.Add(new(f, "required")); continue; }
            if (serial is not null)
            {
                if (r.BaseQuantity is { } sq && sq != 1m) { errors.Add(new(f + ".baseQuantity", "serial_quantity_must_be_one")); continue; }
                result.Add(new TrackingRow(null, serial, 1m, expiry, made));
            }
            else
            {
                if (r.BaseQuantity is not { } q) { errors.Add(new(f + ".baseQuantity", "required")); continue; }
                if (!IsValidQuantity(q)) { errors.Add(new(f + ".baseQuantity", "invalid_quantity")); continue; }
                result.Add(new TrackingRow(lot, null, q, expiry, made));
            }
            if (expiry is { } e && made is { } mf && mf > e) errors.Add(new(f + ".manufacturingDate", "invalid_date_range"));
        }
        return result;
    }

    /// <summary>
    /// Deterministic conversion of an entered quantity into the item's base unit: base = quantity x factor, EXACTLY (decimal arithmetic; never floating point). The result must be representable in the base unit's
    /// decimals and the entered quantity in the entered unit's decimals; otherwise the line is refused instead of being rounded (nothing is ever silently rounded).
    /// </summary>
    public static (decimal Base, string? Error) Convert(decimal quantity, decimal factor, int enteredDecimals, int baseDecimals)
    {
        if (!FitsDecimals(quantity, enteredDecimals)) return (0, "quantity_precision_exceeded");
        var b = quantity * factor;
        if (!FitsDecimals(b, baseDecimals)) return (0, "base_quantity_precision_exceeded");
        if (b > 999_999_999_999_999_999m) return (0, "invalid_quantity");
        return (b, null);
    }

    internal static bool FitsDecimals(decimal v, int decimals)
    {
        var scale = 1m;
        for (var i = 0; i < decimals; i++) scale *= 10m;
        var scaled = v * scale;
        return decimal.Truncate(scaled) == scaled;
    }
}
