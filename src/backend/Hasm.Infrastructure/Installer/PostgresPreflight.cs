using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Installer;

public enum PreflightStatus { Pass = 0, Warn = 1, Fail = 2, Skipped = 3 }

/// <summary>One result line. <see cref="Code"/> is a stable identifier; messages are looked up per language and never contain a host, database name, account name or secret.</summary>
public sealed record PreflightCheck(string Id, PreflightStatus Status, string Code);

public enum SystemDatabaseState { Unknown = 0, Absent, EmptyDatabase, HasJournal, NonEmptyWithoutJournal }

/// <summary>What the read-only probe observed about one account. Null members mean "could not be read" and fail closed.</summary>
public sealed record AccountFacts(bool? IsSuperuser, bool? CanCreateDb, bool? CanCreateRole, bool? Replication, bool? BypassRls);

public sealed record JournalEntry(int Version, string Checksum);

/// <summary>Everything the pure evaluation needs. Produced by <see cref="PostgresPreflight.ProbeAsync"/>, or built by hand in tests.</summary>
public sealed record PreflightFacts
{
    public IReadOnlyList<string> ConfigurationProblems { get; init; } = [];
    public bool Reachable { get; init; }
    public int? ServerVersionNum { get; init; }
    public bool? ConnectionEncrypted { get; init; }
    public AccountFacts? Admin { get; init; }
    /// <summary>Facts of the separate role-admin account; only meaningful when <see cref="RoleAdminConfigured"/>.</summary>
    public AccountFacts? RoleAdmin { get; init; }
    public bool RoleAdminConfigured { get; init; }
    public SystemDatabaseState SystemDatabase { get; init; }
    public IReadOnlyList<JournalEntry> Journal { get; init; } = [];
}

/// <summary>
/// Phase 4.5 slice E3 (docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md): READ-ONLY preflight of an existing PostgreSQL server for HASM. It checks configuration, reachability, server version,
/// transport encryption, the privileges of the administrative account(s) and that the system database is absent/empty or carries a prefix of the shipped system migration set.
/// It creates and changes nothing; every connection is read-only. Unknown facts fail closed. Output never contains credentials, host or database names.
/// </summary>
public static class PostgresPreflight
{
    /// <summary>Documented minimum (docs/DEVELOPMENT.md: "PostgreSQL 14+").</summary>
    public const int MinimumMajorVersion = 14;

    private static readonly string[] AfterConfiguration = ["reachability", "server_version", "tls", "admin_privileges", "role_admin_privileges", "system_database"];

    public static IReadOnlyList<PreflightCheck> Evaluate(PreflightFacts f, IReadOnlyList<MigrationScript> shipped)
    {
        var r = new List<PreflightCheck>();
        void Add(string id, PreflightStatus s, string code) => r.Add(new PreflightCheck(id, s, code));
        void SkipFrom(string id) { foreach (var x in AfterConfiguration.SkipWhile(x => x != id)) Add(x, PreflightStatus.Skipped, "not_checked"); }

        if (f.ConfigurationProblems.Count > 0)
        {
            Add("configuration", PreflightStatus.Fail, "configuration_invalid");
            SkipFrom("reachability");
            return r;
        }
        Add("configuration", PreflightStatus.Pass, "configuration_valid");

        if (!f.Reachable)
        {
            Add("reachability", PreflightStatus.Fail, "unreachable");
            SkipFrom("server_version");
            return r;
        }
        Add("reachability", PreflightStatus.Pass, "reachable");

        if (f.ServerVersionNum is not int v) Add("server_version", PreflightStatus.Fail, "version_unknown");
        else if (v / 10000 >= MinimumMajorVersion) Add("server_version", PreflightStatus.Pass, "version_ok");
        else Add("server_version", PreflightStatus.Fail, "version_too_old");

        if (f.ConnectionEncrypted == true) Add("tls", PreflightStatus.Pass, "tls_encrypted");
        else if (f.ConnectionEncrypted == false) Add("tls", PreflightStatus.Fail, "tls_not_encrypted");
        else Add("tls", PreflightStatus.Fail, "tls_unknown");

        var (adminStatus, adminCode) = EvaluateAdmin(f.Admin);
        Add("admin_privileges", adminStatus, adminCode);

        if (!f.RoleAdminConfigured)
        {
            // The documented fallback: the admin account then needs CREATEROLE, which conflicts with the Q3 account profile. Reported, never silently accepted.
            Add("role_admin_privileges", PreflightStatus.Warn, "role_admin_not_configured");
        }
        else
        {
            var a = f.RoleAdmin;
            if (a is null || a.IsSuperuser is null || a.CanCreateRole is null) Add("role_admin_privileges", PreflightStatus.Fail, "privileges_unknown");
            else if (a.IsSuperuser == true) Add("role_admin_privileges", PreflightStatus.Fail, "role_admin_superuser");
            else if (a.CanCreateRole != true) Add("role_admin_privileges", PreflightStatus.Fail, "role_admin_lacks_createrole");
            else Add("role_admin_privileges", PreflightStatus.Pass, "role_admin_ok");
        }

        var (dbStatus, dbCode) = EvaluateDatabase(f, shipped);
        Add("system_database", dbStatus, dbCode);
        return r;
    }

