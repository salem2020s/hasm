using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 slice S3a: the deterministic key of one physical event, <c>commdoc:&lt;id&gt;:physical:&lt;n&gt;</c> (docs/PHASE-3.13.md principle 2, section 7).</summary>
public class PhysicalEventKeyTests
{
    private static readonly Guid DocA = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid DocB = Guid.Parse("11111111-2222-3333-4444-555555555556");

    [Fact]
    public void The_key_is_deterministic_and_has_the_documented_shape()
    {
        Assert.Equal("commdoc:11111111-2222-3333-4444-555555555555:physical:1", PhysicalEventKey.Of(DocA, 1));
        Assert.Equal(PhysicalEventKey.Of(DocA, 7), PhysicalEventKey.Of(DocA, 7));
        Assert.Equal("commdoc:11111111-2222-3333-4444-555555555555:physical:12", PhysicalEventKey.Of(DocA, 12));   // no padding, no culture dependence
    }

    [Fact]
    public void The_key_is_distinct_per_document_and_per_ordinal_so_nothing_collides()
    {
        var keys = new[] { DocA, DocB }.SelectMany(d => Enumerable.Range(1, 50).Select(n => PhysicalEventKey.Of(d, n))).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.NotEqual(PhysicalEventKey.Of(DocA, 1), PhysicalEventKey.Of(DocA, 11));    // ordinal 1 and 11 are not prefixes of each other once the key is complete
        var random = Enumerable.Range(0, 200).Select(_ => PhysicalEventKey.Of(Guid.NewGuid(), 1)).ToList();
        Assert.Equal(random.Count, random.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void An_empty_document_or_an_ordinal_below_one_is_refused()
    {
        Assert.Throws<ArgumentException>(() => PhysicalEventKey.Of(Guid.Empty, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PhysicalEventKey.Of(DocA, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PhysicalEventKey.Of(DocA, -3));
    }

    [Fact]
    public void The_key_stays_inside_the_length_the_idempotency_columns_use()
    {
        Assert.True(PhysicalEventKey.Of(Guid.NewGuid(), int.MaxValue).Length < 100);
    }
}
