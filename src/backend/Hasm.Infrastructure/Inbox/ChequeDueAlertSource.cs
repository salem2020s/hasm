using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// Cheque due alerts (S7, FR-NC-9, Phase 3.19): exactly the rows of <c>GET /api/v1/company/cheques/due-soon</c> for the caller, read through the SAME <see cref="ChequeReadService.DueSoonAsync"/> (so the same BRANCH-scoped
/// <c>company.cheques.view</c> rule, the same open-state rule that excludes collected, returned and cancelled cheques, and the same earliest-due-first order). No duplicate rule lives here: a caller who holds the permission
/// on no branch gets no alert and never learns of a hidden branch's cheques (the service never counts them). One alert per cheque, keyed by the cheque id (stable between requests); <c>status</c> is <c>overdue</c> (due
/// before today) or <c>dueSoon</c>. One bounded page (<see cref="InboxLimits.ScanPerSource"/>) is read, never the whole register; a longer list is reported truncated. Derived on every request, nothing stored.
/// </summary>
public sealed class ChequeDueAlertSource(ChequeReadService cheques) : IInboxAlertSource
{
    public string Key => InboxSources.Cheque;

    public async Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(permissions, PermissionCatalog.Codes.ChequesView)) return InboxSourceResult<InboxAlert>.Empty;
        var r = await cheques.DueSoonAsync(userId, companyId, null, null, null, null, 0, InboxLimits.ScanPerSource, ct);
        if (!r.IsOk) return InboxSourceResult<InboxAlert>.Empty;       // refused or invalid: no alert, not an error (the caller may simply see no branch)
        var alerts = r.Value!.Items.Select(ToAlert).ToList();
        return new(alerts, r.Value.Total > alerts.Count);
    }

    internal static InboxAlert ToAlert(ChequeDueItem x) => new(InboxSources.Cheque, x.Cheque.Id.ToString("N"), "/cheques", new Dictionary<string, string?>
    {
        ["chequeId"] = x.Cheque.Id.ToString(), ["status"] = x.DaysToDue < 0 ? "overdue" : "dueSoon", ["daysToDue"] = x.DaysToDue.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["direction"] = x.Cheque.Direction.ToString(), ["state"] = x.Cheque.State.ToString(), ["branchId"] = x.Cheque.BranchId.ToString(), ["bankName"] = x.Cheque.BankName,
        ["chequeNumber"] = x.Cheque.ChequeNumber, ["partyId"] = x.Cheque.PartyId?.ToString(), ["currency"] = x.Cheque.CurrencyCode, ["amount"] = InboxAdapter.Money(x.Cheque.Amount),
        ["dueDate"] = InboxAdapter.Day(x.Cheque.DueDate),
    });
}
