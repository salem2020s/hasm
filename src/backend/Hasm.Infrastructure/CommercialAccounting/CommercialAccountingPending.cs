using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using DLK = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The deterministic key of one accounting event of a commercial document (design section 3, PHASE-3.13 principle 2): <c>commdoc:&lt;document id&gt;:accounting:&lt;event&gt;</c>. S4b only READS journals under it; the effect slice S4d will write them.</summary>
public static class CommercialAccountingEventKey
{
    /// <summary>The revenue and receivable event of D-322 (the only event S4b derives: tax recognition cannot be declared before S4d0, and an equal COGS account posts no extra journal).</summary>
    public const string Revenue = "revenue";

    /// <summary>The unbilled-receivable reconciliation event of the separate-mode invoice of a (2,2) pair (S4d-6 design 3.1; the name is a routine choice). S4b only READS it; the effect is a later sub-slice.</summary>
    public const string Reconciliation = "reconciliation";

    /// <summary>The COGS reclassification event (S4d3 design C4, S4d3-4): required by the RECORDED per-issued-line choice <c>reclass_required</c>. S4b only READS it; the effect is slice S4d3-5h.</summary>
    public const string Cogs = "cogs";

    public static string Of(Guid documentId, string eventName)
    {
        if (documentId == Guid.Empty) throw new ArgumentException("A document id is required.", nameof(documentId));
        return string.Create(CultureInfo.InvariantCulture, $"commdoc:{documentId:D}:accounting:{eventName}");
    }
}

/// <summary>
/// The stable reason codes of the derived pending state (team names under D-048, design section 3). Data, not error codes. The default reason of a type with no approved mapping is <see cref="ConfigurationMissing"/> (D-202, design row 7).
/// </summary>
public static class CommercialAccountingPendingReasons
{
    /// <summary>No approved mapping version exists, or the effective version has no line for the document type: nothing may be guessed.</summary>
    public const string ConfigurationMissing = "accounting_configuration_missing";
    /// <summary>The mapping requires the event, no journal exists under its key, and the period of the document date is Final Closed (never posted into).</summary>
    public const string PeriodClosed = "accounting_period_closed";
    /// <summary>The mapping requires the event, no journal exists and the document date lies in no fiscal period.</summary>
    public const string PeriodMissing = "accounting_period_missing";
    /// <summary>The mapping requires the event and no journal exists under its key yet (nothing prevents it: the effect was not created).</summary>
    public const string EffectMissing = "accounting_effect_missing";
    /// <summary>FAIL CLOSED (review M1 of PR 366): the type has a line, but the document's OWN approval is not the trigger the line declares (for example delivery-based revenue declared on the invoice type, so a direct-mode invoice has no delivery at all, or an asymmetric invoice and delivery pair). Which document carries the event is an S4d decision; until then the document is pending and blocks the close, never silently unjudged.</summary>
    public const string TriggerUnresolved = "accounting_trigger_unresolved";
    /// <summary>The journal under the key is still Draft, Pending approval or Approved: not posted, never labelled financially posted (D-216).</summary>
    public const string EffectPending = "accounting_effect_pending";
    /// <summary>The only journals under the key are Reversed or Cancelled (the journal states of D-216 mirrored by the physical track).</summary>
    public const string EffectFailed = "accounting_effect_failed";
    /// <summary>S4d3-4 (design C4 enforcement of the invariant, plan M-2): a reclass-required issue whose POSTED issue journal no longer debits exactly its cost holder for the recorded cost, or a POSTED reclass whose issue journal is not Posted. Blocks the close; direct SQL or an unchecked path is DETECTED here. Its OWN code, distinct from the D-348 approval refusal <c>accounting_effect_inconsistent</c> (the S4d-6 design precedent, review 2 L2-1; the seam-code distinctness test pins it; D-383).</summary>
    public const string CogsInconsistent = "accounting_cogs_inconsistent";
    /// <summary>S4d-6d (design 3.5a backstop, addendum 6, review PR 458 L-4): a delivery line whose LIVE reconciliation exceeds its recognition, or references a recognition that is neither a live Posted unreversed journaled record nor a live zero-value record; or an invoice with a live reconciliation that leaves an Invoices link without a live reconciliation line (under-reconciliation strands the unbilled balance). Blocks the close; direct SQL is DETECTED here, not prevented. The same code as the approval refusal of the pure judge, its finding text is its own.</summary>
    public const string UnbilledInconsistent = "accounting_unbilled_inconsistent";
    /// <summary>S4d-6d (addendum 6): a LIVE zero-value (outcome 2) record AND a journal that is not Cancelled under its event key: a zero event cannot have a journal. Blocks the close.</summary>
    public const string RecordJournalConflict = RevenueJournalProtectionCodes.RecordJournalConflict;
    /// <summary>S4d-6d (addendum 6): a journal that is not Cancelled under a RECONCILIATION key with NO record header naming it: written outside the approval. Blocks the close and never satisfies the requirement.</summary>
    public const string JournalWithoutRecord = "accounting_journal_without_record";
    public static IReadOnlyList<string> All { get; } = [ConfigurationMissing, TriggerUnresolved, PeriodClosed, PeriodMissing, EffectMissing, EffectPending, EffectFailed, CogsInconsistent, UnbilledInconsistent, RecordJournalConflict, JournalWithoutRecord];
}

