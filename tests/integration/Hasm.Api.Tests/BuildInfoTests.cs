using Hasm.Api.Hosting;

namespace Hasm.Api.Tests;

public class BuildInfoTests
{
    [Fact]
    public void Informational_version_is_cut_at_the_commit_suffix_and_the_commit_is_the_default_build_id()
    {
        var i = BuildInfo.Resolve("0.0.0-internal.17+a890a1224212efed6473b8aa0dd9690e2730c99d", "0.0.0", null, "preview");
        Assert.Equal("0.0.0-internal.17", i.Version);
        Assert.Equal("a890a1224212", i.BuildId);
        Assert.Equal("preview", i.Channel);
    }

    [Fact]
    public void Configured_build_id_wins_over_the_commit_suffix()
    {
        Assert.Equal("run-17", BuildInfo.Resolve("1.2.3+abc", "1.2.3", "run-17", "release").BuildId);
    }

    [Fact]
    public void Missing_values_fall_back_to_the_assembly_version_and_unknown()
    {
        var i = BuildInfo.Resolve(null, "1.0.0", null, null);
        Assert.Equal(new BuildInfo.Info("1.0.0", "unknown", "unknown"), i);
        Assert.Equal("unknown", BuildInfo.Resolve(null, null, null, null).Version);
    }

    [Theory]
    [InlineData("production")]
    [InlineData("")]
    [InlineData("Preview")]
    [InlineData("preview; drop")]
    public void An_unlisted_channel_is_unknown(string channel) => Assert.Equal("unknown", BuildInfo.Resolve("1.0.0", "1.0.0", null, channel).Channel);

    [Theory]
    [InlineData("C:\\Users\\someone\\build")]
    [InlineData("a b")]
    [InlineData("<script>")]
    [InlineData("")]
    [InlineData("x1234567890123456789012345678901234567890123456789012345678901234567890")]
    public void A_malformed_build_id_or_version_is_never_echoed(string bad)
    {
        var i = BuildInfo.Resolve(bad, bad, bad, "release");
        Assert.Equal("unknown", i.BuildId);
        Assert.Equal("unknown", i.Version);
    }
}
