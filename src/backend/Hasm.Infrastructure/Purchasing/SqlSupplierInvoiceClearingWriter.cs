using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// M-PUR-02: the append adapter of the installed 0076 clearing register for <see cref="IClearingRegisterWriter"/>. It exists ONLY inside a supplied <see cref="CompanyAuditedWork"/> (the caller's transaction: this adapter never opens a connection, never commits and
/// never rolls the caller's transaction back) and only for rows that carry the journal entry of the invoice's ALREADY POSTED automatic entry (posting is the caller's job and stays outside this module; the database refuses a row whose entry is missing, unposted,
/// manual, of another invoice or reversed). Order of work, the lock order of the 0076 insert guard: the invoice document FOR SHARE, then for every receipt line in ASCENDING (receipt document, receipt line) order the receipt document FOR SHARE and the receipt line FOR NO KEY
/// UPDATE, and only THEN the register sums are read and compared with the EXPECTED snapshot the plan read (a difference is <see cref="ClearingServiceRefusal.RegisterChangedConcurrently"/>: re-plan, never overwrite); the caps (quantity and retained valuation over all kinds)
/// are checked on those locked sums. The rows are then written inside a SAVEPOINT: a refusal of a database guard rolls back to it, so nothing of this call survives and the caller's transaction stays usable. The content hash is computed by the database's own hash function,
/// the row's transaction id is the caller's transaction. The deferred commit checks of 0076 (journal coverage, links, completeness) fire when the CALLER commits: a violation there surfaces as the caller's commit exception and rolls everything back. INERT: not registered,
/// no posting, no stock effect.
/// </summary>
public sealed class SqlSupplierInvoiceClearingWriter(CompanyAuditedWork work) : IClearingRegisterWriter
{
    private const string Savepoint = "sic_append";

    private NpgsqlCommand Cmd(string sql) => new(sql, work.Connection, work.Transaction);

