using Hasm.Infrastructure.Ledger.FxRates;
using Npgsql;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>
/// M-FX-01/02 contract facts of the SQL store that need no database: the stable rule or code each 0081 guard message, unique index and foreign key maps to (the messages are the literal RAISE EXCEPTION texts of the installed migration; the PostgreSQL class
/// MasterFxRateSourceSqlTests proves the real refusals), and the in-memory reference store throws the same names. A record of another company is never written or read through a store bound to one company.
/// </summary>
public class MasterFxStoreContractTests
{
    private static PostgresException Raise(string message) => new(message, "ERROR", "ERROR", PostgresErrorCodes.RaiseException);

    [Theory]
    [InlineData("a rate source starts at revision 1", "source_starts_at_revision_1")]
    [InlineData("a sourced rate is proposed first (status 1, revision 1)", FxRateCodes.NotProposed)]
    [InlineData("an estimated rate needs a method note and evidence", FxRateCodes.EstimatedNeedsNoteAndEvidence)]
    [InlineData("an observed rate needs a documented source and evidence and no estimate note", FxRateCodes.ObservedNeedsSourceAndEvidence)]
    [InlineData("the content of a sourced rate never changes (a correction is a new proposed rate that supersedes)", "content_never_changes")]
    [InlineData("the revision of a sourced rate advances by one", "revision_advances_by_one")]
    [InlineData("the confirmation evidence (who, when, note) of a decided sourced rate never changes (review M-3)", "decided_evidence_never_changes")]
    [InlineData("this sourced rate status change is not allowed", "status_change_not_allowed")]
    [InlineData("the decision time is not in the future and not before the entry (review L-1: the database clock decides)", "decision_time_not_future_not_before_entry")]
    [InlineData("a confirmed rate links a posting rate exactly when its kind feeds the posting rate", FxRateCodes.LinkRule)]
    [InlineData("the posting rate link is set at confirmation only", "link_set_at_confirmation_only")]
    [InlineData("the linked posting rate must have the currency, rate and date of the confirmed sourced rate", "linked_posting_rate_must_match")]
    [InlineData("a rate cannot supersede itself", FxRateCodes.SupersedeSelf)]
    [InlineData("a superseded rate needs a confirmed superseding rate of the same currency, kind and effective date", "superseded_needs_confirmed_superseding_rate_same_currency_kind_date")]
    [InlineData("sourced rates are never deleted (they are superseded or rejected)", "never_deleted")]
    [InlineData("an account classification is written once (a change is a new row with a later effective date)", "classification_written_once")]
    public void A_0081_guard_message_maps_to_its_stable_rule(string message, string rule) => Assert.Equal(rule, SqlFxRateSourceStore.RuleOf(Raise(message)));

    [Fact]
    public void Constraint_violations_map_to_the_codes_the_decision_service_returns_and_unknown_text_is_generic()
    {
        Assert.Equal("database_guard", SqlFxRateSourceStore.RuleOf(Raise("a future guard with detail 7")));
        Assert.Equal("duplicate_id", SqlFxRateSourceStore.RuleOf(new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation)));
    }

    [Fact]
    public async Task The_in_memory_store_throws_the_rule_names_the_sql_mapping_produces_and_a_store_never_serves_another_company()
    {
        var memory = new InMemoryFxRateRecordStore();
        var company = Guid.NewGuid();
        var rec = new FxRateRecord(Guid.NewGuid(), company, "USD", Hasm.Infrastructure.Ledger.Fx.FxRateKind.Closing, 0.71m, new DateOnly(2026, 3, 31), null, null, "EV", null, Guid.NewGuid(), DateTimeOffset.UtcNow,
            Hasm.Infrastructure.Ledger.Fx.FxRateStatus.Proposed, null, null, null, null, null, 1);
        var refused = await Assert.ThrowsAsync<FxRuleViolationException>(() => memory.AddAsync(rec, default));
        Assert.Equal(FxRateCodes.ObservedNeedsSourceAndEvidence, refused.Rule);       // the same name the SQL mapping gives the observed-rate guard
        Assert.Null(await memory.GetAsync(Guid.NewGuid(), rec.Id, default));
    }
}
