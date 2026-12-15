using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Independent review M-2 of the 0087 candidate: a migration script (for example one index build on a large audit table) must not inherit the 30-second Npgsql default; no database is used.</summary>
public class MigrationRunnerCommandTimeoutTests
{
    [Fact]
    public void Default_is_thirty_minutes_not_the_driver_default()
    {
        Assert.Equal(1800, MigrationRunner.DefaultScriptCommandTimeoutSeconds);
        Assert.Equal(MigrationRunner.DefaultScriptCommandTimeoutSeconds, MigrationRunner.ResolveScriptCommandTimeout(null));
    }

    [Theory]
    [InlineData("60", 60)]
    [InlineData("86400", 86400)]
    [InlineData("1", 1)]
    public void A_valid_override_is_used(string raw, int expected) => Assert.Equal(expected, MigrationRunner.ResolveScriptCommandTimeout(raw));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("86401")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public void An_invalid_override_falls_back_to_the_generous_default(string raw) =>
        Assert.Equal(MigrationRunner.DefaultScriptCommandTimeoutSeconds, MigrationRunner.ResolveScriptCommandTimeout(raw));

    [Fact]
    public void The_property_can_be_configured_explicitly() =>
        Assert.Equal(7200, new MigrationRunner("Host=unused") { ScriptCommandTimeoutSeconds = 7200 }.ScriptCommandTimeoutSeconds);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(86401)]
    public void An_out_of_range_explicit_value_is_refused(int value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MigrationRunner("Host=unused") { ScriptCommandTimeoutSeconds = value });
}
