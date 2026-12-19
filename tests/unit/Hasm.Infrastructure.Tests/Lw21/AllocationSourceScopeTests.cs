using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw21;

/// <summary>
/// Opus intake M-1 and integration review M-1: BEHAVIOURAL tests of the source-branch scope with fakes. A holder at branch A cannot allocate or un-allocate against a source at branch B; the answer equals the answer for an unknown id
/// and the audited service is never reached. Mutation-checked (see docs/review-records/local-v2-integration-report-2026-12-15.md, section 8).
/// </summary>
public sealed class AllocationSourceScopeTests
{
    private static readonly Guid Company = Guid.NewGuid(), User = Guid.NewGuid(), BranchA = Guid.NewGuid(), BranchB = Guid.NewGuid();
    private static readonly Guid TargetA = Guid.NewGuid(), VoucherA = Guid.NewGuid(), VoucherB = Guid.NewGuid(), DocA = Guid.NewGuid(), DocB = Guid.NewGuid(), Unknown = Guid.NewGuid();

    private sealed class Facts(EffectivePermissions eff) : IAllocationScopeFacts
    {
        public readonly Dictionary<Guid, Guid> Documents = new() { [TargetA] = BranchA, [DocA] = BranchA, [DocB] = BranchB };
        public readonly Dictionary<Guid, Guid> Vouchers = new() { [VoucherA] = BranchA, [VoucherB] = BranchB };
        public Task<EffectivePermissions> EffectiveAsync(Guid u, Guid c, CancellationToken ct) => Task.FromResult(eff);
        public Task<Guid?> BranchOfDocumentAsync(Guid c, Guid id, CancellationToken ct) => Task.FromResult<Guid?>(Documents.TryGetValue(id, out var b) ? b : null);
        public Task<Guid?> BranchOfVoucherAsync(Guid c, Guid id, CancellationToken ct) => Task.FromResult<Guid?>(Vouchers.TryGetValue(id, out var b) ? b : null);
    }

    private sealed class Ops : IAllocationOperations
    {
        public int Calls;
        public readonly Dictionary<Guid, AllocationRecordView> Stored = [];
        private ConfigResult<AllocationRecordView> Reached() { Calls++; return ConfigResult<AllocationRecordView>.Fail(ConfigStatus.Conflict, "reached_audited_service"); }
        public Task<AllocationRecordView?> GetAsync(Guid c, Guid id, CancellationToken ct) => Task.FromResult(Stored.GetValueOrDefault(id));
        public Task<ConfigResult<AllocationRecordView>> RequestAsync(Guid a, Guid c, AllocationInput i, CancellationToken ct) => Task.FromResult(Reached());
        public Task<ConfigResult<AllocationRecordView>> ApproveAsync(Guid a, Guid c, Guid r, CancellationToken ct) => Task.FromResult(Reached());
        public Task<ConfigResult<AllocationRecordView>> RequestUnallocationAsync(Guid a, Guid c, Guid id, decimal? amt, string? reason, string? key, CancellationToken ct) => Task.FromResult(Reached());
        public Task<ConfigResult<AllocationRecordView>> ApproveUnallocationAsync(Guid a, Guid c, Guid r, CancellationToken ct) => Task.FromResult(Reached());
    }

