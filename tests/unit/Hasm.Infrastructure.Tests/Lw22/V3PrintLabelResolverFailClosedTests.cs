using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

/// <summary>
/// LW-V3 T-PRT-001: fail-closed behaviour of the permission-aware print label resolver that needs no database: an empty id or user and an unknown kind print the id, and ANY failure of a lookup
/// (here: unreachable services) prints the id, never a name, never an exception. The permitted-name paths are the PostgreSQL facts of CommercialPrintSourceTests.
/// </summary>
public sealed class V3PrintLabelResolverFailClosedTests
{
    // The services are deliberately null: a code path that touched one would throw, which the resolver must turn into the id fallback.
    private static PermissionAwarePrintLabelResolver Resolver() => new(null!, null!, null!, null!, null!, null!, null!);

    [Theory]
    [InlineData(PrintEntityKind.Account)]
    [InlineData(PrintEntityKind.Party)]
    [InlineData(PrintEntityKind.Item)]
    [InlineData(PrintEntityKind.Warehouse)]
    [InlineData(PrintEntityKind.Branch)]
    [InlineData(PrintEntityKind.Unit)]
    public async Task A_failing_lookup_prints_the_id_and_never_fails_the_print(PrintEntityKind kind)
    {
        var id = Guid.NewGuid();
        Assert.Equal(id.ToString("D"), await Resolver().LabelAsync(Guid.NewGuid(), Guid.NewGuid(), kind, id, arabic: false, CancellationToken.None));
        Assert.Equal(id.ToString("D"), await Resolver().LabelAsync(Guid.NewGuid(), Guid.NewGuid(), kind, id, arabic: true, CancellationToken.None));
    }

    [Fact]
    public async Task An_empty_id_or_an_empty_user_never_reaches_a_lookup()
    {
        var r = Resolver();
        Assert.Equal(Guid.Empty.ToString("D"), await r.LabelAsync(Guid.NewGuid(), Guid.NewGuid(), PrintEntityKind.Party, Guid.Empty, false, CancellationToken.None));
        var id = Guid.NewGuid();
        Assert.Equal(id.ToString("D"), await r.LabelAsync(Guid.NewGuid(), Guid.Empty, PrintEntityKind.Item, id, false, CancellationToken.None));
    }

    [Fact]
    public async Task An_undefined_kind_prints_the_id()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id.ToString("D"), await Resolver().LabelAsync(Guid.NewGuid(), Guid.NewGuid(), (PrintEntityKind)99, id, false, CancellationToken.None));
    }

    [Fact]
    public async Task A_cancelled_token_with_unreachable_services_still_never_yields_a_name()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        // With unreachable services the lookup fails before it observes the token, so the contract pinned here is only that no name is ever produced.
        var id = Guid.NewGuid();
        var label = await Resolver().LabelAsync(Guid.NewGuid(), Guid.NewGuid(), PrintEntityKind.Account, id, false, cts.Token);
        Assert.Equal(id.ToString("D"), label);
    }
}
