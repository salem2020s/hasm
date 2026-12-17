using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Npgsql;
using BR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;

namespace Hasm.Infrastructure.OfflineDrafts;

/// <summary>
/// Phase 4.7 S0/S2 (LB-3): the server half of the offline-draft revalidation. <see cref="EligibleTypes"/> is derived from the REGISTERED commercial document types (D-048: server-published, never a client list).
/// <see cref="ValidateAsync"/> is a DRY RUN: it reads and never writes (no document, event, audit, counter, stock or ledger row; it opens the company database for reads only and takes no lock that blocks a writer).
/// It reuses the existing permissions (commercial create/update, purchasing/sales update by type, branch scoped); it adds no permission code. Inert: nothing calls it until Cloud maps the endpoint class.
/// </summary>
public sealed partial class OfflineDraftService(AccessService access, CompanyDatabaseResolver resolver, ICommercialDocumentTypeRegistry types, IDraftWriteLicence? licence = null)
{
    [GeneratedRegex("^[a-z][a-z0-9_]{1,39}$")] private static partial Regex DocTypePattern();
    [GeneratedRegex("^[A-Z]{3}$")] private static partial Regex CurrencyPattern();
    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();
    private const int MaxLines = 5000;

    /// <summary>The registered types with the modes each accepts, ordinal order. Empty when no type is registered (the client then offers no offline draft).</summary>
    public IReadOnlyList<EligibleDraftType> EligibleTypes() =>
    [
        .. types.Types.Order(StringComparer.Ordinal).Select(t => new EligibleDraftType(t, [.. new[] { 1, 2 }.Where(m => types.IsModeAllowed(t, (CommercialMode)m))])),
    ];