/// <summary>
/// The DERIVED pending state of the commercial accounting track (Phase 3.13 S4b, no migration, nothing stored, nothing written): the ONE SQL definition behind both the S4-R1 <c>commercial_accounting</c> section and the period-close probe.
/// RULE (an approved document of a type that requires event E and has no posted journal with its key): the documents considered are APPROVED documents of the registry types whose declared physical role is executing (role 1 direct-mode
/// executing = the invoice, role 2 executes always = the delivery) and that are not purchase types (S4e). Types of role 0 (quote, order) never are events, and returns (role 3) have no accounting policy before S4d. The EFFECTIVE mapping
/// is the highest approved version (D-325). A considered document whose type has no line there is pending <c>accounting_configuration_missing</c>. Since S4d-6b (design 3.6, no migration) the carrier is resolved exactly as the event-carrier resolver of S4d-1 (the pairing, A5) from this type's line, the paired type's line (the unique Invoices link pair with the matching executing role) and the document's stored mode: a direct invoice with trigger 1 and the (2,2) separate delivery REQUIRE the revenue key,
/// the (2,2) separate invoice requires the reconciliation key, every other cell (asymmetric pair, separate (1,1), delivery in direct mode, invalid input) is pending <c>accounting_trigger_unresolved</c> (fail closed), and a type or separate-mode pair without a line is <c>accounting_configuration_missing</c>. Tax is not part of the outcome. The required event is judged by the journal under <see cref="CommercialAccountingEventKey.Of"/>: a Posted one means done (not listed); Draft, Pending approval or Approved is <c>accounting_effect_pending</c>; only Reversed or Cancelled is <c>accounting_effect_failed</c>;
/// none is <c>accounting_period_closed</c> (period Final Closed), <c>accounting_period_missing</c> (no period) or <c>accounting_effect_missing</c>. The date of an item is the DOCUMENT date (the date its posting would carry). Dormant in production: no
/// executing sales type is registered there, so the type set is empty and no statement runs. This file is read only (a unit test asserts it contains no write statement). The caller owns the transaction.
/// </summary>
public static class CommercialAccountingPending
{
    private const int SampleSize = 20;

