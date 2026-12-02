using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Installer;

public enum PreflightStatus { Pass = 0, Warn = 1, Fail = 2, Skipped = 3 }

/// <summary>One result line. <see cref="Code"/> is a stable identifier; messages are looked up per language and never contain a host, database name, account name or secret.</summary>
public sealed record PreflightCheck(string Id, PreflightStatus Status, string Code);

public enum SystemDatabaseState { Unknown = 0, Absent, EmptyDatabase, HasJournal, NonEmptyWithoutJournal }

/// <summary>What the read-only probe observed about one account. Null members mean "could not be read" and fail closed. <c>ElevatedRoleMember</c>: member (direct or inherited) of a superuser role or any predefined <c>pg_*</c> role.</summary>
public sealed record AccountFacts(bool? IsSuperuser, bool? CanCreateDb, bool? CanCreateRole, bool? Replication, bool? BypassRls, bool? ElevatedRoleMember);

public sealed record JournalEntry(int Version, string Checksum);

/// <summary>Everything the pure evaluation needs. Produced by <see cref="PostgresPreflight.ProbeAsync"/>, or built by hand in tests.</summary>
public sealed record PreflightFacts
{
    public IReadOnlyList<string> ConfigurationProblems { get; init; } = [];
    public bool Reachable { get; init; }
    public int? ServerVersionNum { get; init; }
    public bool? ConnectionEncrypted { get; init; }
    /// <summary>True only when the configured SslMode validates the server certificate (VerifyCA/VerifyFull). Default false: unverified transport never passes.</summary>
    public bool TransportVerified { get; init; }
    /// <summary>Whether the existing system database is owned by the administrative account (null: unknown, or the database is absent).</summary>
    public bool? SystemDatabaseOwnedByAdmin { get; init; }
    /// <summary>Whether PUBLIC holds privileges on the existing system database (init-system-db revokes them on creation).</summary>
    public bool? SystemDatabasePublicAccess { get; init; }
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

        if (f.ConnectionEncrypted == true && f.TransportVerified) Add("tls", PreflightStatus.Pass, "tls_encrypted");
        else if (f.ConnectionEncrypted == true) Add("tls", PreflightStatus.Fail, "tls_unverified");
        else if (f.ConnectionEncrypted == false) Add("tls", PreflightStatus.Fail, "tls_not_encrypted");
        else Add("tls", PreflightStatus.Fail, "tls_unknown");

        var (adminStatus, adminCode) = EvaluateAdmin(f.Admin);
        Add("admin_privileges", adminStatus, adminCode);

        if (!f.RoleAdminConfigured)
        {
            // Without a separate role-admin account, grant-company-runtime stops unless the database administrator pre-creates the company runtime roles.
            Add("role_admin_privileges", PreflightStatus.Warn, "role_admin_not_configured");
        }
        else
        {
            var a = f.RoleAdmin;
            // docs/MIGRATION-GUARD.md: the role-admin account "holds only CREATEROLE".
            if (a is null || a.IsSuperuser is null || a.CanCreateRole is null || a.CanCreateDb is null || a.Replication is null || a.BypassRls is null || a.ElevatedRoleMember is null) Add("role_admin_privileges", PreflightStatus.Fail, "privileges_unknown");
            else if (a.IsSuperuser == true) Add("role_admin_privileges", PreflightStatus.Fail, "role_admin_superuser");
            else if (a.ElevatedRoleMember == true || a.CanCreateDb == true || a.Replication == true || a.BypassRls == true) Add("role_admin_privileges", PreflightStatus.Fail, "role_admin_too_privileged");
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
        if (a is null || a.IsSuperuser is null || a.CanCreateDb is null || a.CanCreateRole is null || a.Replication is null || a.BypassRls is null || a.ElevatedRoleMember is null)
            return (PreflightStatus.Fail, "privileges_unknown");
        if (a.IsSuperuser == true) return (PreflightStatus.Fail, "admin_superuser");               // MigrationAccountPolicy (owner decision Q3)
        if (a.ElevatedRoleMember == true) return (PreflightStatus.Fail, "admin_elevated_role");   // member of pg_read_all_data, pg_write_all_data or any other predefined (or superuser) role
        if (a.CanCreateDb != true) return (PreflightStatus.Fail, "admin_lacks_createdb");
        if (a.CanCreateRole == true) return (PreflightStatus.Fail, "admin_has_createrole");        // Q3: no CREATEROLE on the administrative account (a separate role-admin account holds it)
        if (a.Replication == true) return (PreflightStatus.Fail, "admin_replication");
        if (a.BypassRls == true) return (PreflightStatus.Fail, "admin_bypassrls");
        return (PreflightStatus.Pass, "admin_ok");
    }

