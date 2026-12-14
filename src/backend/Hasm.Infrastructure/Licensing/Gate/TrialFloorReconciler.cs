using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Licensing.Gate;

// Phase 4.2 L4b/L4c (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 7.6 "Restore/reset resistance", L4a notes review L4): STARTUP RECONCILIATION and INSTALLATION-WIDE Trial floors as pure logic over ports. INERT: nothing calls it, no host
// registers it, the ports have no implementation in the product (the system tables are a migration request), nothing is enforced; activation stays blocked under D-569.
//
// Installation-wide floor (L4): the Trial count is bounded by the MAXIMUM over every lineage ever registered on this installation (system registry) and the protected local state file, so dropping a company database and registering a new
// company never yields a fresh 100; Trial companies are counted as EVER CREATED. Floors only ever RISE. Every inconsistency is a BLOCKING finding that makes the evidence inconsistent (the existing UsageSnapshot.TrialEvidenceConsistent
// flag then refuses counted postings at the Trial limit): fail closed.

/// <summary>What one company database reports about its own Trial counter (read-only). <see cref="LineageId"/> null = the counter row or lineage is missing.</summary>
public sealed record CompanyTrialEvidence(Guid CompanyId, Guid? LineageId, long Counter, long Events, bool ChainVerified);

/// <summary>One lineage as the installation's system registry knows it (never removed, even when its company database is gone).</summary>
public sealed record SystemLineageRecord(Guid LineageId, Guid? CompanyId, long HighWater);

public interface ITrialLineageRegistry
{
    IReadOnlyList<SystemLineageRecord> Lineages();
    /// <summary>Monotone: raises the high-water of a registered lineage; never lowers; false when the lineage is unknown or the value could not be persisted.</summary>
    bool TryRaise(Guid lineageId, long highWater);
}

/// <summary>The protected local state file (L2 area): an installation-wide counter floor and the highest time ever seen. Monotone.</summary>
public interface ILocalTrialFloorStore
{
    long? Floor();
    DateTimeOffset? HighWaterTime();
    bool TryRaise(long floor, DateTimeOffset? timeHighWater);
}

/// <summary>Read-only view of every company database's counter evidence.</summary>
public interface ICompanyTrialEvidenceSource
{
    IReadOnlyList<CompanyTrialEvidence> Evidence();
}

public static class TrialFindings
{
    public const string LineageMissing = "lineage_missing";
    public const string LineageUnregistered = "lineage_unregistered";
    public const string LineageCompanyMismatch = "lineage_company_mismatch";
    public const string LineageDuplicate = "lineage_duplicate";
    public const string ChainInvalid = "trial_chain_invalid";
    public const string CounterNegative = "trial_counter_negative";
    public const string ClockRollback = "clock_rollback_detected";
    public const string ReconciliationUnavailable = "reconciliation_unavailable";
    public const string LineageWithoutCompany = "lineage_without_company";
    public const string CompanyEvidenceMissing = "company_evidence_missing";
}

public sealed record TrialFinding(string Code, Guid? CompanyId, Guid? LineageId, bool Blocking);

public sealed record ReconcileInput(IReadOnlyList<CompanyTrialEvidence> Companies, IReadOnlyList<SystemLineageRecord> Registry, long? LocalFloor, DateTimeOffset? LocalTimeHighWater, DateTimeOffset Now, TimeSpan? ClockTolerance = null);

/// <summary>The outcome. <see cref="InstallationFloor"/> is the installation-wide effective Trial count; the raises are what the runner may write (all monotone); <see cref="Consistent"/> false = counted postings are refused at the Trial limit.</summary>
public sealed record TrialReconciliation(long InstallationFloor, IReadOnlyDictionary<Guid, long> CompanyCounterFloors, IReadOnlyDictionary<Guid, long> RegistryRaises, long? LocalFloorRaise,
    DateTimeOffset EffectiveNow, DateTimeOffset? LocalTimeRaise, int CompaniesEverCreated, IReadOnlyList<TrialFinding> Findings)
{
    public bool Consistent => !Findings.Any(f => f.Blocking);
}

