using Hasm.Infrastructure.BankReconciliation;
using Xunit;

namespace Hasm.Infrastructure.Tests.BankReconciliation;

/// <summary>FIN-15: the pure close-evidence assembly (no storage, no route). Every refusal is a stable code and seals nothing.</summary>
public sealed class ReconciliationEvidenceAssemblerTests
{
    private static readonly Guid S = Guid.NewGuid(), Bank = Guid.NewGuid(), Opener = Guid.NewGuid(), Reviewer = Guid.NewGuid(), Closer = Guid.NewGuid();
    private static readonly string H = new('b', 64);
    private static readonly DateTimeOffset T = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);

    private static ReconciliationSessionView Closed(Guid? reviewer = null, Guid? closer = null, bool open = false) => new(S, Bank, open, Opener, T, closer ?? Closer, T, 4, reviewer ?? Reviewer);
    private static BankMatchView M(decimal amount = 10m, Guid? session = null, bool voided = false) => new(Guid.NewGuid(), session ?? S, Guid.NewGuid(), Guid.NewGuid(), amount, Opener, T, voided ? Closer : null, voided ? T : null);
    private static CurrencyDifference D(string cur = "JOD") => new(cur, 0m, 0m, 0, 0);

    private static EvidenceAssemblyResult Run(ReconciliationSessionView? s = null, IReadOnlyList<BankMatchView>? m = null, IReadOnlyList<CurrencyDifference>? d = null, IReadOnlyList<Guid>? f = null, IReadOnlyList<string>? h = null) =>
        ReconciliationEvidenceAssembler.Assemble(s ?? Closed(), m ?? [M()], d ?? [D()], f ?? [], h ?? [H]);

    [Fact]
    public void A_clean_closed_session_yields_the_evidence_and_the_seal_of_the_existing_seal_function_independent_of_input_order()
    {
        var m1 = M(10m); var m2 = M(20m);
        var a = Run(m: [m1, m2]); var b = Run(m: [m2, m1]);
        Assert.True(a.Ok, a.Error);
        Assert.Equal(S, a.Evidence!.SessionId); Assert.Equal(Reviewer, a.Evidence.ReviewedBy); Assert.Equal(Closer, a.Evidence.ClosedBy); Assert.Equal(2, a.Evidence.Matches.Count);
        Assert.All(a.Evidence.Matches, x => Assert.False(x.Voided));
        Assert.Equal(ReconciliationEvidenceSeal.Compute(a.Evidence), a.Seal);
        Assert.Equal(a.Seal, b.Seal);
        Assert.Equal(64, a.Seal!.Length);
    }

    [Theory]
    [InlineData("open", "session_not_closed")]
    [InlineData("noreviewer", "session_not_reviewed")]
    [InlineData("samereviewer", "closer_must_differ")]
    public void A_session_that_is_not_properly_reviewed_and_closed_is_refused(string kind, string code)
    {
        var s = kind switch
        {
            "open" => new ReconciliationSessionView(S, Bank, true, Opener, T, null, null, 2, Reviewer),
            "noreviewer" => new ReconciliationSessionView(S, Bank, false, Opener, T, Closer, T, 4, null),
            _ => Closed(reviewer: Closer),
        };
        var r = Run(s: s);
        Assert.False(r.Ok); Assert.Equal(code, r.Error); Assert.Null(r.Seal);
    }

    [Fact] public void An_open_reversal_flag_refuses_the_assembly() => Assert.Equal("reversal_flag_open", Run(f: [Guid.NewGuid()]).Error);
    [Fact] public void A_match_of_another_session_is_refused() => Assert.Equal("match_of_another_session", Run(m: [M(session: Guid.NewGuid())]).Error);
    [Fact] public void A_voided_match_in_the_active_set_is_refused() => Assert.Equal("voided_match_in_active_set", Run(m: [M(voided: true)]).Error);
    [Fact] public void A_duplicated_match_is_refused() { var m = M(); Assert.Equal("duplicate_match", Run(m: [m, m]).Error); }
    [Theory] [InlineData("short")] [InlineData("zz")] public void A_malformed_source_hash_is_refused(string hash) => Assert.Equal("source_hash_invalid", Run(h: [hash]).Error);
    [Fact] public void A_malformed_or_repeated_currency_is_refused() { Assert.Equal("difference_invalid", Run(d: [D("jod")]).Error); Assert.Equal("difference_invalid", Run(d: [D(), D()]).Error); }

    [Fact]
    public void The_seal_moves_when_a_match_amount_or_a_source_hash_changes()
    {
        var m = M(10m);
        var baseline = Run(m: [m]).Seal;
        Assert.NotEqual(baseline, Run(m: [m with { MatchedAmount = 10.01m }]).Seal);
        Assert.NotEqual(baseline, Run(m: [m], h: [new string('c', 64)]).Seal);
        Assert.NotEqual(baseline, Run(m: [m], d: [new CurrencyDifference("JOD", 1m, 0m, 1, 0)]).Seal);
    }
}
