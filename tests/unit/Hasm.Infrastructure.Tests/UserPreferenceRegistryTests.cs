using System.Text.Json;
using Hasm.Infrastructure.Preferences;

namespace Hasm.Infrastructure.Tests;

/// <summary>The key registry and the closed mini-schema of the per-user preferences (P1 backend, D-297): pure, no database.</summary>
public class UserPreferenceRegistryTests
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;
    private static bool Valid(string key, string json) => UserPreferenceRegistry.TryGet(key, out var d) && d.Schema.IsValid(J(json));

    [Fact]
    public void The_registry_lists_exactly_the_approved_keys_with_their_scope_rules()
    {
        Assert.Equal(["columns", "favorites", "filters", "focusMode", "language", "learningFieldHelp", "learningFirstVisit", "learningGuided", "learningMode", "notificationsMute", "notificationsSeen", "pageSize", "statusBar", "tours", "widgets"], UserPreferenceRegistry.All.Select(d => d.Key).Order(StringComparer.Ordinal));
        foreach (var d in UserPreferenceRegistry.All)
        {
            Assert.Matches("^[a-z][A-Za-z0-9]{0,63}$", d.Key);                       // the table's CHECK
            Assert.InRange(d.MaxBytes, 1, 16384);                                    // never above the table's CHECK
            Assert.False(d.RequiresCompany && !d.AllowsCompany);
            Assert.False(d.RequiresScreen && !d.AllowsScreen);
        }
        Assert.False(UserPreferenceRegistry.TryGet("nope", out _));
        Assert.False(UserPreferenceRegistry.TryGet(null, out _));
        Assert.False(UserPreferenceRegistry.TryGet("Language", out _));
    }

    [Fact]
    public void Scope_rules_are_enforced_per_key()
    {
        var company = Guid.NewGuid();
        UserPreferenceRegistry.TryGet("language", out var language);
        UserPreferenceRegistry.TryGet("columns", out var columns);
        UserPreferenceRegistry.TryGet("favorites", out var favorites);
        Assert.True(UserPreferenceRegistry.ScopeFits(language, null, ""));
        Assert.False(UserPreferenceRegistry.ScopeFits(language, company, ""));
        Assert.False(UserPreferenceRegistry.ScopeFits(language, null, "items.list"));
        Assert.False(UserPreferenceRegistry.ScopeFits(columns, null, ""));
        Assert.True(UserPreferenceRegistry.ScopeFits(columns, null, "items.list"));
        Assert.True(UserPreferenceRegistry.ScopeFits(columns, company, "items.list"));
        Assert.False(UserPreferenceRegistry.ScopeFits(columns, Guid.Empty, "items.list"));
        Assert.False(UserPreferenceRegistry.ScopeFits(columns, null, "Items List"));
        Assert.False(UserPreferenceRegistry.ScopeFits(columns, null, new string('a', 65)));
        Assert.True(UserPreferenceRegistry.ScopeFits(favorites, null, ""));
        Assert.True(UserPreferenceRegistry.ScopeFits(favorites, company, ""));
        Assert.False(UserPreferenceRegistry.ScopeFits(favorites, company, "items.list"));
    }

    [Theory]
    [InlineData("learningMode")] [InlineData("learningGuided")] [InlineData("learningFieldHelp")] [InlineData("learningFirstVisit")]
    public void The_learning_choices_are_global_independent_booleans_with_no_company_or_screen_scope(string key)
    {
        Assert.True(UserPreferenceRegistry.TryGet(key, out var d));
        var company = Guid.NewGuid();
        Assert.True(UserPreferenceRegistry.ScopeFits(d, null, ""));
        Assert.False(UserPreferenceRegistry.ScopeFits(d, company, ""));
        Assert.False(UserPreferenceRegistry.ScopeFits(d, null, "journal.list"));
        Assert.Equal(16, d.MaxBytes);
        Assert.IsType<PBool>(d.Schema);
    }

    [Theory]
    [InlineData("language", "\"ar\"", true)]
    [InlineData("language", "\"en\"", true)]
    [InlineData("language", "\"AR\"", false)]
    [InlineData("language", "{}", false)]
    [InlineData("focusMode", "false", true)]
    [InlineData("focusMode", "0", false)]
    [InlineData("statusBar", """{"visible":true}""", true)]
    [InlineData("statusBar", """{"visible":"yes"}""", false)]
    [InlineData("columns", "{}", true)]
    [InlineData("columns", """{"visible":["code","name"],"order":["name","code"],"widths":{"code":120,"name":300}}""", true)]
    [InlineData("columns", """{"visible":["code","code"]}""", false)]
    [InlineData("columns", """{"widths":{"code":23}}""", false)]
    [InlineData("columns", """{"widths":{"code":2001}}""", false)]
    [InlineData("columns", """{"widths":{"code":"wide"}}""", false)]
    [InlineData("columns", """{"visible":"code"}""", false)]
    [InlineData("filters", """{"values":{"state":"active","n":3,"b":false,"z":null},"sortBy":"code","sortDir":"asc"}""", true)]
    [InlineData("filters", """{"values":{"a":[1]}}""", false)]
    [InlineData("filters", """{"sortDir":"up"}""", false)]
    [InlineData("favorites", """{"items":[{"kind":"item","id":"42"},{"kind":"report","id":"trial-balance"}]}""", true)]
    [InlineData("favorites", """{"items":[{"kind":"item"}]}""", false)]
    [InlineData("favorites", """{"items":[{"kind":"item","id":"1","note":"secret"}]}""", false)]
    [InlineData("favorites", """{}""", false)]
    [InlineData("pageSize", "\"25\"", true)]
    [InlineData("pageSize", "\"50\"", true)]
    [InlineData("pageSize", "\"100\"", true)]
    [InlineData("pageSize", "\"200\"", true)]
    [InlineData("pageSize", "\"10\"", false)]
    [InlineData("pageSize", "\"500\"", false)]
    [InlineData("pageSize", "50", false)]
    [InlineData("pageSize", "null", false)]
    [InlineData("pageSize", """{"size":50}""", false)]
    [InlineData("learningMode", "true", true)]
    [InlineData("learningMode", "false", true)]
    [InlineData("learningMode", "\"true\"", false)]
    [InlineData("learningMode", "1", false)]
    [InlineData("learningMode", "null", false)]
    [InlineData("learningMode", """{"enabled":true}""", false)]
    [InlineData("learningGuided", "true", true)]
    [InlineData("learningGuided", "false", true)]
    [InlineData("learningGuided", "\"true\"", false)]
    [InlineData("learningGuided", "1", false)]
    [InlineData("learningGuided", "null", false)]
    [InlineData("learningGuided", """{"enabled":true}""", false)]
    [InlineData("learningFieldHelp", "true", true)]
    [InlineData("learningFieldHelp", "false", true)]
    [InlineData("learningFieldHelp", "\"true\"", false)]
    [InlineData("learningFieldHelp", "1", false)]
    [InlineData("learningFieldHelp", "null", false)]
    [InlineData("learningFieldHelp", """{"enabled":true}""", false)]
    [InlineData("learningFirstVisit", "true", true)]
    [InlineData("learningFirstVisit", "false", true)]
    [InlineData("learningFirstVisit", "\"true\"", false)]
    [InlineData("learningFirstVisit", "1", false)]
    [InlineData("learningFirstVisit", "null", false)]
    [InlineData("learningFirstVisit", """{"enabled":true}""", false)]
    [InlineData("tours", """{"dismissed":["journal.create-entry","chart.add-account"]}""", true)]
    [InlineData("tours", """{"dismissed":[]}""", true)]
    [InlineData("tours", """{"dismissed":["a","a"]}""", false)]
    [InlineData("tours", """{"dismissed":["has space"]}""", false)]
    [InlineData("tours", """{"dismissed":["a"],"step":2}""", false)]
    [InlineData("tours", """{"completed":["a"]}""", false)]
    [InlineData("tours", """{}""", false)]
    [InlineData("widgets", """{"items":[{"id":"cash","visible":true,"order":0}]}""", true)]
    [InlineData("widgets", """{"items":[{"id":"cash","visible":true}]}""", false)]
    public void Values_are_validated_against_the_closed_schema_of_their_key(string key, string json, bool valid) => Assert.Equal(valid, Valid(key, json));

    [Fact]
    public void Duplicate_property_names_control_characters_and_oversized_collections_are_refused()
    {
        Assert.False(Valid("statusBar", """{"visible":true,"visible":false}"""));
        Assert.False(Valid("filters", "{\"values\":{\"q\":\"a\\u0000b\"}}"));
        Assert.False(Valid("filters", "{\"values\":{\"q\":\"" + new string('x', 65) + "\"}}"));
        Assert.True(Valid("filters", "{\"values\":{\"q\":\"" + new string('x', 64) + "\"}}"));
        var many = string.Join(",", Enumerable.Range(0, 33).Select(i => $"\"k{i}\":1"));
        Assert.False(Valid("filters", "{\"values\":{" + many + "}}"));
        var cols = string.Join(",", Enumerable.Range(0, 101).Select(i => $"\"c{i}\""));
        Assert.False(Valid("columns", "{\"visible\":[" + cols + "]}"));
        var items = string.Join(",", Enumerable.Range(0, 101).Select(i => $"{{\"kind\":\"item\",\"id\":\"{i}\"}}"));
        Assert.False(Valid("favorites", "{\"items\":[" + items + "]}"));
    }

    [Fact]
    public void The_largest_valid_value_of_every_key_fits_its_byte_limit()
    {
        string Ids(int n, string prefix) => string.Join(",", Enumerable.Range(0, n).Select(i => "\"" + prefix + new string('a', 40) + i + "\""));
        var widths = string.Join(",", Enumerable.Range(0, 100).Select(i => "\"" + new string('w', 40) + i + "\":2000"));
        var filters = string.Join(",", Enumerable.Range(0, 32).Select(i => "\"" + new string('f', 40) + i + "\":\"" + new string('v', 64) + "\""));
        var favorites = string.Join(",", Enumerable.Range(0, 100).Select(_ => "{\"kind\":\"" + new string('k', 32) + "\",\"id\":\"" + new string('i', 64) + "\"}"));
        var widgets = string.Join(",", Enumerable.Range(0, 50).Select(_ => "{\"id\":\"" + new string('w', 64) + "\",\"visible\":true,\"order\":999}"));
        var samples = new Dictionary<string, string>
        {
            ["columns"] = "{\"visible\":[" + Ids(100, "v") + "],\"order\":[" + Ids(100, "o") + "],\"widths\":{" + widths + "}}",
            ["filters"] = "{\"values\":{" + filters + "},\"sortBy\":\"" + new string('s', 64) + "\",\"sortDir\":\"desc\"}",
            ["favorites"] = "{\"items\":[" + favorites + "]}",
            ["widgets"] = "{\"items\":[" + widgets + "]}",
            ["tours"] = "{\"dismissed\":[" + string.Join(",", Enumerable.Range(0, 20).Select(i => "\"" + new string('t', 62) + (i < 10 ? "0" : "") + i + "\"")) + "]}",
        };
        foreach (var (key, json) in samples)
        {
            Assert.True(Valid(key, json), key);
            UserPreferenceRegistry.TryGet(key, out var d);
            var bytes = System.Text.Encoding.UTF8.GetByteCount(System.Text.Json.Nodes.JsonNode.Parse(json)!.ToJsonString());
            Assert.True(bytes <= d.MaxBytes, $"{key}: {bytes} > {d.MaxBytes}");   // the byte limit never refuses a value the schema allows
            Assert.InRange(d.MaxBytes, 1, 16384);
        }
    }

    [Theory]
    [InlineData("1e999999", false)] [InlineData("1e-999999", false)] [InlineData("1E5", false)] [InlineData("5e-324", false)] [InlineData("1.7976931348623157e308", false)]
    [InlineData("-0", true)] [InlineData("0", true)] [InlineData("-0.0", true)] [InlineData("0.000001", true)] [InlineData("0.0000001", false)]
    [InlineData("999999999999999", true)] [InlineData("1000000000000000", false)] [InlineData("-123.456", true)] [InlineData("1.5", true)]
    public void Filter_numbers_are_plain_bounded_decimals(string number, bool valid) => Assert.Equal(valid, Valid("filters", "{\"values\":{\"n\":" + number + "}}"));

    [Theory]
    [InlineData("\\u202e")] [InlineData("\\u200b")] [InlineData("\\u200c")] [InlineData("\\u2066")] [InlineData("\\ufeff")] [InlineData("\\u2028")] [InlineData("\\u2029")] [InlineData("\\u0007")] [InlineData("\\u007f")]
    public void Format_separator_and_control_characters_are_refused_in_filter_text(string escape) => Assert.False(Valid("filters", "{\"values\":{\"q\":\"ab" + escape + "cd\"}}"));

    [Fact]
    public void Arabic_text_and_digits_are_kept_and_unpaired_surrogates_never_validate()
    {
        Assert.True(Valid("filters", "{\"values\":{\"name\":\"\u0645\u062d\u0645\u062f \u0627\u0644\u0639\u0644\u064a \u0661\u0662\u0663 \ud83d\ude00\"}}"));   // Arabic, Arabic-Indic digits, a valid surrogate pair
        foreach (var bad in new[] { "{\"values\":{\"q\":\"\\ud800\"}}", "{\"values\":{\"q\":\"\\udc00\"}}", "{\"values\":{\"\\ud800\":1}}", "{\"sortBy\":\"\\ud800\"}" })
        {
            UserPreferenceRegistry.TryGet("filters", out var d);
            var ok = false;
            try { ok = d.Schema.IsValid(J(bad)); } catch (InvalidOperationException) { }                                  // the service maps this exception to invalid_value
            Assert.False(ok, bad);
        }
    }

    [Theory]
    [InlineData("\\udb40\\udc01")] [InlineData("\\udb40\\udc20")] [InlineData("\\udb40\\udc7f")]      // U+E0001 and the tag characters
    [InlineData("\\udb80\\udc00")] [InlineData("\\udbff\\udffd")]                                    // private use planes
    [InlineData("\\ud83f\\udffe")] [InlineData("\\udbff\\udfff")] [InlineData("\\ufdd0")] [InlineData("\\uffff")]   // noncharacters
    [InlineData("\\ud800\\udc00\\ud800")] [InlineData("\\ue000")] [InlineData("\\u0378")]            // trailing lone surrogate, BMP private use, unassigned
    public void Supplementary_plane_format_private_use_unassigned_and_noncharacter_code_points_are_refused(string escape) =>
        Assert.False(ValidOrThrows("filters", "{\"values\":{\"q\":\"ab" + escape + "cd\"}}"));

    [Fact]
    public void Letters_symbols_and_emoji_outside_the_bmp_are_kept()
    {
        Assert.True(Valid("filters", "{\"values\":{\"q\":\"\ud83d\ude00 \ud835\udc00 \ud800\udf30\"}}"));      // emoji, mathematical letter, Gothic letter
        Assert.True(Valid("filters", "{\"values\":{\"q\":\"\u0645\u062d\u0645\u062f \u0661\u0662\"}}"));
    }

    [Fact]
    public void Unique_arrays_compare_decoded_strings()
    {
        Assert.False(Valid("columns", "{\"visible\":[\"a\",\"\\u0061\"]}"));
        Assert.False(Valid("columns", "{\"visible\":[\"ab\",\"a\\u0062\"]}"));
        Assert.True(Valid("columns", "{\"visible\":[\"a\",\"b\\u0063\"]}"));
    }

    private static bool ValidOrThrows(string key, string json)
    {
        UserPreferenceRegistry.TryGet(key, out var d);
        try { return d.Schema.IsValid(J(json)); } catch (InvalidOperationException) { return false; }
    }
}
