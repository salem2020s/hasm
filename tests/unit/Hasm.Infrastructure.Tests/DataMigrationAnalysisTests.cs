using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M2 (pure, unwired): reference validation and the stateless analysis (reconciliation exactness, duplicate and partial imports, canonical reader bounds). Synthetic data only.</summary>
public sealed class DataMigrationAnalysisTests
{
    private static readonly ImportOptions Limits = new();
    private static readonly DateOnly Cutover = new(2027, 1, 1);
    private static readonly Dictionary<string, int> Minor = new() { ["SYP"] = 2, ["USD"] = 2 };
    private static MigrationContext Ctx() => new("SYP", Minor, Cutover, MultiCurrencyEntitled: true);
    private static readonly Dictionary<string, ControlKind> Controls = new() { ["1200"] = ControlKind.Receivable, ["2100"] = ControlKind.Payable, ["1300"] = ControlKind.Inventory };

    private static MigrationReferenceData Refs() => new(["1100", "1200", "1300", "2100", "3100"], ["C1", "S1"], ["B1"], ["W1"], ["PCS"],
        new Dictionary<string, string?> { ["IT1"] = "1300", ["IT2"] = "1300", ["NOACC"] = null });

    private const string TbCsv = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\n" +
        "T1,1200,,SYP,debit,1000.50,1000.50\nT2,1300,,SYP,debit,400,400\nT3,2100,,SYP,credit,300,300\nT4,3100,,SYP,credit,1100.50,1100.50\n";
    private const string ArCsv = "source_ref,party_code,control_account_code,document_date,currency,amount_fc,amount_base\nA1,C1,1200,2026-12-01,SYP,1000.50,1000.50\n";
    private const string ApCsv = "source_ref,party_code,control_account_code,document_date,currency,amount_fc,amount_base\nP1,S1,2100,2026-12-01,SYP,300,300\n";
    private const string StCsv = "source_ref,item_code,warehouse_code,unit_code,inventory_account_code,layer_date,quantity,value_base\nL1,IT1,W1,PCS,1300,2026-11-01,4,400\n";

