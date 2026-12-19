using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DPE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// S-2 (M2-PUR-01b, R-M2-02): the production SQL <see cref="IGrniLedgerReadSession"/>. ONE connection of ONE company and ONE transaction at REPEATABLE READ and READ ONLY, so the clearing register reads
/// (<see cref="SqlSupplierInvoiceClearingReader"/>) and the ledger trial balance (<see cref="LedgerReportService.TrialBalanceAsync(NpgsqlConnection, NpgsqlTransaction, ReportScope, bool, CancellationToken)"/>) share one snapshot:
/// a posting committed after the session began is invisible to every read of it. The session NEVER commits and never writes (the database refuses a write in a READ ONLY transaction); disposing rolls the transaction back and closes the connection.
/// The receipt line keys are the lines of the company's APPROVED goods receipts (status 3) that carry a stock effect, ordered: the predicate of migration 0067 (<c>f_824b046c</c>, lines 171-173), i.e. a separate-mode receipt (Mode 2), or a receipt with a
/// physical event, or one that already has valuation rows. An approved direct-mode receipt without any of these (a skeleton receipt without stock effect, valid by the approved design) has no valuation rows, no stock posting and no GRNI ledger effect and is NOT listed.
/// A listed key whose valuation record does not exist still makes the register reader omit it and the adapter refuse the whole read (<c>grni_receipt_fact_missing</c>): nothing is zeroed or inferred. The ledger read refuses a company other than the session's own. Only existing schema objects are read. INERT: nothing registers the factory (Cloud wiring).
/// </summary>
public sealed class SqlGrniReadSession : IGrniLedgerReadSession
{
    /// <summary>The company of another session was asked for: the ledger read of a session answers its own company only.</summary>
    public const string CompanyMismatch = "grni_session_company_mismatch";

    private const string GoodsReceiptType = "goods_receipt";
    private const short ApprovedStatus = 3;

    private readonly Guid _companyId;
    private readonly NpgsqlConnection _connection;
    private readonly NpgsqlTransaction _transaction;
    private readonly LedgerReportService _ledger;
    private int _disposed;

    /// <summary>The caller (the factory, or a test) has opened the connection and begun a REPEATABLE READ (or stronger) transaction; the session takes ownership of both.</summary>
    internal SqlGrniReadSession(Guid companyId, NpgsqlConnection connection, NpgsqlTransaction transaction, LedgerReportService ledger)
    {
        _companyId = companyId; _connection = connection; _transaction = transaction; _ledger = ledger;
        ClearingReader = new SqlSupplierInvoiceClearingReader(connection, transaction);
    }

    public IClearingFactsReader ClearingReader { get; }

    /// <summary>The session's own connection and transaction, for the integration tests only (internal; the adapter sees only the interface).</summary>
    internal NpgsqlConnection Connection => _connection;

    public async Task<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>> ReceiptLineKeysAsync(CancellationToken ct)
    {
        Live();
        await using var q = new NpgsqlCommand(
            $"SELECT l.{CL.DocumentId}, l.{CL.LineNo} FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} " +
            $"WHERE d.{CD.DocType} = @type AND d.{CD.Status} = @status " +
            $"AND (d.{CD.Mode} = 2 OR EXISTS (SELECT 1 FROM {DPE.Table} e WHERE e.{DPE.DocumentId} = d.{CD.Id}) OR EXISTS (SELECT 1 FROM {RV.Table} v WHERE v.{RV.DocumentId} = d.{CD.Id})) " +
            $"ORDER BY l.{CL.DocumentId}, l.{CL.LineNo}", _connection, _transaction);
        q.Parameters.AddWithValue("type", GoodsReceiptType); q.Parameters.AddWithValue("status", ApprovedStatus);
        var keys = new List<(Guid, int)>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) keys.Add((r.GetGuid(0), r.GetInt32(1)));
        return keys;
    }

    public Task<TrialBalanceView> TrialBalanceAsync(Guid companyId, ReportScope scope, bool includeZero, CancellationToken ct)
    {
        Live();
        if (companyId != _companyId) throw new InvalidOperationException(CompanyMismatch);
        return _ledger.TrialBalanceAsync(_connection, _transaction, scope, includeZero, ct);
    }

    private void Live() { if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(SqlGrniReadSession)); }

    /// <summary>Rolls the transaction back (it never commits) and closes the connection. Safe to call twice.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { await _transaction.RollbackAsync(); }
        catch (Exception) { /* a broken connection cannot be rolled back: closing it ends the transaction */ }
        try { await _transaction.DisposeAsync(); }
        finally { await _connection.DisposeAsync(); }   // the connection is closed even if disposing the transaction throws (Q-C15 L-6)
    }
}
