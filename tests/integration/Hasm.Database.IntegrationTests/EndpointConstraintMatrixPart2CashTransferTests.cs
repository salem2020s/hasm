using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Mode = Hasm.Database.IntegrationTests.EndpointConstraintMatrixPart2Tests.Mode;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid;
using Hasm.Infrastructure.Cash;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Constraint-violation matrix, part 2, batch 7: cash transfers without posting (Phase 3.14 slice S3a) on the cash fixture: an idempotent create, a stale-revision race of an edit and the two transitions (submit and cancel; there is no
/// withdrawal), each sent in parallel and once more. The rule, the engine (<see cref="ConstraintRaces"/>) and the completeness list are <see cref="EndpointConstraintMatrixPart2Tests"/>'s. The caller holds the transfer permissions through a
/// test role (they are in no preset role). Disposable cluster only.
/// </summary>
public class EndpointConstraintMatrixPart2CashTransferTests : CashTransferPostingTestBase
{
    private readonly ConstraintRaces races = new(6);

    private Task<ApiResponse?> Race(string what, string[] expected, HttpMethod method, string path, object? body, string cookie, string? ifMatch = null, Mode mode = Mode.One) =>
        races.Run(what, expected, method, path, () => Send(method, path, body, cookie, ifMatch: ifMatch), mode);

    [PostgresFact]
    public async Task Cash_transfers_end_in_a_mapped_4xx_never_a_5xx()
    {
        await StartP(); await OpenGate();   // S3b: the approve and reverse routes are raced too, which needs the open gate, a fiscal year and the two cashboxes of the posting tests
        var a = BoxA; var b = BoxB;
        var cookie = Maker;
        var created = races.Won(await Race("transfer create", ["2xx"], HttpMethod.Post, T, Tb(a, b, "matrix-tkey-0001"), cookie, mode: Mode.Same));
        var id = ConstraintRaces.IdOf(created);
        Assert.Equal(1L, await Rows(CT.Table));
        var updated = races.Won(await Race("transfer update", ["412:revision_conflict"], HttpMethod.Put, $"{T}/{id}", new { transferDate = "2026-03-11", amount = 12m }, cookie, ConstraintRaces.EtagOf(created)));
        var submitted = races.Won(await Race("transfer submit", ["412:revision_conflict", "409:cash_transfer_not_draft"], HttpMethod.Post, $"{T}/{id}/submit", new { }, cookie, ConstraintRaces.EtagOf(updated)));
        await Race("transfer cancel", ["412:revision_conflict", "409:cash_transfer_not_cancellable"], HttpMethod.Post, $"{T}/{id}/cancel", new { reason = "matrix" }, cookie, ConstraintRaces.EtagOf(submitted));
        Assert.Equal((4L, (short)5), (await TRevision(id), await TStatus(id)));
        // approval: one key of work in parallel and once more by the SAME approver answers the same transfer (the first writes, the others replay); then the privileged reverse: exactly one wins, the others refuse
        await Fund(GlA, 100m);
        var (t2, rev2) = await SubmittedT("matrix-tkey-0002", 10m);
        var approver = await Approver();
        races.Won(await Race("transfer approve", ["2xx"], HttpMethod.Post, $"{T}/{t2}/approve", new { }, approver, $"\"{rev2}\"", Mode.Same));
        Assert.Equal((1L, 1L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'")));
        races.Won(await Race("transfer reverse", ["409:cash_transfer_already_reversed", "409:concurrent_change"], HttpMethod.Post, $"{T}/{t2}/reverse", new { reason = "matrix" }, approver, $"\"{rev2}\""));
        Assert.Equal((1L, 1L), (await Rows(VD.Table), await Events(CashTransferAuditEvents.Reversed)));
        races.AssertNoFindings();
        races.AssertRan(EndpointConstraintMatrixPart2Tests.Shares[nameof(Cash_transfers_end_in_a_mapped_4xx_never_a_5xx)]);
    }
}
