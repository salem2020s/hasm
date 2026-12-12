using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Codes = Hasm.Infrastructure.Access.PermissionCatalog.Codes;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// Shared plumbing of the approval adapters (D-576). Every adapter reads ONLY through the source's management service (its permission-scoped list and detail, the same calls the source's own screens use), so the
/// inbox never sees a record the caller could not open on the source screen (SR-NC-3), and keeps a pending item only when the source's own <c>DecisionRefusalAsync</c> (shared with its decide path) answers null.
/// </summary>
internal static class InboxAdapter
{
    internal static bool HoldsAnywhere(EffectivePermissions eff, string code) => eff.Grants.Any(g => g.Permissions.Contains(code));

    internal static string Money(decimal v) => v.ToString(CultureInfo.InvariantCulture);
    internal static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Maps at most <see cref="InboxLimits.ScanPerSource"/> rows (the list was asked for one more to detect truncation); a row mapped to null is skipped.</summary>
    internal static async Task<InboxSourceResult<InboxItem>> CollectAsync<T>(IReadOnlyList<T> rows, Func<T, Task<InboxItem?>> map)
    {
        var items = new List<InboxItem>();
        foreach (var row in rows.Take(InboxLimits.ScanPerSource))
            if (await map(row) is { } item) items.Add(item);
        return new(items, rows.Count > InboxLimits.ScanPerSource || IsMarked(rows));
    }

    /// <summary>
    /// The source lists cap a page at 200 rows, so "one more row" cannot reveal truncation (review M-1): a list whose total exceeds its page is returned as a <see cref="TruncatedList{T}"/>, which
    /// <see cref="CollectAsync{T}"/> and <see cref="CollectDetailedAsync{T}"/> report as truncated.
    /// </summary>
    internal static IReadOnlyList<T> Marked<T>(IReadOnlyList<T> rows, long total) => total > rows.Count ? new TruncatedList<T>(rows) : rows;

    internal sealed class TruncatedList<T>(IReadOnlyList<T> rows) : IReadOnlyList<T>
    {
        public T this[int index] => rows[index];
        public int Count => rows.Count;
        public IEnumerator<T> GetEnumerator() => rows.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static bool IsMarked<T>(IReadOnlyList<T> rows) => rows is TruncatedList<T>;

    /// <summary>Filters a list and keeps its truncation mark.</summary>
    internal static IReadOnlyList<T> Filter<T>(IReadOnlyList<T> rows, Func<T, bool> keep) { IReadOnlyList<T> kept = [.. rows.Where(keep)]; return IsMarked(rows) ? new TruncatedList<T>(kept) : kept; }

    /// <summary>Like <see cref="CollectAsync{T}"/> for adapters that need one detail read per row: at most <see cref="InboxLimits.DetailReadsPerList"/> rows are mapped (review M-2).</summary>
    internal static async Task<InboxSourceResult<InboxItem>> CollectDetailedAsync<T>(IReadOnlyList<T> rows, Func<T, Task<InboxItem?>> map)
    {
        var items = new List<InboxItem>();
        foreach (var row in rows.Take(InboxLimits.DetailReadsPerList))
            if (await map(row) is { } item) items.Add(item);
        return new(items, rows.Count > InboxLimits.DetailReadsPerList || IsMarked(rows));
    }

    internal static InboxSourceResult<InboxItem> Merge(params InboxSourceResult<InboxItem>[] parts) => new([.. parts.SelectMany(p => p.Items)], parts.Any(p => p.Truncated));
}

/// <summary>Journal entries (approval-policy plans with optional role-bound stages). Decide route: <c>POST /api/v1/company/journal/{id}/decision</c>.</summary>
public sealed class JournalInboxSource(JournalManagementService journal) : IApprovalInboxSource
{
    public string Key => InboxSources.Journal;
    private static string Link(Guid id) => $"/accounting/journal/{id}";
    private static string Kind(JournalType t) => t.ToString().ToLowerInvariant();

    private static InboxItem Item(JournalEntrySummary h, string state, DateTimeOffset at, int? stage, string? note) =>
        new(InboxSources.Journal, h.Id, Kind(h.Type), state, h.Number, InboxAdapter.Day(h.EntryDate), h.BranchId, InboxAdapter.Money(h.BaseTotal), h.BaseCurrency, h.SubmittedBy, at, stage, note, h.Revision, Link(h.Id));

