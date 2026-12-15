using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateForwardResumeDecideTests
{
    private static UpdateJournalState State(UpdateOutcome o, bool pastPnr = false, string? inFlight = null) =>
        new(o, [], new HashSet<string>(), new HashSet<string>(), inFlight, null, null, pastPnr, false, 1, new Dictionary<string, string>());

    [Theory]
    [InlineData(UpdateOutcome.None, "update_journal_empty")]
    [InlineData(UpdateOutcome.Applied, "update_already_applied")]
    [InlineData(UpdateOutcome.Committed, "update_already_applied")]
    [InlineData(UpdateOutcome.RolledBack, "update_rolled_back")]
    [InlineData(UpdateOutcome.RollingBack, "resume_forward_not_offered")]
    [InlineData(UpdateOutcome.RollbackFailed, "resume_forward_not_offered")]
    public void States_with_nothing_to_resume_forward_are_refused_with_a_stable_code(UpdateOutcome o, string code) => Assert.Equal(code, UpdateForwardResume.Decide(State(o, pastPnr: true)));

    [Fact]
    public void Past_the_point_of_no_return_a_failed_or_in_progress_update_is_offered_the_forward_resume()
    {
        Assert.Null(UpdateForwardResume.Decide(State(UpdateOutcome.ForwardFailed, pastPnr: true)));
        Assert.Null(UpdateForwardResume.Decide(State(UpdateOutcome.InProgress, pastPnr: true)));
    }

    [Fact]
    public void A_stop_inside_the_point_of_no_return_step_is_ambiguous_and_refused()
    {
        Assert.Equal("point_of_no_return_ambiguous", UpdateForwardResume.Decide(State(UpdateOutcome.InProgress, inFlight: UpdateForwardResume.PointOfNoReturnStepName)));
    }

    [Fact]
    public void Before_the_point_of_no_return_the_forward_resume_is_not_offered()
    {
        Assert.Equal("resume_forward_not_offered", UpdateForwardResume.Decide(State(UpdateOutcome.InProgress, inFlight: "migrate")));
        Assert.Equal("resume_forward_not_offered", UpdateForwardResume.Decide(State(UpdateOutcome.ForwardFailed)));
    }
}
