using Hasm.Infrastructure.Access;
using Npgsql;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using R = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNoticeRead;
using E = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Infrastructure.Security;

/// <summary>
/// The localized text of a security notice code (Phase 4.1 S5, D-102: the table holds a numeric code only, the text is rendered from the code in the client's language).
/// ASSUMPTION FOR OWNER CONFIRMATION: the numbering below follows the order of the events listed in system migration 0047 (recovery request, approval, execution, enrolment-code use, lockout, emergency activation, DR use);
/// it is not written by anything yet (no writer exists), so it can still be corrected before the first writer ships; after that a number is never renumbered. The texts are generic by design: they never name another user,
/// a contact detail, a code or a secret; the audit event id is the pointer to the details (which only the audit surface may show).
/// </summary>
public static class SecurityNoticeCatalog
{
    public const short RecoveryRequested = 1, RecoveryApproved = 2, RecoveryExecuted = 3, EnrolmentCodeUsed = 4, LockoutOccurred = 5, EmergencyActivated = 6, DisasterRecoveryUsed = 7;

    private static readonly IReadOnlyDictionary<short, (string Ar, string En)> Texts = new Dictionary<short, (string, string)>
    {
        [RecoveryRequested] = ("تم تقديم طلب استعادة المصادقة الثنائية.", "A two-factor recovery request was filed."),
        [RecoveryApproved] = ("تمت الموافقة على طلب استعادة المصادقة الثنائية.", "A two-factor recovery request was approved."),
        [RecoveryExecuted] = ("تم تنفيذ استعادة المصادقة الثنائية؛ يلزم تسجيل الدخول وإعادة التسجيل.", "A two-factor recovery was carried out; sign in and enrol again."),
        [EnrolmentCodeUsed] = ("تم استخدام رمز تسجيل المصادقة الثنائية.", "A two-factor enrolment code was used."),
        [LockoutOccurred] = ("تم قفل حساب بعد محاولات دخول فاشلة.", "An account was locked after failed sign-in attempts."),
        [EmergencyActivated] = ("تم تفعيل حساب الطوارئ.", "The emergency account was activated."),
        [DisasterRecoveryUsed] = ("تم استخدام رمز استعادة الكوارث.", "A disaster-recovery token was used."),
    };

    /// <summary>A code outside the catalog still shows (a notice is never hidden because the client is older than the writer) with a neutral text that points to the audit trail.</summary>
    public static (string Ar, string En) TextFor(short code) =>
        Texts.TryGetValue(code, out var t) ? t : ("حدث أمني جديد؛ راجع سجل التدقيق.", "A security event occurred; see the audit trail.");

    public static bool IsKnown(short code) => Texts.ContainsKey(code);
}

/// <summary>
/// One notice as served. <see cref="AuditEventId"/> is only filled for the administrator audience (the pointer to the details). <see cref="AboutYou"/> says whether the subject is the caller; the identity of any other subject is never served.
/// <see cref="IsRead"/>: the user-audience read mark, or the caller's OWN receipt for an administrator notice (receipts are per administrator).
/// </summary>
public sealed record SecurityNoticeView(Guid Id, DateTimeOffset CreatedAtUtc, short Code, string TextAr, string TextEn, bool ForAdministrators, bool AboutYou, bool IsRead, Guid? AuditEventId);

/// <summary>
/// The READ side of the in-app security notices (Phase 4.1 S5; system migration 0047). The audience is decided HERE from the database, never from a client claim: the caller sees (a) the notices addressed to the caller's own user id,
/// and (b) the administrator-audience notices only while the caller is an ACTIVE identity administrator who is not the emergency account (read from the user row on every call; a disabled, demoted or unknown caller gets nothing).
/// Notices carry no company: they are installation-level, so there is no company dimension to leak; a company role or company permission never widens the audience. Fail closed: an empty or unknown caller id yields Forbidden, a
/// database error is not turned into an empty list by this class. Read-only: marking a notice read needs INSERT on the read-receipt table and UPDATE on the notice table, which the runtime role does not hold (the privilege change belongs to the
/// owner-authorized S5 write slice), so this class has no mark-read method.
/// <para>WIRING GATE (review of batch 8, M-1; D-575): the audience query reads is_identity_administrator and is_emergency from the RAW user row. Before this service is registered in any host the audience must come from a verified row (UserRow.LoadAsync + TrustedEmergency(identityKeys), fail closed: a row that does not verify is neither an administrator nor an emergency recipient), as every other user-row decision point does. UnreadCountAsync counts at most MaxPageSize (200) notices.</para>
/// </summary>
public sealed class SecurityNoticeService(Func<string> connectionStringFactory) : IAsyncDisposable
{
    public SecurityNoticeService(string connectionString) : this(() => connectionString) { }

