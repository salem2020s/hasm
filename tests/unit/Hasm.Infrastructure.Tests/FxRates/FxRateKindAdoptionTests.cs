using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.FxRates;

public sealed class FxRateKindAdoptionTests
{
    [Fact]
    public void Numbering_is_unchanged_1_2_3()
    {
        Assert.Equal(1, (int)FxRateKind.Spot);
        Assert.Equal(2, (int)FxRateKind.Closing);
        Assert.Equal(3, (int)FxRateKind.Estimated);
        Assert.Equal(new[] { 1, 2, 3 }, Enum.GetValues<FxRateKind>().Select(k => (int)k).OrderBy(x => x).ToArray());
    }

    [Theory]
    [InlineData(RateKind.Spot, FxRateKind.Spot)]
    [InlineData(RateKind.Closing, FxRateKind.Closing)]
    [InlineData(RateKind.Estimated, FxRateKind.Estimated)]
    public void Map_round_trips(RateKind legacy, FxRateKind fx)
    {
        Assert.Equal(fx, legacy.ToFx());
        Assert.Equal(legacy, fx.ToInput());
    }

    [Fact]
    public void Stored_rate_record_carries_the_single_enum() =>
        Assert.Equal(typeof(FxRateKind), typeof(SourcedRate).GetProperty(nameof(SourcedRate.Kind))!.PropertyType);

    [Fact]
    public void Kind_table_covers_every_enum_value() =>
        Assert.All(Enum.GetValues<FxRateKind>(), k => Assert.NotNull(FxRateKindTable.Find(k)));

    [Fact]
    public void No_posting_call_exists_in_the_FxRates_folder()
    {
        var dir = Path.GetDirectoryName(typeof(FxRateKindAdoptionTests).Assembly.Location)!;
        string? root = dir;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Ledger", "FxRates"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var files = Directory.GetFiles(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Ledger", "FxRates"), "*.cs");
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var code = string.Join('\n', File.ReadAllLines(f).Where(l => !l.TrimStart().StartsWith("///") && !l.TrimStart().StartsWith("//")));
            Assert.DoesNotContain("PostAsync", code);
            Assert.DoesNotContain("IJournalPoster", code);
            Assert.DoesNotContain("JournalPosting", code);
        }
    }
}