    private async Task<IReadOnlyList<JournalEntrySummary>> ListAsync(Guid user, Guid company, JournalStatus status, CancellationToken ct)
    {
        var r = await journal.ListPagedAsync(user, company, new JournalFilter(status, null, null, null, null, InboxLimits.ScanPerSource + 1, 0), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.JournalApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.JournalView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectDetailedAsync(await ListAsync(userId, companyId, JournalStatus.PendingApproval, ct), async h =>
        {
            var (refusal, v) = await journal.DecisionCheckAsync(userId, companyId, h.Id, ct);   // the entry the check loaded is reused (no second read)
            if (refusal is not null || v is null) return null;
            var stage = v.Plan is { Count: > 0 } plan ? ApprovalEligibility.OpenStage(plan)?.Stage : null;
            return Item(v.Header, "pending", v.Header.SubmittedAtUtc ?? v.Header.UpdatedAtUtc, stage, null);
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.JournalView)) return InboxSourceResult<InboxItem>.Empty;
        static bool Mine(JournalEntrySummary h, Guid u) => h.SubmittedBy == u || h.CreatedBy == u;
        var pending = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, JournalStatus.PendingApproval, ct),
            h => Task.FromResult(Mine(h, userId) ? Item(h, "pending", h.SubmittedAtUtc ?? h.UpdatedAtUtc, null, null) : null));
        var approved = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, JournalStatus.Approved, ct),
            h => Task.FromResult(Mine(h, userId) && h.UpdatedAtUtc >= since ? Item(h, "approved", h.UpdatedAtUtc, null, null) : null));
        // a rejection returns the entry to Draft (with a new revision) and records the comment as the Rejected event: the caller's recent drafts are checked for it
        // L-3: the per-row detail read is bounded (DetailReadsPerList) and only rows that can still qualify are read
        var rejected = await InboxAdapter.CollectDetailedAsync(InboxAdapter.Filter(await ListAsync(userId, companyId, JournalStatus.Draft, ct), h => h.CreatedBy == userId && h.UpdatedAtUtc >= since), async h =>
        {
            if (h.CreatedBy != userId || h.UpdatedAtUtc < since) return null;
            var v = await journal.GetAsync(userId, companyId, h.Id, ct);
            if (!v.IsOk) return null;
            var last = v.Value!.Events.LastOrDefault(e => e.Kind is not (JournalEventKind.Updated or JournalEventKind.Created));
            return last is { Kind: JournalEventKind.Rejected } && last.AtUtc >= since ? Item(h, "rejected", last.AtUtc, null, last.Detail) : null;
        });
        return InboxAdapter.Merge(pending, approved, rejected);
    }
}

/// <summary>Commercial documents (independent approver, optional staged plan with role-bound stages, S5a). Decide routes: <c>POST /api/v1/company/commercial-documents/{id}/approve|reject</c>.</summary>
public sealed class CommercialInboxSource(CommercialDocumentManagementService documents) : IApprovalInboxSource
{
    public string Key => InboxSources.Commercial;
    private static string Link(Guid id) => $"/commercial/documents/{id}";

    private static InboxItem Item(CommercialDocumentView d, string state, DateTimeOffset at, int? stage, string? note) =>
        new(InboxSources.Commercial, d.Id, d.DocType, state, d.OfficialNumber, InboxAdapter.Day(d.DocumentDate), d.BranchId, d.TotalGross is { } g ? InboxAdapter.Money(g) : null, d.Currency, d.SubmittedBy, at, stage, note, d.Revision, Link(d.Id));

