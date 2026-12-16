using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>The two ledger-side GRNI facts of one company at one date: the base-currency balance of the configured GRNI account (credit positive) and the count of pending purchase accounting entries.</summary>
public sealed record Master2GrniLedgerFacts(decimal LedgerBalanceCreditPositive, int PendingPurchaseAccountingEntries);

/// <summary>Reader answer: the facts, or a stable refusal code. Never a zero in place of an unknown.</summary>
public sealed record Master2GrniLedgerFactsResult(Master2GrniLedgerFacts? Facts, string? RefusalCode)
{
    public bool IsOk => RefusalCode is null;
    public static Master2GrniLedgerFactsResult Ok(Master2GrniLedgerFacts facts) => new(facts, null);
    public static Master2GrniLedgerFactsResult Refuse(string code) => new(null, code);
}

/// <summary>Reads the company-scoped trial balance (the existing report read; wiring supplies <c>LedgerReportService.TrialBalanceAsync(companyId, scope, includeZero, ct)</c>).</summary>
public delegate Task<TrialBalanceView> GrniTrialBalanceRead(Guid companyId, ReportScope scope, bool includeZero, CancellationToken ct);

/// <summary>The identity of the configured GRNI account of the company (from the approved purchase accounting mapping); null when none is configured.</summary>
public delegate Task<Guid?> GrniAccountIdentityRead(Guid companyId, CancellationToken ct);

/// <summary>The authoritative count of pending purchase accounting entries; null when it cannot be answered. NO such read exists on the base while the D-214 gates are closed (NEEDS N-22): the reader then refuses.</summary>
public delegate Task<int?> GrniPendingEntriesRead(Guid companyId, CancellationToken ct);

/// <summary>
/// M2-PUR-01a: READ-ONLY GRNI ledger facts. The balance comes from the existing company-scoped trial balance (injected delegate, includeZero so that a postless account is a real zero row and an ABSENT row is an unknown), sign flipped so that credit is positive.
/// An absent account identity, a refused or throwing read, an account that is not in the report or is a group, and an unanswerable pending-entry count all refuse with a stable code (never a zero, never a guess). No write, no tax or liability inference. INERT: not registered.
/// </summary>
public sealed class Master2GrniLedgerFactsReader(GrniAccountIdentityRead accountIdentity, GrniTrialBalanceRead trialBalance, GrniPendingEntriesRead? pendingEntries = null)
{
    public const string AccountNotConfigured = "grni_account_not_configured";
    public const string AccountNotInLedger = "grni_account_not_in_ledger";
    public const string AccountIsGroup = "grni_account_is_group";
    public const string LedgerReadRefused = "grni_ledger_read_refused";
    public const string PendingEntriesUnknown = "grni_pending_entries_unknown";
    public const string RequestInvalid = "grni_ledger_request_invalid";
    private static readonly DateOnly Epoch = new(1900, 1, 1);

    public Task<Master2GrniLedgerFactsResult> ReadAsync(Guid companyId, DateOnly asOf, CancellationToken ct) => ReadAsync(companyId, asOf, trialBalance, ct);

    /// <summary>Same read with the trial balance supplied by the caller (M-04 seam): the caller binds it to ITS connection and transaction so the ledger figure shares the snapshot of its other reads. The account identity and pending-entry reads stay the injected ones.</summary>
    public async Task<Master2GrniLedgerFactsResult> ReadAsync(Guid companyId, DateOnly asOf, GrniTrialBalanceRead trialBalance, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(trialBalance);
        if (companyId == Guid.Empty || asOf < Epoch) return Master2GrniLedgerFactsResult.Refuse(RequestInvalid);
        Guid? account;
        try { account = await accountIdentity(companyId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return Master2GrniLedgerFactsResult.Refuse(LedgerReadRefused); }
        if (account is not { } id || id == Guid.Empty) return Master2GrniLedgerFactsResult.Refuse(AccountNotConfigured);

        // no authoritative pending-entry read: refuse before reading anything else (never zero)
        if (pendingEntries is null) return Master2GrniLedgerFactsResult.Refuse(PendingEntriesUnknown);

        TrialBalanceView view;
        try { view = await trialBalance(companyId, new ReportScope(Epoch, asOf, null, null, null), true, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return Master2GrniLedgerFactsResult.Refuse(LedgerReadRefused); }
        var row = view?.Rows?.FirstOrDefault(r => r.AccountId == id);
        if (row is null) return Master2GrniLedgerFactsResult.Refuse(AccountNotInLedger);
        if (row.IsGroup) return Master2GrniLedgerFactsResult.Refuse(AccountIsGroup);

        int? pending;
        try { pending = await pendingEntries(companyId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return Master2GrniLedgerFactsResult.Refuse(PendingEntriesUnknown); }
        if (pending is not { } count || count < 0) return Master2GrniLedgerFactsResult.Refuse(PendingEntriesUnknown);

        return Master2GrniLedgerFactsResult.Ok(new Master2GrniLedgerFacts(-row.ClosingBalance, count));   // ClosingBalance is debit minus credit; GRNI is a credit-positive liability
    }
}
