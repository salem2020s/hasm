using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.BankReconciliation.Reports;

/// <summary>
/// The reconciliation statement of ONE bank account as the merged engine computes it (no new accounting): per currency the difference, the still-unmatched statement lines, the still-unmatched ledger lines, and the open reversal flags of the account.
/// <see cref="SessionState"/> is the state of the optional session named by the caller.
/// The engine has no read that lists the matches of a session, so the matches are NOT part of this report (<see cref="MatchesIncluded"/> is always false; recorded in NEEDS.md).
/// </summary>
public sealed record BankReconciliationReportView(Guid BankAccountId, Guid? SessionId, string? SessionState, bool SessionIsOpen, IReadOnlyList<CurrencyDifference> Differences,
    IReadOnlyList<StatementLine> UnmatchedStatementLines, IReadOnlyList<LedgerCandidate> UnmatchedLedgerLines, IReadOnlyList<BankMatchFlagView> OpenFlags)
{
    public bool MatchesIncluded => false;
}

/// <summary>
/// Read-only composition of the engine reads under <see cref="ReconciliationPermissions.View"/> (company scope; checked on the principal exactly as <see cref="ReconciliationSessionManager"/> does for its own reads: no principal or no permission is refused).
/// The difference is computed by the engine's own <see cref="ReconciliationDifference.Compute"/> over the SAME two unmatched lists that are printed, so the figures and the lines always agree. Writes nothing.
/// The bank account must exist and be a bank account (a read of the cash-account row for existence only; no name, number or branch is returned).
/// </summary>
public sealed class BankReconciliationReportService(IReconciliationPort port, IReconciliationPrincipalSource principals, CashAccountService accounts)
{
    public async Task<ConfigResult<BankReconciliationReportView>> ReadAsync(Guid bankAccountId, Guid? sessionId, CancellationToken ct = default)
    {
        var p = principals.Current;
        if (p is null || p.UserId == Guid.Empty || p.CompanyId == Guid.Empty || p.Permissions is null) return ConfigResult<BankReconciliationReportView>.Fail(ConfigStatus.Forbidden, "principal_required");
        if (!p.Permissions.Contains(ReconciliationPermissions.View)) return ConfigResult<BankReconciliationReportView>.Fail(ConfigStatus.Forbidden, "permission_denied");
        if (bankAccountId == Guid.Empty) return ConfigResult<BankReconciliationReportView>.Fail(ConfigStatus.Invalid, "session_invalid");
        var account = await accounts.GetAsync(p.CompanyId, bankAccountId, ct);
        if (account is null || account.Data.Kind != CashAccountKind.Bank) return ConfigResult<BankReconciliationReportView>.Fail(ConfigStatus.NotFound, "bank_account_not_found");
        string? state = null; var open = false;
        if (sessionId is { } sid)
        {
            var session = await port.GetSessionAsync(p.CompanyId, sid, ct);
            if (session is null || session.BankAccountId != bankAccountId) return ConfigResult<BankReconciliationReportView>.Fail(ConfigStatus.NotFound, "session_not_found");
            state = ReconciliationStateMachine.StateOf(session).ToString().ToLowerInvariant();
            open = session.IsOpen;
        }
        var statement = await port.UnmatchedStatementLinesAsync(p.CompanyId, bankAccountId, ct);
        var ledger = await port.UnmatchedLedgerLinesAsync(p.CompanyId, bankAccountId, ct);
        var flags = await port.ListFlagsAsync(p.CompanyId, bankAccountId, true, ct);
        var differences = ReconciliationDifference.Compute(statement, ledger).OrderBy(d => d.Currency, StringComparer.Ordinal).ToList();
        return ConfigResult<BankReconciliationReportView>.Ok(new BankReconciliationReportView(bankAccountId, sessionId, state, open, differences,
            [.. statement.OrderBy(l => l.Currency, StringComparer.Ordinal).ThenBy(l => l.Date).ThenBy(l => l.Id)],
            [.. ledger.OrderBy(l => l.Currency, StringComparer.Ordinal).ThenBy(l => l.Date).ThenBy(l => l.Id)],
            [.. flags.OrderBy(f => f.RecordedAtUtc).ThenBy(f => f.Id)]));
    }
}