    private static (PreflightStatus, string) EvaluateDatabase(PreflightFacts f, IReadOnlyList<MigrationScript> shipped)
    {
        if (f.SystemDatabase == SystemDatabaseState.Absent) return (PreflightStatus.Pass, "database_absent");
        // An existing database must be owned by the administrative account (Q3; otherwise init-system-db cannot migrate it).
        if (f.SystemDatabaseOwnedByAdmin is null) return (PreflightStatus.Fail, "database_unreadable");
        if (f.SystemDatabaseOwnedByAdmin == false) return (PreflightStatus.Fail, "database_not_owned");
        var (status, code) = EvaluateExistingDatabase(f, shipped);
        if (status != PreflightStatus.Pass) return (status, code);
        if (f.SystemDatabasePublicAccess is null) return (PreflightStatus.Fail, "database_unreadable");
        return f.SystemDatabasePublicAccess == true ? (PreflightStatus.Warn, "database_public_access") : (status, code);
    }

    private static (PreflightStatus, string) EvaluateExistingDatabase(PreflightFacts f, IReadOnlyList<MigrationScript> shipped)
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

    /// <summary>Process exit code of the command: 0 ready, 3 (the tool's BadConfig) when the settings are incomplete or invalid, 1 for every other failure.</summary>
    public static int ExitCode(IReadOnlyList<PreflightCheck> checks) =>
        Passed(checks) ? 0 : checks.Any(c => c is { Id: "configuration", Status: PreflightStatus.Fail }) ? 3 : 1;

    // Anything except cancellation is a failed fact, never an escaping exception (L5): the result carries no exception text.
    private static bool IsExpected(Exception ex) => ex is not OperationCanceledException;

    /// <summary>
    /// Reads the facts with read-only sessions. Never throws for server or network problems (they become failed facts); never includes exception text in the result.
    /// </summary>
    public static async Task<PreflightFacts> ProbeAsync(HasmDatabaseOptions options, CancellationToken ct = default)
    {
        var problems = options.Validate(requireAdmin: true).ToList();
        var roleAdminConfigured = options.RoleAdminUsername is not null || options.RoleAdminPassword is not null;
        if (roleAdminConfigured && (options.RoleAdminUsername is null) != (options.RoleAdminPassword is null))
            problems.Add("RoleAdminUsername and RoleAdminPassword must both be given or both omitted.");
        if (problems.Count > 0) return new PreflightFacts { ConfigurationProblems = problems };

        int? version = null; bool? encrypted = null; AccountFacts? admin = null, roleAdmin = null; var state = new DatabaseFacts(SystemDatabaseState.Unknown, null, null); var journal = new List<JournalEntry>();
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
            TransportVerified = options.SslMode is SslMode.VerifyCA or SslMode.VerifyFull,
            SystemDatabase = state.State, SystemDatabaseOwnedByAdmin = state.Owned, SystemDatabasePublicAccess = state.PublicAccess, Journal = journal,
        };
    }

    internal static async Task<NpgsqlConnection> OpenReadOnlyAsync(string connectionString, CancellationToken ct)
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
        await using var cmd = new NpgsqlCommand("SELECT rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls, EXISTS (SELECT 1 FROM pg_catalog.pg_roles x WHERE x.rolname <> current_user AND x.rolname <> 'pg_database_owner' AND (x.rolname LIKE 'pg\\_%' OR x.rolsuper) AND pg_catalog.pg_has_role(current_user, x.oid, 'MEMBER')) FROM pg_catalog.pg_roles WHERE rolname = current_user", conn);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        if (!await rd.ReadAsync(ct)) return null;
        return new AccountFacts(rd.GetBoolean(0), rd.GetBoolean(1), rd.GetBoolean(2), rd.GetBoolean(3), rd.GetBoolean(4), rd.GetBoolean(5));
    }

    internal sealed record DatabaseFacts(SystemDatabaseState State, bool? Owned, bool? PublicAccess);

    private static async Task<DatabaseFacts> ReadStateAsync(HasmDatabaseOptions options, NpgsqlConnection maintenance, List<JournalEntry> journal, CancellationToken ct)
    {
        bool owned, publicAccess;
        await using (var exists = new NpgsqlCommand(
            "SELECT d.datdba = r.oid, EXISTS (SELECT 1 FROM pg_catalog.aclexplode(COALESCE(d.datacl, pg_catalog.acldefault('d', d.datdba))) a WHERE a.grantee = 0) " +
            "FROM pg_catalog.pg_database d, pg_catalog.pg_roles r WHERE r.rolname = current_user AND d.datname = @n", maintenance))
        {
            exists.Parameters.AddWithValue("n", options.SystemDatabaseName!);
            await using var rd = await exists.ExecuteReaderAsync(ct);
            if (!await rd.ReadAsync(ct))
            {
                await rd.CloseAsync();
                await using var any = new NpgsqlCommand("SELECT 1 FROM pg_catalog.pg_database WHERE datname = @n", maintenance);
                any.Parameters.AddWithValue("n", options.SystemDatabaseName!);
                return await any.ExecuteScalarAsync(ct) is null ? new DatabaseFacts(SystemDatabaseState.Absent, null, null) : new DatabaseFacts(SystemDatabaseState.Unknown, null, null);
            }
            owned = rd.GetBoolean(0); publicAccess = rd.GetBoolean(1);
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
                    return new DatabaseFacts(SystemDatabaseState.HasJournal, owned, publicAccess);
                }
            }
            await using var objs = new NpgsqlCommand(
                "SELECT (SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\\_toast%' AND n.nspname NOT LIKE 'pg\\_temp%' AND c.relkind IN ('r','p','v','m','S','f')) " +
                "+ (SELECT count(*) FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')) " +
                "+ (SELECT count(*) FROM pg_catalog.pg_namespace n WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'public') AND n.nspname NOT LIKE 'pg\\_toast%' AND n.nspname NOT LIKE 'pg\\_temp%') " +
                "+ (SELECT count(*) FROM pg_catalog.pg_extension e WHERE e.extname <> 'plpgsql')", conn);
            return new DatabaseFacts((long)(await objs.ExecuteScalarAsync(ct))! == 0 ? SystemDatabaseState.EmptyDatabase : SystemDatabaseState.NonEmptyWithoutJournal, owned, publicAccess);
        }
        catch (Exception ex) when (IsExpected(ex)) { journal.Clear(); return new DatabaseFacts(SystemDatabaseState.Unknown, owned, publicAccess); }
    }
}

