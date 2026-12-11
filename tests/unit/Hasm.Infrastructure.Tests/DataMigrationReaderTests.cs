using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M1: canonical CSV/XLSX template reader (pure; synthetic data only).</summary>
public sealed class DataMigrationReaderTests
{
    private static readonly ImportOptions Limits = new();
    private const string TbHeader = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base";

    private static byte[] Utf8(string s, bool bom = false) => [.. (bom ? Encoding.UTF8.GetPreamble() : []), .. Encoding.UTF8.GetBytes(s)];
    private static MigrationFileResult<TrialBalanceLine> Tb(string csv) => CanonicalMigrationReader.ReadTrialBalance("tb.csv", Utf8(csv), Limits);
    private static string[] Codes<T>(MigrationFileResult<T> r) => [.. r.Issues.Select(i => i.Code)];

    [Fact]
    public void Csv_trial_balance_is_read_exactly()
    {
        var r = Tb(TbHeader + "\nTB-1,1100,,SYP,debit,1500.25,1500.25\nTB-2,2100,B1,USD,credit,10.5,1050000\n");
        Assert.True(r.IsOk, string.Join(",", Codes(r)));
        Assert.Equal(2, r.Lines.Count);
        Assert.Equal(new TrialBalanceLine(2, "TB-1", "1100", null, "SYP", BalanceSide.Debit, 1500.25m, 1500.25m), r.Lines[0]);
        Assert.Equal(new TrialBalanceLine(3, "TB-2", "2100", "B1", "USD", BalanceSide.Credit, 10.5m, 1050000m), r.Lines[1]);
        Assert.Equal("opening_trial_balance", r.Template!.Code);
    }

