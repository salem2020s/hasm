using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d3-5a: the PURE issue-clearing selector and judges (no database, no wiring, nothing activated). The expected tables are written by hand from the design text (`docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md`, OQ-2, C1, C3, C4) and are NOT derived from the implementation.
/// </summary>
public class IssueClearingSelectorTests
{
    private static readonly Guid K = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid X = Guid.Parse("00000000-0000-0000-0000-0000000000c1");      // a COGS account that differs from K
    private static readonly Guid KC = Guid.Parse("00000000-0000-0000-0000-0000000000e1");     // the commercial counter
    private static readonly Guid H = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private const string Timing = "cogs_revenue_timing_unproven";
    private const string Changed = "cogs_account_changed";
    private const string Unknown = "cogs_issue_counter_unknown";
    private const string Pairing = "cogs_pairing_inconsistent";
    private const string Inconsistent = "accounting_effect_inconsistent";

    private static Guid? Acct(string s) => s switch { "none" => null, "K" => K, "X" => X, "KC" => KC, _ => throw new ArgumentException(s) };

    private static string Show(IssueClearingChoice c) => c.IsRefused ? "refuse:" + c.Refusal
        : (c.Holder == CostHolderKind.CompanyCounter ? "K" : "KC") + "/" + (c.ReclassRequired ? "reclass" : "none");

    // flag, shape, C, KC set?, expected. Hand-written from OQ-2: flag on, shape 1: KC only when C differs from K and KC set; C differs with KC unset = pass-through on K with reclass; equal or none = K, no reclass;
    // shape 2: only (C differs AND KC set) is allowed, everything else cogs_revenue_timing_unproven; unresolved shape: nothing reviewed, a COGS account is refused, no account stays on K; KC == C is cogs_account_changed.
    public static IEnumerable<object[]> Table()
    {
        foreach (var shape in new[] { "S1", "S2", "SU" })
        foreach (var c in new[] { "none", "K", "X", "KC" })
        foreach (var kcSet in new[] { false, true })
        {
            string on = (shape, c, kcSet) switch
            {
                ("S1", "none", _) => "K/none",
                ("S1", "K", _) => "K/none",
                ("S1", "X", false) => "K/reclass",
                ("S1", "X", true) => "KC/reclass",
                ("S1", "KC", false) => "K/reclass",
                ("S1", "KC", true) => "refuse:" + Changed,
                ("S2", "X", true) => "KC/reclass",
                ("S2", "KC", true) => "refuse:" + Changed,
                ("S2", _, _) => "refuse:" + Timing,
                ("SU", "none", _) => "K/none",
                ("SU", _, _) => "refuse:" + Timing,
                _ => throw new InvalidOperationException()
            };
            yield return [true, shape, c, kcSet, on];
            yield return [false, shape, c, kcSet, "K/none"];   // flag off: always the company counter, never a refusal
        }
    }

    private static ClearingShape Shape(string s) => s switch { "S1" => ClearingShape.Shape1, "S2" => ClearingShape.Shape2, _ => ClearingShape.Unresolved };

    [Theory]
    [MemberData(nameof(Table))]
    public void Selector_follows_the_hand_written_table(bool enabled, string shape, string c, bool kcSet, string expected)
    {
        var choice = IssueCounterSelector.Select(new(enabled, Shape(shape), Acct(c), K, kcSet ? KC : null));
        Assert.Equal(expected, Show(choice));
        if (!choice.IsRefused) Assert.Equal(choice.Holder == CostHolderKind.CommercialCounter ? KC : K, choice.HolderAccountId);
        Assert.Equal(choice.Holder == CostHolderKind.CompanyCounter && !choice.ReclassRequired && !choice.IsRefused, choice.IssueOnCompanyK);
    }

    [Fact]
    public void Table_is_complete_both_ways()
    {
        var rows = Table().ToList();
        Assert.Equal(2 * 3 * 4 * 2, rows.Count);                                       // every combination of flag, shape, C and KC-set is in the table
        Assert.Equal(rows.Count, rows.Select(r => (r[0], r[1], r[2], r[3])).Distinct().Count());
        // every outcome class is reachable and none is invented
        var outcomes = rows.Select(r => (string)r[4]).Distinct().Order().ToList();
        Assert.Equal(["K/none", "K/reclass", "KC/reclass", "refuse:" + Changed, "refuse:" + Timing], outcomes);
    }

