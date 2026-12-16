namespace Hasm.Infrastructure.Ledger;

public enum ChequeDirection { Incoming, Outgoing }

/// <summary>Lifecycle states named by the approved 3.19 scope (docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md). "Deferred" is a due-date attribute, not a state.</summary>
public enum ChequeState { Portfolio, Deposited, UnderCollection, Collected, Returned, Cancelled, Endorsed }

/// <summary>
/// Phase 3.19 slice (b) core: PURE, UNWIRED transition table. No persistence, no entries, no policy. The table is a PROPOSAL
/// (docs/PHASE-3.19.md section 4) pending accounting/legal confirmation (AR-32). Endorsement is REFUSED (R-01 pending); no state
/// is re-enterable, so a cheque cannot be deposited or collected twice. Re-presentation after return is NOT modelled (open).
/// </summary>
public static class ChequeStateMachine
{
    private static readonly Dictionary<(ChequeDirection, ChequeState), ChequeState[]> Table = new()
    {
        [(ChequeDirection.Incoming, ChequeState.Portfolio)] = [ChequeState.Deposited, ChequeState.Cancelled],
        [(ChequeDirection.Incoming, ChequeState.Deposited)] = [ChequeState.UnderCollection, ChequeState.Collected, ChequeState.Returned],
        [(ChequeDirection.Incoming, ChequeState.UnderCollection)] = [ChequeState.Collected, ChequeState.Returned],
        [(ChequeDirection.Outgoing, ChequeState.Portfolio)] = [ChequeState.Collected, ChequeState.Cancelled],
    };

    public static IReadOnlyList<ChequeState> Allowed(ChequeDirection direction, ChequeState from) =>
        Table.TryGetValue((direction, from), out var to) ? to : [];

    public static bool CanTransition(ChequeDirection direction, ChequeState from, ChequeState to) =>
        to != ChequeState.Endorsed && Allowed(direction, from).Contains(to);

    // company 0085 (cheque forward fix B), the C# twin of the SQL rule function. `Extended` is declared AFTER `Table` on purpose: static field initialisers run in textual order.
    private static readonly Dictionary<(ChequeDirection, ChequeState), ChequeState[]> Extended = new(Table)
    {
        [(ChequeDirection.Outgoing, ChequeState.Portfolio)] = [ChequeState.Collected, ChequeState.Returned, ChequeState.Cancelled],   // outgoing Returned (bank refused)
    };

    /// <summary>The one backward edge, Returned to Portfolio of an INCOMING cheque (Q-CASH-005), allowed only when the company setting is on.</summary>
    public static bool IsRepresentation(ChequeDirection d, ChequeState from, ChequeState to) => d == ChequeDirection.Incoming && from == ChequeState.Returned && to == ChequeState.Portfolio;

    /// <summary>Twin of the SQL rule function of company 0085. No default value: the 3-argument overload above keeps today's meaning (no outgoing Returned, no re-presentation).</summary>
    public static bool CanTransition(ChequeDirection direction, ChequeState from, ChequeState to, bool representationEnabled) =>
        to != ChequeState.Endorsed && ((Extended.TryGetValue((direction, from), out var t) && t.Contains(to)) || (representationEnabled && IsRepresentation(direction, from, to)));

    /// <summary>Returns the new state or throws <see cref="InvalidOperationException"/> for an illegal transition.</summary>
    public static ChequeState Transition(ChequeDirection direction, ChequeState from, ChequeState to) =>
        CanTransition(direction, from, to)
            ? to
            : throw new InvalidOperationException($"Illegal cheque transition {direction} {from} -> {to}.");
}