    /// <summary>True only when there is at least one check and none failed. A skipped check cannot occur without a failure before it.</summary>
    public static bool Passed(IReadOnlyCollection<PreflightCheck> checks) => checks.Count > 0 && checks.All(c => c.Status is PreflightStatus.Pass or PreflightStatus.Warn);

    private static (PreflightStatus, string) EvaluateAdmin(AccountFacts? a)
    {
        if (a is null || a.IsSuperuser is null || a.CanCreateDb is null || a.CanCreateRole is null || a.Replication is null || a.BypassRls is null)
            return (PreflightStatus.Fail, "privileges_unknown");
        if (a.IsSuperuser == true) return (PreflightStatus.Fail, "admin_superuser");               // MigrationAccountPolicy (owner decision Q3)
        if (a.CanCreateDb != true) return (PreflightStatus.Fail, "admin_lacks_createdb");
        if (a.Replication == true) return (PreflightStatus.Fail, "admin_replication");
        if (a.BypassRls == true) return (PreflightStatus.Fail, "admin_bypassrls");
        if (a.CanCreateRole == true) return (PreflightStatus.Warn, "admin_has_createrole");        // the Q3 profile is "no CREATEROLE"; tolerated only as the documented fallback
        return (PreflightStatus.Pass, "admin_ok");
    }

    private static (PreflightStatus, string) EvaluateDatabase(PreflightFacts f, IReadOnlyList<MigrationScript> shipped)
    {
        switch (f.SystemDatabase)
        {
            case SystemDatabaseState.Absent: return (PreflightStatus.Pass, "database_absent");
            case SystemDatabaseState.EmptyDatabase: return (PreflightStatus.Pass, "database_empty");
            case SystemDatabaseState.HasJournal: break;
            case SystemDatabaseState.NonEmptyWithoutJournal: return (PreflightStatus.Fail, "database_foreign_content");
            default: return (PreflightStatus.Fail, "database_unreadable");
        }
        var applied = f.Journal.OrderBy(j => j.Version).ToList();
        if (applied.Count == 0) return (PreflightStatus.Fail, "database_journal_empty_but_present");   // a journal without rows is not a recognised state
        if (applied.Select(j => j.Version).Distinct().Count() != applied.Count) return (PreflightStatus.Fail, "database_journal_invalid");
        if (applied.Count > shipped.Count) return (PreflightStatus.Fail, "database_newer_than_build");
        for (var i = 0; i < applied.Count; i++)
        {
            var script = shipped[i];
            if (applied[i].Version != script.Version) return (PreflightStatus.Fail, applied[i].Version > shipped.Count ? "database_newer_than_build" : "database_not_a_prefix");
            if (!string.Equals(applied[i].Checksum, script.Checksum, StringComparison.Ordinal)) return (PreflightStatus.Fail, "database_checksum_mismatch");
        }
        return (PreflightStatus.Pass, applied.Count == shipped.Count ? "database_up_to_date" : "database_upgrade_pending");
    }