    private async Task<IReadOnlyList<CommercialDocumentView>> ListAsync(Guid user, Guid company, CommercialStatus status, CancellationToken ct)
    {
        var r = await documents.ListPageAsync(user, company, new CommercialDocumentFilter(Status: status, Limit: InboxLimits.ScanPerSource), ct);
        return r.IsOk ? InboxAdapter.Marked(r.Value!.Items, r.Value.Total) : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CommercialApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CommercialView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectDetailedAsync(await ListAsync(userId, companyId, CommercialStatus.Submitted, ct), async d =>
        {
            var (refusal, v, stage) = await documents.DecisionCheckAsync(userId, companyId, d.Id, ct);   // the document and its open stage as the check loaded them (no second read)
            return refusal is null && v is not null ? Item(v, "pending", v.UpdatedAtUtc, stage, null) : null;
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CommercialView)) return InboxSourceResult<InboxItem>.Empty;
        static bool Mine(CommercialDocumentView d, Guid u) => d.SubmittedBy == u || d.CreatedBy == u;
        var pending = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, CommercialStatus.Submitted, ct),
            d => Task.FromResult(Mine(d, userId) ? Item(d, "pending", d.UpdatedAtUtc, null, null) : null));
        var approved = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, CommercialStatus.Approved, ct),
            d => Task.FromResult(Mine(d, userId) && (d.ApprovedAtUtc ?? d.UpdatedAtUtc) >= since ? Item(d, "approved", d.ApprovedAtUtc ?? d.UpdatedAtUtc, null, null) : null));
        var rejected = await InboxAdapter.CollectDetailedAsync(InboxAdapter.Filter(await ListAsync(userId, companyId, CommercialStatus.Rejected, ct), d => Mine(d, userId) && d.UpdatedAtUtc >= since), async d =>
        {
            if (!Mine(d, userId) || d.UpdatedAtUtc < since) return null;
            var full = await documents.GetAsync(userId, companyId, d.Id, ct);
            var ev = full.IsOk ? full.Value!.Events.LastOrDefault(e => e.Kind == CommercialEventKind.Rejected) : null;
            return Item(d, "rejected", ev?.AtUtc ?? d.UpdatedAtUtc, null, ev?.Reason);
        });
        return InboxAdapter.Merge(pending, approved, rejected);
    }
}

/// <summary>Stock receipts, issues and transfers (warehouse-scoped, the submitter never approves). Decide routes: <c>POST /api/v1/company/stock-documents/{id}/approve|reject</c>.</summary>
public sealed class StockDocumentInboxSource(StockDocumentManagementService documents) : IApprovalInboxSource
{
    public string Key => InboxSources.StockDocument;
    private static string Link(Guid id) => $"/inventory/stock-documents/{id}";
    private static string Kind(int t) => ((StockDocType)t).ToString().ToLowerInvariant();

    private static InboxItem Item(StockDocumentView d, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.StockDocument, d.Id, Kind(d.DocType), state, d.Number, d.DocumentDate, d.BranchId, null, null, d.SubmittedBy, at, null, note, d.Revision, Link(d.Id));

    private async Task<IReadOnlyList<StockDocumentSummary>> ListAsync(Guid user, Guid company, StockDocStatus status, CancellationToken ct)
    {
        var r = await documents.ListAsync(user, company, new StockDocumentFilter(null, (int)status, null, null, null, null, null, 0, InboxLimits.ScanPerSource), ct);
        return r.IsOk ? InboxAdapter.Marked(r.Value!.Items, r.Value.Total) : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, StockDocStatus.Submitted, ct), async s =>
        {
            var (refusal, d) = await documents.DecisionCheckAsync(userId, companyId, s.Id, ct);   // reused: no second read
            return refusal is null && d is not null ? Item(d, "pending", d.SubmittedAtUtc ?? d.UpdatedAtUtc, null) : null;
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsView)) return InboxSourceResult<InboxItem>.Empty;
        // the list rows carry no author, so authorship needs the detail: at most InboxLimits.DetailReadsPerList details per status are read (review M-2), the rest is reported truncated
        async Task<InboxSourceResult<InboxItem>> Of(StockDocStatus status, string state, bool decided) =>
            await InboxAdapter.CollectDetailedAsync(InboxAdapter.Filter(await ListAsync(userId, companyId, status, ct), s => !decided || s.UpdatedAtUtc >= since), async s =>
            {
                var r = await documents.GetAsync(userId, companyId, s.Id, ct);
                if (!r.IsOk) return null;
                var d = r.Value!;
                if (d.SubmittedBy != userId && d.CreatedBy != userId) return null;
                return Item(d, state, decided ? d.DecidedAtUtc ?? d.UpdatedAtUtc : d.SubmittedAtUtc ?? d.UpdatedAtUtc, state == "rejected" ? d.DecisionNote : null);
            });
        return InboxAdapter.Merge(await Of(StockDocStatus.Submitted, "pending", false), await Of(StockDocStatus.Approved, "approved", true), await Of(StockDocStatus.Rejected, "rejected", true));
    }
}

