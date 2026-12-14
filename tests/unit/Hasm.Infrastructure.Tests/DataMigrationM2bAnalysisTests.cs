using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M2b (code only, unwired, pure): control-account classification, register-bound and conflict refusals, per-party binding (OQ-1 option C fail closed), abnormal sign, determinism. Synthetic data only.</summary>
public sealed class DataMigrationM2bAnalysisTests
{
    private static readonly ImportOptions Limits = new();
    private static readonly DateOnly Cutover = new(2027, 1, 1);
    private static MigrationContext Ctx() => new("SYP", new Dictionary<string, int> { ["SYP"] = 2, ["USD"] = 2 }, Cutover, MultiCurrencyEntitled: true);

    private static MigrationReferenceData Refs(params string[] extraAccounts) => new(["1100", "1200", "1250", "1300", "1400", "2100", "2200", "2300", "3100", .. extraAccounts], ["C1", "C2", "S1", "S2"], ["B1"], ["W1"], ["PCS"],
        new Dictionary<string, string?> { ["IT1"] = "1300" });

    private static ControlConfigurationSnapshot Config(Func<List<PartyRoleConfig>, List<PartyRoleConfig>>? roles = null, IEnumerable<CommercialMappingVersionConfig>? mappings = null,
        IEnumerable<InventoryAccountingVersionConfig>? inv = null, IEnumerable<ChequePolicyVersionConfig>? cheques = null)
    {
        var r = new List<PartyRoleConfig> { new("C1", ControlPartyRole.Customer, true, "1200"), new("S1", ControlPartyRole.Supplier, true, "2100") };
        return new ControlConfigurationSnapshot(roles is null ? r : roles(r), mappings ?? [Mapping("1200")], inv ?? [Inventory()], cheques);
    }
    private static CommercialMappingVersionConfig Mapping(string receivable, bool current = true, string? unbilled = null) =>
        new(1, current, [new MappingLineConfig("sales_invoice", true, receivable, unbilled)]);
    private static InventoryAccountingVersionConfig Inventory(string? obligation = null, string? receiptCounter = null, string? issue = null, string? adjustment = null, string? variance = null, string? kc = null, bool current = true) =>
        new(1, current, "1300", [], obligation, receiptCounter, issue, adjustment, variance, kc);

    private const string Hdr = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\n";
    private const string TbOk = Hdr + "T1,1200,,SYP,debit,1000.50,1000.50\nT2,1300,,SYP,debit,400,400\nT3,2100,,SYP,credit,300,300\nT4,3100,,SYP,credit,1100.50,1100.50\n";
    private const string OiHdr = "source_ref,party_code,control_account_code,document_date,currency,amount_fc,amount_base\n";
    private const string ArOk = OiHdr + "A1,C1,1200,2026-12-01,SYP,1000.50,1000.50\n";
    private const string ApOk = OiHdr + "P1,S1,2100,2026-12-01,SYP,300,300\n";
    private const string StOk = "source_ref,item_code,warehouse_code,unit_code,inventory_account_code,layer_date,quantity,value_base\nL1,IT1,W1,PCS,1300,2026-11-01,4,400\n";