public static class TrialFloorReconciler
{
    public static readonly TimeSpan DefaultClockTolerance = TimeSpan.FromMinutes(5);

    public static TrialReconciliation Reconcile(ReconcileInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var findings = new List<TrialFinding>();
        var registry = input.Registry ?? [];
        var byLineage = new Dictionary<Guid, SystemLineageRecord>();
        foreach (var r in registry)
        {
            // an empty lineage id is a missing lineage (its own code), a negative high-water mark a negative counter (LW-M2 F5)
            if (r.LineageId == Guid.Empty) { findings.Add(new(TrialFindings.LineageMissing, r.CompanyId, null, true)); continue; }
            if (r.HighWater < 0) { findings.Add(new(TrialFindings.CounterNegative, r.CompanyId, r.LineageId, true)); continue; }
            if (byLineage.TryGetValue(r.LineageId, out var prior)) { findings.Add(new(TrialFindings.LineageDuplicate, r.CompanyId ?? prior.CompanyId, r.LineageId, true)); byLineage[r.LineageId] = prior with { HighWater = Math.Max(prior.HighWater, r.HighWater) }; }
            else byLineage[r.LineageId] = r;
        }

        var companies = input.Companies ?? [];
        // a negative local floor is a blocking finding, never silently clamped (LW-M2 F5); the floor itself still only rises from zero
        if (input.LocalFloor is < 0) findings.Add(new(TrialFindings.CounterNegative, null, null, true));
        long? localFloor = input.LocalFloor is null ? null : Math.Max(0, input.LocalFloor.Value);
        var floor = Math.Max(0, localFloor ?? 0);
        foreach (var r in byLineage.Values) floor = Math.Max(floor, r.HighWater);
        var seenLineages = new HashSet<Guid>();
        var own = new Dictionary<Guid, long>();
        foreach (var c in companies)
        {
            if (c.Counter < 0 || c.Events < 0) { findings.Add(new(TrialFindings.CounterNegative, c.CompanyId, c.LineageId, true)); continue; }
            long ownEffective = TrialEffectiveCount.Compute(c.Counter, c.Events, c.LineageId is { } l && byLineage.TryGetValue(l, out var rec) ? rec.HighWater : null, localFloor);
            own[c.CompanyId] = ownEffective;
            floor = Math.Max(floor, ownEffective);
            if (c.LineageId is not { } lineage || lineage == Guid.Empty) { findings.Add(new(TrialFindings.LineageMissing, c.CompanyId, null, true)); continue; }
            if (!seenLineages.Add(lineage)) findings.Add(new(TrialFindings.LineageDuplicate, c.CompanyId, lineage, true));
            if (!byLineage.TryGetValue(lineage, out var registered)) findings.Add(new(TrialFindings.LineageUnregistered, c.CompanyId, lineage, true));
            else if (registered.CompanyId is { } owner && owner != c.CompanyId) findings.Add(new(TrialFindings.LineageCompanyMismatch, c.CompanyId, lineage, true));
            if (!c.ChainVerified) findings.Add(new(TrialFindings.ChainInvalid, c.CompanyId, lineage, true));
        }
        // a registered lineage whose company database is gone: its floor still counts (that is the point); the finding is informational
        var companyIds = companies.Select(c => c.CompanyId).ToHashSet();
        foreach (var r in byLineage.Values)
            if (r.CompanyId is not { } cid || !companyIds.Contains(cid)) findings.Add(new(TrialFindings.LineageWithoutCompany, r.CompanyId, r.LineageId, false));

        // company counters are raised to the installation floor; registry entries of present lineages to their company's own effective count; the local file to the floor
        var counterFloors = new Dictionary<Guid, long>();
        foreach (var c in companies.Where(c => c.Counter >= 0 && c.Events >= 0)) if (c.Counter < floor) counterFloors[c.CompanyId] = floor;
        var registryRaises = new Dictionary<Guid, long>();
        foreach (var c in companies.Where(c => c.LineageId is { } l && byLineage.ContainsKey(l) && own.ContainsKey(c.CompanyId)))
            if (own[c.CompanyId] > byLineage[c.LineageId!.Value].HighWater) registryRaises[c.LineageId!.Value] = own[c.CompanyId];
        long? localRaise = floor > (localFloor ?? 0) ? floor : null;

        // time: never go back (a rolled-back clock cannot lower the effective time); rollback beyond the tolerance is reported
        var tolerance = input.ClockTolerance ?? DefaultClockTolerance;
        var effectiveNow = input.LocalTimeHighWater is { } hw && hw > input.Now ? hw : input.Now;
        if (input.LocalTimeHighWater is { } seen && input.Now < seen - tolerance) findings.Add(new(TrialFindings.ClockRollback, null, null, false));
        DateTimeOffset? timeRaise = input.LocalTimeHighWater is null || effectiveNow > input.LocalTimeHighWater ? effectiveNow : null;

        var ever = Math.Max(byLineage.Count, companies.Count(c => c.LineageId is not null));
        ever = Math.Max(ever, companyIds.Count);
        return new(floor, counterFloors, registryRaises, localRaise, effectiveNow, timeRaise, ever, findings);
    }
}

