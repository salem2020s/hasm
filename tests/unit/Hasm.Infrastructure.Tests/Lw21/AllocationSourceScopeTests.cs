using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw21;

/// <summary>Opus intake M-1: the allocation seam authorizes the SOURCE voucher/document branch too, and answers a hidden source exactly like an unknown id (no existence disclosure).</summary>
public sealed class AllocationSourceScopeTests
{
    private static readonly Guid BranchA = Guid.NewGuid(), BranchB = Guid.NewGuid();
    private const string Code = AuthorizedAllocationService.Allocate;

    private static EffectivePermissions HolderAt(Guid branch) =>
        new(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Branch, branch, new HashSet<string> { Code })]);

    [Fact]
    public void A_branch_A_holder_cannot_allocate_a_branch_B_voucher()
    {
        var eff = HolderAt(BranchA);
        Assert.True(AuthorizedAllocationService.SourceVisible(eff, Code, BranchA));
        Assert.False(AuthorizedAllocationService.SourceVisible(eff, Code, BranchB));
    }

    [Fact]
    public void A_company_wide_holder_sees_every_branch_source()
    {
        var eff = new EffectivePermissions(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Company, null, new HashSet<string> { Code })]);
        Assert.True(AuthorizedAllocationService.SourceVisible(eff, Code, BranchB));
    }

    [Theory]
    [InlineData(AllocationSourceKind.CashVoucher, "allocation_source_not_found")]
    [InlineData(AllocationSourceKind.Document, "allocation_document_not_found")]
    public void A_hidden_source_and_an_unknown_id_give_the_identical_answer(AllocationSourceKind kind, string code)
    {
        var eff = HolderAt(BranchA);
        // hidden (exists at branch B) and unknown (no row, branch null) both fail the same visibility test and take the SAME single refusal
        Assert.False(AuthorizedAllocationService.SourceVisible(eff, Code, BranchB));
        Assert.False(AuthorizedAllocationService.SourceVisible(eff, Code, null));
        var refusal = AuthorizedAllocationService.SourceNotFound(kind);
        Assert.False(refusal.IsOk);
        Assert.Equal(ConfigStatus.Invalid, refusal.Status);
        var field = Assert.Single(refusal.Fields!);
        Assert.Equal(("sourceId", code), (field.Field, field.Code));
    }

    [Fact]
    public void The_refusal_equals_the_field_error_the_audited_service_gives_for_a_missing_source()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "backend", "Hasm.Infrastructure", "Receivables", "AllocationService.cs"));
        Assert.Contains("Invalid(field, voucher ? \"allocation_source_not_found\" : \"allocation_document_not_found\")", text);
        Assert.Contains("\"sourceId\"", text);
    }

    [Fact]
    public void Request_and_both_unallocation_paths_check_the_source_branch_through_the_one_guard()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "backend", "Hasm.Infrastructure", "Receivables", "Allocation", "AuthorizedAllocationService.cs"));
        Assert.Contains("(input.SourceKind, input.SourceId)", text);
        Assert.Contains("SourceOf(approval)", text);
        Assert.Contains("SourceOf(request)", text);
        Assert.Equal(1, text.Split("SourceNotFound(s.Kind)").Length - 1);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
