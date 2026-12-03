using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.CompanyConfiguration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>The text-bound query parameters of the master-data list endpoints: a malformed value names its parameter, nothing else changes (no database needed).</summary>
public class ListParametersTests
{
    [Fact]
    public void Valid_or_absent_values_pass_and_an_empty_offset_or_limit_counts_as_absent()
    {
        Assert.Null(ListParameters.TryParse(null, null, null, out var none));
        Assert.False(none.Requested);
        Assert.Null(ListParameters.TryParse(null, "", " ", out var blank));
        Assert.False(blank.Requested);                                               // exactly what the typed binding did
        Assert.Null(ListParameters.TryParse("abc", "0", "500", out var all));
        Assert.Equal(("abc", 0, 500, true), (all.Search, all.Offset, all.Limit, all.Requested));
        Assert.Null(ListParameters.TryParse("", null, null, out var emptySearch));
        Assert.True(emptySearch.Requested);                                          // an explicit empty search selects the paged form, as before
    }

    [Theory]
    [InlineData(null, "abc", null, "offset")]
    [InlineData(null, "-1", null, "offset")]
    [InlineData(null, "1.5", null, "offset")]
    [InlineData(null, "99999999999", null, "offset")]
    [InlineData(null, null, "abc", "limit")]
    [InlineData(null, null, "0", "limit")]
    [InlineData(null, null, "-3", "limit")]
    [InlineData(null, null, "1e3", "limit")]
    [InlineData("a\nb", null, null, "search")]
    public void A_malformed_value_names_the_first_offending_parameter(string? search, string? offset, string? limit, string field)
        => Assert.Equal(field, ListParameters.TryParse(search, offset, limit, out _));

    [Theory]
    [InlineData(null, null, 0, 50)]
    [InlineData("", "  ", 0, 50)]
    [InlineData("0", "1", 0, 1)]
    [InlineData(" 7 ", " 200 ", 7, 200)]                       // surrounding whitespace is ignored
    [InlineData("2147483647", "200", int.MaxValue, 200)]       // the offset boundary: the largest int
    public void The_unified_page_validator_applies_the_defaults_and_accepts_the_boundaries(string? offset, string? limit, int expectedOffset, int expectedLimit)
    {
        Assert.Null(ListParameters.TryParsePage(offset, limit, ListPaging.DefaultLimit, 200, out var o, out var l));
        Assert.Equal((expectedOffset, expectedLimit), (o, l));
    }

    [Theory]
    [InlineData("-1", null, "offset")]
    [InlineData("2147483648", null, "offset")]                 // int overflow
    [InlineData("99999999999999999999", null, "offset")]
    [InlineData("+5", null, "offset")]                         // a sign is not accepted: strict digits only
    [InlineData(null, "+5", "limit")]
    [InlineData("1.0", null, "offset")]
    [InlineData("1,000", null, "offset")]
    [InlineData("0x10", null, "offset")]
    [InlineData("١٢", null, "offset")]                         // Arabic-Indic digits are not accepted (invariant ASCII only)
    [InlineData("１２", null, "offset")]                        // full-width digits neither
    [InlineData("1 2", null, "offset")]                        // inner whitespace
    [InlineData(null, "0", "limit")]
    [InlineData(null, "-5", "limit")]
    [InlineData(null, "201", "limit")]                         // over the endpoint maximum is refused, never clamped
    [InlineData(null, "2147483648", "limit")]
    [InlineData(null, "abc", "limit")]
    [InlineData(null, "١٠", "limit")]
    [InlineData("bad", "bad", "offset")]                       // the first bad parameter is named
    public void The_unified_page_validator_refuses_bad_values_naming_the_field(string? offset, string? limit, string field)
        => Assert.Equal(field, ListParameters.TryParsePage(offset, limit, ListPaging.DefaultLimit, 200, out _, out _));

    [Fact]
    public void The_named_endpoint_maxima_are_explicit_and_the_default_search_form_refuses_an_over_max_limit()
    {
        Assert.Equal((50, 500, 200, 500, 5000, 200), (ListPaging.DefaultLimit, ListPaging.MaxLimit, ListPaging.StockReportMaxLimit, ListPaging.StockLedgerMaxLimit, ListPaging.GeneralLedgerMaxLimit, ListPaging.AuditMaxLimit));
        Assert.Null(ListParameters.TryParse(null, null, "500", out _));
        Assert.Equal("limit", ListParameters.TryParse(null, null, "501", out _));
        Assert.Null(ListParameters.TryParse(null, null, "5000", out _, ListPaging.GeneralLedgerMaxLimit));
        Assert.Equal("limit", ListParameters.TryParse(null, null, "5001", out _, ListPaging.GeneralLedgerMaxLimit));
    }

