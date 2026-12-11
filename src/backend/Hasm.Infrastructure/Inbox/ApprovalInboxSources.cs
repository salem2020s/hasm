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
        return new(items, rows.Count > InboxLimits.ScanPerSource);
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
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, JournalStatus.PendingApproval, ct), async h =>
        {
            if (await journal.DecisionRefusalAsync(userId, companyId, h.Id, ct) is not null) return null;
            var v = await journal.GetAsync(userId, companyId, h.Id, ct);
            var stage = v.IsOk && v.Value!.Plan is { Count: > 0 } plan ? ApprovalEligibility.OpenStage(plan)?.Stage : null;
            return Item(h, "pending", h.SubmittedAtUtc ?? h.UpdatedAtUtc, stage, null);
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
        var rejected = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, JournalStatus.Draft, ct), async h =>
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
        var r = await documents.ListPageAsync(user, company, new CommercialDocumentFilter(Status: status, Limit: InboxLimits.ScanPerSource + 1), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CommercialApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CommercialView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, CommercialStatus.Submitted, ct), async d =>
        {
            if (await documents.DecisionRefusalAsync(userId, companyId, d.Id, ct) is not null) return null;
            var progress = await documents.ApprovalProgressAsync(userId, companyId, d.Id, ct);
            var stage = progress.IsOk && progress.Value!.Plan.Count > 0 ? ApprovalEligibility.OpenStage(progress.Value.Plan)?.Stage : null;
            return Item(d, "pending", d.UpdatedAtUtc, stage, null);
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
        var rejected = await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, CommercialStatus.Rejected, ct), async d =>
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
        var r = await documents.ListAsync(user, company, new StockDocumentFilter(null, (int)status, null, null, null, null, null, 0, InboxLimits.ScanPerSource + 1), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, StockDocStatus.Submitted, ct), async s =>
        {
            if (await documents.DecisionRefusalAsync(userId, companyId, s.Id, ct) is not null) return null;
            var d = await documents.GetAsync(userId, companyId, s.Id, ct);
            return d.IsOk ? Item(d.Value!, "pending", d.Value!.SubmittedAtUtc ?? d.Value.UpdatedAtUtc, null) : null;
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StockDocsView)) return InboxSourceResult<InboxItem>.Empty;
        async Task<InboxSourceResult<InboxItem>> Of(StockDocStatus status, string state, bool decided) =>
            await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, status, ct), async s =>
            {
                if (decided && s.UpdatedAtUtc < since) return null;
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
        var r = await stocktakes.ListAsync(user, company, new StocktakeFilter((int)status, null, null, null, null, null, 0, InboxLimits.ScanPerSource + 1), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, StocktakeStatus.Submitted, ct), async s =>
        {
            if (await stocktakes.DecisionRefusalAsync(userId, companyId, s.Id, ct) is not null) return null;
            var d = await stocktakes.GetAsync(userId, companyId, s.Id, ct);
            return d.IsOk ? Item(d.Value!, "pending", d.Value!.SubmittedAtUtc ?? d.Value.UpdatedAtUtc, null) : null;
        });
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.StocktakeView)) return InboxSourceResult<InboxItem>.Empty;
        async Task<InboxSourceResult<InboxItem>> Of(StocktakeStatus status, string state, bool decided) =>
            await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, status, ct), async s =>
            {
                if (decided && s.UpdatedAtUtc < since) return null;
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

    private async Task<IReadOnlyList<CashVoucherView>> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await vouchers.ListPagedAsync(user, company, new CashVoucherFilter(Status: CashVoucherStatus.Submitted, Limit: InboxLimits.ScanPerSource + 1), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), async v =>
            v.Approval is null && await vouchers.DecisionRefusalAsync(userId, companyId, v.Id, ct) is null ? Item(v, "pending", v.UpdatedAtUtc) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashVouchersView)) return InboxSourceResult<InboxItem>.Empty;
        // the voucher row stays Submitted after its approval (the approval is a separate record): approved = an approval exists
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), v => Task.FromResult(
            v.SubmittedBy != userId && v.CreatedBy != userId ? null
            : v.Approval is { } a ? (a.ApprovedAtUtc >= since ? Item(v, "approved", a.ApprovedAtUtc) : null)
            : Item(v, "pending", v.UpdatedAtUtc)));
    }
}

/// <summary>Cash and bank transfers (independent approver, single-step policy; INERT while the D-214 gate is closed). Decide route: <c>POST /api/v1/company/cash-transfers/{id}/approve</c>.</summary>
public sealed class CashTransferInboxSource(CashTransferManagementService transfers) : IApprovalInboxSource
{
    public string Key => InboxSources.CashTransfer;
    private static string Link(Guid id) => $"/accounting/cash-transfers/{id}";

    private static InboxItem Item(CashTransferView v, string state, DateTimeOffset at) =>
        new(InboxSources.CashTransfer, v.Id, "transfer", state, v.Approval?.OfficialNumber, InboxAdapter.Day(v.TransferDate), v.BranchId, InboxAdapter.Money(v.Amount), v.Currency, v.SubmittedBy, at, null, null, v.Revision, Link(v.Id));

    private async Task<IReadOnlyList<CashTransferView>> ListAsync(Guid user, Guid company, CancellationToken ct)
    {
        var r = await transfers.ListPagedAsync(user, company, new CashTransferFilter(Status: CashTransferStatus.Submitted, Limit: InboxLimits.ScanPerSource + 1), ct);
        return r.IsOk ? r.Value!.Items : [];
    }

    public async Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions eff, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersApprove) || !InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), async v =>
            v.Approval is null && await transfers.DecisionRefusalAsync(userId, companyId, v.Id, ct) is null ? Item(v, "pending", v.UpdatedAtUtc) : null);
    }

    public async Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions eff, DateTimeOffset since, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(eff, Codes.CashTransfersView)) return InboxSourceResult<InboxItem>.Empty;
        return await InboxAdapter.CollectAsync(await ListAsync(userId, companyId, ct), v => Task.FromResult(
            v.SubmittedBy != userId && v.CreatedBy != userId ? null
            : v.Approval is { } a ? (a.ApprovedAtUtc >= since ? Item(v, "approved", a.ApprovedAtUtc) : null)
            : Item(v, "pending", v.UpdatedAtUtc)));
    }
}
