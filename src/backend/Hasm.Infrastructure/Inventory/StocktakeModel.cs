using System.Globalization;
using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory;

/// <summary>1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled (persisted; enforced by PostgreSQL).</summary>
public enum StocktakeStatus : short { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Cancelled = 5 }

/// <summary>1 created, 2 updated, 3 submitted, 4 withdrawn, 5 approved, 6 rejected, 7 cancelled, 8 sheet generated.</summary>
public enum StocktakeEventKind : short { Created = 1, Updated = 2, Submitted = 3, Withdrawn = 4, Approved = 5, Rejected = 6, Cancelled = 7, SheetGenerated = 8 }

/// <summary>Business audit event types of stocktakes (1170-1179 of the business stream).</summary>
public static class StocktakeAuditEvents
{
    public const short Base = 1169;                     // event type = Base + StocktakeEventKind (1170 ... 1177)
    public static short Of(StocktakeEventKind kind) => (short)(Base + (short)kind);
}

/// <summary>A counted line: the counted quantity is optional while the sheet is a draft (not counted yet) and may be zero; a reason is required at submit when the line has a variance.</summary>
public sealed record StocktakeLineInput(Guid? ItemId, Guid? UnitId, decimal? CountedQuantity, string? Reason, IReadOnlyList<StocktakeTrackingCountInput>? Tracking = null);

/// <summary>
/// Phase 3.8C S4a (CQ-14, D-491): one count row of a TRACKED item, per lot or per serial: exactly ONE of <see cref="LotId"/> / <see cref="SerialId"/> (a registered lot or serial) or <see cref="LotCode"/> / <see cref="Serial"/> (a lot or serial that is not registered
/// yet, the surplus case, with its dates). <see cref="CountedQuantity"/> is in the BASE unit (a serial is counted 1 or 0). The counted quantity of the line is the exact sum of its rows.
/// </summary>
public sealed record StocktakeTrackingCountInput(Guid? LotId, Guid? SerialId, string? LotCode, string? Serial, string? ManufacturingDate, string? ExpiryDate, decimal? CountedQuantity);

/// <summary>A count row as stored: <see cref="BookQuantity"/> is the book quantity of that lot or serial in the warehouse as of the count date (0 when unregistered); <see cref="Variance"/> = counted - book (derived, never stored).</summary>
public sealed record StocktakeTrackingCountView(int RowNo, Guid? LotId, string? LotCode, Guid? SerialId, string? Serial, string? ManufacturingDate, string? ExpiryDate, decimal CountedQuantity, decimal BookQuantity, decimal Variance, bool Registered);

/// <summary>The warehouse is chosen on creation and never changes. The count date is also the as-of date of the book quantities.</summary>
public sealed record StocktakeInput(Guid? WarehouseId, string? CountDate, string? Reference, string? Notes, IReadOnlyList<StocktakeLineInput>? Lines);

/// <summary>Generate (or extend) the sheet: <see cref="ItemIds"/> null or empty = every item with a non-zero book quantity in the warehouse at the count date; otherwise exactly these items.</summary>
public sealed record StocktakeSheetInput(IReadOnlyList<Guid>? ItemIds);

/// <summary>
/// <see cref="BookQuantity"/> is the snapshot (base unit, as of the count date) taken when the line was last saved or at submit; <see cref="CurrentBookQuantity"/> is the same figure computed now. They differ (<see cref="Stale"/>)
/// only if a movement dated on or before the count date was posted or reversed after the snapshot. Information only: the adjustment of 3.8B-2 uses the current book quantity.
/// </summary>
public sealed record StocktakeLineView(int LineNo, Guid ItemId, string ItemCode, string? ItemNameAr, string? ItemNameEn, Guid UnitId, string UnitCode, decimal? CountedQuantity, decimal Factor, decimal? CountedBaseQuantity,
    decimal BookQuantity, decimal? Variance, string BaseUnitCode, string? Reason, decimal CurrentBookQuantity, bool Stale, IReadOnlyList<StockUnitRef>? Units = null,
    IReadOnlyList<StocktakeTrackingCountView>? Tracking = null, bool IsLot = false, bool IsSerial = false, bool HasExpiry = false);