    private static bool IsExpected(Exception ex) =>
        ex is NpgsqlException or System.IO.IOException or TimeoutException or InvalidOperationException or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException or InvalidCastException;

    /// <summary>
    /// Reads the facts with read-only sessions. Never throws for server or network problems (they become failed facts); never includes exception text in the result.
    /// </summary>
    public static async Task<PreflightFacts> ProbeAsync(HasmDatabaseOptions options, CancellationToken ct = default)
    {
        var problems = options.Validate(requireAdmin: true).ToList();
        var roleAdminConfigured = options.RoleAdminUsername is not null || options.RoleAdminPassword is not null;
        if (roleAdminConfigured && (options.RoleAdminUsername is null) != (options.RoleAdminPassword is null))
            problems.Add("RoleAdminUsername and RoleAdminPassword must be set together.");
        if (problems.Count > 0) return new PreflightFacts { ConfigurationProblems = problems };

        int? version = null; bool? encrypted = null; AccountFacts? admin = null, roleAdmin = null; var state = SystemDatabaseState.Unknown; var journal = new List<JournalEntry>();
        var opened = false;
        try
        {
            await using var conn = await OpenReadOnlyAsync(options.BuildMaintenanceConnectionString(), ct);
            opened = true;
            version = conn.PostgreSqlVersion is { Major: > 0 } pv ? pv.Major * 10000 + Math.Max(pv.Minor, 0) : null;
            encrypted = await ReadEncryptedAsync(conn, ct);
            admin = await ReadAccountAsync(conn, ct);
            state = await ReadStateAsync(options, conn, journal, ct);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            if (!opened) return new PreflightFacts { Reachable = false, RoleAdminConfigured = roleAdminConfigured };   // unreachable or login refused; deliberately not distinguished
        }
        if (roleAdminConfigured)
        {
            try
            {
                await using var rc = await OpenReadOnlyAsync(options.BuildRoleAdminConnectionString(), ct);
                roleAdmin = await ReadAccountAsync(rc, ct);
            }
            catch (Exception ex) when (IsExpected(ex)) { roleAdmin = null; }
        }
        return new PreflightFacts
        {
            Reachable = true, ServerVersionNum = version, ConnectionEncrypted = encrypted, Admin = admin, RoleAdmin = roleAdmin, RoleAdminConfigured = roleAdminConfigured,
            SystemDatabase = state, Journal = journal,
        };
    }

    private static async Task<NpgsqlConnection> OpenReadOnlyAsync(string connectionString, CancellationToken ct)
    {
        var b = new NpgsqlConnectionStringBuilder(connectionString) { Options = "-c default_transaction_read_only=on", Timeout = 8, CommandTimeout = 15, Pooling = false };
        var conn = new NpgsqlConnection(b.ConnectionString);
        try { await conn.OpenAsync(ct); return conn; }
        catch { await conn.DisposeAsync(); throw; }
    }

