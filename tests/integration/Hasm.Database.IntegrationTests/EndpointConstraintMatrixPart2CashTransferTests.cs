using Mode = Hasm.Database.IntegrationTests.EndpointConstraintMatrixPart2Tests.Mode;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Constraint-violation matrix, part 2, batch 7: cash transfers without posting (Phase 3.14 slice S3a) on the cash fixture: an idempotent create, a stale-revision race of an edit and the two transitions (submit and cancel; there is no
/// withdrawal), each sent in parallel and once more. The rule, the engine (<see cref="ConstraintRaces"/>) and the completeness list are <see cref="EndpointConstraintMatrixPart2Tests"/>'s. The caller holds the transfer permissions through a
/// test role (they are in no preset role). Disposable cluster only.
/// </summary>
public class EndpointConstraintMatrixPart2CashTransferTests : CashTransferTestBase
{
    private readonly ConstraintRaces races = new(6);

    private Task<ApiResponse?> Race(string what, string[] expected, HttpMethod method, string path, object? body, string cookie, string? ifMatch = null, Mode mode = Mode.One) =>
        races.Run(what, expected, method, path, () => Send(method, path, body, cookie, ifMatch: ifMatch), mode);

    [PostgresFact]
    public async Task Cash_transfers_end_in_a_mapped_4xx_never_a_5xx()
    {
        await StartV();
        var main = await MainBranch(); var a = await Box("ctt1", main, "1101"); var b = await Box("ctt2", main, "1102");
        var cookie = await AsMember(Teller);
        var created = races.Won(await Race("transfer create", ["2xx"], HttpMethod.Post, T, Tb(a, b, "matrix-tkey-0001"), cookie, mode: Mode.Same));
        var id = ConstraintRaces.IdOf(created);
        Assert.Equal(1L, await Rows(CT.Table));
        var updated = races.Won(await Race("transfer update", ["412:revision_conflict"], HttpMethod.Put, $"{T}/{id}", new { transferDate = "2026-03-11", amount = 12m }, cookie, ConstraintRaces.EtagOf(created)));
        var submitted = races.Won(await Race("transfer submit", ["412:revision_conflict", "409:cash_transfer_not_draft"], HttpMethod.Post, $"{T}/{id}/submit", new { }, cookie, ConstraintRaces.EtagOf(updated)));
        await Race("transfer cancel", ["412:revision_conflict", "409:cash_transfer_not_cancellable"], HttpMethod.Post, $"{T}/{id}/cancel", new { reason = "matrix" }, cookie, ConstraintRaces.EtagOf(submitted));
        Assert.Equal((4L, (short)5), (await TRevision(id), await TStatus(id)));
        races.AssertNoFindings();
        races.AssertRan(EndpointConstraintMatrixPart2Tests.Shares[nameof(Cash_transfers_end_in_a_mapped_4xx_never_a_5xx)]);
    }
}
