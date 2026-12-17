using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// CLOUD-OPS-1 C07 (REQUEST-004): <c>migrate-database --database &lt;trial name&gt; --kind system|company --update-id &lt;id&gt;</c>, the database-explicit migration mode of the NEW tool for ONE disposable trial copy (D-173 check 4). It uses the approved
/// migration path only (<c>MigrationRunner</c> with the embedded scripts; no SQL here). RESTRICTED to owned trial databases: it refuses (before connecting to the target) a name that is not exactly <c>hupdt</c> + the first ten characters of the update id + 20 lower-case hex digits,
/// a database that does not exist, and a database whose ownership mark is not THIS update's (the parent marks the copy right after the streamed copy). A live database, a pre-update copy (<c>hupdc</c>) or a retained one (<c>hupdx</c>) can therefore never be migrated through it.
/// </summary>
public static class UpdateTrialDatabaseCommand
{
    public const string Name = "migrate-database";
    public const string InvalidCode = "trial_name_invalid", NotFoundCode = "trial_database_missing", NotOwnedCode = "trial_copy_not_owned", FailedCode = "migration_failed";
    private static readonly Regex TrialPattern = new("^hupdt[a-z0-9]{10}[0-9a-f]{20}\\z", RegexOptions.CultureInvariant);

    public sealed record Parsed(string Database, UpdateTargetKind Kind, string UpdateId);

    /// <summary>The three options, each exactly once and in any order; null when anything else.</summary>
    public static Parsed? Parse(string[] args)
    {
        if (args.Length != 7 || args[0] != Name) return null;
        string? db = null, kind = null, id = null;
        for (var i = 1; i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--database" when db is null: db = args[i + 1]; break;
                case "--kind" when kind is null: kind = args[i + 1]; break;
                case "--update-id" when id is null: id = args[i + 1]; break;
                default: return null;
            }
        }
        if (db is null || id is null || kind is not ("system" or "company")) return null;
        return new Parsed(db, kind == "system" ? UpdateTargetKind.System : UpdateTargetKind.Company, id);
    }

    public static bool IsValid(string[] args) => Parse(args) is not null;

    /// <summary>True when <paramref name="database"/> is the trial name shape belonging to <paramref name="updateId"/>.</summary>
    public static bool IsTrialNameOf(string database, string updateId) =>
        UpdateWorkspace.IsSafeId(updateId) && TrialPattern.IsMatch(database) && database.AsSpan(5, 10).SequenceEqual(updateId.AsSpan(0, 10));

    /// <summary>Validates, then calls <paramref name="migrate"/> exactly once; nothing else is touched. Returns the stable refusal code or null on success.</summary>
    public static async Task<string?> RunAsync(Parsed p, Func<string, Task<bool>> databaseExists, Func<string, string, Task<bool>> isOwnedByUpdate, Func<string, UpdateTargetKind, Task> migrate)
    {
        if (!IsTrialNameOf(p.Database, p.UpdateId)) return InvalidCode;
        if (!await databaseExists(p.Database)) return NotFoundCode;
        if (!await isOwnedByUpdate(p.Database, p.UpdateId)) return NotOwnedCode;
        try { await migrate(p.Database, p.Kind); return null; }
        catch (Exception ex) when (ex is not OperationCanceledException) { return FailedCode; }
    }
}

/// <summary>The adapter of <see cref="IUpdateTrialMigrator"/>: starts the NEW tool's <c>migrate-database</c> for the trial copy. Refuses a name that is not this update's trial name BEFORE starting anything (prevention at both ends).</summary>
public sealed class UpdateTrialToolMigrator(Func<UpdateRunContext, string>? toolPath = null, TimeSpan? timeout = null) : IUpdateTrialMigrator
{
    private readonly Func<UpdateRunContext, string> path = toolPath ?? UpdateToolMigrator.ToolPathOf;
    private readonly TimeSpan limit = timeout ?? TimeSpan.FromHours(2);

    internal static IReadOnlyList<string> ArgumentsFor(UpdateRunContext context, UpdateDbTarget target, string trialDatabase) =>
        [UpdateTrialDatabaseCommand.Name, "--database", trialDatabase, "--kind", target.Kind == UpdateTargetKind.System ? "system" : "company", "--update-id", context.UpdateId];

    public async Task MigrateTrialAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct)
    {
        if (!UpdateTrialDatabaseCommand.IsTrialNameOf(trialDatabase, context.UpdateId) || trialDatabase != UpdateDbNaming.TrialName(context.UpdateId, target.LiveName)) throw new UpdateApplyException(UpdateTrialDatabaseCommand.InvalidCode);
        await UpdateToolMigrator.RunToolAsync(path(context), ArgumentsFor(context, target, trialDatabase), limit, ct);
    }
}

