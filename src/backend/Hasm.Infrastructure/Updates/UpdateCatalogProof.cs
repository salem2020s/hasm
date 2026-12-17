using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C09: the READ-ONLY catalog privilege proof of ONE target, run by the NEW tool (<c>update-health --catalog &lt;system|company-id&gt;</c>) because the least-privilege catalog is the new build's. It reuses the existing reviewed readers
/// (<c>SystemRuntimePrivileges.FindAsync</c> / <c>CompanyRuntimePrivileges.FindViolationsAsync</c>: nothing beyond the catalog; <c>HasRequiredAccessAsync</c>: everything the catalog lists). No statement writes. Exit 0 passes, 1 = the privileges differ from the catalog,
/// 2 = the target could not be read. It never grants: a table added by the update stays without a grant until the no-LOGIN grant mode exists (<c>runtime_grants_after_migration</c>), so such an update fails here, closed.
/// </summary>
public static class UpdateCatalogProof
{
    public const string Flag = "--catalog", Command = "update-health";
    public const int Passed = 0, Differs = 1, Unreadable = 2;

    public static IReadOnlyList<string> ArgumentsFor(string tag) => [Command, Flag, tag];

    /// <summary>The tag of <c>update-health --catalog &lt;tag&gt;</c> (exactly <c>system</c> or a non-empty company id), or null when the arguments are anything else.</summary>
    public static string? ParseTag(string[] args)
    {
        if (args.Length != 3 || args[0] != Command || args[1] != Flag) return null;
        if (args[2] == UpdateDbTarget.SystemTag) return args[2];
        return Guid.TryParse(args[2], out var id) && id != Guid.Empty ? args[2] : null;
    }

    /// <summary>The decision over the two readings of the catalog (pure; the readers are seams for the tests).</summary>
    public static async Task<int> DecideAsync(Func<Task<IReadOnlyList<string>>> violations, Func<Task<bool>> hasRequiredAccess)
    {
        try
        {
            if ((await violations()).Count > 0) return Differs;
            return await hasRequiredAccess() ? Passed : Differs;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or UpdateApplyException) { return Unreadable; }
    }

    public static async Task<int> RunAsync(string tag, HasmDatabaseOptions options, CompanyRegistry registry, CancellationToken ct)
    {
        try
        {
            if (tag == UpdateDbTarget.SystemTag)
            {
                var role = options.Username ?? throw new InvalidOperationException("no runtime account");
                await using var conn = new NpgsqlConnection(options.BuildSystemConnectionString(admin: true));
                await conn.OpenAsync(ct);
                return await DecideAsync(async () => (await SystemRuntimePrivileges.FindAsync(conn, role, ct)).Violations, () => SystemRuntimePrivileges.HasRequiredAccessAsync(conn, role, ct));
            }
            var company = await registry.GetAsync(Guid.Parse(tag), ct);
            if (company is null) return Unreadable;
            var companyRole = CompanyRuntimeRole.NameFor(company.PhysicalDatabaseName);
            await using var db = new NpgsqlConnection(options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
            await db.OpenAsync(ct);
            return await DecideAsync(() => CompanyRuntimePrivileges.FindViolationsAsync(db, companyRole, ct), () => CompanyRuntimePrivileges.HasRequiredAccessAsync(db, companyRole, ct));
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { return Unreadable; }
    }
}
