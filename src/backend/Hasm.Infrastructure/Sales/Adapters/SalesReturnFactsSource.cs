using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using NpgsqlTypes;

using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// The facts of ONE original sales line, loaded once (asynchronously) and then answered synchronously by <see cref="ISalesReturnFactsSource"/> (the port is synchronous, so no sync-over-async is used). A question about any other company,
/// document or line answers "nothing known" (null, empty, or the denying value), never another line's facts. <see cref="OriginalSnapshot"/> is <c>null</c> whenever the sealed net, tax or discount of the line cannot be PROVED (see
/// <see cref="SalesReturnSnapshotMapper"/>) or the amounts of earlier returns cannot be derived; the consumer then refuses with its cost-provenance code and the placeholder returned by <see cref="ReadAlreadyReturned"/> is never used.
/// </summary>
public sealed class SalesReturnFactsSource(Guid companyId, Guid documentId, int lineNo, SalesReturnOriginal? original, Guid itemId, SalesReturnAmounts? originalSnapshot,
    SalesReturnAmounts? alreadyReturned, IReadOnlyList<SalesDeliveredIdentity> delivered, IReadOnlyList<SalesSerialFact> serials, IReadOnlyList<SalesLotFact>? lots, int baseMinorUnits) : ISalesReturnFactsSource
{
    private bool Is(Guid company, Guid document, int line) => company == companyId && document == documentId && line == lineNo;

    public SalesReturnOriginal? ReadOriginal(Guid company, Guid document, int line) => Is(company, document, line) ? original : null;

    public SalesReturnAmounts? ReadOriginalSnapshot(Guid company, Guid document, int line) => Is(company, document, line) ? originalSnapshot : null;

    /// <summary>Null unless the loader PROVED that no earlier return exists (then zero amounts): the amounts of earlier returns are stored nowhere, so with any earlier return they are unknown, never zero. Another company, document or line: null.</summary>
    public SalesReturnAmounts? ReadAlreadyReturned(Guid company, Guid document, int line) => Is(company, document, line) ? alreadyReturned : null;

    public Guid ReadItemId(Guid company, Guid document, int line) => Is(company, document, line) ? itemId : Guid.Empty;

    public IReadOnlyList<SalesDeliveredIdentity> ReadDeliveredIdentities(Guid company, Guid document, int line) => Is(company, document, line) ? delivered : [];

    public IReadOnlyList<SalesSerialFact> ReadSerials(Guid company, Guid item) => company == companyId && item == itemId ? serials : [];

    public IReadOnlyList<SalesLotFact>? ReadLots(Guid company, Guid item) => company == companyId && item == itemId ? lots : null;

    public int BaseMinorUnits => baseMinorUnits;
}

/// <summary>
/// Production loader of <see cref="SalesReturnFactsSource"/> over the existing read paths only: <see cref="CommercialDocumentService.GetAsync"/> (original line, party, currency, status), <see cref="DocumentLinkService.QuantitiesAsync"/> (the DERIVED returned
/// quantity), <see cref="SealedQuoteReader"/> (the sealed pricing and tax snapshots, hash and recalculation verified) and the 3.8C registers (<see cref="SqlSalesTrackingFactsReader"/>). Read only; nothing is posted, no policy is decided:
/// (1) a document that is not Approved is not final and has no sealed snapshot; (2) amounts of EARLIER returns are not stored anywhere, so when the line already has returns the snapshot is unreadable (null) instead of a replay being invented;
/// (3) no sales-document-to-stock-posting lineage exists while posting is closed (D-214), so the delivered identities of a TRACKED original are empty and a tracked return refuses at the lineage check; (4) expiry facts are nullable and an unknown expiry
/// (expiry-flagged item without an effective date) makes the lot list null. STALE-READ CAVEAT: the facts are a snapshot taken at load time (the connection is not held); they are a basis for a NON-POSTING plan only. Any future write that
/// depends on them (a posting) MUST re-read the facts inside its own transaction and lock; never persist a decision from this snapshot. The base minor units are supplied by the caller (company configuration), not guessed.
/// </summary>
public sealed class SalesReturnFactsLoader(CommercialDocumentService documents, DocumentLinkService links, CompanyDatabaseResolver resolver)
{
    public async Task<SalesReturnFactsSource?> LoadAsync(Guid companyId, Guid documentId, int lineNo, int baseMinorUnits, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || documentId == Guid.Empty || lineNo < 1) return null;
        try
        {
            var doc = await documents.GetAsync(companyId, documentId, ct);
            if (doc is null) return Empty(companyId, documentId, lineNo, baseMinorUnits);
            var index = -1;
            for (var i = 0; i < doc.Lines.Count; i++) if (doc.Lines[i].LineNo == lineNo) index = i;
            if (index < 0) return Empty(companyId, documentId, lineNo, baseMinorUnits);
            var line = doc.Lines[index];
            var quantities = await links.QuantitiesAsync(companyId, documentId, ct);
            var q = quantities.FirstOrDefault(x => x.LineNo == lineNo);

            await using var conn = await resolver.OpenAsync(companyId, ct);
            bool tracked, hasItem;
            await using (var iq = new NpgsqlCommand($"SELECT ({I.IsLot} OR {I.IsSerial}) FROM {I.Table} WHERE {I.Id} = @i", conn))
            {
                iq.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = line.ItemId });
                var v = await iq.ExecuteScalarAsync(ct);
                hasItem = v is bool; tracked = v is true;
            }
            if (!hasItem || q is null) return Empty(companyId, documentId, lineNo, baseMinorUnits);

            var final = doc.Status == CommercialStatus.Approved;
            var original = new SalesReturnOriginal(documentId, lineNo, doc.PartyId, doc.Currency, final, line.Quantity, q.Returned, tracked);

            SalesReturnAmounts? snapshot = null;
            if (final && q.Returned == 0m)
            {
                await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
                var sealedQuote = await SealedQuoteReader.ReadAsync(conn, tx, documentId, ct);
                snapshot = SalesReturnSnapshotMapper.Map(sealedQuote, lineNo, index, line.Quantity, baseMinorUnits);
                await tx.CommitAsync(ct);
            }

            IReadOnlyList<SalesSerialFact> serials = [];
            IReadOnlyList<SalesLotFact>? lots = [];
            if (tracked)
            {
                var s = await SqlSalesTrackingFactsReader.ReadSerialsAsync(conn, null, [line.ItemId], ct);
                serials = s ?? [];
                lots = s is null ? null : await SqlSalesTrackingFactsReader.ReadLotRegisterAsync(conn, null, line.ItemId, ct);
            }
            return new SalesReturnFactsSource(companyId, documentId, lineNo, original, line.ItemId, snapshot, q.Returned == 0m ? new SalesReturnAmounts(0m, 0m, 0m) : null, [], serials, lots, baseMinorUnits);   // zero ONLY from the proven fact: the derived returned quantity of the line is exactly 0
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return null; }
    }

    private static SalesReturnFactsSource Empty(Guid companyId, Guid documentId, int lineNo, int minorUnits) => new(companyId, documentId, lineNo, null, Guid.Empty, null, null, [], [], null, minorUnits);
}