/// <summary>Stocktakes (warehouse-scoped, the submitter never approves). Decide routes: <c>POST /api/v1/company/stocktakes/{id}/approve|reject</c>.</summary>
public sealed class StocktakeInboxSource(StocktakeManagementService stocktakes) : IApprovalInboxSource
{
    public string Key => InboxSources.Stocktake;
    private static string Link(Guid id) => $"/inventory/stocktakes/{id}";

    private static InboxItem Item(StocktakeView d, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.Stocktake, d.Id, "stocktake", state, d.Number, d.CountDate, d.BranchId, null, null, d.SubmittedBy, at, null, note, d.Revision, Link(d.Id));

    private async Task<IReadOnlyList<StocktakeSummary>> ListAsync(Guid user, Guid company, StocktakeStatus status, CancellationToken ct)
    {
        var r = await stocktakes.ListAsync(user, company, new StocktakeFilter((int)status, null, null, null, null, null, 0, InboxLimits.ScanPerSource), ct);
        return r.IsOk ? InboxAdapter.Marked(r.Value!.Items, r.Value.Total) : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, StocktakeStatus.Submitted, ct), async s =>
        {
            var (refusal, d) = await stocktakes.DecisionCheckAsync(userId, companyId, s.Id, ct);   // reused: no second read
            return refusal is null && d is not null ? Item(d, "pending", d.SubmittedAtUtc ?? d.UpdatedAtUtc, null) : null;
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeView)) return InboxSourceResult<InboxItem>.Empty;
        // the list rows carry no author: bounded detail reads per status as for stock documents (review M-2)
        async Task<InboxSourceResult<InboxItem>> Of(StocktakeStatus status, string state, bool decided) =>
            await InboxAdapter.CollectDetailedAsync(InboxAdapter.Filter(await ListAsync(userId, companyId, status, ct), s => !decided || s.UpdatedAtUtc >= since), async s =>
            {
                var r = await stocktakes.GetAsync(userId, companyId, s.Id, ct);
                if (!r.IsOk) return null;
                var d = r.Value!;
                if (d.SubmittedBy != userId && d.CreatedBy != userId) return null;
                return Item(d, state, decided ? d.DecidedAtUtc ?? d.UpdatedAtUtc : d.SubmittedAtUtc ?? d.UpdatedAtUtc, state == "rejected" ? d.DecisionNote : null);
            });
        return InboxAdapter.Merge(await Of(StocktakeStatus.Submitted, "pending", false), await Of(StocktakeStatus.Approved, "approved", true), await Of(StocktakeStatus.Rejected, "rejected", true));
    }
}

/// <summary>Cash and bank vouchers (independent approver, single-step policy; INERT while the D-214 gate is closed: then nothing is decidable and nothing is offered). Decide route: <c>POST /api/v1/company/cash-vouchers/{id}/approve</c>.</summary>
public sealed class CashVoucherInboxSource(CashVoucherManagementService vouchers) : IApprovalInboxSource
{
    public string Key => InboxSources.CashVoucher;
    private static string Link(Guid id) => $"/accounting/cash-vouchers/{id}";

    private static InboxItem Item(CashVoucherView v, string state, DateTimeOffset at) =>
        new(InboxSources.CashVoucher, v.Id, v.Kind.ToString().ToLowerInvariant(), state, v.Approval?.OfficialNumber, InboxAdapter.Day(v.VoucherDate), v.BranchId, InboxAdapter.Money(v.Total), v.Currency, v.SubmittedBy, at, null, null, v.Revision, Link(v.Id));

