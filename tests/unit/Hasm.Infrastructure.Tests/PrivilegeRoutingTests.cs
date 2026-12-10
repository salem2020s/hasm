using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Finding H2 (Phase 4.1 S4, docs/PHASE-4.1-S4-PLAN.md section 7): EVERY administrative-tool command is classified, every privilege-granting one is routed through the approval framework (or is the bootstrap, or the fail-closed first grant), a command or
/// primitive added later without classification fails here, and the pending list can only shrink. The real API route inventory is in <c>PrivilegeRouteInventoryTests</c> (Hasm.Api.Tests), which needs the endpoint data source.
/// </summary>
public class PrivilegeRoutingTests
{
    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "backend", "Hasm.Admin"))) root = root.Parent;
        Assert.NotNull(root);
        return root!.FullName;
    }

    private static string AdminSource() => File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Admin", "Program.cs"));

    /// <summary>The command names the tool accepts: the labels of its usage table (<c>var validUsage = command switch { ... _ =&gt; false }</c>), the single place a command must appear to be runnable.</summary>
    private static IReadOnlySet<string> ToolCommands()
    {
        var source = AdminSource();
        var start = source.IndexOf("var validUsage = command switch", StringComparison.Ordinal);
        var end = source.IndexOf("_ => false,", start, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);
        var table = source[start..end];
        var names = new HashSet<string>(StringComparer.Ordinal);
        // a label line starts (after indentation) with one or more "name" or "name" alternatives joined by or, followed by =>; continuation lines of an "or" chain start with "or"
        foreach (Match line in Regex.Matches(table, @"^\s{4,8}(?:or\s+)?(""[a-z][a-z0-9-]*""(?:\s+or\s+""[a-z][a-z0-9-]*"")*)", RegexOptions.Multiline))
            foreach (Match name in Regex.Matches(line.Groups[1].Value, @"""([a-z][a-z0-9-]*)"""))
                names.Add(name.Groups[1].Value);
        return names;
    }

    [Fact]
    public void Every_command_of_the_admin_tool_is_classified_and_every_classification_names_a_real_command()
    {
        var commands = ToolCommands();
        Assert.True(commands.Count >= 49, $"the usage table was not parsed (found {commands.Count})");
        var missing = commands.Except(ApprovalRouting.AdminCommands.Keys).Order().ToList();
        Assert.True(missing.Count == 0, "Unclassified admin-tool commands (add them to ApprovalRouting.AdminCommands with a reason): " + string.Join(", ", missing));
        var stale = ApprovalRouting.AdminCommands.Keys.Except(commands).Order().ToList();
        Assert.True(stale.Count == 0, "Classified commands the tool does not have: " + string.Join(", ", stale));
        Assert.All(ApprovalRouting.AdminCommands.Values, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
    }

    [Fact]
    public void A_grant_command_is_routed_exactly_when_the_role_it_grants_is_privileged()
    {
        foreach (var (command, preset) in ApprovalRouting.GrantedPreset)
        {
            var privileged = PrivilegedAccess.IsPrivilegedRole(preset, PresetRoles.Definitions[preset].Permissions);
            var routed = ApprovalRouting.AdminCommands[command].Class == RouteClass.Routed;
            Assert.True(privileged == routed, $"{command}: the preset is {(privileged ? "privileged" : "ordinary")} but the command is classified {ApprovalRouting.AdminCommands[command].Class}");
        }
        // every grant-* command of the tool is either in the preset table (tied to PrivilegedAccess) or one of the two special paths
        var grants = ToolCommands().Where(c => c.StartsWith("grant-", StringComparison.Ordinal) && !c.StartsWith("grant-system-", StringComparison.Ordinal) && !c.StartsWith("grant-company-runtime", StringComparison.Ordinal))
            .Except(ApprovalRouting.GrantedPreset.Keys).Order().ToList();
        Assert.Equal(["grant-first-approver"], grants);
        Assert.Equal(RouteClass.FirstGrantFailClosed, ApprovalRouting.AdminCommands["grant-first-approver"].Class);
        Assert.Equal(RouteClass.Bootstrap, ApprovalRouting.AdminCommands["bootstrap-admin"].Class);
        Assert.Equal(["grant-cash-account-manager", "grant-cash-account-sensitive-viewer", "grant-company-admin", "grant-fiscal-approver", "grant-import-approver", "grant-journal-approver"], ApprovalRouting.RoutedCommands);
    }

    [Fact]
    public void The_tool_requires_the_approval_switch_for_every_routed_command_and_refuses_an_unclassified_one()
    {
        var source = AdminSource();
        Assert.Contains("ApprovalRouting.AdminCommands.ContainsKey(command)", source);                         // an unclassified command is refused at start-up
        // the usage table accepts --approval only for the routed commands (and the token for the first grant)
        var start = source.IndexOf("\"grant-company-admin\" or \"grant-fiscal-approver\"", StringComparison.Ordinal);
        var labels = source[start..source.IndexOf("=>", start, StringComparison.Ordinal)];
        foreach (var command in ApprovalRouting.RoutedCommands) Assert.Contains($"\"{command}\"", labels);
        Assert.Equal(ApprovalRouting.RoutedCommands.Count, Regex.Matches(labels, @"""grant-[a-z-]+""").Count);
        // each routed branch refuses when no request id was given, before any database work
        Assert.Contains("grant-company-admin grants a privileged role and needs --approval", source);
        Assert.Contains("if (granting && !closer && approvalRequestId is null)", source);
        // and consumes the request in the grant's own transaction through the service, never by a separate call
        Assert.DoesNotContain("ClaimAsync(", source);
        Assert.Contains("default, claim)", source);
    }

    [Fact]
    public void The_pending_routes_are_exactly_the_recorded_ones_and_can_only_shrink()
    {
        Assert.Equal(["POST /api/v1/access/assignments", "POST /api/v1/access/members", "POST /api/v1/access/roles", "PUT /api/v1/access/roles/{id:guid}/permissions"], ApprovalRouting.PendingRoutes);
        Assert.All(ApprovalRouting.ApiRoutes.Where(r => r.Value.Class == RouteClass.PendingRoute), r => Assert.Contains("PENDING-ROUTE", r.Value.Reason));
        Assert.Equal(RouteClass.Removed, ApprovalRouting.ApiRoutes["POST /api/v1/admin/users"].Class);
        Assert.Equal(RouteClass.Routed, ApprovalRouting.ApiRoutes["POST /api/v1/admin/users/{id:guid}/state"].Class);
    }

    /// <summary>
    /// The privilege primitives of the identity and access services. They may be CALLED only from the services themselves, the endpoint files that the route inventory classifies, and the administrative tool; a new caller (a new endpoint
    /// or command file) fails here until someone classifies it. (A test project is not production code and is not scanned.)
    /// </summary>
    private static readonly string[] Primitives =
    [
        "AssignRoleAsync(", "SetRolePermissionsAsync(", "GrantMembershipAsync(", "BootstrapCompanyAdministratorUnapprovedAsync(", "BootstrapAdministratorAsync(", "CreateUserAsync(", "SetUserStateAsync(",
        "GrantFiscalApproverUnapprovedAsync(", "GrantJournalApproverUnapprovedAsync(", "GrantImportApproverUnapprovedAsync(", "GrantCommercialApproverUnapprovedAsync(", "GrantRetentionApproverUnapprovedAsync(",
        "GrantCashAccountManagerUnapprovedAsync(", "GrantCashAccountSensitiveViewerUnapprovedAsync(", "GrantCommercialDocumentCloserOfflineAsync(", "CreateInitialAdministratorAsync(",
    ];

    [Fact]
    public void Only_the_classified_files_call_a_privilege_primitive()
    {
        var root = Root();
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "src/backend/Hasm.Admin/Program.cs", "src/backend/Hasm.Api/Auth/AuthEndpoints.cs", "src/backend/Hasm.Api/Access/AccessEndpoints.cs",
            "src/backend/Hasm.Infrastructure/Access/AccessService.cs", "src/backend/Hasm.Infrastructure/Identity/AuthService.cs", "src/backend/Hasm.Infrastructure/Identity/IdentityStore.cs",
        };
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/") || allowed.Contains(rel)) continue;
            var text = File.ReadAllText(file);
            foreach (var p in Primitives) if (text.Contains(p, StringComparison.Ordinal)) offenders.Add($"{rel}: {p}");
        }
        Assert.True(offenders.Count == 0, "A file outside the classified callers uses a privilege primitive (classify it in docs/PHASE-4.1-S4-PLAN.md section 7 and ApprovalRouting): " + string.Join("; ", offenders));
    }

    [Fact]
    public void The_identity_administrator_flag_reaches_the_service_only_to_be_refused()
    {
        var auth = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Identity", "AuthService.cs"));
        Assert.Contains("if (isIdentityAdministrator) return new CreateUserResult(CreateUserStatus.ApprovalRequired);", auth);
    }
}
