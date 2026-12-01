using System.Data;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.FlowMode;
using Hasm.Infrastructure.SystemDatabase;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using Npgsql;
using Anchor = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowAnchor;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicyDraft;
using Pol = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy;
using TF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeFlow;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the Phase 3.13 G7 sub-slice 1 classes (company migration 0048, the company mode policy per business flow; D-314, D-317). The test document type has its FLOW declared by direct owner SQL (no service writes it: the
/// runtime role has no INSERT on the type-flow table), exactly as the activation slice will do through its reviewed path. Documents that must be approved under a policy are created and submitted BEFORE the flow row exists (the
/// early check at submit would refuse them otherwise) so the approval-time guard G7b is what is under test. Disposable cluster only.
/// </summary>
public abstract class FlowModeTestBase : ExecutionTestBase
{
    protected const string Sales = BusinessFlows.SalesOutbound, Purchases = BusinessFlows.PurchaseInbound;
    protected FlowModePolicyService Policy = null!;
    protected FlowModePolicyManagementService PolicyMgmt = null!;
    protected CompanyAuditedTransactions Transactions = null!;

    /// <summary>Test stub of the evidence provider (the production composition has none, so a both-modes policy is refused there).</summary>
    protected sealed class AllowEvidence : IFlowModeEvidence { public Task<string?> RefusalAsync(CompanyAuditedWork work, string flow, CancellationToken ct) => Task.FromResult<string?>(null); }
    protected sealed class RefuseEvidence : IFlowModeEvidence { public Task<string?> RefusalAsync(CompanyAuditedWork work, string flow, CancellationToken ct) => Task.FromResult<string?>("probe not empty"); }

    protected async Task PrepareFlowMode(bool effect = false)
    {
        await Prepare0045(effect);
        Transactions = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Policy = new FlowModePolicyService(Resolver, Transactions, Clock, new AllowEvidence());   // the stub stands in for the AG-5 evidence mechanism that does not exist yet: both-modes policies are refused without it
        PolicyMgmt = new FlowModePolicyManagementService(Rbac, Policy);
    }

    protected static T V<T>(ConfigResult<T> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code} {string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}"); return r.Value!; }
    protected static void Refused<T>(ConfigResult<T> r, ConfigStatus status, string code) => Assert.Equal((status, code), (r.Status, r.Code));

    /// <summary>A policy version approved through the real lifecycle: drafted and submitted by Admin, approved by Approver (three different people are not needed: the approver differs from the creator, editor and submitter).</summary>
    protected async Task<FlowModePolicyView> Approved(string flow, bool direct, bool separate, string? ack = null)
    {
        var d = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(flow, direct, separate, "reason", direct && separate ? ack ?? "accepted: RR-1" : null)));
        var s = V(await Policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        return V(await Policy.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision));
    }

    protected async Task<FlowModeDraftView> Submitted(string flow, bool direct, bool separate)
    {
        var d = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(flow, direct, separate, "reason", direct && separate ? "accepted: RR-1" : null)));
        return V(await Policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
    }

    protected Task DeclareFlow(string flow, string docType = CommercialTestType.Name) =>
        Sql($"INSERT INTO {TF.Table} ({TF.DocType}, {TF.Flow}) VALUES ('{docType}', '{flow}')");

    protected Task<long> Count(string table) => Sql<long>($"SELECT count(*) FROM {table}");

    /// <summary>The refusal message of the commit-time guard when an approval is refused (the service lets the PostgreSQL exception through), or null when the approval committed.</summary>
    protected async Task<string?> ApproveRefusal(CommercialDocumentView d)
    {
        try { var r = await Docs.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision); return r.IsOk ? null : $"{r.Status}:{r.Code}"; }
        catch (Exception ex) { return (ex as PostgresException ?? ex.InnerException as PostgresException)?.MessageText ?? ex.Message; }
    }

    /// <summary>A transaction as the OWNER with a custom statement list, returning (SQLSTATE, message) of the failure; the marker is set by the caller through <see cref="Marker"/>.</summary>
    protected static string Marker(string flow, string value) => $"SELECT set_config('{FlowAnchorLock.MarkerPrefix}{flow}', '{value}', true)";

    private int holders;
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> FHolder(string[] permissions, ScopeKind scope, Guid? scopeId, Hasm.Infrastructure.Identity.UserRecord? existing = null)
    {
        var n = Interlocked.Increment(ref holders);
        var user = existing ?? await NewUser($"flowholder{n}");
        if (existing is null) Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"flowrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var A = SystemSchema.RoleAssignment.Table;
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {A} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    /// <summary>
    /// The approval of a submitted document by DIRECT SQL as the owner in ONE transaction (the CD row guard is switched off for that one UPDATE inside the transaction, as <c>SetRole</c> does; test-only, on the disposable
    /// database), so that the commit-time guards can be judged without the application's lock: the marker is set only when <paramref name="marker"/> is given, and the whole-line event that G5 needs is written too. Returns the
    /// SQLSTATE and message of the refusal at the immediate check, or (null, "") when everything held.
    /// </summary>
    private int rawNumbers;
    protected async Task<(string? State, string Message)> RawApprove(CommercialDocumentView doc, string? marker)
    {
        var lines = await SqlList<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc.Id}' ORDER BY {CL.LineNo}");
        var ev = Guid.NewGuid();
        var sqls = new List<string> { $"ALTER TABLE {CD.Table} DISABLE TRIGGER {CD.TrRow}" };
        if (marker is not null) sqls.Add(Marker(Sales, marker));
        sqls.Add($"UPDATE {CD.Table} SET {CD.Status} = 3, {CD.Revision} = {CD.Revision} + 1, {CDA.OfficialNumber} = 'RAW-{Interlocked.Increment(ref rawNumbers):0000}', {CDA.ApprovedBy} = '{Approver.Id}', {CDA.ApprovedAtUtc} = now(), {CDA.SealedAtUtc} = now(), {CDA.FiscalYearId} = (SELECT {FY.Id} FROM {FY.Table} LIMIT 1) WHERE {CD.Id} = '{doc.Id}'");
        sqls.Add(EventSql(ev, doc.Id, (int)doc.Mode, 1, await StockDoc(), lines.Count));
        for (var i = 0; i < lines.Count; i++) sqls.Add(EventLineSql(ev, i + 1, lines[i], (await Sql<decimal>($"SELECT {CL.Quantity} FROM {CL.Table} WHERE {CL.Id} = '{lines[i]}'")).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        sqls.Add("SET CONSTRAINTS ALL IMMEDIATE");
        sqls.Add($"ALTER TABLE {CD.Table} ENABLE TRIGGER {CD.TrRow}");
        return await TxAt(IsolationLevel.ReadCommitted, [.. sqls]);
    }

    /// <summary>The policy INSERT of an approved draft by direct SQL (the draft is first moved to approved by <paramref name="approver"/> in the same transaction), so each rule of G7a can be judged in isolation.</summary>
    protected async Task<(string? State, string Message)> RawPolicy(FlowModeDraftView draft, Guid approver, string? marker, int version, string? hash = null, Guid? audit = null, bool approveDraft = true)
    {
        var ts = "2026-06-15 10:00:00+00";
        var sqls = new List<string>();
        if (marker is not null) sqls.Add(Marker(draft.Flow, marker));
        if (approveDraft) sqls.Add($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{approver}', {Draft.DecidedAtUtc} = '{ts}', {Draft.UpdatedAtUtc} = now(), {Draft.Revision} = {Draft.Revision} + 1 WHERE {Draft.Id} = '{draft.Id}'");
        var h = hash ?? FlowModeContentHash.Compute(draft.Flow, version, draft.AllowDirect, draft.AllowSeparate, draft.Reason, draft.AcknowledgementText);
        sqls.Add($"INSERT INTO {Pol.Table} ({Pol.Id}, {Pol.Flow}, {Pol.Version}, {Pol.AllowDirect}, {Pol.AllowSeparate}, {Pol.Reason}, {Pol.AcknowledgementText}, {Pol.CreatedBy}, {Pol.LastEditedBy}, {Pol.SubmittedBy}, {Pol.SubmittedAtUtc}, {Pol.ApprovedBy}, {Pol.ApprovedAtUtc}, {Pol.DraftId}, {Pol.ContentHash}, {Pol.AuditEventId}) " +
            $"SELECT gen_random_uuid(), d.{Draft.Flow}, {version}, d.{Draft.AllowDirect}, d.{Draft.AllowSeparate}, d.{Draft.Reason}, d.{Draft.AcknowledgementText}, d.{Draft.CreatedBy}, d.{Draft.LastEditedBy}, d.{Draft.SubmittedBy}, d.{Draft.SubmittedAtUtc}, '{approver}', '{ts}', d.{Draft.Id}, '{h}', '{audit ?? Guid.NewGuid()}' FROM {Draft.Table} d WHERE d.{Draft.Id} = '{draft.Id}'");
        return await TxAt(IsolationLevel.ReadCommitted, [.. sqls]);
    }
}

/// <summary>The schema and the guards of migration 0048 by direct SQL as the owner (nobody can bypass them): the anchor, the type-flow table, the draft and the append-only policy with G7a. INERT: nothing is seeded but the two anchors.</summary>
public class FlowModeSchemaTests : FlowModeTestBase
{
    private const string Guard = "P0001";

    [PostgresFact]
    public async Task Provisioning_seeds_exactly_the_two_immutable_anchors_and_no_policy_draft_or_type_flow()
    {
        await PrepareFlowMode();
        Assert.Equal(["purchase_inbound", "sales_outbound"], await SqlList<string>($"SELECT {Anchor.Flow} FROM {Anchor.Table} ORDER BY {Anchor.Flow}"));
        Assert.Equal((0L, 0L, 0L), (await Count(TF.Table), await Count(Draft.Table), await Count(Pol.Table)));   // no seeded policy, no default mode, no activated type
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{Anchor.Table}' AND column_name NOT IN ('{Anchor.Flow}', '{Anchor.CreatedAtUtc}')"));   // the anchor carries no mode
        foreach (var sql in new[] { $"UPDATE {Anchor.Table} SET {Anchor.CreatedAtUtc} = now()", $"DELETE FROM {Anchor.Table}", $"INSERT INTO {Anchor.Table} ({Anchor.Flow}) VALUES ('sales_outbound')" })
            Assert.Equal(Guard, (await Tx(sql)).State);
        Assert.Contains((await Tx($"TRUNCATE {Anchor.Table}")).State, new[] { Guard, "0A000" });   // PostgreSQL refuses to truncate a table that foreign keys reference before the guard fires; either way it is refused
    }

    [PostgresFact]
    public async Task The_type_flow_table_is_append_only_and_the_runtime_role_can_neither_write_it_nor_change_the_anchor()
    {
        await PrepareFlowMode();
        await DeclareFlow(Sales);
        foreach (var sql in new[] { $"UPDATE {TF.Table} SET {TF.Flow} = '{Purchases}'", $"DELETE FROM {TF.Table}", $"TRUNCATE {TF.Table}" }) Assert.Equal(Guard, (await Tx(sql)).State);
        Assert.Equal("23505", (await Tx($"INSERT INTO {TF.Table} ({TF.DocType}, {TF.Flow}) VALUES ('{CommercialTestType.Name}', '{Purchases}')")).State);   // a type belongs to ONE flow, fixed once
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_runs_the_policy_lifecycle_and_the_anchor_lock_and_can_never_write_the_type_flow_the_anchor_or_a_policy_row_directly()
    {
        await PrepareFlowMode();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        // the whole lifecycle under the PRODUCTION grants: the FOR UPDATE lock needs the UPDATE privilege on the anchor, G7a reads the audit table, the draft and the documents
        var resolver = RealResolver();
        var svc = new FlowModePolicyService(resolver, new CompanyAuditedTransactions(resolver, Audit, Clock), Clock, new AllowEvidence());
        var d = V(await svc.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, true, "r", "accepted")));
        var s = V(await svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(1, V(await svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)).Version);
        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        await using (var who = new NpgsqlCommand("SELECT current_user::text", rt)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        async Task<string?> Try(string sql) { try { await using var c = new NpgsqlCommand(sql, rt); await c.ExecuteNonQueryAsync(); return null; } catch (PostgresException ex) { return ex.SqlState; } }
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"INSERT INTO {TF.Table} ({TF.DocType}, {TF.Flow}) VALUES ('x_type', '{Sales}')"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"UPDATE {TF.Table} SET {TF.Flow} = '{Sales}'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"INSERT INTO {Anchor.Table} ({Anchor.Flow}) VALUES ('sales_outbound')"));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try($"UPDATE {Anchor.Table} SET {Anchor.CreatedAtUtc} = now()"));   // UPDATE is held for the lock only: the guard refuses every actual update
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"DELETE FROM {Anchor.Table}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"UPDATE {Pol.Table} SET {Pol.Reason} = 'x'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"DELETE FROM {Pol.Table}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"DELETE FROM {Draft.Table}"));
        foreach (var table in new[] { Anchor.Table, TF.Table, Draft.Table, Pol.Table })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"TRUNCATE {table} CASCADE"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try($"ALTER TABLE {table} DISABLE TRIGGER USER"));
        }
        // a direct policy insert by the runtime role passes the table privilege but not G7a: no marker, no audit event (the guard is not bypassed by owning the INSERT grant)
        Assert.Equal(PostgresErrorCodes.RaiseException, await Try($"INSERT INTO {Pol.Table} ({Pol.Id}, {Pol.Flow}, {Pol.Version}, {Pol.AllowDirect}, {Pol.AllowSeparate}, {Pol.Reason}, {Pol.AcknowledgementText}, {Pol.CreatedBy}, {Pol.LastEditedBy}, {Pol.SubmittedBy}, {Pol.SubmittedAtUtc}, {Pol.ApprovedBy}, {Pol.ApprovedAtUtc}, {Pol.DraftId}, {Pol.ContentHash}, {Pol.AuditEventId}) " +
            $"VALUES (gen_random_uuid(), '{Sales}', 2, true, false, 'x', NULL, '{Admin.Id}', '{Admin.Id}', '{Admin.Id}', now(), '{Approver.Id}', now(), '{s.Id}', '{new string('a', 64)}', gen_random_uuid())"));
    }

    [PostgresFact]
    public async Task The_draft_guard_fences_revisions_freezes_identity_allows_only_the_lifecycle_and_never_deletes()
    {
        await PrepareFlowMode();
        var d = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "r", null)));
        Assert.Equal((FlowModeDraftStatus.Draft, 1L, Admin.Id), (d.Status, d.Revision, d.LastEditedBy));
        string Up(string set, long rev = 2) => $"UPDATE {Draft.Table} SET {set}, {Draft.Revision} = {rev} WHERE {Draft.Id} = '{d.Id}'";
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Reason} = 'z' WHERE {Draft.Id} = '{d.Id}'")).State);                       // no revision step
        Assert.Equal(Guard, (await Tx(Up($"{Draft.Flow} = '{Purchases}'"))).State);                                                                  // the flow never changes
        Assert.Equal(Guard, (await Tx(Up($"{Draft.CreatedBy} = '{Approver.Id}'"))).State);
        Assert.Equal(Guard, (await Tx(Up($"{Draft.Status} = 3, {Draft.SubmittedBy} = '{Admin.Id}', {Draft.SubmittedAtUtc} = now(), {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now()"))).State);   // draft -> approved skips the submit
        Assert.Equal(Guard, (await Tx($"DELETE FROM {Draft.Table}")).State);
        Assert.Contains((await Tx($"TRUNCATE {Draft.Table}")).State, new[] { Guard, "0A000" });   // referenced by the policy table: PostgreSQL itself refuses first
        Assert.Equal("23514", (await Tx(Up($"{Draft.AllowDirect} = false, {Draft.AllowSeparate} = false"))).State);                                  // at least one mode
        Assert.Equal("23514", (await Tx(Up($"{Draft.AcknowledgementText} = 'x'"))).State);                                                           // an acknowledgement only with both modes
        // the lifecycle, and the approver differs from the creator, the last editor and the submitter (D-206)
        var sub = V(await Policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        foreach (var same in new[] { Admin.Id })
            Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{same}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = {sub.Revision + 1} WHERE {Draft.Id} = '{d.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Reason} = 'edited after submit', {Draft.Revision} = {sub.Revision + 1} WHERE {Draft.Id} = '{d.Id}'")).State);   // only a draft is edited
        var sneaky = await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Reason} = 'changed while approving', {Draft.Revision} = {sub.Revision + 1} WHERE {Draft.Id} = '{d.Id}'");
        Assert.Equal((Guard, true), (sneaky.State, sneaky.Message.Contains("only a draft policy is edited")));   // the content of a submitted draft cannot change in the very step that approves it
        // the submitter and the submit time are frozen once submitted: the approving statement cannot rewrite them to dodge "the approver differs from the submitter" (review of PR 350, M1)
        var rewrite = await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.SubmittedBy} = '{Submitter.Id}', {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = {sub.Revision + 1} WHERE {Draft.Id} = '{d.Id}'");
        Assert.Equal((Guard, true), (rewrite.State, rewrite.Message.Contains("submitter of a policy draft never changes")));
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.SubmittedAtUtc} = now() + interval '1 day', {Draft.Status} = 4, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.DecisionReason} = 'x', {Draft.Revision} = {sub.Revision + 1} WHERE {Draft.Id} = '{d.Id}'")).State);
        // a decision cannot be written into a draft that is not decided (the 1 -> 2 step carries none)
        var d3 = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "r", null)));
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 2, {Draft.SubmittedBy} = '{Admin.Id}', {Draft.SubmittedAtUtc} = now(), {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = 2 WHERE {Draft.Id} = '{d3.Id}'")).State);
        // a whitespace-only reason is refused by the table too, not only by the service (L5)
        Assert.Equal("23514", (await Tx($"UPDATE {Draft.Table} SET {Draft.Reason} = '   ', {Draft.Revision} = 2 WHERE {Draft.Id} = '{d3.Id}'")).State);
        // a draft of both modes without an acknowledgement can still be cancelled (the CHECK demands it only from the submit on; review of PR 350, H1)
        var bothNoAck = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Purchases, true, true, "r", null)));
        Assert.Equal(FlowModeDraftStatus.Cancelled, V(await Policy.CancelAsync(Admin.Id, Company.Id, bothNoAck.Id, bothNoAck.Revision)).Status);
        var bothNoAck2 = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Purchases, true, true, "r", null)));
        Assert.Equal("23514", (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 2, {Draft.SubmittedBy} = '{Admin.Id}', {Draft.SubmittedAtUtc} = now(), {Draft.Revision} = 2 WHERE {Draft.Id} = '{bothNoAck2.Id}'")).State);   // submitting it without the acknowledgement stays refused by the table
        // a raw INSERT cannot create a draft that already has a submitter or a decision (L6)
        string RawDraft(string extraCols, string extraVals) => $"INSERT INTO {Draft.Table} ({Draft.Id}, {Draft.Flow}, {Draft.AllowDirect}, {Draft.AllowSeparate}, {Draft.Reason}, {Draft.Status}, {Draft.Revision}, {Draft.CreatedBy}, {Draft.CreatedAtUtc}, {Draft.LastEditedBy}, {Draft.UpdatedAtUtc}{extraCols}) VALUES (gen_random_uuid(), '{Sales}', true, false, 'r', 1, 1, '{Admin.Id}', now(), '{Admin.Id}', now(){extraVals})";
        Assert.Equal((null, ""), await Tx(RawDraft("", "")));
        Assert.Equal(Guard, (await Tx(RawDraft($", {Draft.SubmittedBy}, {Draft.SubmittedAtUtc}", $", '{Admin.Id}', now()"))).State);
        Assert.Equal(Guard, (await Tx(RawDraft($", {Draft.DecidedBy}, {Draft.DecidedAtUtc}", $", '{Approver.Id}', now()"))).State);
        Assert.Equal(Guard, (await Tx(RawDraft($", {Draft.DecisionReason}", ", 'x'"))).State);
        // a cancellation writes no decision and no submitter it never had (L7)
        var c1 = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "r", null)));
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 5, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = 2 WHERE {Draft.Id} = '{c1.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 5, {Draft.SubmittedBy} = '{Submitter.Id}', {Draft.SubmittedAtUtc} = now(), {Draft.Revision} = 2 WHERE {Draft.Id} = '{c1.Id}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 5, {Draft.DecisionReason} = 'x', {Draft.Revision} = 2 WHERE {Draft.Id} = '{c1.Id}'")).State);
        var c2 = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "r", null)));
        var c2s = V(await Policy.SubmitAsync(Admin.Id, Company.Id, c2.Id, c2.Revision));
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 5, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = {c2s.Revision + 1} WHERE {Draft.Id} = '{c2.Id}'")).State);
        // a rejection needs a real reason: spaces only are refused by the table (L8)
        Assert.Equal("23514", (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 4, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.DecisionReason} = '   ', {Draft.Revision} = {c2s.Revision + 1} WHERE {Draft.Id} = '{c2.Id}'")).State);
        Assert.Equal((null, ""), await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 4, {Draft.DecidedBy} = '{Approver.Id}', {Draft.DecidedAtUtc} = now(), {Draft.DecisionReason} = 'ok', {Draft.Revision} = {c2s.Revision + 1} WHERE {Draft.Id} = '{c2.Id}'"));
        // an editor other than the creator becomes the last editor and so cannot approve
        var d2 = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Purchases, true, false, "r", null)));
        var e2 = V(await Policy.UpdateDraftAsync(Submitter.Id, Company.Id, d2.Id, d2.Revision, new FlowModeDraftInput(Purchases, true, false, "edited", null)));
        Assert.Equal((Admin.Id, Submitter.Id), (e2.CreatedBy, e2.LastEditedBy));
        var s2 = V(await Policy.SubmitAsync(Admin.Id, Company.Id, e2.Id, e2.Revision));
        Refused(await Policy.ApproveAsync(Submitter.Id, Company.Id, s2.Id, s2.Revision), ConfigStatus.Conflict, "approver_not_independent");   // the service says it first ...
        Assert.Equal(Guard, (await Tx($"UPDATE {Draft.Table} SET {Draft.Status} = 3, {Draft.DecidedBy} = '{Submitter.Id}', {Draft.DecidedAtUtc} = now(), {Draft.Revision} = {s2.Revision + 1} WHERE {Draft.Id} = '{d2.Id}'")).State);   // ... and so does PostgreSQL
    }

    [PostgresFact]
    public async Task G7a_requires_the_update_marker_then_checks_contiguity_the_hash_the_approved_draft_and_the_audit_event()
    {
        await PrepareFlowMode();
        var d = await Submitted(Sales, true, true);
        // no marker, the share marker and a marker of another flow all refuse with the stable code, before anything else is read
        foreach (var marker in new string?[] { null, "share", "nope" })
            Assert.Equal("flow_anchor_not_locked", (await RawPolicy(d, Approver.Id, marker, 1)).Message);
        Assert.Equal(Guard, (await RawPolicy(d, Approver.Id, null, 1)).State);
        Assert.Contains("contiguous", (await RawPolicy(d, Approver.Id, "update", 2)).Message);                                                     // the first version is 1
        Assert.Contains("content hash", (await RawPolicy(d, Approver.Id, "update", 1, hash: new string('a', 64))).Message);
        Assert.Contains("content of its approved draft", (await RawPolicy(d, Approver.Id, "update", 1, approveDraft: false)).Message);          // the draft is still submitted
        Assert.Contains("approval audit event", (await RawPolicy(d, Approver.Id, "update", 1)).Message);                                          // a random audit event id
        Assert.Equal(FlowModeDraftStatus.Submitted, (await Policy.GetDraftAsync(Company.Id, d.Id))!.Status);   // every refusal rolled the draft back too
        Assert.Equal(0L, await Count(Pol.Table));
        // the real approval succeeds, takes version 1 and its row matches the draft
        var p = V(await Policy.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal((1, true, true, Approver.Id, d.Id), (p.Version, p.AllowDirect, p.AllowSeparate, p.ApprovedBy, p.DraftId));
        Assert.Equal(FlowModeContentHash.Compute(Sales, 1, true, true, "reason", "accepted: RR-1"), p.ContentHash);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {FlowModeAuditEvents.Approved} AND {Audit_.SubjectId} = '{p.Id}'"));
        // append-only
        foreach (var sql in new[] { $"UPDATE {Pol.Table} SET {Pol.Reason} = 'x'", $"DELETE FROM {Pol.Table}", $"TRUNCATE {Pol.Table}" }) Assert.Equal(Guard, (await Tx(sql)).State);
        // the next version must be 2 and a duplicate version is refused by the unique constraint
        var d2 = await Submitted(Sales, true, true);
        Assert.Contains("contiguous", (await RawPolicy(d2, Approver.Id, "update", 3)).Message);
        Assert.Contains("contiguous", (await RawPolicy(d2, Approver.Id, "update", 1)).Message);
    }

    [PostgresFact]
    public async Task The_checks_of_the_policy_row_itself_acknowledgement_for_both_modes_and_an_independent_approver()
    {
        await PrepareFlowMode();
        // service level: both modes need the acknowledgement at submit; one mode takes none
        var both = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, true, "r", null)));
        var refused = await Policy.SubmitAsync(Admin.Id, Company.Id, both.Id, both.Revision);
        Assert.Equal((ConfigStatus.Invalid, "acknowledgementText", "acknowledgement_required"), (refused.Status, refused.Fields![0].Field, refused.Fields[0].Code));
        var one = await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "r", "not allowed here"));
        Assert.Equal("only_when_both_modes", one.Fields![0].Code);
        Assert.Equal("at_least_one_mode", (await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, false, false, "r", null))).Fields![0].Code);
        Assert.Equal("unknown_flow", (await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput("payroll", true, false, "r", null))).Fields![0].Code);
        Assert.Equal("required", (await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "  ", null))).Fields![0].Code);
        // PostgreSQL: a policy row of both modes without an acknowledgement, and an approver equal to the creator, are refused by the table's own checks
        var withAck = V(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, both.Id, both.Revision, new FlowModeDraftInput(Sales, true, true, "r", "accepted")));
        var sub = V(await Policy.SubmitAsync(Admin.Id, Company.Id, withAck.Id, withAck.Revision));
        var self = await RawPolicy(sub, Admin.Id, "update", 1);   // approved by the creator: the DRAFT guard refuses first
        Assert.Equal(Guard, self.State);
        Assert.Equal(0L, await Count(Pol.Table));
    }
}