    /// <summary>The source's own list (its page cap is 200, so truncation is judged from its total). The list rows carry no approval record (review M-1): decided state is read per own row.</summary>
    private async Task<(IReadOnlyList<CashVoucherView> Rows, bool Truncated)> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await vouchers.ListPagedAsync(user, company, new CashVoucherFilter(Status: CashVoucherStatus.Submitted, Limit: InboxLimits.ScanPerSource), ct);
        return r.IsOk ? (r.Value!.Items, r.Value.Total > r.Value.Items.Count) : ([], false);
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersView)) return InboxSourceResult<InboxItem>.Empty;
        var (rows, truncated) = await ListAsync(userId, companyId, ct);
        var r = await InboxAdapter.CollectAsync(rows, async v => await vouchers.DecisionRefusalAsync(userId, companyId, v.Id, ct) is null ? Item(v, "pending", v.UpdatedAtUtc) : null);
        return r with { Truncated = r.Truncated || truncated };
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersView)) return InboxSourceResult<InboxItem>.Empty;
        // the record stays Submitted after its approval (the approval is a separate record the list does not carry): the caller's own rows are read in detail, bounded (review M-1/M-2)
        var (rows, truncated) = await ListAsync(userId, companyId, ct);
        var r = await InboxAdapter.CollectDetailedAsync([.. rows.Where(v => v.SubmittedBy == userId || v.CreatedBy == userId)], async row =>
        {
            var d = await vouchers.GetAsync(userId, companyId, row.Id, ct);
            if (!d.IsOk) return null;
            var v = d.Value!;
            return v.Approval is { } a ? (a.ApprovedAtUtc >= since ? Item(v, "approved", a.ApprovedAtUtc) : null) : Item(v, "pending", v.UpdatedAtUtc);
        });
        return r with { Truncated = r.Truncated || truncated };
    }
}

/// <summary>Cash and bank transfers (independent approver, single-step policy; INERT while the D-214 gate is closed). Decide route: <c>POST /api/v1/company/cash-transfers/{id}/approve</c>.</summary>
public sealed class CashTransferInboxSource(CashTransferManagementService transfers) : IApprovalInboxSource
{
    public string Key => InboxSources.CashTransfer;
    private static string Link(Guid id) => $"/accounting/cash-transfers/{id}";

    private static InboxItem Item(CashTransferView v, string state, DateTimeOffset at) =>
        new(InboxSources.CashTransfer, v.Id, "transfer", state, v.Approval?.OfficialNumber, InboxAdapter.Day(v.TransferDate), v.BranchId, InboxAdapter.Money(v.Amount), v.Currency, v.SubmittedBy, at, null, null, v.Revision, Link(v.Id));

    /// <summary>The source's own list (its page cap is 200, so truncation is judged from its total). The list rows carry no approval record (review M-1): decided state is read per own row.</summary>
    private async Task<(IReadOnlyList<CashTransferView> Rows, bool Truncated)> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await transfers.ListPagedAsync(user, company, new CashTransferFilter(Status: CashTransferStatus.Submitted, Limit: InboxLimits.ScanPerSource), ct);
        return r.IsOk ? (r.Value!.Items, r.Value.Total > r.Value.Items.Count) : ([], false);
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersView)) return InboxSourceResult<InboxItem>.Empty;
        var (rows, truncated) = await ListAsync(userId, companyId, ct);
        var r = await InboxAdapter.CollectAsync(rows, async v => await transfers.DecisionRefusalAsync(userId, companyId, v.Id, ct) is null ? Item(v, "pending", v.UpdatedAtUtc) : null);
        return r with { Truncated = r.Truncated || truncated };
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersView)) return InboxSourceResult<InboxItem>.Empty;
        // the record stays Submitted after its approval (the approval is a separate record the list does not carry): the caller's own rows are read in detail, bounded (review M-1/M-2)
        var (rows, truncated) = await ListAsync(userId, companyId, ct);
        var r = await InboxAdapter.CollectDetailedAsync([.. rows.Where(v => v.SubmittedBy == userId || v.CreatedBy == userId)], async row =>
        {
            var d = await transfers.GetAsync(userId, companyId, row.Id, ct);
            if (!d.IsOk) return null;
            var v = d.Value!;
            return v.Approval is { } a ? (a.ApprovedAtUtc >= since ? Item(v, "approved", a.ApprovedAtUtc) : null) : Item(v, "pending", v.UpdatedAtUtc);
        });
        return r with { Truncated = r.Truncated || truncated };
    }
}

