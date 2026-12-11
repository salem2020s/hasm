using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanApproval;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanPosition;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using RE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayEpoch;
using RF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrant;
using RGR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayExecutionGrant;
using RGU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrantUse;
using RKY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplaySignerKey;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D step 4: the X1-A database layer (company migration 0035, provisional number) against real PostgreSQL, driven by SQL through the REAL per-company runtime role (production grants by default; the tests of the database rules that write executions opt in to a TEST-ONLY INSERT on the four execution tables: see PrepareRuntime), exactly as design section 8 describes the
/// N-tests. No executor exists: the tests write the plan, approval, execution and epoch rows themselves, which is also what a hostile holder of the runtime role's grants could try. The history is built by the real
/// services (owner connection, as in every service suite); everything that probes the new rules runs as the runtime role, and an execution runs inside the real audited company transaction, so its business audit
/// event is a genuine, key-authenticated event written in the same transaction. Role-capable disposable cluster only.
/// </summary>
public abstract class PlanExecutionTestBase : NegativeStockTestBase
{
    protected override bool RolesRequired => true;

    protected CompanyAuditedTransactions RuntimeTx = null!;
    protected readonly Guid Planner = Guid.NewGuid(), PlanApprover = Guid.NewGuid(), Executor = Guid.NewGuid();
    protected static readonly string[] PlanFingerprints = [CP.PlanFingerprint, CP.ComparisonFingerprint, CP.EvidenceFingerprint, CP.PeriodsFingerprint, CP.PositionFingerprint, CP.PolicyFingerprint, CP.AccountingFingerprint];
    protected static readonly string[] ApprovalFingerprints = [CA.PlanFingerprint, CA.ComparisonFingerprint, CA.EvidenceFingerprint, CA.PeriodsFingerprint, CA.PositionFingerprint, CA.PolicyFingerprint, CA.AccountingFingerprint];
    protected const string Refusal = "P0001";   // RAISE EXCEPTION of a guard (never a missing grant, 42501)

    protected sealed class Plan
    {
        public Guid Id = Guid.NewGuid(), Approval = Guid.NewGuid(), Execution = Guid.NewGuid(), Posting = Guid.NewGuid();
        public StockDocumentView Doc = null!;
        public Guid Item, Warehouse;
    }

    /// <summary>The steps of one executing transaction, by name, so a test can drop, replace or extend exactly one of them. The step "audit" appends the business audit event through the real audit trail.</summary>
    protected sealed class Script : List<(string Name, string[] Sql)>
    {
        public short AuditType = CostingAuditEvents.PlanExecuted;
        public Guid? AuditSubject, AuditTarget;
        /// <summary>A script that writes an execution gets a valid signed grant and its use just before the plan is marked executed (since T2 slice A3 the database refuses an execution without one at commit); a test of the grant itself turns it off.</summary>
        public bool AutoGrant = true;
        /// <summary>The plan and the execution the automatic grant names (separate from the audit event's subject and target, which some tests falsify on purpose).</summary>
        public Guid? GrantPlan, GrantExecution;
        /// <summary>For tests of the commit-time rules only: the grant expires this many seconds from now; the epoch digest the grant signs is this text instead of the digest of the rows; the dry run (which fixes the digest) applies this transformation to the SQL of a step.</summary>
        public int? GrantNotAfterIn;
        public string? GrantEpochOverride;
        public Func<string, string, string>? DryRunSql;
        public Dictionary<string, Func<Task>> Hooks { get; } = [];
        /// <summary>Hooks that receive the unit of work of the executing transaction (slice E2a: the engine is driven inside the very transaction that holds the execution).</summary>
        public Dictionary<string, Func<CompanyAuditedWork, Task>> WorkHooks { get; } = [];
        public Script Without(string name) { RemoveAll(s => s.Name == name); return this; }
        public Script Set(string name, params string[] sql) { this[FindIndex(s => s.Name == name)] = (name, sql); return this; }
        public Script After(string name, string added, params string[] sql) { Insert(FindIndex(s => s.Name == name) + 1, (added, sql)); return this; }
        public Script Before(string name, string added, params string[] sql) { Insert(FindIndex(s => s.Name == name), (added, sql)); return this; }
        public Script Until(string name) { var i = FindIndex(s => s.Name == name); RemoveRange(i + 1, Count - i - 1); return this; }
        public string[] Of(string name) => Find(s => s.Name == name).Sql;
    }

