using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Currency;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;

namespace Hasm.Infrastructure.Receivables;

/// <summary>Business audit events of allocation records (company stream). PROVISIONAL block 3170-3179 for Phase 3.17 (the lead allocates the final block at integration; persisted codes are never renumbered once merged).</summary>
public static class AllocationAuditEvents
{
    public const short Requested = 3170;
    public const short Approved = 3171;
    public const short Unallocated = 3172;
    /// <summary>A request to un-allocate (fully or partly); the approval is <see cref="Unallocated"/>.</summary>
    public const short UnallocationRequested = 3173;
}

/// <summary>1 receivable (a customer side: receipt voucher, sales invoice, sales credit note), 2 payable (a supplier side). Stored as a smallint.</summary>
public enum AllocationDirection : short { Receivable = 1, Payable = 2 }

/// <summary>1 an approved cash voucher, 2 an approved commercial document (a credit or debit note; none is registered today).</summary>
public enum AllocationSourceKind : short { CashVoucher = 1, Document = 2 }

/// <summary>The derived state of an allocation: requested (not yet approved), active (approved, counts against the open amounts), partially unallocated (some of it reversed by approved un-allocations), unallocated (all of it reversed).</summary>
public enum AllocationState { Requested = 1, Active = 2, Unallocated = 3, PartiallyUnallocated = 4 }

/// <summary>A request to allocate <see cref="Amount"/> of the source (voucher or document) to the target document. Party and currency are NEVER inputs: they are read from the sealed sources.</summary>
public sealed record AllocationInput(AllocationDirection Direction, AllocationSourceKind SourceKind, Guid SourceId, Guid TargetDocumentId, decimal Amount, string? IdempotencyKey);

public sealed record AllocationRecordView(Guid Id, short Kind, AllocationDirection Direction, AllocationSourceKind SourceKind, Guid? VoucherId, Guid? SourceDocumentId, Guid TargetDocumentId, Guid PartyId, string Currency,
    decimal Amount, Guid? RefId, Guid? AllocationId, string? Reason, Guid ActorId, DateTimeOffset CreatedAtUtc, bool Replayed = false, decimal? Remaining = null);

/// <summary>The classification of a document type: the side it takes, the APPROVED basis (decision or standard paragraph) that fixes it, and whether it may be the SOURCE of an allocation (a credit-nature document such as an approved credit note; an invoice is never a source). PostgreSQL cannot know a document type, so this role is enforced by the service only. A type without an entry is refused (<c>allocation_document_type_not_classified</c>).</summary>
public sealed record DocumentTypeClassification(AllocationDirection Direction, string Basis, bool MaySource = false);

/// <summary>
/// The explicit allow-list of document types that may be allocated, with their classification (Q-R3-5): derived from the contractual right to receive (receivable, IFRS 9 3.2.3; D-202, D-322, D-537) or the obligation to pay (payable, IFRS 9 3.3.1; ROADMAP 3.15, D-201),
/// NEVER from a name or the sign of an amount. Production composes <see cref="NoAllocatableDocumentTypes"/> (empty): the sales invoice and supplier invoice types are registrable only once they exist (3.16 S1, 3.15 S6) and their recognition policy is approved;
/// purchase and sales returns, credit and debit notes, orders, goods receipts and deliveries stay refused (not classified; docs/PHASE-3.17-R3-QUESTIONS-CLASSIFIED.md), and a receivable is never allocated against a payable (offsetting, IAS 32.42).
/// </summary>
public interface IAllocatableDocumentTypes
{
    DocumentTypeClassification? ClassificationOf(string documentType);
}

public sealed class NoAllocatableDocumentTypes : IAllocatableDocumentTypes
{
    public static readonly NoAllocatableDocumentTypes Instance = new();
    public DocumentTypeClassification? ClassificationOf(string documentType) => null;
}

