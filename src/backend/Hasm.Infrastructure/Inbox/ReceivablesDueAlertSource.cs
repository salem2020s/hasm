using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Receivables;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// Receivable and payable due alerts (S7, FR-NC-9, Phase 3.17): one alert per open item that is overdue or due within <see cref="DueDays"/> days, read through the SAME <see cref="ReceivablesReadService.OpenItemsAsync"/>
/// the open-items route uses (so the same BRANCH-scoped <c>company.receivables.view</c> rule and the same due-date-first order; no permission and no rule is invented here, SR-NC-3). An item with no due date never alerts.
/// INERT while no receivable or payable document type is registered (<see cref="NoReceivableDocumentTypes"/>: both lists are empty, so no alert exists). One bounded page per kind is read
/// (<see cref="InboxLimits.ScanPerSource"/>), never the whole register: the page is ordered due date first, so when its last row is still inside the horizon a longer list is reported truncated. Derived on every
/// request, nothing stored. <c>key</c> = the document id (32 hex); <c>status</c> is <c>overdue</c> (due before today) or <c>dueSoon</c>; <c>kind</c> is <c>receivable</c> or <c>payable</c>.
/// </summary>
public sealed class ReceivablesDueAlertSource(ReceivablesReadService receivables, TimeProvider clock) : IInboxAlertSource
{
    /// <summary>Same horizon as the cheque due-soon default (configurable default, no accounting effect).</summary>
    public const int DueDays = 7;

    public string Key => InboxSources.ReceivableDue;

    public async Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(permissions, PermissionCatalog.Codes.ReceivablesView)) return InboxSourceResult<InboxAlert>.Empty;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var horizon = today.AddDays(DueDays);
        var alerts = new List<(DateOnly Due, InboxAlert Alert)>(); var truncated = false;
        foreach (var kind in new[] { ReceivablesReadService.Receivable, ReceivablesReadService.Payable })
        {
            var r = await receivables.OpenItemsAsync(userId, companyId, kind, null, null, 0, InboxLimits.ScanPerSource, ct);
            if (!r.IsOk) continue;                                      // refused, invalid or an invariant violation: no alert, not an error (fail closed; the caller may simply see no branch)
            var page = r.Value!;
            foreach (var item in page.Items)
                if (item.DueDate is { } due && due <= horizon) alerts.Add((due, ToAlert(kind, item, today)));
            if (page.Total > page.Items.Count && page.Items.Count > 0 && page.Items[^1].DueDate is { } last && last <= horizon) truncated = true;
        }
        return new([.. alerts.OrderBy(a => a.Due).ThenBy(a => a.Alert.Key, StringComparer.Ordinal).Select(a => a.Alert)], truncated);
    }

    internal static InboxAlert ToAlert(string kind, OpenItem x, DateOnly today)
    {
        var days = x.DueDate!.Value.DayNumber - today.DayNumber;
        return new(InboxSources.ReceivableDue, x.DocumentId.ToString("N"), "/accounting/receivables", new Dictionary<string, string?>
        {
            ["documentId"] = x.DocumentId.ToString(), ["kind"] = kind, ["status"] = days < 0 ? "overdue" : "dueSoon", ["daysToDue"] = days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["docType"] = x.DocType, ["number"] = x.OfficialNumber, ["partyId"] = x.PartyId.ToString(), ["branchId"] = x.BranchId.ToString(), ["currency"] = x.Currency,
            ["openAmount"] = InboxAdapter.Money(x.OpenAmount), ["dueDate"] = InboxAdapter.Day(x.DueDate.Value),
        });
    }
}