    /// <summary>
    /// The four tables of EXECUTION: the per-company runtime role holds SELECT only on them in this checkpoint (execution is disabled; review M1 of PR 48), so it cannot write an epoch.
    /// </summary>
    protected static readonly string[] ExecutionTables = [CX.Table, CompanySchema.CompensationPlanExecutionJournal.Table, EM.Table, EL.Table];

    /// <summary>
    /// Prepares the company and the REAL per-company runtime role on the PRODUCTION grants (the default: the role holds SELECT only on the four execution tables, so every test that makes a claim about the runtime role
    /// runs on exactly what production gives it; review L-b of PR 48). A test whose subject is the database rules that guard a writer that CAN insert (N1 to N32, which write plans, executions and epochs by SQL as that
    /// role) opts in with <c>executorGrant: true</c>: the test then ALSO gives the role INSERT on the four execution tables, as the owner of the disposable test database. This is the right the future reviewed executor
    /// slice will carry in the grant catalog; it is never part of a claim about what the runtime role may do today. Where a test only needs an executed epoch as its FIXTURE it writes it as the owner (<see cref="RunAsOwner"/>).
    /// </summary>
    protected async Task PrepareRuntime(bool executorGrant = false)
    {
        await PrepareNegative();
        var granted = await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        Assert.True(granted.LoginVerified);
        if (executorGrant)
            await Sql($"GRANT INSERT ON {string.Join(", ", ExecutionTables)}, {RGR.Table}, {RGU.Table} TO \"{CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName)}\"");
        RuntimeTx = new CompanyAuditedTransactions(RealResolver(), Audit, Clock);
    }