public sealed record StocktakeView(
    Guid Id, int Status, Guid BranchId, Guid WarehouseId, string CountDate, string? Reference, string? Notes, string? Number, Guid? FiscalYearId, DateTimeOffset SnapshotAtUtc,
    Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid? SubmittedBy, DateTimeOffset? SubmittedAtUtc, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionNote,
    Guid? CancelledBy, DateTimeOffset? CancelledAtUtc, string? CancelReason, long Revision, DateTimeOffset UpdatedAtUtc, IReadOnlyList<StocktakeLineView> Lines, IReadOnlyList<StockEventView> Events,
    Guid? AdjustmentId = null, string? AdjustmentNumber = null)
{
    public bool Stale => Lines.Any(l => l.Stale);
}

public sealed record StocktakeSummary(Guid Id, int Status, string? Number, string CountDate, Guid BranchId, Guid WarehouseId, string? Reference, int LineCount, int CountedLines, int VarianceLines, long Revision,
    DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public sealed record StocktakeFilter(int? Status, Guid? WarehouseId, string? From, string? To, string? Search, IReadOnlyCollection<Guid>? VisibleWarehouses, int Offset, int Limit);
public sealed record StocktakePage(IReadOnlyList<StocktakeSummary> Items, long Total);

/// <summary>For each action, the warehouses on which the caller holds the stocktake permission.
/// <see cref="Adjust"/> (Phase 3.8B-2): where the caller may generate the adjustment of an approved stocktake (stocktake view plus <c>company.stockdocs.create</c> on the warehouse); <see cref="Post"/> and <see cref="Reverse"/>: where it may post or reverse that adjustment (<c>company.stockdocs.post</c> / <c>.reverse</c>).</summary>
public sealed record StocktakeCapabilities(IReadOnlyList<Guid> View, IReadOnlyList<Guid> Create, IReadOnlyList<Guid> Update, IReadOnlyList<Guid> Submit, IReadOnlyList<Guid> Approve, IReadOnlyList<Guid> Cancel,
    IReadOnlyList<Guid>? Adjust = null, IReadOnlyList<Guid>? Post = null, IReadOnlyList<Guid>? Reverse = null);

/// <summary>Pure validation (no database): the shape of a stocktake and its lines.</summary>
public static class StocktakeValidation
{
    /// <summary>A sheet holds at most this many items (a larger warehouse is counted in several sheets of chosen items).</summary>
    public const int MaxLines = 2000;

    public sealed record Header(Guid WarehouseId, DateOnly CountDate, string? Reference, string? Notes);
    public sealed record Line(Guid ItemId, Guid UnitId, decimal? Counted, string? Reason, IReadOnlyList<TrackingCount>? Tracking = null);

    /// <summary>A normalised tracking count row (codes trimmed, upper case; dates parsed).</summary>
    public sealed record TrackingCount(Guid? LotId, Guid? SerialId, string? LotCode, string? SerialNo, DateOnly? Mfg, DateOnly? Exp, decimal Counted);

    private static string? Code(string? v, int max) => Clean(v) is { } t && t.Length <= max ? t.ToUpperInvariant() : null;

    /// <summary>Shape of the tracking rows of one line (pure): exactly one identification per row, a counted quantity that is a valid exact decimal, dates that parse, a serial counted 1 or 0, no duplicate lot or serial.</summary>
    internal static List<TrackingCount>? NormalizeTracking(IReadOnlyList<StocktakeTrackingCountInput>? rows, string field, List<FieldError> errors)
    {
        if (rows is null || rows.Count == 0) return null;
        if (rows.Count > MaxLines) { errors.Add(new(field, "too_many")); return null; }
        var result = new List<TrackingCount>(rows.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var m = 0; m < rows.Count; m++)
        {
            var r = rows[m];
            var f = $"{field}[{m}]";
            var lotId = r.LotId == Guid.Empty ? null : r.LotId; var serialId = r.SerialId == Guid.Empty ? null : r.SerialId;
            var rawLot = Clean(r.LotCode); var rawSerial = Clean(r.Serial);
            var lotCode = Code(r.LotCode, 50); var serialNo = Code(r.Serial, 100);
            if ((rawLot is not null && lotCode is null) || (rawSerial is not null && serialNo is null)) { errors.Add(new(f + (rawLot is not null ? ".lotCode" : ".serial"), "too_long")); continue; }
            if ((lotCode ?? serialNo) is { } ctl && ctl.Any(char.IsControl)) { errors.Add(new(f + (lotCode is not null ? ".lotCode" : ".serial"), "invalid_characters")); continue; }
            if ((lotId is not null ? 1 : 0) + (serialId is not null ? 1 : 0) + (lotCode is not null ? 1 : 0) + (serialNo is not null ? 1 : 0) != 1) { errors.Add(new(f, "tracking_row_identification")); continue; }
            if (r.CountedQuantity is not { } q) { errors.Add(new(f + ".countedQuantity", "required")); continue; }
            if (!IsValidCount(q)) { errors.Add(new(f + ".countedQuantity", "invalid_quantity")); continue; }
            if ((serialId is not null || serialNo is not null) && q is not (0m or 1m)) { errors.Add(new(f + ".countedQuantity", "serial_quantity_not_whole")); continue; }
            DateOnly? mfg = null, exp = null;
            if (Clean(r.ManufacturingDate) is { } ms) { if (!DateOnly.TryParseExact(ms, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { errors.Add(new(f + ".manufacturingDate", "invalid_date")); continue; } mfg = d; }
            if (Clean(r.ExpiryDate) is { } es) { if (!DateOnly.TryParseExact(es, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { errors.Add(new(f + ".expiryDate", "invalid_date")); continue; } exp = d; }
            if ((lotId is not null || serialId is not null) && (mfg is not null || exp is not null)) { errors.Add(new(f + (mfg is not null ? ".manufacturingDate" : ".expiryDate"), "tracking_not_allowed")); continue; }   // a registered lot or serial keeps the dates of its register
            var key = lotId is { } l ? "L" + l : serialId is { } s ? "S" + s : lotCode is not null ? "C" + lotCode : "N" + serialNo;
            if (!seen.Add(key)) { errors.Add(new(f, serialId is not null || serialNo is not null ? "serial_duplicate" : "tracking_duplicate")); continue; }
            result.Add(new TrackingCount(lotId, serialId, lotCode, serialNo, mfg, exp, q));
        }
        return result;
    }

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

    /// <summary>A counted quantity is an exact decimal: zero or positive, at most 10 decimals and 18 integer digits (numeric(28,10)).</summary>
    public static bool IsValidCount(decimal q) => q == 0 || InventoryValidation.IsValidFactor(q);

    /// <summary>Variance of a line in the base unit: counted base quantity - book quantity, exact decimal arithmetic (never floating point). Null while the line is not counted.</summary>
    public static decimal? Variance(decimal? countedBase, decimal book) => countedBase is { } c ? c - book : null;

    public static bool TryNormalize(StocktakeInput? input, Guid? existingWarehouse, out Header header, out List<Line> lines, out List<FieldError> errors)
    {
        errors = [];
        lines = [];
        header = default!;
        if (input is null) { errors.Add(new("body", "required")); return false; }
        var wh = input.WarehouseId == Guid.Empty ? null : input.WarehouseId;
        if (existingWarehouse is { } ew)
        {
            if (wh is { } w && w != ew) errors.Add(new("warehouseId", "immutable"));
            wh = ew;
        }
        else if (wh is null) errors.Add(new("warehouseId", "required"));
        DateOnly date = default;
        if (Clean(input.CountDate) is not { } d) errors.Add(new("countDate", "required"));
        else if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) errors.Add(new("countDate", "invalid_date"));
        var reference = Text(input.Reference, "reference", 100, errors);
        var notes = Text(input.Notes, "notes", 1000, errors);
        var supplied = input.Lines ?? [];
        if (supplied.Count > MaxLines) errors.Add(new("lines", "too_many"));
        else
        {
            var seen = new HashSet<Guid>();
            for (var i = 0; i < supplied.Count; i++)
            {
                var l = supplied[i];
                var f = $"lines[{i}]";
                if (l.ItemId is null || l.ItemId == Guid.Empty) errors.Add(new(f + ".itemId", "required"));
                else if (!seen.Add(l.ItemId.Value)) errors.Add(new(f + ".itemId", "duplicate_item"));
                if (l.UnitId is null || l.UnitId == Guid.Empty) errors.Add(new(f + ".unitId", "required"));
                if (l.CountedQuantity is { } q && !IsValidCount(q)) errors.Add(new(f + ".countedQuantity", "invalid_quantity"));
                var reason = Text(l.Reason, f + ".reason", 200, errors);
                var tracking = NormalizeTracking(l.Tracking, f + ".tracking", errors);
                if (l.ItemId is { } item && item != Guid.Empty && l.UnitId is { } unit && unit != Guid.Empty) lines.Add(new Line(item, unit, l.CountedQuantity, reason, tracking));
            }
        }
        if (errors.Count > 0) return false;
        header = new Header(wh!.Value, date, reference, notes);
        return true;
    }
}
