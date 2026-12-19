using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Reader;

namespace Hasm.Infrastructure.Tests;

public sealed class CompanyMigrationContextReaderTests
{
    private static readonly DateOnly Cut = new(2026, 12, 31);

    [Fact]
    public void Base_only_company_is_not_entitled_and_has_units()
    {
        var c = CompanyMigrationContextReader.Build([("SYP", true, 2)], Cut, false);
        Assert.NotNull(c);
        Assert.Equal("SYP", c!.BaseCurrency);
        Assert.Equal(2, c.CurrencyMinorUnits["SYP"]);
        Assert.False(c.MultiCurrencyEntitled);
        Assert.Equal(MigrationDutyProfile.FourPerson, c.DutyProfile);
        Assert.Equal(Cut, c.Cutover);
    }

    [Fact]
    public void Entitled_company_lists_every_enabled_currency()
    {
        var c = CompanyMigrationContextReader.Build([("SYP", true, 2), ("USD", false, 2), ("KWD", false, 3)], Cut, true);
        Assert.NotNull(c);
        Assert.True(c!.MultiCurrencyEntitled);
        Assert.Equal(3, c.CurrencyMinorUnits.Count);
        Assert.Equal(3, c.CurrencyMinorUnits["KWD"]);
    }

    [Fact]
    public void Missing_base_two_bases_or_undefined_units_fail_closed()
    {
        Assert.Null(CompanyMigrationContextReader.Build([("USD", false, 2)], Cut, false));
        Assert.Null(CompanyMigrationContextReader.Build([], Cut, false));
        Assert.Null(CompanyMigrationContextReader.Build([("SYP", true, 2), ("USD", true, 2)], Cut, true));
        Assert.Null(CompanyMigrationContextReader.Build([("SYP", true, null)], Cut, false));
        Assert.Null(CompanyMigrationContextReader.Build([("SYP", true, 2), ("USD", false, -1)], Cut, true));
        Assert.Null(CompanyMigrationContextReader.Build([("SYP", true, 2), ("SYP", false, 2)], Cut, true));
    }
}
