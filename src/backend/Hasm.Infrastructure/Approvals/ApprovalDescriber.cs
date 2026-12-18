using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;
using Npgsql;
using C = Hasm.Infrastructure.SystemDatabase.SystemSchema.Company;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicy;
using MR = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicyRole;
using CCA = Hasm.Infrastructure.SystemDatabase.SystemSchema.CostCenterAssignment;
using R = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using RA = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using RP = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// Audit 5.2 review H-1: what an approver SEES before approving. Renders a stored request in human terms (company, requester and executor logins, kind, role names, user logins, EVERY privileged permission, scope, MFA policy before and
/// after, payload hash, expiry), resolving every identifier server-side from the system database, and decides whether a confirmation typed by the approver is bound to the payload hash.
/// Read-only: it never changes state. A payload that does not parse is shown raw (fail visible) and the caller refuses to approve unless the row verified.
/// </summary>
public static class ApprovalDescriber
{
    /// <summary>The shortest accepted prefix of the payload hash (hex characters) that an approver must re-type to confirm.</summary>
    public const int MinConfirmHexLength = 16;

    public static string HashHex(ApprovalRequestView view) => Convert.ToHexString(view.PayloadHash).ToLowerInvariant();

    /// <summary>True when <paramref name="supplied"/> (case-insensitive, trimmed) is the payload hash or a prefix of at least <see cref="MinConfirmHexLength"/> (16) hex characters (64 bits; review L-1) of it. Compared in constant time.</summary>
    public static bool ConfirmationMatches(string? supplied, ApprovalRequestView view)
    {
        var s = (supplied ?? "").Trim().ToLowerInvariant();
        var hash = HashHex(view);
        if (s.Length < MinConfirmHexLength || s.Length > hash.Length || !s.All(Uri.IsHexDigit)) return false;
        return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(s), System.Text.Encoding.ASCII.GetBytes(hash[..s.Length]));
    }

    /// <summary>Review L-3: control characters and Unicode format characters (bidirectional overrides and isolates, zero-width and joiner marks, BOM, separators) can reorder or hide text on a terminal. They are refused in the names a request carries and shown escaped as \uXXXX.</summary>
    public static bool HasHiddenFormatting(string text) => text.Any(IsHidden);

    private static bool IsHidden(char c) =>
        char.IsControl(c) || c is >= '\u200B' and <= '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2060' and <= '\u2064' or >= '\u2066' and <= '\u2069' or '\uFEFF' or '\u2028' or '\u2029' or '\u061C'
        || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    /// <summary>The text with every hidden or control character replaced by its \uXXXX escape (line breaks of the view itself are added by the caller, after escaping).</summary>
    public static string Escape(string text) => string.Concat(text.Select(c => IsHidden(c) ? $"\\u{(int)c:X4}" : c.ToString()));

    public static async Task<IReadOnlyList<string>> DescribeAsync(string systemConnectionString, ApprovalRequestView view, CancellationToken ct = default) =>
        [.. (await DescribeRawAsync(systemConnectionString, view, ct)).Select(Escape)];

    private static async Task<IReadOnlyList<string>> DescribeRawAsync(string systemConnectionString, ApprovalRequestView view, CancellationToken ct)
    {
        var lines = new List<string>
        {
            $"Request id:        {view.Id}",
            $"Operation:         {ApprovalOperationPolicy.For(view.Operation).Code} (status {view.Status}{(view.IntegrityOk ? "" : ", INTEGRITY CHECK FAILED: do not act on this row")})",
        };
        await using var conn = new NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        lines.Add($"Requested by:      {await LoginAsync(conn, view.RequestedBy, ct)} at {view.RequestedAtUtc:u}");
        lines.Add($"Expires:           {view.ExpiresAtUtc:u} (not before {view.NotBeforeUtc:u})");
        if (view.TargetRef is { } target) lines.Add($"Target reference:  {target}");
        JsonElement root;
        try { using var doc = JsonDocument.Parse(view.Payload); root = doc.RootElement.Clone(); }
        catch (JsonException) { lines.Add($"Payload (unparsed): {view.Payload}"); lines.Add($"Payload SHA-256:   {HashHex(view)}"); return lines; }
        string? S(string n) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        Guid? G(string n) => Guid.TryParse(S(n), out var g) ? g : null;
        var kind = S("kind") ?? "(none)";
        lines.Add($"Change kind:       {kind}");
        if (G("company") is { } company) lines.Add($"Company:           {await CompanyAsync(conn, company, ct)}");
        if (G("executor") is { } executor) lines.Add($"Executor:          {await LoginAsync(conn, executor, ct)} (the only person who can perform this change through the API)");
        if (G("user") is { } user) lines.Add($"User (target):     {await LoginAsync(conn, user, ct)}");
        if (kind == "update-apply") lines.Add($"Effect:            applies the signed update package with SHA-256 {S("package")} for platform {S("platform")}: the runtime roles are blocked, the databases are copied and migrated, and the installation switches version (single use)");
        if (kind == "emergency-create") lines.Add($"Effect:            creates THE one emergency account with login {S("login")}: state Disabled, never an administrator, credentials generated and shown once to the operator for offline split custody (single use)");
        if (kind == "emergency-rotate") lines.Add("Effect:            replaces the emergency account's password and authenticator secret (the account stays Disabled; the new material is sealed offline, single use)");
        if (kind == "administrator-reactivation") lines.Add("Effect:            re-activates the identity administrator above (restores central privilege)");
        if (kind == AccessChangeApprovals.KindUserReactivation)
        {
            lines.Add("Effect:            re-activates the user above; every company listed below holds a PRIVILEGED effective grant that becomes effective again");
            if (root.TryGetProperty("companies", out var companyList) && companyList.ValueKind == JsonValueKind.Array)
                foreach (var e in companyList.EnumerateArray())
                    lines.Add("  - " + (Guid.TryParse(e.GetString(), out var cid) ? await CompanyAsync(conn, cid, ct) : "(unreadable company id)"));
            else lines.Add("  (the payload carries NO company list: refuse to approve a request whose companies cannot be read)");
        }
        if (kind == AccessChangeApprovals.KindMfaCoverageRemoval)
        {
            lines.Add("Effect:            revokes the role assignment below; the user is covered by the company MFA policy now and will NOT be covered afterwards (downgrade by role substitution)");
            if (G("assignment") is { } assignment) lines.Add($"Assignment:        {assignment}");
        }
        if (kind == AccessChangeApprovals.KindMfaCoverageMembershipRemoval)
            lines.Add("Effect:            revokes the membership of the user above and EVERY role assignment of the user in the company; the user is covered by the company MFA policy now and will NOT be covered afterwards (downgrade)");
        if (kind == AccessChangeApprovals.KindMfaCoverageOfflineRemoval)
            lines.Add("Effect:            the administrative tool revokes the preset role below from the user above; the user is covered by the company MFA policy now and will NOT be covered afterwards (offline downgrade)");
        if (kind == "role-grant-scoped")
            lines.Add($"Effect:            the administrative tool assigns the preset role below to the user above at ONE {S("scope") ?? "(unreadable scope)"} only: {S("scope-id") ?? "(unreadable id)"} (not company-wide; the approval cannot be used for another scope)");
        if (S("name") is { } roleName) lines.Add($"New role name:     {roleName}");
        if (G("role") is { } roleId && G("company") is { } roleCompany)
        {
            var (name, current) = await RoleAsync(conn, roleId, roleCompany, ct);
            lines.Add($"Role:              {name ?? "(role not found)"} [{roleId}]{(roleId == PresetRoles.CompanyAdministratorId ? " (Company Administrator preset: PRIVILEGED)" : "")}");
            if (kind == AccessChangeApprovals.KindRolePermissions && current is not null)
            {
                await foreach (var holderLine in HolderLinesAsync(conn, roleId, roleCompany, ct)) lines.Add(holderLine);   // review F-3: the CURRENT holders, disabled ones included, are what the widening reaches
                var currentPrivileged = AccessChangeApprovals.PrivilegedOf(current);
                lines.Add($"Role today holds {current.Count} permission(s), {currentPrivileged.Count} privileged.");
                if (root.TryGetProperty("privileged", out var proposed) && proposed.ValueKind == JsonValueKind.Array)
                    lines.Add($"Privileged permissions ADDED by this change: {string.Join(", ", proposed.EnumerateArray().Select(e => e.GetString() ?? "").Where(p => !currentPrivileged.Contains(p, StringComparer.Ordinal)).DefaultIfEmpty("(none)"))}");
            }
            else if (kind == AccessChangeApprovals.KindRoleAssignment && current is not null)
            {
                var privileged = AccessChangeApprovals.PrivilegedOf(current);
                lines.Add($"Role currently holds {current.Count} permission(s), {privileged.Count} privileged: {(privileged.Count == 0 ? "(none)" : string.Join(", ", privileged))}");
            }
        }
        if (S("scope") is { } scope) lines.Add($"Scope:             {scope}{(G("scopeId") is { } sid ? " " + sid : "")}");
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("privilegedCount", out var count))
        {
            lines.Add($"Privileged permissions in the bound set ({count}):");
            if (root.TryGetProperty("privileged", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var p in list.EnumerateArray()) lines.Add("  - " + p.GetString());
            else lines.Add("  (the payload carries NO list: refuse to approve a request whose privileged permissions cannot be read)");
        }
        if (kind == AccessChangeApprovals.KindMfaPolicyDowngrade)
        {
            var companyForPolicy = G("company") ?? Guid.Empty;
            var (beforeKind, beforeRevision, beforeRoles) = await PolicyAsync(conn, companyForPolicy, ct);
            lines.Add($"MFA policy BEFORE: {beforeKind} (revision {beforeRevision}); the request starts from revision {(root.TryGetProperty("fromRevision", out var fr) ? fr.ToString() : "?")}");
            foreach (var r in beforeRoles) lines.Add($"  covered before: {r.Name} [{r.Id}]");
            var afterIds = new List<Guid>();
            if (root.TryGetProperty("roleIds", out var ids) && ids.ValueKind == JsonValueKind.Array)
                foreach (var e in ids.EnumerateArray()) if (Guid.TryParse(e.GetString(), out var g)) afterIds.Add(g);
            lines.Add($"MFA policy AFTER:  {S("policy")} ({afterIds.Count} covered role(s))");
            foreach (var id in afterIds)
                lines.Add($"  covered after:  {(await RoleNameAsync(conn, id, companyForPolicy, ct)) ?? "(UNKNOWN role id: no such role in this company)"} [{id}]");
            foreach (var r in beforeRoles.Where(r => !afterIds.Contains(r.Id)))
                lines.Add($"  LOSES coverage: {r.Name} [{r.Id}]");
            if (S("policy") == "off" || S("policy") == "roles" && afterIds.Count == 0) lines.Add("  (after this change nobody is covered by the company MFA policy; privileged roles still require MFA)");
        }
        lines.Add($"Payload SHA-256:   {HashHex(view)}");
        return lines;
    }

    private static async Task<string> LoginAsync(NpgsqlConnection conn, Guid id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {U.Login}, {U.IsIdentityAdministrator} FROM {U.Table} WHERE {U.Id} = @i", conn);
        cmd.Parameters.AddWithValue("i", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? $"{r.GetString(0)}{(r.GetBoolean(1) ? " (identity administrator)" : "")} [{id}]" : $"(unknown user) [{id}]";
    }

    private static async Task<string> CompanyAsync(NpgsqlConnection conn, Guid id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {C.DisplayNameEn}, {C.DisplayNameAr} FROM {C.Table} WHERE {C.Id} = @i", conn);
        cmd.Parameters.AddWithValue("i", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return $"(unknown company) [{id}]";
        var names = new[] { r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1) }.Where(n => !string.IsNullOrWhiteSpace(n));
        return $"{string.Join(" / ", names.DefaultIfEmpty("(unnamed)"))} [{id}]";
    }

    private static async Task<string?> RoleNameAsync(NpgsqlConnection conn, Guid roleId, Guid companyId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT {R.Name} FROM {R.Table} WHERE {R.Id} = @i AND ({R.CompanyId} IS NULL OR {R.CompanyId} = @c)", conn);
        cmd.Parameters.AddWithValue("i", roleId); cmd.Parameters.AddWithValue("c", companyId);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private static async IAsyncEnumerable<string> HolderLinesAsync(NpgsqlConnection conn, Guid roleId, Guid companyId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var holders = new List<string>();
        await using (var cmd = new NpgsqlCommand(
            $"SELECT u.{U.Login}, u.{U.State} FROM {RA.Table} a JOIN {U.Table} u ON u.{U.Id} = a.{RA.UserId} WHERE a.{RA.CompanyId} = @c AND a.{RA.RoleId} = @r AND a.{RA.RevokedAtUtc} IS NULL ORDER BY u.{U.Login}", conn))
        {
            cmd.Parameters.AddWithValue("c", companyId); cmd.Parameters.AddWithValue("r", roleId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) holders.Add($"  holder: {r.GetString(0)} ({(r.GetInt16(1) == 0 ? "active" : "NOT ACTIVE: would be widened when re-activated")})");
        }
        await using (var cmd = new NpgsqlCommand(
            $"SELECT u.{U.Login}, u.{U.State} FROM {CCA.Table} a JOIN {U.Table} u ON u.{U.Id} = a.{CCA.UserId} WHERE a.{CCA.CompanyId} = @c AND a.{CCA.RoleId} = @r AND a.{CCA.RevokedAtUtc} IS NULL ORDER BY u.{U.Login}", conn))
        {
            cmd.Parameters.AddWithValue("c", companyId); cmd.Parameters.AddWithValue("r", roleId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) holders.Add($"  holder (cost-center assignment): {r.GetString(0)} ({(r.GetInt16(1) == 0 ? "active" : "NOT ACTIVE: would be widened when re-activated")})");
        }
        yield return $"Current holders of the role ({holders.Count}; company-table and cost-center assignments):";
        foreach (var h in holders) yield return h;
    }

    private static async Task<(string? Name, List<string>? Permissions)> RoleAsync(NpgsqlConnection conn, Guid roleId, Guid companyId, CancellationToken ct)
    {
        string? name;
        await using (var cmd = new NpgsqlCommand($"SELECT {R.Name} FROM {R.Table} WHERE {R.Id} = @i AND ({R.CompanyId} IS NULL OR {R.CompanyId} = @c)", conn))
        {
            cmd.Parameters.AddWithValue("i", roleId); cmd.Parameters.AddWithValue("c", companyId);
            name = await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (name is null) return (null, null);
        var perms = new List<string>();
        await using var p = new NpgsqlCommand($"SELECT {RP.Permission} FROM {RP.Table} WHERE {RP.RoleId} = @i ORDER BY 1", conn);
        p.Parameters.AddWithValue("i", roleId);
        await using var r = await p.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) perms.Add(r.GetString(0));
        return (name, perms);
    }

    private static async Task<(string Kind, long Revision, List<(Guid Id, string Name)> Roles)> PolicyAsync(NpgsqlConnection conn, Guid companyId, CancellationToken ct)
    {
        var kind = "off"; long revision = 0;
        await using (var cmd = new NpgsqlCommand($"SELECT {M.Policy}, {M.Revision} FROM {M.Table} WHERE {M.CompanyId} = @c", conn))
        {
            cmd.Parameters.AddWithValue("c", companyId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { kind = (CompanyMfaPolicyKind)r.GetInt16(0) switch { CompanyMfaPolicyKind.RequiredForAll => "all", CompanyMfaPolicyKind.RequiredForRoles => "roles", _ => "off" }; revision = r.GetInt64(1); }
        }
        var roles = new List<(Guid, string)>();
        await using var q = new NpgsqlCommand($"SELECT r.{R.Id}, r.{R.Name} FROM {MR.Table} m JOIN {R.Table} r ON r.{R.Id} = m.{MR.RoleId} WHERE m.{MR.CompanyId} = @c ORDER BY 1", conn);
        q.Parameters.AddWithValue("c", companyId);
        await using var rr = await q.ExecuteReaderAsync(ct);
        while (await rr.ReadAsync(ct)) roles.Add((rr.GetGuid(0), rr.GetString(1)));
        return (kind, revision, roles);
    }
}
