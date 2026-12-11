using Hasm.Infrastructure.Ledger;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class ChequeStateMachineTests
{
    private static readonly ChequeState[] All = Enum.GetValues<ChequeState>();

    [Fact]
    public void Incoming_happy_path_and_return()
    {
        var s = ChequeStateMachine.Transition(ChequeDirection.Incoming, ChequeState.Portfolio, ChequeState.Deposited);
        s = ChequeStateMachine.Transition(ChequeDirection.Incoming, s, ChequeState.UnderCollection);
        Assert.Equal(ChequeState.Collected, ChequeStateMachine.Transition(ChequeDirection.Incoming, s, ChequeState.Collected));
        Assert.Equal(ChequeState.Returned, ChequeStateMachine.Transition(ChequeDirection.Incoming, s, ChequeState.Returned));
    }

    [Theory]
    [InlineData(ChequeState.Collected)]
    [InlineData(ChequeState.Returned)]
    [InlineData(ChequeState.Cancelled)]
    [InlineData(ChequeState.Endorsed)]
    public void Terminal_states_have_no_exit(ChequeState terminal)
    {
        foreach (var d in Enum.GetValues<ChequeDirection>())
            foreach (var to in All)
                Assert.False(ChequeStateMachine.CanTransition(d, terminal, to));
    }

    [Fact]
    public void Cannot_deposit_twice_or_collect_from_portfolio()
    {
        Assert.Throws<InvalidOperationException>(() => ChequeStateMachine.Transition(ChequeDirection.Incoming, ChequeState.Deposited, ChequeState.Deposited));
        Assert.Throws<InvalidOperationException>(() => ChequeStateMachine.Transition(ChequeDirection.Incoming, ChequeState.Portfolio, ChequeState.Collected));
    }

    [Fact]
    public void Endorsement_is_refused_from_every_state()
    {
        foreach (var d in Enum.GetValues<ChequeDirection>())
            foreach (var from in All)
                Assert.False(ChequeStateMachine.CanTransition(d, from, ChequeState.Endorsed));
    }

    [Fact]
    public void Outgoing_cannot_be_deposited()
    {
        Assert.False(ChequeStateMachine.CanTransition(ChequeDirection.Outgoing, ChequeState.Portfolio, ChequeState.Deposited));
        Assert.Equal(ChequeState.Cancelled, ChequeStateMachine.Transition(ChequeDirection.Outgoing, ChequeState.Portfolio, ChequeState.Cancelled));
    }
}
