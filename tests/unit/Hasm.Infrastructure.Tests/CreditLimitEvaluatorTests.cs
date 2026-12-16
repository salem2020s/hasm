using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Sales;
using Xunit;

namespace Hasm.Infrastructure.Tests;

// LW-M2 / Phase 3.17 R4: the pure credit-limit evaluation and the inert enforcement seam (warn-only by default, no refusal).
public class CreditLimitEvaluatorTests
{
    private static CreditExposureItem Item(decimal open, CommercialStatus status = CommercialStatus.Approved, string cur = "JOD") => new(Guid.NewGuid(), status, cur, open);
    private static CreditLimitDecision Eval(decimal? limit, decimal doc, params CreditExposureItem[] items) =>
        CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(limit, "JOD", "JOD", doc, 1m, items));

    [Fact]
    public void Exposure_exactly_equal_to_the_limit_is_within()
    {
        var d = Eval(100m, 40m, Item(60m));
        Assert.Equal(CreditLimitStatus.Within, d.Status);
        Assert.Equal(100m, d.ExposureAfter);
        Assert.Equal(0m, d.Excess);
    }

    [Fact]
    public void One_smallest_unit_above_the_limit_is_exceeded_and_below_is_within()
    {
        var over = Eval(100m, 40.0001m, Item(60m));
        Assert.Equal(CreditLimitStatus.Exceeded, over.Status);
        Assert.Equal(0.0001m, over.Excess);
        Assert.Equal(CreditLimitStatus.Within, Eval(100m, 39.9999m, Item(60m)).Status);
    }

    [Fact]
    public void Missing_limit_is_NoLimit_and_nothing_is_computed()
    {
        var d = Eval(null, 1_000_000m, Item(5m));
        Assert.Equal(CreditLimitStatus.NoLimit, d.Status);
        Assert.Null(d.ExposureAfter);
    }

    [Fact]
    public void Zero_limit_exceeds_with_any_positive_exposure_but_a_zero_document_with_no_items_is_within()
    {
        Assert.Equal(CreditLimitStatus.Exceeded, Eval(0m, 0.01m).Status);
        Assert.Equal(CreditLimitStatus.Within, Eval(0m, 0m).Status);
    }

    [Fact]
    public void Negative_limit_is_indeterminate_fail_closed()
    {
        var d = Eval(-1m, 1m);
        Assert.Equal(CreditLimitStatus.Indeterminate, d.Status);
        Assert.Equal(CreditLimitEvaluator.LimitInvalid, d.Reason);
    }

    [Fact]
    public void Draft_submitted_rejected_and_cancelled_documents_are_ignored()
    {
        var d = Eval(100m, 10m, Item(500m, CommercialStatus.Draft), Item(500m, CommercialStatus.Submitted), Item(500m, CommercialStatus.Rejected), Item(500m, CommercialStatus.Cancelled), Item(20m));
        Assert.Equal(CreditLimitStatus.Within, d.Status);
        Assert.Equal(20m, d.ExposureBefore);
    }

    [Fact]
    public void An_ignored_item_in_a_foreign_currency_does_not_make_the_evaluation_indeterminate_but_an_approved_one_does()
    {
        Assert.Equal(CreditLimitStatus.Within, Eval(100m, 10m, Item(5m, CommercialStatus.Cancelled, "USD")).Status);
        var d = Eval(100m, 10m, Item(5m, CommercialStatus.Approved, "USD"));
        Assert.Equal(CreditLimitStatus.Indeterminate, d.Status);
        Assert.Equal(CreditLimitEvaluator.CurrencyMixed, d.Reason);
    }

    [Fact]
    public void Foreign_document_is_converted_with_the_sealed_rate_exactly()
    {
        var d = CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(100m, "USD", "JOD", 100m, 0.709m, [Item(29.1m)]));
        Assert.Equal(70.9m, d.DocumentAmountBase);
        Assert.Equal(100m, d.ExposureAfter);
        Assert.Equal(CreditLimitStatus.Within, d.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_rate_is_indeterminate(int rate) =>
        Assert.Equal(CreditLimitEvaluator.RateInvalid, CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(100m, "USD", "JOD", 1m, rate, [])).Reason);

    [Fact]
    public void Base_currency_document_with_a_rate_other_than_one_is_indeterminate() =>
        Assert.Equal(CreditLimitEvaluator.RateInvalid, CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(100m, "JOD", "JOD", 1m, 1.01m, [])).Reason);

    [Theory]
    [InlineData("", "JOD")]
    [InlineData("JOD", " ")]
    [InlineData("JODX", "JOD")]
    public void Invalid_currency_codes_are_indeterminate(string doc, string baseCode) =>
        Assert.Equal(CreditLimitEvaluator.CurrencyInvalid, CreditLimitEvaluator.Evaluate(new CreditLimitEvaluationInput(100m, doc, baseCode, 1m, 1m, [])).Reason);

    [Fact]
    public void Negative_document_total_or_open_amount_is_indeterminate()
    {
        Assert.Equal(CreditLimitEvaluator.AmountInvalid, Eval(100m, -1m).Reason);
        Assert.Equal(CreditLimitEvaluator.AmountInvalid, Eval(100m, 1m, Item(-1m)).Reason);
    }

    [Fact]
    public void Decimal_arithmetic_is_exact()
    {
        var d = Eval(0.3m, 0.2m, Item(0.1m));   // 0.1 + 0.2 must equal 0.3 exactly (no binary floating point)
        Assert.Equal(CreditLimitStatus.Within, d.Status);
    }

    [Fact]
    public void Result_is_independent_of_item_order_and_repeatable()
    {
        var a = Item(10m); var b = Item(20.5m); var c = Item(0.25m);
        var one = Eval(50m, 5m, a, b, c); var two = Eval(50m, 5m, c, a, b); var three = Eval(50m, 5m, a, b, c);
        Assert.Equal(one, two);
        Assert.Equal(one, three);
    }

    [Fact]
    public void Refuse_exists_but_the_default_is_warn_only()
    {
        Assert.Equal(["WarnOnly", "Refuse"], Enum.GetNames<CreditLimitPolicy>());
        Assert.Equal(CreditLimitPolicy.WarnOnly, CreditLimitPolicies.Default);
        Assert.Equal(CreditLimitPolicy.WarnOnly, default(CreditLimitPolicy));   // even an uninitialised value is warn-only
    }
}

