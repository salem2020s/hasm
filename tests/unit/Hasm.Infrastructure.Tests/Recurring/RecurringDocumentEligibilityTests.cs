using Hasm.Infrastructure.Recurring.Policy;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringDocumentEligibilityTests
{
    private static readonly HashSet<string> Reg = ["SalesInvoice", "PurchaseInvoice", "BankTransfer"];
    private static readonly HashSet<string> Deny = ["BankTransfer", "PaymentRun"];
    private static RecurringEligibilityVerdict E(RecurringEligibilityRequest r) => RecurringDocumentEligibility.Evaluate(r, Reg, Deny);

    [Fact] public void Draft_is_default() { var v = E(new("SalesInvoice")); Assert.True(v.Allowed); Assert.Equal(RecurringGateMode.DraftOnly, v.Mode); }
    [Fact] public void Submit_into_approval_allowed() { var v = E(new("SalesInvoice", RecurringGateMode.SubmitIntoApproval)); Assert.True(v.Allowed); Assert.Equal(RecurringGateMode.SubmitIntoApproval, v.Mode); }
    [Fact] public void Auto_approve_refused() { Assert.Equal("recurring_auto_approve_not_decided", E(new("SalesInvoice", AutoApprove: true)).Code); }
    [Fact] public void Auto_post_refused() { Assert.Equal("recurring_auto_post_not_decided", E(new("SalesInvoice", AutoPost: true)).Code); }
    [Fact] public void Auto_post_wins_when_both_requested() { Assert.Equal("recurring_auto_post_not_decided", E(new("SalesInvoice", AutoApprove: true, AutoPost: true)).Code); }
    [Fact] public void Auto_options_refused_even_with_submit_mode() { Assert.False(E(new("SalesInvoice", RecurringGateMode.SubmitIntoApproval, AutoApprove: true)).Allowed); }
    [Fact] public void Bank_transfer_refused_even_if_registered() { Assert.Equal("recurring_payment_type_forbidden", E(new("BankTransfer")).Code); }
    [Fact] public void Unknown_type_refused() { Assert.Equal("recurring_document_type_not_registered", E(new("Mystery")).Code); }
    [Theory] [InlineData(null)] [InlineData("")] [InlineData("  ")]
    public void Empty_type_refused(string? t) { Assert.Equal("recurring_document_type_not_registered", E(new(t)).Code); }
    [Fact] public void Invalid_mode_refused() { Assert.Equal("recurring_gate_mode_invalid", E(new("SalesInvoice", (RecurringGateMode)7)).Code); }
    [Fact] public void Empty_registry_refuses_everything() { Assert.False(RecurringDocumentEligibility.Evaluate(new("SalesInvoice"), new HashSet<string>(), Deny).Allowed); }

    [Fact]
    public void Source_file_has_no_posting_call()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src"))) d = d.Parent;
        var text = File.ReadAllText(Path.Combine(d!.FullName, "src/backend/Hasm.Infrastructure/Recurring/Policy/RecurringDocumentEligibility.cs"));
        foreach (var token in new[] { "PostAsync", "Journal", "LedgerService", "StockPosting", "Npgsql" }) Assert.DoesNotContain(token, text);
    }
}