/// <summary>
/// Exceptional fiscal reopening requests (company-wide permissions; the requester never approves; the requester must still hold the request permission). The source's list deliberately exposes no user id
/// (only "mine"), so <see cref="InboxItem.RequestedBy"/> stays null here (FR-NC-2). Decide routes: <c>POST /api/v1/company/fiscal-reopen-requests/{id}/approve|deny</c>.
/// </summary>
public sealed class FiscalReopenInboxSource(Hasm.Infrastructure.CompanyConfiguration.FiscalCalendarManagementService calendar) : IApprovalInboxSource
{
    public string Key => InboxSources.FiscalReopen;
    private const string Link = "/company/fiscal-years";

    private static InboxItem Item(Hasm.Infrastructure.CompanyConfiguration.FiscalReopenRequestView r, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.FiscalReopen, r.Id, r.Target == Hasm.Infrastructure.CompanyConfiguration.FiscalReopenTarget.Period ? "period" : "year", state, null, r.StartDate is { } d ? InboxAdapter.Day(d) : null,
            null, null, null, null, at, null, note, r.Revision, Link);

    private async Task<IReadOnlyList<Hasm.Infrastructure.CompanyConfiguration.FiscalReopenRequestView>> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await calendar.ListRequestsAsync(user, company, ct);
        return r.IsOk ? [.. r.Value!.OrderByDescending(x => x.RequestedAtUtc).Take(InboxLimits.ScanPerSource + 1)] : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.FiscalReopenApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.FiscalReopenView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync((await ListAsync(userId, companyId, ct)).Where(r => r.Status == Hasm.Infrastructure.CompanyConfiguration.FiscalReopenStatus.Pending).ToList(), async r =>
            await calendar.DecisionRefusalAsync(userId, companyId, r.Id, ct) is null ? Item(r, "pending", r.RequestedAtUtc, null) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.FiscalReopenView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), r => Task.FromResult(
            r.RequestedBy != userId ? null
            : r.Status switch
            {
                Hasm.Infrastructure.CompanyConfiguration.FiscalReopenStatus.Pending => Item(r, "pending", r.RequestedAtUtc, null),
                Hasm.Infrastructure.CompanyConfiguration.FiscalReopenStatus.Approved when r.DecidedAtUtc >= since => Item(r, "approved", r.DecidedAtUtc!.Value, null),
                Hasm.Infrastructure.CompanyConfiguration.FiscalReopenStatus.Denied when r.DecidedAtUtc >= since => Item(r, "rejected", r.DecidedAtUtc!.Value, r.DecisionNote),
                _ => null,
            }));
    }
}

/// <summary>Import batches (mandatory independent approval: never the creator or the submitter; one decision per approver per revision). Decide route: <c>POST /api/v1/company/imports/{id}/approve|reject</c>.</summary>
public sealed class ImportInboxSource(Hasm.Infrastructure.Imports.ImportManagementService imports) : IApprovalInboxSource
{
    public string Key => InboxSources.Import;
    private static string Link(Guid id) => $"/company/imports/{id}";

    private static InboxItem Item(Hasm.Infrastructure.Imports.ImportBatchView b, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.Import, b.Id, b.AdapterCode, state, null, null, null, null, null, b.SubmittedBy, at, null, note, b.Revision, Link(b.Id));