    [Fact]
    public void Hash_is_over_the_exact_bytes_including_the_bom_and_is_returned_on_refusal()
    {
        var text = TbHeader + "\nTB-1,1100,,SYP,debit,1,1\n";
        var plain = CanonicalMigrationReader.ReadTrialBalance("tb.csv", Utf8(text), Limits);
        var bom = CanonicalMigrationReader.ReadTrialBalance("tb.csv", Utf8(text, bom: true), Limits);
        Assert.True(plain.IsOk); Assert.True(bom.IsOk);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Utf8(text))).ToLowerInvariant(), plain.FileSha256);
        Assert.NotEqual(plain.FileSha256, bom.FileSha256);
        Assert.Equal(plain.Lines, bom.Lines);
        var bad = Tb(TbHeader + "\nTB-1,1100,,SYP,debit,x,1\n");
        Assert.False(bad.IsOk);
        Assert.Empty(bad.Lines);
        Assert.Equal(64, bad.FileSha256!.Length);
    }

    [Fact]
    public void Leading_zeros_and_original_references_round_trip_as_text()
    {
        var r = Tb(TbHeader + "\n00-7/أ,0011,007,SYP,debit,1,1\nX,0011,008,SYP,credit,1,1\n");
        Assert.True(r.IsOk);
        Assert.Equal("00-7/أ", r.Lines[0].SourceRef);
        Assert.Equal("0011", r.Lines[0].AccountCode);
        Assert.Equal("007", r.Lines[0].BranchCode);
    }

    [Theory]
    [InlineData("1,234.5", "amount_invalid")]
    [InlineData("1234,5", "amount_invalid")]
    [InlineData("-5", "amount_invalid")]
    [InlineData("+5", "amount_invalid")]
    [InlineData("1e3", "amount_invalid")]
    [InlineData("$5", "amount_invalid")]
    [InlineData(".5", "amount_invalid")]
    [InlineData("5.", "amount_invalid")]
    [InlineData("1.2.3", "amount_invalid")]
    [InlineData("٥", "amount_invalid")]
    [InlineData("0", "amount_not_positive")]
    [InlineData("0.000", "amount_not_positive")]
    [InlineData("1.1234567", "amount_scale_exceeded")]
    [InlineData("1234567890123456789", "amount_invalid")]
    [InlineData(" 5", "whitespace_ambiguous")]
    public void Ambiguous_or_unsupported_amounts_refuse_the_file(string amount, string code)
    {
        var r = Tb(TbHeader + $"\nTB-1,1100,,SYP,debit,\"{amount}\",1\n");
        Assert.False(r.IsOk);
        Assert.Contains(code, Codes(r));
        Assert.Empty(r.Lines);
    }

    [Theory]
    [InlineData("1.123456000")]
    [InlineData("000123.5")]
    [InlineData("123456789012345678.123456")]
    public void Plain_decimals_within_bounds_are_accepted_without_rounding(string amount)
    {
        var r = Tb(TbHeader + $"\nTB-1,1100,,SYP,debit,{amount},1\n");
        Assert.True(r.IsOk, string.Join(",", Codes(r)));
        Assert.Equal(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), r.Lines[0].AmountFc);
    }

    [Theory]
    [InlineData("2026/01/01", "date_invalid")]
    [InlineData("01-01-2026", "date_invalid")]
    [InlineData("2026-02-30", "date_invalid")]
    [InlineData("2026-01-01T00:00:00", "date_invalid")]
    public void Dates_must_be_iso(string date, string code)
    {
        var csv = "source_ref,party_code,control_account_code,document_date,currency,amount_fc,amount_base\n" + $"R-1,C1,1200,{date},SYP,1,1\n";
        var r = CanonicalMigrationReader.ReadReceivables("ar.csv", Utf8(csv), Limits);
        Assert.Contains(code, Codes(r));
    }

    [Theory]
    [InlineData("syp", "currency_invalid")]
    [InlineData("SY", "currency_invalid")]
    [InlineData("SYPP", "currency_invalid")]
    public void Currency_must_be_iso_upper_case(string cur, string code) =>
        Assert.Contains(code, Codes(Tb(TbHeader + $"\nTB-1,1100,,{cur},debit,1,1\n")));

    [Theory]
    [InlineData("Debit")]
    [InlineData("dr")]
    [InlineData("D")]
    public void Side_must_be_debit_or_credit(string side) =>
        Assert.Contains("side_invalid", Codes(Tb(TbHeader + $"\nTB-1,1100,,SYP,{side},1,1\n")));

    [Fact]
    public void Header_must_match_the_template_exactly()
    {
        Assert.Contains("unknown_column", Codes(Tb(TbHeader + ",tax_code\nTB-1,1100,,SYP,debit,1,1,V\n")));
        Assert.Contains("unknown_column", Codes(Tb(TbHeader.Replace("account_code", "Account_Code") + "\nTB-1,1100,,SYP,debit,1,1\n")));
        Assert.Contains("duplicate_column", Codes(Tb(TbHeader + ",currency\nTB-1,1100,,SYP,debit,1,1,SYP\n")));
        Assert.Contains("missing_column", Codes(Tb("source_ref,account_code,currency,side,amount_fc\nTB-1,1100,SYP,debit,1\n")));
        // semicolon-delimited files are not detected: the header becomes one unknown column
        Assert.Contains("unknown_column", Codes(Tb(TbHeader.Replace(',', ';') + "\nTB-1;1100;;SYP;debit;1;1\n")));
        // optional column may be omitted
        Assert.True(Tb("source_ref,account_code,currency,side,amount_fc,amount_base\nTB-1,1100,SYP,debit,1,1\n").IsOk);
    }

    [Fact]
    public void Structural_refusals()
    {
        Assert.Contains("empty_file", Codes(Tb(TbHeader + "\n")));
        Assert.Contains("extra_cell", Codes(Tb(TbHeader + "\nTB-1,1100,,SYP,debit,1,1,extra\n")));
        Assert.Contains("value_required", Codes(Tb(TbHeader + "\nTB-1,,,SYP,debit,1,1\n")));
        var dup = Tb(TbHeader + "\nTB-1,1100,,SYP,debit,1,1\nTB-1,1200,,SYP,credit,1,1\n");
        Assert.Contains("duplicate_source_ref", Codes(dup));
        Assert.Equal(3, dup.Issues.Single().RowNo);
        Assert.Contains("text_too_long", Codes(Tb(TbHeader + $"\nTB-1,{new string('9', 101)},,SYP,debit,1,1\n")));
        Assert.Contains("text_invalid_character", Codes(Tb(TbHeader + "\nTB-1,\"11\t00\",,SYP,debit,1,1\n")));
        Assert.Contains("whitespace_ambiguous", Codes(Tb(TbHeader + "\nTB-1 ,1100,,SYP,debit,1,1\n")));
        Assert.Contains("text_invalid_character", Codes(Tb(TbHeader + "\nTB-\u202E1,1100,,SYP,debit,1,1\n")));
        Assert.Contains("text_invalid_character", Codes(Tb(TbHeader + "\nTB-1,11\u200F00,,SYP,debit,1,1\n")));
    }

    [Fact]
    public void One_bad_row_refuses_the_whole_file_and_reports_every_issue()
    {
        var r = Tb(TbHeader + "\nTB-1,1100,,SYP,debit,1,1\nTB-2,1200,,SYP,debet,1,1\nTB-3,1300,,SYP,credit,0,1\n");
        Assert.False(r.IsOk);
        Assert.Empty(r.Lines);
        Assert.Equal(["side_invalid", "amount_not_positive"], Codes(r));
        Assert.Equal([3, 4], r.Issues.Select(i => i.RowNo));
    }

    [Fact]
    public void Csv_must_be_strict_utf8()
    {
        byte[] latin = [.. Encoding.ASCII.GetBytes(TbHeader + "\nTB-"), 0xE9, .. Encoding.ASCII.GetBytes(",1100,,SYP,debit,1,1\n")];
        var r = CanonicalMigrationReader.ReadTrialBalance("tb.csv", latin, Limits);
        Assert.Equal(["file.invalid_encoding"], Codes(r));
        Assert.Equal(CanonicalMigrationReader.Sha256Hex(latin), r.FileSha256);
    }

    [Theory]
    [InlineData("tb.txt")]
    [InlineData("tb.xls")]
    [InlineData("tb.xlsm")]
    public void Only_csv_and_xlsx_are_accepted(string name) =>
        Assert.Equal(["file.unsupported_format"], Codes(CanonicalMigrationReader.ReadTrialBalance(name, Utf8(TbHeader + "\nTB-1,1100,,SYP,debit,1,1\n"), Limits)));

    [Fact]
    public void Unknown_template_version_is_refused() =>
        Assert.Equal(["template_version_unsupported"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.csv", Utf8(TbHeader + "\nTB-1,1100,,SYP,debit,1,1\n"), Limits, version: 2)));

    [Fact]
    public void Receivables_payables_and_stock_are_read()
    {
        const string oi = "source_ref,party_code,control_account_code,branch_code,document_date,due_date,document_ref,currency,amount_fc,amount_base\n";
        var ar = CanonicalMigrationReader.ReadReceivables("ar.csv", Utf8(oi + "INV-001,C-01,1200,,2026-11-30,2027-01-31,S-77,USD,100,10000\n"), Limits);
        Assert.True(ar.IsOk, string.Join(",", Codes(ar)));
        Assert.Equal(new OpenItemLine(2, "INV-001", "C-01", "1200", null, new DateOnly(2026, 11, 30), new DateOnly(2027, 1, 31), "S-77", "USD", 100m, 10000m), ar.Lines[0]);
        var ap = CanonicalMigrationReader.ReadPayables("ap.csv", Utf8(oi + "BILL-9,V-01,2100,,2026-12-01,,,SYP,500,500\n"), Limits);
        Assert.True(ap.IsOk);
        Assert.Null(ap.Lines[0].DueDate);
        Assert.Equal("opening_payables", ap.Template!.Code);
        const string st = "source_ref,item_code,warehouse_code,unit_code,inventory_account_code,layer_date,quantity,value_base\n";
        var stock = CanonicalMigrationReader.ReadStock("st.csv", Utf8(st + "L-1,IT-1,W1,PCS,1300,2026-10-01,2.5000000001,100\n"), Limits);
        Assert.True(stock.IsOk, string.Join(",", Codes(stock)));
        Assert.Equal(2.5000000001m, stock.Lines[0].Quantity);
        Assert.Contains("quantity_scale_exceeded", Codes(CanonicalMigrationReader.ReadStock("st.csv", Utf8(st + "L-1,IT-1,W1,PCS,1300,2026-10-01,1.00000000001,100\n"), Limits)));
        Assert.Contains("quantity_not_positive", Codes(CanonicalMigrationReader.ReadStock("st.csv", Utf8(st + "L-1,IT-1,W1,PCS,1300,2026-10-01,0,100\n"), Limits)));
        // lots and serials are not part of v1
        Assert.Contains("unknown_column", Codes(CanonicalMigrationReader.ReadStock("st.csv", Utf8(st.TrimEnd('\n') + ",lot_no\nL-1,IT-1,W1,PCS,1300,2026-10-01,1,100,LOT1\n"), Limits)));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ XLSX

    private static object?[] TbHeaderCells => ["source_ref", "account_code", "branch_code", "currency", "side", "amount_fc", "amount_base"];

    [Fact]
    public void Xlsx_gives_the_same_lines_as_csv()
    {
        var xlsx = XlsxBuilder.Simple(TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", "1500.25", "1500.25"], ["TB-2", "2100", "B1", "USD", "credit", "10.5", "1050000"]);
        var x = CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", xlsx, Limits);
        var c = Tb(TbHeader + "\nTB-1,1100,,SYP,debit,1500.25,1500.25\nTB-2,2100,B1,USD,credit,10.5,1050000\n");
        Assert.True(x.IsOk, string.Join(",", Codes(x)));
        Assert.Equal(c.Lines, x.Lines);
        Assert.Equal(CanonicalMigrationReader.Sha256Hex(xlsx), x.FileSha256);
    }

    // Review M-1 probes: as NUMERIC cells these values pass through a binary double and come out changed (100000000000000, 10000000000000000, 1), so every numeric cell is refused.
    [Theory]
    [InlineData("100000000000000.001")]
    [InlineData("1000000000000000.01")]
    [InlineData("10000000000000001")]
    [InlineData("1.0000000000000001")]
    [InlineData("12345678901234567")]
    [InlineData("1500.25")]
    [InlineData("1")]
    public void Xlsx_numeric_cells_are_refused_in_amount_columns(string stored)
    {
        var xlsx = XlsxBuilder.Simple(TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture), "1"]);
        var r = CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", xlsx, Limits);
        Assert.False(r.IsOk);
        var issue = Assert.Single(r.Issues);
        Assert.Equal(("xlsx_cell_not_text", 2, "amount_fc", "Number"), (issue.Code, issue.RowNo, issue.Column, issue.Detail));
    }

    [Theory]
    [InlineData("100000000000000.001", null)]
    [InlineData("1000000000000000.01", null)]
    [InlineData("10000000000000001", null)]
    [InlineData("1.0000000000000001", "amount_scale_exceeded")]
    public void Xlsx_text_cells_carry_the_probe_values_exactly(string text, string? refusal)
    {
        var r = CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", XlsxBuilder.Simple(TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", text, "1"]), Limits);
        if (refusal is null)
        {
            Assert.True(r.IsOk, string.Join(",", Codes(r)));
            Assert.Equal(decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture), r.Lines[0].AmountFc);
            Assert.Equal(text, r.Lines[0].AmountFc.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else Assert.Equal([refusal], Codes(r));
    }

    [Fact]
    public void Xlsx_numeric_or_boolean_cells_are_refused_in_code_columns()
    {
        // a numeric account code 11 would silently lose the leading zeros of 0011
        Assert.Equal(["xlsx_cell_not_text"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", XlsxBuilder.Simple(TbHeaderCells, ["TB-1", 11, null, "SYP", "debit", "1", "1"]), Limits)));
        Assert.Equal(["xlsx_cell_not_text"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", XlsxBuilder.Simple(TbHeaderCells, [true, "1100", null, "SYP", "debit", "1", "1"]), Limits)));
        // a date cell is accepted only in a date column
        Assert.Equal(["xlsx_cell_not_text"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", XlsxBuilder.Simple(TbHeaderCells, [new DateTime(2026, 1, 1), "1100", null, "SYP", "debit", "1", "1"]), Limits)));
    }

    [Theory]
    [InlineData("TB\u200B1")]   // zero width space
    [InlineData("TB\u200C1")]   // zero width non-joiner
    [InlineData("TB\u200D1")]   // zero width joiner
    [InlineData("TB\u20601")]   // word joiner
    [InlineData("TB\u20631")]   // invisible separator
    [InlineData("TB\uFEFF1")]   // zero width no-break space (BOM) inside a value
    [InlineData("TB\u00AD1")]   // soft hyphen
    [InlineData("TB\u00A01")]   // no-break space
    [InlineData("TB\u20071")]   // figure space
    [InlineData("TB\u30001")]   // ideographic space
    [InlineData("TB\u20281")]   // line separator
    [InlineData("TB\u20291")]   // paragraph separator
    [InlineData("TB\u202E1")]   // right-to-left override
    [InlineData("TB\u061C1")]   // Arabic letter mark
    [InlineData("TB\uE0001")]   // private use
    [InlineData("TB\U000E00411")] // tag character (supplementary plane, format)
    [InlineData("TB\uFE0F1")]   // variation selector 16 (Mn, default ignorable)
    [InlineData("TB\uFE001")]   // variation selector 1
    [InlineData("TB\u034F1")]   // combining grapheme joiner
    [InlineData("TB\u180B1")]   // Mongolian free variation selector
    [InlineData("TB\u115F1")]   // Hangul choseong filler
    [InlineData("TB\u11601")]   // Hangul jungseong filler
    [InlineData("TB\u31641")]   // Hangul filler
    [InlineData("TB\uFFA01")]   // halfwidth Hangul filler
    [InlineData("TB\u17B41")]   // Khmer inherent vowel
    [InlineData("TB\u28001")]   // Braille blank
    [InlineData("TB\U000E01001")] // variation selector 17 (supplement)
    public void Invisible_or_lookalike_characters_are_refused_in_values(string sourceRef)
    {
        var r = Tb(TbHeader + $"\nTB1,1100,,SYP,debit,1,1\n{sourceRef},1200,,SYP,credit,1,1\n");
        Assert.Equal(["text_invalid_character"], Codes(r));
        Assert.Equal(3, r.Issues[0].RowNo);
    }

    [Fact]
    public void Xlsx_cells_without_a_source_type_are_refused_not_assumed_text()
    {
        // review L-9: the guard must not depend on the reader always filling Kinds
        Assert.Equal(CellSourceKind.Other, CanonicalMigrationReader.XlsxCellKindOrRefusal(null, 0));
        Assert.Equal(CellSourceKind.Other, CanonicalMigrationReader.XlsxCellKindOrRefusal([CellSourceKind.Text], 3));
        Assert.Equal(CellSourceKind.Other, CanonicalMigrationReader.XlsxCellKindOrRefusal([CellSourceKind.Text], -1));
        Assert.Equal(CellSourceKind.Text, CanonicalMigrationReader.XlsxCellKindOrRefusal([CellSourceKind.Text], 0));
    }

    [Fact]
    public void Ordinary_arabic_text_with_ascii_spaces_is_accepted()
    {
        var r = Tb(TbHeader + "\nفاتورة رقم 12,1100,,SYP,debit,1,1\n");
        Assert.True(r.IsOk, string.Join(",", Codes(r)));
        Assert.Equal("فاتورة رقم 12", r.Lines[0].SourceRef);
    }

    [Fact]
    public void Header_names_must_match_exactly_without_trimming()
    {
        Assert.Equal(["whitespace_ambiguous"], Codes(Tb(" " + TbHeader + "\nTB-1,1100,,SYP,debit,1,1\n")));
        Assert.Equal(["whitespace_ambiguous"], Codes(Tb(TbHeader + " \nTB-1,1100,,SYP,debit,1,1\n")));
        var xlsx = XlsxBuilder.Simple(["source_ref ", "account_code", "branch_code", "currency", "side", "amount_fc", "amount_base"], ["TB-1", "1100", null, "SYP", "debit", "1", "1"]);
        Assert.Equal(["whitespace_ambiguous"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", xlsx, Limits)));
    }

    [Fact]
    public void Xlsx_with_several_or_hidden_worksheets_is_refused()
    {
        var two = new XlsxBuilder().Sheet("a", [TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", "1", "1"]]).Sheet("b", [["x"]]).Build();
        Assert.Equal(["xlsx_multiple_worksheets"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", two, Limits)));
        var hidden = new XlsxBuilder().Sheet("a", [TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", "1", "1"]]).Sheet("h", [["x"]], state: "hidden").Build();
        Assert.Equal(["xlsx_hidden_worksheet"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", hidden, Limits)));
    }

    [Fact]
    public void Xlsx_formula_cells_are_refused_by_the_bounded_reader()
    {
        var xlsx = XlsxBuilder.Simple(TbHeaderCells, ["TB-1", "1100", null, "SYP", "debit", new XlsxBuilder.Cell("F2", 2.0, Formula: "1+1"), "2"]);
        Assert.Equal(["file.formula_not_allowed"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", xlsx, Limits)));
    }

    [Fact]
    public void Xlsx_date_cells_are_read_as_iso_dates()
    {
        object?[] header = ["source_ref", "party_code", "control_account_code", "document_date", "currency", "amount_fc", "amount_base"];
        var xlsx = XlsxBuilder.Simple(header, ["R-1", "C1", "1200", new DateTime(2026, 12, 15), "SYP", "5", "5"]);
        var r = CanonicalMigrationReader.ReadReceivables("ar.xlsx", xlsx, Limits);
        Assert.True(r.IsOk, string.Join(",", Codes(r)));
        Assert.Equal(new DateOnly(2026, 12, 15), r.Lines[0].DocumentDate);
    }

    [Fact]
    public void Renamed_csv_as_xlsx_is_refused() =>
        Assert.Equal(["file.unsupported_format"], Codes(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", Utf8(TbHeader + "\nTB-1,1100,,SYP,debit,1,1\n"), Limits)));
}