    private static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);
    private static MigrationFileResult<TrialBalanceLine> Tb(string s = TbCsv) => CanonicalMigrationReader.ReadTrialBalance("tb.csv", B(s), Limits);
    private static MigrationFileResult<OpenItemLine> Ar(string s = ArCsv) => CanonicalMigrationReader.ReadReceivables("ar.csv", B(s), Limits);
    private static MigrationFileResult<OpenItemLine> Ap(string s = ApCsv) => CanonicalMigrationReader.ReadPayables("ap.csv", B(s), Limits);
    private static MigrationFileResult<StockLayerLine> St(string s = StCsv) => CanonicalMigrationReader.ReadStock("st.csv", B(s), Limits);
    private static MigrationAnalysisResult Run(MigrationFileResult<TrialBalanceLine>? tb, MigrationFileResult<OpenItemLine>? ar, MigrationFileResult<OpenItemLine>? ap, MigrationFileResult<StockLayerLine>? st,
        MigrationReferenceData? refs = null, MigrationContext? ctx = null) => MigrationAnalyzer.Analyze(ctx ?? Ctx(), "Asia/Damascus", Controls, refs ?? Refs(), tb, ar, ap, st);
    private static string[] Codes(MigrationAnalysisResult r) => [.. r.Issues.Select(i => i.Issue.Code)];

    [Fact]
    public void Full_consistent_opening_passes_and_carries_plan_hash_and_evidence_digest()
    {
        var r = Run(Tb(), Ar(), Ap(), St());
        Assert.True(r.Passed, string.Join(",", Codes(r)));
        Assert.Equal(64, r.PlanHash!.Length); Assert.Equal(64, r.EvidenceDigest!.Length);
        Assert.Equal(4, r.Files.Count);
        Assert.True(r.Report!.Passed);
        // deterministic: same inputs, same hashes; a different context (profile) changes the digest but not the plan hash
        var again = Run(Tb(), Ar(), Ap(), St());
        Assert.Equal((r.PlanHash, r.EvidenceDigest), (again.PlanHash, again.EvidenceDigest));
        var two = Run(Tb(), Ar(), Ap(), St(), ctx: Ctx() with { DutyProfile = MigrationDutyProfile.TwoPerson });
        Assert.Equal(r.PlanHash, two.PlanHash); Assert.NotEqual(r.EvidenceDigest, two.EvidenceDigest);
    }

    [Fact]
    public void Trial_balance_alone_with_no_control_accounts_in_it_passes()
    {
        var csv = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\nT1,1100,,SYP,debit,5,5\nT2,3100,,SYP,credit,5,5\n";
        Assert.True(Run(Tb(csv), null, null, null).Passed);
    }

    [Fact]
    public void One_minor_unit_off_a_control_balance_is_refused_exactly_and_yields_no_digest()
    {
        var r = Run(Tb(), Ar(ArCsv.Replace("1000.50,1000.50", "1000.49,1000.49", StringComparison.Ordinal)), Ap(), St());
        Assert.False(r.Passed);
        Assert.Contains("control_balance_mismatch", Codes(r));
        Assert.Null(r.PlanHash); Assert.Null(r.EvidenceDigest);
        Assert.Contains("base 0.01", r.Issues.First(i => i.Issue.Code == "control_balance_mismatch").Issue.Detail);
    }

    [Fact]
    public void Control_account_with_gl_balance_but_no_subledger_file_is_a_mismatch_never_assumed_zero()
    {
        var r = Run(Tb(), null, Ap(), St());
        Assert.False(r.Passed);
        Assert.Contains("control_balance_mismatch", Codes(r));
    }

    [Fact]
    public void Partial_import_subledger_without_trial_balance_is_refused()
    {
        var r = Run(null, Ar(), null, null);
        Assert.False(r.Passed);
        Assert.Contains("trial_balance_required", Codes(r));
        Assert.Null(r.EvidenceDigest);
    }

    [Fact]
    public void No_file_at_all_is_refused()
    {
        var r = Run(null, null, null, null);
        Assert.Equal(["analysis_empty"], Codes(r));
        Assert.False(r.Passed);
    }

    [Fact]
    public void Same_bytes_supplied_for_two_templates_is_refused_as_duplicate_file()
    {
        // payables bytes presented as receivables: the template kind does not match what was read, and identical bytes appear twice
        var apBytes = Ap();
        var asReceivables = CanonicalMigrationReader.ReadReceivables("ap.csv", B(ApCsv), Limits);
        var r = Run(Tb(), asReceivables, apBytes, null);
        Assert.False(r.Passed);
        Assert.Contains("duplicate_file_in_analysis", Codes(r));
    }

    [Fact]
    public void A_result_read_for_another_template_cannot_stand_in_for_the_expected_one()
    {
        var wrong = Run(Tb(), Ap(), null, null);                 // a payables result in the receivables slot
        Assert.False(wrong.Passed);
        Assert.Contains("template_unknown", Codes(wrong));
    }

    [Fact]
    public void A_refused_file_refuses_the_whole_analysis_with_its_reader_codes_and_no_partial_result()
    {
        var bad = Tb(TbCsv.Replace("1000.50,1000.50", "1000.5x,1000.50", StringComparison.Ordinal));
        var r = Run(bad, Ar(), Ap(), St());
        Assert.False(r.Passed);
        Assert.Contains(r.Issues, i => i.Template == "opening_trial_balance" && i.Issue.Code == "amount_invalid");
        Assert.Null(r.Report); Assert.Null(r.PlanHash);
    }

    [Fact]
    public void Reader_bounds_reach_the_analysis_row_limit_and_cell_limit()
    {
        var rows = TbCsv + "T5,1100,,SYP,debit,1,1\n";
        var tight = new ImportOptions { MaxRows = 3 };
        var limited = CanonicalMigrationReader.ReadTrialBalance("tb.csv", B(rows), tight);
        Assert.False(limited.IsOk);
        var r = Run(limited, null, null, null);
        Assert.False(r.Passed); Assert.Contains(r.Issues, i => i.Issue.Code.StartsWith("file.", StringComparison.Ordinal));
        var longCell = TbCsv.Replace("T1,", new string('x', 5000) + ",", StringComparison.Ordinal);
        Assert.False(Run(Tb(longCell), null, null, null).Passed);
        // non-UTF-8 bytes and an xlsx-named csv
        Assert.False(CanonicalMigrationReader.ReadTrialBalance("tb.csv", [0xFF, 0xFE, 0x41], Limits).IsOk);
        Assert.False(CanonicalMigrationReader.ReadTrialBalance("tb.xlsx", B(TbCsv), Limits).IsOk);
    }

    [Fact]
    public void Unknown_references_are_refused_with_exact_row_and_column()
    {
        var csv = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\nT1,9999,BX,SYP,debit,5,5\nT2,3100,,SYP,credit,5,5\n";
        var r = Run(Tb(csv), null, null, null);
        Assert.Contains(r.Issues, i => i.Issue is { Code: "account_unknown", RowNo: 2, Column: "account_code", Detail: "9999" });
        Assert.Contains(r.Issues, i => i.Issue is { Code: "branch_unknown", RowNo: 2, Column: "branch_code" });
        Assert.False(r.Passed);
    }

    [Fact]
    public void Lookalike_and_case_different_codes_are_unknown()
    {
        var csv = ArCsv.Replace(",C1,", ",c1,", StringComparison.Ordinal);
        Assert.Contains("party_unknown", Codes(Run(Tb(), Ar(csv), Ap(), St())));
        var cyr = ArCsv.Replace(",C1,", ",\u0421\u0031,", StringComparison.Ordinal);                 // Cyrillic capital Es + digit one: looks like C1
        var cyrCodes = Codes(Run(Tb(), Ar(cyr), Ap(), St()));
        Assert.False(Run(Tb(), Ar(cyr), Ap(), St()).Passed);
        Assert.True(cyrCodes.Contains("party_unknown") || cyrCodes.Contains("text_invalid_character") || cyrCodes.Contains("file_refused"), string.Join(",", cyrCodes));
        var arabicIndic = ArCsv.Replace(",1200,", ",\u0661\u0662\u0660\u0660,", StringComparison.Ordinal);   // Arabic-Indic digits are not the ASCII account code
        Assert.False(Run(Tb(), Ar(arabicIndic), Ap(), St()).Passed);
        var fullWidth = ArCsv.Replace(",C1,", ",Ｃ１,", StringComparison.Ordinal);            // full-width "C1": rejected by the character rules or unknown
        Assert.False(Run(Tb(), Ar(fullWidth), Ap(), St()).Passed);
    }

    [Fact]
    public void Stock_lines_must_use_the_inventory_account_of_the_item_and_known_references()
    {
        var wrongAcc = StCsv.Replace(",1300,2026", ",1100,2026", StringComparison.Ordinal);
        Assert.Contains("inventory_account_mismatch", Codes(Run(Tb(), Ar(), Ap(), St(wrongAcc))));
        var noAcc = StCsv.Replace("IT1", "NOACC", StringComparison.Ordinal);
        Assert.Contains("inventory_account_mismatch", Codes(Run(Tb(), Ar(), Ap(), St(noAcc))));
        var unknown = StCsv.Replace("IT1,W1,PCS", "ITX,WX,BOX", StringComparison.Ordinal);
        var codes = Codes(Run(Tb(), Ar(), Ap(), St(unknown)));
        Assert.Contains("item_unknown", codes); Assert.Contains("warehouse_unknown", codes); Assert.Contains("unit_unknown", codes);
        Assert.DoesNotContain("inventory_account_mismatch", codes);   // an unknown item is reported once, not as a mismatch
    }

    [Fact]
    public void Open_item_references_and_cutover_are_checked_together()
    {
        var csv = ArCsv.Replace("C1,1200,2026-12-01", "ZZ,1999,2027-01-01", StringComparison.Ordinal);
        var codes = Codes(Run(Tb(), Ar(csv), Ap(), St()));
        Assert.Contains("party_unknown", codes); Assert.Contains("account_unknown", codes); Assert.Contains("document_on_or_after_cutover", codes);
    }

    [Fact]
    public void Foreign_currency_without_entitlement_and_unenabled_currency_are_refused()
    {
        var tb = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\nT1,1100,,USD,debit,1,100\nT2,3100,,SYP,credit,100,100\n";
        var noEnt = Run(Tb(tb), null, null, null, ctx: Ctx() with { MultiCurrencyEntitled = false });
        Assert.Contains("multi_currency_not_entitled", Codes(noEnt));
        var eur = tb.Replace("USD", "EUR", StringComparison.Ordinal);
        Assert.Contains("currency_not_enabled", Codes(Run(Tb(eur), null, null, null)));
    }

    [Fact]
    public void Analysis_is_order_independent_for_file_hashes_and_does_not_mutate_its_inputs()
    {
        var tb = Tb(); var ar = Ar(); var before = ar.Lines.ToList();
        var r1 = Run(tb, ar, Ap(), St());
        var r2 = Run(tb, ar, Ap(), St());
        Assert.Equal(r1.Files, r2.Files);
        Assert.Equal(before, ar.Lines);
        Assert.Equal(["opening_payables", "opening_receivables", "opening_stock", "opening_trial_balance"], r1.Files.Select(f => f.Template));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("No/Such_Zone")]
    [InlineData("../../etc/passwd")]
    public void Unknown_empty_or_null_timezone_refuses_and_never_throws_or_issues_a_digest(string? tz)
    {
        var r = MigrationAnalyzer.Analyze(Ctx(), tz, Controls, Refs(), Tb(), Ar(), Ap(), St());
        Assert.False(r.Passed);
        Assert.Contains("timezone_unknown", Codes(r));
        Assert.Null(r.PlanHash); Assert.Null(r.EvidenceDigest);
    }

    [Fact]
    public void A_result_in_the_wrong_slot_builds_no_reconciliation_report()
    {
        var r = Run(Tb(), Ap(), null, null);          // payables result in the receivables slot
        Assert.Contains("template_unknown", Codes(r));
        Assert.Null(r.Report); Assert.Null(r.PlanHash);
    }
}
