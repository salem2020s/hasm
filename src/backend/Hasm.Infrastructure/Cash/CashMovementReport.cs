using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Cash;

// Phase 3.14 slice S5 (docs/PHASE-3.14.md, RR-4): the cash account movement report. It is READ-ONLY and adds NO table, migration or permission: it resolves a cash or bank account to the general-ledger account it is
// bound to and reads that account through the existing ledger engine (the same opening, debit, credit, running and closing balance as the account statement), so the closing balance equals the ledger balance by construction.

/// <summary>Where a report line came from. Until voucher and transfer posting exist (S2b/S3b, behind D-214) no journal entry is linked to a voucher, so every line is a non-voucher entry (plan I2); the voucher link is added with posting.</summary>
public static class CashMovementSource
{
    public const string NonVoucher = "non_voucher";
}

/// <summary>The account (bank number masked only, <see cref="CashAccountView.MaskedNumber"/>) and the ledger view of its bound general-ledger account.</summary>
public sealed record CashMovementView(CashAccountView Account, GeneralLedgerView Ledger);

/// <summary>
/// Authorized entry point of the cash movement report. TWO authorizations apply, both re-read on every call and both server side: <c>company.cashaccounts.view</c> on the account's branch (an account of a branch the caller does not hold answers
/// exactly like an unknown id, so it is never revealed, not even masked) and <c>company.ledgerreports.view</c> (or <c>.export</c> for a file) with its own branch and cost-center restriction, applied inside the ledger queries so a figure never includes
/// a line the caller may not see. The full bank account number is never read here: the report and its export carry the masked form only, whatever the viewer holds.
/// </summary>
public sealed class CashMovementReportService(AccessService access, CashAccountService accounts, LedgerReportManagementService ledger)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Unknown<T>() => ConfigResult<T>.Fail(ConfigStatus.NotFound, "cash_account_not_found");

    private async Task<(ConfigResult<CashAccountView>? Failure, CashAccountView? Account)> ResolveAsync(Guid userId, Guid companyId, Guid cashAccountId, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.CashAccountsView)) return (Denied<CashAccountView>(), null);
        var a = await accounts.GetAsync(companyId, cashAccountId, ct);
        if (a is null || !eff.Has(PermissionCatalog.Codes.CashAccountsView, ScopeTarget.Branch(a.Data.BranchId))) return (Unknown<CashAccountView>(), null);
        return (null, a);
    }

    /// <summary>One page of the movement of a cash or bank account for the range (same paging as the account statement).</summary>
    public async Task<ConfigResult<CashMovementView>> MovementAsync(Guid userId, Guid companyId, Guid cashAccountId, DateOnly from, DateOnly to, Guid? branchId, Guid? costCenterId, int limit, int offset, bool excludeClosing, CancellationToken ct = default)
    {
        var (failure, account) = await ResolveAsync(userId, companyId, cashAccountId, ct);
        if (failure is not null) return ConfigResult<CashMovementView>.Fail(failure.Status, failure.Code ?? "forbidden");
        var r = await ledger.GeneralLedgerAsync(userId, companyId, account!.Data.AccountId, from, to, branchId, costCenterId, limit, offset, false, ct, excludeClosing);
        return r.IsOk ? ConfigResult<CashMovementView>.Ok(new CashMovementView(account, r.Value!)) : new ConfigResult<CashMovementView>(r.Status, r.Code, default, r.Fields);
    }

    /// <summary>The COMPLETE movement as an export document (needs the ledger-report EXPORT permission); the caller disposes it.</summary>
    public async Task<ConfigResult<ReportDocument>> DocumentAsync(Guid userId, Guid companyId, Guid cashAccountId, DateOnly from, DateOnly to, Guid? branchId, Guid? costCenterId, bool excludeClosing, CancellationToken ct = default)
    {
        var (failure, account) = await ResolveAsync(userId, companyId, cashAccountId, ct);
        if (failure is not null) return ConfigResult<ReportDocument>.Fail(failure.Status, failure.Code ?? "forbidden");
        var r = await ledger.GeneralLedgerDocumentAsync(userId, companyId, account!.Data.AccountId, from, to, branchId, costCenterId, excludeClosing, ct);
        if (!r.IsOk) return r;
        return ConfigResult<ReportDocument>.Ok(CashMovementDocuments.Decorate(r.Value!, account));
    }
}

/// <summary>Turns the streamed account statement into the cash movement document: its own title and identity, the cash account named in the header with the MASKED number only, and the non-voucher note.</summary>
public static class CashMovementDocuments
{
    public const string ReportId = Hasm.Infrastructure.Reporting.ReportDefinitions.CashMovement;

    public static ReportDocument Decorate(ReportDocument statement, CashAccountView a)
    {
        var d = a.Data;
        // the statement names the bound general-ledger account by its id; that line is replaced by the cash account (selected by the id VALUE, never by a label)
        var header = new List<ReportHeaderLine>(statement.Header.Where(h => h.Value != d.AccountId.ToString()))
        {
            new("الحساب النقدي", "Cash account", $"{d.Code} {d.NameEn ?? d.NameAr}", $"{d.Code} {d.NameAr ?? d.NameEn}"),
            new("النوع", "Kind", d.Kind == CashAccountKind.Bank ? "Bank account" : "Cashbox", d.Kind == CashAccountKind.Bank ? "حساب مصرفي" : "صندوق نقدي"),
        };
        if (d.Kind == CashAccountKind.Bank)
        {
            if (!string.IsNullOrWhiteSpace(d.BankName)) header.Add(new("المصرف", "Bank", d.BankName));
            if (a.MaskedNumber is { Length: > 0 } masked) header.Add(new("رقم الحساب (مُخفى)", "Account number (masked)", masked));
        }
        header.Add(new("القيود", "Entries", "Entries are listed as non-voucher entries until voucher posting exists.", "تُعرض القيود كقيود غير مرتبطة بسند إلى أن يتوفر ترحيل السندات."));
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "حركة حساب نقدي", TitleEn = "Cash account movement", CompanyName = statement.CompanyName, AmountDecimals = statement.AmountDecimals, BaseCurrency = statement.BaseCurrency,
            Header = header, Columns = statement.Columns, Rows = statement.Rows, RowCount = statement.RowCount, Notices = statement.Notices,
            FiltersSummary = statement.FiltersSummary + $";cashAccount={a.Id}", OnDispose = statement.OnDispose,
        };
    }
}