/// <summary>Bilingual (English/Arabic) text for the preflight codes. Unknown codes fall back to the code itself, never to server text.</summary>
public static class PreflightMessages
{
    private static readonly Dictionary<string, (string En, string Ar)> Text = new()
    {
        ["configuration_valid"] = ("Database settings are complete and valid.", "إعدادات قاعدة البيانات مكتملة وصحيحة."),
        ["configuration_invalid"] = ("Database settings are missing or invalid (check the Hasm__Database__* variables; SslMode must be VerifyCA or VerifyFull unless AllowInsecureTransport is enabled for a disposable test environment).", "إعدادات قاعدة البيانات ناقصة أو غير صحيحة (راجع متغيرات Hasm__Database__*؛ يجب أن يكون SslMode بوضع VerifyCA أو VerifyFull ما لم يُفعَّل AllowInsecureTransport لبيئة اختبار مؤقتة)."),
        ["not_checked"] = ("Not checked because an earlier check failed.", "لم يتم الفحص لأن فحصا سابقا فشل."),
        ["reachable"] = ("The PostgreSQL server accepted the administrative login.", "خادم PostgreSQL قبل تسجيل دخول المسؤول."),
        ["unreachable"] = ("The PostgreSQL server could not be reached or refused the login (host, port, certificate or credentials).", "تعذر الوصول إلى خادم PostgreSQL أو رفض تسجيل الدخول (العنوان أو المنفذ أو الشهادة أو بيانات الدخول)."),
        ["version_ok"] = ("The server version is supported.", "إصدار الخادم مدعوم."),
        ["version_too_old"] = ("The server version is older than the supported minimum (PostgreSQL 14).", "إصدار الخادم أقدم من الحد الأدنى المدعوم (PostgreSQL 14)."),
        ["version_unknown"] = ("The server version could not be determined.", "تعذر تحديد إصدار الخادم."),
        ["tls_encrypted"] = ("The connection is encrypted and the server certificate is validated.", "الاتصال مشفر وتتم المصادقة على شهادة الخادم."),
        ["tls_unverified"] = ("The connection is encrypted but the server certificate is NOT validated (SslMode must be VerifyCA or VerifyFull); not acceptable beyond a disposable test environment.", "الاتصال مشفر لكن شهادة الخادم لا يتم التحقق منها (يجب أن يكون SslMode بوضع VerifyCA أو VerifyFull)؛ غير مقبول خارج بيئة اختبار مؤقتة."),
        ["tls_not_encrypted"] = ("The connection is not encrypted.", "الاتصال غير مشفر."),
        ["tls_unknown"] = ("The connection encryption state could not be determined.", "تعذر تحديد حالة تشفير الاتصال."),
        ["admin_ok"] = ("The administrative account has the required privileges (CREATEDB; no SUPERUSER, REPLICATION or BYPASSRLS).", "حساب المسؤول يملك الصلاحيات المطلوبة (CREATEDB بدون SUPERUSER أو REPLICATION أو BYPASSRLS)."),
        ["admin_has_createrole"] = ("The administrative account holds CREATEROLE, which the approved account profile forbids; give CREATEROLE only to a separate role-admin account (RoleAdminUsername).", "حساب المسؤول يملك CREATEROLE وهو ما يمنعه الملف المعتمد للحساب؛ امنح CREATEROLE لحساب إدارة أدوار منفصل فقط (RoleAdminUsername)."),
        ["admin_elevated_role"] = ("The administrative account is a member of a superuser or predefined role (for example pg_read_all_data or pg_write_all_data), which is not allowed.", "حساب المسؤول عضو في دور متميز أو دور معرّف مسبقا (مثل pg_read_all_data أو pg_write_all_data) وهو غير مسموح."),
        ["admin_superuser"] = ("The administrative account is a PostgreSQL superuser; a dedicated non-superuser account is required.", "حساب المسؤول مستخدم متميز (superuser)؛ يلزم حساب مخصص بدون هذه الصلاحية."),
        ["admin_lacks_createdb"] = ("The administrative account lacks CREATEDB.", "حساب المسؤول لا يملك صلاحية CREATEDB."),
        ["admin_replication"] = ("The administrative account holds REPLICATION, which is not allowed.", "حساب المسؤول يملك REPLICATION وهو غير مسموح."),
        ["admin_bypassrls"] = ("The administrative account holds BYPASSRLS, which is not allowed.", "حساب المسؤول يملك BYPASSRLS وهو غير مسموح."),
        ["privileges_unknown"] = ("The account privileges could not be read.", "تعذرت قراءة صلاحيات الحساب."),
        ["role_admin_not_configured"] = ("No separate role-admin account is configured: configure RoleAdminUsername and RoleAdminPassword, or have your database administrator create the company runtime roles beforehand; otherwise grant-company-runtime stops.", "لم يُضبط حساب إدارة أدوار منفصل: اضبط RoleAdminUsername وRoleAdminPassword أو اجعل مسؤول قاعدة البيانات ينشئ أدوار تشغيل الشركات مسبقا؛ وإلا سيتوقف grant-company-runtime."),
        ["role_admin_too_privileged"] = ("The role-admin account must hold only CREATEROLE: it has CREATEDB, REPLICATION, BYPASSRLS or a superuser/predefined role membership.", "يجب أن يملك حساب إدارة الأدوار CREATEROLE فقط: لديه CREATEDB أو REPLICATION أو BYPASSRLS أو عضوية في دور متميز أو معرّف مسبقا."),
        ["role_admin_ok"] = ("The role-admin account can create roles and is not a superuser.", "حساب إدارة الأدوار يستطيع إنشاء الأدوار وليس مستخدما متميزا."),
        ["role_admin_superuser"] = ("The role-admin account is a superuser, which is not allowed.", "حساب إدارة الأدوار مستخدم متميز وهو غير مسموح."),
        ["role_admin_lacks_createrole"] = ("The role-admin account lacks CREATEROLE.", "حساب إدارة الأدوار لا يملك CREATEROLE."),
        ["database_absent"] = ("The system database does not exist yet; initialization will create it.", "قاعدة بيانات النظام غير موجودة بعد؛ ستنشئها التهيئة."),
        ["database_empty"] = ("The system database exists and is empty.", "قاعدة بيانات النظام موجودة وفارغة."),
        ["database_up_to_date"] = ("The system database carries exactly the shipped migration set.", "قاعدة بيانات النظام تحمل مجموعة الترحيلات المرفقة بالضبط."),
        ["database_upgrade_pending"] = ("The system database carries an earlier part of the shipped migration set; the remaining migrations are pending.", "قاعدة بيانات النظام تحمل جزءا سابقا من الترحيلات المرفقة؛ الترحيلات المتبقية بانتظار التطبيق."),
        ["database_foreign_content"] = ("The system database is not empty (tables, functions, schemas or extensions) and is not a HASM database.", "قاعدة بيانات النظام ليست فارغة وليست قاعدة HASM."),
        ["database_journal_empty_but_present"] = ("The system database has an empty migration journal (an interrupted first initialization); running init-system-db again recovers it.", "قاعدة بيانات النظام تحوي سجل ترحيلات فارغا (تهيئة أولى متقطعة)؛ إعادة تشغيل init-system-db تعالج ذلك."),
        ["database_not_owned"] = ("The system database exists but is not owned by the administrative account.", "قاعدة بيانات النظام موجودة لكن حساب المسؤول ليس مالكها."),
        ["database_public_access"] = ("PUBLIC still holds privileges on the system database (init-system-db removes them when it creates the database); revoke them.", "ما زال PUBLIC يملك صلاحيات على قاعدة بيانات النظام (يزيلها init-system-db عند إنشائها)؛ قم بسحبها."),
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

/// <summary>The command prints Arabic text: the console must be UTF-8 (the Windows default OEM code page would turn every Arabic character into a question mark).</summary>
public static class PreflightConsole
{
    public static void EnsureUtf8() => Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
