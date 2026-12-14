using System.Text.Json;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Tests;

/// <summary>D-596 (M-2 user reactivation, M-3 MFA coverage removal): canonical payloads and the command line, without a database. Abuse and negative cases first.</summary>
public class AccessPolicyD596Tests
{
    private static readonly Guid Company = Guid.Parse("11111111-1111-4111-8111-111111111111"), Executor = Guid.Parse("22222222-2222-4222-8222-222222222222"),
        User = Guid.Parse("33333333-3333-4333-8333-333333333333"), Role = Guid.Parse("44444444-4444-4444-8444-444444444444"), Assignment = Guid.Parse("55555555-5555-4555-8555-555555555555"),
        Company2 = Guid.Parse("66666666-6666-4666-8666-666666666666");

    private const string Exec = "executor", Op = "operator";

    [Fact]
    public void A_reactivation_payload_must_name_at_least_one_company()
    {
        Assert.Throws<ArgumentException>(() => AccessChangeApprovals.UserReactivation(Executor, User, []));
    }

    [Fact]
    public void A_reactivation_payload_that_cannot_list_every_company_is_refused_not_truncated()
    {
        var many = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid());
        Assert.Throws<ArgumentException>(() => AccessChangeApprovals.UserReactivation(Executor, User, many));      // > 4000 bytes
    }

    [Fact]
    public void A_reactivation_payload_binds_executor_user_and_the_exact_company_set()
    {
        var a = AccessChangeApprovals.UserReactivation(Executor, User, [Company, Company2]);
        Assert.Equal(a.Json, AccessChangeApprovals.UserReactivation(Executor, User, [Company2, Company, Company]).Json);   // order and duplicates do not matter
        Assert.NotEqual(a.Hash, AccessChangeApprovals.UserReactivation(Executor, User, [Company]).Hash);                  // a smaller set is another request
        Assert.NotEqual(a.Hash, AccessChangeApprovals.UserReactivation(Executor, User, [Company, Company2, Guid.NewGuid()]).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.UserReactivation(Guid.NewGuid(), User, [Company, Company2]).Hash);    // another executor
        Assert.NotEqual(a.Hash, AccessChangeApprovals.UserReactivation(Executor, Guid.NewGuid(), [Company, Company2]).Hash);// another user
        Assert.Equal(User.ToString("D"), a.TargetRef);
        using var doc = JsonDocument.Parse(a.Json);
        Assert.Equal("user-reactivation", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("companies").GetArrayLength());
    }

    [Fact]
    public void A_reactivation_payload_is_never_equal_to_another_kind_for_the_same_user()
    {
        Assert.NotEqual(AccessChangeApprovals.UserReactivation(Executor, User, [Company]).Hash, AccessChangeApprovals.Membership(Company, Executor, User).Hash);
        Assert.NotEqual(AccessChangeApprovals.UserReactivation(Executor, User, [Company]).Hash, ApprovalPayload.AdministratorReactivation(User).Hash);
    }

    [Fact]
    public void A_coverage_removal_payload_binds_company_executor_assignment_user_and_role()
    {
        var a = AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, User, Role);
        Assert.Equal(a.Json, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, User, Role).Json);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company2, Executor, Assignment, User, Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Guid.NewGuid(), Assignment, User, Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Guid.NewGuid(), User, Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, Guid.NewGuid(), Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, User, Guid.NewGuid()).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.RoleAssignment(Company, Executor, Role, User, Access.ScopeKind.Company, null).Hash);
        Assert.Equal(User.ToString("D"), a.TargetRef);
    }

    // ------------------------------------------------------------------ command line

    private static AccessApprovalRequestSpec? Parse(params string[] args) => AccessApprovalRequestSpec.TryParse(args);

    [Theory]
    [InlineData("user-reactivation", "alice", "--executor", Exec, "--operator", Op)]                                                  // no company set
    [InlineData("user-reactivation", "alice", "--executor", Exec, "--operator", Op, "--companies", "not-a-guid")]
    [InlineData("user-reactivation", "alice", "--executor", Exec, "--operator", Op, "--companies", "11111111-1111-4111-8111-111111111111,11111111-1111-4111-8111-111111111111")]   // duplicate
    [InlineData("user-reactivation", "alice", "--executor", Exec, "--operator", Op, "--companies", "00000000-0000-0000-0000-000000000000")]
    [InlineData("user-reactivation", "alice", "--executor", Exec, "--operator", Op, "--companies", "11111111-1111-4111-8111-111111111111", "--user", "bob")]   // option of another kind
    [InlineData("user-reactivation", "  ", "--executor", Exec, "--operator", Op, "--companies", "11111111-1111-4111-8111-111111111111")]
    [InlineData("mfa-coverage-removal", "11111111-1111-4111-8111-111111111111", "--executor", Exec, "--operator", Op, "--user", "bob", "--role", "44444444-4444-4444-8444-444444444444")]            // no assignment
    [InlineData("mfa-coverage-removal", "11111111-1111-4111-8111-111111111111", "--executor", Exec, "--operator", Op, "--assignment", "55555555-5555-4555-8555-555555555555", "--role", "44444444-4444-4444-8444-444444444444")]   // no user
    [InlineData("mfa-coverage-removal", "11111111-1111-4111-8111-111111111111", "--executor", Exec, "--operator", Op, "--assignment", "55555555-5555-4555-8555-555555555555", "--user", "bob", "--role", "x")]
    [InlineData("mfa-coverage-removal", "not-a-company", "--executor", Exec, "--operator", Op, "--assignment", "55555555-5555-4555-8555-555555555555", "--user", "bob", "--role", "44444444-4444-4444-8444-444444444444")]
    public void Malformed_requests_of_the_new_kinds_are_refused(params string[] kindAndArgs)
    {
        Assert.Null(Parse(["approval-request-access", .. kindAndArgs]));
    }

    [Fact]
    public void A_reactivation_request_names_the_user_and_the_companies_and_builds_the_same_payload_as_the_service()
    {
        var spec = Parse("approval-request-access", "user-reactivation", "alice", "--executor", Exec, "--operator", Op, "--companies", $"{Company2:D},{Company:D}");
        Assert.NotNull(spec);
        Assert.Equal("alice", spec!.UserLogin);
        Assert.Equal(Guid.Empty, spec.CompanyId);
        Assert.Equal(AccessChangeApprovals.UserReactivation(Executor, User, [Company, Company2]).Json, spec.Payload(Executor, User).Json);
    }

    [Fact]
    public void A_coverage_removal_request_builds_the_same_payload_as_the_service()
    {
        var spec = Parse("approval-request-access", "mfa-coverage-removal", Company.ToString("D"), "--executor", Exec, "--operator", Op, "--assignment", Assignment.ToString("D"), "--user", "bob", "--role", Role.ToString("D"));
        Assert.NotNull(spec);
        Assert.Equal(AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, User, Role).Json, spec!.Payload(Executor, User).Json);
    }

    [Fact]
    public void A_repeated_option_is_refused_for_the_new_kinds()
    {
        Assert.Null(Parse("approval-request-access", "user-reactivation", "alice", "--executor", Exec, "--executor", "other", "--operator", Op, "--companies", Company.ToString("D")));
    }

    [Fact]
    public void A_membership_removal_payload_binds_company_executor_and_user_and_differs_from_the_assignment_kind()
    {
        var a = AccessChangeApprovals.MfaCoverageMembershipRemoval(Company, Executor, User);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageMembershipRemoval(Company2, Executor, User).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageMembershipRemoval(Company, Guid.NewGuid(), User).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageMembershipRemoval(Company, Executor, Guid.NewGuid()).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.Membership(Company, Executor, User).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Guid.Empty, User, Guid.Empty).Hash);
        Assert.Equal(User.ToString("D"), a.TargetRef);
    }

    [Fact]
    public void A_membership_removal_request_needs_the_user_and_builds_the_same_payload_as_the_service()
    {
        Assert.Null(Parse("approval-request-access", "mfa-coverage-membership-removal", Company.ToString("D"), "--executor", Exec, "--operator", Op));
        Assert.Null(Parse("approval-request-access", "mfa-coverage-membership-removal", Company.ToString("D"), "--executor", Exec, "--operator", Op, "--user", "bob", "--role", Role.ToString("D")));
        var spec = Parse("approval-request-access", "mfa-coverage-membership-removal", Company.ToString("D"), "--executor", Exec, "--operator", Op, "--user", "bob");
        Assert.Equal(AccessChangeApprovals.MfaCoverageMembershipRemoval(Company, Executor, User).Json, spec!.Payload(Executor, User).Json);
    }

    // ------------------------------------------------------------------ review 2: G-1 (offline revocation) and G-2 (clock-skew allowance)

    [Fact]
    public void The_offline_coverage_removal_payload_binds_company_user_and_role_has_no_executor_and_differs_from_every_other_kind()
    {
        var a = AccessChangeApprovals.MfaCoverageOfflineRemoval(Company, User, Role);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageOfflineRemoval(Company2, User, Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageOfflineRemoval(Company, Guid.NewGuid(), Role).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageOfflineRemoval(Company, User, Guid.NewGuid()).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageMembershipRemoval(Company, Executor, User).Hash);
        Assert.NotEqual(a.Hash, AccessChangeApprovals.MfaCoverageRemoval(Company, Executor, Assignment, User, Role).Hash);
        Assert.DoesNotContain("executor", a.Json);
        Assert.Contains("\"kind\":\"mfa-coverage-offline-removal\"", a.Json);
        Assert.Equal(User.ToString("D"), a.TargetRef);
    }

    [Fact]
    public void The_offline_coverage_removal_request_takes_user_and_role_but_no_executor_and_builds_the_same_payload_as_the_service()
    {
        var spec = Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--operator", Op, "--user", "bob", "--role", Role.ToString("D"));
        Assert.NotNull(spec);
        Assert.Equal(AccessChangeApprovals.MfaCoverageOfflineRemoval(Company, User, Role).Json, spec!.Payload(Guid.Empty, User).Json);
        Assert.Null(Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--executor", Exec, "--operator", Op, "--user", "bob", "--role", Role.ToString("D")));   // an executor is refused: the tool executes
        Assert.Null(Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--operator", Op, "--user", "bob"));                                            // no role
        Assert.Null(Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--operator", Op, "--role", Role.ToString("D")));                              // no user
        Assert.Null(Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--user", "bob", "--role", Role.ToString("D")));                               // no operator
        Assert.Null(Parse("approval-request-access", "mfa-coverage-offline-removal", Company.ToString("D"), "--operator", Op, "--user", "bob", "--role", "x"));
    }

    [Fact]
    public void The_filing_clock_skew_allowance_is_two_minutes_so_a_removal_or_a_change_of_sign_is_noticed()
    {
        // G-2 (review L-3): this unit test only guards the constant; the REAL pin of the boundary and its direction is the PostgreSQL test M1_a_holder_granted_inside_the_clock_skew_allowance_before_filing_is_refused_and_one_beyond_it_is_not (1/60/119 s refused, 120 s accepted). The allowance only widens the "granted after filing" window (fail closed); the database tests pin both boundaries
        Assert.Equal(TimeSpan.FromMinutes(2), Access.AccessService.FilingClockSkewAllowance);
        Assert.True(Access.AccessService.FilingClockSkewAllowance > TimeSpan.Zero);
    }
}
