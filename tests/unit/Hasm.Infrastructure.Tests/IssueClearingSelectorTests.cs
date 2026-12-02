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
    private const string Unreadable = "cogs_issue_source_unreadable";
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
    [InlineData(true, "none", Changed)]      // issue debited KC / pass-through: a revenue event without any C is refused, never skipped
    [InlineData(true, "H", Changed)]         // C equal to the recorded holder: nothing to clear
    [InlineData(true, "X", null)]
    [InlineData(false, "none", null)]        // issue_on_company_k: no obligation
    [InlineData(false, "H", null)]
    [InlineData(false, "X", null)]
    public void Obligation_follows_the_recorded_issue(bool reclass, string c, string? expected)
    {
        Guid? cg = c == "none" ? null : c == "H" ? H : X;
        Assert.Equal(expected, IssueClearingJudges.JudgeObligation(reclass, H, cg));
    }

    [Fact]
    public void Obligation_rejects_empty_ids() { Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeObligation(true, Guid.Empty, X)); Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeObligation(true, H, Guid.Empty)); }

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
    private static ClearingAccountInput In(ClearingAccountFacts? f, Guid[]? inv = null, Guid[]? cogs = null, string? baseCur = "USD", Guid? kc = null)
        => new(kc ?? KC, f, baseCur, inv ?? [], cogs ?? []);

    [Fact]
    public void KClass_valid_account_and_unset_KC()
    {
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good())).IsValid);
        Assert.True(IssueClearingJudges.JudgeClearingAccount(new(null, null, "USD", [], [])).IsValid);   // KC not set: nothing to judge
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
        Assert.True(IssueClearingJudges.JudgeClearingAccount(In(Good(), inv: [H], cogs: [X])).IsValid);   // other accounts in the sets do not matter
    }

    [Fact]
    public void KClass_has_no_constraint_on_the_company_counter()
    {
        // the rule has no input for K at all: an expense, group or inactive company counter is never judged here
        var props = typeof(ClearingAccountInput).GetProperties().Select(p => p.Name).Order().ToList();
        Assert.Equal(["BaseCurrencyCode", "CogsAccountIds", "CommercialCounterId", "Facts", "InventoryAccountIds"], props);
    }

    [Fact]
    public void KClass_exhaustive_against_an_independent_oracle()
    {
        var n = 0;
        foreach (var type in Enum.GetValues<AccountType>())
        foreach (var group in new[] { false, true }) foreach (var active in new[] { false, true })
        foreach (var policy in Enum.GetValues<AccountCurrencyPolicy>()) foreach (var cur in new[] { "USD", "EUR", null })
        foreach (var inInv in new[] { false, true }) foreach (var inCogs in new[] { false, true })
        {
            var r = IssueClearingJudges.JudgeClearingAccount(In(Good() with { Type = type, IsGroup = group, IsActive = active, CurrencyPolicy = policy, CurrencyCode = cur }, inv: inInv ? [KC] : [H], cogs: inCogs ? [KC] : [X]));
            var expected = new List<ClearingAccountViolation>();
            if (group) expected.Add(ClearingAccountViolation.NotPostable);
            if (!active) expected.Add(ClearingAccountViolation.Inactive);
            if (type != AccountType.Asset) expected.Add(ClearingAccountViolation.NotAsset);
            if (policy == AccountCurrencyPolicy.Specific && cur != "USD") expected.Add(ClearingAccountViolation.CurrencyNotBase);
            if (inInv) expected.Add(ClearingAccountViolation.IsInventoryAccount);
            if (inCogs) expected.Add(ClearingAccountViolation.EqualsCogsAccount);
            Assert.Equal(expected, r.Violations);
            Assert.Equal(expected.Count == 0, r.IsValid);
            n++;
        }
        Assert.Equal(5 * 2 * 2 * 3 * 3 * 2 * 2, n);
    }

    [Fact]
    public void KClass_rejects_malformed_input()
    {
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(null!));
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(new(KC, Good(), "USD", null!, [])));
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.JudgeClearingAccount(new(KC, Good(), "USD", [], null!)));
        Assert.Throws<ArgumentException>(() => IssueClearingJudges.JudgeClearingAccount(new(Guid.Empty, Good(), "USD", [], [])));
    }

    // ---------- legacy-line reader rule ----------
    public static IEnumerable<object[]> ReaderTable() =>
    [
        // row?, rowReclass, marker, journalDebit?, provisional, expected
        [false, false, false, true,  false, "ok:legacy:J:none"],      // issued before the recorded-line table: issue_on_company_k, H from the issue journal
        [false, false, false, true,  true,  "ok:legacy:J:none"],      // no reclass is read, so the provisional variant is irrelevant
        [false, false, false, false, false, "refuse"],                // legacy line whose issue journal is unreadable
        [false, false, true,  true,  false, "refuse"],                // missing row AFTER the table: inconsistency
        [false, false, true,  false, false, "refuse"],
        [true,  true,  true,  true,  false, "ok:recorded:R:reclass"],
        [true,  false, true,  true,  false, "ok:recorded:R:none"],
        [true,  false, true,  false, false, "ok:recorded:R:none"],    // the holder comes from the row, not from the journal
        [true,  true,  true,  true,  true,  "refuse"],                // provisional value on a reclass-required line (C1)
        [true,  false, true,  true,  true,  "ok:recorded:R:none"],
        [true,  true,  false, true,  false, "refuse"],                // a row without its marker cannot exist
        [true,  false, false, true,  false, "refuse"],
        [true,  false, false, false, false, "refuse"],
    ];

    private static readonly Guid R = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid J = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    [Theory]
    [MemberData(nameof(ReaderTable))]
    public void Reader_follows_the_hand_written_table(bool row, bool rowReclass, bool marker, bool journal, bool provisional, string expected)
    {
        var s = IssueClearingJudges.ReadIssueLine(new(row ? new RecordedIssueLine(R, rowReclass) : null, marker, journal ? J : null, provisional));
        var shown = s.IsRefused ? "refuse" : $"ok:{(s.Origin == IssueLineOrigin.Recorded ? "recorded" : "legacy")}:{(s.HolderAccountId == R ? "R" : s.HolderAccountId == J ? "J" : "?")}:{(s.ReclassRequired ? "reclass" : "none")}";
        Assert.Equal(expected, shown);
        if (s.IsRefused) { Assert.Equal(Unreadable, s.Refusal); Assert.Equal(Guid.Empty, s.HolderAccountId); }
        Assert.Equal(!s.IsRefused && !s.ReclassRequired, s.IssueOnCompanyK);
    }

    [Fact]
    public void Reader_table_is_complete_over_row_marker_and_journal_combinations()
    {
        // every (row, marker, journal) combination for non-provisional input has an expected row (the rows above), both ways
        var rows = ReaderTable().Where(r => !(bool)r[4]).Select(r => ((bool)r[0], (bool)r[2], (bool)r[3])).ToHashSet();
        foreach (var row in new[] { false, true }) foreach (var marker in new[] { false, true }) foreach (var j in new[] { false, true })
            Assert.Contains((row, marker, j), rows);
        Assert.Throws<ArgumentNullException>(() => IssueClearingJudges.ReadIssueLine(null!));
        Assert.Equal(Unreadable, IssueClearingJudges.ReadIssueLine(new(new RecordedIssueLine(Guid.Empty, false), true, J, false)).Refusal);
        Assert.Equal(Unreadable, IssueClearingJudges.ReadIssueLine(new(null, false, Guid.Empty, false)).Refusal);
    }

    [Fact]
    public void Reader_has_no_time_input_and_is_deterministic()
    {
        // the boundary is a database fact supplied by the caller: the facts record carries no timestamp of any kind
        Assert.DoesNotContain(typeof(IssueLineFacts).GetProperties(), p => p.PropertyType == typeof(DateTime) || p.PropertyType == typeof(DateTimeOffset) || p.PropertyType == typeof(DateOnly) || p.PropertyType == typeof(DateTime?) || p.PropertyType == typeof(DateTimeOffset?));
        var f = new IssueLineFacts(null, false, J, false);
        Assert.Equal(IssueClearingJudges.ReadIssueLine(f), IssueClearingJudges.ReadIssueLine(f));
    }

    // ---------- registries, flag, inertness ----------
    [Fact]
    public void Codes_reuse_the_single_definitions_and_the_two_new_codes_have_one_definition_each()
    {
        Assert.Equal(Timing, CommercialEffectReasons.CogsRevenueTimingUnproven);
        Assert.Equal(Unknown, CommercialEffectReasons.CogsIssueCounterUnknown);
        Assert.Equal(Changed, CogsClearingRefusals.AccountChanged);
        Assert.Equal(Inconsistent, CommercialAccountingEffectCodes.EffectInconsistent);
        Assert.Equal(Pairing, IssueClearingRefusals.PairingInconsistent);
        Assert.Equal(Unreadable, IssueClearingRefusals.IssueSourceUnreadable);
        var all = Sources();
        foreach (var code in new[] { Timing, Unknown, Changed, Inconsistent, Pairing, Unreadable })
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
        string[] symbols = ["IssueCounterSelector", "IssueClearingJudges", "IssueClearingRefusals", "IssueClearingChoice", "IssueSelectorInput", "ClearingShape", "CostHolderKind", "ClearingAccountViolation", "ClearingAccountFacts", "ClearingAccountInput", "ClearingAccountResult", "RecordedIssueLine", "IssueLineFacts", "IssueLineSource", "IssueLineOrigin", "CommercialClearingOptions"];
        foreach (var f in Sources().Where(f => !own.Contains(Rel(f))))
        {
            var text = File.ReadAllText(f);
            foreach (var s in symbols) Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{s}\b"), $"{Rel(f)} refers to {s}");
        }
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