    private async Task<IReadOnlyList<Hasm.Infrastructure.Imports.ImportBatchView>> ListAsync(Guid user, Guid company, Hasm.Infrastructure.Imports.ImportStatus status, CancellationToken ct)
    {
        var r = await imports.ListAsync(user, company, new Hasm.Infrastructure.Imports.ImportListFilter(status, null, InboxLimits.ScanPerSource, 0), ct);
        return r.IsOk ? InboxAdapter.Marked(r.Value!, r.Value!.Count >= InboxLimits.ScanPerSource ? long.MaxValue : r.Value.Count) : [];   // the import list carries no total: a full page is treated as possibly truncated
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.ImportsApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.ImportsView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, Hasm.Infrastructure.Imports.ImportStatus.Submitted, ct), async b =>
            await imports.DecisionRefusalAsync(userId, companyId, b.Id, ct) is null ? Item(b, "pending", b.SubmittedAtUtc ?? b.UpdatedAtUtc, null) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.ImportsView)) return InboxSourceResult<InboxItem>.Empty;
        static bool Mine(Hasm.Infrastructure.Imports.ImportBatchView b, Guid u) => b.SubmittedBy == u || b.CreatedBy == u;
        var pending = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, Hasm.Infrastructure.Imports.ImportStatus.Submitted, ct),
            b => Task.FromResult(Mine(b, userId) ? Item(b, "pending", b.SubmittedAtUtc ?? b.UpdatedAtUtc, null) : null));
        var approved = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, Hasm.Infrastructure.Imports.ImportStatus.Approved, ct),
            b => Task.FromResult(Mine(b, userId) && b.UpdatedAtUtc >= since ? Item(b, "approved", b.UpdatedAtUtc, null) : null));
        var rejected = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, Hasm.Infrastructure.Imports.ImportStatus.Rejected, ct), async b =>
        {
            if (!Mine(b, userId) || b.UpdatedAtUtc < since) return null;
            var ev = await imports.EventsAsync(userId, companyId, b.Id, ct);
            var last = ev.IsOk ? ev.Value!.LastOrDefault(e => e.Kind == Hasm.Infrastructure.Imports.ImportEventKind.Rejected) : null;
            return Item(b, "rejected", last?.AtUtc ?? b.UpdatedAtUtc, last?.Detail["comment"]?.GetValue<string>());
        });
        return InboxAdapter.Merge(pending, approved, rejected);
    }
}

/// <summary>Company mode-policy drafts per business flow (G7; company-wide permissions; an independent approver). Decide routes: <c>POST /api/v1/company/flow-mode/drafts/{id}/approve|reject</c>.</summary>
public sealed class FlowModeInboxSource(Hasm.Infrastructure.FlowMode.FlowModePolicyManagementService flowMode) : IApprovalInboxSource
{
    public string Key => InboxSources.FlowMode;
    private const string Link = "/company/flow-mode";

    private static InboxItem Item(Hasm.Infrastructure.FlowMode.FlowModeDraftView d, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.FlowMode, d.Id, d.Flow, state, null, null, null, null, null, d.SubmittedBy, at, null, note, d.Revision, Link);

    private async Task<IReadOnlyList<Hasm.Infrastructure.FlowMode.FlowModeDraftView>> ListAsync(Guid user, Guid company, string status, CancellationToken ct)
    {
        var r = await flowMode.ListDraftsAsync(user, company, null, status, ct);
        return r.IsOk ? [.. r.Value!.OrderByDescending(d => d.UpdatedAtUtc).Take(InboxLimits.ScanPerSource + 1)] : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.FlowModeApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.FlowModeView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, "submitted", ct), async d =>
            await flowMode.DecisionRefusalAsync(userId, companyId, d.Id, ct) is null ? Item(d, "pending", d.SubmittedAtUtc ?? d.UpdatedAtUtc, null) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.FlowModeView)) return InboxSourceResult<InboxItem>.Empty;
        static bool Mine(Hasm.Infrastructure.FlowMode.FlowModeDraftView d, Guid u) => d.SubmittedBy == u || d.CreatedBy == u;
        async Task<InboxSourceResult<InboxItem>> Of(string status, string state, bool decided) =>
            await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, status, ct), d => Task.FromResult(
                !Mine(d, userId) ? null
                : !decided ? Item(d, state, d.SubmittedAtUtc ?? d.UpdatedAtUtc, null)
                : (d.DecidedAtUtc ?? d.UpdatedAtUtc) >= since ? Item(d, state, d.DecidedAtUtc ?? d.UpdatedAtUtc, state == "rejected" ? d.DecisionReason : null) : null));
        return InboxAdapter.Merge(await Of("submitted", "pending", false), await Of("approved", "approved", true), await Of("rejected", "rejected", true));
    }
}

/// <summary>Commercial-accounting mapping drafts (company-wide permissions; an independent approver). Decide routes: <c>POST /api/v1/company/commercial-accounting/drafts/{id}/approve|reject</c>.</summary>
public sealed class CommercialAccountingInboxSource(Hasm.Infrastructure.CommercialAccounting.CommercialAccountingManagementService mappings) : IApprovalInboxSource
{
    public string Key => InboxSources.CommercialAccounting;
    private const string Link = "/company/commercial-accounting";

