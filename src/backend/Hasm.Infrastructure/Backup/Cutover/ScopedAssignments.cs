namespace Hasm.Infrastructure.Backup.Cutover;

/// <summary>Kinds of company-scope entities that carry an activation epoch (D-152).</summary>
public enum ScopeKind { Branch = 1, Warehouse = 2, CostCenter = 3 }

/// <summary>A system-side scoped role assignment: the entity it is scoped to and the activation epoch recorded when it was made.</summary>
public sealed record ScopedAssignment(Guid Id, ScopeKind Kind, Guid EntityId, long RecordedEpoch, bool Revoked);

/// <summary>An entity of a company database as read at one moment: its epoch and active flag; for cost centers the parent (tree) too.</summary>
public sealed record ScopeEntity(ScopeKind Kind, Guid Id, long Epoch, bool Active, Guid? ParentId = null);

public sealed record RevocationPlan(IReadOnlyList<Guid> Revoke, IReadOnlyList<(Guid EntityId, long RecordedEpoch, long? LiveEpoch)> Details, CutoverRefusal? Refusal);

/// <summary>
/// D-152 (slice 7 step 3.5): before the switch, every scoped assignment that is NOT effective in the LIVE company is soft-revoked on the system side, so the restored copy (older epochs, older active
/// states) cannot revive it. Pure: it computes what to revoke and what to refuse; nothing is written here. A live read that failed is <c>live_epoch_unreadable</c>, never "no grants to protect".
/// </summary>
public static class ScopedAssignmentRevocation
{
    public static RevocationPlan Plan(IReadOnlyList<ScopedAssignment> assignments, IReadOnlyList<ScopeEntity>? live)
    {
        if (live is null || live.Select(e => (e.Kind, e.Id)).Distinct().Count() != live.Count) return new([], [], new("live_epoch_unreadable"));      // unreadable or ambiguous: refuse, never "nothing to protect"
        var byKey = live.ToDictionary(e => (e.Kind, e.Id));
        var revoke = new List<Guid>(); var details = new List<(Guid, long, long?)>();
        foreach (var a in assignments.Where(a => !a.Revoked).OrderBy(a => a.Id))
        {
            var present = byKey.TryGetValue((a.Kind, a.EntityId), out var e);
            if (!present || !e!.Active || e.Epoch != a.RecordedEpoch) { revoke.Add(a.Id); details.Add((a.EntityId, a.RecordedEpoch, present ? e!.Epoch : null)); }
        }
        return new(revoke, details, null);
    }

    /// <summary>The effective assignments of a company against ONE database: not revoked, entity present and active, recorded epoch equal.</summary>
    public static IReadOnlySet<Guid> Effective(IReadOnlyList<ScopedAssignment> assignments, IReadOnlyList<ScopeEntity> entities)
    {
        var byKey = new Dictionary<(ScopeKind, Guid), ScopeEntity>();
        var ambiguous = new HashSet<(ScopeKind, Guid)>();
        foreach (var e in entities) if (!byKey.TryAdd((e.Kind, e.Id), e)) ambiguous.Add((e.Kind, e.Id));       // a duplicated entity is never effective (fail closed)
        return assignments.Where(a => !a.Revoked && !ambiguous.Contains((a.Kind, a.EntityId)) && byKey.TryGetValue((a.Kind, a.EntityId), out var e) && e.Active && e.Epoch == a.RecordedEpoch).Select(a => a.Id).ToHashSet();
    }

    /// <summary>
    /// Post-check "no revival" (step 9): every assignment effective against the SWITCHED database was effective in live at cutover time. Run AFTER the revocations were applied to
    /// <paramref name="assignmentsAfterRevocation"/>.
    /// </summary>
    public static CutoverRefusal? NoRevival(IReadOnlyList<ScopedAssignment> assignmentsAfterRevocation, IReadOnlyList<ScopeEntity> live, IReadOnlyList<ScopeEntity> switched)
    {
        var inLive = Effective(assignmentsAfterRevocation, live);
        var inSwitched = Effective(assignmentsAfterRevocation, switched);
        return inSwitched.Any(id => !inLive.Contains(id)) ? new("scoped_assignment_revived") : null;
    }

    /// <summary>
    /// Cost-center coverage: a grant covers the cost center AND its descendants in the CURRENT tree. REFUSED when an assignment that stays effective would cover, in the copy, a cost center it does not
    /// cover in live (<c>cost_center_scope_widened</c>; owner question Q8 holds the alternative).
    /// </summary>
    public static CutoverRefusal? CostCenterWidening(IReadOnlyList<ScopedAssignment> remaining, IReadOnlyList<ScopeEntity> live, IReadOnlyList<ScopeEntity> copy)
    {
        if (live.Select(e => (e.Kind, e.Id)).Distinct().Count() != live.Count || copy.Select(e => (e.Kind, e.Id)).Distinct().Count() != copy.Count) return new("cost_center_scope_widened", "duplicate entity");
        var effective = Effective(remaining, live);
        foreach (var a in remaining.Where(a => a.Kind == ScopeKind.CostCenter && effective.Contains(a.Id)))
        {
            var liveCover = Cover(a.EntityId, live); var copyCover = Cover(a.EntityId, copy);
            if (copyCover.Any(id => !liveCover.Contains(id))) return new("cost_center_scope_widened", a.Id.ToString("D"));
        }
        return null;
    }

    private static HashSet<Guid> Cover(Guid root, IReadOnlyList<ScopeEntity> entities)
    {
        var children = entities.Where(e => e.Kind == ScopeKind.CostCenter && e.ParentId is not null).ToLookup(e => e.ParentId!.Value, e => e.Id);
        var cover = new HashSet<Guid>(); var stack = new Stack<Guid>(); stack.Push(root);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!cover.Add(id)) continue;                                  // a cycle in a corrupt tree ends here
            foreach (var child in children[id]) stack.Push(child);
        }
        return cover;
    }
}