    private static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);
    private static MigrationFileResult<TrialBalanceLine> Tb(string s = TbOk) => CanonicalMigrationReader.ReadTrialBalance("tb.csv", B(s), Limits);
    private static MigrationFileResult<OpenItemLine> Ar(string s = ArOk) => CanonicalMigrationReader.ReadReceivables("ar.csv", B(s), Limits);
    private static MigrationFileResult<OpenItemLine> Ap(string s = ApOk) => CanonicalMigrationReader.ReadPayables("ap.csv", B(s), Limits);
    private static MigrationFileResult<StockLayerLine> St(string s = StOk) => CanonicalMigrationReader.ReadStock("st.csv", B(s), Limits);
    private static ControlAnalysisResult Run(ControlConfigurationSnapshot cfg, MigrationFileResult<TrialBalanceLine>? tb, MigrationFileResult<OpenItemLine>? ar = null, MigrationFileResult<OpenItemLine>? ap = null,
        MigrationFileResult<StockLayerLine>? st = null, MigrationReferenceData? refs = null) => ControlAnalysisService.Analyze(Ctx(), "Asia/Damascus", cfg, refs ?? Refs(), tb, ar, ap, st);
    private static string[] Codes(ControlAnalysisResult r) => [.. r.Issues.Select(i => i.Issue.Code)];
    private static ControlAccountClassifier Classify(ControlConfigurationSnapshot c, MigrationReferenceData? refs = null) => ControlAccountClassifier.Build(c, (refs ?? Refs()).ItemInventoryAccount);

    // ---- classifier ----
    [Fact]
    public void Explicit_configuration_classifies_each_kind_and_unmentioned_accounts_are_ordinary()
    {
        var c = Classify(Config());
        Assert.Equal(ControlKind.Receivable, c.Get("1200").Kind);
        Assert.Equal(ControlKind.Payable, c.Get("2100").Kind);
        Assert.Equal(ControlKind.Inventory, c.Get("1300").Kind);
        Assert.Equal(ControlAccountStatus.Ordinary, c.Get("3100").Status);
        Assert.Equal(ControlAccountStatus.Ordinary, c.Get("9999").Status);
    }

    [Fact]
    public void An_account_in_two_kinds_is_conflicting_and_never_resolved_by_priority()
    {
        var c = Classify(Config(r => { r.Add(new("S2", ControlPartyRole.Supplier, true, "1200")); return r; }));
        var k = c.Get("1200");
        Assert.Equal(ControlAccountStatus.Conflicting, k.Status);
        Assert.Equal([ControlKind.Receivable, ControlKind.Payable], k.Kinds);
        Assert.False(c.ControlMap.ContainsKey("1200"));
    }

    [Fact]
    public void Number_or_name_alone_never_classifies_and_a_balance_sign_never_changes_a_kind()
    {
        var c = Classify(new ControlConfigurationSnapshot(), new MigrationReferenceData(["1200", "2100", "1300"], [], [], [], [], new Dictionary<string, string?>()));
        Assert.All(new[] { "1200", "2100", "1300" }, a => Assert.Equal(ControlAccountStatus.Ordinary, c.Get(a).Status));
        // a credit balance on a classified receivable stays a receivable (refused as abnormal sign, never re-classified)
        var tb = Tb(Hdr + "T1,1200,,SYP,credit,50,50\nT2,3100,,SYP,debit,50,50\n");
        var r = Run(Config(), tb);
        Assert.Contains("control_balance_abnormal_sign", Codes(r));
        Assert.Equal(ControlKind.Receivable, r.Classifications.Single(x => x.AccountCode == "1200").Kind);
    }

    [Fact]
    public void An_inactive_role_still_classifies_and_is_reported_as_inactive_only_when_a_file_names_the_account()
    {
        var cfg = Config(r => { r[0] = r[0] with { IsActive = false }; return r; });
        Assert.Equal(ControlKind.Receivable, Classify(cfg).Get("1200").Kind);
        // 1200 is still a current mapping receivable account, so a live source exists: no finding
        Assert.DoesNotContain("control_reference_inactive_only", Codes(Run(cfg, Tb())));
        // only the inactive role assigns 2200 (payable): inactive-only, reported once, still classified
        var cfg2 = Config(r => { r.Add(new("S2", ControlPartyRole.Supplier, false, "2200")); return r; });
        Assert.Equal([ControlKind.Payable], Classify(cfg2).Get("2200").InactiveOnlyKinds);
        var tb = Tb(Hdr + "T1,2200,,SYP,credit,5,5\nT2,3100,,SYP,debit,5,5\n");
        var res = Run(cfg2, tb);
        Assert.Single(Codes(res), "control_reference_inactive_only");
        Assert.False(res.Passed);
    }

    [Fact]
    public void A_non_current_mapping_version_alone_is_inactive_only()
    {
        var cfg = Config(mappings: [Mapping("1200"), new CommercialMappingVersionConfig(0, false, [new("sales_invoice", true, "1250", null)])]);
        Assert.Equal([ControlKind.Receivable], Classify(cfg).Get("1250").InactiveOnlyKinds);
        Assert.Equal([], Classify(cfg).Get("1200").InactiveOnlyKinds);
    }

    [Theory]
    [InlineData("cheque_receivable")] [InlineData("cheque_under_collection")] [InlineData("cheque_returned")] [InlineData("unbilled")] [InlineData("obligation")] [InlineData("receipt_counter")]
    public void Register_bound_accounts_refuse_a_balance(string which)
    {
        var cfg = which switch
        {
            "cheque_receivable" => Config(cheques: [new(1, "1400", null, null)]),
            "cheque_under_collection" => Config(cheques: [new(1, null, "1400", null)]),
            "cheque_returned" => Config(cheques: [new(1, null, null, "1400")]),
            "unbilled" => Config(mappings: [Mapping("1200", unbilled: "1400")]),
            "obligation" => Config(inv: [Inventory(obligation: "1400")]),
            _ => Config(inv: [Inventory(receiptCounter: "1400")]),
        };
        Assert.Equal(ControlAccountStatus.RegisterBound, Classify(cfg).Get("1400").Status);
        var tb = Tb(Hdr + "T1,1400,,SYP,debit,9,9\nT2,3100,,SYP,credit,9,9\n");
        var r = Run(cfg, tb);
        Assert.False(r.Passed);
        Assert.Contains("subledger_bound_not_migratable_v1", Codes(r));
        Assert.Null(r.PlanHash); Assert.Null(r.EvidenceDigest);
    }

    [Fact]
    public void Cash_bank_bound_and_inventory_counter_variance_and_issue_counter_accounts_stay_ordinary_GL()
    {
        var cfg = Config(inv: [Inventory(issue: "1400", adjustment: "2200", variance: "2300")]);
        var c = Classify(cfg);
        Assert.All(new[] { "1400", "2200", "2300", "1100" }, a => Assert.Equal(ControlAccountStatus.Ordinary, c.Get(a).Status));
        var tb = Tb(Hdr + "T1,1100,,SYP,debit,10,10\nT2,1400,,SYP,debit,10,10\nT3,2200,,SYP,credit,10,10\nT4,2300,,SYP,credit,10,10\n");
        var r = Run(cfg, tb);
        Assert.True(r.Passed, string.Join(",", Codes(r)));
    }

    [Fact]
    public void A_commercial_issue_counter_account_value_fails_closed_until_re_reviewed()
    {
        var cfg = Config(inv: [Inventory(kc: "1250")]);
        Assert.Equal(ControlAccountStatus.Ordinary, Classify(cfg).Get("1250").Status); // not a register: the refusal is the specific finding
        var r = Run(cfg, Tb(), Ar(), Ap(), St());
        Assert.Single(Codes(r), "commercial_issue_counter_not_reviewed");
        Assert.False(r.Passed); Assert.Null(r.PlanHash); Assert.Null(r.EvidenceDigest);
    }

    [Fact]
    public void A_control_kind_together_with_a_register_binding_is_a_conflict()
    {
        var cfg = Config(cheques: [new(1, "1200", null, null)]); // customer role account is also a cheque receivable account
        Assert.Equal(ControlAccountStatus.Conflicting, Classify(cfg).Get("1200").Status);
        var r = Run(cfg, Tb(), Ar(), Ap(), St());
        Assert.Contains("control_kind_conflict", Codes(r));
        Assert.DoesNotContain("subledger_account_not_control", Codes(r));
        Assert.Null(r.PlanHash);
    }

    [Fact]
    public void Default_inventory_account_also_set_as_obligation_account_is_a_conflict()
    {
        var cfg = Config(inv: [Inventory(obligation: "1300")]);
        Assert.Equal(ControlAccountStatus.Conflicting, Classify(cfg).Get("1300").Status);
    }

    [Fact]
    public void A_conflict_on_an_account_no_file_names_is_not_reported()
    {
        var cfg = Config(cheques: [new(1, "1250", null, null)], mappings: [Mapping("1200"), new(2, true, [new("x", false, "1250", null)])]);
        Assert.Equal(ControlAccountStatus.Conflicting, Classify(cfg).Get("1250").Status);
        Assert.True(Run(cfg, Tb(), Ar(), Ap(), St()).Passed);
    }

    // ---- full pass and unmapped ----
    [Fact]
    public void Consistent_opening_passes_with_hashes_and_never_authorizes_apply()
    {
        var r = Run(Config(), Tb(), Ar(), Ap(), St());
        Assert.True(r.Passed, string.Join(",", Codes(r)));
        Assert.Equal(64, r.PlanHash!.Length); Assert.Equal(64, r.EvidenceDigest!.Length);
        Assert.False(r.ApplyAuthorized);
        Assert.Equal(2, r.PartyTotals.Count);
        Assert.Equal(1000.50m, r.PartyTotals.Single(t => t.Kind == ControlKind.Receivable).FileBase);
    }

    [Fact]
    public void A_subledger_line_on_an_unmapped_account_is_refused_with_both_codes()
    {
        var r = Run(Config(), Tb(), Ar(OiHdr + "A1,C1,1250,2026-12-01,SYP,5,5\n"));
        Assert.Contains("control_account_unmapped", Codes(r));
        Assert.Contains("subledger_account_not_control", Codes(r));
    }

    // ---- per-party binding ----
    [Fact]
    public void Supplier_balance_on_another_suppliers_control_account_is_refused()
    {
        var cfg = Config(r => { r.Add(new("S2", ControlPartyRole.Supplier, true, "2200")); return r; });
        var tb = Tb(Hdr + "T1,2200,,SYP,credit,300,300\nT2,3100,,SYP,debit,300,300\n");
        var r = Run(cfg, tb, null, Ap(OiHdr + "P1,S1,2200,2026-12-01,SYP,300,300\n"));
        Assert.Contains("party_control_account_mismatch", Codes(r));
        Assert.False(r.Passed);
    }

    [Theory]
    [InlineData("missing", "supplier_role_missing")] [InlineData("inactive", "supplier_role_inactive")] [InlineData("noaccount", "supplier_control_account_missing")] [InlineData("two", "control_mapping_ambiguous")]
    public void Supplier_role_problems_are_refused(string problem, string expected)
    {
        var cfg = Config(r =>
        {
            r.RemoveAll(x => x.PartyCode == "S1");
            switch (problem)
            {
                case "inactive": r.Add(new("S1", ControlPartyRole.Supplier, false, "2100")); break;
                case "noaccount": r.Add(new("S1", ControlPartyRole.Supplier, true, null)); break;
                case "two": r.Add(new("S1", ControlPartyRole.Supplier, true, "2100")); r.Add(new("S1", ControlPartyRole.Supplier, true, "2200")); break;
            }
            return r;
        });
        // 2100 must still be classified payable for the file to reach the binding check
        cfg = new ControlConfigurationSnapshot([.. cfg.PartyRoles, new PartyRoleConfig("S2", ControlPartyRole.Supplier, true, "2100")], cfg.MappingVersions, cfg.InventoryVersions);
        Assert.Contains(expected, Codes(Run(cfg, Tb(), Ar(), Ap(), St())));
    }

    [Theory]
    [InlineData("missing", "customer_role_missing")] [InlineData("inactive", "customer_role_inactive")] [InlineData("noaccount", "customer_control_account_missing")]
    public void Customer_role_problems_are_refused(string problem, string expected)
    {
        var cfg = Config(r =>
        {
            r.RemoveAll(x => x.PartyCode == "C1");
            if (problem == "inactive") r.Add(new("C1", ControlPartyRole.Customer, false, "1200"));
            if (problem == "noaccount") r.Add(new("C1", ControlPartyRole.Customer, true, null));
            return r;
        });
        var res = Run(cfg, Tb(), Ar(), Ap(), St());
        Assert.Contains(expected, Codes(res));
        Assert.False(res.Passed);
    }

    [Fact]
    public void Receivable_option_C_requires_role_account_and_the_single_mapping_account_to_agree()
    {
        // role account differs from the single mapping member
        var cfg = Config(r => { r[0] = r[0] with { ControlAccountCode = "1250" }; return r; });
        var tb = Tb(Hdr + "T1,1250,,SYP,debit,1000.50,1000.50\nT2,1300,,SYP,debit,400,400\nT3,2100,,SYP,credit,300,300\nT4,3100,,SYP,credit,1100.50,1100.50\n");
        var ar = Ar(OiHdr + "A1,C1,1250,2026-12-01,SYP,1000.50,1000.50\n");
        var r = Run(cfg, tb, ar, Ap(), St());
        Assert.Contains("party_control_account_mismatch", Codes(r));
        Assert.DoesNotContain("control_mapping_ambiguous", Codes(r));
        // line account differs from the role account
        var r2 = Run(Config(), Tb(), Ar(OiHdr + "A1,C1,1250,2026-12-01,SYP,1000.50,1000.50\n"), Ap(), St());
        Assert.Contains("party_control_account_mismatch", Codes(r2));
    }

    [Fact]
    public void Two_distinct_mapping_receivable_accounts_are_ambiguous_once_and_no_current_mapping_is_missing_once()
    {
        var two = Config(mappings: [new CommercialMappingVersionConfig(1, true, [new("sales_invoice", true, "1200", null), new("service_invoice", true, "1250", null)])]);
        var r = Run(two, Tb(), Ar(OiHdr + "A1,C1,1200,2026-12-01,SYP,1000.50,1000.50\n"), Ap(), St());
        Assert.Single(Codes(r), "control_mapping_ambiguous");
        Assert.DoesNotContain("party_control_account_mismatch", Codes(r));
        var none = Config(mappings: [Mapping("1200", current: false)]);
        var r2 = Run(none, Tb(), Ar(), Ap(), St());
        Assert.Single(Codes(r2), "control_mapping_missing");
        Assert.False(r2.Passed);
        // a document type that creates no receivable never joins the candidate set
        var notRec = Config(mappings: [new CommercialMappingVersionConfig(1, true, [new("sales_invoice", true, "1200", null), new("quote", false, "1250", null)])]);
        Assert.Single(PartyControlBinding.ReceivableCandidates(notRec), "1200");
        Assert.True(Run(notRec, Tb(), Ar(), Ap(), St()).Passed);
    }

    [Fact]
    public void Receivable_check_is_silent_without_receivable_lines()
    {
        Assert.DoesNotContain("control_mapping_missing", Codes(Run(Config(mappings: []), Tb(Hdr + "T1,1100,,SYP,debit,1,1\nT2,3100,,SYP,credit,1,1\n"))));
    }

    // ---- reconciliation arithmetic and sign ----
    [Fact]
    public void A_party_customer_and_supplier_balance_are_never_netted()
    {
        var cfg = Config(r => { r.Add(new("C1", ControlPartyRole.Supplier, true, "2100")); return r; });
        var ar = Ar(); var ap = Ap(OiHdr + "P1,C1,2100,2026-12-01,SYP,300,300\n");
        var r = Run(cfg, Tb(), ar, ap, St());
        Assert.True(r.Passed, string.Join(",", Codes(r)));
        Assert.Equal(2, r.PartyTotals.Count(t => t.PartyCode == "C1"));
    }

    [Fact]
    public void Positive_payable_balance_is_abnormal_and_one_minor_unit_off_still_mismatches_exactly()
    {
        var tb = Tb(Hdr + "T1,2100,,SYP,debit,10,10\nT2,3100,,SYP,credit,10,10\n");
        Assert.Contains("control_balance_abnormal_sign", Codes(Run(Config(), tb)));
        var off = Run(Config(), Tb(), Ar(OiHdr + "A1,C1,1200,2026-12-01,SYP,1000.49,1000.49\n"), Ap(), St());
        Assert.Contains("control_balance_mismatch", Codes(off));
        Assert.Null(off.EvidenceDigest);
    }

    [Fact]
    public void Decimal_totals_are_exact_not_binary_float()
    {
        var lines = string.Concat(Enumerable.Range(1, 10).Select(i => $"A{i},C1,1200,2026-12-01,SYP,0.10,0.10\n"));
        var tb = Tb(Hdr + "T1,1200,,SYP,debit,1.00,1.00\nT2,3100,,SYP,credit,1.00,1.00\n");
        var r = Run(Config(), tb, Ar(OiHdr + lines));
        Assert.True(r.Passed, string.Join(",", Codes(r)));
        Assert.Equal(1.00m, r.PartyTotals.Single().FileBase);
    }

    // ---- no-file / misplaced / partial ----
    [Fact]
    public void Empty_analysis_and_misplaced_files_stay_refused_by_the_base_analysis()
    {
        Assert.Contains("analysis_empty", Codes(Run(Config(), null)));
        var payablesAsReceivables = Run(Config(), Tb(), Ap(), null);
        Assert.Contains("template_unknown", Codes(payablesAsReceivables));
        Assert.False(payablesAsReceivables.Passed);
    }

    [Fact]
    public void Subledgers_without_trial_balance_are_refused()
    {
        var r = Run(Config(), null, Ar());
        Assert.Contains("trial_balance_required", Codes(r));
    }

    // ---- property-style invariants ----
    [Fact]
    public void Result_is_independent_of_snapshot_list_order_and_repeatable()
    {
        var roles = new List<PartyRoleConfig> { new("C1", ControlPartyRole.Customer, true, "1200"), new("S1", ControlPartyRole.Supplier, true, "2100"), new("S2", ControlPartyRole.Supplier, false, "2200"),
            new("C2", ControlPartyRole.Customer, false, "1250") };
        var maps = new List<CommercialMappingVersionConfig> { Mapping("1200"), new(0, false, [new("a", true, "1250", "1400"), new("b", true, "1200", null)]) };
        var invs = new List<InventoryAccountingVersionConfig> { Inventory(obligation: "2300"), Inventory(current: false) };
        var rng = new Random(20261214);
        var baseline = Run(new ControlConfigurationSnapshot(roles, maps, invs), Tb(), Ar(), Ap(), St());
        for (var n = 0; n < 25; n++)
        {
            var again = Run(new ControlConfigurationSnapshot(roles.OrderBy(_ => rng.Next()), maps.OrderBy(_ => rng.Next()), invs.OrderBy(_ => rng.Next())), Tb(), Ar(), Ap(), St());
            Assert.Equal(baseline.Passed, again.Passed);
            Assert.Equal(baseline.Issues.Select(i => i.Issue), again.Issues.Select(i => i.Issue));
            Assert.Equal(baseline.PlanHash, again.PlanHash); Assert.Equal(baseline.EvidenceDigest, again.EvidenceDigest);
            Assert.Equal(baseline.Classifications, again.Classifications, (a, b) => a.AccountCode == b.AccountCode && a.Status == b.Status && a.Kinds.SequenceEqual(b.Kinds) && a.RegisterBoundReasons.SequenceEqual(b.RegisterBoundReasons));
        }
    }

    [Fact]
    public void Any_finding_withholds_hashes_and_the_control_map_never_holds_refused_accounts()
    {
        var rng = new Random(7);
        var accounts = new[] { "1200", "1250", "1400", "2100", "2200", "2300" };
        for (var n = 0; n < 60; n++)
        {
            var roles = new List<PartyRoleConfig>();
            for (var i = 0; i < rng.Next(0, 5); i++) roles.Add(new($"P{i}", rng.Next(2) == 0 ? ControlPartyRole.Customer : ControlPartyRole.Supplier, rng.Next(2) == 0, accounts[rng.Next(accounts.Length)]));
            var cheques = rng.Next(2) == 0 ? [new ChequePolicyVersionConfig(1, accounts[rng.Next(accounts.Length)], null, null)] : Array.Empty<ChequePolicyVersionConfig>();
            var cfg = new ControlConfigurationSnapshot(roles, [Mapping(accounts[rng.Next(accounts.Length)])], [Inventory(obligation: accounts[rng.Next(accounts.Length)])], cheques);
            var c = ControlAccountClassifier.Build(cfg, Refs().ItemInventoryAccount);
            foreach (var a in c.All.Where(x => x.Status is ControlAccountStatus.Conflicting or ControlAccountStatus.RegisterBound)) Assert.False(c.ControlMap.ContainsKey(a.AccountCode));
            foreach (var a in c.All.Where(x => x.Status == ControlAccountStatus.Classified)) Assert.Single(a.Kinds);
            var r = Run(cfg, Tb(), Ar(), Ap(), St());
            if (!r.Passed) { Assert.Null(r.PlanHash); Assert.Null(r.EvidenceDigest); } else { Assert.NotNull(r.PlanHash); Assert.Empty(r.Issues); }
        }
    }

    [Fact]
    public void Analysis_is_read_only_pure_code_with_no_database_or_permission_surface()
    {
        // the M2b analysis types take no connection, no service and no clock: constructing and running them needs nothing but values
        var t = typeof(ControlAnalysisService);
        Assert.All(t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Where(m => m.DeclaringType == t),
            m => Assert.DoesNotContain(m.GetParameters(), p => p.ParameterType.Namespace?.StartsWith("Npgsql", StringComparison.Ordinal) == true || p.ParameterType == typeof(CancellationToken)));
        Assert.False(Run(Config(), Tb(), Ar(), Ap(), St()).ApplyAuthorized);
    }
}
