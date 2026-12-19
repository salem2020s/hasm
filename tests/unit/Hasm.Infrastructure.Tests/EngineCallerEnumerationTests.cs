using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.8C S2.0, CT27 / T13 (design 5.2): the callers of the costing engine are enumerated from the real source (not assumed). Every caller keeps the engine's default refusal of tracked items
/// because no source file under src/backend sets the explicit opt-in; a NEW caller (landed cost, revaluation, conversion, S2 posting) fails the first test until it is classified here and
/// its refusal (or, for an S2 path, its complete tracking) is reviewed.
/// </summary>
public class EngineCallerEnumerationTests
{
    // Real callers of the engine's entry points (receipt, issue, transfer, reversal requests and the position lock helper), re-grepped in S2.0 (review L2 list of the plan; the reversal file is part of StockPosting).
    private static readonly string[] ExpectedEntryCallers =
    [
        "Inventory/NegativeStock.cs",
        "Inventory/Reservations/SqlReservationResolutionStore.cs",   // INERT Q-R7 resolution store: only takes the position lock (default refusal of tracked items kept; trackedItemsAccepted never set), posts nothing itself
        "Inventory/Reservations/SqlReservationStore.cs",             // INERT M-RES-01 store (migration 0078): ONLY the position lock helper (LockPositionsInWorkAsync), no receipt/issue/transfer/reversal request, no opt-in; see LockOnlyCallers
        "Inventory/StockAdjustment.cs", "Inventory/StockPosting.cs", "Inventory/StockPosting.Negative.cs", "Inventory/StockPosting.Reversal.cs",
    ];

    // The plan's list also names these; they only MIRROR the engine (derive or read its figures) and never call an entry point. They refuse tracked items by their own checks. If one starts calling the engine it must move to the list above.
    private static readonly string[] Mirrors = ["Costing/CostReplay.cs", "Costing/EpochContent.cs", "Costing/CostFlowSnapshot.Source.cs"];

    /// <summary>
    /// N-6 (review M-2): the reservation stores may be listed as entry callers ONLY because they use nothing but the position-lock helper, called in EXACTLY the reviewed shape. The scan pins: the <c>using</c> lines (alias redirect of R), every
    /// reference of the lock helper is the call <c>costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct)</c> with exactly three arguments (a fourth positional or any named argument fails), the costing service is referenced nowhere else,
    /// no costing entry method name appears as an identifier (method group, target-typed new), no request type, no tracked-item opt-in in any case, no journal API, and every SQL write (INSERT/UPDATE/DELETE/MERGE/TRUNCATE, any case, comments and concatenation normalised)
    /// targets one of the file's own reservation tables.
    /// </summary>
    internal static readonly Dictionary<string, (string[] Usings, string[] Targets, string[] Physical, string[] Functions)> LockOnly = new()
    {
        ["Inventory/Reservations/SqlReservationResolutionStore.cs"] = (["using Hasm.Infrastructure.Audit;", "using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Costing;", "using Npgsql;"],
            ["{RqTable}", "{ItTable}", "{ApTable}", "{R}"], ["t_fe5696fa", "t_1006366a", "t_bb064b99"], []),
        ["Inventory/Reservations/SqlReservationStore.cs"] = ([
            "using Hasm.Infrastructure.Audit;", "using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Costing;", "using Npgsql;",
            "using NG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockGuard;", "using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;", "using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;"],
            ["{R.Table}"], [], []),
    };
    internal static string[] LockOnlyCallers => [.. LockOnly.Keys];

    internal static IReadOnlyList<string> LockOnlyProblems(string rel, string text)
    {
        var (usings, targets, physical, _) = LockOnly[rel];
        var p = new List<string>();
        var code = GuardScan.CodeNoStrings(text); var lexed = GuardScan.Lex(text);
        var both = new[] { code, lexed.Code };                       // union: the literal-blanked view AND the literal-keeping view (a lexer desync can only hide text from one of them)
        bool Any(string re) => both.Any(v => Regex.IsMatch(v, re));
        if (lexed.Literals.Any(l => l.RawString)) p.Add("raw string literal (not analysed)");
        if (lexed.Directives.Count > 0) p.Add("preprocessor directive (opaque to the lexer; refused in guarded files)");
        if (!GuardScan.UsingLines(text).SequenceEqual(usings)) p.Add("using lines differ");
        var calls = GuardScan.Calls(text, "LockPositionsInWorkAsync");
        if (calls.Count != 1 || calls[0] is null || !calls[0]!.SequenceEqual(["w", "[(itemId, warehouseId)]", "ct"])) p.Add("lock call shape");
        if (Regex.Matches(code, @"\bcosting\b").Count != 2 || !Regex.IsMatch(code, @"InventoryCostingService costing\b") || !Regex.IsMatch(code, @"costing\.LockPositionsInWorkAsync\(")) p.Add("costing referenced outside the one lock call");
        if (Regex.Matches(code, @"\bInventoryCostingService\b").Count != 1) p.Add("costing service type referenced more than once");
        if (Any(@"\b(ReceiveAsync|IssueAsync|TransferAsync|ReverseAsync|RunAsync|PostAsync)\b")) p.Add("costing entry method name");
        if (Any(@"\bCosting\w*Request\b|\bCostingResult\b")) p.Add("costing request or result type");
        if (Any(@"(?i)trackedItemsAccepted|trackedAccepted")) p.Add("tracked-item opt-in");
        if (Any(@"\bJournal\w*(Service|Entry|Posting)\w*\b|\bLedgerPosting|IReservationReversalPoster")) p.Add("journal api");
        if (GuardScan.Views(text).Any(v => GuardScan.CopyApi.IsMatch(v))) p.Add("copy api");
        if (lexed.IdentifierEscapes > 0 || lexed.FormatChars > 0) p.Add("unicode escape or invisible format character in an identifier");
        if (Any(@"\bpartial\b")) p.Add("partial class");
        if (rel.EndsWith("SqlReservationResolutionStore.cs", StringComparison.Ordinal) && Regex.Matches(code, @"private const string R = SqlReservedStockReader\.Table;").Count != 1) p.Add("table constant R is not the pinned reservation table");
        p.AddRange(GuardScan.ForeignWrites(text, targets).Select(w => "write " + w));
        p.AddRange(GuardScan.PhysicalNames(text, physical).Select(n => "physical " + n));
        return p;
    }

    [Fact]
    public void The_lock_only_reservation_stores_reach_no_posting_entry_and_the_scan_catches_an_injected_one()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        foreach (var rel in LockOnlyCallers)
        {
            var text = File.ReadAllText(Path.Combine(infra, rel));
            Assert.Empty(LockOnlyProblems(rel, text));
            var lockCall = rel.EndsWith("ResolutionStore.cs", StringComparison.Ordinal) ? "await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct);" : "(await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct))";
            Assert.Contains(lockCall, text);
            var mutants = new Dictionary<string, string>
            {
                ["positional 4th argument"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, true"),
                ["named 4th argument"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, trackedItemsAccepted: true"),
                ["second lock call"] = text + "\n// x\nvar z = costing.LockPositionsInWorkAsync(w, [], ct);",
                ["method group"] = text + "\nvar g = costing.ReceiveAsync;",
                ["target-typed new"] = text + "\nCostingReceiptRequest r = new(a, b);",
                ["issue call"] = text + "\nawait costing.IssueAsync(w, a, r, ct);",
                ["costing alias"] = text + "\nvar c2 = costing;",
                ["opt-in any case"] = text + "\nvar x = TRACKEDITEMSACCEPTED;",
                ["journal api"] = text + "\nvar j = new JournalService();",
                ["lowercase insert"] = text + "\nvar q = \"insert into t_85678713 (a) values (1)\";",
                ["uppercase physical insert"] = text + "\nvar q = \"INSERT INTO T_85678713 (a)\";",
                ["concatenated insert"] = text + "\nvar q = \"INSERT \" + \"INTO {JE.Table} (a)\";",
                ["comment-split insert"] = text + "\nvar q = \"INSERT/**/INTO {JE.Table} (a)\";",
                ["foreign update"] = text + "\nvar q = $\"UPDATE {JE.Table} SET a = 1\";",
                ["foreign delete"] = text + "\nvar q = $\"DELETE FROM {JE.Table}\";",
                ["slash-star strings around issue"] = text + "\nvar a = \"/*\"; await costing.IssueAsync(w, a, r, ct); var b = \"*/\";",
                ["slash-slash string then issue"] = text + "\nvar u = \"//\"; await costing.IssueAsync(w, actor, new CostingIssueRequest(i, q), ct);",
                ["slash-slash string then 4th arg"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, true").Replace("// ", "// "),
                ["escaped newline after --"] = text + "\nvar q = $\"SELECT 1 --\\nUPDATE {PO.Table} SET a = 1\";",
                ["target-typed new issue"] = text + "\nawait costing.IssueAsync(w, a, new(i, wh, q), ct);",
                ["alias shadow R"] = text.Replace("using Npgsql;", "using Npgsql;\nusing R = global::Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;"),
                ["alias after namespace"] = text + "\nnamespace Q; using R = A.B;",
                ["copy"] = text + "\nvar q = \"COPY {PO.Table} FROM STDIN\"; var w = conn.BeginBinaryImport(q);",
                ["unicode escape"] = text + "\nvar j = new Jour\\u006EalService();",
                ["partial"] = text.Replace("public sealed class", "public sealed partial class"),
                ["nested hole then issue"] = text + "\nvar s = $\"{\"//\"}\"; await costing.IssueAsync(w, a, new(i), ct);",
                ["nested hole block comment around write"] = text + "\nvar s = $\"{\"/*\"}\"; var q = \"insert into {JE.Table} (a)\"; var t = $\"{\"*/\"}\";",
                ["nested hole then 4th arg"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, trackedItemsAccepted: true") + "\nvar s = $@\"{\"//\"}\";",
                ["decrement then comment-split write"] = text + "\nx--; var q = $\"INSERT/**/INTO {PO.Table} (a)\";",
                ["verbatim identifier alias"] = text.Replace("using Npgsql;", "using Npgsql;\nusing @R = global::Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;"),
                ["char quote then issue"] = text + "\nvar c = '\"'; await costing.IssueAsync(w, a, r, ct);",
                ["region quote hides issue"] = text + "\n#region \"\nawait costing.IssueAsync(w, a, new(i), ct);\n#endregion \"",
                ["verbatim quote desync"] = text + "\nvar a = @\"\"\"\"; await costing.IssueAsync(w, a, new(i), ct); var b = \"x\";",
                ["generic lock call"] = text.Replace("costing.LockPositionsInWorkAsync(w,", "costing.LockPositionsInWorkAsync<int>(w,"),
                ["soft hyphen in a costing entry name"] = text + "\nawait costing.Issue\u00ADAsync(w, a, r, ct);",
                ["escaped soft hyphen"] = text + "\nawait costing.Issue\\u00ADAsync(w, a, r, ct);",
                ["word joiner in the opt-in"] = text + "\nvar tracked\u2060Accepted = true;",
                ["escaped identifier"] = text + "\nvar j = new Journal\\u0053ervice();",
                ["merge"] = text + "\nvar q = $\"MERGE INTO {JE.Table} USING x ON true\";",
                ["truncate"] = text + "\nvar q = $\"TRUNCATE {JE.Table}\";",
                ["alias redirect"] = text.Replace("using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;", "using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;") + (rel.EndsWith("ResolutionStore.cs", StringComparison.Ordinal) ? "\nusing R = X.Y;" : ""),
            };
            foreach (var (name, mutant) in mutants) { Assert.NotEqual(text, mutant); Assert.True(LockOnlyProblems(rel, mutant).Count > 0, $"{rel}: {name}"); }
        }
    }

    /// <summary>N-6 (review M-6a): a caller is also a file that names <c>InventoryCostingService</c> and uses an entry method name (receipt, issue, transfer, reversal), whatever the request expression is (target-typed <c>new(...)</c> names no request type).</summary>
    internal static bool IsEntryCaller(string text)
    {
        var lexed = GuardScan.Lex(text);
        if (lexed.IdentifierEscapes > 0 || lexed.FormatChars > 0) return true;                       // fail closed: an escaped or invisibly padded identifier is how a name check is bypassed
        if (lexed.Directives.Any(d => d.Contains('"') || d.Contains('\''))) return true;           // fail closed: a quote in a directive is how a lexer is desynchronised
        return new[] { lexed.Bare, lexed.Code }.Any(code => Regex.IsMatch(code, EntryPattern) || (Regex.IsMatch(code, @"\bInventoryCostingService\b") && Regex.IsMatch(code, @"\b(ReceiveAsync|IssueAsync|TransferAsync|ReverseAsync)\b")));
    }

    [Fact]
    public void A_target_typed_new_engine_call_in_a_new_file_is_enumerated_as_a_caller()
    {
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { async Task M(W w) => await costing.IssueAsync(w, a, new(i, wh, q), ct); }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService c) { object M() => c.ReceiveAsync; }"));
        Assert.False(IsEntryCaller("class A { async Task M() => await other.IssueAsync(1); }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { async Task M() => await costing.Issue\u00ADAsync(w, a, new(i), ct); }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { async Task M() => await costing.Issue\\u00ADAsync(w, a, new(i), ct); }"));
        Assert.True(IsEntryCaller("class A(Inventory\u200DCostingService costing) { async Task M() => await costing.IssueAsync(w, a, new(i), ct); }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { async Task M() => await costing.\\u0049ssueAsync(w, a, new(i), ct); }"));
        Assert.True(IsEntryCaller("class A(\\u0049nventoryCostingService costing) { async Task M() => await costing.IssueAsync(w, a, new(i), ct); }"));
        Assert.False(IsEntryCaller("class A(InventoryCostingService costing) { /* costing.IssueAsync */ }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { var s = $\"{\"/*\"}\"; await costing.IssueAsync(w, a, new(i), ct); var t = $\"{\"*/\"}\"; }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) {\n#region \"\nawait costing.IssueAsync(w, a, new(i), ct);\n#endregion \"\n}"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { var a = @\"\"\"\"; await costing.IssueAsync(w, a, new(i), ct); var b = \"x\"; }"));
        Assert.True(IsEntryCaller("class A(InventoryCostingService costing) { var c = '\"'; await costing.ReceiveAsync(w, a, new(i), ct); }"));
    }

    private const string EntryPattern = @"\bLockPositionsInWorkAsync\b|\bCosting(Receipt|Issue|Transfer|Reversal)Request\b";

    private static string Backend()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "src", "backend");
    }

    /// <summary>N-6 (review L-18): only the project-root <c>bin</c> and <c>obj</c> folders (<c>{backend}/{project}/bin|obj</c>) are outside the default compile glob; a <c>bin</c> or <c>obj</c> folder anywhere deeper IS compiled and is scanned.</summary>
    internal static bool IsProjectBuildOutput(string backend, string file)
    {
        var rel = Path.GetRelativePath(backend, file).Replace('\\', '/').Split('/');
        return rel.Length > 2 && (rel[1] == "bin" || rel[1] == "obj");
    }

    private static IEnumerable<string> Sources(string root) =>
        Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !IsProjectBuildOutput(Backend(), f));