    protected async Task<NpgsqlConnection> AsRuntime(string? database = null)
    {
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(database ?? Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    // ---------------------------------------------------------------------------------------------------------------- the automatic grant of a test execution (T2 slice A3)
    private static readonly Lazy<RSA> AutoKey = new(() => RSA.Create(3072));
    private static readonly Guid AutoSigner = Guid.NewGuid();
    protected const string AutoKeyId = "auto-test";
    protected readonly record struct AutoGrant(Guid Id, Guid Executor, string Epoch);

    /// <summary>Registers, as the owner, the test key (one per test process) for the signer that the automatic grants name. Idempotent.</summary>
    protected async Task EnsureAutoKey()
    {
        var n = new BigInteger(AutoKey.Value.ExportParameters(false).Modulus!, isUnsigned: true, isBigEndian: true);
        await Sql($"INSERT INTO {RKY.Table} ({RKY.KeyId}, {RKY.Modulus}, {RKY.SignerUserId}) VALUES ('{AutoKeyId}', '{n}'::numeric, '{AutoSigner}') ON CONFLICT DO NOTHING");
    }

    private static bool WritesAnExecution(Script script) => script.AutoGrant && script.GrantPlan is not null && script.GrantExecution is not null && script.Any(s => s.Name == "execution");

    /// <summary>
    /// Since T2 slice A3 the database refuses an execution without a signed grant whose epoch digest is the digest of the rows the execution wrote, and a grant is written BEFORE the execution (the plan is still approved and its
    /// document unposted). So the epoch is dry-run first: the whole script runs in a transaction that is always rolled back, and the epoch text its rows give is the digest to sign. Rows are deterministic (the script fixes every id
    /// that the text names), so the real run writes exactly the same epoch. A script that cannot even run (a refusal test) gets no grant and meets its own refusal.
    /// </summary>
    private async Task<AutoGrant?> PlanAutoGrantAsync(Script script, CompanyAuditedTransactions transactions)
    {
        if (!WritesAnExecution(script)) return null;
        await EnsureAutoKey();
        try
        {
            await transactions.ExecuteAsync(Company.Id, async work =>
            {
                await RunSteps(work, script, hooks: false, afterExecution: null, transform: script.DryRunSql);
                await using var c1 = new NpgsqlCommand($"SELECT {CX.ExecutedBy} FROM {CX.Table} WHERE {CX.Id} = '{script.GrantExecution}'", work.Connection, work.Transaction);
                if (await c1.ExecuteScalarAsync() is not Guid executor) return 0;
                await using var c2 = new NpgsqlCommand($"SELECT encode(sha256(convert_to(public.{RE.FnRowsText}('{script.GrantExecution}'), 'UTF8')), 'hex')", work.Connection, work.Transaction);
                throw new DryRunDone(script.GrantEpochOverride ?? (string)(await c2.ExecuteScalarAsync())!, executor);
            });
        }
        catch (Exception ex) when (ex is DryRunDone || ex.InnerException is DryRunDone)
        {
            var done = ex as DryRunDone ?? (DryRunDone)ex.InnerException!;
            return new AutoGrant(Guid.NewGuid(), done.Executor, done.Epoch);
        }
        catch (Exception) { return null; }
        return null;
    }

    /// <summary>Writes the grant (before the execution, as the real executor will), signed with the test key over the message the SQL builders give. In a savepoint: when it cannot be written nothing is left behind.</summary>
    private async Task AutoGrantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Script script, AutoGrant grant)
    {
        async Task<object?> One(string sql) { await using var c = new NpgsqlCommand(sql, conn, tx); var v = await c.ExecuteScalarAsync(); return v is DBNull ? null : v; }
        async Task Exec(string sql) { await using var c = new NpgsqlCommand(sql, conn, tx); await c.ExecuteNonQueryAsync(); }
        var plan = script.GrantPlan!.Value;
        await Exec("SAVEPOINT autogrant");
        try
        {
            if (await One($"SELECT public.{RF.FnPlanHead}('{plan}', '{grant.Epoch}', '{grant.Executor}')") is not string head) { await Exec("ROLLBACK TO SAVEPOINT autogrant"); return; }
            var request = (string)(await One($"SELECT public.{RF.FnRequestDigest}($h${head}$h$)"))!;
            var creator = (Guid)(await One($"SELECT {CP.CreatedBy} FROM {CP.Table} WHERE {CP.Id} = '{plan}'"))!;
            var approver = (Guid)(await One($"SELECT a.{CA.Approver} FROM {CA.Table} a JOIN {CP.Table} p ON p.{CP.ApprovalId} = a.{CA.Id} WHERE p.{CP.Id} = '{plan}'"))!;
            var notBefore = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 300; var notAfter = script.GrantNotAfterIn is { } within ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + within : notBefore + 7200;
            var attestation = string.Join('\n', "hasm-replay-attestation-v1", $"creator={creator}|phone|{notBefore - 600}", $"approver={approver}|in-person|{notBefore - 300}", $"request={request}", "participants=3", "note=automatic test grant");
            var message = (string)(await One($"SELECT public.{RF.FnGrantMessage}($h${head}$h$, $a${attestation}$a$, '{grant.Id}', '{AutoSigner}', '{AutoKeyId}', {notBefore}, {notAfter})"))!;
            var signature = AutoKey.Value.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            await Exec($"INSERT INTO {RGR.Table} ({RGR.Id}, {RGR.KeyId}, {RGR.PlanId}, {RGR.ExecutorUserId}, {RGR.SignerUserId}, {RGR.NotBefore}, {RGR.NotAfter}, {RGR.EpochDigest}, {RGR.Attestation}, {RGR.Signature}) " +
                       $"VALUES ('{grant.Id}', '{AutoKeyId}', '{plan}', '{grant.Executor}', '{AutoSigner}', {notBefore}, {notAfter}, '{grant.Epoch}', $a${attestation}$a$, '\\x{Convert.ToHexStringLower(signature)}'::bytea)");
            await Exec("RELEASE SAVEPOINT autogrant");
        }
        catch (PostgresException) { await Exec("ROLLBACK TO SAVEPOINT autogrant"); }
    }

    /// <summary>A signed execution grant as the offline signer would hand it to the executor (T2 resolution (i)), NOT inserted: the message is built by the database's own builders from the approved plan's rows, signed with the
    /// test key (one per test process, registered by <see cref="EnsureAutoKey"/>) for <paramref name="epoch"/> (the digest of the epoch text) and <paramref name="executor"/>. Executor slice E3 uploads it.</summary>
    protected sealed record SignedGrant(Guid Id, string KeyId, Guid Signer, long NotBefore, long NotAfter, string Epoch, string Attestation, byte[] Signature);

    protected async Task<SignedGrant> SignGrantAsync(Guid plan, Guid executor, string epoch, int? notAfterIn = null)
    {
        await EnsureAutoKey();
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        async Task<object?> One(string sql) { await using var c = new NpgsqlCommand(sql, conn); var v = await c.ExecuteScalarAsync(); return v is DBNull ? null : v; }
        var head = (string?)await One($"SELECT public.{RF.FnPlanHead}('{plan}', '{epoch}', '{executor}')") ?? throw new InvalidOperationException("no plan head: the plan is not approved");
        var request = (string)(await One($"SELECT public.{RF.FnRequestDigest}($h${head}$h$)"))!;
        var creator = (Guid)(await One($"SELECT {CP.CreatedBy} FROM {CP.Table} WHERE {CP.Id} = '{plan}'"))!;
        var approver = (Guid)(await One($"SELECT a.{CA.Approver} FROM {CA.Table} a JOIN {CP.Table} p ON p.{CP.ApprovalId} = a.{CA.Id} WHERE p.{CP.Id} = '{plan}'"))!;
        var id = Guid.NewGuid();
        var notBefore = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 300; var notAfter = notAfterIn is { } within ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + within : notBefore + 7200;
        var attestation = string.Join('\n', "hasm-replay-attestation-v1", $"creator={creator}|phone|{notBefore - 600}", $"approver={approver}|in-person|{notBefore - 300}", $"request={request}", "participants=3", "note=executor test grant");
        var message = (string)(await One($"SELECT public.{RF.FnGrantMessage}($h${head}$h$, $a${attestation}$a$, '{id}', '{AutoSigner}', '{AutoKeyId}', {notBefore}, {notAfter})"))!;
        var signature = AutoKey.Value.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return new SignedGrant(id, AutoKeyId, AutoSigner, notBefore, notAfter, epoch, attestation, signature);
    }

    /// <summary>The grant use, right after the execution row (it names the execution and the grant, one each).</summary>
    private async Task AutoUseAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Script script, AutoGrant grant)
    {
        await using var exists = new NpgsqlCommand($"SELECT count(*) FROM {RGR.Table} WHERE {RGR.Id} = '{grant.Id}'", conn, tx);
        if ((long)(await exists.ExecuteScalarAsync())! == 0) return;              // no grant could be written: the execution meets its own refusal
        await using var use = new NpgsqlCommand($"INSERT INTO {RGU.Table} ({RGU.ExecutionId}, {RGU.GrantId}) VALUES ('{script.GrantExecution}', '{grant.Id}')", conn, tx);
        await use.ExecuteNonQueryAsync();
    }