    public ClearingAppendResult Append(IReadOnlyList<ClearingRow> rows, IReadOnlyList<ClearingSnapshot> expected)
    {
        if (rows.Count == 0) return ClearingAppendResult.Refuse(ClearingServiceRefusal.ReceiptFactsMissing);
        if (rows.Any(r => r.Kind != ClearingKind.Invoice)) return ClearingAppendResult.Refuse(ClearingServiceRefusal.KindNotEnabled);   // 0076 R6-1: kind 2 refused until the lineage design
        var invoice = rows[0].ClearingDocumentId;
        if (rows.Any(r => r.ClearingDocumentId != invoice || r.JournalEntryId != rows[0].JournalEntryId || r.GrniAccountId != rows[0].GrniAccountId)) return ClearingAppendResult.Refuse(ClearingServiceRefusal.RegisterChangedConcurrently);
        var ordered = rows.OrderBy(r => r.ReceiptDocumentId, PgUuidComparer.Instance).ThenBy(r => r.ReceiptLineNo).ToList();
        if (!ordered.SequenceEqual(rows)) return ClearingAppendResult.Refuse(ClearingServiceRefusal.RegisterChangedConcurrently);   // the guard's ascending write order is a promise of the caller

        work.Transaction.Save(Savepoint);
        try
        {
            // 1) locks, in the order of the insert guard
            using (var q = Cmd($"SELECT 1 FROM {CD.Table} WHERE {CD.Id} = @d FOR SHARE")) { q.Parameters.AddWithValue("d", invoice); q.ExecuteScalar(); }
            var lines = ordered.Select(r => (r.ReceiptDocumentId, r.ReceiptLineNo)).Distinct().ToList();
            var live = new Dictionary<(Guid, int), (decimal Received, decimal Valuation, int Minor, decimal Qty, decimal Amount)>();
            foreach (var (doc, line) in lines)
            {
                using (var q = Cmd($"SELECT 1 FROM {CD.Table} WHERE {CD.Id} = @d FOR SHARE")) { q.Parameters.AddWithValue("d", doc); q.ExecuteScalar(); }
                decimal received, valuation; int minor;
                using (var q = Cmd($"SELECT l.{CL.Quantity}, v.{RV.Amount}, v.{RV.MinorUnits} FROM {CL.Table} l JOIN {RV.Table} v ON v.{RV.DocumentId} = l.{CL.DocumentId} AND v.{RV.LineNo} = l.{CL.LineNo} WHERE l.{CL.DocumentId} = @d AND l.{CL.LineNo} = @n FOR NO KEY UPDATE OF l"))
                {
                    q.Parameters.AddWithValue("d", doc); q.Parameters.AddWithValue("n", line);
                    using var r = q.ExecuteReader();
                    if (!r.Read()) { work.Transaction.Rollback(Savepoint); return ClearingAppendResult.Refuse(ClearingServiceRefusal.ReceiptFactsMissing); }
                    received = r.GetDecimal(0); valuation = r.GetDecimal(1); minor = r.GetInt16(2);
                }
                // 2) the sums AFTER the locks
                decimal qty, amount;
                using (var q = Cmd($"SELECT coalesce(sum({SIC.Quantity}), 0), coalesce(sum({SIC.GrniDebit}), 0) FROM {SIC.Table} WHERE {SIC.ReceiptDocumentId} = @d AND {SIC.ReceiptLineNo} = @n"))
                {
                    q.Parameters.AddWithValue("d", doc); q.Parameters.AddWithValue("n", line);
                    using var r = q.ExecuteReader(); r.Read();
                    qty = r.GetDecimal(0); amount = r.GetDecimal(1);
                }
                live[(doc, line)] = (received, valuation, minor, qty, amount);
            }

            // 3) the expected snapshot: the register must still show exactly what the plan read
            foreach (var s in expected)
            {
                if (!live.TryGetValue((s.ReceiptDocumentId, s.ReceiptLineNo), out var l)) continue;
                if (l.Qty != s.QuantityConsumed || l.Amount != s.AmountConsumed || l.Received != s.QuantityReceived || Math.Round(l.Valuation, l.Minor, MidpointRounding.AwayFromZero) != s.RetainedValuationRounded)
                { work.Transaction.Rollback(Savepoint); return ClearingAppendResult.Refuse(ClearingServiceRefusal.RegisterChangedConcurrently); }
            }
            if (lines.Any(k => expected.All(s => (s.ReceiptDocumentId, s.ReceiptLineNo) != k))) { work.Transaction.Rollback(Savepoint); return ClearingAppendResult.Refuse(ClearingServiceRefusal.RegisterChangedConcurrently); }   // a row without a snapshot was never planned

            // 4) the caps over the locked sums (quantity and retained valuation, all kinds)
            foreach (var g in ordered.GroupBy(r => (r.ReceiptDocumentId, r.ReceiptLineNo)))
            {
                var l = live[g.Key];
                if (l.Qty + g.Sum(r => r.Quantity) > l.Received || l.Amount + g.Sum(r => r.GrniDebit) > Math.Round(l.Valuation, l.Minor, MidpointRounding.AwayFromZero))
                { work.Transaction.Rollback(Savepoint); return ClearingAppendResult.Refuse(ClearingServiceRefusal.CapExceeded); }
            }

            // 5) the rows (the database guard re-derives every value and the hash)
            foreach (var r in ordered)
            {
                string hash;
                var args = "@doc, 1::smallint, @ln, @rd, @rl, @q, @g, @t, @tid, @fin, @minor::smallint, @je, @acct, txid_current()::bigint";
                using (var h = Cmd($"SELECT {SIC.FnHash}(ROW({args}, repeat('0', 64))::{SIC.Table})")) { Bind(h, r); hash = (string)h.ExecuteScalar()!; }
                using var ins = Cmd($"INSERT INTO {SIC.Table} ({SIC.ClearingDocumentId}, {SIC.Kind}, {SIC.ClearingLineNo}, {SIC.ReceiptDocumentId}, {SIC.ReceiptLineNo}, {SIC.Quantity}, {SIC.GrniDebit}, {SIC.TaxDebit}, {SIC.TaxId}, {SIC.IsFinalResidual}, {SIC.MinorUnits}, {SIC.JournalEntryId}, {SIC.GrniAccountId}, {SIC.TxId}, {SIC.ContentHash}) VALUES ({args}, @hash)");
                Bind(ins, r); ins.Parameters.AddWithValue("hash", hash);
                ins.ExecuteNonQuery();
            }
            work.Transaction.Release(Savepoint);
            return ClearingAppendResult.Ok;
        }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            work.Transaction.Rollback(Savepoint);   // nothing of this call survives; the caller's transaction is still usable
            return ClearingAppendResult.Refuse(CodeOf(e));
        }
    }

    private static void Bind(NpgsqlCommand c, ClearingRow r)
    {
        c.Parameters.AddWithValue("doc", r.ClearingDocumentId); c.Parameters.AddWithValue("ln", r.ClearingLineNo); c.Parameters.AddWithValue("rd", r.ReceiptDocumentId); c.Parameters.AddWithValue("rl", r.ReceiptLineNo);
        c.Parameters.AddWithValue("q", r.Quantity); c.Parameters.AddWithValue("g", r.GrniDebit); c.Parameters.AddWithValue("t", r.TaxDebit);
        c.Parameters.Add(new NpgsqlParameter("tid", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)r.TaxId ?? DBNull.Value });
        c.Parameters.AddWithValue("fin", r.IsFinalResidual); c.Parameters.AddWithValue("minor", (short)r.MinorUnits); c.Parameters.AddWithValue("je", r.JournalEntryId); c.Parameters.AddWithValue("acct", r.GrniAccountId);
    }

    /// <summary>The database guard's own message is the stable code (its texts are static and data free; an unknown text is reported generically, never with row data).</summary>
    internal static string CodeOf(PostgresException e)
    {
        var m = e.MessageText ?? "";
        if (m.StartsWith("quantity_exceeds_received", StringComparison.Ordinal) || m.StartsWith("cleared value exceeds", StringComparison.Ordinal)) return ClearingServiceRefusal.CapExceeded;
        if (m.StartsWith("return_kind_not_enabled", StringComparison.Ordinal) || m.StartsWith("return_recorded_kind_not_enabled", StringComparison.Ordinal)) return ClearingServiceRefusal.KindNotEnabled;
        if (m.StartsWith("value_differs_from_receipt_valuation", StringComparison.Ordinal) || m.StartsWith("receipt_line_not_valued", StringComparison.Ordinal)) return ClearingServiceRefusal.ReceiptFactsMissing;
        if (e.SqlState == PostgresErrorCodes.UniqueViolation) return ClearingServiceRefusal.RegisterChangedConcurrently;
        return "clearing_register_guard_refused";
    }
}
