using System.Reflection;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques.Register;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw23;

/// <summary>LW-M23 M-C static pins: the cheque write seam is fail-closed by construction. Behavioural runs need PostgreSQL (open item).</summary>
public sealed class AuthorizedChequeServiceTests
{
    [Fact]
    public void The_production_gate_is_closed()
    {
        Assert.False(ClosedChequeWriteGate.Instance.IsOpen);
        Assert.False(new FixedChequeWriteGate(false).IsOpen);
        Assert.True(new FixedChequeWriteGate(true).IsOpen);
    }

    [Fact]
    public void Register_is_ordinary_and_transition_is_privileged_in_the_final_catalogue_at_branch_scope()
    {
        Assert.True(PermissionCatalog.Default.TryGet(AuthorizedChequeService.RegisterCode, out var reg));
        Assert.True(PermissionCatalog.Default.TryGet(AuthorizedChequeService.TransitionCode, out var tr));
        Assert.Equal(ScopeKind.Branch, reg.Resource.Scope);
        Assert.Equal(ScopeKind.Branch, tr.Resource.Scope);
        Assert.Equal(PermissionAction.Register, reg.Action);
        Assert.Equal(PermissionAction.Transition, tr.Action);
    }

    [Fact]
    public void The_gate_is_a_mandatory_constructor_argument_and_only_two_operations_are_public()
    {
        var ctor = Assert.Single(typeof(AuthorizedChequeService).GetConstructors());
        Assert.Contains(ctor.GetParameters(), p => p.ParameterType == typeof(IChequeWriteGate));
        var methods = typeof(AuthorizedChequeService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => m.Name).OrderBy(n => n).ToArray();
        Assert.Equal(["RegisterAsync", "TransitionAsync"], methods);
        Assert.Equal("cheque_writes_not_enabled", AuthorizedChequeService.GateClosedCode);
    }

    [Fact]
    public void The_seam_neither_posts_nor_touches_the_state_machine_or_program()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "backend", "Hasm.Infrastructure", "Cheques", "Register", "AuthorizedChequeService.cs"));
        Assert.DoesNotContain("Journal", text.Replace("no journal", ""));
        Assert.DoesNotContain("ChequeState.", text);
        Assert.DoesNotContain("Program.cs\"", text);
    }
}