/// <summary>A fixed allow-list (the test composition, or a later registration that cites its approved basis).</summary>
public sealed class AllocatableDocumentTypes(IReadOnlyDictionary<string, DocumentTypeClassification> map) : IAllocatableDocumentTypes
{
    public DocumentTypeClassification? ClassificationOf(string documentType) => map.TryGetValue(documentType, out var c) ? c : null;
}

/// <summary>
/// The audited company-side store of ALLOCATION RECORDS (Phase 3.17 slice R3, docs/PHASE-3.17.md section 5; company migration 0070, owner-authorized 2026-12-11). RECORD ONLY: nothing here writes a journal entry, changes a voucher or a document, moves cash, or
/// calls the counting hook (no posting happens, so there is no counted business event; a reflection test pins that this class does not reference the counter). <b>No authorization here by design:</b> the permission wrapper (receivables allocate / approve /
/// un-allocate, none in any preset, administrator not widened) is a later step that needs the permission catalog and classification pins; until then no endpoint exposes this service.
/// A request is a proposal; an INDEPENDENT approver (another user) approves exactly that request, and that approval row is the allocation; an un-allocation is a new row with a reason, never an update. Every write is audited in the same transaction.
/// PostgreSQL re-derives and re-enforces every rule under its own locks (sum limits, same party, direction, currency, approved sources, independence, append-only), so a racing writer cannot get past it. Same-currency allocation across DIFFERENT rates is allowed (IAS 21,
/// D-472); the rates themselves are validated through <see cref="ExchangeRateValidator"/> (a document whose sealed rate is unusable is refused) and are never compared, copied or used to compute anything here: an exchange difference is Phase 3.18.
/// </summary>
public sealed partial class AllocationService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, IAllocatableDocumentTypes types)
{
    public const decimal MaxAmount = 999_999_999_999_999m;
    public const int MaxReasonLength = 500;

    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code);
    }
    private sealed class Replay(Guid id) : Exception("replay") { public Guid Id { get; } = id; }
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, code, [new FieldError(field, code)]);

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == AR.UqIdempotency) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "idempotency_race"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == AR.UqRef) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "allocation_already_answered"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, GuardCode(ex.MessageText)); }   // a PostgreSQL guard refused: nothing was written
    }

    /// <summary>The stable code of a guard refusal: the text before the first colon when it starts with "allocation_" (the guard messages are "code: explanation"), else the generic code.</summary>
    internal static string GuardCode(string? message)
    {
        var head = (message ?? "").Split(':', 2)[0].Trim();
        return (head.StartsWith("allocation_", StringComparison.Ordinal) || head == FxSettlementGate.DifferenceCode) && head.All(ch => char.IsAsciiLetterLower(ch) || ch == '_') ? head : "invariant_violation";
    }

    private static readonly string Select = $"SELECT {AR.Id}, {AR.Kind}, {AR.Direction}, {AR.SourceKind}, {AR.VoucherId}, {AR.SourceDocumentId}, {AR.TargetDocumentId}, {AR.PartyId}, {AR.Currency}, {AR.Amount}, {AR.RefId}, {AR.Reason}, {AR.ActorId}, {AR.CreatedAtUtc}, {AR.AllocationId} FROM {AR.Table}";

    private static AllocationRecordView Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetInt16(1), (AllocationDirection)r.GetInt16(2), (AllocationSourceKind)r.GetInt16(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetGuid(5),
        r.GetGuid(6), r.GetGuid(7), r.GetString(8).Trim(), r.GetDecimal(9), r.IsDBNull(10) ? null : r.GetGuid(10), r.IsDBNull(14) ? null : r.GetGuid(14), r.IsDBNull(11) ? null : r.GetString(11), r.GetGuid(12), new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(13), DateTimeKind.Utc)));

    private static async Task<AllocationRecordView?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string where, Action<NpgsqlCommand> bind, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"{Select} WHERE {where}", conn, tx);
        bind(q);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    private static string Canonical(AllocationInput i) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', (short)i.Direction, (short)i.SourceKind, i.SourceId, i.TargetDocumentId, i.Amount.ToString("0.######", CultureInfo.InvariantCulture))))).ToLowerInvariant();

    private sealed record Side(Guid? PartyId, string Currency, string? DocType, decimal? Rate);

    /// <summary>Reads the party, currency and (for a document) type and sealed rate of one side. Missing or not approved answers like an unknown id.</summary>
    private static async Task<Side> SideAsync(CompanyAuditedWork work, bool voucher, Guid id, string field, CancellationToken ct)
    {
        var sql = voucher
            ? $"SELECT {CV.PartyId}, {CV.Currency}, NULL::text, NULL::numeric FROM {CV.Table} WHERE {CV.Id} = @id"
            : $"SELECT {CD.PartyId}, {CD.Currency}, {CD.DocType}, {CA.ExchangeRate} FROM {CD.Table} WHERE {CD.Id} = @id AND {CD.Status} = 3";
        await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw Invalid(field, voucher ? "allocation_source_not_found" : "allocation_document_not_found");
        return new Side(r.IsDBNull(0) ? null : r.GetGuid(0), r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetDecimal(3));
    }

    private static async Task<(string BaseCurrency, int MinorUnits)> CurrencyAsync(CompanyAuditedWork work, string currency, CancellationToken ct)
    {
        string? baseCcy;
        await using (var q = new NpgsqlCommand($"SELECT {CC.Code} FROM {CC.Table} WHERE {CC.IsBase}", work.Connection, work.Transaction)) baseCcy = (await q.ExecuteScalarAsync(ct)) as string;
        if (baseCcy is null) throw new Abort(ConfigStatus.Conflict, "base_currency_missing");
        await using var m = new NpgsqlCommand($"SELECT {CU.MinorUnits} FROM {CU.Table} WHERE {CU.Code} = @c", work.Connection, work.Transaction);
        m.Parameters.AddWithValue("c", currency);
        var units = await m.ExecuteScalarAsync(ct);
        return (baseCcy.Trim(), units is null ? throw Invalid("currency", "currency_unknown") : Convert.ToInt32(units, CultureInfo.InvariantCulture));
    }

    /// <summary>Service-level checks that PostgreSQL cannot make (the type classification and the credit-source role) or repeats only partly (rate usability): refusals are fail closed. Returns the party and currency of the allocation.</summary>
    private async Task<(Guid Party, string Currency)> CheckSidesAsync(CompanyAuditedWork work, AllocationInput input, CancellationToken ct)
    {
        var source = await SideAsync(work, input.SourceKind == AllocationSourceKind.CashVoucher, input.SourceId, "sourceId", ct);
        var target = await SideAsync(work, false, input.TargetDocumentId, "targetDocumentId", ct);
        if (source.PartyId is not { } party) throw new Abort(ConfigStatus.Conflict, "allocation_voucher_party_missing");
        if (target.PartyId != party) throw new Abort(ConfigStatus.Conflict, "allocation_party_mismatch");
        foreach (var (side, field, isSource) in new[] { (source, "sourceId", true), (target, "targetDocumentId", false) })
        {
            if (side.DocType is null) continue;   // a voucher side
            if (types.ClassificationOf(side.DocType) is not { } cls) throw Invalid(field, "allocation_document_type_not_classified");
            if (cls.Direction != input.Direction) throw new Abort(ConfigStatus.Conflict, "allocation_direction_mismatch");
            if (isSource && !cls.MaySource) throw Invalid(field, "allocation_document_type_not_a_source");     // an invoice is never the source of an allocation against another invoice
            if (!isSource && cls.MaySource) throw Invalid(field, "allocation_document_type_not_a_target");     // a credit-source type is not settled by an allocation
        }
        var (baseCcy, minor) = await CurrencyAsync(work, target.Currency, ct);
        if (!string.Equals(source.Currency, target.Currency, StringComparison.OrdinalIgnoreCase)) throw new Abort(ConfigStatus.Conflict, "allocation_currency_mismatch");   // not supported until Phase 3.18
        // every rate in play goes through the central validator (inside the gate); a genuine exchange difference (same non-base currency at different rates, or a voucher without a rate in a foreign currency) is refused until 3.18
        if (!FxSettlementGate.TryAllow(new FxSettlementSide(source.Currency, source.Rate), new FxSettlementSide(target.Currency, target.Rate), baseCcy, out var fxCode))
            throw fxCode == ExchangeRateValidator.InvalidCode ? Invalid("currency", fxCode) : new Abort(ConfigStatus.Conflict, fxCode ?? FxSettlementGate.DifferenceCode);
        if (input.Amount != decimal.Round(input.Amount, Math.Clamp(minor, 0, 6))) throw Invalid("amount", "too_many_decimals");   // currency minor units: a SERVICE-only rule (PostgreSQL bounds the scale at 6 decimals)
        return (party, target.Currency);
    }

    private async Task InsertAsync(CompanyAuditedWork work, Guid id, short kind, AllocationDirection direction, AllocationSourceKind sourceKind, Guid? voucherId, Guid? sourceDocId, Guid targetId, Guid party, string currency,
        decimal amount, Guid? refId, Guid? allocationId, string? reason, string? key, string? hash, Guid actor, CancellationToken ct)
    {
        await using var ins = new NpgsqlCommand($"INSERT INTO {AR.Table} ({AR.Id}, {AR.Kind}, {AR.Direction}, {AR.SourceKind}, {AR.VoucherId}, {AR.SourceDocumentId}, {AR.TargetDocumentId}, {AR.PartyId}, {AR.Currency}, {AR.Amount}, {AR.RefId}, {AR.AllocationId}, {AR.Reason}, {AR.IdempotencyKey}, {AR.PayloadHash}, {AR.ActorId}, {AR.CreatedAtUtc}) " +
            "VALUES (@id, @k, @d, @sk, @v, @sd, @t, @p, @c, @a, @r, @al, @re, @ik, @ph, @actor, now())", work.Connection, work.Transaction);
        ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("k", kind); ins.Parameters.AddWithValue("d", (short)direction); ins.Parameters.AddWithValue("sk", (short)sourceKind);
        ins.Parameters.Add(new NpgsqlParameter("v", NpgsqlDbType.Uuid) { Value = voucherId is { } v ? v : DBNull.Value });
        ins.Parameters.Add(new NpgsqlParameter("sd", NpgsqlDbType.Uuid) { Value = sourceDocId is { } sd ? sd : DBNull.Value });
        ins.Parameters.AddWithValue("t", targetId); ins.Parameters.AddWithValue("p", party); ins.Parameters.AddWithValue("c", currency);
        ins.Parameters.Add(new NpgsqlParameter("a", NpgsqlDbType.Numeric) { Value = amount });
        ins.Parameters.Add(new NpgsqlParameter("r", NpgsqlDbType.Uuid) { Value = refId is { } r ? r : DBNull.Value });
        ins.Parameters.Add(new NpgsqlParameter("al", NpgsqlDbType.Uuid) { Value = allocationId is { } al ? al : DBNull.Value });
        ins.Parameters.Add(new NpgsqlParameter("re", NpgsqlDbType.Text) { Value = (object?)reason ?? DBNull.Value });
        ins.Parameters.Add(new NpgsqlParameter("ik", NpgsqlDbType.Varchar) { Value = (object?)key ?? DBNull.Value });
        ins.Parameters.Add(new NpgsqlParameter("ph", NpgsqlDbType.Char) { Value = (object?)hash ?? DBNull.Value });
        ins.Parameters.AddWithValue("actor", actor);
        await ins.ExecuteNonQueryAsync(ct);
    }

    // ================================================================================================================ request

    /// <summary>
    /// A user proposes an allocation. Idempotent per (user, key): the same key with the same payload returns the original request (<c>Replayed</c>, nothing is written); the same key with another payload is refused (<c>idempotency_key_reused</c>).
    /// A request reserves nothing: only the approval counts against the open amounts, so two requests for the same open amount can both exist and only the first approval succeeds.
    /// </summary>
    public async Task<ConfigResult<AllocationRecordView>> RequestAsync(Guid actor, Guid companyId, AllocationInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<AllocationRecordView>.Invalid([new FieldError("body", "required")]);
        var errors = new List<FieldError>();
        if (!Enum.IsDefined(input.Direction)) errors.Add(new("direction", "invalid"));
        if (!Enum.IsDefined(input.SourceKind)) errors.Add(new("sourceKind", "invalid"));
        if (input.SourceId == Guid.Empty) errors.Add(new("sourceId", "required"));
        if (input.TargetDocumentId == Guid.Empty) errors.Add(new("targetDocumentId", "required"));
        if (input.Amount <= 0m || input.Amount > MaxAmount) errors.Add(new("amount", "must_be_positive"));
        var key = input.IdempotencyKey?.Trim();
        if (key is null || !KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "invalid"));
        if (errors.Count > 0) return ConfigResult<AllocationRecordView>.Invalid(errors);
        var hash = Canonical(input);
        try
        {
            var id = await Mutate(companyId, async work =>
            {
                if (await FindRequestAsync(work.Connection, work.Transaction, actor, key!, ct) is { } e) throw e.Hash == hash ? new Replay(e.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                var (party, currency) = await CheckSidesAsync(work, input, ct);
                var rid = Guid.NewGuid();
                var voucher = input.SourceKind == AllocationSourceKind.CashVoucher ? input.SourceId : (Guid?)null;
                var doc = input.SourceKind == AllocationSourceKind.Document ? input.SourceId : (Guid?)null;
                await InsertAsync(work, rid, 1, input.Direction, input.SourceKind, voucher, doc, input.TargetDocumentId, party, currency, input.Amount, null, null, null, key, hash, actor, ct);
                await work.AppendAuditAsync(new AuditEventData(AllocationAuditEvents.Requested, ActorUserId: actor, SubjectId: rid, Detail: $"allocation requested target={input.TargetDocumentId:N} source={input.SourceId:N} amount={input.Amount.ToString("0.######", CultureInfo.InvariantCulture)} {currency}"), ct);
                return rid;
            }, ct);
            if (!id.IsOk) return new ConfigResult<AllocationRecordView>(id.Status, id.Code, default, id.Fields, id.CurrentRevision);
            return ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, id.Value, ct))!);
        }
        catch (Replay replay) { return ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
    }

    private sealed record Found(Guid Id, string Hash);
    private static async Task<Found?> FindRequestAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid actor, string key, CancellationToken ct, short kind = 1)
    {
        await using var q = new NpgsqlCommand($"SELECT {AR.Id}, {AR.PayloadHash} FROM {AR.Table} WHERE {AR.Kind} = @kind AND {AR.ActorId} = @a AND {AR.IdempotencyKey} = @k", conn, tx);
        q.Parameters.AddWithValue("a", actor); q.Parameters.AddWithValue("k", key); q.Parameters.AddWithValue("kind", kind);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new Found(r.GetGuid(0), r.GetString(1).Trim()) : null;
    }

    // ================================================================================================================ approve

    /// <summary>
    /// An INDEPENDENT user (not the requester) approves exactly the request: the approval row is the allocation and every rule is re-derived by PostgreSQL under the locks. Idempotent: an approved request answers with its existing approval (<c>Replayed</c>).
    /// </summary>
    public async Task<ConfigResult<AllocationRecordView>> ApproveAsync(Guid approver, Guid companyId, Guid requestId, CancellationToken ct = default)
    {
        try
        {
            var id = await Mutate(companyId, async work =>
            {
                var req = await LoadAsync(work.Connection, work.Transaction, $"{AR.Id} = @id AND {AR.Kind} = 1", q => q.Parameters.AddWithValue("id", requestId), ct) ?? throw new Abort(ConfigStatus.NotFound, "allocation_request_not_found");
                if (req.ActorId == approver) throw new Abort(ConfigStatus.Conflict, "allocation_approver_not_independent");
                if (await LoadAsync(work.Connection, work.Transaction, $"{AR.RefId} = @id", q => q.Parameters.AddWithValue("id", requestId), ct) is { } existing) throw new Replay(existing.Id);
                var input = new AllocationInput(req.Direction, req.SourceKind, (req.VoucherId ?? req.SourceDocumentId)!.Value, req.TargetDocumentId, req.Amount, null);
                await CheckSidesAsync(work, input, ct);   // type classification and rate usability, repeated for the approval (PostgreSQL repeats the sums, parties, currencies and states under its locks)
                var aid = Guid.NewGuid();
                await InsertAsync(work, aid, 2, req.Direction, req.SourceKind, req.VoucherId, req.SourceDocumentId, req.TargetDocumentId, req.PartyId, req.Currency, req.Amount, req.Id, null, null, null, null, approver, ct);
                await work.AppendAuditAsync(new AuditEventData(AllocationAuditEvents.Approved, ActorUserId: approver, SubjectId: aid, Detail: $"allocation approved request={req.Id:N} target={req.TargetDocumentId:N} amount={req.Amount.ToString("0.######", CultureInfo.InvariantCulture)} {req.Currency}"), ct);
                return aid;
            }, ct);
            return await Finish(companyId, id, ct);
        }
        catch (Replay replay) { return ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
    }

    private async Task<ConfigResult<AllocationRecordView>> Finish(Guid companyId, ConfigResult<Guid> id, CancellationToken ct) =>
        id.IsOk ? ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, id.Value, ct))!) : new ConfigResult<AllocationRecordView>(id.Status, id.Code, default, id.Fields, id.CurrentRevision);

    // ================================================================================================================ un-allocation (maker-checker, full or partial)

    /// <summary>
    /// A user requests the (full or partial) un-allocation of one approved allocation: <paramref name="amount"/> null means the whole remaining amount, otherwise a positive amount up to the remaining amount. A mandatory reason and an idempotency key are required.
    /// The request changes nothing; an INDEPENDENT user approves it (<see cref="ApproveUnallocationAsync"/>) and only that approval reduces the allocation. History is never edited: the original approval stays, the reductions are rows of their own.
    /// </summary>
    public async Task<ConfigResult<AllocationRecordView>> RequestUnallocationAsync(Guid actor, Guid companyId, Guid allocationId, decimal? amount, string? reason, string? idempotencyKey, CancellationToken ct = default)
    {
        var text = reason?.Trim(); var key = idempotencyKey?.Trim();
        var errors = new List<FieldError>();
        if (string.IsNullOrEmpty(text)) errors.Add(new("reason", "required")); else if (text.Length > MaxReasonLength || text.Any(char.IsControl)) errors.Add(new("reason", "invalid"));
        if (amount is { } a && (a <= 0m || a > MaxAmount)) errors.Add(new("amount", "must_be_positive"));
        if (key is null || !KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "invalid"));
        if (errors.Count > 0) return ConfigResult<AllocationRecordView>.Invalid(errors);
        try
        {
            var id = await Mutate(companyId, async work =>
            {
                var app = await LoadAsync(work.Connection, work.Transaction, $"{AR.Id} = @id AND {AR.Kind} = 2", q => q.Parameters.AddWithValue("id", allocationId), ct) ?? throw new Abort(ConfigStatus.NotFound, "allocation_not_found");
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', allocationId, amount?.ToString("0.######", CultureInfo.InvariantCulture) ?? "all", text)))).ToLowerInvariant();
                if (await FindRequestAsync(work.Connection, work.Transaction, actor, key!, ct, 3) is { } e) throw e.Hash == hash ? new Replay(e.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                var remaining = await RemainingAsync(work.Connection, work.Transaction, app, ct);
                var take = amount ?? remaining;
                if (take <= 0m) throw new Abort(ConfigStatus.Conflict, "allocation_unallocation_exceeds_remaining");
                if (amount is { } given && decimal.Round(given, 6) != given) throw Invalid("amount", "too_many_decimals");
                var uid = Guid.NewGuid();
                await InsertAsync(work, uid, 3, app.Direction, app.SourceKind, app.VoucherId, app.SourceDocumentId, app.TargetDocumentId, app.PartyId, app.Currency, take, null, app.Id, text, key, hash, actor, ct);
                await work.AppendAuditAsync(new AuditEventData(AllocationAuditEvents.UnallocationRequested, ActorUserId: actor, SubjectId: uid, Detail: $"un-allocation requested allocation={app.Id:N} amount={take.ToString("0.######", CultureInfo.InvariantCulture)} {app.Currency}"), ct);
                return uid;
            }, ct);
            return await Finish(companyId, id, ct);
        }
        catch (Replay replay) { return ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
    }

    /// <summary>An INDEPENDENT user (not the requester) approves exactly that un-allocation request; PostgreSQL re-checks under the locks that the amount is still within the remaining amount (the allocated amount never goes negative). Idempotent (<c>Replayed</c>). No journal entry, voucher or document is touched.</summary>
    public async Task<ConfigResult<AllocationRecordView>> ApproveUnallocationAsync(Guid approver, Guid companyId, Guid unallocationRequestId, CancellationToken ct = default)
    {
        try
        {
            var id = await Mutate(companyId, async work =>
            {
                var req = await LoadAsync(work.Connection, work.Transaction, $"{AR.Id} = @id AND {AR.Kind} = 3", q => q.Parameters.AddWithValue("id", unallocationRequestId), ct) ?? throw new Abort(ConfigStatus.NotFound, "allocation_unallocation_request_not_found");
                if (req.ActorId == approver) throw new Abort(ConfigStatus.Conflict, "allocation_approver_not_independent");
                if (await LoadAsync(work.Connection, work.Transaction, $"{AR.RefId} = @id", q => q.Parameters.AddWithValue("id", unallocationRequestId), ct) is { } existing) throw new Replay(existing.Id);
                var uid = Guid.NewGuid();
                await InsertAsync(work, uid, 4, req.Direction, req.SourceKind, req.VoucherId, req.SourceDocumentId, req.TargetDocumentId, req.PartyId, req.Currency, req.Amount, req.Id, req.AllocationId, req.Reason, null, null, approver, ct);
                await work.AppendAuditAsync(new AuditEventData(AllocationAuditEvents.Unallocated, ActorUserId: approver, SubjectId: uid, Detail: $"allocation un-allocated request={req.Id:N} allocation={req.AllocationId:N} amount={req.Amount.ToString("0.######", CultureInfo.InvariantCulture)} {req.Currency}"), ct);
                return uid;
            }, ct);
            return await Finish(companyId, id, ct);
        }
        catch (Replay replay) { return ConfigResult<AllocationRecordView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
    }

    private static async Task<decimal> RemainingAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, AllocationRecordView approval, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT coalesce(sum({AR.Amount}), 0) FROM {AR.Table} WHERE {AR.AllocationId} = @a AND {AR.Kind} = 4", conn, tx);
        q.Parameters.AddWithValue("a", approval.Id);
        return approval.Amount - Convert.ToDecimal(await q.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    // ================================================================================================================ reads (no lock, no write)

    public async Task<AllocationRecordView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var row = await LoadAsync(conn, null, $"{AR.Id} = @id", q => q.Parameters.AddWithValue("id", id), ct);
        return row is { Kind: 2 } ? row with { Remaining = await RemainingAsync(conn, null, row, ct) } : row;
    }

    /// <summary>The derived state of a REQUEST or an APPROVAL row (an un-allocation request or approval has no state of its own: it is part of the allocation it reduces).</summary>
    public async Task<AllocationState?> StateAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var row = await LoadAsync(conn, null, $"{AR.Id} = @id", q => q.Parameters.AddWithValue("id", id), ct);
        if (row is null || row.Kind > 2) return null;
        if (row.Kind == 1)
        {
            var answer = await LoadAsync(conn, null, $"{AR.RefId} = @id", q => q.Parameters.AddWithValue("id", id), ct);
            if (answer is null) return AllocationState.Requested;
            row = answer;
        }
        var remaining = await RemainingAsync(conn, null, row, ct);
        return remaining <= 0m ? AllocationState.Unallocated : remaining < row.Amount ? AllocationState.PartiallyUnallocated : AllocationState.Active;
    }

    /// <summary>The allocations of one document (as source or target) with a remaining amount above zero, oldest first; <see cref="AllocationRecordView.Remaining"/> is the amount still allocated.</summary>
    public async Task<IReadOnlyList<AllocationRecordView>> ActiveForDocumentAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        var list = new List<AllocationRecordView>();
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using (var q = new NpgsqlCommand($"{Select} a WHERE a.{AR.Kind} = 2 AND (a.{AR.TargetDocumentId} = @d OR a.{AR.SourceDocumentId} = @d) ORDER BY a.{AR.CreatedAtUtc}, a.{AR.Id}", conn))
        {
            q.Parameters.AddWithValue("d", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(Read(r));
        }
        var result = new List<AllocationRecordView>();
        foreach (var a in list)
        {
            var remaining = await RemainingAsync(conn, null, a, ct);
            if (remaining > 0m) result.Add(a with { Remaining = remaining });
        }
        return result;
    }
}

/// <summary>The allocated total per document that the open-item reader (R1) subtracts: the NET of the approved allocations of the document as target or as source (approvals minus approved un-allocations; a document is only one of the two while its net is above zero). No lock, no write.</summary>
public sealed class AllocationOpenItemAllocations(CompanyDatabaseResolver resolver) : IOpenItemAllocations
{
    /// <summary>The same net as <see cref="TotalsAsync"/>, as a correlated scalar subquery (V-19).</summary>
    public string? AllocatedSql(string documentIdSql) =>
        $"(SELECT coalesce(sum(CASE al.{AR.Kind} WHEN 2 THEN al.{AR.Amount} ELSE -al.{AR.Amount} END), 0) FROM {AR.Table} al WHERE (al.{AR.TargetDocumentId} = {documentIdSql} OR al.{AR.SourceDocumentId} = {documentIdSql}) AND al.{AR.Kind} IN (2, 4))";

    public async Task<IReadOnlyDictionary<Guid, decimal>> TotalsAsync(Guid companyId, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default)
    {
        var totals = new Dictionary<Guid, decimal>();
        if (documentIds.Count == 0) return totals;
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand(
            $"SELECT d.id, coalesce(sum(CASE a.{AR.Kind} WHEN 2 THEN a.{AR.Amount} ELSE -a.{AR.Amount} END), 0) FROM (SELECT unnest(@ids) AS id) d JOIN {AR.Table} a ON (a.{AR.TargetDocumentId} = d.id OR a.{AR.SourceDocumentId} = d.id) " +
            $"WHERE a.{AR.Kind} IN (2, 4) GROUP BY d.id", conn);
        q.Parameters.AddWithValue("ids", documentIds.ToArray());
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) totals[r.GetGuid(0)] = r.GetDecimal(1);
        return totals;
    }
}