    private static async Task<bool?> ReadEncryptedAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT ssl FROM pg_catalog.pg_stat_ssl WHERE pid = pg_catalog.pg_backend_pid()", conn);
        return await cmd.ExecuteScalarAsync(ct) is bool b ? b : null;
    }

    private static async Task<AccountFacts?> ReadAccountAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls FROM pg_catalog.pg_roles WHERE rolname = current_user", conn);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        if (!await rd.ReadAsync(ct)) return null;
        return new AccountFacts(rd.GetBoolean(0), rd.GetBoolean(1), rd.GetBoolean(2), rd.GetBoolean(3), rd.GetBoolean(4));
    }

    private static async Task<SystemDatabaseState> ReadStateAsync(HasmDatabaseOptions options, NpgsqlConnection maintenance, List<JournalEntry> journal, CancellationToken ct)
    {
        await using (var exists = new NpgsqlCommand("SELECT 1 FROM pg_catalog.pg_database WHERE datname = @n", maintenance))
        {
            exists.Parameters.AddWithValue("n", options.SystemDatabaseName!);
            if (await exists.ExecuteScalarAsync(ct) is null) return SystemDatabaseState.Absent;
        }
        try
        {
            await using var conn = await OpenReadOnlyAsync(options.BuildSystemConnectionString(admin: true), ct);
            await using (var has = new NpgsqlCommand($"SELECT pg_catalog.to_regclass('public.{SystemSchema.MigrationJournalTable}') IS NOT NULL", conn))
            {
                if ((bool)(await has.ExecuteScalarAsync(ct))!)
                {
                    await using var q = new NpgsqlCommand($"SELECT version, checksum FROM public.{SystemSchema.MigrationJournalTable}", conn);
                    await using var rd = await q.ExecuteReaderAsync(ct);
                    while (await rd.ReadAsync(ct)) journal.Add(new JournalEntry(rd.GetInt32(0), rd.GetString(1)));
                    return SystemDatabaseState.HasJournal;
                }
            }
            await using var objs = new NpgsqlCommand(
                "SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\\_toast%' AND n.nspname NOT LIKE 'pg\\_temp%' AND c.relkind IN ('r','p','v','m','S','f')", conn);
            return (long)(await objs.ExecuteScalarAsync(ct))! == 0 ? SystemDatabaseState.EmptyDatabase : SystemDatabaseState.NonEmptyWithoutJournal;
        }
        catch (Exception ex) when (IsExpected(ex)) { journal.Clear(); return SystemDatabaseState.Unknown; }
    }
}

