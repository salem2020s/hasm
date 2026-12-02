using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The deterministic key of one accounting event of a commercial document (design section 3, PHASE-3.13 principle 2): <c>commdoc:&lt;document id&gt;:accounting:&lt;event&gt;</c>. S4b only READS journals under it; the effect slice S4d will write them.</summary>
public static class CommercialAccountingEventKey
{
    /// <summary>The revenue and receivable event of D-322 (the only event S4b derives: tax recognition cannot be declared before S4d0, and an equal COGS account posts no extra journal).</summary>
    public const string Revenue = "revenue";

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
    public static IReadOnlyList<string> All { get; } = [ConfigurationMissing, TriggerUnresolved, PeriodClosed, PeriodMissing, EffectMissing, EffectPending, EffectFailed];
}

/// <summary>
/// The DERIVED pending state of the commercial accounting track (Phase 3.13 S4b, no migration, nothing stored, nothing written): the ONE SQL definition behind both the S4-R1 <c>commercial_accounting</c> section and the period-close probe.
/// RULE (an approved document of a type that requires event E and has no posted journal with its key): the documents considered are APPROVED documents of the registry types whose declared physical role is executing (role 1 direct-mode
/// executing = the invoice, role 2 executes always = the delivery) and that are not purchase types (S4e). Types of role 0 (quote, order) never are events, and returns (role 3) have no accounting policy before S4d. The EFFECTIVE mapping
/// is the highest approved version (D-325). A considered document whose type has no line there is pending <c>accounting_configuration_missing</c>. A mapped document REQUIRES the revenue event only when its own approval is the trigger the line
/// declares (revenue trigger 1 invoice approval for a role-1 type, 2 delivery approval for a role-2 type); a document whose own approval is NOT the declared trigger is pending <c>accounting_trigger_unresolved</c> (fail closed, review M1 of PR 366: S4d defines the pairing).
/// The required event is judged by the journal under <see cref="CommercialAccountingEventKey.Of"/>: a Posted one means done (not listed); Draft, Pending approval or Approved is <c>accounting_effect_pending</c>; only Reversed or Cancelled is <c>accounting_effect_failed</c>;
/// none is <c>accounting_period_closed</c> (period Final Closed), <c>accounting_period_missing</c> (no period) or <c>accounting_effect_missing</c>. The date of an item is the DOCUMENT date (the date its posting would carry). Dormant in production: no
/// executing sales type is registered there, so the type set is empty and no statement runs. This file is read only (a unit test asserts it contains no write statement). The caller owns the transaction.
/// </summary>
public static class CommercialAccountingPending
{
    private const int SampleSize = 20;

    /// <summary>The derived (document id, document date, reason) rows. <c>@t1</c> are the registry types of role 1, <c>@t2</c> those of role 2; <c>@s</c>/<c>@e</c> optionally bound the document date (the probe).</summary>
    internal static readonly string Derived = $@"
SELECT x.id, x.dt, CASE
    WHEN NOT x.mapped THEN '{CommercialAccountingPendingReasons.ConfigurationMissing}'
    WHEN NOT ((x.trig = 1 AND x.isrole1) OR (x.trig = 2 AND NOT x.isrole1)) THEN '{CommercialAccountingPendingReasons.TriggerUnresolved}'
    WHEN x.posted THEN NULL
    WHEN x.live THEN '{CommercialAccountingPendingReasons.EffectPending}'
    WHEN x.dead THEN '{CommercialAccountingPendingReasons.EffectFailed}'
    WHEN x.pstate = 3 THEN '{CommercialAccountingPendingReasons.PeriodClosed}'
    WHEN x.pstate IS NULL THEN '{CommercialAccountingPendingReasons.PeriodMissing}'
    ELSE '{CommercialAccountingPendingReasons.EffectMissing}' END AS reason
FROM (
  SELECT d.{CD.Id} AS id, d.{CD.DocumentDate} AS dt, l.{VL.VersionId} IS NOT NULL AS mapped, l.{VL.RevenueTrigger} AS trig, (d.{CD.DocType} = ANY(@t1)) AS isrole1,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = 'commdoc:' || d.{CD.Id}::text || ':accounting:{CommercialAccountingEventKey.Revenue}' AND j.{JE.Status} = 4) AS posted,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = 'commdoc:' || d.{CD.Id}::text || ':accounting:{CommercialAccountingEventKey.Revenue}' AND j.{JE.Status} IN (1, 2, 3)) AS live,
    EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.SourceKey} = 'commdoc:' || d.{CD.Id}::text || ':accounting:{CommercialAccountingEventKey.Revenue}' AND j.{JE.Status} IN (5, 6)) AS dead,
    (SELECT p.{FP.Status} FROM {FP.Table} p WHERE d.{CD.DocumentDate} BETWEEN p.{FP.StartDate} AND p.{FP.EndDate} LIMIT 1) AS pstate
  FROM {CD.Table} d
  LEFT JOIN {VL.Table} l ON l.{VL.VersionId} = (SELECT v.{Ver.Id} FROM {Ver.Table} v ORDER BY v.{Ver.Version} DESC LIMIT 1) AND l.{VL.DocType} = d.{CD.DocType}
  WHERE d.{CD.Status} = 3 AND d.{CD.DocType} = ANY(@t12) AND (@s::date IS NULL OR d.{CD.DocumentDate} BETWEEN @s AND @e)
) x";

    /// <summary>The registry types the derivation considers, by declared role (static registry data): executing roles only, never a purchase type.</summary>
    internal static (string[] Role1, string[] Role2) TypesOf(ICommercialDocumentTypeRegistry types)
    {
        string[] Of(PhysicalRole role) => [.. types.Roles.Where(r => types.IsRegistered(r.DocType) && types.RoleOf(r.DocType) == role && !PurchaseDocumentTypes.IsPurchaseType(r.DocType)).Select(r => r.DocType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return (Of(PhysicalRole.ExecutesInDirectMode), Of(PhysicalRole.ExecutesAlways));
    }

    /// <summary>Whether the registry declares at least one executing, non-purchase type: without one the derivation has nothing to judge and its section is VACUOUSLY empty (D-327 caution (1c)).</summary>
    internal static bool HasExecutingTypes(ICommercialDocumentTypeRegistry types) { var t = TypesOf(types); return t.Role1.Length + t.Role2.Length > 0; }

    private static NpgsqlCommand Command(string sql, NpgsqlConnection conn, NpgsqlTransaction tx, (string[] Role1, string[] Role2) t, DateOnly? start, DateOnly? end)
    {
        var cmd = new NpgsqlCommand(sql, conn, tx);
        void Arr(string name, string[] v) => cmd.Parameters.Add(new NpgsqlParameter(name, NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = v });
        Arr("t1", t.Role1); Arr("t2", t.Role2); Arr("t12", [.. t.Role1, .. t.Role2]);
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
            await using var q = Command($"SELECT z.reason, count(*), (array_agg(z.id ORDER BY z.id))[1:{SampleSize}] FROM ({Derived}) z WHERE z.reason IS NOT NULL GROUP BY z.reason", conn, tx, t, null, null);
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
        await using var q = Command($"SELECT EXISTS (SELECT 1 FROM ({Derived}) z WHERE z.reason IS NOT NULL)", conn, tx, t, start, end);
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