    [Fact]
    public void The_engine_entry_callers_in_the_source_are_exactly_the_enumerated_list_and_the_mirrors_call_no_entry_point()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        var found = Sources(infra)
            .Select(f => Path.GetRelativePath(infra, f).Replace('\\', '/'))
            .Where(r => r != "Costing/InventoryCostingService.cs" && r != "Costing/CostingModel.cs")
            .Where(r => IsEntryCaller(File.ReadAllText(Path.Combine(infra, r))))
            .OrderBy(r => r, StringComparer.Ordinal).ToArray();
        Assert.Equal(ExpectedEntryCallers.OrderBy(r => r, StringComparer.Ordinal), found);
        foreach (var m in Mirrors) Assert.DoesNotMatch(EntryPattern, File.ReadAllText(Path.Combine(infra, m)));
    }

    [Fact]
    public void The_cost_flow_snapshot_refuses_a_tracked_item_by_its_own_check()
    {
        var snapshot = File.ReadAllText(Path.Combine(Backend(), "Hasm.Infrastructure", "Costing", "CostFlowSnapshot.cs"));
        Assert.Contains("r.GetBoolean(1) || r.GetBoolean(2) || r.GetBoolean(3)) throw Unsupported();", snapshot);
    }

    /// <summary>S2c/S2d (D-478, D-479): the stock POSTING (receipt, issue, transfer) is the only setter of the opt-in, and only from the set of tracked items of the document it writes complete tracking for (S2e adds its own entry here, reviewed).</summary>
    /// <summary>N-6 (review M-17): the setter scan runs over the lexer's DECODED code (comments removed, identifier escapes decoded, invisible format characters dropped), never over the raw file text.</summary>
    internal static bool SetsTrackedOptIn(string source) => Regex.IsMatch(GuardScan.CodeOnly(source), @"[Tt]rackedItemsAccepted\s*(:|=)\s*(true|[^f\s])");

    /// <summary>The files that legitimately mention the opt-in identifier: the request types, the engine, the wrapper parameter, and the two posting files (which are additionally pinned exactly below).</summary>
    internal static readonly string[] OptInFiles = ["Costing/CostingModel.cs", "Costing/InventoryCostingService.cs", "Inventory/StockPosting.Negative.cs", "Inventory/StockPosting.cs", "Inventory/StockPosting.Reversal.cs"];

    /// <summary>Positional index of the TrackedItemsAccepted constructor parameter of each request type (CostingModel.cs); a call with MORE arguments than the index passes it positionally.</summary>
    internal static readonly Dictionary<string, int> OptInPosition = new(StringComparer.Ordinal) { ["CostingIssueRequest"] = 5, ["CostingReceiptRequest"] = 6, ["CostingTransferRequest"] = 6, ["CostingReversalRequest"] = 5 };

    /// <summary>Reviewed wide target-typed <c>new(...)</c> sites (count per file): StockAdjustment.cs builds a <c>JournalLineInput</c> (nine arguments), not a costing request.</summary>
    internal static readonly Dictionary<string, int> TargetNewExempt = new(StringComparer.Ordinal) { ["Inventory/StockAdjustment.cs"] = 1 };

    /// <summary>
    /// N-6 (review M-19): FAIL-CLOSED opt-in guard for every backend file OUTSIDE the five that legitimately mention it. Any occurrence of the identifier (case-insensitive; named argument, <c>with</c> initializer, property read, local, parameter) is refused unless it is
    /// exactly the literal <c>false</c> as the whole value; any positional call of a request type with the opt-in position filled, and any target-typed <c>new(...)</c> with six or more arguments in a file that names a request type, is refused (an unparsable call site too).
    /// </summary>
    internal static IReadOnlyList<string> OptInProblems(string rel, string source)
    {
        var problems = new List<string>();
        if (rel is "Costing/CostingModel.cs" or "Costing/InventoryCostingService.cs") return problems;      // the request types and the engine itself (its reads are pinned by the engine tests)
        var lx = GuardScan.Lex(source);
        if (lx.IdentifierEscapes > 0 || lx.FormatChars > 0) problems.Add("identifier escape or invisible format character in code");
        var code = GuardScan.CodeOnly(source);
        var posting = PostingPins.TryGetValue(rel, out var pin);
        var sites = new List<string>(); var calls = new List<string>();
        foreach (Match m in Regex.Matches(code, @"(?i)trackedItemsAccepted"))
        {
            var tail = code[(m.Index + m.Length)..];
            if (posting) { var end = code.IndexOfAny([',', ';', ')'], m.Index); sites.Add(Regex.Replace(code[m.Index..(end < 0 ? code.Length : end)], @"\s+", " ")); continue; }
            if (!Regex.IsMatch(tail, @"^\s*(:|=)\s*false\s*(,|\)|\}|;)")) problems.Add("opt-in identifier not followed by the exact literal false: " + code.Substring(Math.Max(0, m.Index - 20), Math.Min(60, code.Length - Math.Max(0, m.Index - 20))).Replace('\n', ' '));
        }
        foreach (var (type, pos) in OptInPosition)
            foreach (var c in GuardScan.Calls(code, type))
            {
                if (c is null) { problems.Add("unparsable call of " + type); continue; }
                if (posting) calls.Add(type + ":" + c.Count); else if (c.Count > pos) problems.Add("positional opt-in call of " + type);
            }
        // (i) EVERY file: an argument of a costing entry call that contains a target-typed new(...) builds the request with no type name in the file (review M-20a); the literal-aware argument parser is GuardScan.CallSites
        foreach (var method in new[] { "IssueAsync", "ReceiveAsync", "TransferAsync", "ReverseAsync" })
            foreach (var c in GuardScan.CallSites(source, method))
                if (!c.IsDeclaration && (c.Args is null ? false : c.Args.Any(a => Regex.IsMatch(a, @"\bnew\s*\(")))) problems.Add("target-typed new(...) as (part of) an argument of " + method);
        // (ii) a file that names a request type: wide target-typed new(...) (literal-aware, review M-20b)
        var wide = OptInPosition.Keys.Any(t => Regex.IsMatch(code, @"\b" + t + @"\b")) ? WideTargetNews(source) : 0;
        if (posting)
        {
            if (!sites.Order(StringComparer.Ordinal).SequenceEqual(pin.Sites.Order(StringComparer.Ordinal))) problems.Add("opt-in identifier sites differ from the reviewed pins: " + string.Join(" | ", sites));
            if (!calls.Order(StringComparer.Ordinal).SequenceEqual(pin.Calls.Order(StringComparer.Ordinal))) problems.Add("request construction shapes differ from the reviewed pins: " + string.Join(" | ", calls));
            if (wide != pin.Wide) problems.Add($"target-typed new(...) with six or more arguments: {wide} found, {pin.Wide} reviewed");
        }
        else if (wide != TargetNewExempt.GetValueOrDefault(rel)) problems.Add($"target-typed new(...) with six or more arguments (or unbalanced): {wide} found, {TargetNewExempt.GetValueOrDefault(rel)} reviewed");
        return problems;
    }

    /// <summary>Count of target-typed <c>new(...)</c> with six or more top-level arguments (or unbalanced), literal-aware: text inside string and char literals is never code (review M-20).</summary>
    internal static int WideTargetNews(string source)
    {
        var x = GuardScan.Lex(source); var code = x.Code; var wide = 0;
        foreach (Match m in Regex.Matches(code, @"\bnew\s*\("))
        {
            if (x.InText[m.Index]) continue;
            int depth = 0, commas = 0; var closed = false;
            for (var i = m.Index + m.Length - 1; i < code.Length && !closed; i++)
            {
                if (x.InText[i]) continue;
                switch (code[i]) { case '(' or '[' or '{': depth++; break; case ')' or ']' or '}': if (--depth == 0) closed = true; break; case ',' when depth == 1: commas++; break; }
            }
            if (!closed || commas >= 5) wide++;
        }
        return wide;
    }

    /// <summary>
    /// N-6 (review L-17): the three posting files are pinned EXACTLY: every opt-in identifier site (text up to the next delimiter), every request construction (type:argument count) and the count of wide target-typed new(...); a hard-coded opt-in added there changes a pin.
    /// </summary>
    internal static readonly Dictionary<string, (string[] Sites, string[] Calls, int Wide)> PostingPins = new(StringComparer.Ordinal)
    {
        // two nine-argument JournalLineInput builders (not costing requests)
        ["Inventory/StockPosting.cs"] = (new[] { "TrackedItemsAccepted: trackedItems.Count > 0", "TrackedItemsAccepted: trackedItems.Count > 0", "TrackedItemsAccepted: trackedItems.Count > 0" }, new[] { "CostingIssueRequest:5", "CostingIssueRequest:5", "CostingReceiptRequest:5", "CostingReceiptRequest:6", "CostingTransferRequest:7" }, 2),
        ["Inventory/StockPosting.Negative.cs"] = (new[] { "trackedItemsAccepted = false", "trackedItemsAccepted" }, Array.Empty<string>(), 0),
        ["Inventory/StockPosting.Reversal.cs"] = (new[] { "TrackedItemsAccepted: tracked" }, new[] { "CostingReversalRequest:6" }, 0),
    };

    [Fact]
    public void Outside_the_five_opt_in_files_nothing_mentions_the_opt_in_except_the_literal_false()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        foreach (var f in Sources(Backend()))
        {
            var rel = Path.GetRelativePath(infra, f).Replace('\\', '/');
            { var ps = OptInProblems(rel, File.ReadAllText(f)); Assert.True(ps.Count == 0, rel + ": " + string.Join(" || ", ps)); }
        }
        foreach (var f in OptInFiles) Assert.True(File.Exists(Path.Combine(infra, f)), f);
        var sp = GuardScan.CodeOnly(File.ReadAllText(Path.Combine(infra, "Inventory/StockPosting.cs")));
        Assert.Equal(3, Regex.Matches(sp, @"(?i)trackedItemsAccepted").Count);                                    // exactly the three named arguments pinned below, no other mention
        var rv = GuardScan.CodeOnly(File.ReadAllText(Path.Combine(infra, "Inventory/StockPosting.Reversal.cs")));
        Assert.Equal(1, Regex.Matches(rv, @"(?i)trackedItemsAccepted").Count);
        var model = File.ReadAllText(Path.Combine(infra, "Costing/CostingModel.cs"));
        foreach (var (type, pos) in OptInPosition)                                                                 // the pinned positions match the real declarations
        {
            var d = Regex.Match(model, @"record " + type + @"\((.*)\)\s*(\{|;)");
            Assert.True(d.Success, type);
            var ps = d.Groups[1].Value; string prev; do { prev = ps; ps = Regex.Replace(ps, @"\([^()]*\)", "()"); } while (ps != prev);
            var parts = ps.Split(',');
            Assert.Equal(pos, Array.FindIndex(parts, x => x.Contains("TrackedItemsAccepted")));
        }
        // permanent forms: every one must be refused
        foreach (var form in new[]
        {
            "var r = new CostingIssueRequest(k, d, s, lines, false, true);",
            "var r = new CostingIssueRequest(k, d, s, lines, false, flag);",
            "var r = new CostingReceiptRequest(k, d, s, lines, false, null, true);",
            "var r = new CostingTransferRequest(k, d, s, a, b, lines, true);",
            "var r = new CostingReversalRequest(k, rk, d, s, null, true);",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: false || true);",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: forced);",
            "var r = req with { TrackedItemsAccepted = flag };",
            "var r = req with { TrackedItemsAccepted = true };",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: falsey);",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: false || true);",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: false ? x : y);",
            "var r = new CostingIssueRequest(k, d, s, lines, trackeditemsaccepted: true);",
            "var r = new CostingIssueRequest(k, d, s, lines, @TrackedItemsAccepted: true);",
            "var b = req.TrackedItemsAccepted;",
            "bool trackedItemsAccepted = true;",
            "CostingIssueRequest r = new(k, d, s, lines, false, true);",
            "var f = CostingIssueRequest.Create; var r = new CostingIssueRequest(k, d, s, lines, false, true) ;",
            "var m = new CostingIssueRequest;",
            "var r = new CostingIssueRequest(k, d, s, lines, Tracked\u00ADItemsAccepted: true);",
            "var r = new CostingIssueRequest(k, d, s, lines, Tracked\\u00ADItemsAccepted: true);",
            "var r = new CostingIssueRequest(k, d, s, lines, \\u0054rackedItemsAccepted: true);",
            "var r = new CostingIssueRequest(k, d, s, lines, false, true\u00AD);",
        })
            Assert.NotEmpty(OptInProblems("Inventory/Other.cs", form));
        foreach (var ok in new[]
        {
            "var r = new CostingIssueRequest(k, d, s, lines);", "var r = new CostingIssueRequest(k, d, s, lines, false);",
            "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted: false);", "var r = new CostingIssueRequest(k, d, s, lines, TrackedItemsAccepted:false)  ;",
            "var r = new CostingReceiptRequest(k, d, s, lines, false, null);", "var r = new CostingTransferRequest(k, d, s, a, b, lines);",
            "var r = req with { TrackedItemsAccepted = false };", "var r = new CostingIssueRequest(k, d, s, lines, false); // TrackedItemsAccepted: true",
        })
            Assert.Empty(OptInProblems("Inventory/Other.cs", ok));
        var adj = File.ReadAllText(Path.Combine(infra, "Inventory/StockAdjustment.cs"));
        Assert.Empty(OptInProblems("Inventory/StockAdjustment.cs", adj));
        Assert.NotEmpty(OptInProblems("Inventory/StockAdjustment.cs", adj + "\nclass Z { void M() { CostingIssueRequest r = new(k, d, s, lines, false, true); } }"));   // a second wide new(...) in the real file is refused
        Assert.NotEmpty(OptInProblems("Inventory/StockAdjustment.cs", adj.Replace("CostingIssueRequest(IssueKeyOf(adj.Id), date, source, [.. shortages.Select(l => new CostingIssueLine(l.ItemId, adj.WarehouseId, l.Quantity))])", "CostingIssueRequest(IssueKeyOf(adj.Id), date, source, [.. shortages.Select(l => new CostingIssueLine(l.ItemId, adj.WarehouseId, l.Quantity))], false, true)")));
        Assert.NotEmpty(OptInProblems("Inventory/StockAdjustment.cs", adj.Replace("CostingIssueRequest(IssueKeyOf(adj.Id), date, source, [.. shortages.Select(l => new CostingIssueLine(l.ItemId, adj.WarehouseId, l.Quantity))])", "CostingIssueRequest(IssueKeyOf(adj.Id), date, source, [.. shortages.Select(l => new CostingIssueLine(l.ItemId, adj.WarehouseId, l.Quantity))], TrackedItemsAccepted: false || true)")));
        // M-20a: a target-typed new(...) argument of a costing call in a file that names no request type
        Assert.NotEmpty(OptInProblems("Inventory/NegativeStock.cs", "class Z { async Task M(){ await costing.IssueAsync(work, actor, new(\"zz\", default, null, [], false, true), ct); } }"));
        Assert.NotEmpty(OptInProblems("Inventory/NegativeStock.cs", "class Z { async Task M(){ await costing.TransferAsync(work, actor, new(\"zz\", d, s, a, b, [], true), ct); } }"));
        Assert.NotEmpty(OptInProblems("Inventory/NegativeStock.cs", "class Z { async Task M(){ await costing.ReceiveAsync(work, actor, Wrap(new(\"zz\", d, s, [])), ct); } }"));
        Assert.NotEmpty(OptInProblems("Inventory/NegativeStock.cs", File.ReadAllText(Path.Combine(infra, "Inventory/NegativeStock.cs")) + "\nclass Z { async Task M(){ await costing.IssueAsync(work, actor, new(\"zz\", default, null, [], false, true), ct); } }"));
        // M-20b: the comma counter is literal-aware
        Assert.Equal(1, WideTargetNews("var r = new(\")\".Length > 0 ? \"zz\" : \"zz\", d, s, [], false, true);"));
        Assert.Equal(1, WideTargetNews("var r = new(\",\", \"(\", ')', d, s, [], false);"));
        Assert.Equal(0, WideTargetNews("var s = \"new(a,b,c,d,e,f)\"; // new(a,b,c,d,e,f)\n/* new(a,b,c,d,e,f) */ var q = new(1, \",,,,,,,\");"));
        Assert.NotEmpty(OptInProblems("Inventory/StockAdjustment.cs", adj + "\nclass Z { void M(){ CostingIssueRequest r = new(\")\".Length > 0 ? \"zz\" : \"zz\", date, source, [], false, true); } }"));
        // L-17: a hard-coded opt-in in a posting file changes a pin
        string Mut(string rel, string from, string to) { var t = File.ReadAllText(Path.Combine(infra, rel)); Assert.Contains(from, t); return t.Replace(from, to); }
        foreach (var (rel, from, to) in new[]
        {
            ("Inventory/StockPosting.cs", "TrackedItemsAccepted: trackedItems.Count > 0)", "TrackedItemsAccepted: true)"),
            ("Inventory/StockPosting.cs", "covered.Count == 0)", "covered.Count == 0, true)"),
            ("Inventory/StockPosting.cs", "TrackedItemsAccepted: trackedItems.Count > 0)", "TrackedItemsAccepted: trackedItems.Count > 0 || true)"),
            ("Inventory/StockPosting.Reversal.cs", "TrackedItemsAccepted: tracked)", "TrackedItemsAccepted: true)"),
            ("Inventory/StockPosting.Reversal.cs", "TrackedItemsAccepted: tracked)", "TrackedItemsAccepted: tracked) with { TrackedItemsAccepted = true }"),
            ("Inventory/StockPosting.Negative.cs", "var positions = await costing.LockPositionsInWorkAsync(work, pairs, ct, trackedItemsAccepted);", "var positions = await costing.LockPositionsInWorkAsync(work, pairs, ct, trackedItemsAccepted); var xx = trackedItemsAccepted || true;"),
        })
            Assert.NotEmpty(OptInProblems(rel, Mut(rel, from, to)));
        Assert.NotEmpty(OptInProblems("Inventory/StockPosting.cs", File.ReadAllText(Path.Combine(infra, "Inventory/StockPosting.cs")) + "\nclass Z { void M(){ CostingIssueRequest r = new(\"zz\", d, s, [], false, true); } }"));
        Assert.Empty(OptInProblems("Costing/InventoryCostingService.cs", "var b = request.TrackedItemsAccepted;"));      // the engine itself is exempt by name (its reads are pinned by the engine tests)
    }

    [Fact]
    public void Only_the_receipt_posting_opts_in_to_tracked_items_and_only_for_the_tracked_items_it_tracks_so_every_other_caller_keeps_the_refusal()
    {
        var files = Sources(Backend())
            .Where(f => !f.EndsWith("CostingModel.cs", StringComparison.Ordinal))
            .Where(f => SetsTrackedOptIn(File.ReadAllText(f))).ToArray();
        Assert.Equal(["StockPosting.Reversal.cs", "StockPosting.cs"], files.Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal).ToArray());   // S2e (D-480): the reversal of a posting is the second, and only other, setter
        Assert.True(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, TrackedItemsAccepted: true);"));
        Assert.True(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, TrackedItemsAccepted : x);"));
        Assert.False(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, TrackedItemsAccepted: false); // TrackedItemsAccepted: true"));
        Assert.True(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, Tracked\u00ADItemsAccepted: true);"));
        Assert.True(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, Tracked\\u00ADItemsAccepted: true);"));
        Assert.True(SetsTrackedOptIn("var r = new CostingIssueRequest(a, b, \\u0054rackedItemsAccepted: true);"));
        Assert.True(SetsTrackedOptIn("var r = new CostingReceiptRequest(a, b, TrackedItemsAccepted:\n true);"));
        var reversal = GuardScan.CodeOnly(File.ReadAllText(files.Single(f => f.EndsWith("StockPosting.Reversal.cs", StringComparison.Ordinal))));
        Assert.Equal(1, Regex.Matches(reversal, @"TrackedItemsAccepted:\s*").Count);
        Assert.Contains("TrackedItemsAccepted: tracked)", reversal);                                              // only from the currently tracked items of the posting, with the gate checked just before
        Assert.Contains("TrackingGateOnAsync", reversal);
        var text = GuardScan.CodeOnly(File.ReadAllText(files.Single(f => f.EndsWith("StockPosting.cs", StringComparison.Ordinal))));
        Assert.Equal(3, Regex.Matches(text, @"TrackedItemsAccepted:\s*").Count);                                  // receipt, issue and transfer request, each from the same set
        Assert.Equal(3, Regex.Matches(text, @"TrackedItemsAccepted: trackedItems\.Count > 0\)").Count);
        Assert.Contains("PrepareNegativeIssueAsync(work, actor, doc, ct, trackedItems.Count > 0)", text);
        Assert.Contains("PrepareSettlementAsync(work, doc, warehouse, date, amounts, ct, trackedItems.Count > 0)", text);
    }

    /// <summary>N-6 (review M-21): every call of the position-lock helper outside the engine, as <c>rel|argCount[|fourthArgument]</c>. A call that is not a plain call, has a named opt-in argument, or has other than three or four arguments is a problem entry.</summary>
    internal static IReadOnlyList<string> LockHelperSites(string rel, string source)
    {
        var res = new List<string>();
        foreach (var c in GuardScan.Calls(GuardScan.CodeOnly(source), "LockPositionsInWorkAsync"))
        {
            if (c is null) { res.Add(rel + "|UNPARSABLE|?"); continue; }
            if (c.Any(a => a.Contains("trackedItemsAccepted", StringComparison.OrdinalIgnoreCase) && a.Contains(':'))) res.Add(rel + "|NAMED|" + string.Join(",", c));
            else if (c.Count == 4) res.Add(rel + "|4|" + Regex.Replace(c[3], @"\s+", " "));
            else if (c.Count != 3) res.Add(rel + "|BADCOUNT|" + c.Count);
        }
        return res;
    }

    /// <summary>The reviewed fourth-argument sites of the position-lock helper (each forwards a parameter, never a literal): the opt-in-aware negative-stock path and the settlement path.</summary>
    internal static readonly string[] PinnedLockHelperFourthArguments = ["Inventory/NegativeStock.cs|4|trackedAccepted", "Inventory/StockPosting.Negative.cs|4|trackedItemsAccepted"];

    /// <summary>N-6 (review M-2): the POSITIONAL form of the opt-in. Outside the engine itself, only two files pass a fourth argument to the position-lock helper, each forwarding a parameter (never a literal), and nobody uses the named form.</summary>
    [Fact]
    public void Only_two_files_pass_a_fourth_positional_argument_to_the_position_lock_and_it_is_a_forwarded_parameter()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        var sites = new List<string>();
        foreach (var f in Sources(infra))
        {
            var rel = Path.GetRelativePath(infra, f).Replace('\\', '/');
            if (rel == "Costing/InventoryCostingService.cs") continue;
            sites.AddRange(LockHelperSites(rel, File.ReadAllText(f)));
        }
        Assert.Equal(PinnedLockHelperFourthArguments, sites.Where(x => x.Split('|').Length > 2).OrderBy(x => x, StringComparer.Ordinal).ToArray());   // EVERY four-argument call (not the last one per file), with its exact argument text
        var mutated = "x = costing.LockPositionsInWorkAsync(w, k, ct, true);";
        Assert.Equal("true", GuardScan.Calls(mutated, "LockPositionsInWorkAsync")[0]![3]);
        // a "//" or "/*" inside a string must not hide the call from the scan (review M-4)
        foreach (var hide in new[] { "var u = \"//\"; ", "var a = \"/*\"; ", "var u = \"http://x\"; " })
            Assert.Equal("true", GuardScan.Calls(GuardScan.CodeOnly(hide + mutated), "LockPositionsInWorkAsync")[0]![3]);
        var negative = File.ReadAllText(Path.Combine(infra, "Inventory/NegativeStock.cs")); var settle = File.ReadAllText(Path.Combine(infra, "Inventory/StockPosting.Negative.cs"));
        Assert.Equal(["Inventory/NegativeStock.cs|4|trackedAccepted"], LockHelperSites("Inventory/NegativeStock.cs", negative));
        foreach (var extra in new[] { "async Task Z(){ await costing.LockPositionsInWorkAsync(w, k, ct, true); }", "async Task Z(){ await costing.LockPositionsInWorkAsync(w, k, ct, trackedAccepted || true); }", "async Task Z(){ await costing.LockPositionsInWorkAsync(w, k, ct, trackedItemsAccepted: true); }", "async Task Z(){ await costing.LockPositionsInWorkAsync(w, k, ct, true, 1); }", "async Task Z(){ var g = costing.LockPositionsInWorkAsync; }" })
        {
            // a four-argument call placed BEFORE the reviewed forwarded call (the old scan kept only the last one per file)
            Assert.NotEqual(PinnedLockHelperFourthArguments.Where(x => x.StartsWith("Inventory/NegativeStock.cs", StringComparison.Ordinal)), LockHelperSites("Inventory/NegativeStock.cs", extra + "\n" + negative));
        }
        Assert.NotEqual(PinnedLockHelperFourthArguments.Where(x => x.StartsWith("Inventory/StockPosting.Negative.cs", StringComparison.Ordinal)), LockHelperSites("Inventory/StockPosting.Negative.cs", "async Task Z(){ await costing.LockPositionsInWorkAsync(w, k, ct, true); }\n" + settle));
    }

    /// <summary>
    /// N-6 (review M-6b): the forwarding wrappers carry the opt-in from the posting to the engine. Their complete set of call sites is pinned with the exact opt-in argument text: the posting passes <c>trackedItems.Count > 0</c> (or nothing, which defaults to
    /// false), the only forwarding call of the planner is the one inside <c>PrepareNegativeIssueAsync</c> passing its own parameter, and nothing anywhere assigns the opt-in names.
    /// </summary>
    /// <summary>The complete MULTISET of wrapper declarations and opt-in call sites (a second call with the same argument text is a second entry).</summary>
    internal static readonly string[] PinnedWrapperSites = ["Inventory/NegativeStock.cs|decl|PlanAsync", "Inventory/StockPosting.Negative.cs|PlanAsync|trackedAccepted", "Inventory/StockPosting.Negative.cs|decl|PrepareNegativeIssueAsync", "Inventory/StockPosting.Negative.cs|decl|PrepareSettlementAsync", "Inventory/StockPosting.cs|PrepareNegativeIssueAsync|trackedItems.Count > 0", "Inventory/StockPosting.cs|PrepareSettlementAsync|trackedItems.Count > 0"];

    /// <summary>N-6 (review M-25): the EXACT text of the opt-in parameter of each wrapper declaration (a renamed parameter or another default fails here, not only by count).</summary>
    internal static readonly Dictionary<string, string> PinnedWrapperParameter = new(StringComparer.Ordinal)
    {
        ["PrepareNegativeIssueAsync"] = "bool trackedAccepted = false", ["PrepareSettlementAsync"] = "bool trackedItemsAccepted = false", ["PlanAsync"] = "bool trackedAccepted = false",
    };

    /// <summary>Declarations of the opt-in names (any <c>Type name</c> / <c>var name</c> / <c>const bool name</c> shape, <c>out var</c>, foreach and pattern variables included): the reviewed wrapper parameters are the only ones.</summary>
    internal static int OptInDeclarations(string source) =>
        Regex.Matches(GuardScan.CodeOnly(source), @"(?<![\w@])(?!(?:return|await|is|not|and|or|when|case|in|else|yield|throw)\b)@?[A-Za-z_][\w<>\[\]?.]*\s+@?(trackedAccepted|trackedItemsAccepted)\b").Count;

    private const string OptInNames = @"(trackedAccepted|trackedItemsAccepted)";

    /// <summary>(sites observed with their opt-in argument text, problems) for one source file: calls are told from declarations by the type token before the name, and compound, deconstruction, out/ref and plain assignments of the opt-in names are refused.</summary>
    internal static (List<string> Sites, List<string> Problems) WrapperObservations(string rel, string source)
    {
        var sites = new List<string>(); var problems = new List<string>();
        var bare = GuardScan.CodeNoStrings(source);
        if (Regex.IsMatch(bare, @"\busing\b[^;]*\bNegativeStockPlanner\b")) problems.Add("a using static or alias of the negative-stock planner (its calls could no longer be recognised by name)");
        if (GuardScan.Lex(source).Directives.Any(d => d.Contains('"') || Regex.IsMatch(d, @"^\s*#\s*(if|elif|else|endif|region|endregion)\b"))) problems.Add("preprocessor directive with a quote, conditional or region");
        foreach (var (name, positional) in new[] { ("PrepareNegativeIssueAsync", 4), ("PrepareSettlementAsync", 6), ("PlanAsync", 6) })
        {
            if (name == "PlanAsync" && rel != "Inventory/NegativeStock.cs" && !bare.Contains("NegativeStockPlanner", StringComparison.Ordinal)) continue;   // another class's PlanAsync
            foreach (var c in GuardScan.CallSites(source, name))
            {
                if (c.Args is null) { problems.Add($"{name} used as a method group"); continue; }
                if (c.IsDeclaration) { sites.Add($"{rel}|decl|{name}"); if (c.Args.Count == 0 || c.Args[^1] != PinnedWrapperParameter[name]) problems.Add($"{name} declaration: the opt-in parameter text is not exactly '{PinnedWrapperParameter[name]}' as the last parameter"); }
                else if (c.Args.Count > positional) sites.Add($"{rel}|{name}|{c.Args[positional]}");
            }
        }
        if (Regex.IsMatch(bare, @"(?<!\bbool\s)\b" + OptInNames + @"\b\s*(\?\?|[|&^+\-*/%]|<<|>>)?=(?![=>])")) problems.Add("assignment of the opt-in");
        if (Regex.IsMatch(bare, @"\([^()]*\b" + OptInNames + @"\b[^()]*\)\s*=(?![=>])")) problems.Add("deconstruction assignment of the opt-in");
        if (Regex.IsMatch(bare, @"\b(out|ref)\s+(var\s+|bool\s+)?" + OptInNames + @"\b")) problems.Add("out/ref of the opt-in");
        return (sites, problems);
    }

    /// <summary>
    /// N-6 (review M-6b, M-11): the forwarding wrappers carry the opt-in from the posting to the engine. Their complete set of call sites is pinned with the exact opt-in argument text: the posting passes <c>trackedItems.Count > 0</c> (or nothing,
    /// which defaults to false), the only forwarding call of the planner is the one inside <c>PrepareNegativeIssueAsync</c> passing its own parameter, and nothing anywhere assigns the opt-in names (plain, compound, deconstruction, out/ref).
    /// </summary>
    [Fact]
    public void The_wrapper_call_sites_and_their_opt_in_arguments_are_pinned_and_nothing_assigns_the_opt_in()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        var seen = new List<string>();
        foreach (var f in Sources(infra))
        {
            var rel = Path.GetRelativePath(infra, f).Replace('\\', '/');
            var (sites, problems) = WrapperObservations(rel, File.ReadAllText(f));
            Assert.Empty(problems);
            seen.AddRange(sites);
        }
        Assert.Equal(PinnedWrapperSites.OrderBy(x => x, StringComparer.Ordinal), seen.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void Wrapper_evasion_forms_change_the_observed_sites_or_raise_a_problem()
    {
        const string clean = "class A { async Task M(){ var r = await PrepareNegativeIssueAsync(work, actor, doc, ct, trackedItems.Count > 0); } private async Task<X?> PrepareNegativeIssueAsync(W work, Guid actor, D doc, CancellationToken ct, bool trackedAccepted = false) { return null; } ";
        var (baseSites, baseProblems) = WrapperObservations("Inventory/StockPosting.cs", clean + "}");
        Assert.Empty(baseProblems); Assert.Equal(["Inventory/StockPosting.cs|PrepareNegativeIssueAsync|trackedItems.Count > 0", "Inventory/StockPosting.cs|decl|PrepareNegativeIssueAsync"], baseSites.OrderBy(x => x, StringComparer.Ordinal));
        var forms = new[]
        {
            "async Task M2(){ await NegativeStockPlanner.PlanAsync(w, c, d, null, true, ct, true); }",
            "async Task M2(){ var x = await NegativeStockPlanner.PlanAsync(work as CompanyAuditedWork, costing, doc, null, true, ct, true); }",
            "async Task M2(){ await NegativeStockPlanner.@PlanAsync(w, c, d, null, true, ct, true); }",
            "async Task M2(){ await @PrepareNegativeIssueAsync(work, actor, doc, ct, true); }",
            "async Task M2(){ await PrepareNegativeIssueAsync(Wrap(work, 1), actor, doc, ct, true); }",
            "async Task M2(){ return await PrepareSettlementAsync(work, doc, wh, date, amounts, ct, true); }",
            "void M2(){ var q = from d in docs select PrepareNegativeIssueAsync(work, actor, d, ct, true); }",
            "void M2(){ var q = from d in docs group PrepareSettlementAsync(work, doc, wh, date, amounts, ct, true) by d; }",
            "void M2(){ var q = flag?PrepareNegativeIssueAsync(work, actor, doc, ct, true):null; }",
            "void M2(){ List<int> trackedItems = [1]; PrepareNegativeIssueAsync(work, actor, doc, ct, trackedItems.Count > 0); }",
            "void M2(){ trackedAccepted |= true; }", "void M2(){ (trackedAccepted, _) = (true, 0); }", "void M2(){ trackedItemsAccepted ??= true; }", "void M2(){ var trackedAccepted = true; }", "void M2(){ M3(out trackedAccepted); }",
            "void M2(){ var g = NegativeStockPlanner.PlanAsync; }",
            "async Task M2(){ await NegativeStockPlanner.Plan\u00ADAsync(w, c, d, null, true, ct, true); }", "async Task M2(){ await Prepare\u200DNegativeIssueAsync(work, actor, doc, ct, true); }",
            "void M2(){ tracked\u2060Accepted = true; }", "async Task M2(){ await NegativeStockPlanner.Plan\\u00ADAsync(w, c, d, null, true, ct, true); }",
            "\nusing static Hasm.Infrastructure.Inventory.Negative\u00ADStockPlanner;",
            "async Task M2(){ await \\u0050repareNegativeIssueAsync(work, actor, doc, ct, true); }",
            "async Task M2(){ await NegativeStockPlanner.\\u0050lanAsync(w, c, d, null, true, ct, true); }",
            "void M2(){ \\u0074rackedAccepted = true; }", "void M2(){ var \\u0074rackedItemsAccepted = true; }",
            "\nglobal using static Hasm.Infrastructure.Inventory.NegativeStockPlanner;\nclass B { async Task M2(){ await PlanAsync(w, c, d, null, true, ct, true); } }",
            "\nusing NSP = Hasm.Infrastructure.Inventory.NegativeStockPlanner;\nclass B { async Task M2(){ await NSP.PlanAsync(w, c, d, null, true, ct, true); } }",
            "\nusing static Hasm.Infrastructure.Inventory.NegativeStockPlanner;", "void M2(){ var g = @PrepareNegativeIssueAsync; }",
            "\n#region \"\n async Task M2(){ await PrepareNegativeIssueAsync(work, actor, doc, ct, true); }\n#endregion \"",
        };
        foreach (var f in forms)
        {
            var (sites, problems) = WrapperObservations("Inventory/StockPosting.cs", clean + f + " }");
            Assert.True(problems.Count > 0 || !sites.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(baseSites.OrderBy(x => x, StringComparer.Ordinal)), f);
        }
    }

    /// <summary>
    /// N-6 (review M-10b): a TYPE or namespace named like a pinned alias, declared anywhere in the backend, takes precedence over the compilation-unit alias and would silently redirect <c>SIC.Table</c> / <c>R.Table</c>. None may exist, and the guarded
    /// files declare no member, local, parameter or type with those names.
    /// </summary>
    [Fact]
    public void No_type_or_member_shadows_a_pinned_alias_name_anywhere_in_the_backend()
    {
        foreach (var f in Sources(Backend()))
            Assert.Empty(AliasShadows(File.ReadAllText(f)).Select(x => $"{Path.GetFileName(f)}: {x}"));
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        foreach (var rel in LockOnlyCallers.Concat(Purchasing.PurchasingNoPostingScanTests.NarrowAdapters.Select(n => "Purchasing/" + n)))
            Assert.Empty(GuardedShadows(rel, File.ReadAllText(Path.Combine(infra, rel))));
        foreach (var form in new[] { "internal static class S\u00ADIC { }", "internal static class S\\u00ADIC { }", "internal static class S\u200DIC { }", "namespace Hasm.Infrastructure.Purchasing; internal static class SIC { }", "class @R { }", "struct PO { }", "enum NG { A }", "record CD(int X);", "record struct CL(int X);", "interface RV { }", "namespace Hasm.R { }", "internal static class \\u0053IC { }", "class \\u0052 { }", "class @\\u0050O { }", "\n#region \"\nclass A { }\n#endregion \"", "#if DEBUG\nclass A { }\n#endif" })
            Assert.NotEmpty(AliasShadows(form));
        foreach (var form in new[] { "class A { int \\u0053IC; }", "class A { void M<SIC>() where SIC : IHasTable { } }", "class A { void M() { var (SIC, _) = (new Shim(), 1); } }", "class A { void M() { var q = from SIC in shims select SIC.Table; } }", "class A { void M<T>() where SIC : class { } }", "class A { int R; }", "class A { void M() { var PO = 1; } }", "class A { void M(int NG) { } }", "class A { void M() { foreach (var CD in x) { } } }", "class A { void M() { x.Select(CL => 1); } }", "delegate void SIC();" })
            Assert.NotEmpty(AliasShadows(form, members: true));
        var resolution = File.ReadAllText(Path.Combine(infra, "Inventory/Reservations/SqlReservationResolutionStore.cs"));
        foreach (var local in new[] { "private object Zz() { string R = CompanySchema.CostPosition.Table; return $\"UPDATE {R} SET a = 1\"; }", "private object Zz() { var (R, _) = (CompanySchema.CostPosition.Table, 1); return $\"UPDATE {R} SET a = 1\"; }", "private object Zz() { foreach (var R in x) { } return 1; }", "private const string R = CompanySchema.CostPosition.Table;" })
            Assert.NotEmpty(GuardedShadows("Inventory/Reservations/SqlReservationResolutionStore.cs", resolution + "\n" + local));
        Assert.NotEmpty(GuardedShadows("Inventory/Reservations/SqlReservationResolutionStore.cs", resolution.Replace("private const string R = SqlReservedStockReader.Table;", "private const string R = CompanySchema.CostPosition.Table;")));
        Assert.Empty(AliasShadows("using R = A.B; class A { void M() { var q = R.Table + \"R\" + SIC.Table; } }", members: true));
    }

    /// <summary>
    /// Alias-shadow problems of a guarded file. The resolution store has ONE reviewed exemption: its pinned const declaration <c>R</c> and the <c>{R}</c> interpolation holes that use it (a method-local or deconstructed <c>R</c>, or any other
    /// declaration, is NOT exempt: only the exact pinned text is removed before the scan, review L-11).
    /// </summary>
    internal static IReadOnlyList<string> GuardedShadows(string rel, string text)
    {
        if (rel.EndsWith("SqlReservationResolutionStore.cs", StringComparison.Ordinal))
        {
            var decl = Regex.Matches(text, @"private const string R = SqlReservedStockReader\.Table;").Count;
            var shadows = new List<string>(AliasShadows(text.Replace("private const string R = SqlReservedStockReader.Table;", "").Replace("{R}", "{ReviewedTable}"), members: true));
            if (decl != 1) shadows.Add("the pinned const R declaration is not present exactly once");
            return shadows;
        }
        return AliasShadows(text, members: true);
    }

    internal static int TypeDeclarations(string source, string name) =>
        Regex.Matches(GuardScan.CodeOnly(source), @"\b(class|struct|enum|interface|record(\s+(class|struct))?|delegate\s+[\w<>\[\],.?]+)\s+@?" + Regex.Escape(name) + @"\b").Count;

    /// <summary>N-6 (review L-12): the pinned <c>R</c> constant reads <c>SqlReservedStockReader.Table</c>; a second type of that name (nested, or in an enclosing namespace) would redirect it. Exactly one declaration may exist in the backend.</summary>
    [Fact]
    public void The_type_behind_the_pinned_R_constant_is_declared_exactly_once_in_the_backend()
    {
        var total = Sources(Backend()).Sum(f => TypeDeclarations(File.ReadAllText(f), "SqlReservedStockReader"));
        Assert.Equal(1, total);
        Assert.Equal(1, TypeDeclarations("public static class SqlReservedStockReader { }", "SqlReservedStockReader"));
        Assert.Equal(2, TypeDeclarations("public static class SqlReservedStockReader { } class A { private static class SqlReservedStockReader { const string Table = \"x\"; } }", "SqlReservedStockReader"));
        Assert.Equal(1, TypeDeclarations("namespace Hasm { internal sealed class @SqlReservedStockReader { } }", "SqlReservedStockReader"));
        Assert.Equal(1, TypeDeclarations("internal record struct SqlReservedStockReader(int X);", "SqlReservedStockReader"));
    }

    /// <summary>N-6 (review L-14): a using alias (also global) NAMED like the type behind the pinned R constant redirects it, whatever its target; none may exist anywhere in the backend.</summary>
    [Fact]
    public void No_using_alias_is_named_like_the_type_behind_the_pinned_R_constant()
    {
        foreach (var f in Sources(Backend()))
            Assert.DoesNotContain(AliasShadows(File.ReadAllText(f)), x => x.Contains("using alias named SqlReservedStockReader"));
        foreach (var form in new[]
        {
            "using SqlReservedStockReader = Hasm.Other.Table;", "global using SqlReservedStockReader = Hasm.Other.Table;", "global   using   @SqlReservedStockReader=A.B;",
            "using SqlReserved\u00ADStockReader = A.B;", "using \\u0053qlReservedStockReader = A.B;", "using Sql\\u0052eservedStockReader = A.B;",
        })
            Assert.NotEmpty(AliasShadows(form));
        Assert.Empty(AliasShadows("using Reader = Hasm.Infrastructure.Inventory.Reservations.SqlReservedStockReader;"));
    }

    internal static bool HasUsingAliasItem(string msbuild) => Regex.IsMatch(msbuild, @"<\s*Using\b[^>]*\bAlias\s*=", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>The MSBuild text constructs that could introduce a global using/alias, add or move compiled source, or relocate build output; none appears in any reviewed backend project file.</summary>
    internal static IReadOnlyList<string> MsbuildProblems(string msbuild)
    {
        var res = new List<string>();
        foreach (var (name, pattern) in new[] { ("Using item", @"<\s*(?:[\w.-]+:)?Using\b"), ("Alias", @"Alias"), ("Compile item", @"<\s*(?:[\w.-]+:)?Compile\b"), ("Import", @"<\s*(?:[\w.-]+:)?Import\b"), ("output or glob property", @"BaseOutputPath|BaseIntermediateOutputPath|IntermediateOutputPath|OutputPath|EnableDefaultCompileItems|EnableDefaultItems|DefaultItemExcludes|CompilerResponseFile|GlobalUsing") })
            if (Regex.IsMatch(msbuild, pattern, RegexOptions.IgnoreCase)) res.Add(name);
        return res;
    }

    /// <summary>Classification of a file name for the MSBuild check: a reviewed <c>project</c> file, a file that must not exist at all (<c>refuse</c>: props, targets, response files, Directory.* files), a <c>scan</c> file whose CONTENT is checked (<c>*.csproj.*</c> such as the VS <c>.csproj.user</c>), or <c>ignore</c> (IDE settings that MSBuild never reads, e.g. Rider <c>*.DotSettings.user</c>).</summary>
    internal static string ClassifyBuildFile(string name)
    {
        if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) return "project";
        if (Regex.IsMatch(name, @"^Directory\.(Build|Solution|Packages)\..*$", RegexOptions.IgnoreCase) || Regex.IsMatch(name, @"\.(props|targets|rsp|proj|projitems|globalconfig)$", RegexOptions.IgnoreCase)) return "refuse";
        if (Regex.IsMatch(name, @"\.csproj\..+$", RegexOptions.IgnoreCase)) return "scan";
        return "ignore";
    }

    /// <summary>The generated project-level files of a restore (<c>obj/*.csproj.*.props</c>, <c>*.nuget.g.props</c>, <c>*.g.targets</c>) are auto-imported: their content may not add a Using item, an Alias or a Compile item (their package Imports are not followed, see the report).</summary>
    internal static IReadOnlyList<string> GeneratedMsbuildProblems(string msbuild)
    {
        var res = MsbuildProblems(msbuild).Where(x => x is "Using item" or "Alias" or "Compile item").ToList();
        // L-23: an Import is allowed only when it points under the NuGet package root (what a restore generates); any other Import could pull in a file that adds an alias
        foreach (Match m in Regex.Matches(msbuild, @"<\s*(?:[\w.-]+:)?Import\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var pm = Regex.Match(m.Value, @"\bProject\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
            var path = pm.Success ? (pm.Groups[1].Success ? pm.Groups[1].Value : pm.Groups[2].Value) : "";
            for (var i = 0; i < 4; i++) path = Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(path));      // L-29: XML character references and MSBuild %XX escapes are decoded BEFORE the checks (&#46;&#46;, %2e%2e)
            if (!path.StartsWith("$(NuGetPackageRoot)", StringComparison.Ordinal)) res.Add("Import outside $(NuGetPackageRoot)");
            else if (!Regex.IsMatch(path, @"^\$\(NuGetPackageRoot\)[A-Za-z0-9_.\-]+(/[A-Za-z0-9_.\-]+)+\.(props|targets)$") || path.Contains("..", StringComparison.Ordinal)) res.Add("Import under $(NuGetPackageRoot) that is not a plain package file path (parent path, escape or second property)");
        }
        // L-27/L-29: the generated file defines NuGetPackageRoot only with exactly this condition; any other (or no) condition could move the root
        foreach (Match m in Regex.Matches(msbuild, @"<\s*NuGetPackageRoot\b[^>]*>", RegexOptions.IgnoreCase))
            if (!Regex.IsMatch(m.Value, @"^<NuGetPackageRoot\s+Condition\s*=\s*"" '\$\(NuGetPackageRoot\)' == '' ""\s*>$")) res.Add("NuGetPackageRoot definition that is not the generated conditional form");
        foreach (Match m in Regex.Matches(msbuild, @"<NuGetPackageRoot\b[^>]*>([^<]*)</NuGetPackageRoot>", RegexOptions.IgnoreCase))
            if (!Regex.IsMatch(Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)), @"^(/|[A-Za-z]:[\\/])[^$<>%&]*[\\/]$")) res.Add("NuGetPackageRoot value that is not a plain absolute folder path");
        return res;
    }

    /// <summary>
    /// N-6 (review L-16, L-20, L-21): the backend contains exactly the three reviewed project files and no other props, targets, response, projitems or globalconfig file, and no Directory.Build/Solution/Packages file in the backend or in any folder up to the filesystem root;
    /// the reviewed project files contain no Using item, Alias text, Compile item, Import or output/default-glob property; any <c>*.csproj.*</c> file (the VS <c>.csproj.user</c>) is content-scanned the same way; the generated <c>obj</c> props/targets of each project may not add a Using, Alias or Compile.
    /// </summary>
    [Fact]
    public void No_msbuild_using_alias_item_exists_in_any_backend_project_props_or_targets_file()
    {
        var backend = Backend(); var projects = new List<string>(); var refused = new List<string>(); var scanned = new List<string>();
        foreach (var f in Directory.EnumerateFiles(backend, "*", SearchOption.AllDirectories).Where(f => !IsProjectBuildOutput(backend, f)))
        {
            var rel = Path.GetRelativePath(backend, f).Replace('\\', '/');
            switch (ClassifyBuildFile(Path.GetFileName(f))) { case "project": projects.Add(rel); break; case "refuse": refused.Add(rel); break; case "scan": scanned.Add(rel); break; }
        }
        for (var d = new DirectoryInfo(backend); d is not null; d = d.Parent)
            foreach (var f in Directory.EnumerateFiles(d.FullName, "Directory.*", SearchOption.TopDirectoryOnly))
                if (Regex.IsMatch(Path.GetFileName(f), @"^Directory\.(Build|Solution|Packages)\..*$", RegexOptions.IgnoreCase)) refused.Add("^" + f);
        Assert.Empty(refused);
        // L-24: Hasm.Api is a Web SDK project: .cshtml and .razor files are compiled C# that no .cs scan reads; none may exist
        Assert.Empty(Directory.EnumerateFiles(backend, "*", SearchOption.AllDirectories).Where(f => !IsProjectBuildOutput(backend, f) && (f.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))));
        Assert.Equal(["Hasm.Admin/Hasm.Admin.csproj", "Hasm.Api/Hasm.Api.csproj", "Hasm.Infrastructure/Hasm.Infrastructure.csproj"], projects.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        foreach (var f in projects.Concat(scanned)) { var pr = MsbuildProblems(File.ReadAllText(Path.Combine(backend, f))); Assert.True(pr.Count == 0, f + ": " + string.Join(",", pr)); }
        foreach (var proj in new[] { "Hasm.Admin", "Hasm.Api", "Hasm.Infrastructure" })
        {
            var obj = Path.Combine(backend, proj, "obj"); if (!Directory.Exists(obj)) continue;
            foreach (var f in Directory.EnumerateFiles(obj, "*", SearchOption.TopDirectoryOnly).Where(f => Regex.IsMatch(Path.GetFileName(f), @"\.(props|targets)$", RegexOptions.IgnoreCase)))
            { var pr = GeneratedMsbuildProblems(File.ReadAllText(f)); Assert.True(pr.Count == 0, f + ": " + string.Join(",", pr)); }
        }
        Assert.Equal(["ignore", "scan", "refuse", "refuse", "refuse", "project", "scan", "ignore", "refuse"], new[] { "Hasm.slnx.DotSettings.user", "Hasm.Api.csproj.user", "Directory.Build.props", "Zz.targets", "Directory.Packages.props", "Hasm.Api.csproj", "Hasm.Infrastructure.csproj.user", "Program.cs", "Directory.Build.rsp" }.Select(ClassifyBuildFile).ToArray());
        Assert.NotEmpty(MsbuildProblems("<Project><ItemGroup><Using Include=\"A.B\"><Alias>CIR</Alias></Using></ItemGroup></Project>"));   // a malicious .csproj.user fails the content scan
        Assert.Empty(MsbuildProblems("<Project><PropertyGroup><ProjectView>ProjectFiles</ProjectView></PropertyGroup></Project>"));          // a benign VS .csproj.user passes
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><ItemGroup><Compile Include=\"x.cs\" /></ItemGroup></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><ItemGroup><Using Include=\"A.B\" Alias=\"X\" /></ItemGroup></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"..\\Zz.xml\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)../../Zz.xml\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)$(Zz)\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)&#46;&#46;/&#46;&#46;/Zz.xml\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)%2e%2e/%2e%2e/Zz.props\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project='$(NuGetPackageRoot)../Zz.props' /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)zz/1.0/build/zz.xml\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\"true\">/tmp/evil/</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.Empty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">/root/.nuget/packages/</NuGetPackageRoot></PropertyGroup><Import Project=\"$(NuGetPackageRoot)microsoft.extensions.options/10.0.16/buildTransitive/net8.0/Microsoft.Extensions.Options.targets\" Condition=\"Exists('x')\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot>/tmp/evil/</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.Empty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">/root/.nuget/packages/</NuGetPackageRoot></PropertyGroup><Import Project=\"$(NuGetPackageRoot)x/1.0/build/x.props\" Condition=\"Exists('$(NuGetPackageRoot)x/1.0/build/x.props')\" /></Project>"));
        Assert.NotEmpty(MsbuildProblems("<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\" xmlns:msb=\"http://schemas.microsoft.com/developer/msbuild/2003\"><msb:Import Project=\"b.props\" /><msb:ItemGroup><msb:Using Include=\"A\" /></msb:ItemGroup></Project>"));   // MSBuild itself rejects prefixed elements (probe MSB4067); the regexes tolerate them anyway
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><msb:Import Project=\"b.props\" /></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><Import Project=\"$(MSBuildThisFileDirectory)Zz.xml\" /></Project>"));
        Assert.Empty(GeneratedMsbuildProblems("<Project><Import Project=\"$(NuGetPackageRoot)x/build/x.props\" /><PropertyGroup><RestoreSuccess>True</RestoreSuccess></PropertyGroup></Project>"));
        Assert.True(HasUsingAliasItem("<ItemGroup><Using Include=\"A.B\" Alias=\"SqlReservedStockReader\" /></ItemGroup>"));
        Assert.True(HasUsingAliasItem("<Using Alias=\"X\" Include=\"A.B\"/>"));
        Assert.True(HasUsingAliasItem("<using\n  Include=\"A.B\"\n  alias = \"X\" />"));
        Assert.False(HasUsingAliasItem("<ItemGroup><Using Include=\"System.Linq\" /></ItemGroup>"));
        foreach (var form in new[] { "<ItemGroup><Using Include=\"A.B\"><Alias>CIR</Alias></Using></ItemGroup>", "<ItemGroup><X Include=\"A.B\" Alias=\"CTR\"/><Using Include=\"@(X)\"/></ItemGroup>", "<ItemGroup><Using Include=\"System.Linq\" /></ItemGroup>", "<ItemGroup><Compile Include=\"..\\Other\\Zz.cs\" /></ItemGroup>", "<Import Project=\"..\\x.props\" />", "<PropertyGroup><BaseOutputPath>Inventory\\bin</BaseOutputPath></PropertyGroup>", "<PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>" })
            Assert.NotEmpty(MsbuildProblems(form));
        Assert.Empty(MsbuildProblems("<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><EmbeddedResource Include=\"X\\*.sql\" /><InternalsVisibleTo Include=\"T\" /><PackageReference Include=\"Npgsql\" Version=\"1\" /></ItemGroup></Project>"));
        // L-18
        var be = "/r/src/backend";
        Assert.True(IsProjectBuildOutput(be, be + "/Hasm.Infrastructure/obj/x.cs")); Assert.True(IsProjectBuildOutput(be, be + "/Hasm.Infrastructure/bin/Debug/x.cs"));
        Assert.False(IsProjectBuildOutput(be, be + "/Hasm.Infrastructure/Inventory/bin/ZzD.cs")); Assert.False(IsProjectBuildOutput(be, be + "/Hasm.Infrastructure/Inventory/obj/ZzD.cs")); Assert.False(IsProjectBuildOutput(be, be + "/Hasm.Infrastructure/Zz.cs"));
    }

    /// <summary>
    /// N-6 (review M-22): the costing engine type is partial; a new part in another file could call the private lock helper with a literal opt-in. Exactly the two reviewed files declare it (nested or differently placed declarations of that name count too).
    /// </summary>
    [Fact]
    public void The_costing_engine_type_is_declared_only_in_its_two_reviewed_files()
    {
        var backend = Backend(); var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in Sources(backend))
        {
            var n = TypeDeclarations(File.ReadAllText(f), "InventoryCostingService");
            if (n > 0) found[Path.GetRelativePath(backend, f).Replace('\\', '/')] = n;
        }
        Assert.Equal(["Hasm.Infrastructure/Costing/InventoryCostingService.Epoch.cs=1", "Hasm.Infrastructure/Costing/InventoryCostingService.cs=1"], found.Select(kv => kv.Key + "=" + kv.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(1, TypeDeclarations("namespace Hasm.Infrastructure.Costing;\npublic sealed partial class InventoryCostingService { async Task Z(){ await LockPositionsAsync(cx, wanted, true, ct); } }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("partial class @InventoryCostingService { }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("internal partial class InventoryCostingService(int x) { }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("class Outer { partial class InventoryCostingService { } }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("partial class \\u0049nventoryCostingService { }", "InventoryCostingService"));
    }

    /// <summary>N-6 (review M-23): the exact number of the opt-in parameter tokens per file. Any lambda or local-function parameter, local or second declaration named like the opt-in adds tokens and changes the count (the pinned lock-helper argument TEXT alone cannot tell which variable it names).</summary>
    internal static readonly Dictionary<string, int> PinnedOptInTokenCounts = new(StringComparer.Ordinal)
    {
        ["Hasm.Infrastructure/Inventory/NegativeStock.cs"] = 2, ["Hasm.Infrastructure/Inventory/StockPosting.Negative.cs"] = 4, ["Hasm.Infrastructure/Costing/InventoryCostingService.cs"] = 7,
    };

    internal static readonly Dictionary<string, int> PinnedOptInDeclarations = new(StringComparer.Ordinal)
    {
        ["Hasm.Infrastructure/Inventory/NegativeStock.cs"] = 1, ["Hasm.Infrastructure/Inventory/StockPosting.Negative.cs"] = 2, ["Hasm.Infrastructure/Costing/InventoryCostingService.cs"] = 3,
    };

    internal static int OptInTokens(string source) => Regex.Matches(GuardScan.CodeOnly(source), @"\b(trackedAccepted|trackedItemsAccepted)\b").Count;

    [Fact]
    public void The_opt_in_parameter_tokens_appear_exactly_as_often_as_reviewed_so_no_lambda_or_local_shadows_them()
    {
        var backend = Backend();
        foreach (var f in Sources(backend))
        {
            var rel = Path.GetRelativePath(backend, f).Replace('\\', '/');
            Assert.Equal(PinnedOptInTokenCounts.GetValueOrDefault(rel), OptInTokens(File.ReadAllText(f)));
            Assert.Equal(PinnedOptInDeclarations.GetValueOrDefault(rel), OptInDeclarations(File.ReadAllText(f)));
        }
        var negative = File.ReadAllText(Path.Combine(backend, "Hasm.Infrastructure/Inventory/NegativeStock.cs"));
        const string call = "costing.LockPositionsInWorkAsync(work, doc.Lines.Select(l => (l.ItemId, wh)), ct, trackedAccepted)";
        Assert.Contains(call, negative);
        var lambda = negative.Replace(call, "((Func<bool, Task<IReadOnlyDictionary<(Guid ItemId, Guid WarehouseId), LockedPosition>>>)(trackedAccepted => costing.LockPositionsInWorkAsync(work, doc.Lines.Select(l => (l.ItemId, wh)), ct, trackedAccepted)))(true)");
        Assert.NotEqual(negative, lambda);
        Assert.NotEqual(2, OptInTokens(lambda));                                                                  // the shadowing lambda adds tokens
        Assert.Equal(["Inventory/NegativeStock.cs|4|trackedAccepted"], LockHelperSites("Inventory/NegativeStock.cs", lambda));   // the TEXT pin alone stays green: the token count is what catches it
        Assert.Equal(2, OptInTokens("Func<bool,int> f = (trackedItemsAccepted) => trackedItemsAccepted ? 1 : 0;"));
        Assert.Equal(1, OptInTokens("void M(){ void local(bool trackedAccepted) { } }"));
        Assert.Equal(2, OptInTokens("void M(){ var trackedItemsAccepted = true; M2(trackedItemsAccepted); }"));
        // M-25 (mutant MA): rename the declared parameter, re-add the token as a constant true: the token count and the call text stay identical, the declaration pin and the declaration count do not
        var ma = negative.Replace("bool trackedAccepted = false)", "bool ta = false)").Replace("(CompanyAuditedWork work, InventoryCostingService costing", "private const bool trackedAccepted = true; static void Zz(){ }\n    internal static async Task<NegativeExceptionPlan> PlanXAsync(CompanyAuditedWork work, InventoryCostingService costing");
        Assert.NotEqual(negative, ma);
        var maObs = WrapperObservations("Inventory/NegativeStock.cs", ma);
        Assert.NotEmpty(maObs.Problems.Concat(OptInDeclarations(ma) == 1 ? [] : ["declaration count"]));
        var renamed = negative.Replace("bool trackedAccepted = false)", "bool trackedXAccepted = false)");
        Assert.NotEmpty(WrapperObservations("Inventory/NegativeStock.cs", renamed).Problems);
        Assert.NotEmpty(WrapperObservations("Inventory/NegativeStock.cs", negative.Replace("bool trackedAccepted = false)", "bool trackedAccepted = true)")).Problems);
        Assert.NotEmpty(WrapperObservations("Inventory/NegativeStock.cs", negative.Replace("bool trackedAccepted = false)", "bool ta = false)")).Problems);
        Assert.Equal(1, OptInDeclarations("class A { private const bool trackedAccepted = true; }"));
        Assert.Equal(1, OptInDeclarations("class A { void M(){ var trackedItemsAccepted = true; } }"));
        Assert.Equal(1, OptInDeclarations("class A { void M(){ if (x is bool trackedAccepted) { } } }"));
        Assert.Equal(1, OptInDeclarations("class A { void M(){ foreach (var trackedAccepted in xs) { } } }"));
        Assert.Equal(1, OptInDeclarations("class A { void M(){ Try(out bool trackedAccepted); } }"));
        Assert.Equal(1, OptInDeclarations("class A { void M(bool trackedItemsAccepted = false) { } }"));
        Assert.Equal(0, OptInDeclarations("class A { void M(){ return trackedAccepted; await trackedAccepted; M2(ct, trackedAccepted); } }"));
    }

    /// <summary>N-6 (review M-24): no backend source contains a preprocessor directive; the lexer also keeps directive text out of the scanned code, so token-sequence scans see adjacent tokens across a directive line.</summary>
    [Fact]
    public void No_backend_source_contains_a_preprocessor_directive_and_directive_lines_never_split_a_declaration_scan()
    {
        foreach (var f in Sources(Backend())) Assert.Empty(GuardScan.Lex(File.ReadAllText(f)).Directives);
        Assert.Equal(1, TypeDeclarations("public sealed partial class\n#pragma warning disable CS0168\nInventoryCostingService { }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("public sealed partial class\n#nullable enable\n  InventoryCostingService { }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("public sealed partial class /* c */ InventoryCostingService { }", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("public sealed partial // c\n class InventoryCostingService { }", "InventoryCostingService"));
        Assert.Equal(2, TypeDeclarations("#if X\nclass InventoryCostingService { }\n#else\nclass InventoryCostingService { }\n#endif", "InventoryCostingService"));
        Assert.Equal(1, TypeDeclarations("public static class\n#line 5\nSqlReservedStockReader { }", "SqlReservedStockReader"));
        Assert.Equal(1, TypeDeclarations("public static class\n#pragma warning disable CS0168\n@SqlReservedStockReader { }", "SqlReservedStockReader"));
        Assert.Contains("#pragma warning disable CS0168", GuardScan.Lex("class\n#pragma warning disable CS0168\nX { }").Directives);
        // M-28: Roslyn whitespace includes U+001A (SUB) and U+FEFF, which char.IsWhiteSpace does not report: such a directive is SEEN; and U+001A may not appear in any backend source
        foreach (var ws in new[] { "\u001A", "\uFEFF", "\u001A\uFEFF\u000C" })
        {
            var sub = GuardScan.Lex("class A { }\n" + ws + "#if false\n/* unmatched\n#endif\npublic sealed partial class InventoryCostingService { }").Directives;
            Assert.Contains(sub, x => x.Contains("#if false"));                                                    // MF_SUB / MF_BOM
        }
        foreach (var f in Sources(Backend())) Assert.DoesNotContain('\u001A', File.ReadAllText(f));
        // L-30: invalid UTF-8 decodes to U+FFFD here but through the ANSI code page by the Windows compiler; refuse U+FFFD in every backend source
        foreach (var f in Sources(Backend())) Assert.DoesNotContain('\uFFFD', File.ReadAllText(f));
        Assert.Contains('\uFFFD', System.Text.Encoding.UTF8.GetString([0x63, 0xA0, 0x23]));
        // M-26: C# line terminators U+0085, U+2028, U+2029 and a lone CR end a // comment and a directive; any whitespace may precede a directive
        foreach (var nl in new[] { "\u0085", "\u2028", "\u2029", "\r" })
        {
            var mb = "class A { void M(){ // comment" + nl + " costing.LockPositionsInWorkAsync(w, k, ct, true); } }";
            Assert.Equal(["Z|4|true"], LockHelperSites("Z", mb));
            Assert.True(IsEntryCaller("class A(InventoryCostingService costing) {" + " // c" + nl + " await costing.IssueAsync(w, a, r, ct); }"));
            Assert.Equal("// hidden", string.Concat(GuardScan.Lex("//" + nl + "x").Code.Contains('x') ? "// hidden" : ""));
        }
        foreach (var ws in new[] { "\u000C", "\u000B", "\u00A0", "\u2003", "\u202F", "\t \u000C" })
        {
            var d = GuardScan.Lex("class A { }\n" + ws + "#if false\n/* unmatched\n#endif\nclass InventoryCostingService { }").Directives;
            Assert.Contains(d, x => x.Contains("#if false"));                                                       // the directive is SEEN, so the no-directive test refuses the file even though the unmatched /* swallows the rest for the lexer (mutant MC)
            Assert.Equal(1, TypeDeclarations("class A { }\n" + ws + "#if false\n#endif\nclass InventoryCostingService { }", "InventoryCostingService"));
        }
    }

    internal static readonly string[] PinnedAliases = ["SIC", "R", "PO", "NG", "CD", "CL", "RV"];

    internal static IReadOnlyList<string> AliasShadows(string source, bool members = false)
    {
        var bare = GuardScan.CodeNoStrings(source); var names = string.Join("|", PinnedAliases); var found = new List<string>();
        // identifiers may be written with unicode escapes (class \u0053IC): decode them before scanning (review M-14); the token names are code, never literal text
        bare = Regex.Replace(bare, @"\\u([0-9A-Fa-f]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
        bare = Regex.Replace(bare, @"\\U([0-9A-Fa-f]{8})", m => { var v = Convert.ToInt32(m.Groups[1].Value, 16); return v is >= 0 and <= 0x10FFFF ? char.ConvertFromUtf32(v) : "?"; });
        if (GuardScan.Lex(source) is var lxa && (lxa.IdentifierEscapes > 0 || lxa.FormatChars > 0)) found.Add("identifier escape or invisible format character in code");
        if (GuardScan.Lex(source).Directives.Any(d => d.Contains('"') || d.Contains('\'') || Regex.IsMatch(d, @"^\s*#\s*(if|elif|else|endif|region|endregion)\b"))) found.Add("preprocessor directive with a quote, conditional or region (the lexer treats directive lines as opaque)");
        if (Regex.IsMatch(bare, @"(?m)\busing\s+@?SqlReservedStockReader\s*=")) found.Add("using alias named SqlReservedStockReader (redirects the pinned R constant)");
        bare = Regex.Replace(bare, @"(?m)^[ \t]*(global\s+)?using\s[^;]*;", "");                                  // the pinned alias directives themselves are checked by the using-line pins
        foreach (Match m in Regex.Matches(bare, @"\b(class|struct|enum|interface|record(\s+(class|struct))?|namespace)\s+(?:[\w.]*\.)?@?(" + names + @")\b")) found.Add("type or namespace " + m.Groups[4].Value);
        if (!members) return found.Distinct().ToList();                                                         // the whole backend: types and namespaces only (a local or member in another file cannot shadow in a guarded file)
        foreach (Match m in Regex.Matches(bare, @"\bdelegate\b[^;(]*?\s@?(" + names + @")\s*\(")) found.Add("delegate " + m.Groups[1].Value);
        foreach (Match m in Regex.Matches(bare, @"(?<![\w.@])(?:[A-Za-z_][\w<>\[\],.?]*)\s+@?(" + names + @")\s*(=(?!=)|;|,|\)|\{|\()")) if (!Regex.IsMatch(m.Value, @"^(return|await|new|in|is|as|else|case|throw|yield)\b")) found.Add("declaration " + m.Value);
        foreach (Match m in Regex.Matches(bare, @"(?<![\w.@])@?(" + names + @")\s*=>")) found.Add("lambda parameter " + m.Groups[1].Value);
        // L-9: an alias name that is not followed by a member access can only be a declared or bound name (type parameter, deconstruction local, query range variable, ...); only the resolution store's own const R is reviewed
        foreach (Match m in Regex.Matches(bare, @"(?<![\w.@])@?(" + names + @")\b(?!\s*(\.|::))")) found.Add("standalone alias name " + m.Groups[1].Value);
        foreach (Match m in Regex.Matches(bare, @"\bforeach\s*\(\s*\w+\s+@?(" + names + @")\s+in\b")) found.Add("foreach variable " + m.Groups[1].Value);
        return found.Distinct().ToList();
    }

    private static string Norm(string x) => Regex.Replace(x, @"\s+", " ").Trim();

    /// <summary>
    /// N-6 (review M-27): the engine files declare the opt-in exactly three times (ItemAsync, LockPositionsAsync, LockPositionsInWorkAsync), each with its exact parameter list; the opt-in argument of every ItemAsync and LockPositionsAsync call is pinned; the default-off parameter is checked in
    /// decoded CODE (a comment cannot satisfy it) and bound to the public helper's declaration. A renamed parameter plus a field of the opt-in name (always true) changes a declaration, a parameter list or a call pin.
    /// </summary>
    internal static string RealCostingModel() => File.ReadAllText(Path.Combine(Backend(), "Hasm.Infrastructure", "Costing", "CostingModel.cs"));

    internal static IReadOnlyList<string> EngineOptInProblems(string main, string epoch, string? model = null)
    {
        model ??= RealCostingModel();
        var problems = new List<string>();
        var decls = OptInDeclarations(main) + OptInDeclarations(epoch);
        if (decls != 3) problems.Add($"engine opt-in declarations: {decls} found, 3 reviewed");
        var pins = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["ItemAsync"] = ["Context cx", "Guid itemId", "bool requireDecidedPolicy", "bool trackedAccepted", "CancellationToken ct"],
            ["LockPositionsAsync"] = ["Context cx", "IEnumerable<(Guid Item, Guid Warehouse)> wanted", "bool trackedAccepted", "CancellationToken ct"],
            ["LockPositionsInWorkAsync"] = ["CompanyAuditedWork work", "IEnumerable<(Guid ItemId, Guid WarehouseId)> wanted", "CancellationToken ct = default", "bool trackedItemsAccepted = false"],
        };
        foreach (var (name, pin) in pins)
        {
            var d = new[] { main, epoch }.SelectMany(t => GuardScan.CallSites(t, name)).Where(c => c.IsDeclaration).ToList();
            if (d.Count != 1 || d[0].Args is null || !d[0].Args!.Select(Norm).SequenceEqual(pin)) problems.Add($"{name}: the declaration is not exactly the reviewed parameter list");
        }
        var itemArgs = new List<string>(); var lockArgs = new List<string>();
        foreach (var t in new[] { main, epoch })
        {
            foreach (var c in GuardScan.CallSites(t, "ItemAsync").Where(c => !c.IsDeclaration)) itemArgs.Add(c.Args is { Count: > 3 } ? Norm(c.Args[3]) : "?");
            foreach (var c in GuardScan.CallSites(t, "LockPositionsAsync").Where(c => !c.IsDeclaration)) lockArgs.Add(c.Args is { Count: > 2 } ? Norm(c.Args[2]) : "?");
        }
        if (!itemArgs.Order(StringComparer.Ordinal).SequenceEqual(new[] { "false", "request.TrackedItemsAccepted", "request.TrackedItemsAccepted", "request.TrackedItemsAccepted", "trackedAccepted" }.Order(StringComparer.Ordinal))) problems.Add("ItemAsync opt-in arguments differ from the reviewed set: " + string.Join(" | ", itemArgs));
        if (!lockArgs.Order(StringComparer.Ordinal).SequenceEqual(new[] { "false", "false", "false", "request.TrackedItemsAccepted", "request.TrackedItemsAccepted", "request.TrackedItemsAccepted", "request.TrackedItemsAccepted", "trackedItemsAccepted" }.Order(StringComparer.Ordinal))) problems.Add("LockPositionsAsync opt-in arguments differ from the reviewed set: " + string.Join(" | ", lockArgs));
        // M-29: the engine files do NOT build requests, use `with`, or assign to a request parameter (decoded code; the exemption of OptInProblems rests on this)
        foreach (var (label, t) in new[] { ("InventoryCostingService.cs", main), ("InventoryCostingService.Epoch.cs", epoch) })
        {
            var code = GuardScan.CodeOnly(t);
            if (Regex.IsMatch(code, @"\bCosting(Receipt|Issue|Transfer|Reversal)Request\s*\(")) problems.Add($"{label}: a positional request construction in the engine");
            if (Regex.IsMatch(code, @"\bnew\s+Costing(Receipt|Issue|Transfer|Reversal)Request\b")) problems.Add($"{label}: a request is constructed in the engine");
            foreach (Match w in Regex.Matches(code, @"\bwith\s*\{"))                                                // balanced braces: a nested initializer cannot hide the opt-in (L-32)
            {
                int depth = 0, i = w.Index + w.Length - 1; var from = i;
                for (; i < code.Length; i++) { if (code[i] == '{') depth++; else if (code[i] == '}' && --depth == 0) break; }
                if (Regex.IsMatch(code[from..Math.Min(i + 1, code.Length)], "trackedItemsAccepted", RegexOptions.IgnoreCase)) problems.Add($"{label}: a with-expression that sets the opt-in in the engine");
            }
            if (Regex.IsMatch(code, @"\(\s*[^()]*\brequest\b[^()]*\)\s*=(?![=>])") || Regex.IsMatch(code, @"\b(ref|out)\s+(var\s+)?request\b")) problems.Add($"{label}: a deconstruction, ref or out use of a request parameter in the engine");
            if (Regex.IsMatch(code, @"(?<![\w.])request\s*(\?\?|[|&^+\-*/%]|<<|>>)?=(?![=>])")) problems.Add($"{label}: an assignment to a request parameter in the engine");
        }
        // M-29 (terminating pin): the decoded code of both engine files is pinned by content hash; any change to the engine body trips it (see the failure text)
        // M-30: the request records are pinned too (content hash below) and may not declare ANY member of the opt-in name besides the four defaulted-off positional parameters
        var mcode = GuardScan.CodeOnly(model);
        if (Regex.Matches(mcode, @"trackedItemsAccepted|trackedAccepted", RegexOptions.IgnoreCase).Count != 4 || Regex.Matches(mcode, @"bool TrackedItemsAccepted = false\)").Count != 4) problems.Add("CostingModel.cs: the opt-in appears other than as the four defaulted-off positional record parameters (a body member re-declares it)");
        var hash = EngineContentHash(main, epoch, model);
        if (hash != ReviewedEngineContentHash) problems.Add($"engine content hash {hash} differs from the reviewed {ReviewedEngineContentHash}. This pin covers EVERY change of Costing/InventoryCostingService*.cs: after an intended change has been independently reviewed (the opt-in default, refusal sites and request handling above all), recompute the value (the actual hash is printed here) and replace ReviewedEngineContentHash in the same reviewed commit.");
        return problems;
    }

    /// <summary>SHA-256 over the whitespace-normalised decoded code (comments, directives and format characters removed, escapes decoded; whitespace INSIDE string literals is also collapsed) of the two engine files and CostingModel.cs (the request records), in that order.</summary>
    internal static string EngineContentHash(string main, string epoch, string? model = null)
    {
        model ??= RealCostingModel();
        static string N(string t) => Regex.Replace(GuardScan.CodeOnly(t), @"\s+", " ").Trim();
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(N(main) + "\n--\n" + N(epoch) + "\n--\n" + N(model)))).ToLowerInvariant();
    }

    internal const string ReviewedEngineContentHash = "450de7b74fa2844f280a026063dc66eb67ad3a3681dbc23f4c2f018a35c607dc";

    [Fact]
    public void The_opt_in_defaults_to_off_on_every_request_and_on_the_position_lock_helper()
    {
        var costing = Path.Combine(Backend(), "Hasm.Infrastructure", "Costing");
        var model = GuardScan.CodeOnly(File.ReadAllText(Path.Combine(costing, "CostingModel.cs")));
        Assert.Equal(4, Regex.Matches(model, @"bool TrackedItemsAccepted = false\)").Count);
        var main = File.ReadAllText(Path.Combine(costing, "InventoryCostingService.cs")); var epoch = File.ReadAllText(Path.Combine(costing, "InventoryCostingService.Epoch.cs"));
        var engineProblems = EngineOptInProblems(main, epoch); Assert.True(engineProblems.Count == 0, string.Join("\n", engineProblems));
        // M-27 mutants ME' and ME2 (reviewer): the public helper ignores its parameter and forwards an always-true field; both refusal sites read an always-true field
        var mep = main.Replace("bool trackedItemsAccepted = false)", "bool tia = false)");
        Assert.NotEqual(main, mep);
        Assert.NotEmpty(EngineOptInProblems(mep + "\n    // private readonly bool trackedItemsAccepted = true;", epoch));
        var meField = main.Replace("bool trackedItemsAccepted = false)", "bool tia = false)").Replace("private async Task<ItemFacts> ItemAsync(", "private readonly bool trackedItemsAccepted = true;\n    private async Task<ItemFacts> ItemAsync(");
        Assert.NotEqual(main, meField);
        Assert.NotEmpty(EngineOptInProblems(meField, epoch));
        var me2 = main.Replace("bool requireDecidedPolicy, bool trackedAccepted, CancellationToken ct)", "bool requireDecidedPolicy, bool ta, CancellationToken ct)").Replace("private async Task<ItemFacts> ItemAsync(", "private bool trackedAccepted = true;\n    private async Task<ItemFacts> ItemAsync(");
        Assert.NotEqual(main, me2);
        Assert.NotEmpty(EngineOptInProblems(me2, epoch));
        // a comment cannot satisfy the default-off check (it used to be a raw Contains)
        Assert.NotEmpty(EngineOptInProblems(main.Replace("bool trackedItemsAccepted = false)", "bool trackedItemsAccepted = true) /* bool trackedItemsAccepted = false) */"), epoch));
        Assert.NotEmpty(EngineOptInProblems(main.Replace("CancellationToken ct = default, bool trackedItemsAccepted = false)", "CancellationToken ct = default, bool trackedItemsAccepted = true)") + "\n// bool trackedItemsAccepted = false)", epoch));
        Assert.NotEmpty(EngineOptInProblems(main + "\nclass Zz { const bool trackedAccepted = true; }", epoch));
        Assert.NotEmpty(EngineOptInProblems(main + "\nclass Zz { bool trackedItemsAccepted { get; } = true; }", epoch));
        // M-29 forms (reviewer MR1 is in TrackingOptInCallSiteScanTests; MR2 and the data-flow class MR3): a positional request with no opt-in token reassigned to `request`, a with-expression, an item fact forced to untracked
        var anchor = "public async Task<CostingResult> IssueAsync(CompanyAuditedWork work, Guid actor, CostingIssueRequest request, CancellationToken ct = default)\n    {";
        Assert.Contains(anchor, main.Replace("\r\n", "\n"));
        var mainLf = main.Replace("\r\n", "\n");
        var mr2 = mainLf.Replace(anchor, anchor + "\n        request = new CostingIssueRequest(request.Key, request.EffectiveDate, request.Source, request.Lines, false, true);");
        Assert.NotEmpty(EngineOptInProblems(mr2, epoch));
        Assert.Contains(EngineOptInProblems(mr2, epoch), x => x.Contains("positional request construction") || x.Contains("assignment to a request"));
        Assert.Contains(EngineOptInProblems(mainLf.Replace(anchor, anchor + "\n        request = request with { Provisional = false };"), epoch), x => x.Contains("assignment to a request"));
        Assert.Contains(EngineOptInProblems(mainLf.Replace(anchor, anchor + "\n        var r2 = request with { TrackedItemsAccepted = true };"), epoch), x => x.Contains("with-expression that sets the opt-in"));
        Assert.Contains(EngineOptInProblems(mainLf.Replace("if (f.Tracked && !trackedAccepted)", "if (false && f.Tracked && !trackedAccepted)"), epoch), x => x.Contains("content hash"));   // MR3-like data flow: only the content pin sees it
        Assert.Contains(EngineOptInProblems(mainLf.Replace("f.Tracked", "(f.Tracked && Zz())"), epoch), x => x.Contains("content hash"));
        Assert.Empty(EngineOptInProblems(mainLf + "\n// a comment does not change the pinned hash   \n", epoch));           // comments and whitespace are normalised away
        Assert.Equal(EngineContentHash(main, epoch), EngineContentHash(main.Replace("\n", "\r\n"), epoch));
        // M-30 (reviewer MM1): a body member re-declaring the opt-in in a request record, and any other change of the records, is refused / hash-pinned
        var modelLf = RealCostingModel().Replace("\r\n", "\n");
        var mm1 = modelLf.Replace("public sealed record CostingIssueRequest(string Key, DateOnly EffectiveDate, CostingSource? Source, IReadOnlyList<CostingIssueLine> Lines, bool Provisional = false, bool TrackedItemsAccepted = false)\n{", "public sealed record CostingIssueRequest(string Key, DateOnly EffectiveDate, CostingSource? Source, IReadOnlyList<CostingIssueLine> Lines, bool Provisional = false, bool TrackedItemsAccepted = false)\n{\n    public bool TrackedItemsAccepted { get; init; } = true;");
        Assert.NotEqual(modelLf, mm1);
        Assert.Contains(EngineOptInProblems(main, epoch, mm1), x => x.Contains("re-declares it"));
        Assert.Contains(EngineOptInProblems(main, epoch, modelLf.Replace("bool Provisional = false, bool TrackedItemsAccepted = false)", "bool Provisional = false, bool TrackedItemsAccepted = true)")), x => x.Contains("re-declares it"));
        Assert.Contains(EngineOptInProblems(main, epoch, modelLf.Replace("internal EpochWriteScope? EpochScope { get; init; }", "internal EpochWriteScope? EpochScope { get; init; }\n    public int Zz => 1;")), x => x.Contains("content hash"));
        Assert.Empty(EngineOptInProblems(main, epoch, modelLf + "\n// comment\n"));
        // L-32: nested-initializer with, deconstruction, ref/out use of the request parameter
        Assert.Contains(EngineOptInProblems(mainLf.Replace(anchor, anchor + "\n        var r3 = request with { Lines = { x = { TrackedItemsAccepted = true } } };"), epoch), x => x.Contains("with-expression that sets the opt-in"));
        Assert.Contains(EngineOptInProblems(mainLf.Replace(anchor, anchor + "\n        (request, var zz) = (request with { Provisional = true }, 1);"), epoch), x => x.Contains("deconstruction, ref or out"));
        Assert.Contains(EngineOptInProblems(mainLf.Replace(anchor, anchor + "\n        Zz(ref request);"), epoch), x => x.Contains("deconstruction, ref or out"));
        // L-35: the NuGetPackageRoot VALUE must be a plain absolute folder path (a forged gitignored obj file remains near-inherent, see the report)
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">$(Evil)/x/</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.NotEmpty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">relative/path/</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.Empty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">/root/.nuget/packages/</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.Empty(GeneratedMsbuildProblems("<Project><PropertyGroup><NuGetPackageRoot Condition=\" '$(NuGetPackageRoot)' == '' \">C:\\Users\\x\\.nuget\\packages\\</NuGetPackageRoot></PropertyGroup></Project>"));
        Assert.Contains(EngineOptInProblems(mainLf + "\nclass Zz { }", epoch), x => x.Contains("ReviewedEngineContentHash") && x.Contains("independently reviewed"));   // the failure text tells a maintainer how to re-pin
    }
}