public class ReceivableCreditLimitCheckTests
{
    private sealed class FakeSource(params CreditExposureItem[] items) : IReceivableExposureSource
    {
        public int Calls;
        public Guid? ExcludedId;
        public Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct) { Calls++; ExcludedId = excludeDocumentId; return Task.FromResult<IReadOnlyList<CreditExposureItem>>(items); }
    }
    private sealed class Sink : ICreditLimitWarningSink
    {
        public List<CreditLimitWarning> Warnings { get; } = [];
        public Task RecordAsync(CreditLimitWarning w, CancellationToken ct) { Warnings.Add(w); return Task.CompletedTask; }
    }
    private static CreditLimitRequest Req(decimal? limit, decimal total, string cur = "JOD") => new(Guid.NewGuid(), "sales_invoice", Guid.NewGuid(), Guid.NewGuid(), PartyPaymentMode.Credit, limit, total, cur, "JOD", 1m);
    private static CreditExposureItem Open(decimal a) => new(Guid.NewGuid(), CommercialStatus.Approved, "JOD", a);

    private sealed class ThrowingSource : IReceivableExposureSource
    {
        public Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct) => throw new InvalidOperationException("invariant_violation");
    }

    [Fact]
    public async Task Exposure_reader_failure_never_blocks_under_warn_only_and_is_recorded_and_fails_closed_under_Refuse()
    {
        var sink = new Sink();
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await new ReceivableCreditLimitCheck(new ThrowingSource(), sink).DecideAsync(Guid.NewGuid(), Req(100m, 1m), CancellationToken.None));
        var w = Assert.Single(sink.Warnings);
        Assert.Equal(CreditLimitStatus.Indeterminate, w.Decision.Status);
        Assert.Equal("credit_limit_exposure_unavailable", w.Decision.Reason);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => new ReceivableCreditLimitCheck(new ThrowingSource(), null, CreditLimitPolicy.Refuse).DecideAsync(Guid.NewGuid(), Req(100m, 1m), CancellationToken.None));
    }

    [Fact]
    public async Task Warn_only_never_refuses_and_returns_NotEvaluated_but_records_an_exceeded_warning()
    {
        var sink = new Sink();
        var check = new ReceivableCreditLimitCheck(new FakeSource(Open(90m)), sink);
        var r = Req(100m, 50m);
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), r, CancellationToken.None));
        var w = Assert.Single(sink.Warnings);
        Assert.Equal(CreditLimitStatus.Exceeded, w.Decision.Status);
        Assert.Equal(40m, w.Decision.Excess);
        Assert.Equal(CreditLimitPolicy.WarnOnly, w.Policy);
        Assert.Equal(r.DocumentId, w.DocumentId);
    }

    [Fact]
    public async Task Within_and_missing_limit_record_nothing_and_a_missing_limit_does_not_even_read()
    {
        var sink = new Sink(); var src = new FakeSource(Open(10m));
        var check = new ReceivableCreditLimitCheck(src, sink);
        await check.DecideAsync(Guid.NewGuid(), Req(100m, 50m), CancellationToken.None);
        Assert.Empty(sink.Warnings); Assert.Equal(1, src.Calls);
        await check.DecideAsync(Guid.NewGuid(), Req(null, 1_000_000m), CancellationToken.None);
        Assert.Empty(sink.Warnings); Assert.Equal(1, src.Calls);
    }

    [Fact]
    public async Task Mixed_currency_is_recorded_as_indeterminate_and_not_refused_under_warn_only()
    {
        var sink = new Sink();
        var src = new FakeSource(new CreditExposureItem(Guid.NewGuid(), CommercialStatus.Approved, "USD", 5m));
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await new ReceivableCreditLimitCheck(src, sink).DecideAsync(Guid.NewGuid(), Req(100m, 1m), CancellationToken.None));
        Assert.Equal(CreditLimitEvaluator.CurrencyMixed, Assert.Single(sink.Warnings).Decision.Reason);
    }

    [Fact]
    public async Task The_document_being_approved_is_excluded_from_the_exposure_read()
    {
        var src = new FakeSource(); var r = Req(100m, 1m);
        await new ReceivableCreditLimitCheck(src).DecideAsync(Guid.NewGuid(), r, CancellationToken.None);
        Assert.Equal(r.DocumentId, src.ExcludedId);
    }

    [Fact]
    public async Task Refuse_policy_throws_only_when_explicitly_passed_and_only_when_exceeded_or_undecidable()
    {
        var check = new ReceivableCreditLimitCheck(new FakeSource(Open(90m)), null, CreditLimitPolicy.Refuse);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => check.DecideAsync(Guid.NewGuid(), Req(100m, 50m), CancellationToken.None));
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), Req(100m, 10m), CancellationToken.None));   // exactly the limit: allowed
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), Req(null, 10m), CancellationToken.None));
        var mixed = new ReceivableCreditLimitCheck(new FakeSource(new CreditExposureItem(Guid.NewGuid(), CommercialStatus.Approved, "USD", 1m)), null, CreditLimitPolicy.Refuse);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => mixed.DecideAsync(Guid.NewGuid(), Req(100m, 1m), CancellationToken.None));
    }

    [Fact]
    public async Task The_default_constructor_policy_is_warn_only()
    {
        var check = new ReceivableCreditLimitCheck(new FakeSource(Open(1_000m)));
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), Req(1m, 1m), CancellationToken.None));
    }

    [Fact]
    public void Refuse_is_named_only_in_the_receivables_policy_files_and_the_check_is_wired_only_in_the_warn_only_finance_composition()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var allowed = new[] { "CreditLimitEvaluator.cs", "ReceivableCreditLimitCheck.cs" };
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root!, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file); var name = Path.GetFileName(file);
            if (text.Contains("CreditLimitPolicy.Refuse")) Assert.Contains(name, allowed);
            // CLOUD-NIGHT-FIN (FIN-03): the ONE sanctioned composition is the lead-assigned FinanceCompositionSetup.cs, and it composes the WARN-ONLY policy (Q-R6) with the null warning sink; any other wiring still fails
            if (name == "FinanceCompositionSetup.cs") { Assert.Contains("CreditLimitPolicy.WarnOnly", text); Assert.Contains("NullCreditLimitWarningSink.Instance", text); Assert.DoesNotContain("CreditLimitPolicy.Refuse", text); continue; }
            if (!file.Contains($"{Path.DirectorySeparatorChar}Receivables{Path.DirectorySeparatorChar}") && text.Contains("ReceivableCreditLimitCheck")) Assert.Fail($"{name} wires the credit-limit enforcement");
        }
    }

    [Fact]
    public void The_seam_contract_is_unchanged_NotEvaluated_remains_the_only_outcome()
    {
        Assert.Equal(["NotEvaluated"], Enum.GetNames<CreditLimitOutcome>());
        Assert.IsAssignableFrom<ICreditLimitCheck>(new ReceivableCreditLimitCheck(new FakeSource()));
    }
}
