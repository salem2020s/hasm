using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>The template model and the 0079 guard of the in-memory store: frozen versus mutable columns, revision, pause shape, delete refusal.</summary>
public class RecurringTemplateModelTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly InMemoryRecurringTemplateStore _s = new(new TplClock(T0));
    private static RecurringTemplate Make() => new(Guid.NewGuid(), "sales_invoice", "p", RecurrenceUnit.Month, 2, new DateOnly(2026, 1, 31), null, "UTC", false, null, null, 1, Guid.NewGuid(), T0, Guid.NewGuid(), T0);
    private static string Rule(Exception e) => ((RecurringTemplateRuleViolationException)e).Rule;

    [Fact] public void Rule_and_state_are_derived_from_the_columns()
    {
        var t = Make();
        Assert.Equal(new RecurrenceRule(RecurrenceUnit.Month, 2, new DateOnly(2026, 1, 31), null), t.Rule);
        var st = t.ToState(); Assert.Equal(t.Id, st.TemplateId); Assert.False(st.Paused); Assert.Equal("UTC", st.TimeZoneId);
        Assert.True(t with { Paused = true, PausedAtUtc = T0, PausedBy = Guid.NewGuid() } is { } p && p.ToState().Paused);
    }

    [Fact] public void Frozen_columns_are_exactly_the_0079_trigger_set()
    {
        var t = Make();
        Assert.True(t.FrozenColumnsEqual(t with { End = new DateOnly(2030, 1, 1), PayloadRef = "q", Paused = true, PausedAtUtc = T0, PausedBy = Guid.NewGuid(), Revision = 9, UpdatedBy = Guid.NewGuid(), UpdatedAtUtc = T0.AddDays(1) }));   // mutable columns
        Assert.False(t.FrozenColumnsEqual(t with { Id = Guid.NewGuid() }));
        Assert.False(t.FrozenColumnsEqual(t with { DocumentType = "other" }));
        Assert.False(t.FrozenColumnsEqual(t with { Unit = RecurrenceUnit.Week }));
        Assert.False(t.FrozenColumnsEqual(t with { Every = 3 }));
        Assert.False(t.FrozenColumnsEqual(t with { Start = new DateOnly(2026, 2, 1) }));
        Assert.False(t.FrozenColumnsEqual(t with { TimeZoneId = "Europe/Paris" }));
        Assert.False(t.FrozenColumnsEqual(t with { CreatedBy = Guid.NewGuid() }));
        Assert.False(t.FrozenColumnsEqual(t with { CreatedAtUtc = T0.AddDays(1) }));
    }

    [Fact] public async Task Insert_requires_revision_one_and_a_unique_id()
    {
        var t = Make();
        Assert.Equal(RecurringTemplateRules.StartsAtRevisionOne, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.InsertAsync(t with { Revision = 2 }, default))));
        Assert.True(await _s.InsertAsync(t, default)); Assert.False(await _s.InsertAsync(t, default));
    }

    [Theory]
    [InlineData("every0")] [InlineData("every367")] [InlineData("endBeforeStart")] [InlineData("badType")] [InlineData("emptyPayload")] [InlineData("untrimmedPayload")] [InlineData("longPayload")] [InlineData("emptyZone")] [InlineData("revision0")]
    public async Task Insert_check_constraint_refuses(string which)
    {
        var t = which switch
        {
            "every0" => Make() with { Every = 0 }, "every367" => Make() with { Every = 367 }, "endBeforeStart" => Make() with { End = new DateOnly(2025, 1, 1) },
            "badType" => Make() with { DocumentType = "Sales" }, "emptyPayload" => Make() with { PayloadRef = "" }, "untrimmedPayload" => Make() with { PayloadRef = " p" },
            "longPayload" => Make() with { PayloadRef = new string('x', 201) }, "emptyZone" => Make() with { TimeZoneId = "" }, _ => Make() with { Revision = 0 },
        };
        await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.InsertAsync(t, default));
    }

    [Fact] public async Task Insert_pause_shape_check()
    {
        Assert.Equal(RecurringTemplateRules.PauseShape, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.InsertAsync(Make() with { Paused = true }, default))));
        Assert.Equal(RecurringTemplateRules.PauseShape, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.InsertAsync(Make() with { PausedBy = Guid.NewGuid() }, default))));
        Assert.True(RecurringTemplateValidator.PauseShapeValid(Make() with { Paused = true, PausedAtUtc = T0, PausedBy = Guid.NewGuid() }));
    }

    [Fact] public async Task Replace_refuses_each_frozen_column_and_a_skipped_revision_but_allows_mutable_changes()
    {
        var t = Make(); await _s.InsertAsync(t, default);
        foreach (var frozen in new[] { t with { DocumentType = "other", Revision = 2 }, t with { Every = 3, Revision = 2 }, t with { TimeZoneId = "Asia/Tokyo", Revision = 2 }, t with { Start = new DateOnly(2026, 3, 1), Revision = 2 }, t with { Unit = RecurrenceUnit.Day, Revision = 2 } })
            Assert.Equal(RecurringTemplateRules.FrozenColumns, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.ReplaceAsync(frozen, 1, default))));
        Assert.Equal(RecurringTemplateRules.RevisionAdvancesByOne, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _s.ReplaceAsync(t with { Revision = 3, PayloadRef = "q" }, 1, default))));
        Assert.True((await _s.ReplaceAsync(t with { Revision = 2, PayloadRef = "q", End = new DateOnly(2030, 1, 1) }, 1, default)).IsOk);
        Assert.Equal("q", (await _s.GetAsync(t.Id, default))!.PayloadRef);
    }

    [Fact] public async Task Replace_unknown_and_stale_revision_report_the_current_revision()
    {
        var t = Make(); await _s.InsertAsync(t, default);
        Assert.Equal(RecurringTemplateCodes.NotFound, (await _s.ReplaceAsync(Make() with { Revision = 2 }, 1, default)).Code);
        var stale = await _s.ReplaceAsync(t with { Revision = 5 }, 4, default);
        Assert.Equal(RecurringTemplateCodes.RevisionMismatch, stale.Code); Assert.Equal(1, stale.CurrentRevision);
    }

    [Fact] public async Task Skip_needs_an_existing_template_and_is_written_once()
    {
        Assert.Equal(RecurringTemplateRules.SkipUnknownTemplate, Rule(await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() =>
            _s.WithTemplateLockAsync(Guid.NewGuid(), RecurringTemplateLockMode.Edit, u => u.AddSkipAsync(new RecurringSkip(Guid.NewGuid(), 0, new DateOnly(2026, 1, 1), "x", Guid.NewGuid(), T0), default), default))));
        var t = Make(); await _s.InsertAsync(t, default);
        Assert.True(await _s.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.AddSkipAsync(new RecurringSkip(t.Id, 0, new DateOnly(2026, 1, 31), "x", Guid.NewGuid(), T0), default), default));
        Assert.False(await _s.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.AddSkipAsync(new RecurringSkip(t.Id, 0, new DateOnly(2026, 1, 31), "y", Guid.NewGuid(), T0), default), default));
        Assert.Single(await _s.ListSkipsAsync(t.Id, default));
    }

    [Fact] public void Model_stores_no_approval_retry_window_or_stale_claim_column()
    {
        var names = typeof(RecurringTemplate).GetProperties().Select(p => p.Name).ToHashSet();
        foreach (var banned in new[] { "ApprovalMode", "RetryEnabled", "CatchUpWindowDays", "StaleClaimMinutes", "StaleClaimAfter" }) Assert.DoesNotContain(banned, names);
    }
}