/// <summary>The lifecycle through the services, the audit events, the stable refusals and the RBAC of the management service.</summary>
public class FlowModeLifecycleTests : FlowModeTestBase
{
    [PostgresFact]
    public async Task A_policy_is_drafted_edited_submitted_approved_audited_and_the_flow_is_then_activated_for_that_company_only()
    {
        await PrepareFlowMode();
        Assert.Null(await Policy.EffectiveAsync(Company.Id, Sales));                                                               // no policy: NOT ACTIVATED, no default
        var d = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, false, true, "  separate only  ", null)));
        Assert.Equal(("separate only", FlowModeDraftStatus.Draft), (d.Reason, d.Status));
        Refused(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, null, new FlowModeDraftInput(Sales, false, true, "x", null)), ConfigStatus.PreconditionRequired, "precondition_required");
        Refused(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, 9, new FlowModeDraftInput(Sales, false, true, "x", null)), ConfigStatus.PreconditionFailed, "revision_conflict");
        Refused(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, d.Revision, new FlowModeDraftInput(Purchases, false, true, "x", null)), ConfigStatus.Invalid, "validation_failed");   // the flow cannot change
        var e = V(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, d.Id, d.Revision, new FlowModeDraftInput(Sales, true, true, "both", "I accept the residual risk")));
        Assert.Equal((2L, true, true), (e.Revision, e.AllowDirect, e.AllowSeparate));
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, e.Id, e.Revision), ConfigStatus.Conflict, "flow_mode_draft_not_submitted");   // a draft is not approved
        var s = V(await Policy.SubmitAsync(Submitter.Id, Company.Id, e.Id, e.Revision));
        Assert.Equal((FlowModeDraftStatus.Submitted, Submitter.Id), (s.Status, s.SubmittedBy));
        Refused(await Policy.UpdateDraftAsync(Admin.Id, Company.Id, s.Id, s.Revision, new FlowModeDraftInput(Sales, true, true, "x", "y")), ConfigStatus.Conflict, "flow_mode_draft_not_editable");
        Refused(await Policy.ApproveAsync(Admin.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "approver_not_independent");        // the creator
        Refused(await Policy.ApproveAsync(Submitter.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "approver_not_independent");     // the submitter
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision + 5), ConfigStatus.PreconditionFailed, "revision_conflict");
        var p = V(await Policy.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision));
        Assert.Equal((Sales, 1, "both", "I accept the residual risk"), (p.Flow, p.Version, p.Reason, p.AcknowledgementText));
        Assert.Equal(p.Id, (await Policy.EffectiveAsync(Company.Id, Sales))!.Id);
        Assert.Null(await Policy.EffectiveAsync(Company.Id, Purchases));                                                           // the other flow stays not activated
        Assert.Equal(FlowModeDraftStatus.Approved, (await Policy.GetDraftAsync(Company.Id, s.Id))!.Status);
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision + 1), ConfigStatus.Conflict, "flow_mode_draft_not_submitted");   // an approved draft cannot be approved again
        // audit: one event per step, none for a refusal
        Assert.Equal((1L, 1L, 1L, 1L), (await Events(FlowModeAuditEvents.Drafted), await Events(FlowModeAuditEvents.Edited), await Events(FlowModeAuditEvents.Submitted), await Events(FlowModeAuditEvents.Approved)));
        // reject and cancel keep the draft, with a reason, and approve nothing
        var r = await Submitted(Purchases, true, false);
        Refused(await Policy.RejectAsync(Approver.Id, Company.Id, r.Id, r.Revision, "  "), ConfigStatus.Invalid, "validation_failed");
        var rej = V(await Policy.RejectAsync(Approver.Id, Company.Id, r.Id, r.Revision, "not now"));
        Assert.Equal((FlowModeDraftStatus.Rejected, "not now", Approver.Id), (rej.Status, rej.DecisionReason, rej.DecidedBy));
        var c = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Purchases, true, false, "later", null)));
        Assert.Equal(FlowModeDraftStatus.Cancelled, V(await Policy.CancelAsync(Admin.Id, Company.Id, c.Id, c.Revision)).Status);
        Assert.Null(await Policy.EffectiveAsync(Company.Id, Purchases));
        Assert.Equal((1L, 1L), (await Events(FlowModeAuditEvents.Rejected), await Events(FlowModeAuditEvents.Cancelled)));
        Assert.Equal(1L, await Count(Pol.Table));
    }

    [PostgresFact]
    public async Task A_policy_that_allows_both_modes_is_refused_at_submit_and_at_approval_until_the_evidence_mechanism_exists_and_single_modes_are_unaffected()
    {
        await PrepareFlowMode();
        var prod = new FlowModePolicyService(Resolver, Transactions, Clock);                          // the production composition: no evidence provider
        var refusing = new FlowModePolicyService(Resolver, Transactions, Clock, new RefuseEvidence());   // a provider whose probes are not empty
        var both = new FlowModeDraftInput(Sales, true, true, "both", "accepted: RR-1");
        var d = V(await prod.CreateDraftAsync(Admin.Id, Company.Id, both));                          // a draft may be written (and cancelled)
        Refused(await prod.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision), ConfigStatus.Conflict, "both_modes_requires_reconciliation_evidence");
        Refused(await refusing.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision), ConfigStatus.Conflict, "both_modes_requires_reconciliation_evidence");
        Assert.Equal(FlowModeDraftStatus.Draft, (await prod.GetDraftAsync(Company.Id, d.Id))!.Status);   // nothing moved
        // a submitted both-modes draft (submitted while a provider vouched) is still refused at the approval by a service without the evidence
        var s = V(await Policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Refused(await prod.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "both_modes_requires_reconciliation_evidence");
        Refused(await refusing.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Conflict, "both_modes_requires_reconciliation_evidence");
        Assert.Equal((0L, FlowModeDraftStatus.Submitted), (await Count(Pol.Table), (await prod.GetDraftAsync(Company.Id, s.Id))!.Status));   // no row, no half approval
        Assert.Equal(FlowModeDraftStatus.Cancelled, V(await prod.CancelAsync(Admin.Id, Company.Id, s.Id, s.Revision)).Status);
        // one mode is unaffected by the refusal, with or without a provider
        var one = V(await prod.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "direct", null)));
        var oneSub = V(await prod.SubmitAsync(Admin.Id, Company.Id, one.Id, one.Revision));
        Assert.Equal(1, V(await prod.ApproveAsync(Approver.Id, Company.Id, oneSub.Id, oneSub.Revision)).Version);
        var other = V(await refusing.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Purchases, false, true, "separate", null)));
        var otherSub = V(await refusing.SubmitAsync(Admin.Id, Company.Id, other.Id, other.Revision));
        Assert.Equal(1, V(await refusing.ApproveAsync(Approver.Id, Company.Id, otherSub.Id, otherSub.Revision)).Version);
    }

    [PostgresFact]
    public async Task The_management_service_needs_the_flow_mode_permissions_which_no_role_holds_by_default()
    {
        await PrepareFlowMode();
        var nobody = await FHolder([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null);
        var viewer = await FHolder([PermissionCatalog.Codes.FlowModeView], ScopeKind.Company, null);
        var maker = await FHolder([PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure], ScopeKind.Company, null);
        var checker = await FHolder([PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeApprove], ScopeKind.Company, null);
        var input = new FlowModeDraftInput(Sales, true, false, "r", null);
        Refused(await PolicyMgmt.CreateDraftAsync(Admin.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");                // the Company Administrator preset holds none of them
        Refused(await PolicyMgmt.CreateDraftAsync(nobody.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.CreateDraftAsync(viewer.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.CreateDraftAsync(checker.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");
        var d = V(await PolicyMgmt.CreateDraftAsync(maker.Id, Company.Id, input));
        Refused(await PolicyMgmt.UpdateDraftAsync(checker.Id, Company.Id, d.Id, d.Revision, input), ConfigStatus.Forbidden, "forbidden");
        var s = V(await PolicyMgmt.SubmitAsync(maker.Id, Company.Id, d.Id, d.Revision));
        Refused(await PolicyMgmt.ApproveAsync(maker.Id, Company.Id, s.Id, s.Revision), ConfigStatus.Forbidden, "forbidden");        // configure is not approve
        Refused(await PolicyMgmt.RejectAsync(maker.Id, Company.Id, s.Id, s.Revision, "x"), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.ListDraftsAsync(nobody.Id, Company.Id, null, null), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.ListPoliciesAsync(nobody.Id, Company.Id, null), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.EffectiveAsync(nobody.Id, Company.Id, Sales), ConfigStatus.Forbidden, "forbidden");
        Refused(await PolicyMgmt.EffectiveAsync(viewer.Id, Company.Id, Sales), ConfigStatus.NotFound, "flow_not_activated");
        Refused(await PolicyMgmt.EffectiveAsync(viewer.Id, Company.Id, "payroll"), ConfigStatus.Invalid, "validation_failed");
        var p = V(await PolicyMgmt.ApproveAsync(checker.Id, Company.Id, s.Id, s.Revision));
        Assert.Equal(p.Id, V(await PolicyMgmt.EffectiveAsync(viewer.Id, Company.Id, Sales)).Id);
        Assert.Single(V(await PolicyMgmt.ListPoliciesAsync(viewer.Id, Company.Id, Sales)));
        Assert.Contains(V(await PolicyMgmt.ListDraftsAsync(viewer.Id, Company.Id, Sales, "approved")), x => x.Id == d.Id);
        Refused(await PolicyMgmt.GetDraftAsync(viewer.Id, Company.Id, Guid.NewGuid()), ConfigStatus.NotFound, "flow_mode_draft_not_found");
    }
}

/// <summary>
/// The policy against DOCUMENTS (G7b, the early check at submit, the change rule of G7a). A type is judged only once its flow is declared (owner SQL here); production declares none, so nothing changes for any existing type
/// (the test with a policy but no flow row, and every other suite of this assembly, pin that). Documents are created, given their role and submitted BEFORE the flow is declared.
/// </summary>
public class FlowModeEnforcementTests : FlowModeTestBase
{
    private int keys;
    private async Task<ConfigResult<CommercialDocumentView>> CreateOnly(int mode, int role, decimal qty = 1m)
    {
        var d = V(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, mode, null, $"g7-key-{Interlocked.Increment(ref keys):00000}", [new CommercialLineInput(Item, Unit, qty, W1)])));
        if (role != 0) await SetRole(d.Id, role);
        return ConfigResult<CommercialDocumentView>.Ok(d);
    }

    [PostgresFact]
    public async Task Without_a_flow_row_no_document_is_judged_whatever_the_policy_says_and_the_old_behaviour_is_unchanged()
    {
        await PrepareFlowMode(effect: true);
        var before = await SubmittedWithRole(1, 1, (Item, Unit, 1m));
        Assert.Null(await ApproveRefusal(before));                                                  // no policy at all, type has no flow: approved exactly as before
        await Approved(Sales, false, true);                                                         // a separate-only policy exists, yet a direct document of an undeclared type is not judged
        var after = await SubmittedWithRole(1, 1, (Item, Unit, 1m));                                // the early check at submit does not judge it either
        Assert.Null(await ApproveRefusal(after));
        Assert.Equal(0L, await Count(TF.Table));
        Assert.Null(await FlowAnchorLock.FlowOfTypeAsync(await OpenOwner(), null, CommercialTestType.Name));
    }

    private async Task<NpgsqlConnection> OpenOwner() { var c = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await c.OpenAsync(); return c; }

    [PostgresFact]
    public async Task G7b_refuses_a_flow_document_without_a_policy_or_with_a_policy_that_excludes_its_mode_and_the_change_rule_guards_the_open_documents()
    {
        await PrepareFlowMode(effect: true);
        var a = await SubmittedWithRole(1, 1, (Item, Unit, 1m)); var b = await SubmittedWithRole(1, 1, (Item, Unit, 1m)); var c = await SubmittedWithRole(1, 1, (Item, Unit, 1m)); var d = await SubmittedWithRole(1, 1, (Item, Unit, 1m));
        await DeclareFlow(Sales);
        Assert.Equal("Conflict:flow_mode_policy_missing", await ApproveRefusal(a));                          // the flow is not activated: no policy, no default
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{a.Id}'"));   // nothing committed: still submitted, no event, no stock movement
        Assert.Equal(0L, await Sql<long>("SELECT count(*) FROM " + Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent.Table));
        await Approved(Sales, false, true);                                                         // v1: separate only
        Assert.Equal("Conflict:mode_not_allowed_by_company_policy", await ApproveRefusal(b));
        await Approved(Sales, true, true);                                                          // v2: both (widening is allowed with open documents)
        Assert.Null(await ApproveRefusal(c));                                                       // approved under the version current at its commit
        // narrowing to separate only while open direct documents (a, b, d) exist is refused, and nothing changes
        var narrow = await Submitted(Sales, false, true);
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, narrow.Id, narrow.Revision), ConfigStatus.Conflict, "flow_mode_change_refused_open_documents");
        Assert.Equal(2, (await Policy.EffectiveAsync(Company.Id, Sales))!.Version);
        Assert.Equal(FlowModeDraftStatus.Submitted, (await Policy.GetDraftAsync(Company.Id, narrow.Id))!.Status);   // the refusal rolled the draft's approval back
        foreach (var open in new[] { a, b, d }) V(await Docs.CancelAsync(Admin.Id, Company.Id, open.Id, open.Revision, "no longer needed"));
        var v3 = V(await Policy.ApproveAsync(Approver.Id, Company.Id, narrow.Id, narrow.Revision));    // the approved direct document c is settled, nothing is open: allowed
        Assert.Equal((3, false, true), (v3.Version, v3.AllowDirect, v3.AllowSeparate));
        // a document approved before the change is never re-judged; a new direct document is refused at submit (early) and cannot be approved
        Assert.Equal((short)3, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{c.Id}'"));
        var late = V(await CreateOnly(1, 1));
        Refused(await Docs.SubmitAsync(Submitter.Id, Company.Id, late.Id, late.Revision), ConfigStatus.Conflict, "mode_not_allowed_by_company_policy");
        Assert.Equal((short)1, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{late.Id}'"));
    }

    [PostgresFact]
    public async Task The_early_check_at_submit_refuses_a_flow_document_without_a_policy_and_judges_no_role_0_document()
    {
        await PrepareFlowMode(effect: true);
        await DeclareFlow(Sales);
        var flowDoc = V(await CreateOnly(1, 1));
        Refused(await Docs.SubmitAsync(Submitter.Id, Company.Id, flowDoc.Id, flowDoc.Revision), ConfigStatus.Conflict, "flow_mode_policy_missing");
        var plain = V(await CreateOnly(1, 0));
        Assert.Equal(CommercialStatus.Submitted, V(await Docs.SubmitAsync(Submitter.Id, Company.Id, plain.Id, plain.Revision)).Status);   // role 0 (an order, a quote): never judged
        await Approved(Sales, true, false);
        Assert.Equal(CommercialStatus.Submitted, V(await Docs.SubmitAsync(Submitter.Id, Company.Id, flowDoc.Id, flowDoc.Revision)).Status);
        var sep = V(await CreateOnly(2, 2));
        Refused(await Docs.SubmitAsync(Submitter.Id, Company.Id, sep.Id, sep.Revision), ConfigStatus.Conflict, "mode_not_allowed_by_company_policy");   // a delivery needs the separate mode
    }

    [PostgresFact]
    public async Task G7b_reads_the_marker_first_and_refuses_an_approval_made_without_the_application_lock_in_either_mode()
    {
        await PrepareFlowMode(effect: true);
        var direct = await SubmittedWithRole(1, 1, (Item, Unit, 1m));
        var delivery = await SubmittedWithRole(2, 2, (Item, Unit, 1m));
        await DeclareFlow(Sales);
        // NO policy at all and no marker: the marker is judged FIRST (the stable code, not "no policy")
        Assert.Equal("flow_anchor_not_locked", (await RawApprove(direct, null)).Message);
        Assert.Equal("flow_anchor_not_locked", (await RawApprove(direct, "nope")).Message);
        Assert.Equal("flow_mode_policy_missing", (await RawApprove(direct, "share")).Message);         // with the marker the policy is read: none
        await Approved(Sales, true, false);                                                           // direct only
        Assert.Equal("flow_anchor_not_locked", (await RawApprove(direct, null)).Message);             // a policy does not excuse the missing lock
        Assert.Equal("mode_not_allowed_by_company_policy", (await RawApprove(delivery, "share")).Message);   // the separate branch of G7b
        Assert.Equal((null, ""), await RawApprove(direct, "share"));                                  // the direct branch, with the share marker
        Assert.Equal((short)3, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{direct.Id}'"));
        Assert.Equal((short)2, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{delivery.Id}'"));
        await Approved(Sales, true, true);
        Assert.Equal((null, ""), await RawApprove(delivery, "update"));                               // both modes: the delivery is allowed (and the update marker is enough for G7b)
    }

    [PostgresFact]
    public async Task The_change_rule_counts_an_approved_delivery_with_a_quantity_not_yet_invoiced_until_it_is_fully_covered()
    {
        await PrepareFlowMode();
        var delivery = await Approved(2, 2, (Item, Unit, 10m));      // approved, then given the role: a delivery (role 2, separate mode) with 10 delivered
        await Execute(delivery);                                      // its whole-line event: 10 delivered (E = 10)
        var invoice = await Approved(2, 1, (Item, Unit, 10m));       // a separate-mode invoice (role 1)
        await DeclareFlow(Sales);
        await Approved(Sales, true, true);
        var removeSeparate = await Submitted(Sales, true, false);
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, removeSeparate.Id, removeSeparate.Revision), ConfigStatus.Conflict, "flow_mode_change_refused_open_documents");   // 10 delivered, 0 invoiced
        Assert.Equal((null, ""), await Link(delivery, invoice, 2, "6"));
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, removeSeparate.Id, removeSeparate.Revision), ConfigStatus.Conflict, "flow_mode_change_refused_open_documents");   // 4 still open
        Assert.Equal((null, ""), await Link(delivery, await Approved(2, 1, (Item, Unit, 10m)), 2, "4"));
        var v = V(await Policy.ApproveAsync(Approver.Id, Company.Id, removeSeparate.Id, removeSeparate.Revision));   // fully invoiced: nothing open
        Assert.Equal((2, true, false), (v.Version, v.AllowDirect, v.AllowSeparate));
    }

    [PostgresFact]
    public async Task An_open_return_of_the_flow_blocks_every_narrowing_until_it_is_cancelled()
    {
        await PrepareFlowMode();
        await DeclareFlow(Sales);
        var v1 = await Approved(Sales, true, true);
        var ret = V(await CreateOnlyType(1, 3));                                                    // a return (role 3) draft of the flow, whatever its mode
        var narrow = await Submitted(Sales, true, false);
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, narrow.Id, narrow.Revision), ConfigStatus.Conflict, "flow_mode_change_refused_open_documents");
        V(await Docs.CancelAsync(Admin.Id, Company.Id, ret.Id, ret.Revision, "x"));
        Assert.Equal((v1.Version + 1, true, false), (V(await Policy.ApproveAsync(Approver.Id, Company.Id, narrow.Id, narrow.Revision)) is var p ? (p.Version, p.AllowDirect, p.AllowSeparate) : default));
    }

    private async Task<ConfigResult<CommercialDocumentView>> CreateOnlyType(int mode, int role)
    {
        var d = V(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, mode, null, $"g7r-key-{Interlocked.Increment(ref keys):00000}", [new CommercialLineInput(Item, Unit, 1m, W1)])));
        await SetRole(d.Id, role);
        return ConfigResult<CommercialDocumentView>.Ok(d);
    }
}

