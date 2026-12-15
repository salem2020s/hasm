using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>N3-T2 workflow gaps on top of ReservationResolutionServiceTests: frozen selected set, replay, over-cover, gate, selection bound, request-then-approve state machine (D-662, 0078 design notes).</summary>
public class ReservationResolutionWorkflowTests
{
    private readonly Guid _company = Guid.NewGuid(), _maker = Guid.NewGuid(), _checker = Guid.NewGuid();
    private readonly FakeResolutionStore _s = new();
    private readonly FakeResolutionAccess _a = new();

    private ReservationResolutionService Svc(bool enabled = true) => new(_s, _a, new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(enabled), new FakePoster(_s));
    private void Grants() { _a.Grant(_maker, ReservationResolutionPermissions.Request, _s.Wh); _a.Grant(_checker, ReservationResolutionPermissions.Approve, _s.Wh); }
    private ResolutionRequest Req(params StockReservation[] rs) => new(_s.RevRef, rs.Select(r => r.Id).ToList(), "need");

    [Fact] public async Task Selected_set_is_frozen_with_revisions_and_quantities_at_the_request()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6, rev: 3); var b = _s.Add(4, rev: 5);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        Assert.Equal(new[] { (a.Id, 3L, 6m), (b.Id, 5L, 4m) }.OrderBy(x => x.Item1).ToList(), p.Selected.Select(s => (s.ReservationId, s.Revision, s.Quantity)).ToList());
        Assert.Equal(p, _s.Resolutions[p.Id]);
    }

    [Fact] public async Task Approval_releases_only_the_selected_set_never_other_reservations()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4); var untouched = _s.Add(1);
        _s.OnHandAfter = 8;   // shortfall 3 over the three holders (11 - 8)
        var p = (await Svc().RequestAsync(_maker, _company, Req(a))).Value!;   // a alone (6) covers 3
        Assert.True((await Svc().ApproveAsync(_checker, _company, p.Id)).IsOk);
        Assert.Equal(ReservationStatus.Released, _s.Rows[a.Id].Status);
        Assert.Equal(ReservationStatus.Active, _s.Rows[b.Id].Status);
        Assert.Equal(ReservationStatus.Active, _s.Rows[untouched.Id].Status);
    }

    [Fact] public async Task Over_cover_of_the_shortfall_is_allowed_no_cap()
    {
        Grants(); _s.OnHandAfter = 9; var a = _s.Add(6); var b = _s.Add(4);   // shortfall 1, select both (10)
        var r = await Svc().RequestAsync(_maker, _company, Req(a, b));
        Assert.True(r.IsOk); Assert.Equal(1m, r.Value!.ShortfallAtSelection);
    }

    [Fact] public async Task Replay_after_approval_releases_nothing_again_and_posts_once()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        Assert.True((await Svc().ApproveAsync(_checker, _company, p.Id)).IsOk);
        var before = (_s.Events.Count, _s.PostCalls, _s.Audit.Count);
        Assert.Equal(ReservationResolutionCodes.NotPending, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(before, (_s.Events.Count, _s.PostCalls, _s.Audit.Count));
    }

    [Fact] public async Task New_request_after_approval_finds_no_conflict_left()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4); var c = _s.Add(1);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        Assert.True((await Svc().ApproveAsync(_checker, _company, p.Id)).IsOk);
        Assert.Equal(ReservationResolutionCodes.NoConflict, (await Svc().RequestAsync(_maker, _company, Req(c))).Code);
    }

    [Fact] public async Task Pending_request_survives_gate_off_and_approval_is_then_refused()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        Assert.Equal(ReservationResolutionCodes.NotEnabled, (await Svc(false).ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(ResolutionStatus.Pending, _s.Resolutions[p.Id].Status);
    }

    [Fact] public async Task Selection_bound_and_empty_guid_are_invalid()
    {
        Grants(); _s.OnHandAfter = 0;
        var many = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToList();
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, new ResolutionRequest(_s.RevRef, many, "x"))).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, new ResolutionRequest(_s.RevRef, [Guid.Empty], "x"))).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, new ResolutionRequest(_s.RevRef, null, "x"))).Status);
        Assert.Equal(0, _s.Units);
    }

    [Fact] public async Task Request_and_approval_run_in_different_units_and_a_request_alone_releases_nothing()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        Assert.Equal(1, _s.Units); Assert.Empty(_s.Events); Assert.Equal(0, _s.PostCalls);
        await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.Equal(2, _s.Units);
    }

    [Fact] public async Task Approval_is_refused_when_the_shortfall_vanished_after_the_request()
    {
        Grants(); _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4);
        var p = (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
        _s.OnHandAfter = 100;   // stock arrived: the conflict no longer exists, so the stale check refuses
        Assert.Equal(ReservationResolutionCodes.Stale, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public void Refusal_codes_are_the_enumerated_stable_set()
    {
        var codes = typeof(ReservationResolutionCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!).OrderBy(x => x).ToList();
        Assert.Equal(new[]
        {
            "resolution_already_pending", "resolution_approver_is_reversal_author", "resolution_not_enabled", "resolution_not_found", "resolution_not_needed", "resolution_not_pending",
            "resolution_requester_is_approver", "resolution_selection_insufficient", "resolution_stale", "reservation_not_found", "reversal_not_found", "reversal_not_postable",
        }.OrderBy(x => x).ToList(), codes);
    }
}
