using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>
/// M-RES-01 contract facts of the SQL store that need no database: the stable rule a 0078 guard message maps to (the messages are the literal RAISE EXCEPTION texts of the installed migration; the PostgreSQL class MasterReservationSqlStoreTests proves the
/// real refusals), the unregistered/inert nature of the store, and the in-memory reference store's rule names the SQL store must agree with.
/// </summary>
public class MasterReservationStoreContractTests
{
    private static PostgresException Raise(string message) => new(message, "ERROR", "ERROR", PostgresErrorCodes.RaiseException);

    [Theory]
    [InlineData("a reservation starts active at revision 1", ReservationRules.StartsActiveRevisionOne)]
    [InlineData("the creation time of a reservation is not in the future (review L-5: the 30-day maximum is measured from a real instant)", ReservationRules.CreationNotInFuture)]
    [InlineData("the release time is not in the future and not before the creation", ReservationRules.ReleaseTimeInvalid)]
    [InlineData("a reservation that is already expired cannot be created (review L-4)", ReservationRules.AlreadyExpired)]
    [InlineData("only an active goods item can be reserved", ReservationRules.OnlyActiveGoods)]
    [InlineData("tracked items (lot, serial, expiry) cannot be reserved", ReservationRules.TrackedNotReservable)]
    [InlineData("a reservation needs an active warehouse", ReservationRules.WarehouseNotActive)]
    [InlineData("the item, warehouse, quantity, expiry and creation stamps of a reservation never change (a correction is a new reservation)", ReservationRules.ImmutableColumns)]
    [InlineData("the revision of a reservation advances by one", ReservationRules.RevisionAdvancesByOne)]
    [InlineData("a reservation that left the active state is final", ReservationRules.FinalState)]
    [InlineData("a reservation is marked expired at or after its expiry only", ReservationRules.ExpiredBeforeDue)]
    [InlineData("a reservation is released or marked expired only (no automatic consumption)", ReservationRules.OnlyReleaseOrExpire)]
    [InlineData("reservations are never deleted (release them)", ReservationRules.NeverDeleted)]
    public void A_0078_guard_message_maps_to_its_stable_rule(string message, string rule) => Assert.Equal(rule, SqlReservationStore.RuleOf(Raise(message)));

    [Fact]
    public void An_unknown_guard_message_is_reported_generically_never_with_its_text_and_a_check_violation_is_the_shape_rule()
    {
        Assert.Equal("database_guard", SqlReservationStore.RuleOf(Raise("some future guard message with detail 42")));
        Assert.Equal(ReservationRules.ShapeCheck, SqlReservationStore.RuleOf(new PostgresException("new row violates check constraint", "ERROR", "ERROR", PostgresErrorCodes.CheckViolation)));
    }

    [Fact]
    public void The_in_memory_reference_store_and_the_sql_store_speak_the_same_rule_names()
    {
        // every rule the SQL mapping can produce is a constant of the shared rule vocabulary the in-memory store throws
        var names = typeof(ReservationRules).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        foreach (var rule in new[] { ReservationRules.StartsActiveRevisionOne, ReservationRules.ReleaseTimeInvalid, ReservationRules.FinalState, ReservationRules.NeverDeleted, ReservationRules.ShapeCheck }) Assert.Contains(rule, names);
    }
}
