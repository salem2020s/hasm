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
/// The proofs on a migrated trial copy. The schema gate is real (applied migration names of the COPY against the signed manifest). The audit-verify proof on a copy needs the audit verifier pointed at the copy with the audit keys and anchored checkpoints of the
/// live streams; that adapter does not exist yet, so it FAILS CLOSED (<c>trial_audit_verify_unavailable</c>): the trial step refuses and the update cannot proceed on an unproven copy. Never reports success without verifying.
/// </summary>
public sealed class UpdateTrialProofsAdapter(IUpdateDatabaseOps ops) : IUpdateTrialProofs
{
    public const string AuditUnavailableCode = "trial_audit_verify_unavailable";
    public Task<string?> SchemaGateAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct) => UpdateTrialSchemaGate.CheckAsync(ops, context, target, trialDatabase, ct);
    public Task<string?> AuditVerifyAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct) => Task.FromResult<string?>(AuditUnavailableCode);
}

/// <summary>The three ports of the trial migration (check 4) that <see cref="UpdateDatabasePorts.CreateAsync"/> REQUIRES.</summary>
public sealed record UpdateTrialPorts(IUpdateTrialCopier Copier, IUpdateTrialMigrator Migrator, IUpdateTrialProofs Proofs);