    [Fact]
    public void The_invalid_refusal_is_the_standard_400_invalid_request_naming_the_field()
    {
        var result = ListParameters.Invalid("limit");
        var status = result.GetType().GetProperty("StatusCode")?.GetValue(result);
        Assert.Equal(400, status);
    }

    [Fact]
    public void The_paged_contract_serializes_items_total_offset_and_limit()
    {
        var json = JsonSerializer.Serialize(new Paged<int>([1, 2], 9, 2, 2), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal("{\"items\":[1,2],\"total\":9,\"offset\":2,\"limit\":2}", json);
    }

    [Fact]
    public void An_over_long_search_names_search_and_the_first_bad_parameter_wins()
    {
        Assert.Equal("search", ListParameters.TryParse(new string('x', 101), null, null, out _));
        Assert.Equal("search", ListParameters.TryParse(new string('x', 101), "bad", "bad", out _));
        Assert.Equal("offset", ListParameters.TryParse("ok", "bad", "bad", out _));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("1", (short)1)]
    [InlineData("2", (short)2)]
    public void The_kind_is_absent_customer_or_supplier(string? raw, short? expected)
    {
        Assert.Null(ListParameters.TryParseKind(raw, out var kind));
        Assert.Equal(expected, kind);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("x")]
    [InlineData("1.0")]
    [InlineData("99999")]
    public void Any_other_kind_is_refused_by_name(string raw) => Assert.Equal("kind", ListParameters.TryParseKind(raw, out _));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("customer", (short)1)]
    [InlineData("Customer", (short)1)]
    [InlineData(" SUPPLIER ", (short)2)]
    public void The_without_role_filter_is_absent_customer_or_supplier_in_any_case(string? raw, short? expected)
    {
        Assert.Null(ListParameters.TryParseWithoutRole(raw, out var kind));
        Assert.Equal(expected, kind);
    }

    [Theory]
    [InlineData("both")]
    [InlineData("1")]
    [InlineData("customers")]
    [InlineData("cust omer")]
    [InlineData("x'; DROP TABLE t; --")]
    public void Any_other_without_role_value_is_refused_by_name(string raw)
    {
        Assert.Equal("withoutRole", ListParameters.TryParseWithoutRole(raw, out var kind));
        Assert.Null(kind);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("true", true)]
    [InlineData("False", false)]
    [InlineData(" TRUE ", true)]
    public void The_active_filter_is_absent_true_or_false(string? raw, bool? expected)
    {
        Assert.Null(ListParameters.TryParseActive(raw, out var active));
        Assert.Equal(expected, active);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("0")]
    [InlineData("truee")]
    public void Any_other_active_value_is_refused_by_name(string raw) => Assert.Equal("active", ListParameters.TryParseActive(raw, out _));

    [Fact]
    public void The_ids_must_be_guids_at_most_one_hundred_and_an_empty_array_means_no_ids()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Null(ListParameters.TryParseIds(null, out var none)); Assert.Null(none);
        Assert.Null(ListParameters.TryParseIds([], out var empty)); Assert.Null(empty);      // the framework's binding of an absent repeated parameter
        Assert.Null(ListParameters.TryParseIds([a.ToString(), b.ToString("N")], out var two));
        Assert.Equal([a, b], two);
        Assert.Equal("ids", ListParameters.TryParseIds([a.ToString(), "not-a-guid"], out _));
        Assert.Equal("ids", ListParameters.TryParseIds([""], out _));
        Assert.Null(ListParameters.TryParseIds([.. Enumerable.Range(0, 100).Select(_ => Guid.NewGuid().ToString())], out var hundred)); Assert.Equal(100, hundred!.Length);
        Assert.Equal("ids", ListParameters.TryParseIds([.. Enumerable.Range(0, 101).Select(_ => Guid.NewGuid().ToString())], out _));
    }

    [Fact]
    public async Task The_refusal_is_a_400_in_the_standard_validation_shape_naming_the_field()
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        var body = new MemoryStream();
        context.Response.Body = body;
        await ListParameters.Invalid("limit").ExecuteAsync(context);
        Assert.Equal(400, context.Response.StatusCode);
        body.Position = 0;
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal("invalid_request", json.GetProperty("error").GetString());
        var field = Assert.Single(json.GetProperty("fields").EnumerateArray());                  // the same shape as every other validation error
        Assert.Equal("limit", field.GetProperty("field").GetString());
        Assert.Equal("invalid_value", field.GetProperty("code").GetString());
        Assert.False(json.TryGetProperty("field", out _));
    }
}
