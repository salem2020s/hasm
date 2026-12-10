using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Rule = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingRule;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersion;

namespace Hasm.Infrastructure.PurchaseAccounting;

/// <summary>
/// Phase 3.15 S4 (DORMANT: no caller passes it; the purchase receipt and return effects of S5 to S8 will). Asks the stock posting to book a purchase journal: a receipt credits the GRNI account of the effective purchase accounting
/// mapping version instead of the generic receipt counter account, an issue (purchase return) debits the return clearing account instead of the generic issue counter. Absent (null, the default of every call today) the posting is exactly what it was before.
/// <paramref name="ExpectedVersionId"/> optionally pins the mapping version the caller approved against (a different effective version is refused).
/// </summary>
internal sealed record PurchaseCounterRequest(Guid? ExpectedVersionId = null);

/// <summary>The mapping choice made at posting time: the counter account, the version it came from and the version number (audit).</summary>
internal sealed record PurchaseCounterChoice(Guid AccountId, Guid VersionId, int VersionNumber);

/// <summary>Stable refusal codes of the purchase journal builder (internal: no HTTP route exposes them in S4).</summary>
internal static class PurchaseCounterRefusals
{
    public const string MappingNotConfigured = "purchase_mapping_not_configured";
    public const string AccountInvalid = "purchase_mapping_account_invalid";          // L-4: the account no longer passes the S4a rule function
    public const string ReturnClearingNotConfigured = "purchase_return_clearing_not_configured";
    public const string VersionChanged = "purchase_mapping_version_changed";
    public const string VariantUnsupported = "purchase_posting_variant_unsupported";
}

internal static class PurchaseCounterGate
{
    /// <summary>Pure: the account a purchase posting of this kind books against, or the refusal code. Receipt: GRNI. Issue: return clearing (may be absent: refused). No other kind is supported.</summary>
    internal static (Guid? Account, string? Refusal) Choose(bool receipt, bool issue, Guid grni, Guid? returnClearing)
    {
        if (receipt) return (grni, null);
        if (issue) return returnClearing is { } rc ? (rc, null) : (null, PurchaseCounterRefusals.ReturnClearingNotConfigured);
        return (null, PurchaseCounterRefusals.VariantUnsupported);
    }

    /// <summary>
    /// Reads the effective (highest numbered) mapping version INSIDE the posting transaction, locks its account (<c>FOR SHARE</c>: a concurrent deactivation waits for this transaction) and judges it again with the S4a rule function (L-4).
    /// Refusals are thrown through <paramref name="refuse"/> (the stock posting's stable conflict); nothing is written. A version approved after this read is a later posting's concern (the posting records the version it used).
    /// </summary>
    internal static async Task<PurchaseCounterChoice> ResolveAsync(Npgsql.NpgsqlConnection connection, NpgsqlTransaction transaction, PurchaseCounterRequest request, bool receipt, bool issue, Func<string, Exception> refuse, CancellationToken ct)
    {
        Guid versionId, grni; int number; Guid? returnClearing;
        await using (var q = new NpgsqlCommand($"SELECT {V.Id}, {V.Version}, {V.GrniAccountId}, {V.ReturnClearingAccountId} FROM {V.Table} ORDER BY {V.Version} DESC LIMIT 1", connection, transaction))
        {
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw refuse(PurchaseCounterRefusals.MappingNotConfigured);
            versionId = r.GetGuid(0); number = r.GetInt32(1); grni = r.GetGuid(2); returnClearing = r.IsDBNull(3) ? null : r.GetGuid(3);
        }
        if (request.ExpectedVersionId is { } pinned && pinned != versionId) throw refuse(PurchaseCounterRefusals.VersionChanged);
        var (account, refusal) = Choose(receipt, issue, grni, returnClearing);
        if (refusal is not null) throw refuse(refusal);
        await using (var lk = new NpgsqlCommand($"SELECT {A.Id} FROM {A.Table} WHERE {A.Id} = @id FOR SHARE", connection, transaction))
        {
            lk.Parameters.AddWithValue("id", account!.Value);
            if (await lk.ExecuteScalarAsync(ct) is null) throw refuse(PurchaseCounterRefusals.AccountInvalid);
        }
        await using (var j = new NpgsqlCommand($"SELECT {Rule.FnAccount}(@id)", connection, transaction))
        {
            j.Parameters.AddWithValue("id", account.Value);
            if (await j.ExecuteScalarAsync(ct) is string) throw refuse(PurchaseCounterRefusals.AccountInvalid);
        }
        return new PurchaseCounterChoice(account.Value, versionId, number);
    }
}
