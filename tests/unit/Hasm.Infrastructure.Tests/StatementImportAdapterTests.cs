using System.Text;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.Imports;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class StatementImportAdapterTests
{
    private static readonly StatementImportLimits L = new();
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    private const string Mt = ":20:STMT1\r\n:25:SY123456\r\n:28C:1/1\r\n:60F:C260301USD1000,00\r\n" +
        ":61:2603020302C250,50NTRFINV-7//BANK1\r\n:86:Payment from customer\r\nline two\r\n" +
        ":61:260303D100,25NCHKNONREF\r\n:86:Fee\r\n:62F:C260303USD1150,25\r\n-\r\n";

    [Fact]
    public void Mt940_ParsesExactAmountsSignsAndDedupeKeys()
    {
        var s = Assert.Single(Mt940Parser.Parse(B(Mt), L));
        Assert.Equal("USD", s.Currency); Assert.Equal(1000m, s.OpeningBalance); Assert.Equal(1150.25m, s.ClosingBalance);
        Assert.Equal([250.50m, -100.25m], s.Lines.Select(l => l.Amount));
        Assert.Equal("INV-7", s.Lines[0].Reference); Assert.Equal("Payment from customer line two", s.Lines[0].Description);
        Assert.Equal(new DateOnly(2026, 3, 2), s.Lines[0].Date);
        var again = Mt940Parser.Parse(B(Mt), L)[0];
        Assert.Equal(s.Lines.Select(l => l.DedupeKey), again.Lines.Select(l => l.DedupeKey));
        Assert.Equal(2, s.Lines.Select(l => l.DedupeKey).Distinct().Count());
    }

    [Fact]
    public void Mt940_IdenticalLinesInOneFileStayDistinct()
    {
        var t = ":20:A\n:25:X\n:60F:C260301USD0,00\n:61:260302C5,00NTRFR1\n:61:260302C5,00NTRFR1\n:62F:C260302USD10,00\n";
        var s = Mt940Parser.Parse(B(t), L)[0];
        Assert.Equal(2, s.Lines.Select(l => l.DedupeKey).Distinct().Count());
    }

    [Fact]
    public void Mt940_ReversalSigns()
    {
        var t = ":20:A\n:60F:C260301USD0,00\n:61:260302RC5,00NTRFR1\n:61:260302RD2,00NTRFR2\n:62F:D260302USD3,00\n";
        Assert.Equal([-5m, 2m], Mt940Parser.Parse(B(t), L)[0].Lines.Select(l => l.Amount));
    }

    [Theory]
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:260302C5,00NTRFR1\n:62F:C260302USD9,00\n", "balance_mismatch")]
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:260302C5.00NTRFR1\n", "malformed_statement")]
    [InlineData(":20:A\n:60F:C261301USD1,00\n", "invalid_date")]
    [InlineData(":20:A\n:60F:C260301USD1,00\n:99:x\n", "malformed_statement")]
    [InlineData("garbage without tags", "malformed_statement")]
    [InlineData(":25:X\n", "malformed_statement")]
    [InlineData(":20:A\n:61:260302C5,00NTRFR1\n", "malformed_statement")]
    [InlineData(":20:A\n:60F:C260301USD1,00\n:86:orphan\n", "malformed_statement")]
    public void Mt940_RejectsMalformed(string text, string code) => Assert.Equal(code, Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(text), L)).Code);

    [Fact]
    public void Mt940_RejectsBadEncodingControlOversizeAndTooManyLines()
    {
        Assert.Equal("invalid_encoding", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse([0x3A, 0x32, 0x30, 0x3A, 0xFF, 0xFE], L)).Code);
        Assert.Equal("control_character", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(":20:A\0\n"), L)).Code);
        Assert.Equal("empty_file", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse([], L)).Code);
        Assert.Equal("file_too_large", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(Mt), L with { MaxBytes = 10 })).Code);
        Assert.Equal("too_many_rows", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(Mt), L with { MaxLines = 3 })).Code);
        Assert.Equal("line_too_long", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(":20:" + new string('A', 5000)), L)).Code);
    }

    [Fact]
    public void Mt940_RejectsAmountOverflow()
        => Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(":20:A\n:60F:C260301USD1234567890123456,00\n"), L));

    private static string Camt(string entries, string ns = "urn:iso:std:iso:20022:tech:xsd:camt.053.001.08", string bal = "") =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"{ns}\"><BkToCstmrStmt><Stmt><Id>S1</Id><Acct><Id><IBAN>SY00TEST</IBAN></Id><Ccy>USD</Ccy></Acct>{bal}{entries}</Stmt></BkToCstmrStmt></Document>";
    private static string Bal(string cd, string amt, string ind) => $"<Bal><Tp><CdOrPrtry><Cd>{cd}</Cd></CdOrPrtry></Tp><Amt Ccy=\"USD\">{amt}</Amt><CdtDbtInd>{ind}</CdtDbtInd><Dt><Dt>2026-03-01</Dt></Dt></Bal>";
    private static string Ntry(string amt, string ind, string sts = "BOOK", string extra = "") =>
        $"<Ntry><NtryRef>N1</NtryRef><Amt Ccy=\"USD\">{amt}</Amt><CdtDbtInd>{ind}</CdtDbtInd>{extra}<Sts>{sts}</Sts><BookgDt><Dt>2026-03-02</Dt></BookgDt><ValDt><Dt>2026-03-03</Dt></ValDt><NtryDtls><TxDtls><Refs><EndToEndId>INV-9</EndToEndId></Refs><RmtInf><Ustrd>Pay</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>";

    [Fact]
    public void Camt_ParsesBalancesReversalAndSkipsPending()
    {
        var xml = Camt(Ntry("10.10", "CRDT") + Ntry("3.00", "DBIT", extra: "<RvslInd>true</RvslInd>") + Ntry("99", "CRDT", "PDNG"), bal: Bal("OPBD", "100.00", "CRDT") + Bal("CLBD", "113.10", "CRDT"));
        var s = Assert.Single(Camt053Parser.Parse(B(xml), L));
        Assert.Equal("SY00TEST", s.AccountIdentifier); Assert.Equal([10.10m, 3.00m], s.Lines.Select(l => l.Amount)); Assert.Equal(1, s.SkippedNonBookedEntries);
        Assert.Equal("INV-9", s.Lines[0].Reference); Assert.Equal(new DateOnly(2026, 3, 3), s.Lines[0].ValueDate);
        Assert.Equal(2, s.Lines.Select(l => l.DedupeKey).Distinct().Count());
    }

    [Fact]
    public void Camt_RejectsXxeDtdEntitiesAndBillionLaughs()
    {
        var xxe = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.08\"><BkToCstmrStmt>&x;</BkToCstmrStmt></Document>";
        Assert.Equal("malformed_xml", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(xxe), L)).Code);
        var lol = "<?xml version=\"1.0\"?><!DOCTYPE l [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.08\">&b;</Document>";
        Assert.Equal("malformed_xml", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(lol), L)).Code);
    }

    [Fact]
    public void Camt_RejectsDeepNestingMalformedWrongNamespaceAndBadValues()
    {
        var deep = "<Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.08\">" + string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100)) + "</Document>";
        Assert.Equal("malformed_xml", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(deep), L)).Code);
        Assert.Equal("malformed_xml", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B("<Document><x></Document>"), L)).Code);
        Assert.Equal("unsupported_format", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1", "CRDT"), "urn:other")), L)).Code);
        Assert.Equal("invalid_amount", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("-1", "CRDT"))), L)).Code);
        Assert.Equal("invalid_amount", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1e3", "CRDT"))), L)).Code);
        Assert.Equal("invalid_amount", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1,5", "CRDT"))), L)).Code);
        Assert.Equal("malformed_statement", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1", "XXXX"))), L)).Code);
        Assert.Equal("balance_mismatch", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1", "CRDT"), bal: Bal("OPBD", "0", "CRDT") + Bal("CLBD", "5", "CRDT"))), L)).Code);
        Assert.Equal("file_too_large", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt("")), L with { MaxBytes = 20 })).Code);
    }

    private static ParsedSheet Sheet(params string?[][] rows) => new(["Date", "Amount", "Ccy", "Ref", "Debit", "Credit"], [.. rows.Select((r, i) => new ParsedRow(i + 2, r))], null);
    private static readonly StatementSheetMapping M = new(0, 1, null, null, 2, null, 3, null);

    [Fact]
    public void Sheet_MapsExactDecimalsAndDuplicates()
    {
        var s = StatementSheetMapper.Map(Sheet(["2026-03-02", "1250.10", "USD", "R1", null, null], ["2026-03-02", "-0.30", "USD", "R1", null, null], ["2026-03-02", "-0.30", "USD", "R1", null, null]), M, L);
        Assert.Equal([1250.10m, -0.30m, -0.30m], s.Lines.Select(l => l.Amount));
        Assert.Equal(3, s.Lines.Select(l => l.DedupeKey).Distinct().Count());
    }

    [Fact]
    public void Sheet_DebitCreditColumnsAndEuropeanSeparators()
    {
        var m = new StatementSheetMapping(0, null, 4, 5, null, "SYP", null, null, "dd/MM/yyyy", ',', '.');
        var s = StatementSheetMapper.Map(Sheet(["02/03/2026", null, null, null, "1.000,50", null], ["03/03/2026", null, null, null, null, "7,25"]), m, L);
        Assert.Equal([-1000.50m, 7.25m], s.Lines.Select(l => l.Amount)); Assert.Equal("SYP", s.Currency);
    }

    [Theory]
    [InlineData("2026-13-01", "10", "USD", "invalid_date")]
    [InlineData("2026-03-02", "1e3", "USD", "invalid_amount")]
    [InlineData("2026-03-02", "1,000.5", "USD", "invalid_amount")]
    [InlineData("2026-03-02", "NaN", "USD", "invalid_amount")]
    [InlineData("2026-03-02", "", "USD", "invalid_amount")]
    [InlineData("2026-03-02", "10", "usdx", "invalid_currency")]
    [InlineData("2026-03-02", "0.1234567", "USD", "invalid_amount")]
    public void Sheet_RejectsBadCells(string d, string a, string c, string code)
        => Assert.Equal(code, Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet([d, a, c, null, null, null]), M, L)).Code);

    [Fact]
    public void Sheet_RefusesBinaryNumberCellsUnlessAllowedAndMixedCurrenciesAndBadMapping()
    {
        var row = new ParsedRow(2, ["2026-03-02", "10.5", "USD", null, null, null]) { Kinds = [CellSourceKind.Text, CellSourceKind.Number, CellSourceKind.Text, 0, 0, 0] };
        var sh = new ParsedSheet(["a", "b", "c", "d", "e", "f"], [row], null);
        Assert.Equal("numeric_cell_refused", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(sh, M, L)).Code);
        Assert.Equal(10.5m, StatementSheetMapper.Map(sh, M with { AllowNumericCells = true }, L).Lines[0].Amount);
        Assert.Equal("currency_mismatch", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(["2026-03-02", "1", "USD", null, null, null], ["2026-03-02", "1", "EUR", null, null, null]), M, L)).Code);
        Assert.Equal("invalid_mapping", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(), M with { AmountColumn = null }, L)).Code);
        Assert.Equal("invalid_mapping", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(), M with { DateColumn = 99 }, L)).Code);
        Assert.Equal("too_many_rows", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(["2026-03-02", "1", "USD", null, null, null]), M, L with { MaxLines = 0 })).Code);
    }

    // --- review 3.20c fixes (M1, L3, L4, L5, L2) ---

    [Theory]
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:٢٦٠٣٠٢C5,00NTRFR1\n")]                  // Arabic-Indic digits in :61: value date
    [InlineData(":20:A\n:60F:C٢٦٠٣٠١USD1,00\n")]                                          // in :60F: date
    [InlineData(":20:A\n:60F:C260301USD١,00\n")]                                          // in :60F: amount
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:260302C٥,00NTRFR1\n")]                  // in :61: amount
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:2603020٣02C5,00NTRFR1\n")]               // in :61: booking date
    [InlineData(":20:A\n:60F:C260301USD1,00\n:62F:C٢٦٠٣٠٢USD1,00\n")]                     // in :62F:
    [InlineData(":٢٠:A\n")]                                                                 // in the tag number
    [InlineData(":20:A\n:60F:C260301USD1,00\n:61:260302C5,00NTRFR1 trailing-garbage-longer-than-sixteen\n:62F:C260301USD6,00\n")]
    public void Mt940_NonAsciiDigitsAndTrailingGarbageAreRejectedNotThrown(string text)
        => Assert.IsType<ImportRejectedException>(Record.Exception(() => Mt940Parser.Parse(B(text), L)));

    [Fact]
    public void Mt940_MultiPageIntermediateBalancesAreRefusedFailClosed()
    {
        var t = ":20:A\n:60F:C260301USD0,00\n:61:260302C5,00NTRFR1\n:62M:C260302USD5,00\n:60M:C260302USD5,00\n:62F:C260302USD5,00\n";
        Assert.Equal("malformed_statement", Assert.Throws<ImportRejectedException>(() => Mt940Parser.Parse(B(t), L)).Code);
    }

    [Fact]
    public void Camt_NonAsciiDigitsAndTrailingDateGarbageAreRejected()
    {
        Assert.Equal("invalid_amount", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("١٠", "CRDT"))), L)).Code);
        Assert.Equal("invalid_date", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(Camt(Ntry("1", "CRDT").Replace("2026-03-02", "2026-03-02 garbage"))), L)).Code);
    }

    [Fact]
    public void Sheet_RejectsTrailingGarbageInDatesButAcceptsIsoTimeSuffix()
    {
        Assert.Equal("invalid_date", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(["2026-03-01 garbage", "10", "USD", null, null, null]), M, L)).Code);
        Assert.Equal("invalid_date", Assert.Throws<ImportRejectedException>(() => StatementSheetMapper.Map(Sheet(["2026-03-01x", "10", "USD", null, null, null]), M, L)).Code);
        Assert.Equal(new DateOnly(2026, 3, 1), StatementSheetMapper.Map(Sheet(["2026-03-01T10:20:30Z", "10", "USD", null, null, null]), M, L).Lines[0].Date);
    }

    [Fact]
    public void DedupeKey_FieldBoundariesCannotCollideAndValueDateCounts()
    {
        var d = new DateOnly(2026, 3, 1);
        var a = StatementImportCommon.WithKeys("X", [(d, null, 1m, "USD", "a|b", "")])[0].DedupeKey;
        var b = StatementImportCommon.WithKeys("X", [(d, null, 1m, "USD", "a", "b|")])[0].DedupeKey;
        Assert.NotEqual(a, b);
        var c = StatementImportCommon.WithKeys("X", [(d, d, 1m, "USD", "a", null)])[0].DedupeKey;
        var e = StatementImportCommon.WithKeys("X", [(d, d.AddDays(1), 1m, "USD", "a", null)])[0].DedupeKey;
        Assert.NotEqual(c, e);
    }

    [Fact]
    public void Camt_OverlongCdataAndAttributeAreRejected()
    {
        var big = new string('a', 5_000);
        var cdata = Camt(Ntry("1", "CRDT") + "<AddtlNtryInf><![CDATA[" + big + "]]></AddtlNtryInf>");
        Assert.Equal("line_too_long", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(cdata), L)).Code);
        var attr = Camt(Ntry("1", "CRDT") + "<X a=\"" + big + "\"/>");
        Assert.Equal("line_too_long", Assert.Throws<ImportRejectedException>(() => Camt053Parser.Parse(B(attr), L)).Code);
    }

    [Fact]
    public void Parsers_NeverLetAnythingButImportRejectedExceptionEscape_FuzzOfMalformedInputs()
    {
        var rnd = new Random(320_3);
        var seeds = new[] { Mt, Camt(Ntry("10.10", "CRDT") + Ntry("3.00", "DBIT"), bal: Bal("OPBD", "100.00", "CRDT") + Bal("CLBD", "107.10", "CRDT")) };
        var junk = new[] { "٣", "\u0660", "\uFF11", ":", "\n", "\r", ",", "//", "<", ">", "&", "\"", "-", "C", "D", "9999999999999999,99", "\u202E", "\u00A0", "é", "\ud83d\ude00" };
        for (var i = 0; i < 1500; i++)
        {
            var sb = new StringBuilder(seeds[i % 2]);
            for (var k = 0; k < 1 + rnd.Next(4); k++)
            {
                var pos = rnd.Next(sb.Length);
                switch (rnd.Next(3))
                {
                    case 0: sb.Insert(pos, junk[rnd.Next(junk.Length)]); break;
                    case 1: sb.Remove(pos, Math.Min(sb.Length - pos, 1 + rnd.Next(6))); break;
                    default: sb[pos] = junk[rnd.Next(junk.Length)][0]; break;
                }
            }
            var data = B(sb.ToString());
            var ex = Record.Exception(() => { if (i % 2 == 0) Mt940Parser.Parse(data, L); else Camt053Parser.Parse(data, L); });
            Assert.True(ex is null or ImportRejectedException, $"iteration {i}: {ex?.GetType().Name}");
        }
    }
}
