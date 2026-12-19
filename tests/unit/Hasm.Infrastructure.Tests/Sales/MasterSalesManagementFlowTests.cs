using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>
/// M-SAL-06 LOCAL EVIDENCE. The seal and the default-denied override are proven on the pure components; that the real store path routes through them is pinned by a source check (the store itself needs PostgreSQL, blocked N-1).
/// No permission code, audit event or commission rule is introduced (protected registration stays Cloud).
/// </summary>
public class MasterSalesManagementFlowTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    [Theory]
    [InlineData(CommercialStatus.Submitted)]
    [InlineData(CommercialStatus.Approved)]
    [InlineData(CommercialStatus.Rejected)]
    [InlineData(CommercialStatus.Cancelled)]
    public void Representative_is_immutable_once_the_document_leaves_draft(CommercialStatus s)
    {
        Assert.Equal(SalesRepresentativeSeal.Sealed, SalesRepresentativeSeal.Check(new(s, A, B)));
        Assert.Equal(SalesRepresentativeSeal.Sealed, SalesRepresentativeSeal.Check(new(s, null, B)));
        Assert.Null(SalesRepresentativeSeal.Check(new(s, A, A)));   // unchanged is never a violation
    }

    [Fact]
    public void Draft_changes_are_allowed_including_clearing_the_representative() =>
        Assert.Null(SalesRepresentativeSeal.Check(new(CommercialStatus.Draft, A, null)));

    [Fact]
    public void Override_is_refused_by_default_and_nothing_is_logged()
    {
        var log = new SalesOverrideLog(new SalesOverrideGate());
        var r = log.Append(new(Guid.NewGuid(), A, "customer request", "any.code", 10m, 9m, B));
        Assert.Equal(SalesOverrideCodes.NotEnabled, r); Assert.Empty(log.Rows);
    }

    [Fact]
    public void Enabled_override_still_needs_reason_other_approver_and_a_changed_value()
    {
        var log = new SalesOverrideLog(new SalesOverrideGate(true));
        Assert.Equal(SalesOverrideCodes.SelfApproval, log.Append(new(Guid.NewGuid(), A, "r", "p", 10m, 9m, A)));
        Assert.Equal(SalesOverrideCodes.ReasonRequired, log.Append(new(Guid.NewGuid(), A, " ", "p", 10m, 9m, B)));
        Assert.Equal(SalesOverrideCodes.ValueUnchanged, log.Append(new(Guid.NewGuid(), A, "r", "p", 10m, 10m, B)));
        Assert.Empty(log.Rows);
        Assert.Null(log.Append(new(Guid.NewGuid(), A, " r ", "p", 10m, 9m, B)));
        Assert.Equal("r", Assert.Single(log.Rows).Reason);
    }

    [Fact]
    public void STRUCTURAL_PIN_ONLY_the_save_path_source_still_names_the_seal_and_the_draft_gate_code()
    {
        // F3 / M10: this is a source-text pin, NOT behavioural protection. The seal refusal on SaveHeaderAsync is unreachable behind the existing GateAsync (which already refuses every non-Draft document with
        // document_not_draft), so disabling the seal call does not change behaviour and no unit test can observe it. The behavioural proof is the PostgreSQL test requested from Cloud in
        // docs/evidence/lb-next/n6/REQUEST-sales-pg-seal-test.md (no Sales PostgreSQL test path is in the admission).
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        var text = File.ReadAllText(Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Sales", "SalesDocumentService.cs"));
        Assert.Contains("SalesRepresentativeSeal.Check", text, StringComparison.Ordinal);
        Assert.Contains("document_not_draft", text, StringComparison.Ordinal);
    }
}