/// <summary>Bilingual (English/Arabic) text for the preflight codes. Unknown codes fall back to the code itself, never to server text.</summary>
public static class PreflightMessages
{
    private static readonly Dictionary<string, (string En, string Ar)> Text = new()
    {
        ["configuration_valid"] = ("Database settings are complete and valid.", "إعدادات قاعدة البيانات مكتملة وصحيحة."),
        ["configuration_invalid"] = ("Database settings are missing or invalid (check the Hasm__Database__* variables; TLS must be VerifyCA or VerifyFull).", "إعدادات قاعدة البيانات ناقصة أو غير صحيحة (راجع متغيرات Hasm__Database__*؛ يجب أن يكون TLS بوضع VerifyCA أو VerifyFull)."),
        ["not_checked"] = ("Not checked because an earlier check failed.", "لم يتم الفحص لأن فحصا سابقا فشل."),
        ["reachable"] = ("The PostgreSQL server accepted the administrative login.", "خادم PostgreSQL قبل تسجيل دخول المسؤول."),
        ["unreachable"] = ("The PostgreSQL server could not be reached or refused the login (host, port, certificate or credentials).", "تعذر الوصول إلى خادم PostgreSQL أو رفض تسجيل الدخول (العنوان أو المنفذ أو الشهادة أو بيانات الدخول)."),
        ["version_ok"] = ("The server version is supported.", "إصدار الخادم مدعوم."),
        ["version_too_old"] = ("The server version is older than the supported minimum (PostgreSQL 14).", "إصدار الخادم أقدم من الحد الأدنى المدعوم (PostgreSQL 14)."),
        ["version_unknown"] = ("The server version could not be determined.", "تعذر تحديد إصدار الخادم."),
        ["tls_encrypted"] = ("The connection is encrypted.", "الاتصال مشفر."),
        ["tls_not_encrypted"] = ("The connection is not encrypted.", "الاتصال غير مشفر."),
        ["tls_unknown"] = ("The connection encryption state could not be determined.", "تعذر تحديد حالة تشفير الاتصال."),
        ["admin_ok"] = ("The administrative account has the required privileges (CREATEDB; no SUPERUSER, REPLICATION or BYPASSRLS).", "حساب المسؤول يملك الصلاحيات المطلوبة (CREATEDB بدون SUPERUSER أو REPLICATION أو BYPASSRLS)."),
        ["admin_has_createrole"] = ("The administrative account also holds CREATEROLE; configure a separate role-admin account (RoleAdminUsername) to meet the approved account profile.", "حساب المسؤول يملك أيضا CREATEROLE؛ اضبط حساب إدارة أدوار منفصلا (RoleAdminUsername) ليتوافق مع الملف المعتمد."),
        ["admin_superuser"] = ("The administrative account is a PostgreSQL superuser; a dedicated non-superuser account is required.", "حساب المسؤول مستخدم متميز (superuser)؛ يلزم حساب مخصص بدون هذه الصلاحية."),
        ["admin_lacks_createdb"] = ("The administrative account lacks CREATEDB.", "حساب المسؤول لا يملك صلاحية CREATEDB."),
        ["admin_replication"] = ("The administrative account holds REPLICATION, which is not allowed.", "حساب المسؤول يملك REPLICATION وهو غير مسموح."),
        ["admin_bypassrls"] = ("The administrative account holds BYPASSRLS, which is not allowed.", "حساب المسؤول يملك BYPASSRLS وهو غير مسموح."),
        ["privileges_unknown"] = ("The account privileges could not be read.", "تعذرت قراءة صلاحيات الحساب."),
        ["role_admin_not_configured"] = ("No separate role-admin account is configured; the administrative account would need CREATEROLE to create company runtime roles.", "لم يُضبط حساب إدارة أدوار منفصل؛ سيحتاج حساب المسؤول إلى CREATEROLE لإنشاء أدوار تشغيل الشركات."),
        ["role_admin_ok"] = ("The role-admin account can create roles and is not a superuser.", "حساب إدارة الأدوار يستطيع إنشاء الأدوار وليس مستخدما متميزا."),
        ["role_admin_superuser"] = ("The role-admin account is a superuser, which is not allowed.", "حساب إدارة الأدوار مستخدم متميز وهو غير مسموح."),
        ["role_admin_lacks_createrole"] = ("The role-admin account lacks CREATEROLE.", "حساب إدارة الأدوار لا يملك CREATEROLE."),
        ["database_absent"] = ("The system database does not exist yet; initialization will create it.", "قاعدة بيانات النظام غير موجودة بعد؛ ستنشئها التهيئة."),
        ["database_empty"] = ("The system database exists and is empty.", "قاعدة بيانات النظام موجودة وفارغة."),
        ["database_up_to_date"] = ("The system database carries exactly the shipped migration set.", "قاعدة بيانات النظام تحمل مجموعة الترحيلات المرفقة بالضبط."),
        ["database_upgrade_pending"] = ("The system database carries an earlier part of the shipped migration set; the remaining migrations are pending.", "قاعدة بيانات النظام تحمل جزءا سابقا من الترحيلات المرفقة؛ الترحيلات المتبقية بانتظار التطبيق."),
        ["database_foreign_content"] = ("The system database is not empty and is not a HASM database.", "قاعدة بيانات النظام ليست فارغة وليست قاعدة HASM."),
        ["database_journal_empty_but_present"] = ("The system database has an empty migration journal.", "قاعدة بيانات النظام تحوي سجل ترحيلات فارغا."),
        ["database_journal_invalid"] = ("The migration journal is inconsistent.", "سجل الترحيلات غير متسق."),
        ["database_newer_than_build"] = ("The system database is newer than this build.", "قاعدة بيانات النظام أحدث من هذا الإصدار."),
        ["database_not_a_prefix"] = ("The applied migrations are not a prefix of the shipped set.", "الترحيلات المطبقة ليست جزءا أوليا من المجموعة المرفقة."),
        ["database_checksum_mismatch"] = ("An applied migration differs from the shipped one (checksum mismatch).", "ترحيل مطبق يختلف عن المرفق (عدم تطابق البصمة)."),
        ["database_unreadable"] = ("The system database could not be read with the administrative account.", "تعذرت قراءة قاعدة بيانات النظام بحساب المسؤول."),
    };

    public static string For(string code, bool arabic) => Text.TryGetValue(code, out var t) ? (arabic ? t.Ar : t.En) : code;
    public static IEnumerable<string> Codes => Text.Keys;
    public static string StatusLabel(PreflightStatus s, bool arabic) => s switch
    {
        PreflightStatus.Pass => arabic ? "نجح" : "PASS",
        PreflightStatus.Warn => arabic ? "تحذير" : "WARN",
        PreflightStatus.Fail => arabic ? "فشل" : "FAIL",
        _ => arabic ? "تخطي" : "SKIP",
    };
}
