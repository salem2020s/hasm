using Npgsql;

namespace Hasm.Licensing.Service.Core;

public sealed record LicenceRow(
    Guid Id, Guid CustomerId, string Product, string Model, string Deployment, string Status, int MaxActivations, int ActiveCount, string Edition, string Features,
    int MaxCompanies, string SeatMode, int Seats, string ClientActivation, int PermanentMajor, DateTime? UpdatesUntil, DateTime? SupportUntil, DateTime? PaidThrough,
    int? ExpiryGraceDays, int? VerifyIntervalDays, int? OfflineGraceDays, int? RenewalNoticeDays, int Version)
{
    internal const string Columns = "id, customer_id, product, model, deployment, status, max_activations, active_count, edition, features, max_companies, seat_mode, seats, client_activation, permanent_major, updates_until, support_until, paid_through, expiry_grace_days, verify_interval_days, offline_grace_days, renewal_notice_days, version";

    internal static LicenceRow Read(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt32(6), r.GetInt32(7), r.GetString(8), r.GetString(9),
        r.GetInt32(10), r.GetString(11), r.GetInt32(12), r.GetString(13), r.GetInt32(14), N<DateTime>(r, 15), N<DateTime>(r, 16), N<DateTime>(r, 17),
        N<int>(r, 18), N<int>(r, 19), N<int>(r, 20), N<int>(r, 21), r.GetInt32(22));

    private static T? N<T>(NpgsqlDataReader r, int i) where T : struct => r.IsDBNull(i) ? null : r.GetFieldValue<T>(i);

    internal static async Task<LicenceRow?> LoadAsync(NpgsqlConnection c, NpgsqlTransaction? t, Guid id, bool forUpdate)
    {
        await using var cmd = c.Cmd(t, $"SELECT {Columns} FROM licence WHERE id = $1" + (forUpdate ? " FOR UPDATE" : ""), id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? Read(r) : null;
    }
}

public sealed record ActivationRow(Guid Id, Guid LicenceId, Guid CodeId, string InstallationId, byte[] Thumbprint, byte[] Spki, string KeyProtection, string Deployment, string State, int SerialCounter)
{
    internal const string Columns = "id, licence_id, code_id, installation_id, key_thumbprint, public_key_spki, key_protection, deployment, state, serial_counter";
    internal static ActivationRow Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), (byte[])r[4], (byte[])r[5], r.GetString(6), r.GetString(7), r.GetString(8), r.GetInt32(9));

    internal static async Task<ActivationRow?> LoadAsync(NpgsqlConnection c, NpgsqlTransaction? t, Guid id, bool forUpdate)
    {
        await using var cmd = c.Cmd(t, $"SELECT {Columns} FROM activation WHERE id = $1" + (forUpdate ? " FOR UPDATE" : ""), id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? Read(r) : null;
    }
}

/// <summary>Commercial terms used to create a licence (a SNAPSHOT of a plan; the plan catalogue itself belongs to the admin slice L7).</summary>
public sealed record LicenceTerms(
    Guid CustomerId, string Product, string Model, string Deployment, int MaxActivations, string Edition, string Features, int MaxCompanies, string SeatMode, int Seats,
    string ClientActivation, int PermanentMajor, DateTime? UpdatesUntil, DateTime? SupportUntil, DateTime? PaidThrough,
    int? ExpiryGraceDays, int? VerifyIntervalDays, int? OfflineGraceDays, int? RenewalNoticeDays);

/// <summary>Fields an upgrade may change (null = unchanged). Issued entitlements never change; the refreshed entitlement carries the new rights.</summary>
public sealed record LicenceUpgrade(int? MaxActivations = null, int? MaxCompanies = null, int? Seats = null, string? Features = null, int? PermanentMajor = null, DateTime? UpdatesUntil = null, DateTime? SupportUntil = null, DateTime? PaidThrough = null);