/// <summary>The single lock entry: marker semantics, subtransactions, reused connections, the audit rule and the blocking between a share and an update request.</summary>
public class FlowModeLockTests : FlowModeTestBase
{
    private static async Task<string?> MarkerValue(CompanyAuditedWork work, string flow)
    {
        await using var c = new NpgsqlCommand($"SELECT current_setting('{FlowAnchorLock.MarkerPrefix}{flow}', true)", work.Connection, work.Transaction);
        return await c.ExecuteScalarAsync() as string;
    }

    private Task Audited(Func<CompanyAuditedWork, Task> body) => Transactions.ExecuteAsync(Company.Id, async work =>
    {
        await body(work);
        await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: Guid.NewGuid(), Detail: "lock test"));
    });

    [PostgresFact]
    public async Task The_lock_statement_takes_the_row_and_sets_the_marker_per_flow_and_mode_and_refuses_a_request_after_the_audit_lock()
    {
        await PrepareFlowMode();
        await Audited(async work =>
        {
            Assert.True(string.IsNullOrEmpty(await MarkerValue(work, Sales)));
            await FlowAnchorLock.LockAsync(work, Sales, FlowAnchorMode.Share);
            Assert.Equal(("share", true), (await MarkerValue(work, Sales), string.IsNullOrEmpty(await MarkerValue(work, Purchases))));   // the marker is per flow
            await FlowAnchorLock.LockAsync(work, Purchases, FlowAnchorMode.Update);
            Assert.Equal("update", await MarkerValue(work, Purchases));
        });
        Assert.Equal("unknown_flow", (await Assert.ThrowsAsync<FlowAnchorLockException>(() => Audited(work => FlowAnchorLock.LockAsync(work, "payroll", FlowAnchorMode.Share)))).Code);
        // the testable rule: the anchor is never requested after the audit advisory lock has been taken (the first audit append)
        var ex = await Assert.ThrowsAsync<FlowAnchorLockException>(() => Transactions.ExecuteAsync(Company.Id, async work =>
        {
            await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: Guid.NewGuid(), Detail: "first"));
            await FlowAnchorLock.LockAsync(work, Sales, FlowAnchorMode.Share);
        }));
        Assert.Equal("flow_anchor_requested_after_audit", ex.Code);
        Assert.Equal(1L, await Events(FlowModeAuditEvents.Edited));   // only the first successful transaction committed; the refused one rolled back
    }

    [PostgresFact]
    public async Task A_rolled_back_savepoint_reverts_the_marker_and_the_next_transaction_on_a_reused_connection_starts_without_one()
    {
        await PrepareFlowMode();
        await Audited(async work =>
        {
            await work.Transaction.SaveAsync("sp");
            await FlowAnchorLock.LockAsync(work, Sales, FlowAnchorMode.Update);
            Assert.Equal("update", await MarkerValue(work, Sales));
            await work.Transaction.RollbackAsync("sp");
            Assert.True(string.IsNullOrEmpty(await MarkerValue(work, Sales)));   // the marker is reverted with the savepoint, like the row lock
            await FlowAnchorLock.LockAsync(work, Sales, FlowAnchorMode.Share);    // and the lock can be taken again
            Assert.Equal("share", await MarkerValue(work, Sales));
        });
        // ONE connection, two transactions: the marker never survives the transaction that set it (set_config is transaction-local)
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using (var tx1 = await conn.BeginTransactionAsync())
        {
            await using (var c = new NpgsqlCommand(Marker(Sales, "update"), conn, tx1)) await c.ExecuteScalarAsync();
            await tx1.CommitAsync();
        }
        await using (var tx2 = await conn.BeginTransactionAsync())
        {
            await using var c = new NpgsqlCommand($"SELECT COALESCE(current_setting('{FlowAnchorLock.MarkerPrefix}{Sales}', true), '')", conn, tx2);
            Assert.Equal("", await c.ExecuteScalarAsync() as string);   // '' (not NULL) after a previous transaction of the same session: the guards compare by equality, so this still refuses
            await tx2.RollbackAsync();
        }
        var d = await Submitted(Sales, true, false);
        Assert.Equal("flow_anchor_not_locked", (await RawPolicy(d, Approver.Id, null, 1)).Message);   // no marker in this fresh transaction
    }

    [PostgresFact]
    public async Task A_share_request_of_a_document_approval_blocks_a_policy_approval_until_it_ends()
    {
        await PrepareFlowMode();
        var submitted = await Submitted(Sales, true, false);
        var held = new TaskCompletionSource(); var release = new TaskCompletionSource(); var taken = new TaskCompletionSource();
        var holder = Transactions.ExecuteAsync(Company.Id, async work =>
        {
            await FlowAnchorLock.LockAsync(work, Sales, FlowAnchorMode.Share);   // a flow document's approval holds the share lock until it commits
            taken.SetResult();
            await release.Task;
            await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: Guid.NewGuid(), Detail: "holder"));
            held.SetResult();
        });
        await taken.Task;
        var approve = Policy.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision);
        Assert.NotSame(approve, await Task.WhenAny(approve, Task.Delay(1500)));   // the update request waits for the share holder (a narrowing cannot slip between a document's check and its approval)
        release.SetResult();
        await holder;
        Assert.Equal(1, V(await approve).Version);
        // another flow is not blocked: the lock is per flow
        var other = await Submitted(Purchases, true, false);
        Assert.Equal(1, (await Approved(Purchases, true, false)).Version);
        Assert.Equal(FlowModeDraftStatus.Submitted, (await Policy.GetDraftAsync(Company.Id, other.Id))!.Status);
    }
}