    private static EffectivePermissions BranchHolder(Guid branch, params string[] codes) =>
        new(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Branch, branch, new HashSet<string>(codes))]);

    private static (AuthorizedAllocationService svc, Facts facts, Ops ops) Make(EffectivePermissions eff, bool gateOpen = true)
    {
        var f = new Facts(eff); var o = new Ops();
        return (new AuthorizedAllocationService(f, o, new FixedAllocationWriteGate(gateOpen), new FixedAllocationApprovalAuthority(false)), f, o);
    }

    private static AllocationInput Input(AllocationSourceKind kind, Guid source, Guid? target = null) => new(AllocationDirection.Receivable, kind, source, target ?? TargetA, 10m, null);

    private static AllocationRecordView Stored(Guid id, AllocationSourceKind kind, Guid source) =>
        new(id, 2, AllocationDirection.Receivable, kind, kind == AllocationSourceKind.CashVoucher ? source : null, kind == AllocationSourceKind.Document ? source : null, TargetA, Guid.NewGuid(), "USD", 10m, null, null, null, User, DateTimeOffset.UnixEpoch);

    private static void AssertSourceNotFound(ConfigResult<AllocationRecordView> r, string code)
    {
        Assert.False(r.IsOk);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        var f = Assert.Single(r.Fields!);
        Assert.Equal(("sourceId", code), (f.Field, f.Code));
    }

    [Theory]
    [InlineData(AllocationSourceKind.CashVoucher, "allocation_source_not_found")]
    [InlineData(AllocationSourceKind.Document, "allocation_document_not_found")]
    public async Task A_branch_A_holder_cannot_allocate_a_branch_B_source_and_the_answer_equals_an_unknown_id(AllocationSourceKind kind, string code)
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.Allocate));
        var hiddenId = kind == AllocationSourceKind.CashVoucher ? VoucherB : DocB;
        var hidden = await svc.RequestAsync(User, Company, Input(kind, hiddenId));
        var unknown = await svc.RequestAsync(User, Company, Input(kind, Unknown));
        AssertSourceNotFound(hidden, code);
        AssertSourceNotFound(unknown, code);
        Assert.Equal((hidden.Status, hidden.Code, hidden.Fields![0]), (unknown.Status, unknown.Code, unknown.Fields![0]));
        Assert.Equal(0, ops.Calls);   // the audited service (and so any audit event or row) is never reached
    }

    [Theory]
    [InlineData(AllocationSourceKind.CashVoucher)]
    [InlineData(AllocationSourceKind.Document)]
    public async Task A_visible_source_reaches_the_audited_service(AllocationSourceKind kind)
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.Allocate));
        var r = await svc.RequestAsync(User, Company, Input(kind, kind == AllocationSourceKind.CashVoucher ? VoucherA : DocA));
        Assert.Equal("reached_audited_service", r.Code);
        Assert.Equal(1, ops.Calls);
    }

    [Fact]
    public async Task A_company_wide_holder_reaches_the_audited_service_for_any_branch_source()
    {
        var eff = new EffectivePermissions(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Company, null, new HashSet<string> { AuthorizedAllocationService.Allocate })]);
        var (svc, _, ops) = Make(eff);
        Assert.Equal("reached_audited_service", (await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, VoucherB))).Code);
        Assert.Equal(1, ops.Calls);
    }

    [Fact]
    public async Task The_target_branch_is_still_checked_and_stays_not_found()
    {
        var (svc, f, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.Allocate));
        f.Documents[TargetA] = BranchB;
        var r = await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, VoucherA));
        Assert.Equal(ConfigStatus.NotFound, r.Status);
        Assert.Equal(0, ops.Calls);
    }

    [Fact]
    public async Task A_closed_gate_is_reported_only_after_both_branches_are_visible()
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.Allocate), gateOpen: false);
        Assert.Equal(AuthorizedAllocationService.GateClosedCode, (await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, VoucherA))).Code);
        AssertSourceNotFound(await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, VoucherB)), "allocation_source_not_found");
        Assert.Equal(0, ops.Calls);
    }

    [Fact]
    public async Task An_undefined_kind_or_empty_source_id_is_left_to_the_audited_service_input_rules()
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.Allocate));
        Assert.Equal("reached_audited_service", (await svc.RequestAsync(User, Company, Input((AllocationSourceKind)0, VoucherA))).Code);
        Assert.Equal("reached_audited_service", (await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, Guid.Empty))).Code);
        Assert.Equal(2, ops.Calls);
    }

    [Theory]
    [InlineData(AllocationSourceKind.CashVoucher)]
    [InlineData(AllocationSourceKind.Document)]
    public async Task Request_unallocation_refuses_a_hidden_source_and_reaches_the_service_for_a_visible_one(AllocationSourceKind kind)
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.UnallocateRequest));
        var hidden = Guid.NewGuid(); var visible = Guid.NewGuid();
        ops.Stored[hidden] = Stored(hidden, kind, kind == AllocationSourceKind.CashVoucher ? VoucherB : DocB);
        ops.Stored[visible] = Stored(visible, kind, kind == AllocationSourceKind.CashVoucher ? VoucherA : DocA);
        var h = await svc.RequestUnallocationAsync(User, Company, hidden, null, "r", null);
        var u = await svc.RequestUnallocationAsync(User, Company, Guid.NewGuid(), null, "r", null);
        Assert.Equal((ConfigStatus.NotFound, "allocation_not_found"), (h.Status, h.Code)); Assert.Null(h.Fields);   // L-c: no sourceId field on a route without a sourceId
        Assert.Equal((u.Status, u.Code), (h.Status, h.Code)); Assert.Null(u.Fields);   // same-error rule: hidden equals unknown
        Assert.Equal(0, ops.Calls);
        Assert.Equal("reached_audited_service", (await svc.RequestUnallocationAsync(User, Company, visible, null, "r", null)).Code);
        Assert.Equal(1, ops.Calls);
    }

    [Theory]
    [InlineData(AllocationSourceKind.CashVoucher)]
    [InlineData(AllocationSourceKind.Document)]
    public async Task Approve_unallocation_refuses_a_hidden_source_and_reaches_the_service_for_a_visible_one(AllocationSourceKind kind)
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.UnallocateApprove));
        var hidden = Guid.NewGuid(); var visible = Guid.NewGuid();
        ops.Stored[hidden] = Stored(hidden, kind, kind == AllocationSourceKind.CashVoucher ? VoucherB : DocB);
        ops.Stored[visible] = Stored(visible, kind, kind == AllocationSourceKind.CashVoucher ? VoucherA : DocA);
        var h = await svc.ApproveUnallocationAsync(User, Company, hidden);
        var u = await svc.ApproveUnallocationAsync(User, Company, Guid.NewGuid());
        Assert.Equal((ConfigStatus.NotFound, "allocation_unallocation_request_not_found"), (h.Status, h.Code)); Assert.Null(h.Fields);
        Assert.Equal((u.Status, u.Code), (h.Status, h.Code)); Assert.Null(u.Fields);
        Assert.Equal(0, ops.Calls);
        Assert.Equal("reached_audited_service", (await svc.ApproveUnallocationAsync(User, Company, visible)).Code);
        Assert.Equal(1, ops.Calls);
    }

    [Fact]
    public async Task A_caller_without_the_code_gets_forbidden_before_any_branch_lookup_answer()
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.UnallocateRequest));
        var r = await svc.RequestAsync(User, Company, Input(AllocationSourceKind.CashVoucher, VoucherB));
        Assert.Equal(ConfigStatus.Forbidden, r.Status);
        Assert.Equal(0, ops.Calls);
    }

    [Theory]
    [InlineData(false)]   // unknown target branch
    [InlineData(true)]    // unknown source branch
    public async Task Approve_fails_closed_when_the_branch_of_the_target_or_source_cannot_be_resolved_even_if_the_authority_allows(bool unknownSource)
    {
        var facts = new Facts(BranchHolder(BranchA, AuthorizedAllocationService.Allocate)); var ops = new Ops();
        var svc = new AuthorizedAllocationService(facts, ops, new FixedAllocationWriteGate(true), new FixedAllocationApprovalAuthority(true));
        var id = Guid.NewGuid();
        var good = Stored(id, AllocationSourceKind.CashVoucher, VoucherA);
        ops.Stored[id] = unknownSource ? good with { VoucherId = Unknown } : good with { TargetDocumentId = Unknown };
        var r = await svc.ApproveAsync(User, Company, id);
        Assert.Equal((ConfigStatus.NotFound, "allocation_request_not_found"), (r.Status, r.Code));
        Assert.Equal(0, ops.Calls);
        ops.Stored[id] = good;   // resolvable: reaches the audited service
        Assert.Equal("reached_audited_service", (await svc.ApproveAsync(User, Company, id)).Code);
        Assert.Equal(1, ops.Calls);
    }

    [Fact]
    public async Task Unallocation_routes_answer_a_hidden_target_exactly_like_an_unknown_id()
    {
        var (svc, _, ops) = Make(BranchHolder(BranchA, AuthorizedAllocationService.UnallocateRequest, AuthorizedAllocationService.UnallocateApprove));
        var hidden = Guid.NewGuid();
        ops.Stored[hidden] = Stored(hidden, AllocationSourceKind.CashVoucher, VoucherA) with { TargetDocumentId = DocB };   // target at branch B
        var hr = await svc.RequestUnallocationAsync(User, Company, hidden, null, "r", null); var ur = await svc.RequestUnallocationAsync(User, Company, Guid.NewGuid(), null, "r", null);
        var ha = await svc.ApproveUnallocationAsync(User, Company, hidden); var ua = await svc.ApproveUnallocationAsync(User, Company, Guid.NewGuid());
        Assert.Equal((ConfigStatus.NotFound, "allocation_not_found"), (hr.Status, hr.Code)); Assert.Null(hr.Fields);
        Assert.Equal((ur.Status, ur.Code), (hr.Status, hr.Code)); Assert.Equal(ur.Fields, hr.Fields);
        Assert.Equal((ConfigStatus.NotFound, "allocation_unallocation_request_not_found"), (ha.Status, ha.Code)); Assert.Null(ha.Fields);
        Assert.Equal((ua.Status, ua.Code), (ha.Status, ha.Code)); Assert.Equal(ua.Fields, ha.Fields);
        Assert.Equal(0, ops.Calls);
    }
}
