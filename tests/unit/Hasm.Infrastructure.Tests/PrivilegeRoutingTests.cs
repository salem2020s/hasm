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
        Assert.Equal(["grant-first-approver", "grant-preset"], grants);   // grant-preset: the generic scoped path, Routed (its approval is enforced per preset, see OfflinePresetGrantTests)
        Assert.Equal(RouteClass.Routed, ApprovalRouting.AdminCommands["grant-preset"].Class);
        Assert.Equal(RouteClass.FirstGrantFailClosed, ApprovalRouting.AdminCommands["grant-first-approver"].Class);
        Assert.Equal(RouteClass.Bootstrap, ApprovalRouting.AdminCommands["bootstrap-admin"].Class);
        Assert.Equal(["grant-cash-account-manager", "grant-cash-account-sensitive-viewer", "grant-company-admin", "grant-fiscal-approver", "grant-import-approver", "grant-journal-approver", "grant-preset"], ApprovalRouting.RoutedCommands);
    }

    [Fact]
    public void The_tool_requires_the_approval_switch_for_every_routed_command_and_refuses_an_unclassified_one()
    {
        var source = AdminSource();
        Assert.Contains("ApprovalRouting.AdminCommands.ContainsKey(command)", source);                         // an unclassified command is refused at start-up
        // the usage table accepts --approval only for the routed commands (and the token for the first grant)
        var start = source.IndexOf("\"grant-company-admin\" or \"grant-fiscal-approver\"", StringComparison.Ordinal);
        var labels = source[start..source.IndexOf("=>", start, StringComparison.Ordinal)];
        var dedicated = ApprovalRouting.RoutedCommands.Where(c => c != "grant-preset").ToList();   // grant-preset has its own label and parser (PresetGrantSpec), checked below
        foreach (var command in dedicated) Assert.Contains($"\"{command}\"", labels);
        Assert.Equal(dedicated.Count, Regex.Matches(labels, @"""grant-[a-z-]+""").Count);
        Assert.Contains("if (granting && privileged && spec.ApprovalId is null)", source);   // grant-preset refuses a privileged preset without --approval before any database work
        // each routed branch refuses when no request id was given, before any database work
        Assert.Contains("BootstrapInitialCompanyAdministratorAsync(args[1], companyId", source);   // D-536: the one unapproved company-administrator path
        Assert.Contains("if (granting && !closer && approvalRequestId is null)", source);
        // and consumes the request in the grant's own transaction through the service, never by a separate call
        Assert.DoesNotContain("ClaimAsync(", source);
        Assert.Contains("default, claim)", source);
    }

    [Fact]
    public void The_pending_routes_are_exactly_the_recorded_ones_and_can_only_shrink()
    {
        // audit 5.2 SA-01 (owner option A, D-574): the set shrank to EMPTY; the four access routes and the MFA-policy route are Routed
        Assert.Empty(ApprovalRouting.PendingRoutes);
        foreach (var route in new[] { "POST /api/v1/access/assignments", "POST /api/v1/access/members", "POST /api/v1/access/roles", "PUT /api/v1/access/roles/{id:guid}/permissions", "PUT /api/v1/access/mfa-policy" })
            Assert.Equal(RouteClass.Routed, ApprovalRouting.ApiRoutes[route].Class);
        Assert.DoesNotContain("only ever raises", ApprovalRouting.ApiRoutes["PUT /api/v1/access/mfa-policy"].Reason);   // SA-03: the inaccurate classification text is gone
        Assert.Equal(RouteClass.Removed, ApprovalRouting.ApiRoutes["POST /api/v1/admin/users"].Class);
        Assert.Equal(RouteClass.Routed, ApprovalRouting.ApiRoutes["POST /api/v1/admin/users/{id:guid}/state"].Class);
    }

    /// <summary>
    /// The privilege primitives of the identity and access services. They may be CALLED only from the services themselves, the endpoint files that the route inventory classifies, and the administrative tool; a new caller (a new endpoint
    /// or command file) fails here until someone classifies it. (A test project is not production code and is not scanned.)
    /// </summary>
    private static readonly string[] Primitives =
    [
        "AssignRoleAsync(", "SetRolePermissionsAsync(", "GrantMembershipAsync(", "BootstrapCompanyAdministratorAsync(", "BootstrapInitialCompanyAdministratorAsync(", "BootstrapAdministratorAsync(", "CreateUserAsync(", "SetUserStateAsync(",
        "GrantFiscalApproverOfflineAsync(", "GrantJournalApproverOfflineAsync(", "GrantImportApproverOfflineAsync(", "GrantCommercialApproverOfflineAsync(", "GrantRetentionApproverOfflineAsync(",
        "GrantCashAccountManagerOfflineAsync(", "GrantCashAccountSensitiveViewerOfflineAsync(", "GrantCommercialDocumentCloserOfflineAsync(", "CreateInitialAdministratorAsync(",
    ];

    /// <summary>The ONLY handler methods of the endpoint classes that may call a privilege primitive (review M-1: allowed by method, not by file). The same names are the keys of PrivilegeRouteInventoryTests.GuardedHandlers, which pins each to its one classified route.</summary>
    private static readonly Dictionary<string, Dictionary<string, string[]>> AllowedHandlerCalls = new(StringComparer.Ordinal)
    {
        ["src/backend/Hasm.Api/Auth/AuthEndpoints.cs"] = new() { ["CreateUser"] = ["CreateUserAsync("], ["SetState"] = ["SetUserStateAsync("] },
        ["src/backend/Hasm.Api/Access/AccessEndpoints.cs"] = new() { ["AssignRole"] = ["AssignRoleAsync("], ["SetRolePermissions"] = ["SetRolePermissionsAsync("], ["GrantMembership"] = ["GrantMembershipAsync("] },
    };

    private static readonly Regex MethodDeclaration = new(@"^\s*(?:public|private|internal|protected)\s+(?:static\s+)?(?:async\s+)?[\w<>\[\]?,.\s]+?\s+(\w+)\s*\(", RegexOptions.Compiled);

    /// <summary>The primitives called in <paramref name="text"/> with the name of the method that contains each call (the last method declaration above it).</summary>
    internal static IReadOnlyList<(string Method, string Primitive)> CallsByMethod(string text)
    {
        var calls = new List<(string, string)>();
        var current = "(none)";
        foreach (var line in text.Split('\n'))
        {
            if (MethodDeclaration.Match(line) is { Success: true } m && !line.TrimStart().StartsWith("//", StringComparison.Ordinal)) current = m.Groups[1].Value;
            foreach (var p in Primitives) if (line.Contains(p, StringComparison.Ordinal) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal)) calls.Add((current, p));
        }
        return calls;
    }

    [Fact]
    public void Only_the_classified_files_and_handler_methods_call_a_privilege_primitive()
    {
        var root = Root();
        var services = new HashSet<string>(StringComparer.Ordinal)
        {
            "src/backend/Hasm.Admin/Program.cs",   // the tool: every command is classified, and the routed ones are pinned above
            "src/backend/Hasm.Infrastructure/Access/AccessService.cs", "src/backend/Hasm.Infrastructure/Identity/AuthService.cs", "src/backend/Hasm.Infrastructure/Identity/IdentityStore.cs",
        };
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/") || services.Contains(rel)) continue;
            var calls = CallsByMethod(File.ReadAllText(file));
            if (AllowedHandlerCalls.TryGetValue(rel, out var allowed))
            {
                foreach (var (method, primitive) in calls)
                    if (!allowed.TryGetValue(method, out var primitives) || !primitives.Contains(primitive)) offenders.Add($"{rel}: {method} calls {primitive}");
            }
            else foreach (var (method, primitive) in calls) offenders.Add($"{rel}: {method} calls {primitive}");
        }
        Assert.True(offenders.Count == 0, "A handler or file outside the classified callers uses a privilege primitive (classify it in docs/PHASE-4.1-S4-PLAN.md section 7, ApprovalRouting and PrivilegeRouteInventoryTests.GuardedHandlers): " + string.Join("; ", offenders));
        // positive control: the scan does see the allowed calls, so an empty offender list is not vacuous
        var auth = CallsByMethod(File.ReadAllText(Path.Combine(root, "src/backend/Hasm.Api/Auth/AuthEndpoints.cs")));
        Assert.Contains(("SetState", "SetUserStateAsync("), auth);
        Assert.Contains(("CreateUser", "CreateUserAsync("), auth);
    }

    [Fact]
    public void The_unapproved_test_support_entry_points_are_internal_and_only_tests_call_them()
    {
        var root = Root();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"(public|internal)\s+(?:static\s+)?(?:async\s+)?Task<[\w<>]+>\s+(\w*Unapproved\w*)\("))
                Assert.True(m.Groups[1].Value == "internal", $"{rel}: {m.Groups[2].Value} must be internal");
            if (rel != "src/backend/Hasm.Infrastructure/Access/AccessService.cs" && rel != "src/backend/Hasm.Infrastructure/Identity/IdentityStore.cs")
                Assert.DoesNotMatch(@"\w+Unapproved(Async)?\(", text);   // production code never calls a test-support entry point
        }
    }

    [Fact]
    public void The_unapproved_test_switches_of_the_access_services_are_internal_and_never_set_by_production_code()
    {
        var root = Root();
        var access = File.ReadAllText(Path.Combine(root, "src/backend/Hasm.Infrastructure/Access/AccessService.cs"));
        var policy = File.ReadAllText(Path.Combine(root, "src/backend/Hasm.Infrastructure/Identity/MfaPolicyService.cs"));
        Assert.Contains("internal bool UnapprovedPrivilegedChangesForTests { get; set; }", access);
        Assert.Contains("internal bool UnapprovedDowngradesForTests { get; set; }", policy);
        Assert.Contains("internal bool UnapprovedReactivationsForTests { get; set; }", File.ReadAllText(Path.Combine(root, "src/backend/Hasm.Infrastructure/Identity/IdentityStore.cs")));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
            var text = File.ReadAllText(file);
            Assert.DoesNotMatch(@"Unapproved(PrivilegedChanges|Downgrades|Reactivations)ForTests\s*=", text);   // production code never turns the approval requirement off
        }
    }

    [Fact]
    public void The_identity_administrator_flag_reaches_the_service_only_to_be_refused()
    {
        var auth = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Identity", "AuthService.cs"));
        Assert.Contains("if (isIdentityAdministrator) return new CreateUserResult(CreateUserStatus.ApprovalRequired);", auth);
    }
}
