using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;
using Npgsql;
using C = Hasm.Infrastructure.SystemDatabase.SystemSchema.Company;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicy;
using MR = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicyRole;
using R = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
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
    public const int MinConfirmHexLength = 12;

    public static string HashHex(ApprovalRequestView view) => Convert.ToHexString(view.PayloadHash).ToLowerInvariant();

    /// <summary>True when <paramref name="supplied"/> (case-insensitive, trimmed) is the payload hash or a prefix of at least <see cref="MinConfirmHexLength"/> hex characters of it. Compared in constant time.</summary>
    public static bool ConfirmationMatches(string? supplied, ApprovalRequestView view)
    {
        var s = (supplied ?? "").Trim().ToLowerInvariant();
        var hash = HashHex(view);
        if (s.Length < MinConfirmHexLength || s.Length > hash.Length || !s.All(Uri.IsHexDigit)) return false;
        return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(s), System.Text.Encoding.ASCII.GetBytes(hash[..s.Length]));
    }

    public static async Task<IReadOnlyList<string>> DescribeAsync(string systemConnectionString, ApprovalRequestView view, CancellationToken ct = default)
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
        if (kind == "administrator-reactivation") lines.Add("Effect:            re-activates the identity administrator above (restores central privilege)");
        if (S("name") is { } roleName) lines.Add($"New role name:     {roleName}");
        if (G("role") is { } roleId && G("company") is { } roleCompany)
        {
            var (name, current) = await RoleAsync(conn, roleId, ct);
            lines.Add($"Role:              {name ?? "(role not found)"} [{roleId}]{(roleId == PresetRoles.CompanyAdministratorId ? " (Company Administrator preset: PRIVILEGED)" : "")}");
            if (kind == AccessChangeApprovals.KindRolePermissions && current is not null)
            {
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
            var (beforeKind, beforeRevision, beforeRoles) = await PolicyAsync(conn, G("company") ?? Guid.Empty, ct);
            lines.Add($"MFA policy BEFORE: {beforeKind} (revision {beforeRevision}{(beforeKind == "roles" ? ", covered roles: " + (beforeRoles.Count == 0 ? "(none)" : string.Join(", ", beforeRoles)) : "")}); the request starts from revision {S("fromRevision") ?? (root.TryGetProperty("fromRevision", out var fr) ? fr.ToString() : "?")}");
            lines.Add($"MFA policy AFTER:  {S("policy")} ({(root.TryGetProperty("roleCount", out var rc) ? rc.ToString() : "?")} covered role(s))");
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

    private static async Task<(string? Name, List<string>? Permissions)> RoleAsync(NpgsqlConnection conn, Guid roleId, CancellationToken ct)
    {
        string? name;
        await using (var cmd = new NpgsqlCommand($"SELECT {R.Name} FROM {R.Table} WHERE {R.Id} = @i", conn))
        {
            cmd.Parameters.AddWithValue("i", roleId);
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

    private static async Task<(string Kind, long Revision, List<string> Roles)> PolicyAsync(NpgsqlConnection conn, Guid companyId, CancellationToken ct)
    {
        var kind = "off"; long revision = 0;
        await using (var cmd = new NpgsqlCommand($"SELECT {M.Policy}, {M.Revision} FROM {M.Table} WHERE {M.CompanyId} = @c", conn))
        {
            cmd.Parameters.AddWithValue("c", companyId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { kind = (CompanyMfaPolicyKind)r.GetInt16(0) switch { CompanyMfaPolicyKind.RequiredForAll => "all", CompanyMfaPolicyKind.RequiredForRoles => "roles", _ => "off" }; revision = r.GetInt64(1); }
        }
        var roles = new List<string>();
        await using var q = new NpgsqlCommand($"SELECT r.{R.Name} FROM {MR.Table} m JOIN {R.Table} r ON r.{R.Id} = m.{MR.RoleId} WHERE m.{MR.CompanyId} = @c ORDER BY 1", conn);
        q.Parameters.AddWithValue("c", companyId);
        await using var rr = await q.ExecuteReaderAsync(ct);
        while (await rr.ReadAsync(ct)) roles.Add(rr.GetString(0));
        return (kind, revision, roles);
    }
}