/// <summary>Usage building for the Trial: companies are counted as EVER CREATED (L4), the counted transactions are the installation-wide floor, the evidence flag is the reconciliation's.</summary>
public static class TrialUsageFactory
{
    public static UsageSnapshot Build(TrialReconciliation r, int currentCompanies, int enabledUsers, int branchesEverCreated, int warehousesEverCreated) =>
        new(Math.Max(currentCompanies, r.CompaniesEverCreated), enabledUsers, branchesEverCreated, warehousesEverCreated, r.InstallationFloor, r.Consistent);
}

/// <summary>
/// The injectable startup runner. Reads the three ports, reconciles, and writes ONLY monotone raises to the registry and the local file (it never writes a company database: the company counter applies its floor inside its own
/// posting transaction, <see cref="TrialCounterModel.Apply"/>). A port failure is a BLOCKING finding (fail closed), never an exception, and nothing is raised from partial data.
/// </summary>
public sealed class TrialStartupReconciler(ITrialLineageRegistry registry, ILocalTrialFloorStore local, ICompanyTrialEvidenceSource companies, TimeProvider clock)
{
    public TrialReconciliation Run()
    {
        ReconcileInput input;
        try { input = new(companies.Evidence(), registry.Lineages(), local.Floor(), local.HighWaterTime(), clock.GetUtcNow()); }
        catch (Exception) { return Unavailable(); }
        var result = TrialFloorReconciler.Reconcile(input);
        try
        {
            var failed = false;
            foreach (var (lineage, value) in result.RegistryRaises) if (!registry.TryRaise(lineage, value)) failed = true;
            // LW-M2 F5 / CT-4 M3: a NEGATIVE local floor is tamper evidence; the local file is NOT rewritten while it exists (rewriting would erase the evidence after one start and make the next start consistent): the block persists until the file is repaired
            if (input.LocalFloor is not < 0 && (result.LocalFloorRaise is not null || result.LocalTimeRaise is not null) && !local.TryRaise(result.LocalFloorRaise ?? Math.Max(0, input.LocalFloor ?? 0), result.LocalTimeRaise)) failed = true;
            // a monotone raise that could not be persisted must not leave the evidence marked consistent (a later company drop could lose that floor)
            if (failed) return result with { Findings = [.. result.Findings, new(TrialFindings.ReconciliationUnavailable, null, null, true)] };
        }
        catch (Exception) { return result with { Findings = [.. result.Findings, new(TrialFindings.ReconciliationUnavailable, null, null, true)] }; }
        return result;
    }

    private TrialReconciliation Unavailable() =>
        new(0, new Dictionary<Guid, long>(), new Dictionary<Guid, long>(), null, clock.GetUtcNow(), null, 0, [new(TrialFindings.ReconciliationUnavailable, null, null, true)]);   // inconsistent evidence: counted postings are refused at the Trial limit (never a guessed count)
}
