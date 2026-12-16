using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using CU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Currency;

namespace Hasm.Infrastructure.DataMigration.Reader;

/// <summary>
/// CX-6 (D-643): the production source of the migration analysis context, derived ONLY from existing production state: the company's base currency and enabled currencies with their minor units (company
/// currency tables, read-only) and the multi-currency entitlement (<see cref="IEntitlementPolicy.MaxEnabledCurrencies"/> above one, the same gate that refuses enabling a second currency). The duty profile is the
/// approved default <see cref="MigrationDutyProfile.FourPerson"/> (D-578; no company setting exists yet). Fail closed: any missing fact returns null (the runner then answers <c>migration_context_not_available</c>).
/// Signature is identical to Local's port <c>IMigrationContextProvider.GetAsync(Guid, DateOnly, CancellationToken)</c> (<c>Reader/MigrationAnalysisRunner.cs</c>); it does not yet declare the interface because that file is
/// not on this branch: after intake add <c>: IMigrationContextProvider</c> (see docs/local-worker/CX6-PROVIDERS.md). Read-only; writes nothing.
/// </summary>
public sealed class CompanyMigrationContextReader(CompanyDatabaseResolver resolver, IEntitlementPolicy entitlements) : IMigrationContextProvider
{
    public async Task<MigrationContext?> GetAsync(Guid companyId, DateOnly cutover, CancellationToken ct = default)
    {
        var rows = new List<(string Code, bool IsBase, int? MinorUnits)>();
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand(
            $"SELECT cc.{CC.Code}, cc.{CC.IsBase}, cu.{CU.MinorUnits} FROM {CC.Table} cc JOIN {CU.Table} cu ON cu.{CU.Code} = cc.{CC.Code} WHERE cc.{CC.Enabled} ORDER BY cc.{CC.Code}", conn);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            rows.Add((r.GetString(0).Trim(), r.GetBoolean(1), r.IsDBNull(2) ? null : r.GetInt16(2)));
        return Build(rows, cutover, entitlements.MaxEnabledCurrencies > 1);
    }

    /// <summary>Pure assembly (unit-tested): exactly one enabled base currency, every enabled currency with defined non-negative minor units, otherwise null.</summary>
    public static MigrationContext? Build(IReadOnlyList<(string Code, bool IsBase, int? MinorUnits)> enabled, DateOnly cutover, bool multiCurrencyEntitled)
    {
        var bases = enabled.Where(e => e.IsBase).ToList();
        if (bases.Count != 1) return null;
        var units = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in enabled)
        {
            if (e.MinorUnits is not { } m || m < 0 || string.IsNullOrEmpty(e.Code) || !units.TryAdd(e.Code, m)) return null;
        }
        return new MigrationContext(bases[0].Code, units, cutover, multiCurrencyEntitled, MigrationDutyProfile.FourPerson);
    }
}