/// <summary>
/// The proofs on a migrated trial copy. The schema gate is real (applied migration names of the COPY against the signed manifest). The audit proof runs the NEW tool's <c>audit-verify &lt;stream&gt; --trial-database ...</c> (<see cref="UpdateTrialAuditVerifyCommand"/>) for every stream the copy
/// stores: the system copy holds the system stream and every company's access stream, a company copy its business stream (<c>VerifierConnection</c> stores them the same way). Only exit 0 passes (6 failed, 7 incomplete, anything else unavailable); without a tool runner it FAILS CLOSED
/// (<c>trial_audit_verify_unavailable</c>). Never reports success without verifying.
/// </summary>
public sealed class UpdateTrialProofsAdapter(IUpdateDatabaseOps ops, IUpdateToolRunner? tool = null) : IUpdateTrialProofs
{
    public const string AuditUnavailableCode = "trial_audit_verify_unavailable", AuditFailedCode = "trial_audit_failed", AuditIncompleteCode = "trial_audit_incomplete";
    public Task<string?> SchemaGateAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct) => UpdateTrialSchemaGate.CheckAsync(ops, context, target, trialDatabase, ct);

    internal static IReadOnlyList<string> ArgumentsFor(string stream, string trialDatabase, string updateId) => ["audit-verify", stream, "--trial-database", trialDatabase, "--update-id", updateId];

    public async Task<string?> AuditVerifyAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct)
    {
        if (tool is null) return AuditUnavailableCode;
        if (!UpdateTrialDatabaseCommand.IsTrialNameOf(trialDatabase, context.UpdateId) || trialDatabase != UpdateDbNaming.TrialName(context.UpdateId, target.LiveName)) return AuditUnavailableCode;     // prevention at this end too
        List<string> streams;
        if (target.Kind == UpdateTargetKind.System)
        {
            streams = [Hasm.Infrastructure.Audit.AuditStream.SystemKey];
            foreach (var t in await ops.ListTargetsAsync(ct))
            {
                if (t.Kind != UpdateTargetKind.Company) continue;
                if (t.CompanyId is not { } id) return AuditUnavailableCode;                                // an unverifiable company is never skipped
                streams.Add(id.ToString("D"));
            }
        }
        else
        {
            if (target.CompanyId is not { } id) return AuditUnavailableCode;
            streams = ["business:" + id.ToString("D")];
        }
        foreach (var stream in streams)
        {
            int rc;
            try { rc = await tool.RunAsync(context, ArgumentsFor(stream, trialDatabase, context.UpdateId), ct); }
            catch (UpdateApplyException) { return AuditUnavailableCode; }
            if (rc == 0) continue;
            return rc switch { 6 => AuditFailedCode, 7 => AuditIncompleteCode, _ => AuditUnavailableCode };
        }
        return null;
    }
}

/// <summary>The three ports of the trial migration (check 4) that <see cref="UpdateDatabasePorts.CreateAsync"/> REQUIRES.</summary>
public sealed record UpdateTrialPorts(IUpdateTrialCopier Copier, IUpdateTrialMigrator Migrator, IUpdateTrialProofs Proofs);

/// <summary>
/// CLOUD-OPS-1 C08: <c>audit-verify &lt;stream&gt; --trial-database &lt;trial name&gt; --update-id &lt;id&gt;</c>, the READ-ONLY verification of one audit stream on ONE owned trial copy (D-173 check 4: "audit-verify on the copy"). Same refusals as the migration mode, before the
/// target is connected: a name that is not exactly this update's trial name, a missing database, a database without THIS update's ownership mark. The live databases can never be addressed through it. The verifier, keys and anchored checkpoints are the live ones
/// (the streams' checkpoints are external files keyed by stream); only the connection points at the copy.
/// </summary>
public static class UpdateTrialAuditVerifyCommand
{
    public const string Name = "audit-verify";
    public sealed record Parsed(Hasm.Infrastructure.Audit.AuditStream Stream, string Database, string UpdateId);

    public static Parsed? Parse(string[] args)
    {
        if (args.Length != 6 || args[0] != Name || args[2] != "--trial-database" || args[4] != "--update-id") return null;
        if (!Hasm.Infrastructure.Audit.AuditStream.TryParse(args[1], out var stream)) return null;
        return new Parsed(stream, args[3], args[5]);
    }

    /// <summary>Validates, then calls <paramref name="verify"/> exactly once. Returns (refusal code, null) or (null, verdict).</summary>
    public static async Task<(string? Refusal, Hasm.Infrastructure.Audit.AuditVerdict? Verdict)> RunAsync(Parsed p, Func<string, Task<bool>> databaseExists, Func<string, string, Task<bool>> isOwnedByUpdate,
        Func<string, Hasm.Infrastructure.Audit.AuditStream, Task<Hasm.Infrastructure.Audit.AuditVerdict>> verify)
    {
        if (!UpdateTrialDatabaseCommand.IsTrialNameOf(p.Database, p.UpdateId)) return (UpdateTrialDatabaseCommand.InvalidCode, null);
        if (!await databaseExists(p.Database)) return (UpdateTrialDatabaseCommand.NotFoundCode, null);
        if (!await isOwnedByUpdate(p.Database, p.UpdateId)) return (UpdateTrialDatabaseCommand.NotOwnedCode, null);
        return (null, await verify(p.Database, p.Stream));
    }
}
