namespace Hasm.Infrastructure.Tests;

public class ReferenceDocParserTests
{
    private const string Header = "| METHOD | Path | Permission | Success | Errors | Notes |\n|---|---|---|---|---|---|\n";

    private static IReadOnlyList<ReferenceDocParser.RouteRow> P(string rows) => ReferenceDocParser.Parse("t.md", Header + rows);

    [Fact]
    public void A_well_formed_row_is_parsed()
    {
        var r = Assert.Single(P("| GET | /api/v1/x | `a.b.view` (company) | 200 | 403 forbidden | no-store |\n"));
        Assert.Equal("GET", r.Method);
        Assert.Equal("/api/v1/x", r.Path);
        Assert.Equal(["a.b.view"], r.Permissions);
        Assert.Equal(3, r.Line);
    }

    [Fact]
    public void Header_and_separator_rows_are_not_route_rows() => Assert.Empty(ReferenceDocParser.Parse("t.md", Header));

    [Fact]
    public void Prose_and_other_tables_are_ignored()
    {
        var text = "intro\n| Status | Meaning |\n|---|---|\n| WIRED | mapped |\n\nmore text | with a pipe\n";
        Assert.Empty(ReferenceDocParser.Parse("t.md", text));
    }

    [Fact]
    public void Backticks_around_method_and_path_are_removed()
    {
        var r = Assert.Single(P("| `POST` | `/api/v1/x/{id:guid}` | - | 201 | - | - |\n"));
        Assert.Equal("POST", r.Method);
        Assert.Equal("/api/v1/x/{id:guid}", r.Path);
        Assert.Empty(r.Permissions);
    }

    [Fact]
    public void Route_constraints_are_removed_by_normalisation() =>
        Assert.Equal("/api/v1/x/{id}/y/{n}", ReferenceDocParser.Normalise("api/v1/x/{id:guid}/y/{n:int}/"));

    [Fact]
    public void Normalisation_ignores_case_and_trailing_slash() =>
        Assert.Equal(ReferenceDocParser.Normalise("/API/v1/X"), ReferenceDocParser.Normalise("/api/v1/x/"));

    [Fact]
    public void An_escaped_pipe_stays_inside_the_cell()
    {
        var r = Assert.Single(P("| GET | /api/v1/x | - | 200 `a\\|b` | - | - |\n"));
        Assert.Equal("200 `a|b`", r.Success);
    }

    [Fact]
    public void Arabic_text_in_cells_is_preserved()
    {
        var r = Assert.Single(P("| GET | /api/v1/x | `a.b.view` | 200 | - | ملاحظة عربية |\n"));
        Assert.Equal("ملاحظة عربية", r.Notes);
    }

    [Fact]
    public void Empty_cells_are_accepted_as_empty_strings()
    {
        var r = Assert.Single(P("| GET | /api/v1/x |  |  |  |  |\n"));
        Assert.Equal("", r.Errors);
    }

    [Fact]
    public void A_lower_case_method_is_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| get | /api/v1/x | - | 200 | - | - |\n"));

    [Fact]
    public void Too_few_cells_are_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| GET | /api/v1/x | - | 200 |\n"));

    [Fact]
    public void Too_many_cells_are_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| GET | /api/v1/x | - | 200 | - | - | extra |\n"));

    [Fact]
    public void A_path_without_a_leading_slash_is_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| GET | api/v1/x | - | 200 | - | - |\n"));

    [Fact]
    public void A_path_with_whitespace_is_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| GET | /api/v1/x y | - | 200 | - | - |\n"));

    [Fact]
    public void A_row_without_a_closing_pipe_is_rejected() =>
        Assert.Throws<ReferenceDocFormatException>(() => P("| GET | /api/v1/x | - | 200 | - | -\n"));

    [Fact]
    public void The_error_message_names_file_and_line()
    {
        var e = Assert.Throws<ReferenceDocFormatException>(() => ReferenceDocParser.Parse("ledger/a.md", Header + "| GET | x | - | - | - | - |\n"));
        Assert.StartsWith("ledger/a.md:3:", e.Message);
    }

    [Fact]
    public void Duplicate_routes_are_reported_across_rows_and_constraint_spelling()
    {
        var rows = P("| GET | /api/v1/x/{id:guid} | - | 200 | - | - |\n| GET | /api/v1/x/{id} | - | 200 | - | - |\n| POST | /api/v1/x/{id} | - | 200 | - | - |\n");
        var d = Assert.Single(ReferenceDocParser.Duplicates(rows));
        Assert.StartsWith("GET /api/v1/x/{id}", d);
    }

    [Fact]
    public void Several_permission_codes_are_collected_once()
    {
        var r = Assert.Single(P("| GET | /api/v1/x | `a.b.view` and `a.b.view`, `c.d.update` (branch) | 200 | - | - |\n"));
        Assert.Equal(["a.b.view", "c.d.update"], r.Permissions);
    }

    [Fact]
    public void Windows_line_endings_are_accepted()
    {
        var rows = ReferenceDocParser.Parse("t.md", (Header + "| GET | /api/v1/x | - | 200 | - | - |\n").Replace("\n", "\r\n"));
        Assert.Single(rows);
    }
}