    protected static string Describe(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException) if (e is PostgresException pg) return pg.SqlState + ": " + pg.MessageText;
        return ex.GetType().Name + ": " + ex.Message;
    }

    /// <summary>Runs the statements in ONE transaction as the RUNTIME ROLE. Null when it committed; otherwise "SQLSTATE: message" of the refusal (deferred guards answer at the commit).</summary>
    protected async Task<string?> Rt(params string[] statements)
    {
        await using var conn = await AsRuntime();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException ex) { return Describe(ex); }
    }

    /// <summary>Runs a script as the RUNTIME ROLE inside the real audited company transaction (business change and audit event commit together). Null when it committed.</summary>
    protected async Task<string?> Run(Script script) => await RunCore(script, RuntimeTx, owner: false);

    /// <summary>Runs a script as the OWNER of the disposable test database inside the real audited company transaction: a FIXTURE (for example an executed epoch that a step 5 test needs to exist), never a claim about the runtime role. Null when it committed.</summary>
    protected async Task<string?> RunAsOwner(Script script) => await RunCore(script, new CompanyAuditedTransactions(Resolver, Audit, Clock), owner: true);

    private sealed class DryRunDone(string epoch, Guid executor) : Exception { public string Epoch { get; } = epoch; public Guid Executor { get; } = executor; }

    private async Task<string?> RunCore(Script script, CompanyAuditedTransactions transactions, bool owner)
    {
        try
        {
            var grant = await PlanAutoGrantAsync(script, transactions);
            await transactions.ExecuteAsync(Company.Id, async work =>
            {
                if (grant is not null) await AutoGrantAsync(work.Connection, work.Transaction, script, grant.Value);
                await RunSteps(work, script, hooks: true, afterExecution: grant is null ? null : () => AutoUseAsync(work.Connection, work.Transaction, script, grant.Value));
                return 0;
            });
            return null;
        }
        catch (Exception ex) { return Describe(ex); }
    }

    private async Task RunSteps(CompanyAuditedWork work, Script script, bool hooks, Func<Task>? afterExecution, Func<string, string, string>? transform = null)
    {
        var audit = "gen_random_uuid()";
        foreach (var (name, sql) in script.ToList())
        {
            if (name == "audit")
            {
                var receipt = await work.AppendAuditAsync(new AuditEventData(script.AuditType, Executor, script.AuditTarget, script.AuditSubject, "compensation plan executed"));
                audit = $"(SELECT {AU.EventId} FROM {AU.Table} WHERE {AU.StreamKey} = '{receipt.StreamKey}' AND {AU.Seq} = {receipt.Seq})";
            }
            foreach (var s in sql) { await using var cmd = new NpgsqlCommand((transform is null ? s : transform(name, s)).Replace("@AUDIT@", audit), work.Connection, work.Transaction); await cmd.ExecuteNonQueryAsync(); }
            if (name == "execution" && afterExecution is not null) await afterExecution();
            if (hooks && script.Hooks.TryGetValue(name, out var hook)) await hook();
            if (hooks && script.WorkHooks.TryGetValue(name, out var workHook)) await workHook(work);
        }
    }

    /// <summary>The refusal of an epoch entry in a period that is not Open: either the plan guard's own ("period_not_open") or the message of the stock-period guard (STOCK-PERIOD-DB, company migration 0034), whichever of the
    /// two triggers on the cost entry table fires first. Both messages are named; any other text fails.</summary>
    protected static void RefusedByPeriod(string stockPeriodMessage, string? outcome)
    {
        Assert.NotNull(outcome);
        Assert.StartsWith(Refusal, outcome);
        Assert.True(outcome.Contains("period_not_open", StringComparison.Ordinal) || outcome.Contains(stockPeriodMessage, StringComparison.Ordinal), $"neither the plan guard nor the stock-period guard refused: {outcome}");
    }

    protected const string SoftClosedMessage = "the fiscal period is soft closed", FinalClosedMessage = "the fiscal period is final closed", NoPeriodMessage = "no fiscal period covers the posting date";

    protected static void RefusedWith(string expected, string? outcome) { Assert.NotNull(outcome); Assert.StartsWith(Refusal, outcome); Assert.Contains(expected, outcome); }

    // ---------------------------------------------------------------------------------------------------------------- SQL of the rows an executor would write
    private static string N(decimal v) => v.ToString(CultureInfo.InvariantCulture);
    private static string D(DateOnly d) => $"DATE '{d:yyyy-MM-dd}'";
    protected static string Fp(char c = 'a') => "'" + new string(c, 64) + "'";

    protected string PlanInsert(Plan p, Guid? creator = null, string extraColumns = "", string extraValues = "") =>
        $"INSERT INTO {CP.Table} ({CP.Id}, {CP.ItemId}, {CP.WarehouseId}, {CP.DocumentId}, {CP.DocumentRevision}, {CP.Payload}, {string.Join(", ", PlanFingerprints)}, {CP.Status}, {CP.Revision}, {CP.CreatedBy}, {CP.CreatedAtUtc}, {CP.UpdatedAtUtc}{extraColumns}) " +
        $"VALUES ('{p.Id}', '{p.Item}', '{p.Warehouse}', '{p.Doc.Id}', {p.Doc.Revision}, '{{\"event\":\"receipt\"}}', {string.Join(", ", PlanFingerprints.Select((_, i) => Fp((char)('1' + i))))}, 1, 1, '{creator ?? Planner}', now(), now(){extraValues})";

    protected static string Closure(Plan p, Guid item, Guid warehouse) => $"INSERT INTO {CC.Table} ({CC.PlanId}, {CC.ItemId}, {CC.WarehouseId}) VALUES ('{p.Id}', '{item}', '{warehouse}')";

    /// <summary>The approval row: it repeats the plan's fingerprints (the closure hash is read back from the plan, where PostgreSQL computed it). <paramref name="differs"/> names one fingerprint column to falsify.</summary>
    protected string ApprovalInsert(Plan p, Guid? approver = null, string? differs = null, long revision = 1, Guid? id = null)
    {
        var values = ApprovalFingerprints.Select((c, i) => c == differs ? Fp('9') : Fp((char)('1' + i)));
        var closure = differs == CA.ClosureHash ? Fp('9') : $"(SELECT {CP.ClosureHash} FROM {CP.Table} WHERE {CP.Id} = '{p.Id}')";
        return $"INSERT INTO {CA.Table} ({CA.Id}, {CA.PlanId}, {CA.PlanRevision}, {string.Join(", ", ApprovalFingerprints)}, {CA.ClosureHash}, {CA.Approver}, {CA.ApprovedAtUtc}) " +
               $"VALUES ('{id ?? p.Approval}', '{p.Id}', {revision}, {string.Join(", ", values)}, {closure}, '{approver ?? PlanApprover}', now())";
    }

    protected string Approve(Plan p, Guid? approver = null, Guid? approval = null) =>
        $"UPDATE {CP.Table} SET {CP.Status} = 2, {CP.ApprovalId} = '{approval ?? p.Approval}', {CP.ApprovedBy} = '{approver ?? PlanApprover}', {CP.ApprovedAtUtc} = now(), {CP.Revision} = {CP.Revision} + 1, {CP.UpdatedAtUtc} = now() WHERE {CP.Id} = '{p.Id}'";

    protected static string SetStatus(Plan p, int status) => $"UPDATE {CP.Table} SET {CP.Status} = {status}, {CP.Revision} = {CP.Revision} + 1, {CP.UpdatedAtUtc} = now() WHERE {CP.Id} = '{p.Id}'";

    protected string ExecutionInsert(Plan p, Guid? by = null, string audit = "@AUDIT@", Guid? id = null, Guid? posting = null) =>
        $"INSERT INTO {CX.Table} ({CX.Id}, {CX.PlanId}, {CX.PostingId}, {CX.AuditEventId}, {CX.ExecutedBy}, {CX.ExecutedAtUtc}) VALUES ('{id ?? p.Execution}', '{p.Id}', '{posting ?? p.Posting}', {audit.Replace("@RANDOM@", "gen_random_uuid()")}, '{by ?? Executor}', now())";

    protected string Op(Guid id, int kind, DateOnly date, Guid? reverses = null) =>
        $"INSERT INTO {OP.Table} ({OP.Id}, {OP.Key}, {OP.Kind}, {OP.RequestHash}, {OP.EffectiveDate}, {OP.CreatedBy}, {OP.CreatedAtUtc}, {OP.ReversesOperationId}) " +
        $"VALUES ('{id}', 'epoch-{id:N}', {kind}, '{new string('0', 64)}', {D(date)}, '{Executor}', now(), {(reverses is null ? "NULL" : $"'{reverses}'")})";

    protected static string Member(Guid operation, Guid execution, int role, Guid? original) =>
        $"INSERT INTO {EM.Table} ({EM.OperationId}, {EM.ExecutionId}, {EM.Role}, {EM.OriginalOperationId}) VALUES ('{operation}', '{execution}', {role}, {(original is null ? "NULL" : $"'{original}'")})";

    /// <summary>One entry of a position and the position's move, as the engine writes them: next sequence number, running figures, and the last date kept with GREATEST (so the position trigger of 0014 is satisfied).</summary>
    protected static string[] Move(Guid operation, Guid item, Guid warehouse, int kind, int direction, DateOnly date, decimal quantity, decimal amount, long? reverses = null, Guid? writeItem = null, Guid? writeWarehouse = null)
    {
        string q = N(quantity), a = N(amount), dir = $"({direction})", where = $"{PO.ItemId} = '{item}' AND {PO.WarehouseId} = '{warehouse}'";
        return
        [
            $"INSERT INTO {EN.Table} ({EN.OperationId}, {EN.PositionId}, {EN.ItemId}, {EN.WarehouseId}, {EN.Kind}, {EN.Direction}, {EN.EffectiveDate}, {EN.Quantity}, {EN.Amount}, {EN.QuantityAfter}, {EN.ValueAfter}, {EN.Seq}, {EN.ReversesEntryId}, {EN.CreatedAtUtc}) " +
            $"SELECT '{operation}', {PO.Id}, '{writeItem ?? item}', '{writeWarehouse ?? warehouse}', {kind}, {direction}, {D(date)}, {q}, {a}, {PO.Quantity} + {dir} * {q}, {PO.Value} + {dir} * {a}, {PO.LastSeq} + 1, {(reverses is null ? "NULL" : reverses.Value.ToString(CultureInfo.InvariantCulture))}, now() FROM {PO.Table} WHERE {where}",
            $"UPDATE {PO.Table} SET {PO.Quantity} = {PO.Quantity} + {dir} * {q}, {PO.Value} = {PO.Value} + {dir} * {a}, {PO.LastSeq} = {PO.LastSeq} + 1, {PO.LastEffectiveDate} = GREATEST({PO.LastEffectiveDate}, {D(date)}), {PO.UpdatedAtUtc} = now(), " +
            $"{PO.LastAverageQuantity} = CASE WHEN {PO.Quantity} + {dir} * {q} > 0 THEN {PO.Quantity} + {dir} * {q} ELSE {PO.LastAverageQuantity} END, " +
            $"{PO.LastAverageValue} = CASE WHEN {PO.Quantity} + {dir} * {q} > 0 THEN {PO.Value} + {dir} * {a} ELSE {PO.LastAverageValue} END WHERE {where}",
        ];
    }

    protected static string Lineage(long original, Guid stornoOperation, Guid rebookOperation, Guid execution) =>
        $"INSERT INTO {EL.Table} ({EL.OriginalEntryId}, {EL.StornoEntryId}, {EL.RebookEntryId}, {EL.ExecutionId}) VALUES ({original}, " +
        $"(SELECT {EN.Id} FROM {EN.Table} WHERE {EN.ReversesEntryId} = {original} AND {EN.OperationId} = '{stornoOperation}'), " +
        $"(SELECT {EN.Id} FROM {EN.Table} WHERE {EN.OperationId} = '{rebookOperation}' AND {EN.PositionId} = (SELECT {EN.PositionId} FROM {EN.Table} WHERE {EN.Id} = {original})), '{execution}')";

    protected string PostingRow(Plan p, Guid operation, DateOnly date, decimal total, Guid? id = null) =>
        $"INSERT INTO {SP.Table} ({SP.Id}, {SP.DocumentId}, {SP.DocType}, {SP.EffectiveDate}, {SP.PostedAtUtc}, {SP.PostedBy}, {SP.CostOperationId}, {SP.TotalValue}) VALUES ('{id ?? p.Posting}', '{p.Doc.Id}', 1, {D(date)}, now(), '{Executor}', '{operation}', {N(total)})";

    protected static string PeriodStatus(string date, int status, string extra = "") =>
        $"UPDATE {FP.Table} SET {FP.Status} = {status}, {FP.Revision} = {FP.Revision} + 1{extra} WHERE {FP.StartDate} <= DATE '{date}' AND {FP.EndDate} >= DATE '{date}'";

    // ---------------------------------------------------------------------------------------------------------------- scenarios
    protected async Task<long> EntryOf(Guid operation, WarehouseView? warehouse = null) =>
        await Sql<long>($"SELECT {EN.Id} FROM {EN.Table} WHERE {EN.OperationId} = '{operation}'" + (warehouse is null ? "" : $" AND {EN.WarehouseId} = '{warehouse.Id}'"));

    /// <summary>A plan for an approved receipt document of <paramref name="item"/> into W1 on <paramref name="date"/>, written with its closure in one transaction by the runtime role (not yet approved).</summary>
    protected async Task<Plan> ProposedPlan(ItemView item, string date, params (Guid Item, Guid Warehouse)[] alsoInClosure)
    {
        var p = new Plan { Doc = await Approved(Receipt(W1, date, L(item, Pcs, 10m))), Item = item.Id, Warehouse = W1.Id };
        Assert.Null(await Rt([PlanInsert(p), Closure(p, item.Id, W1.Id), .. alsoInClosure.Select(c => Closure(p, c.Item, c.Warehouse))]));
        return p;
    }

    protected async Task<Plan> ApprovedPlan(ItemView item, string date, params (Guid Item, Guid Warehouse)[] alsoInClosure)
    {
        var p = await ProposedPlan(item, date, alsoInClosure);
        Assert.Null(await Rt(ApprovalInsert(p), Approve(p)));
        return p;
    }

    protected sealed record Simple(Plan Plan, Script Script, StockPostingView Receipt, StockPostingView Issue, long IssueEntry, Guid Storno, Guid Event, Guid Rebook);

    /// <summary>
    /// The smallest replay epoch, with stated figures. History of the moving-average item AVG1 in W1 (real documents): receipt 10 for 100.00 on 10 March, issue 4 on 12 March at 10.00 = 40.00 (position 6 / 60.00).
    /// Back-dated event: a receipt of 10 for 200.00 on 11 March. Replay: 20 / 300.00 after the event (average 15.00), so the issue of 4 costs 60.00 and the position ends at 16 / 240.00.
    /// Epoch rows: storno of the issue entry (+4 / 40.00, dated 12 March), the event (+10 / 200.00, dated 11 March, back-dated), the rebook of the issue (-4 / 60.00, dated 12 March), one lineage row.
    /// </summary>
    protected async Task<Simple> SimpleEpoch(ItemView? of = null)
    {
        var item = of ?? Avg;
        var receipt = await ReceiveDoc(item, 10m, 100m, "2026-03-10");
        var issue = await IssueDoc(item, 4m, "2026-03-12");
        var issueEntry = await EntryOf(issue.CostOperationId);
        var p = await ApprovedPlan(item, "2026-03-11");
        Guid s = Guid.NewGuid(), e = Guid.NewGuid(), b = Guid.NewGuid();
        var script = new Script { AuditSubject = p.Id, AuditTarget = p.Execution, GrantPlan = p.Id, GrantExecution = p.Execution };
        script.Add(("audit", []));
        script.Add(("execution", [ExecutionInsert(p)]));
        script.Add(("storno", [Op(s, 2, D3), Member(s, p.Execution, 1, issue.CostOperationId), .. Move(s, item.Id, W1.Id, 2, 1, D3, 4m, 40m, issueEntry)]));
        script.Add(("event", [Op(e, 1, D2), Member(e, p.Execution, 2, null), .. Move(e, item.Id, W1.Id, 1, 1, D2, 10m, 200m), PostingRow(p, e, D2, 200m)]));
        script.Add(("rebook", [Op(b, 2, D3), Member(b, p.Execution, 3, issue.CostOperationId), .. Move(b, item.Id, W1.Id, 2, -1, D3, 4m, 60m)]));
        script.Add(("lineage", [Lineage(issueEntry, s, b, p.Execution)]));
        script.Add(("executed", [SetStatus(p, 3)]));
        return new Simple(p, script, receipt, issue, issueEntry, s, e, b);
    }

    /// <summary>A digest of every row of a table (text form, ordered), so "unchanged" means byte-for-byte.</summary>
    protected Task<string> Digest(string table, string? where = null, string? database = null) =>
        InCompany<string>(database ?? Company.PhysicalDatabaseName, $"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {table} x" + (where is null ? "" : $" WHERE {where}"));

    /// <summary>The expected closure hash, computed independently of PostgreSQL from the byte-exact rule of the design (review L1).</summary>
    protected static string ExpectedClosureHash(IEnumerable<(Guid Item, Guid Warehouse)> pairs)
    {
        // uuid order in PostgreSQL is the order of the 16 bytes, which is the ordinal order of the lowercase hyphenated text
        var lines = pairs.Select(x => (I: x.Item.ToString("D").ToLowerInvariant(), W: x.Warehouse.ToString("D").ToLowerInvariant())).OrderBy(x => x.I, StringComparer.Ordinal).ThenBy(x => x.W, StringComparer.Ordinal).Select(x => x.I + ":" + x.W);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
    }

    /// <summary>
    /// The definitions of every function, trigger (with its enabled state), constraint, index and column of the public schema, keyed by a name that survives a dump and restore (an internal foreign-key trigger is keyed by
    /// its constraint, not by its oid-bearing name).
    /// </summary>
    protected async Task<SortedDictionary<string, string>> Catalog(string database)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(database));
        await conn.OpenAsync();
        const string sql = """
            SELECT 'function ' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')', pg_get_functiondef(p.oid) || ' | volatile=' || p.provolatile::text || ' definer=' || p.prosecdef || ' config=' || coalesce(p.proconfig::text, '') || ' acl=' || coalesce(p.proacl::text, '')
              FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace AND p.prokind = 'f'
            UNION ALL
            SELECT 'trigger ' || c.relname || '.' || CASE WHEN t.tgisinternal THEN 'internal:' || coalesce(k.conname, '?') || ':' || t.tgtype::text || ':' || t.tgfoid::regproc ELSE t.tgname END,
                   CASE WHEN t.tgisinternal THEN 'internal foreign-key trigger' ELSE pg_get_triggerdef(t.oid, false) END || ' | enabled=' || t.tgenabled::text || ' function=' || t.tgfoid::regproc
              FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid LEFT JOIN pg_constraint k ON k.oid = t.tgconstraint WHERE c.relnamespace = 'public'::regnamespace
            UNION ALL
            SELECT 'constraint ' || c.relname || '.' || k.conname, pg_get_constraintdef(k.oid) || ' | validated=' || k.convalidated || ' deferrable=' || k.condeferrable || ' deferred=' || k.condeferred
              FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid WHERE k.connamespace = 'public'::regnamespace
            UNION ALL
            SELECT 'index ' || tablename || '.' || indexname, indexdef FROM pg_indexes WHERE schemaname = 'public'
            UNION ALL
            SELECT 'column ' || c.relname || '.' || a.attname, format_type(a.atttypid, a.atttypmod) || ' notnull=' || a.attnotnull || ' default=' || coalesce(pg_get_expr(d.adbin, d.adrelid), '') || ' identity=' || a.attidentity::text || ' generated=' || a.attgenerated::text
              FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
             WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
            UNION ALL
            SELECT 'table ' || c.relname, 'rls=' || c.relrowsecurity || ' force=' || c.relforcerowsecurity || ' persistence=' || c.relpersistence::text FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) map.Add(r.GetString(0), r.GetString(1));
        return map;
    }
}
