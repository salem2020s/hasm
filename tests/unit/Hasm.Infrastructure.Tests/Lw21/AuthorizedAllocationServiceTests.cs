using System.Reflection;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw21;

/// <summary>LW-M21 M-D static pins: the allocation write seam is fail-closed by construction. Behavioural runs need PostgreSQL (see lw-m21/VALIDATION notes).</summary>
public sealed class AuthorizedAllocationServiceTests
{
    [Fact]
    public void The_production_gate_is_closed_and_cannot_be_opened_by_the_closed_instance()
    {
        Assert.False(ClosedAllocationWriteGate.Instance.IsOpen);
        Assert.False(new FixedAllocationWriteGate(false).IsOpen);
        Assert.True(new FixedAllocationWriteGate(true).IsOpen);   // test composition only
    }

    [Theory]
    [InlineData(AuthorizedAllocationService.Allocate)]
    [InlineData(AuthorizedAllocationService.UnallocateRequest)]
    [InlineData(AuthorizedAllocationService.UnallocateApprove)]
    public void Every_code_the_seam_checks_exists_in_the_final_catalogue_at_branch_scope(string code)
    {
        Assert.True(PermissionCatalog.Default.TryGet(code, out var permission));
        Assert.Equal(ScopeKind.Branch, permission.Resource.Scope);
    }

    [Fact]
    public void The_unallocation_approval_is_privileged_by_action_and_the_requests_are_not()
    {
        PermissionCatalog.Default.TryGet(AuthorizedAllocationService.UnallocateApprove, out var approve);
        Assert.Equal(PermissionAction.Approve, approve.Action);
        PermissionCatalog.Default.TryGet(AuthorizedAllocationService.UnallocateRequest, out var request);
        Assert.Equal(PermissionAction.Request, request.Action);
    }

    [Fact]
    public void The_gate_is_a_mandatory_constructor_argument_so_no_composition_can_forget_it()
    {
        var ctor = Assert.Single(typeof(AuthorizedAllocationService).GetConstructors());
        Assert.Contains(ctor.GetParameters(), p => p.ParameterType == typeof(IAllocationWriteGate));
    }

    [Fact]
    public async Task The_production_approval_authority_denies_everyone_and_is_a_mandatory_constructor_argument()
    {
        Assert.False(await UnavailableAllocationApprovalAuthority.Instance.MayApproveAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), default));
        Assert.True(await new FixedAllocationApprovalAuthority(true).MayApproveAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), default));   // test composition only
        var ctor = Assert.Single(typeof(AuthorizedAllocationService).GetConstructors());
        Assert.Contains(ctor.GetParameters(), p => p.ParameterType == typeof(IAllocationApprovalAuthority));
        Assert.Equal("allocation_approval_not_authorized", AuthorizedAllocationService.ApprovalNotAuthorizedCode);
    }

    [Fact]
    public void The_allocate_code_is_never_consulted_for_the_approval_of_a_request()
    {
        var text = File.ReadAllText(FindSource("Receivables", "Allocation", "AuthorizedAllocationService.cs"));
        var start = text.IndexOf("public async Task<ConfigResult<AllocationRecordView>> ApproveAsync", StringComparison.Ordinal);
        var end = text.IndexOf("public async Task<ConfigResult<AllocationRecordView>> RequestUnallocationAsync", StringComparison.Ordinal);
        var body = text[start..end];
        Assert.DoesNotContain("Allocate", body.Replace("allocations.", ""));
        Assert.Contains("authority.MayApproveAsync", body);
    }

    [Fact]
    public void The_seam_exposes_exactly_the_four_write_operations_and_nothing_else_public()
    {
        var methods = typeof(AuthorizedAllocationService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => m.Name).OrderBy(n => n).ToArray();
        Assert.Equal(["ApproveAsync", "ApproveUnallocationAsync", "RequestAsync", "RequestUnallocationAsync"], methods);
    }

    [Fact]
    public void The_seam_never_references_the_counting_hook_or_the_journal()
    {
        var text = File.ReadAllText(FindSource("Receivables", "Allocation", "AuthorizedAllocationService.cs"));
        Assert.DoesNotContain("Journal", text);
        Assert.DoesNotContain("CountingHook", text);
        Assert.DoesNotContain("Program", text);
    }

    [Fact]
    public void The_gate_closed_code_is_the_documented_one()
    {
        Assert.Equal("allocation_writes_not_enabled", AuthorizedAllocationService.GateClosedCode);
        Assert.True(typeof(AllocationInput).IsPublic);
    }

    private static string FindSource(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine([dir!.FullName, "src", "backend", "Hasm.Infrastructure", .. parts]);
    }
}