    [Fact]
    public void Unknown_company_counter_is_refused_and_empty_or_undefined_input_throws()
    {
        foreach (var on in new[] { true, false })
            Assert.Equal(Unknown, IssueCounterSelector.Select(new(on, ClearingShape.Shape1, X, null, KC)).Refusal);
        Assert.Throws<ArgumentNullException>(() => IssueCounterSelector.Select(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => IssueCounterSelector.Select(new(true, (ClearingShape)9, X, K, KC)));
        Assert.Throws<ArgumentException>(() => IssueCounterSelector.Select(new(true, ClearingShape.Shape1, Guid.Empty, K, KC)));
        Assert.Throws<ArgumentException>(() => IssueCounterSelector.Select(new(true, ClearingShape.Shape1, X, Guid.Empty, KC)));
        Assert.Throws<ArgumentException>(() => IssueCounterSelector.Select(new(true, ClearingShape.Shape1, X, K, Guid.Empty)));
    }

    [Fact]
    public void Selector_is_deterministic_and_KC_is_chosen_only_when_C_differs_from_K_and_KC_is_set()
    {
        var ids = new Guid?[] { null, K, X, KC, H };
        foreach (var on in new[] { true, false })
        foreach (var shape in Enum.GetValues<ClearingShape>())
        foreach (var c in ids) foreach (var kc in ids)
        {
            var a = IssueCounterSelector.Select(new(on, shape, c, K, kc));
            Assert.Equal(a, IssueCounterSelector.Select(new(on, shape, c, K, kc)));
            if (a.Holder == CostHolderKind.CommercialCounter && !a.IsRefused) { Assert.True(on); Assert.NotNull(kc); Assert.NotNull(c); Assert.NotEqual(K, c); Assert.NotEqual(kc, c); Assert.Equal(kc, a.HolderAccountId); Assert.True(a.ReclassRequired); }
            if (!on) Assert.Equal(new IssueClearingChoice(K, CostHolderKind.CompanyCounter, false, null), a);
            if (!a.IsRefused && !a.ReclassRequired) Assert.Equal(K, a.HolderAccountId);   // no reclass: the cost stays on the company counter
        }
    }

    // ---------- obligation follows the issue ----------
    [Theory]
    [InlineData(true, "KC", "none", Changed)]    // issue debited KC: a revenue event without any C is refused, never skipped
    [InlineData(true, "KC", "K", Changed)]       // C equal to the company counter K is not a differing C: the cost would be reclassified Dr K / Cr KC
    [InlineData(true, "KC", "KC", Changed)]      // C equal to the recorded holder: nothing to clear
    [InlineData(true, "KC", "X", null)]
    [InlineData(true, "K", "none", Changed)]     // shape-1 pass-through (H = K)
    [InlineData(true, "K", "K", Changed)]
    [InlineData(true, "K", "X", null)]
    [InlineData(true, "K", "KC", null)]
    [InlineData(false, "K", "none", null)]       // issue_on_company_k: no obligation
    [InlineData(false, "K", "K", null)]
    [InlineData(false, "K", "X", null)]
    public void Obligation_follows_the_recorded_issue(bool reclass, string holder, string c, string? expected)
        => Assert.Equal(expected, IssueClearingJudges.JudgeObligation(reclass, Acct(holder)!.Value, K, Acct(c)));

    [Fact]
    public void Obligation_rejects_empty_ids()
    {
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeObligation(true, Guid.Empty, K, X));
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeObligation(true, H, Guid.Empty, X));
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeObligation(true, H, K, Guid.Empty));
    }

    // ---------- KC balance on a final line ----------
    [Theory]
    [InlineData(true, true, 0, null)]
    [InlineData(true, true, 0.01, Inconsistent)]       // a remainder on a final line blocks the close
    [InlineData(true, true, -0.01, Inconsistent)]
    [InlineData(true, false, 5, null)]                 // not final: a remainder is the normal shape-2 state
    [InlineData(true, false, 0, null)]
    [InlineData(true, false, -0.01, Inconsistent)]     // the holder credited beyond its issue (invariant C1)
    [InlineData(false, true, 100, null)]               // issue_on_company_k keeps its cost in K by design
    [InlineData(false, false, -3, null)]
    public void Final_line_balance(bool reclass, bool final, double balance, string? expected)
        => Assert.Equal(expected, IssueClearingJudges.JudgeFinalLineBalance(reclass, final, (decimal)balance));

    // ---------- pairing ----------
    [Theory]
    [InlineData("none", "none", null)]
    [InlineData("K", "K", null)]
    [InlineData("none", "K", null)]
    [InlineData("K", "none", null)]
    [InlineData("X", "X", null)]
    [InlineData("X", "KC", null)]                      // both differ: only the differing-ness is compared, never which account
    [InlineData("X", "none", Pairing)]
    [InlineData("none", "X", Pairing)]
    [InlineData("X", "K", Pairing)]
    [InlineData("K", "X", Pairing)]
    public void Pairing_table(string delivery, string invoice, string? expected)
        => Assert.Equal(expected, IssueClearingJudges.JudgePairing(Acct(delivery), Acct(invoice), K));

    [Fact]
    public void Pairing_with_unknown_K_is_refused_only_when_a_C_is_declared()
    {
        Assert.Null(IssueClearingJudges.JudgePairing(null, null, null));
        Assert.Equal(Unknown, IssueClearingJudges.JudgePairing(X, null, null));
        Assert.Equal(Unknown, IssueClearingJudges.JudgePairing(null, X, null));
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgePairing(Guid.Empty, null, K));
    }

    // ---------- K-class rule (KC): hand-written single-fault cases ----------
    private static ClearingAccountFacts Good() => new(KC, AccountType.Asset, false, true, AccountCurrencyPolicy.Base, null);
    private static ClearingAccountInput In(ClearingAccountFacts? f, Guid[]? inv = null, Guid[]? cogs = null, string? baseCur = "USD", Guid? kc = null, Guid? k = null, Guid[]? other = null)
        => new(kc ?? KC, f, baseCur, k ?? K, inv ?? [], other ?? [], cogs ?? []);

    [Fact]
    public void KClass_valid_account_and_unset_KC()
    {
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good())).IsValid);
        Assert.True(IssueClearingJudges.JudgeClearingAccount(new(null, null, "USD", K, [], [], [])).IsValid);   // KC not set: nothing to judge
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good() with { CurrencyPolicy = AccountCurrencyPolicy.Any })).IsValid);
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good() with { CurrencyPolicy = AccountCurrencyPolicy.Specific, CurrencyCode = "USD" })).IsValid);
    }

    [Fact]
    public void KClass_single_faults()
    {
        void Is(ClearingAccountViolation v, ClearingAccountInput i) => Assert.Equal([v], IssueClearingJudges.JudgeClearingAccount(i).Violations);
        Is(ClearingAccountViolation.NotFound, In(null));
        Is(ClearingAccountViolation.NotFound, In(Good() with { Id = H }));                  // facts of another account
        Is(ClearingAccountViolation.NotPostable, In(Good() with { IsGroup = true }));
        Is(ClearingAccountViolation.Inactive, In(Good() with { IsActive = false }));
        foreach (var t in new[] { AccountType.Liability, AccountType.Equity, AccountType.Revenue, AccountType.Expense }) Is(ClearingAccountViolation.NotAsset, In(Good() with { Type = t }));
        Is(ClearingAccountViolation.CurrencyNotBase, In(Good() with { CurrencyPolicy = AccountCurrencyPolicy.Specific, CurrencyCode = "EUR" }));
        Is(ClearingAccountViolation.CurrencyNotBase, In(Good() with { CurrencyPolicy = AccountCurrencyPolicy.Specific, CurrencyCode = null }));
        Is(ClearingAccountViolation.IsInventoryAccount, In(Good(), inv: [H, KC]));
        Is(ClearingAccountViolation.EqualsCogsAccount, In(Good(), cogs: [X, KC]));
        Is(ClearingAccountViolation.EqualsCompanyCounter, In(Good(), k: KC));
        Is(ClearingAccountViolation.EqualsVersionAccount, In(Good(), other: [H, KC]));   // e.g. the receipt counter of the version
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good(), inv: [H], cogs: [X], other: [H])).IsValid);   // other accounts in the sets do not matter
    }

    [Fact]
    public void KClass_has_no_constraint_on_the_company_counter()
    {
        // K enters only as an account KC must differ from: its own class, status and currency are never judged here (no input carries them)
        var props = typeof(ClearingAccountInput).GetProperties().Select(p => p.Name).Order().ToList();
        Assert.Equal(["BaseCurrencyCode", "CogsAccountIds", "CommercialCounterId", "CompanyCounterId", "Facts", "InventoryAccountIds", "OtherVersionAccountIds"], props);
    }

    [Fact]
    public void KClass_exhaustive_against_an_independent_oracle()
    {
        var n = 0;
        foreach (var type in Enum.GetValues<AccountType>())
        foreach (var group in new[] { false, true }) foreach (var active in new[] { false, true })
        foreach (var policy in Enum.GetValues<AccountCurrencyPolicy>()) foreach (var cur in new[] { "USD", "EUR", null })
        foreach (var inInv in new[] { false, true }) foreach (var inCogs in new[] { false, true }) foreach (var isK in new[] { false, true }) foreach (var inOther in new[] { false, true })
        {
            var r = IssueClearingJudges.JudgeClearingAccount(In(Good() with { Type = type, IsGroup = group, IsActive = active, CurrencyPolicy = policy, CurrencyCode = cur }, inv: inInv ? [KC] : [H], cogs: inCogs ? [KC] : [X], k: isK ? KC : K, other: inOther ? [KC] : [H]));
            var expected = new List<ClearingAccountViolation>();
            if (group) expected.Add(ClearingAccountViolation.NotPostable);
            if (!active) expected.Add(ClearingAccountViolation.Inactive);
            if (type != AccountType.Asset) expected.Add(ClearingAccountViolation.NotAsset);
            if (policy == AccountCurrencyPolicy.Specific && cur != "USD") expected.Add(ClearingAccountViolation.CurrencyNotBase);
            if (inInv) expected.Add(ClearingAccountViolation.IsInventoryAccount);
            if (inCogs) expected.Add(ClearingAccountViolation.EqualsCogsAccount);
            if (isK) expected.Add(ClearingAccountViolation.EqualsCompanyCounter);
            if (inOther) expected.Add(ClearingAccountViolation.EqualsVersionAccount);
            Assert.Equal(expected, r.Violations);
            Assert.Equal(expected.Count == 0, r.IsValid);
            n++;
        }
        Assert.Equal(5 * 2 * 2 * 3 * 3 * 2 * 2 * 2 * 2, n);
    }

    [Fact]
    public void KClass_rejects_malformed_input()
    {
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(null!));
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(new(KC, Good(), "USD", K, null!, [], [])));
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(new(KC, Good(), "USD", K, [], [], null!)));
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(new(KC, Good(), "USD", K, [], null!, [])));
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeClearingAccount(new(Guid.Empty, Good(), "USD", K, [], [], [])));
    }

    // ---------- registries, flag, inertness ----------
    [Fact]
    public void Codes_reuse_the_single_definitions_and_the_new_code_has_one_definition()
    {
        Assert.Equal(Timing, CommercialEffectReasons.CogsRevenueTimingUnproven);
        Assert.Equal(Unknown, CommercialEffectReasons.CogsIssueCounterUnknown);
        Assert.Equal(Changed, CogsClearingRefusals.AccountChanged);
        Assert.Equal(Inconsistent, CommercialAccountingEffectCodes.EffectInconsistent);
        Assert.Equal(Pairing, IssueClearingRefusals.PairingInconsistent);
        Assert.Equal("cogs_issue_source_unreadable", IssueClearingRefusals.IssueSourceUnreadable);
        Assert.Equal("issue_counter_override_invalid", IssueClearingRefusals.IssueCounterOverrideInvalid);
        var all = Sources();
        foreach (var code in new[] { Timing, Unknown, Changed, Inconsistent, Pairing, "cogs_issue_source_unreadable", "issue_counter_override_invalid" })
        {
            var defs = all.Where(f => File.ReadAllLines(f).Any(l => l.Contains("const string") && l.Contains($"\"{code}\""))).Select(Rel).ToList();
            Assert.Single(defs);
        }
        // no code literal of this slice appears outside its definition anywhere in the new files
        foreach (var f in NewFiles()) foreach (var code in new[] { Timing, Unknown, Changed, Inconsistent }) Assert.DoesNotContain($"\"{code}\"", File.ReadAllText(f));
        // the refusal sets of the judge and the planner are unchanged by this slice
        Assert.Equal(["cogs_revenue_timing_unproven", "cogs_issue_counter_unknown", "cogs_clearing_not_supported", "accounting_discount_account_missing", "commercial_event_input_invalid"], CommercialEffectReasons.Refusals.Select(x => x == CommercialEffectReasons.InputInvalid ? "commercial_event_input_invalid" : x));
    }

    [Fact]
    public void ClearingEnabled_defaults_false_and_production_composition_pins_it_false()
    {
        Assert.False(new CommercialClearingOptions().ClearingEnabled);
        Assert.False(CommercialClearingOptions.Production.ClearingEnabled);
        Assert.False(default(CommercialClearingOptions?)?.ClearingEnabled ?? false);
        Assert.Equal(new CommercialClearingOptions(false), CommercialClearingOptions.Production);
        // nothing in production source enables it, and no configuration file mentions it
        foreach (var f in Sources())
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotMatch(@"ClearingEnabled\s*[:=]\s*true", text);
            Assert.DoesNotMatch(@"new\s+CommercialClearingOptions\s*\(\s*(ClearingEnabled\s*:\s*)?true", text);
            Assert.DoesNotMatch(@"ClearingEnabled\s*=\s*true", text);
        }
        foreach (var f in Directory.GetFiles(BackendRoot(), "*.json", SearchOption.AllDirectories).Where(f => !IsBuildOutput(f))) Assert.DoesNotContain("ClearingEnabled", File.ReadAllText(f));
    }

    [Fact]
    public void New_classes_are_inert_pure_and_referenced_by_nothing_else()
    {
        var own = NewFiles().Select(Rel).ToHashSet();
        Assert.Equal(["Hasm.Infrastructure/CommercialAccounting/CommercialClearingOptions.cs", "Hasm.Infrastructure/CommercialAccounting/IssueClearingSelector.cs"], own.Order().ToList());
        string[] symbols = ["IssueCounterSelector", "IssueClearingJudges", "IssueClearingRefusals", "IssueClearingChoice", "IssueSelectorInput", "ClearingShape", "CostHolderKind", "ClearingAccountViolation", "ClearingAccountFacts", "ClearingAccountInput", "ClearingAccountResult", "CommercialClearingOptions"];
        // S4d3-5b: StockPosting.cs is the ONE permitted referrer (the dormant issue-counter override of the posting): it may use exactly these four symbols and never the selector, the flag or the choice
        const string StockPostingFile = "Hasm.Infrastructure/Inventory/StockPosting.cs";
        string[] stockPostingMayUse = ["IssueClearingRefusals", "IssueClearingJudges", "ClearingAccountFacts", "ClearingAccountInput"];
        // S4d3-5d: InventoryAccounting.cs is the SECOND permitted referrer (the KC service check, the flag and the pairing check of the inventory accounting version): it may use exactly these symbols and never the selector, the choice or the shape
        const string InventoryAccountingFile = "Hasm.Infrastructure/Inventory/InventoryAccounting.cs";
        string[] inventoryAccountingMayUse = ["IssueClearingJudges", "ClearingAccountFacts", "ClearingAccountInput", "ClearingAccountViolation", "CommercialClearingOptions"];
        // S4d3-5d: the API registration may name the options type ONLY to pass the PRODUCTION value (never a constructed one), so production can never enable the clearing
        const string ApiRegistrationFile = "Hasm.Api/Company/InventoryAccountingEndpoints.cs";
        // S4d3-5e: the commercial outbound effects and the issue line record writer are the THIRD and FOURTH permitted referrers (the always-on writer calls the selector with the flag from its own options; production passes none, so the flag stays false):
        // the effect may use the selector and its input, choice, holder kind, shape and the options type; the record WRITER file may use the selector (flag off), its input, choice and the shape. Nothing else may.
        string[] outboundEffectFiles = ["Hasm.Infrastructure/Commercial/CommercialDirectOutboundEffect.cs", "Hasm.Infrastructure/Commercial/CommercialSeparateOutboundEffect.cs"];
        string[] outboundEffectMayUse = ["IssueCounterSelector", "IssueSelectorInput", "IssueClearingChoice", "CostHolderKind", "ClearingShape", "CommercialClearingOptions"];
        const string IssueLineRecordFile = "Hasm.Infrastructure/CommercialAccounting/IssueLineRecordWriter.cs";
        string[] issueLineRecordMayUse = ["IssueCounterSelector", "IssueSelectorInput", "IssueClearingChoice", "ClearingShape"];
        // S4d3-3: the pure effect-time judge file is the FIFTH permitted referrer: it composes the 5a judges and reuses the account facts and refusal vocabulary; it may NOT use the selector, the choice, the shape-selection input or the options type
        const string EffectJudgeFile = "Hasm.Infrastructure/CommercialAccounting/CogsClearingEffectJudge.cs";
        string[] effectJudgeMayUse = ["IssueClearingJudges", "IssueClearingRefusals", "ClearingAccountFacts", "ClearingAccountInput", "ClearingAccountViolation", "ClearingShape", "CostHolderKind"];
        // S4d3-5h: the shape-1 reclass effect file (exact path) may name the holder kind, the account facts type (carried to the judge) and the options type (the activation flag, constructor parameter); nothing else of the selector family
        const string CogsReclassEffectFile = "Hasm.Infrastructure/CommercialAccounting/CommercialCogsReclassEffect.cs";
        string[] cogsReclassEffectMayUse = ["CostHolderKind", "ClearingAccountFacts", "CommercialClearingOptions"];
        // S4d3-5j (D-473): the manual re-creation service (exact path) takes the options type as its fail-closed activation flag (like the 5h effect); its API composition file passes the registered instance. Nothing else of the selector family.
        const string RecreateServiceFile = "Hasm.Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs";
        const string RecreateComposeFile = "Hasm.Api/Company/CommercialAccountingEndpoints.cs";
        foreach (var f in Sources().Where(f => !own.Contains(Rel(f))))
        {
            var text = File.ReadAllText(f);
            if (Rel(f) == ApiRegistrationFile)
            {
                // the EXACT registration expressions, comments stripped: the only mentions of the type are these two lines, so no other expression (a constructed value, GetService fallbacks) can slip in
                var code = System.Text.RegularExpressions.Regex.Replace(text, @"//[^\r\n]*", "");
                Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(code, @"services\.AddSingleton\(CommercialClearingOptions\.Production\);").Count);
                Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(code, @"sp\.GetRequiredService<CommercialClearingOptions>\(\)").Count);
                Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(code, @"\bCommercialClearingOptions\b").Count);   // exactly the registration and its one resolution
            }
            foreach (var s in symbols)
            {
                if (Rel(f) == StockPostingFile && stockPostingMayUse.Contains(s)) continue;
                if (Rel(f) == InventoryAccountingFile && inventoryAccountingMayUse.Contains(s)) continue;
                if (Rel(f) == ApiRegistrationFile && s == "CommercialClearingOptions") continue;
                if (outboundEffectFiles.Contains(Rel(f)) && outboundEffectMayUse.Contains(s)) continue;
                if (Rel(f) == IssueLineRecordFile && issueLineRecordMayUse.Contains(s)) continue;
                if (Rel(f) == EffectJudgeFile && effectJudgeMayUse.Contains(s)) continue;
                if (Rel(f) == CogsReclassEffectFile && cogsReclassEffectMayUse.Contains(s)) continue;
                if ((Rel(f) == RecreateServiceFile || Rel(f) == RecreateComposeFile) && s == "CommercialClearingOptions") continue;
                if (Rel(f) == RecreateServiceFile && s == "ClearingAccountFacts") continue;   // the recorded-C decorator builds the account facts the shared judge needs (review H-1)
                Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{s}\b"), $"{Rel(f)} refers to {s}");
            }
        }
        Assert.DoesNotContain("ClearingEnabled", File.ReadAllText(Sources().Single(f => Rel(f) == StockPostingFile)));
        foreach (var f in NewFiles())
        {
            var text = File.ReadAllText(f);
            foreach (var banned in new[] { "System.IO", "DateTime", "DateOnly", "TimeProvider", "Npgsql", "SELECT ", "INSERT ", "UPDATE ", "DELETE ", "Random", "async ", "await ", "Environment.", "static readonly Dictionary", "HttpClient", "IServiceCollection" }) Assert.DoesNotContain(banned, text);
        }
    }

    // ---------- helpers ----------
    private static string BackendRoot() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent; return Path.Combine(d!.FullName, "src", "backend"); }
    private static bool IsBuildOutput(string f) { var sep = Path.DirectorySeparatorChar; return f.Contains($"{sep}obj{sep}") || f.Contains($"{sep}bin{sep}"); }
    private static List<string> Sources() => Directory.GetFiles(BackendRoot(), "*.cs", SearchOption.AllDirectories).Where(f => !IsBuildOutput(f)).ToList();
    private static string Rel(string f) => Path.GetRelativePath(BackendRoot(), f).Replace('\\', '/');
    private static List<string> NewFiles() => Sources().Where(f => Rel(f) is "Hasm.Infrastructure/CommercialAccounting/IssueClearingSelector.cs" or "Hasm.Infrastructure/CommercialAccounting/CommercialClearingOptions.cs").ToList();
}