    /// <summary>Same visibility rule as the registry listing of the online path: view or create on any scope, otherwise forbidden.</summary>
    public async Task<ConfigResult<IReadOnlyList<EligibleDraftType>>> EligibleTypesAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        return HoldsAnywhere(eff, PermissionCatalog.Codes.CommercialView) || HoldsAnywhere(eff, PermissionCatalog.Codes.CommercialCreate)
            ? ConfigResult<IReadOnlyList<EligibleDraftType>>.Ok(EligibleTypes()) : ConfigResult<IReadOnlyList<EligibleDraftType>>.Fail(ConfigStatus.Forbidden, OfflineDraftCodes.Forbidden);
    }

    private static bool HoldsAnywhere(EffectivePermissions eff, string code) =>
        eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.Scope == ScopeKind.Branch && g.Permissions.Contains(code));

    private static bool Covers(EffectivePermissions eff, string code, Guid branch) => eff.Has(code, ScopeTarget.Company) || eff.Has(code, ScopeTarget.Branch(branch));

    /// <summary>
    /// Revalidates one queued draft against current server state without persisting anything. Order: shape (400-class) -> type eligibility -> permission on the branch -> reads (branch, party, document revision, key probe).
    /// A permission refusal never reveals whether a branch, party or document exists. The result <c>ok</c> means exactly: the shape, type, mode, permission, branch active, party role, document status and revision and key probe
    /// checks listed in the contract passed. It is NOT a promise: the real create stays authoritative and revalidates items, units, accounting period, price/currency rules and Trial/licence limits
    /// (the online shape validator is private to the commercial service and is deliberately not reused, so the dry run stays free of any online side effect).
    /// L-2 note: the unregistered-type refusal precedes the permission check because it needs no state and the registered types are already visible to every viewer through the eligible-types list.
    /// </summary>
    public async Task<OfflineDraftVerdict> ValidateAsync(Guid user, Guid company, OfflineDraftRequest? request, CancellationToken ct = default)
    {
        var input = request?.Input;
        if (input is null) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.InvalidRequest, new FieldError("input", "required"));
        var errors = new List<FieldError>();
        var docType = input.DocType?.Trim() ?? "";
        var eligible = DocTypePattern().IsMatch(docType) && types.IsRegistered(docType);
        if (!eligible) errors.Add(new FieldError("docType", OfflineDraftCodes.TypeNotEligible));
        CheckShape(input, errors);
        if (request!.DocumentId is not null && request.BaseRevision is null) errors.Add(new FieldError("baseRevision", "required"));
        if (request.DocumentId is null && request.BaseRevision is not null) errors.Add(new FieldError("documentId", "required"));
        if (eligible && input.Mode is 1 or 2 && !types.IsModeAllowed(docType, (CommercialMode)input.Mode!.Value)) errors.Add(new FieldError("mode", "mode_not_allowed_for_type"));
        if (errors.Count > 0)
            return errors.Any(e => e.Code == OfflineDraftCodes.TypeNotEligible) && errors.Count == 1 ? OfflineDraftVerdict.Refuse(OfflineDraftCodes.TypeNotEligible, errors[0]) : OfflineDraftVerdict.Refuse(OfflineDraftCodes.InvalidRequest, [.. errors]);
        if (input.Lines?.Any(l => l?.Sources is { Count: > 0 }) == true)
            return OfflineDraftVerdict.Refuse(OfflineDraftCodes.SourcesUnsupported, new FieldError("lines", OfflineDraftCodes.SourcesUnsupported));   // fail-closed: source references have their own visibility rules (L-1), not revalidated offline

        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        var branch = input.BranchId!.Value;
        if (!Allowed(eff, docType, branch, request.DocumentId is not null)) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.Forbidden);
        // D-577 (Q-L43): licence read-only means no new draft and no edit, so the dry run of such a write refuses it as the real write would. After authorization (a forbidden caller learns nothing
        // about the licence) and before any state is read. Reads (eligible-types) and the retained drafts themselves are never affected.
        if (DraftWriteLicenceGate(licence) is { } refused) return refused;

        await using var conn = await resolver.OpenAsync(company, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
        try
        {
            if (request.DocumentId is { } doc)
            {
                var verdict = await CheckDocumentAsync(conn, tx, eff, user, doc, request.BaseRevision!.Value, docType, ct);
                if (verdict is not null) return verdict;
            }
            await using (var q = new NpgsqlCommand($"SELECT {BR.IsActive} FROM {BR.Table} WHERE {BR.Id} = @b", conn, tx))
            {
                q.Parameters.AddWithValue("b", branch);
                var v = await q.ExecuteScalarAsync(ct);
                if (v is null) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.NeedsReview, new FieldError("branchId", "branch_not_found"));
                if (!(bool)v) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.NeedsReview, new FieldError("branchId", "branch_inactive"));
            }
            await using (var q = new NpgsqlCommand($"SELECT 1 FROM {PR.Table} WHERE {PR.PartyId} = @p AND {PR.IsActive}", conn, tx))
            {
                q.Parameters.AddWithValue("p", input.PartyId!.Value);
                if (await q.ExecuteScalarAsync(ct) is null) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.NeedsReview, new FieldError("partyId", "party_role_required"));
            }
            if (request.DocumentId is null)
            {
                await using var q = new NpgsqlCommand($"SELECT {CD.Id} FROM {CD.Table} WHERE {CD.DocType} = @t AND {CD.CreatedBy} = @u AND {CD.IdempotencyKey} = @k", conn, tx);
                q.Parameters.AddWithValue("t", docType); q.Parameters.AddWithValue("u", user); q.Parameters.AddWithValue("k", input.IdempotencyKey!.Trim());
                if (await q.ExecuteScalarAsync(ct) is Guid existing) return new OfflineDraftVerdict(true, OfflineDraftCodes.KeyExists, [], ReplayOfDocumentId: existing);
            }
            return new OfflineDraftVerdict(true, OfflineDraftCodes.Ok, []);
        }
        finally { await tx.RollbackAsync(CancellationToken.None); }   // a dry run never commits
    }

    private static bool Allowed(EffectivePermissions eff, string docType, Guid branch, bool edit)
    {
        if (PurchaseDocumentTypes.IsPurchaseType(docType) && !Covers(eff, PermissionCatalog.Codes.PurchasingUpdate, branch)) return false;
        if (SalesDocumentTypes.IsSalesType(docType) && !Covers(eff, PermissionCatalog.Codes.SalesUpdate, branch)) return false;
        return Covers(eff, edit ? PermissionCatalog.Codes.CommercialUpdate : PermissionCatalog.Codes.CommercialCreate, branch);
    }

    private async Task<OfflineDraftVerdict?> CheckDocumentAsync(NpgsqlConnection conn, NpgsqlTransaction tx, EffectivePermissions eff, Guid user, Guid id, long baseRevision, string docType, CancellationToken ct)
    {
        Guid docBranch; string storedType; short status; long revision;
        await using (var q = new NpgsqlCommand($"SELECT {CD.BranchId}, {CD.DocType}, {CD.Status}, {CD.Revision} FROM {CD.Table} WHERE {CD.Id} = @i", conn, tx))
        {
            q.Parameters.AddWithValue("i", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))   // as the online path (Authorized): only a company-wide holder of the update permission learns that a document does not exist; a branch-scoped caller gets the plain refusal
                return eff.Has(PermissionCatalog.Codes.CommercialUpdate, ScopeTarget.Company) ? OfflineDraftVerdict.Refuse(OfflineDraftCodes.NotFound) : OfflineDraftVerdict.Refuse(OfflineDraftCodes.Forbidden);
            docBranch = r.GetGuid(0); storedType = r.GetString(1).Trim(); status = r.GetInt16(2); revision = r.GetInt64(3);
        }
        // a caller with no update authority over the document's own branch (or type) gets the same refusal as for any other forbidden call, never a status or revision
        if (!Allowed(eff, storedType, docBranch, edit: true)) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.Forbidden);
        if (!string.Equals(storedType, docType, StringComparison.Ordinal)) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.InvalidRequest, new FieldError("docType", "document_type_mismatch"));
        if (status != (short)CommercialStatus.Draft) return OfflineDraftVerdict.Refuse(OfflineDraftCodes.NeedsReview, new FieldError("documentId", "document_not_draft"));
        if (revision != baseRevision) return new OfflineDraftVerdict(false, OfflineDraftCodes.Conflict, [new FieldError("baseRevision", "revision_conflict")], CurrentRevision: revision);
        return null;
    }

    private static void CheckShape(CommercialDocumentInput input, List<FieldError> errors)
    {
        var currency = input.Currency?.Trim().ToUpperInvariant() ?? "";
        if (!CurrencyPattern().IsMatch(currency)) errors.Add(new FieldError("currency", "currency_invalid"));
        if (input.BranchId is null) errors.Add(new FieldError("branchId", "required"));
        if (input.PartyId is null) errors.Add(new FieldError("partyId", "required"));
        if (input.DocumentDate is null) errors.Add(new FieldError("documentDate", "required"));
        if (input.Mode is null) errors.Add(new FieldError("mode", "required"));
        else if (input.Mode is < 1 or > 2) errors.Add(new FieldError("mode", "invalid_value"));
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > 500 } || note?.Any(char.IsControl) == true) errors.Add(new FieldError("note", "note_invalid"));
        if (!KeyPattern().IsMatch(input.IdempotencyKey?.Trim() ?? "")) errors.Add(new FieldError("idempotencyKey", "idempotency_key_invalid"));
        var lines = input.Lines ?? [];
        if (lines.Count > MaxLines) errors.Add(new FieldError("lines", "too_many_lines"));
        for (var n = 0; n < Math.Min(lines.Count, MaxLines); n++)
        {
            var l = lines[n];
            if (l is null) { errors.Add(new FieldError($"lines[{n}]", "required")); continue; }
            if (l.ItemId is null) errors.Add(new FieldError($"lines[{n}].itemId", "required"));
            if (l.UnitId is null) errors.Add(new FieldError($"lines[{n}].unitId", "required"));
            if (l.Quantity is null) errors.Add(new FieldError($"lines[{n}].quantity", "required"));
            else if (l.Quantity <= 0 || l.Quantity >= 1_000_000_000m || decimal.Round(l.Quantity.Value, 10) != l.Quantity) errors.Add(new FieldError($"lines[{n}].quantity", "out_of_range"));
        }
    }

    /// <summary>
    /// The licence rule for writing a draft (owner decision D-577, Q-4): in a licence read-only state (expired, unverified, suspended, unentitled version, unlicensed over limit) a new draft and an edit are refused;
    /// at the Trial LIMIT they stay allowed (the licence policy class "draft create or edit" decides; this method adds no rule). It supersedes the earlier reading of PHASE-4.7 conflict rule (5) that an expired
    /// licence never blocks a draft. FAIL CLOSED: a refusal, an exception, or any non-allowed answer is <c>draft_license_read_only</c>. A <c>null</c> seam means the licence enforcement is not registered yet (D-569:
    /// licensing is not activated, so no licence state exists to enforce); registering the adapter over the licence gate is Cloud's wiring step (the licence state types may not be referenced from this
    /// folder: the wiring scan of LicenceStateTests keeps the licence code inert), after which this check is live. Existing drafts are retained in every state and are never consulted here.
    /// </summary>
    public static OfflineDraftVerdict? DraftWriteLicenceGate(IDraftWriteLicence? licence)
    {
        if (licence is null) return null;
        bool allowed;
        try { allowed = licence.IsDraftWriteAllowed(); }
        catch (Exception) { return OfflineDraftVerdict.Refuse(OfflineDraftCodes.LicenseReadOnly); }
        return allowed ? null : OfflineDraftVerdict.Refuse(OfflineDraftCodes.LicenseReadOnly);
    }

    /// <summary>
    /// Approval of a draft in a licence read-only state (PHASE-4.7 conflict rule 5, SRS 19.6) as a pure function. Approval itself is online and enforced there (D-577: approvals are blocked in read-only and at the Trial limit);
    /// this service has no approve path, so the function stays for the approve wiring that Cloud owns.
    /// </summary>
    public static OfflineDraftVerdict? ApprovalLicenseGate(bool licenseReadOnly) => licenseReadOnly ? OfflineDraftVerdict.Refuse(OfflineDraftCodes.LicenseReadOnly) : null;
}
