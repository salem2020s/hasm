using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Apply;

namespace Hasm.Infrastructure.Tests;

internal sealed class FakeClock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }

/// <summary>In-memory stage store with the same atomic compare-and-set contract as the production port. <c>LoseNextCommit</c> simulates a concurrent writer winning.</summary>
internal sealed class FakeStageStore : IMigrationStageStore
{
    public readonly Dictionary<Guid, MigrationStageRecord> Stages = [];
    public readonly List<MigrationStageEvent> Events = [];
    public bool LoseNextCommit;

    public Task<MigrationStageRecord?> GetAsync(Guid companyId, Guid stageId, CancellationToken ct = default) =>
        Task.FromResult(Stages.TryGetValue(stageId, out var s) && s.CompanyId == companyId ? s : null);   // company scope inside the store
    public Task<IReadOnlyList<MigrationStageState>> OpeningStageStatesAsync(Guid companyId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MigrationStageState>>([.. Stages.Values.Where(s => s.CompanyId == companyId).Select(s => s.State)]);
    public Task<bool> TryCreateAsync(MigrationStageRecord stage, MigrationStageEvent created, CancellationToken ct = default)
    {
        if (Stages.Values.Any(s => s.CompanyId == stage.CompanyId && s.State is MigrationStageState.Applied or MigrationStageState.Accepted)) return Task.FromResult(false);
        Stages[stage.Id] = stage; Events.Add(created); return Task.FromResult(true);
    }
    public Task<bool> TryCommitAsync(MigrationStageRecord updated, long expectedRevision, MigrationStageEvent evt, CancellationToken ct = default)
    {
        if (LoseNextCommit) { LoseNextCommit = false; return Task.FromResult(false); }
        if (!Stages.TryGetValue(updated.Id, out var cur) || cur.Revision != expectedRevision) return Task.FromResult(false);
        Stages[updated.Id] = updated; Events.Add(evt); return Task.FromResult(true);
    }
}

internal sealed class FakePermissions : IMigrationPermissionSource
{
    public readonly Dictionary<Guid, HashSet<string>> ByUser = [];
    public FakePermissions Grant(Guid user, params string[] codes) { ByUser[user] = [.. codes]; return this; }
    public Task<IReadOnlySet<string>> PermissionsAsync(Guid companyId, Guid userId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(ByUser.TryGetValue(userId, out var s) ? s : new HashSet<string>());
}

internal sealed class FakeProfile(MigrationDutyProfile? value) : IMigrationDutyProfileSource
{
    public MigrationDutyProfile? Value = value;
    public Task<MigrationDutyProfile?> CurrentAsync(Guid companyId, CancellationToken ct = default) => Task.FromResult(Value);
}

internal sealed class FakeCounter(CounterDecision decision) : ITrialCounterGate
{
    public int Calls; public int LastCount; public int Releases;
    /// <summary>Counted transactions currently consumed per stage (idempotent per stage in count) and the live hold tokens per stage, like the port contract.</summary>
    public readonly Dictionary<Guid, int> Consumed = [];
    public readonly Dictionary<Guid, HashSet<Guid>> Holds = [];
    public int TotalConsumed => Consumed.Values.Sum();
    public Task<CounterReservation> ReserveAsync(Guid companyId, Guid stageId, int countedTransactions, CancellationToken ct = default)
    {
        Calls++; LastCount = countedTransactions;
        if (decision != CounterDecision.Allowed) return Task.FromResult(new CounterReservation(decision));
        var token = Guid.NewGuid();
        Consumed[stageId] = countedTransactions;
        if (!Holds.TryGetValue(stageId, out var set)) Holds[stageId] = set = [];
        set.Add(token);
        return Task.FromResult(new CounterReservation(decision, token));
    }
    public Task ReleaseAsync(Guid companyId, Guid stageId, Guid token, CancellationToken ct = default)
    {
        Releases++;
        if (Holds.TryGetValue(stageId, out var set) && set.Remove(token) && set.Count == 0) { Holds.Remove(stageId); Consumed.Remove(stageId); }
        return Task.CompletedTask;
    }
}

/// <summary>Models the atomic unit: the plan is staged and becomes visible ONLY when the stage commit returns true; a throw or a false commit leaves nothing written.</summary>
internal sealed class FakeApplyUnit : IOpeningApplyUnit
{
    public readonly List<OpeningPlan> Written = [];
    public bool FailBeforeCommit;
    public int Executions;
    public async Task<bool> ExecuteAsync(Guid companyId, Guid stageId, OpeningPlan plan, Func<CancellationToken, Task<bool>> commitStage, CancellationToken ct = default)
    {
        Executions++;
        if (FailBeforeCommit) throw new InvalidOperationException("simulated write failure");
        if (!await commitStage(ct)) return false;       // rolled back: nothing staged becomes visible
        Written.Add(plan);
        return true;
    }
}