    /// <summary>The derived (document id, document date, reason) rows. <c>@t1</c> are the registry types of role 1, <c>@t2</c> those of role 2; <c>@s</c>/<c>@e</c> optionally bound the document date (the probe).</summary>
    internal static readonly string Derived = $@"
SELECT x.id, x.dt, CASE
    WHEN x.ev = 0 THEN '{CommercialAccountingPendingReasons.TriggerUnresolved}'
    WHEN x.ev = -1 THEN '{CommercialAccountingPendingReasons.ConfigurationMissing}'
    WHEN x.rj THEN '{CommercialAccountingPendingReasons.RecordJournalConflict}'
    WHEN x.jw THEN '{CommercialAccountingPendingReasons.JournalWithoutRecord}'
    WHEN x.ub THEN '{CommercialAccountingPendingReasons.UnbilledInconsistent}'
    WHEN x.bad THEN '{CommercialAccountingPendingReasons.CogsInconsistent}'
    WHEN x.zv AND NOT x.cr THEN NULL
    WHEN x.posted THEN NULL
    WHEN x.live THEN '{CommercialAccountingPendingReasons.EffectPending}'
    WHEN x.dead THEN '{CommercialAccountingPendingReasons.EffectFailed}'
    WHEN x.pstate = 3 THEN '{CommercialAccountingPendingReasons.PeriodClosed}'
    WHEN x.pstate IS NULL THEN '{CommercialAccountingPendingReasons.PeriodMissing}'
    ELSE '{CommercialAccountingPendingReasons.EffectMissing}' END AS reason
FROM (
  SELECT y.id, y.dt, y.ev, y.pstate, y.bad, y.cr, y.zv, y.rj, y.jw, y.ub,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = y.sk AND j.{JE.Status} = 4) AS posted,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = y.sk AND j.{JE.Status} IN (1, 2, 3)) AS live,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = y.sk AND j.{JE.Status} IN (5, 6)) AS dead
  FROM (
    -- S4d3-4: the COGS reclass (key :cogs) is a SECOND required event of a document that carries its own revenue (ev = 1) and has an issued line RECORDED reclass_required (the recorded choice, never the current mapping); lines with no row or reclass_required false
    -- (issue_on_company_k) require none. The stage key sk is the revenue key until the revenue is Posted and then the cogs key, so the one reason per document is that of the first unfinished event. bad = accounting_cogs_inconsistent (plan M-2; D-383): only reclass-required rows are judged.
    SELECT m.id, m.dt, m.ev, m.pstate, m.cr, m.zv, m.rj, m.jw, m.ub,
      CASE WHEN m.cr AND (m.zv OR EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = m.ek AND j.{JE.Status} = 4)) THEN m.ck ELSE m.ek END AS sk,
      (m.cr AND (
        EXISTS (SELECT 1 FROM {IR.Table} r JOIN {PE.Table} pe ON pe.{PE.Id} = r.{IR.EventId} JOIN {JE.Table} ij ON ij.{JE.Id} = r.{IR.JournalEntryId}
                WHERE pe.{PE.DocumentId} = m.id AND pe.{PE.Kind} = 1 AND r.{IR.ReclassRequired} AND ij.{JE.Status} = 4 AND (
                  COALESCE((SELECT sum(jl.{JL.BaseDebit}) FROM {JL.Table} jl WHERE jl.{JL.Entry} = r.{IR.JournalEntryId} AND jl.{JL.Account} = r.{IR.HolderAccountId}), 0) <> (SELECT COALESCE(sum(r2.{IR.IssuedCost}), 0) FROM {IR.Table} r2 WHERE r2.{IR.StockDocumentId} = r.{IR.StockDocumentId})
                  OR COALESCE((SELECT sum(jl.{JL.BaseDebit}) FROM {JL.Table} jl WHERE jl.{JL.Entry} = r.{IR.JournalEntryId} AND jl.{JL.Account} <> r.{IR.HolderAccountId}), 0) <> 0))
        OR (EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = m.ck AND j.{JE.Status} = 4)
            AND EXISTS (SELECT 1 FROM {IR.Table} r JOIN {PE.Table} pe ON pe.{PE.Id} = r.{IR.EventId} JOIN {JE.Table} ij ON ij.{JE.Id} = r.{IR.JournalEntryId}
                        WHERE pe.{PE.DocumentId} = m.id AND pe.{PE.Kind} = 1 AND r.{IR.ReclassRequired} AND ij.{JE.Status} <> 4)))) AS bad
    FROM (
  SELECT e0.id, e0.dt, e0.ev, e0.pstate, e0.ek, 'commdoc:' || e0.id::text || ':accounting:{CommercialAccountingEventKey.Cogs}' AS ck,
    (e0.ev = 1 AND EXISTS (SELECT 1 FROM {IR.Table} r JOIN {PE.Table} pe ON pe.{PE.Id} = r.{IR.EventId} WHERE pe.{PE.DocumentId} = e0.id AND pe.{PE.Kind} = 1 AND r.{IR.ReclassRequired})) AS cr,
    -- S4d-6d (zero-value addendum 6): the required event (the unbilled RECONCILIATION, kind 2, when ev = 2; the revenue RECOGNITION, kind 1, when ev = 1) is also satisfied by a live zero-value (outcome 2) record of the matching kind: a positive, stored fact, never inferred from the absence of a journal (outcome 2 is never superseded, so it is live for good)
    (e0.ev IN (1, 2) AND EXISTS (SELECT 1 FROM {RR.Table} h WHERE h.{RR.DocumentId} = e0.id AND h.{RR.EventKind} = CASE WHEN e0.ev = 2 THEN 2 ELSE 1 END AND h.{RR.Outcome} = 2)) AS zv,
    -- a zero-value record of EITHER kind with a journal that is not Cancelled under its event key: a zero event cannot have a journal
    EXISTS (SELECT 1 FROM {RR.Table} h WHERE h.{RR.DocumentId} = e0.id AND h.{RR.Outcome} = 2 AND EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = h.{RR.EventKey} AND j.{JE.Status} <> 6)) AS rj,
    -- a journal that is not Cancelled under the RECONCILIATION key that no record header names: written outside the approval (the delivery revenue key and the kind 1 side belong to slice 5b)
    (e0.ev = 2 AND EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = 'commdoc:' || e0.id::text || ':accounting:{CommercialAccountingEventKey.Reconciliation}' AND j.{JE.Status} <> 6
                           AND NOT EXISTS (SELECT 1 FROM {RR.Table} h WHERE h.{RR.JournalEntryId} = j.{JE.Id}))) AS jw,
    -- the backstop of design 3.5a and the completeness of review PR 458 L-4
    ((e0.ev = 1 AND NOT e0.isrole1 AND EXISTS (
        SELECT 1 FROM {RRL.Table} r JOIN {RR.Table} h1 ON h1.{RR.DocumentId} = r.{RRL.DocumentId} AND h1.{RR.EventKind} = r.{RRL.EventKind} AND h1.{RR.Attempt} = r.{RRL.Attempt} LEFT JOIN {JE.Table} j1 ON j1.{JE.Id} = h1.{RR.JournalEntryId}
        CROSS JOIN LATERAL (SELECT count(*) AS n, COALESCE(sum(l2.{RRL.Quantity}), 0) AS sq, COALESCE(sum(l2.{RRL.Amount}), 0) AS sa
                            FROM {RRL.Table} l2 JOIN {RR.Table} h2 ON h2.{RR.DocumentId} = l2.{RRL.DocumentId} AND h2.{RR.EventKind} = l2.{RRL.EventKind} AND h2.{RR.Attempt} = l2.{RRL.Attempt} LEFT JOIN {JE.Table} j2 ON j2.{JE.Id} = h2.{RR.JournalEntryId}
                            WHERE l2.{RRL.EventKind} = 2 AND l2.{RRL.RecDocumentId} = r.{RRL.DocumentId} AND l2.{RRL.RecEventKind} = 1 AND l2.{RRL.RecAttempt} = r.{RRL.Attempt} AND l2.{RRL.RecLineNo} = r.{RRL.LineNo} AND (h2.{RR.Outcome} = 2 OR j2.{JE.Status} <> 6)) s
        WHERE r.{RRL.DocumentId} = e0.id AND r.{RRL.EventKind} = 1 AND (h1.{RR.Outcome} = 2 OR j1.{JE.Status} <> 6) AND s.n > 0
          AND (NOT (h1.{RR.Outcome} = 2 OR (j1.{JE.Status} = 4 AND NOT EXISTS (SELECT 1 FROM {JE.Table} rj WHERE rj.{JE.Reverses} = h1.{RR.JournalEntryId} AND rj.{JE.Status} <> 6)))
               OR s.sq > r.{RRL.Quantity} OR s.sa > r.{RRL.Amount})))
      -- S4d-6d follow-up (review PR 471 L-3): a recognition journal CANCELLED underneath a LIVE reconciliation (written outside the journal paths, which refuse it): the delivery is reported with this specific finding instead of only its generic effect failure
      OR (e0.ev = 1 AND NOT e0.isrole1 AND EXISTS (
        SELECT 1 FROM {RRL.Table} r9 JOIN {RR.Table} h9 ON h9.{RR.DocumentId} = r9.{RRL.DocumentId} AND h9.{RR.EventKind} = r9.{RRL.EventKind} AND h9.{RR.Attempt} = r9.{RRL.Attempt} JOIN {JE.Table} j9 ON j9.{JE.Id} = h9.{RR.JournalEntryId}
        WHERE r9.{RRL.DocumentId} = e0.id AND r9.{RRL.EventKind} = 1 AND j9.{JE.Status} = 6
          AND EXISTS (SELECT 1 FROM {RRL.Table} l8 JOIN {RR.Table} h8 ON h8.{RR.DocumentId} = l8.{RRL.DocumentId} AND h8.{RR.EventKind} = l8.{RRL.EventKind} AND h8.{RR.Attempt} = l8.{RRL.Attempt} LEFT JOIN {JE.Table} j8 ON j8.{JE.Id} = h8.{RR.JournalEntryId}
                      WHERE l8.{RRL.EventKind} = 2 AND l8.{RRL.RecDocumentId} = r9.{RRL.DocumentId} AND l8.{RRL.RecEventKind} = 1 AND l8.{RRL.RecAttempt} = r9.{RRL.Attempt} AND l8.{RRL.RecLineNo} = r9.{RRL.LineNo} AND (h8.{RR.Outcome} = 2 OR j8.{JE.Status} <> 6))))
      OR (e0.ev = 2 AND EXISTS (SELECT 1 FROM {RR.Table} h LEFT JOIN {JE.Table} jh ON jh.{JE.Id} = h.{RR.JournalEntryId} WHERE h.{RR.DocumentId} = e0.id AND h.{RR.EventKind} = 2 AND (h.{RR.Outcome} = 2 OR jh.{JE.Status} <> 6))
          AND EXISTS (SELECT 1 FROM {DLK.Table} k WHERE k.{DLK.ToDocumentId} = e0.id AND k.{DLK.Kind} = 2
                      AND NOT EXISTS (SELECT 1 FROM {RRL.Table} l JOIN {RR.Table} h3 ON h3.{RR.DocumentId} = l.{RRL.DocumentId} AND h3.{RR.EventKind} = l.{RRL.EventKind} AND h3.{RR.Attempt} = l.{RRL.Attempt} LEFT JOIN {JE.Table} j3 ON j3.{JE.Id} = h3.{RR.JournalEntryId}
                                      WHERE l.{RRL.EventKind} = 2 AND l.{RRL.LinkId} = k.{DLK.Id} AND (h3.{RR.Outcome} = 2 OR j3.{JE.Status} <> 6))))) AS ub
  FROM (
    SELECT e.id, e.dt, e.ev, e.pstate, e.isrole1, 'commdoc:' || e.id::text || ':accounting:' || CASE WHEN e.ev = 2 THEN '{CommercialAccountingEventKey.Reconciliation}' ELSE '{CommercialAccountingEventKey.Revenue}' END AS ek
    FROM (
      -- the carrier outcome of the REVENUE event (the event-carrier table, A5), written as SQL: 1 this document carries it (revenue key), 2 the invoice carries only the reconciliation (reconciliation key),
      -- 0 unresolved (every carrier refusal other than a missing configuration), -1 configuration missing (this type has no line, or a separate-mode pair has no paired line). Order as the carrier: invalid input first.
      SELECT b.id, b.dt, b.pstate, b.isrole1, CASE
          WHEN NOT COALESCE(b.mode IN (1, 2), false) OR (b.mapped AND NOT (b.trig IN (1, 2) AND b.ttax IN (0, 1, 2))) OR (b.haspl AND NOT (b.ptrig IN (1, 2) AND b.ptax IN (0, 1, 2))) THEN 0
          WHEN NOT b.mapped THEN -1
          WHEN b.mode = 1 THEN CASE WHEN b.isrole1 AND b.trig = 1 THEN 1 ELSE 0 END
          WHEN NOT b.haspl THEN -1
          WHEN b.trig <> b.ptrig THEN 0
          WHEN b.trig = 1 THEN 0
          WHEN b.isrole1 THEN 2
          ELSE 1 END AS ev
      FROM (
        SELECT d.{CD.Id} AS id, d.{CD.DocumentDate} AS dt, d.{CD.Mode} AS mode, (d.{CD.DocType} = ANY(@t1)) AS isrole1,
          l.{VL.VersionId} IS NOT NULL AS mapped, l.{VL.RevenueTrigger} AS trig, l.{VL.TaxTrigger} AS ttax,
          pl.{VL.VersionId} IS NOT NULL AS haspl, pl.{VL.RevenueTrigger} AS ptrig, pl.{VL.TaxTrigger} AS ptax,
          (SELECT p.{FP.Status} FROM {FP.Table} p WHERE d.{CD.DocumentDate} BETWEEN p.{FP.StartDate} AND p.{FP.EndDate} LIMIT 1) AS pstate
        FROM {CD.Table} d
        LEFT JOIN unnest(@pd, @pp) AS pm(dt, pt) ON pm.dt = d.{CD.DocType}
        LEFT JOIN {VL.Table} l ON l.{VL.VersionId} = (SELECT v.{Ver.Id} FROM {Ver.Table} v ORDER BY v.{Ver.Version} DESC LIMIT 1) AND l.{VL.DocType} = d.{CD.DocType}
        LEFT JOIN {VL.Table} pl ON pl.{VL.VersionId} = (SELECT v.{Ver.Id} FROM {Ver.Table} v ORDER BY v.{Ver.Version} DESC LIMIT 1) AND pl.{VL.DocType} = pm.pt
        WHERE d.{CD.Status} = 3 AND d.{CD.DocType} = ANY(@t12) AND (@s::date IS NULL OR d.{CD.DocumentDate} BETWEEN @s AND @e)
      ) b
    ) e
  ) e0
    ) m
  ) y
) x";

    /// <summary>
    /// The type paired with <paramref name="docType"/> (the invoice type of a delivery, the delivery type of an invoice), from the registry's INVOICES link pairs whose other end declares the matching EXECUTING role (an order, role 0, is never the pair); null unless exactly one candidate exists
    /// (nothing is guessed). The one definition shared with the revenue effect.
    /// </summary>
    internal static string? PairedTypeOf(ICommercialDocumentTypeRegistry types, string docType, CarrierDocumentRole role)
    {
        const short Invoices = (short)CommercialLinkKind.Invoices;
        var wanted = role == CarrierDocumentRole.Invoice ? PhysicalRole.ExecutesAlways : PhysicalRole.ExecutesInDirectMode;
        var candidates = types.LinkPairs.Where(p => p.Kind == Invoices && (role == CarrierDocumentRole.Invoice ? p.Target == docType : p.Source == docType))
            .Select(p => role == CarrierDocumentRole.Invoice ? p.Source : p.Target).Where(t => t != docType && types.RoleOf(t) == wanted).Distinct(StringComparer.Ordinal).Take(2).ToList();
        return candidates.Count == 1 ? candidates[0] : null;
    }

    /// <summary>The (document type, paired type or null) rows of every considered type, as two parallel arrays for the query.</summary>
    internal static (string[] Docs, string?[] Pairs) PairsOf(ICommercialDocumentTypeRegistry types)
    {
        var t = TypesOf(types);
        var rows = t.Role1.Select(x => (Doc: x, Pair: PairedTypeOf(types, x, CarrierDocumentRole.Invoice))).Concat(t.Role2.Select(x => (Doc: x, Pair: PairedTypeOf(types, x, CarrierDocumentRole.Delivery)))).ToList();
        return ([.. rows.Select(r => r.Doc)], [.. rows.Select(r => r.Pair)]);
    }

    /// <summary>The registry types the derivation considers, by declared role (static registry data): executing roles only, never a purchase type.</summary>
    internal static (string[] Role1, string[] Role2) TypesOf(ICommercialDocumentTypeRegistry types)
    {
        string[] Of(PhysicalRole role) => [.. types.Roles.Where(r => types.IsRegistered(r.DocType) && types.RoleOf(r.DocType) == role && !PurchaseDocumentTypes.IsPurchaseType(r.DocType)).Select(r => r.DocType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return (Of(PhysicalRole.ExecutesInDirectMode), Of(PhysicalRole.ExecutesAlways));
    }

    /// <summary>Whether the registry declares at least one executing, non-purchase type: without one the derivation has nothing to judge and its section is VACUOUSLY empty (D-327 caution (1c)).</summary>
    internal static bool HasExecutingTypes(ICommercialDocumentTypeRegistry types) { var t = TypesOf(types); return t.Role1.Length + t.Role2.Length > 0; }

    private static NpgsqlCommand Command(string sql, NpgsqlConnection conn, NpgsqlTransaction tx, ICommercialDocumentTypeRegistry types, (string[] Role1, string[] Role2) t, DateOnly? start, DateOnly? end)
    {
        var cmd = new NpgsqlCommand(sql, conn, tx);
        void Arr(string name, string[] v) => cmd.Parameters.Add(new NpgsqlParameter(name, NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = v });
        Arr("t1", t.Role1); Arr("t2", t.Role2); Arr("t12", [.. t.Role1, .. t.Role2]);
        var pairs = PairsOf(types);
        cmd.Parameters.Add(new NpgsqlParameter("pd", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = pairs.Docs });
        cmd.Parameters.Add(new NpgsqlParameter("pp", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = pairs.Pairs });
        cmd.Parameters.Add(new NpgsqlParameter("s", NpgsqlTypes.NpgsqlDbType.Date) { Value = start is { } s ? s : DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("e", NpgsqlTypes.NpgsqlDbType.Date) { Value = end is { } e ? e : DBNull.Value });
        return cmd;
    }

    /// <summary>One finding per reason, in the order of <see cref="CommercialAccountingPendingReasons.All"/>: the total and an ordered sample of document ids. Nothing is written.</summary>
    internal static async Task<IReadOnlyList<ReconciliationFinding>> ReportAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ICommercialDocumentTypeRegistry types, CancellationToken ct)
    {
        var t = TypesOf(types);
        var byReason = new Dictionary<string, (long Count, Guid[] Sample)>();
        if (t.Role1.Length + t.Role2.Length > 0)
        {
            // ONE pass: the derivation is evaluated once and grouped by reason (total plus the first ids in order)
            await using var q = Command($"SELECT z.reason, count(*), (array_agg(z.id ORDER BY z.id))[1:{SampleSize}] FROM ({Derived}) z WHERE z.reason IS NOT NULL GROUP BY z.reason", conn, tx, types, t, null, null);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) byReason[r.GetString(0)] = (r.GetInt64(1), r.GetFieldValue<Guid[]>(2));
        }
        return [.. CommercialAccountingPendingReasons.All.Select(reason => byReason.TryGetValue(reason, out var v) ? new ReconciliationFinding(reason, v.Count, v.Sample) : new ReconciliationFinding(reason, 0, []))];
    }

    /// <summary>
    /// The executing, non-purchase registry types that have NO line in the EFFECTIVE approved mapping version (the highest version, as <see cref="Derived"/> reads it; no approved version at all means every type is missing). D-331 L1 hardening (S4d-4): the AG-5 evidence provider
    /// requires an approved mapping for every executing type, so a clean commercial section is never evidence when a type has nothing to be judged against. Ordered, read only, the caller owns the transaction.
    /// </summary>
    internal static async Task<IReadOnlyList<string>> TypesWithoutEffectiveLineAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ICommercialDocumentTypeRegistry types, CancellationToken ct)
    {
        var t = TypesOf(types);
        string[] all = [.. t.Role1, .. t.Role2];
        if (all.Length == 0) return [];
        await using var q = new NpgsqlCommand($"SELECT x.t FROM unnest(@all) AS x(t) WHERE NOT EXISTS (SELECT 1 FROM {VL.Table} l WHERE l.{VL.VersionId} = (SELECT v.{Ver.Id} FROM {Ver.Table} v ORDER BY v.{Ver.Version} DESC LIMIT 1) AND l.{VL.DocType} = x.t) ORDER BY x.t COLLATE \"C\"", conn, tx);
        q.Parameters.Add(new NpgsqlParameter("all", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = all });
        var missing = new List<string>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) missing.Add(r.GetString(0));
        return missing;
    }

    /// <summary>Whether any derived pending item has a document date inside the period (the close probe).</summary>
    internal static async Task<bool> HasPendingAsync(NpgsqlConnection conn, NpgsqlTransaction tx, ICommercialDocumentTypeRegistry types, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var t = TypesOf(types);
        if (t.Role1.Length + t.Role2.Length == 0) return false;
        await using var q = Command($"SELECT EXISTS (SELECT 1 FROM ({Derived}) z WHERE z.reason IS NOT NULL)", conn, tx, types, t, start, end);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }
}

/// <summary>
/// The pending commercial accounting period-close probe (domain <see cref="DomainName"/>, Phase 3.13 S4b): a period cannot be closed while a derived pending item (see <see cref="CommercialAccountingPending"/>, any reason) has a document date inside it.
/// It runs on the close's own connection and transaction, reads only, and is built on the SAME query as the reconciliation section. Dormant where no executing sales type is registered (production).
/// </summary>
public sealed class CommercialAccountingPendingCloseProbe(ICommercialDocumentTypeRegistry types) : IPeriodCloseProbe
{
    public const string DomainName = "commercial_accounting_pending";
    public string Domain => DomainName;
    public bool Implemented => true;

    public Task<bool> HasBlockersAsync(Guid companyId, FiscalPeriodView period, NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct) =>
        CommercialAccountingPending.HasPendingAsync(connection, transaction, types, period.StartDate, period.EndDate, ct);
}
