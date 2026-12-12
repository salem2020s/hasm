using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Inbox;

/// <summary>One entry of the document's own event log (created, submitted, decided, rejected with its note, ...), exactly as the source's detail endpoint returns it.</summary>
public sealed record ActivityEvent(DateTimeOffset AtUtc, string Kind, Guid Actor, long? Revision, string? Note);

/// <summary>One recorded approval decision (journal and commercial plans record each decision; stock documents, stocktakes and cash records keep the single decision on the record).</summary>
public sealed record ActivityDecision(Guid Approver, bool Approved, DateTimeOffset AtUtc, long? Revision, int? Stage, string? Comment);

/// <summary>
/// The read-only activity panel of one document (S3, FR-NC-10): its state, the approval plan of the current revision with progress, the decisions, and the document's own event log. Attachments: the attachment module
/// registers no document subject kind yet (only parties and items), so <see cref="AttachmentsSupported"/> is false and no attachment is listed (never guessed).
/// </summary>
public sealed record DocumentActivity(string DocType, Guid Id, string Status, string? Number, long Revision, IReadOnlyList<ApprovalStageProgress> Plan, IReadOnlyList<ActivityDecision> Decisions,
    IReadOnlyList<ActivityEvent> Events, bool AttachmentsSupported, string Link);

/// <summary>
/// Document activity (S3). Every document is read through its source's management service <c>GetAsync</c>, so the authorization, the refusal codes and the "no existence oracle" answers are exactly the source's own
/// (FR-NC-11: an inaccessible or unknown document gets the source's neutral refusal and no data). Only fields the source's detail endpoint already returns are used (FR-NC-2). Reads only.
/// </summary>
public sealed class DocumentActivityService(JournalManagementService journal, CommercialDocumentManagementService commercial, StockDocumentManagementService stockDocuments, StocktakeManagementService stocktakes,
    CashVoucherManagementService vouchers, CashTransferManagementService transfers)
{
    /// <summary>The document types the activity endpoint knows, equal to the approval source keys.</summary>
    public static readonly IReadOnlyList<string> DocTypes = [InboxSources.Journal, InboxSources.Commercial, InboxSources.StockDocument, InboxSources.Stocktake, InboxSources.CashVoucher, InboxSources.CashTransfer];

    private static string Name<TEnum>(TEnum v) where TEnum : struct, Enum => System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(v.ToString());

    private static ConfigResult<DocumentActivity> Pass<T>(ConfigResult<T> r) => new(r.Status, r.Code, default, r.Fields, r.CurrentRevision);

    public async Task<ConfigResult<DocumentActivity>> GetAsync(Guid user, Guid company, string docType, Guid id, CancellationToken ct = default)
    {
        switch (docType)
        {
            case InboxSources.Journal:
            {
                var r = await journal.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!; var h = v.Header;
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name(h.Status), h.Number, h.Revision, v.Plan ?? [],
                    [.. v.Approvals.Select(a => new ActivityDecision(a.Approver, a.Approved, a.DecidedAtUtc, a.DocumentRevision, a.Stage, a.Comment))],
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name(e.Kind), e.Actor, e.Revision, e.Detail))], false, $"/accounting/journal/{id}"));
            }
            case InboxSources.Commercial:
            {
                var r = await commercial.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!;
                var p = await commercial.ApprovalProgressAsync(user, company, id, ct);
                var plan = p.IsOk ? p.Value!.Plan : [];
                var decisions = p.IsOk ? p.Value!.Decisions.Select(a => new ActivityDecision(a.Approver, a.Approved, a.DecidedAtUtc, a.DocumentRevision, a.Stage, a.Comment)).ToList() : [];
                if (decisions.Count == 0 && v.ApprovedBy is { } by && v.ApprovedAtUtc is { } at) decisions.Add(new ActivityDecision(by, true, at, null, null, null));   // the single independent approval (no plan)
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name(v.Status), v.OfficialNumber, v.Revision, plan, decisions,
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name(e.Kind), e.ActorUserId, e.Revision, e.Reason))], false, $"/commercial/documents/{id}"));
            }
            case InboxSources.StockDocument:
            {
                var r = await stockDocuments.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!;
                List<ActivityDecision> decisions = v.DecidedBy is { } by && v.DecidedAtUtc is { } at && v.Status is (int)StockDocStatus.Approved or (int)StockDocStatus.Rejected
                    ? [new ActivityDecision(by, v.Status == (int)StockDocStatus.Approved, at, null, null, v.DecisionNote)] : [];
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name((StockDocStatus)v.Status), v.Number, v.Revision, [], decisions,
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name((StockEventKind)e.Kind), e.ActorUserId, null, e.Note))], false, $"/inventory/stock-documents/{id}"));
            }
            case InboxSources.Stocktake:
            {
                var r = await stocktakes.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!;
                List<ActivityDecision> decisions = v.DecidedBy is { } by && v.DecidedAtUtc is { } at && v.Status is (int)StocktakeStatus.Approved or (int)StocktakeStatus.Rejected
                    ? [new ActivityDecision(by, v.Status == (int)StocktakeStatus.Approved, at, null, null, v.DecisionNote)] : [];
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name((StocktakeStatus)v.Status), v.Number, v.Revision, [], decisions,
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name((StocktakeEventKind)e.Kind), e.ActorUserId, null, e.Note))], false, $"/inventory/stocktakes/{id}"));
            }
            case InboxSources.CashVoucher:
            {
                var r = await vouchers.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!;
                List<ActivityDecision> decisions = v.Approval is { } a ? [new ActivityDecision(a.ApprovedBy, true, a.ApprovedAtUtc, a.ApprovedRevision, null, null)] : [];
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name(v.Status), v.Approval?.OfficialNumber, v.Revision, [], decisions,
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name(e.Kind), e.ActorUserId, e.Revision, e.Reason))], false, $"/accounting/cash-vouchers/{id}"));
            }
            case InboxSources.CashTransfer:
            {
                var r = await transfers.GetAsync(user, company, id, ct);
                if (!r.IsOk) return Pass(r);
                var v = r.Value!;
                List<ActivityDecision> decisions = v.Approval is { } a ? [new ActivityDecision(a.ApprovedBy, true, a.ApprovedAtUtc, a.ApprovedRevision, null, null)] : [];
                return ConfigResult<DocumentActivity>.Ok(new(docType, id, Name(v.Status), v.Approval?.OfficialNumber, v.Revision, [], decisions,
                    [.. v.Events.Select(e => new ActivityEvent(e.AtUtc, Name(e.Kind), e.ActorUserId, e.Revision, e.Reason))], false, $"/accounting/cash-transfers/{id}"));
            }
            default:
                return ConfigResult<DocumentActivity>.Fail(ConfigStatus.NotFound, "not_found");
        }
    }
}
