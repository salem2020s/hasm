using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>Port over the write-once account classification rows of 0081 (insert-only; primary key (account, effective date)). The reference adapter is <see cref="InMemoryFxClassificationStore"/>; the SQL adapter is blocked (NEEDS N-1).</summary>
public interface IFxClassificationStore
{
    /// <summary>False when (account, effective date) already exists. Throws <see cref="FxRuleViolationException"/> for a row the CHECK refuses (class, independent approver, basis).</summary>
    Task<bool> TryAddAsync(FxClassificationRow row, CancellationToken ct);
    /// <summary>The row in force on <paramref name="asOf"/> (latest effective on or before it), or null.</summary>
    Task<FxClassificationRow?> EffectiveAsync(Guid accountId, DateOnly asOf, CancellationToken ct);
}

public sealed class InMemoryFxClassificationStore(InMemoryFxClassificationLog? log = null) : IFxClassificationStore
{
    public InMemoryFxClassificationLog Log { get; } = log ?? new InMemoryFxClassificationLog();
    public Task<bool> TryAddAsync(FxClassificationRow row, CancellationToken ct) => Task.FromResult(Log.TryAdd(row));
    public Task<FxClassificationRow?> EffectiveAsync(Guid accountId, DateOnly asOf, CancellationToken ct) => Task.FromResult(Log.Effective(accountId, asOf));
}

public sealed record FxClassificationOutcome(bool Ok, FxAccountClass? Class, string? Code, string Basis);

/// <summary>
/// M-FX-04: the approved classification READ and DECISION service. READ: an account is classified from (a) the stored, independently approved row in force on the date and (b) the B2 <see cref="FxMonetaryClassificationDeriver"/> over contractual facts.
/// When both exist they must agree (<see cref="Conflict"/> otherwise, e.g. an advance recorded as monetary); with neither the result is <see cref="FxMonetaryClassificationDeriver.Unclassified"/> and the caller's run refuses. The display name is never read: nothing is
/// classified by account name or sign. DECISION: recording a classification passes the FXQ-6 gate FIRST (<see cref="FxQ6Refusal"/>, action ClassificationApprove): while the code is unregistered (the only registry) every approval is refused before any read or write;
/// when it is registered the caller must also hold it, and the store's own rules apply (independent approver, write-once, basis). No accounting policy or source is added here.
/// </summary>
/// <summary>
/// Independent answer to "does this ACTOR hold the registered permission code for this FXQ-6 action" (F7). The service never trusts a caller's own assertion; Cloud wiring supplies the adapter over the real permission contract once the code is registered
/// (no permission code is invented here, and the protected catalogues are untouched).
/// </summary>
public interface IFxApprovalCodeHolder
{
    Task<bool> HoldsAsync(Guid actor, FxQ6Action action, CancellationToken ct);
}

public sealed class MasterFxClassificationService(IFxClassificationStore store, IFxQ6CodeRegistry? q6 = null, IFxApprovalCodeHolder? holder = null)
{
    public const string Conflict = "fx_classification_conflicts_with_contractual_facts";
    public const string ActorNotApprover = "fx_classification_actor_is_not_the_approver";
    private readonly IFxQ6CodeRegistry _q6 = q6 ?? UnregisteredFxQ6CodeRegistry.Instance;

    public async Task<FxClassificationOutcome> ClassifyAsync(Guid accountId, DateOnly asOf, FxAccountFacts? facts, CancellationToken ct)
    {
        if (accountId == Guid.Empty) return new(false, null, FxMonetaryClassificationDeriver.Unclassified, "none");
        var derived = facts is null ? new FxDerivation(false, null, FxMonetaryClassificationDeriver.Unclassified, "none") : FxMonetaryClassificationDeriver.Derive(facts);
        var stored = await store.EffectiveAsync(accountId, asOf, ct);
        if (stored is not null)
        {
            var cls = stored.Class == FxClassificationValue.Monetary ? FxAccountClass.Monetary : FxAccountClass.NonMonetary;
            if (derived.Derived && derived.Class != cls) return new(false, null, Conflict, "stored_vs_facts");
            return new(true, cls, null, "stored_approved");
        }
        return derived.Derived ? new(true, derived.Class, null, derived.Basis) : new(false, null, derived.Code, "none");
    }

    /// <summary>
    /// Records one approved classification (a new row; a change is a new row with a later effective date). Refused while FXQ-6 is closed. The ACTOR must be the row's approver and must hold the code according to the independent
    /// <see cref="IFxApprovalCodeHolder"/> (absent holder = does not hold it); the caller cannot assert its own authority.
    /// </summary>
    public async Task<FxClassificationDecision> RecordAsync(Guid actor, FxClassificationRow row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var holds = actor != Guid.Empty && holder is not null && await holder.HoldsAsync(actor, FxQ6Action.ClassificationApprove, ct);
        if (FxQ6Refusal.Check(_q6, FxQ6Action.ClassificationApprove, holds) is { } refused) return new(false, refused);
        if (actor != row.ApprovedBy) return new(false, ActorNotApprover);
        if (row.AccountId == Guid.Empty) return new(false, FxRateCodes.ClassificationInvalid);
        try { return await store.TryAddAsync(row, ct) ? new(true, null) : new(false, FxRateCodes.ClassificationExists); }
        catch (FxRuleViolationException e) { return new(false, e.Rule); }
    }
}

public sealed record FxClassificationDecision(bool Ok, string? Code);