    public const int MaxPageSize = 200;
    public const int DefaultPageSize = 50;

    private readonly Lazy<NpgsqlDataSource> dataSource = new(() => NpgsqlDataSource.Create(connectionStringFactory()));
    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    /// <summary>The caller's notices, newest first, bounded. <paramref name="unreadOnly"/> filters by the caller's own read state.</summary>
    public async Task<AccessResult<IReadOnlyList<SecurityNoticeView>>> ListAsync(Guid callerUserId, bool unreadOnly = false, int pageSize = DefaultPageSize, CancellationToken ct = default)
    {
        if (callerUserId == Guid.Empty) return AccessResult<IReadOnlyList<SecurityNoticeView>>.Fail(AccessStatus.Forbidden, "forbidden");
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);                       // bounded, never an error code (no new client-visible code)
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            // active caller only; the admin audience additionally needs the identity-administrator flag and not the emergency account
            $"SELECT n.{N.Id}, n.{N.CreatedAtUtc}, n.{N.Code}, n.{N.AudienceAdmins}, (n.{N.SubjectUserId} = u.{U.Id}), " +
            $"CASE WHEN n.{N.AudienceAdmins} THEN r.{R.NoticeId} IS NOT NULL ELSE n.{N.ReadAtUtc} IS NOT NULL END, " +
            $"CASE WHEN n.{N.AudienceAdmins} THEN n.{N.AuditEventId} ELSE NULL END " +
            $"FROM {U.Table} u JOIN {N.Table} n ON (n.{N.AudienceUserId} = u.{U.Id}) OR (n.{N.AudienceAdmins} AND u.{U.IsIdentityAdministrator} AND NOT u.{E.IsEmergency}) " +
            $"LEFT JOIN {R.Table} r ON r.{R.NoticeId} = n.{N.Id} AND r.{R.UserId} = u.{U.Id} " +
            $"WHERE u.{U.Id} = @u AND u.{U.State} = 0 " +
            $"AND (NOT @unread OR NOT (CASE WHEN n.{N.AudienceAdmins} THEN r.{R.NoticeId} IS NOT NULL ELSE n.{N.ReadAtUtc} IS NOT NULL END)) " +
            $"ORDER BY n.{N.CreatedAtUtc} DESC, n.{N.Id} LIMIT @lim", conn);
        cmd.Parameters.AddWithValue("u", callerUserId);
        cmd.Parameters.AddWithValue("unread", unreadOnly);
        cmd.Parameters.AddWithValue("lim", pageSize);
        var list = new List<SecurityNoticeView>();
        await using var r2 = await cmd.ExecuteReaderAsync(ct);
        while (await r2.ReadAsync(ct))
        {
            var code = r2.GetInt16(2);
            var (ar, en) = SecurityNoticeCatalog.TextFor(code);
            list.Add(new SecurityNoticeView(r2.GetGuid(0), r2.GetFieldValue<DateTimeOffset>(1), code, ar, en, r2.GetBoolean(3), !r2.IsDBNull(4) && r2.GetBoolean(4), r2.GetBoolean(5), r2.IsDBNull(6) ? null : r2.GetGuid(6)));
        }
        return AccessResult<IReadOnlyList<SecurityNoticeView>>.Ok(list);
    }

    /// <summary>The number of the caller's unread notices (same audience rules as the list).</summary>
    public async Task<AccessResult<int>> UnreadCountAsync(Guid callerUserId, CancellationToken ct = default)
    {
        var list = await ListAsync(callerUserId, true, MaxPageSize, ct);
        return list.IsOk ? AccessResult<int>.Ok(list.Value!.Count) : AccessResult<int>.Fail(list.Status, list.Code!);
    }
}
