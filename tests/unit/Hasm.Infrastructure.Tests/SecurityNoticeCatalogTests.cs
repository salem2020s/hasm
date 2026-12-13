using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class SecurityNoticeCatalogTests
{
    [Fact]
    public void Every_known_code_has_distinct_arabic_and_english_text_without_identities_or_secrets()
    {
        for (short code = 1; code <= 7; code++)
        {
            Assert.True(SecurityNoticeCatalog.IsKnown(code));
            var (ar, en) = SecurityNoticeCatalog.TextFor(code);
            Assert.NotEqual(ar, en);
            Assert.DoesNotContain("{", en); Assert.DoesNotContain("{", ar);   // no placeholder that could carry a name, address or code
            Assert.Contains(ar, c => c is >= '؀' and <= 'ۿ');
        }
    }

    [Fact]
    public void An_unknown_code_gets_the_neutral_text()
    {
        Assert.False(SecurityNoticeCatalog.IsKnown(999));
        Assert.Contains("audit", SecurityNoticeCatalog.TextFor(999).En);
    }
}
