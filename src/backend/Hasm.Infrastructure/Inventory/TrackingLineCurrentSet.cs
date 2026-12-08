using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using L = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentLine;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// The ONE definition of "the current tracking details of a stock document" (Phase 3.8C S2c; PR 604 M1, PR 627 L-5), shared by the document read (<see cref="StockDocumentService"/>) and the line trace (<see cref="TrackingTraceService"/>)
/// so the two reads cannot diverge: a tracking row counts only (a) in the highest revision set of its document (every save of a draft writes a complete new set), (b) for a line that still carries the row's item, and (c) while that item is tracked.
/// SQL fragments only; the tracking table is aliased <c>t</c> and the document-line table gets the alias the caller names.
/// </summary>
internal static class TrackingLineCurrentSet
{
    /// <summary>The FROM clause: the tracking row, its document line (same document, line number and item) and the tracked-item check.</summary>
    public static string From(string lineAlias) =>
        $"{TL.Table} t JOIN {L.Table} {lineAlias} ON {lineAlias}.{L.DocumentId} = t.{TL.DocumentId} AND {lineAlias}.{L.LineNo} = t.{TL.LineNo} AND {lineAlias}.{L.ItemId} = t.{TL.ItemId} " +
        $"JOIN {I.Table} ti ON ti.{I.Id} = t.{TL.ItemId} AND (ti.{I.IsLot} OR ti.{I.IsSerial} OR ti.{I.HasExpiry})";

    /// <summary>The predicate (no WHERE keyword): the document (named by <paramref name="documentParameter"/>, for example <c>@id</c>) and its highest revision set.</summary>
    public static string Predicate(string documentParameter) =>
        $"t.{TL.DocumentId} = {documentParameter} AND t.{TL.DocumentRevision} = (SELECT max(m.{TL.DocumentRevision}) FROM {TL.Table} m WHERE m.{TL.DocumentId} = {documentParameter})";
}
