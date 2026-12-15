using Hasm.Infrastructure.Attachments;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M18 M-C: purge enablement is fail closed (D-109 retention basis owner-pending, D-221 legal basis unknown). The tests pin: the basis switch is off, every classified record kind has an Unknown boundary,
/// a fully "due" attachment is still never eligible while either is unconfirmed, and no purge operation exists on the retention services. Turning the switch on is a reviewed code change tied to the owner decision;
/// the tests that would then change are named in docs/runbooks/lw18-attachment-drills.md section 2. No test here changes a setting.
/// </summary>
public class PurgeEnablementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.NewGuid(), Approver = Guid.NewGuid();

    private static RetentionPolicyVersionView Policy(int months) => new(Guid.NewGuid(), 1, RetentionPolicyStatus.Approved, new DateOnly(2020, 1, 1), false, null, null, Author, Now.AddYears(-6), Approver, Now.AddYears(-6),
        null, null, null, null, 1, [new RetentionRule("*", 0, months, false)]);

    private static AttachmentRetentionFacts Removed(RelatedRecordBoundary? boundary) =>
        new(Guid.NewGuid(), "local_party", Guid.NewGuid(), false, true, Now.AddYears(-5), "k1", false, boundary);

    [Fact]
    public void The_owner_confirmation_switch_is_off()
    {
        Assert.False(RetentionBasis.OwnerConfirmed);
    }

    [Fact]
    public void Every_classified_record_kind_has_an_unknown_boundary_and_a_missing_kind_is_unknown_too()
    {
        foreach (var kind in RetentionBoundaries.ClassifiedKinds) Assert.Equal(RelatedBoundaryState.Unknown, RetentionBoundaries.For(kind).State);
        Assert.Equal(RelatedBoundaryState.Unknown, RetentionBoundaries.For("not_a_kind").State);
        Assert.Equal(RelatedBoundaryState.Unknown, RetentionBoundaries.For(null!).State);
    }

    [Fact]
    public void A_due_attachment_with_the_production_boundary_is_legal_basis_unknown_even_when_the_basis_is_confirmed()
    {
        var f = Removed(RetentionBoundaries.For("local_party"));
        var r = AttachmentRetentionEligibility.Evaluate(f, [Policy(12)], [], new RetentionEnvironment(false, BasisConfirmed: true), Now);
        Assert.Equal(EligibilityReason.LegalBasisUnknown, r.Reason);
        Assert.Null(r.EligibleAtUtc);
        Assert.False(r.IsEligible);
    }

    [Fact]
    public void Even_with_a_known_boundary_nothing_is_eligible_until_the_basis_is_confirmed()
    {
        var f = Removed(RelatedRecordBoundary.NoneApplies);
        var pending = AttachmentRetentionEligibility.Evaluate(f, [Policy(12)], [], new RetentionEnvironment(false, BasisConfirmed: RetentionBasis.OwnerConfirmed), Now);
        Assert.Equal(EligibilityReason.RetentionBasisPending, pending.Reason);
        Assert.False(pending.IsEligible);
        var confirmed = AttachmentRetentionEligibility.Evaluate(f, [Policy(12)], [], new RetentionEnvironment(false, BasisConfirmed: true), Now);
        Assert.Equal(EligibilityReason.Eligible, confirmed.Reason);   // proves the only remaining gate is the owner confirmation, not a code defect
    }

    [Fact]
    public void A_legal_hold_a_busy_company_and_a_missing_key_each_block_a_fully_confirmed_item()
    {
        var f = Removed(RelatedRecordBoundary.NoneApplies);
        var env = new RetentionEnvironment(false, BasisConfirmed: true);
        var hold = new LegalHoldView(Guid.NewGuid(), LegalHoldScope.Company, null, null, null, "case", null, Author, Now.AddDays(-1), null, null, null, 1);
        Assert.Equal(EligibilityReason.LegalHold, AttachmentRetentionEligibility.Evaluate(f, [Policy(12)], [hold], env, Now).Reason);
        Assert.Equal(EligibilityReason.CompanyBusy, AttachmentRetentionEligibility.Evaluate(f, [Policy(12)], [], new RetentionEnvironment(true, true), Now).Reason);
        var sensitiveNoKey = f with { IsSensitive = true, KeyId = null };
        Assert.Equal(EligibilityReason.KeyStateUnknown, AttachmentRetentionEligibility.Evaluate(sensitiveNoKey, [Policy(12)], [], env, Now).Reason);
    }

    [Fact]
    public void An_attachment_removed_before_any_policy_or_with_an_indefinite_rule_is_never_eligible()
    {
        var env = new RetentionEnvironment(false, BasisConfirmed: true);
        var f = Removed(RelatedRecordBoundary.NoneApplies);
        var indefinite = Policy(12) with { Rules = [new RetentionRule("*", 0, null, true)] };
        Assert.Equal(EligibilityReason.Indefinite, AttachmentRetentionEligibility.Evaluate(f, [indefinite], [], env, Now).Reason);
        var late = Policy(12) with { ApprovedAtUtc = Now.AddDays(-1), EffectiveFrom = new DateOnly(2026, 12, 1) };
        Assert.Equal(EligibilityReason.Indefinite, AttachmentRetentionEligibility.Evaluate(f, [late], [], env, Now).Reason);
    }

    [Fact]
    public void No_retention_service_exposes_a_purge_or_delete_operation()
    {
        foreach (var t in new[] { typeof(AttachmentRetentionService), typeof(AttachmentRetentionManagementService) })
            foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotContain("purge", m.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("delete", m.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("execute", m.Name, StringComparison.OrdinalIgnoreCase);
            }
    }
}