/// <summary>AG-9: the 16-way concurrency tests of the policy against documents and against itself. No 40P01, no lost or duplicate version, every approved document judged against the version current at its commit.</summary>
public class FlowModeConcurrencyTests : FlowModeTestBase
{
    [PostgresFact]
    public async Task Sixteen_concurrent_policy_approvals_of_one_flow_take_contiguous_unique_versions_without_a_deadlock()
    {
        await PrepareFlowMode();
        var drafts = new List<FlowModeDraftView>();
        for (var i = 0; i < 16; i++) drafts.Add(await Submitted(Sales, true, false));
        var results = await Task.WhenAll(drafts.Select(d => Task.Run(() => Policy.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision))));
        Assert.All(results, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        Assert.Equal(Enumerable.Range(1, 16), results.Select(r => r.Value!.Version).Order());
        Assert.Equal(Enumerable.Range(1, 16).Select(i => (long)i), await SqlList<long>($"SELECT {Pol.Version}::bigint FROM {Pol.Table} WHERE {Pol.Flow} = '{Sales}' ORDER BY {Pol.Version}"));
        Assert.Equal(16L, await Events(FlowModeAuditEvents.Approved));
    }

    [PostgresFact]
    public async Task Eight_document_approvals_race_eight_policy_approvals_of_the_same_flow_in_both_start_orders()
    {
        await PrepareFlowMode(effect: true);
        var docs = new List<CommercialDocumentView>();
        for (var i = 0; i < 8; i++) docs.Add(await SubmittedWithRole(1, 1, (Item, Unit, 1m)));
        await DeclareFlow(Sales);
        await Approved(Sales, true, true);
        var drafts = new List<FlowModeDraftView>();
        for (var i = 0; i < 8; i++) drafts.Add(await Submitted(Sales, true, true));   // re-affirm "both": never a narrowing, so every approval must succeed
        var go = new TaskCompletionSource();
        var docTasks = docs.Select(d => Task.Run(async () => { await go.Task; return await ApproveRefusal(d); })).ToList();
        var polTasks = drafts.Select(d => Task.Run(async () => { await go.Task; return await Policy.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision); })).ToList();
        var order = docTasks.Cast<Task>().Concat(polTasks).ToList();
        go.SetResult();
        await Task.WhenAll(order);
        Assert.All(docTasks, t => Assert.Null(t.Result));
        Assert.All(polTasks, t => Assert.True(t.Result.IsOk, $"{t.Result.Status} {t.Result.Code}"));
        Assert.Equal(Enumerable.Range(2, 8), polTasks.Select(t => t.Result.Value!.Version).Order());
        Assert.Equal(8L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3 AND {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole.PhysicalRole} = 1"));
        // the other start order: policy approvals launched first, then the document approvals, all released together
        var docs2 = new List<CommercialDocumentView>();
        for (var i = 0; i < 8; i++) docs2.Add(await SubmittedWithRole(1, 1, (Item, Unit, 1m)));   // the policy is "both": the early check at submit passes
        var more = new List<FlowModeDraftView>();
        for (var i = 0; i < 8; i++) more.Add(await Submitted(Sales, true, true));
        var go2 = new TaskCompletionSource();
        var polFirst = more.Select(d => Task.Run(async () => { await go2.Task; return await Policy.ApproveAsync(Approver.Id, Company.Id, d.Id, d.Revision); })).ToList();
        var docsAfter = docs2.Select(d => Task.Run(async () => { await go2.Task; return await ApproveRefusal(d); })).ToList();
        go2.SetResult();
        await Task.WhenAll(polFirst.Cast<Task>().Concat(docsAfter));
        Assert.All(polFirst, t => Assert.True(t.Result.IsOk, $"{t.Result.Status} {t.Result.Code}"));
        Assert.All(docsAfter, t => Assert.Null(t.Result));
        Assert.Equal(Enumerable.Range(10, 8), polFirst.Select(t => t.Result.Value!.Version).Order());
        Assert.Equal(16L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3 AND {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole.PhysicalRole} = 1"));
    }

    [PostgresFact]
    public async Task A_narrowing_racing_document_approvals_either_is_refused_for_the_open_documents_or_follows_every_approval_and_no_document_is_approved_after_it()
    {
        await PrepareFlowMode(effect: true);
        for (var round = 0; round < 3; round++)
        {
            var docs = new List<CommercialDocumentView>();
            for (var i = 0; i < 6; i++) docs.Add(await SubmittedWithRole(1, 1, (Item, Unit, 1m)));
            if (round == 0) { await DeclareFlow(Sales); }
            var widen = await Submitted(Sales, true, true);
            V(await Policy.ApproveAsync(Approver.Id, Company.Id, widen.Id, widen.Revision));
            var narrow = await Submitted(Sales, false, true);
            var priorApproved = await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3");
            var go = new TaskCompletionSource();
            var docTasks = docs.Select(d => Task.Run(async () => { await go.Task; return await ApproveRefusal(d); })).ToList();
            var narrowTask = Task.Run(async () => { await go.Task; return await Policy.ApproveAsync(Approver.Id, Company.Id, narrow.Id, narrow.Revision); });
            go.SetResult();
            await Task.WhenAll(docTasks.Cast<Task>().Append(narrowTask));
            var narrowed = narrowTask.Result.IsOk;
            if (!narrowed) Assert.Equal((ConfigStatus.Conflict, "flow_mode_change_refused_open_documents"), (narrowTask.Result.Status, narrowTask.Result.Code));   // refused: documents were still open at its read
            else Assert.All(docTasks, t => Assert.Null(t.Result));                                                                                           // allowed only when every document had been approved before it
            Assert.All(docTasks, t => Assert.True(t.Result is null || t.Result == "Conflict:mode_not_allowed_by_company_policy", t.Result));
            // every document is either approved or refused cleanly; no document is approved against a policy that excludes its mode
            var approvedNow = await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3");
            var latest = await Policy.EffectiveAsync(Company.Id, Sales);
            if (latest is { AllowDirect: false }) Assert.True(docTasks.All(t => t.Result is null), "a narrowing committed while a document was refused (still open)");
            Assert.Equal(docTasks.Count(t => t.Result is null), (int)(approvedNow - priorApproved));   // exactly the approvals that reported success are committed
            // restore the next round's start: widen again (allowed) and cancel what is left open
            foreach (var d in docs) if (await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{d.Id}'") == 2) V(await Docs.CancelAsync(Admin.Id, Company.Id, d.Id, d.Revision, "round over"));
            var back = await Submitted(Sales, true, true);
            V(await Policy.ApproveAsync(Approver.Id, Company.Id, back.Id, back.Revision));
            Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 2"));
        }
    }
}