    private static InboxItem Item(Hasm.Infrastructure.CommercialAccounting.MappingDraftView d, string state, DateTimeOffset at, string? note) =>
        new(InboxSources.CommercialAccounting, d.Id, "mapping", state, null, null, null, null, null, d.SubmittedBy, at, null, note, d.Revision, Link);

    private async Task<IReadOnlyList<Hasm.Infrastructure.CommercialAccounting.MappingDraftView>> ListAsync(Guid user, Guid company, string status, CancellationToken ct)
    {
        var r = await mappings.ListDraftsAsync(user, company, status, ct);
        return r.IsOk ? [.. r.Value!.OrderByDescending(d => d.UpdatedAtUtc).Take(InboxLimits.ScanPerSource + 1)] : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CommercialAccountingApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CommercialAccountingView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, "submitted", ct), async d =>
            await mappings.DecisionRefusalAsync(userId, companyId, d.Id, ct) is null ? Item(d, "pending", d.SubmittedAtUtc ?? d.UpdatedAtUtc, null) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CommercialAccountingView)) return InboxSourceResult<InboxItem>.Empty;
        static bool Mine(Hasm.Infrastructure.CommercialAccounting.MappingDraftView d, Guid u) => d.SubmittedBy == u || d.CreatedBy == u;
        async Task<InboxSourceResult<InboxItem>> Of(string status, string state, bool decided) =>
            await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, status, ct), d => Task.FromResult(
                !Mine(d, userId) ? null
                : !decided ? Item(d, state, d.SubmittedAtUtc ?? d.UpdatedAtUtc, null)
                : (d.DecidedAtUtc ?? d.UpdatedAtUtc) >= since ? Item(d, state, d.DecidedAtUtc ?? d.UpdatedAtUtc, state == "rejected" ? d.DecisionReason : null) : null));
        return InboxAdapter.Merge(await Of("submitted", "pending", false), await Of("approved", "approved", true), await Of("rejected", "rejected", true));
    }
}

/// <summary>Attachment-retention policy drafts (company-wide permissions; the drafter never approves). Decide route: <c>POST /api/v1/company/attachment-retention/policies/{id}/approve</c>.</summary>
public sealed class RetentionPolicyInboxSource(Hasm.Infrastructure.Attachments.AttachmentRetentionManagementService retention) : IApprovalInboxSource
{
    public string Key => InboxSources.RetentionPolicy;
    private const string Link = "/company/attachment-retention";

    private static InboxItem Item(Hasm.Infrastructure.Attachments.RetentionPolicyVersionView p, string state, DateTimeOffset at) =>
        new(InboxSources.RetentionPolicy, p.Id, InboxSources.RetentionPolicy, state, p.Version.ToString(CultureInfo.InvariantCulture), InboxAdapter.Day(p.EffectiveFrom), null, null, null, p.DraftedBy, at, null, null, p.Revision, Link);

    private async Task<IReadOnlyList<Hasm.Infrastructure.Attachments.RetentionPolicyVersionView>> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await retention.ListPoliciesAsync(user, company, ct);
        return r.IsOk ? [.. r.Value!.OrderByDescending(p => p.DraftedAtUtc).Take(InboxLimits.ScanPerSource + 1)] : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.RetentionApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.RetentionView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync([.. (await ListAsync(userId, companyId, ct)).Where(p => p.Status == Hasm.Infrastructure.Attachments.RetentionPolicyStatus.Draft)], async p =>
            await retention.DecisionRefusalAsync(userId, companyId, p.Id, ct) is null ? Item(p, "pending", p.DraftedAtUtc) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.RetentionView)) return InboxSourceResult<InboxItem>.Empty;
        // a draft is pending until approved; there is no rejection (a draft is superseded or stays a draft)
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), p => Task.FromResult(
            p.DraftedBy != userId ? null
            : p.Status == Hasm.Infrastructure.Attachments.RetentionPolicyStatus.Draft ? Item(p, "pending", p.DraftedAtUtc)
            : p.ApprovedAtUtc is { } at && at >= since ? Item(p, "approved", at) : null));
    }
}
