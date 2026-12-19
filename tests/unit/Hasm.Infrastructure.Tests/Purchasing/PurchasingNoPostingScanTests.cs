namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>
/// B2-PUR-7 (PHASE-3.15 S12, D-214): no file under Purchasing/ outside the reviewed allow-list may reference a journal, stock-posting or ledger write API.
/// A NEW file must not extend the allow-list without a PROGRESS.md reason (docs/evidence/lb-next-b2/n5b/PROGRESS.md).
/// </summary>
public class PurchasingNoPostingScanTests
{
    internal static readonly string[] ForbiddenTokens =
    [
        "JournalService", "JournalManagementService", "InventoryCostingService", "CompanyAuditedTransactions", "Npgsql", "INSERT INTO", "IReservationReversalPoster", "PostAsync(",
    ];

    /// <summary>Reviewed set at the Batch 2 base: each entry references a token for the stated reason.</summary>
    internal static readonly Dictionary<string, string> AllowList = new(StringComparer.Ordinal)
    {
        ["PurchaseDocumentService.cs"] = "document store (Npgsql, document rows and events only; no journal and no cost entry)",
        ["PurchaseDocumentManagementService.cs"] = "management façade over the document store (reviewed, no posting)",
        ["SupplierInvoiceClearingService.cs"] = "clearing orchestration over the S6 matcher; posts only through the reviewed gate seam, closed by D-214",
        ["PurchaseSealedPrices.cs"] = "sealed price snapshot reader (Npgsql read)",
        ["SqlSupplierInvoiceClearingReader.cs"] = "N-6: read-only adapter of the 0076 clearing register facts (Npgsql SELECT only; see NarrowAdapters)",
        ["SqlSupplierInvoiceClearingWriter.cs"] = "N-6: append adapter of the 0076 register inside the CALLER's audited work (Npgsql; INSERT only into the clearing register table; posting stays the caller's job; see NarrowAdapters)",
        ["PurchaseReturnPlanner.cs"] = "return plan: builds journal LINES as plan values, performs no write",
        ["SqlGrniReadSession.cs"] = "S-2 (Q-L7): read-only GRNI read session: Npgsql SELECT on one REPEATABLE READ, READ ONLY transaction it never commits; pinned by Grni_read_session_files_are_read_only below",
        ["SqlGrniReadSessionFactory.cs"] = "S-2 (Q-L7): opens that session (connection, REPEATABLE READ, SET TRANSACTION READ ONLY); no write; pinned by Grni_read_session_files_are_read_only below",
    };

    /// <summary>
    /// N-6 (review M-1): the two SQL clearing adapters are allow-listed for Npgsql and register writes ONLY. Matching is case-insensitive over text normalised for SQL comments and string concatenation. Every OTHER forbidden token stays out; the
    /// only write is the Writer's INSERT into the clearing register <c>{SIC.Table}</c> (UPDATE, DELETE, MERGE and TRUNCATE are refused everywhere, and the Reader writes nothing); no literal physical table name; the <c>using</c> lines are pinned exactly (an alias such as <c>using SIC = ...JournalEntry</c> fails);
    /// every function-like call inside a SQL literal must be on the reviewed list (a writing SQL function fails); no transaction control or connection of their own.
    /// </summary>
    internal static readonly string[] NarrowAdapters = ["SqlSupplierInvoiceClearingReader.cs", "SqlSupplierInvoiceClearingWriter.cs"];
    internal static readonly string[] AdapterTolerated = ["Npgsql", "INSERT INTO"];
    /// <summary>The Writer may only INSERT into the register; the Reader may write nothing.</summary>
    internal static IReadOnlyCollection<string> AllowedWriteTargets(string file) => file == "SqlSupplierInvoiceClearingWriter.cs" ? ["INSERT INTO {SIC.Table}"] : [];
    internal static readonly string[] AllowedSqlFunctions = ["coalesce", "sum", "btrim", "repeat", "ROW", "FILTER", "txid_current", "VALUES", "{SIC.Table}", "{SIC.FnHash}"];
    private const string Ns = "using Hasm.Infrastructure.CompanyDatabase.CompanySchema";
    internal static readonly string[] PinnedUsings =
    [
        "using Hasm.Infrastructure.CompanyDatabase;", "using Npgsql;",
        "using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;", "using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;",
        "using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;", "using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;",
    ];

    internal static IReadOnlyList<string> NarrowViolations(IEnumerable<(string Name, string Text)> files) =>
        files.Where(f => NarrowAdapters.Contains(f.Name) && NarrowProblems(f.Name, f.Text).Count > 0).Select(f => f.Name).Order().ToList();

    internal static readonly System.Text.RegularExpressions.Regex ReviewedHoles = new(@"^\{((SIC|CD|CL|RV|DPE)\.\w+|args)\}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    internal static IReadOnlyList<string> NarrowProblems(string file, string text)
    {
        var p = new List<string>();
        var views = GuardScan.Views(text);
        foreach (var t in ForbiddenTokens.Except(AdapterTolerated)) if (text.Contains(t, StringComparison.OrdinalIgnoreCase) || views.Any(v => v.Contains(t, StringComparison.OrdinalIgnoreCase))) p.Add("token " + t);
        p.AddRange(GuardScan.ForeignWrites(text, AllowedWriteTargets(file)).Select(w => "write " + w));
        p.AddRange(GuardScan.PhysicalNames(text, []).Select(n => "physical " + n));
        if (!GuardScan.UsingLines(text).SequenceEqual(PinnedUsings)) p.Add("using lines differ");
        p.AddRange(GuardScan.UnlistedSqlCalls(text, AllowedSqlFunctions, ReviewedHoles).Select(f => "sql call " + f));
        foreach (var v in views)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(v, @"BeginTransaction|\.Commit(Async)?\(|new\s+NpgsqlConnection|OpenAsync|\.Open\(\)|\.(PostAsync|AppendAuditAsync)\s*\(|\b(PERFORM|CALL)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) p.Add("transaction control or post");
            if (GuardScan.CopyApi.IsMatch(v)) p.Add("copy api");
        }
        var code = GuardScan.CodeOnly(text);
        if (GuardScan.Lex(text).Directives.Count > 0) p.Add("preprocessor directive");
        if (GuardScan.Lex(text) is var lx && (lx.IdentifierEscapes > 0 || lx.FormatChars > 0)) p.Add("unicode escape or invisible format character in an identifier");
        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\bpartial\b")) p.Add("partial class (a part elsewhere is invisible to a folder scan)");
        return p.Distinct().ToList();
    }

    [Fact] public void Narrow_sql_adapters_keep_every_non_register_forbidden_token_out_and_write_only_the_register_table() { Assert.Empty(NarrowViolations(Sources())); }

    [Fact]
    public void Mutation_proof_a_posting_or_foreign_write_in_a_narrow_adapter_fails_the_narrow_scan()
    {
        foreach (var name in NarrowAdapters)
        {
            var src = Sources().First(s => s.Item1 == name);
            Assert.Empty(NarrowViolations([src]));
            foreach (var bad in new[]
            {
                "journals.PostAsync(x);", "var j = new JournalService();", "INSERT INTO {JE.Table} (a) VALUES (1)", "var t = costing as InventoryCostingService;", "conn.BeginTransaction();", "x.Commit();",
                "var q = \"insert into {JE.Table} (a) values (1)\";", "var q = \"INSERT/**/INTO {JE.Table} (a) values (1)\";", "var q = \"INSERT\n-- c\nINTO {JE.Table} (a)\";", "var q = \"UPDATE t_85678713 SET a = 1\";",
                "var q = \"update {SIC.Table} set a = 1\";", "var q = \"DELETE FROM {SIC.Table}\";", "var q = \"INSERT INTO {SIC.Table} (a)\" + \"x\"; var r = \"MERGE INTO {SIC.Table} USING y\";", "var q = \"MERGE INTO {JE.Table} USING x ON true\";", "var q = \"Delete From {JE.Table}\";", "var q = \"TRUNCATE {JE.Table}\";", "var q = \"INSERT \" + \"INTO {JE.Table} (a)\";",
                "var q = \"insert into t_deadbeef (a) values (1)\";", "var q = \"SELECT post_everything(1)\";", "var q = \"SELECT nextval('s')\";",
                "var a = \"/*\"; var q = $\"INSERT INTO {JE.Table} SELECT 1\"; var b = \"*/\";", "var u = \"http://x\"; work.Connection.BeginTransaction();", "var q = \"SELECT 1 --\\ninsert into {JE.Table} (a)\";", "var q = \"SELECT 1 --\\nUPDATE {JE.Table} SET a = 1\";",
                "using SIC = global::Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;", "namespace X; using SIC = global :: A.B;", "var q = \"SELECT \\\"f_post_entry\\\"(1)\";", "var fn = \"f_post_entry(@x)\"; var q = $\"SELECT {fn}\";", "var q = \"call f_post()\";", "var q = \"Perform f_post()\";",
                "var s = $\"{\"/*\"}\"; var q = \"insert into {JE.Table} (a)\"; var t = $\"{\"*/\"}\";", "var s = $\"{\"//\"}\"; work.Connection.BeginTransaction();", "var s = $@\"{\"//\"}\"; var q = \"SELECT f_post_entry(1)\";", "var s = $\"{\"//\"}\"; call f_post();",
                "x--; var q = \"insert/**/into {JE.Table} (a)\";", "x--; var q = $\"INSERT/**/INTO {JE.Table} (a)\";", "var q = \"SELECT f_post_entry/**/(1)\";", "var c = '\"'; var q = \"SELECT f_post_entry(1)\";", "var q = \"COMMIT\";", "var q = \"commit\";", "var j = new Journal\u00ADService();", "var j = new Journal\u200DService();", "var j = new Journal\\u00ADService();", "var q = \"x\"; var t = new Jour\u2060nalService();", "var j = new Journal\\u0053ervice();", "var q = \"x\"; var t = new \\u004Aournal\\u0053ervice();", "#region \"\nvar q = \"insert into {JE.Table} (a)\";\n#endregion \"", "var a = @\"\"\"\"; var q = \"insert into {JE.Table} (a)\"; var b = \"x\";", "var q = \"\\x0069nsert into {JE.Table} (a)\";", "var q = \"/* a /* b */ c */insert into {JE.Table} (a)\";", "var q = \"DROP TABLE {JE.Table}\";", "var q = $@\"update \"\"{T}\"\" set a = 1\";",
                "using @SIC = global::Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;", "namespace Q; using @SIC = global::A.B;", "var q = $\"SELECT {fn}\";", "var q = $\"{\"SELECT\"} 1\";",
                "var s = $\"\"\"{(\"/*\")}\"\"\"; var q = \"insert into {JE.Table} (a)\";",
                "var q = \"COPY {JE.Table} FROM STDIN (FORMAT BINARY)\";", "var w = conn.BeginBinaryImport(\"x\");", "var j = new Jour\\u006EalService();", "partial class Z { }", "var q = \"SELECT lower(a) FROM {SIC.Table}\";", "var q = \"select journalservice\";",
            })
                Assert.True(NarrowViolations([(name, src.Item2 + "\n" + bad)]).Contains(name), $"{name} + {bad}");
            // alias redirect and extra using
            Assert.Contains(name, NarrowViolations([(name, src.Item2.Replace("CompanySchema.SupplierInvoiceClearing;", "CompanySchema.JournalEntry;"))]));
            Assert.Contains(name, NarrowViolations([(name, "using Hasm.Infrastructure.Ledger;\n" + src.Item2)]));
        }
    }

    internal static IReadOnlyList<string> Violations(IEnumerable<(string Name, string Text)> files) =>
        files.Where(f => !AllowList.ContainsKey(f.Name) && (ForbiddenTokens.Any(t => f.Text.Contains(t, StringComparison.Ordinal) || GuardScan.CodeOnly(f.Text).Contains(t, StringComparison.Ordinal)) || SqlWriteForm(f.Text))).Select(f => f.Name).Order().ToList();

    /// <summary>N-6 (review M-1): the token list is case-sensitive; a SQL write in any case, split by a comment or by string concatenation (also in a new partial-class file) is a violation too.</summary>
    internal static bool SqlWriteForm(string text) =>
        GuardScan.Views(text).Any(v => System.Text.RegularExpressions.Regex.IsMatch(v, @"(?i)\b(insert\s+into|delete\s+from|merge\s+into|truncate\s+table)\b|\bupdate\s+(?:only\s+)?(""?\{[^}]*\}""?|[\w.""]+)\s+set\b|\b(alter|drop|create)\s+(or\s+replace\s+)?(table|trigger|function|schema|index|view)\b")) || GuardScan.Views(text).Any(v => GuardScan.CopyApi.IsMatch(v));

    private static string Root() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent; return d!.FullName; }
    private static IEnumerable<(string, string)> Sources() => Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Purchasing"), "*.cs", SearchOption.AllDirectories).Select(p => (Path.GetFileName(p), File.ReadAllText(p)));

    [Fact] public void Purchasing_sources_outside_allow_list_reference_no_write_api() { Assert.Empty(Violations(Sources())); }

    internal static readonly string[] GrniSessionFiles = ["SqlGrniReadSession.cs", "SqlGrniReadSessionFactory.cs"];
    private static readonly string[] FactoryUsings = ["using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Ledger;", "using Npgsql;"];
    private static readonly string[] SessionUsings =
    [
        "using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Ledger;", "using Npgsql;",
        "using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;", "using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;",
        "using DPE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;", "using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;",
    ];

    /// <summary>
    /// S-2 (Q-C15, review M-2): the narrow-adapter bar for the two GRNI session files. Every forbidden token except the tolerated Npgsql stays out, no write of any kind, no physical table name, pinned usings, no SQL call outside reviewed holes
    /// (so no f_post_* or other function), no COMMIT/ROLLBACK/SAVEPOINT/READ WRITE/session change in a SQL text, no own connection, no .Commit, no copy API; the session never begins a transaction or opens a connection (the factory has exactly one
    /// BeginTransactionAsync and obtains the connection only from the resolver), and the READ ONLY statement stays in the factory.
    /// </summary>
    internal static IReadOnlyList<string> GrniSessionProblems(string file, string text)
    {
        var p = new List<string>();
        var views = GuardScan.Views(text);
        foreach (var t in ForbiddenTokens.Except(["Npgsql"])) if (text.Contains(t, StringComparison.OrdinalIgnoreCase) || views.Any(v => v.Contains(t, StringComparison.OrdinalIgnoreCase))) p.Add("token " + t);
        if (SqlWriteForm(text)) p.Add("sql write form");
        p.AddRange(GuardScan.ForeignWrites(text, []).Select(w => "write " + w));
        p.AddRange(GuardScan.PhysicalNames(text, []).Select(n => "physical " + n));
        if (!GuardScan.UsingLines(text).SequenceEqual(file == "SqlGrniReadSession.cs" ? SessionUsings : FactoryUsings)) p.Add("using lines differ");
        p.AddRange(GuardScan.UnlistedSqlCalls(text, ["AND", "EXISTS"], ReviewedHoles).Select(f => "sql call " + f));
        foreach (var s in GuardScan.SqlTexts(GuardScan.Lex(text)))
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"(?i)\b(COMMIT|ROLLBACK|SAVEPOINT|RELEASE|ABORT)\b|\bREAD\s+WRITE\b|\bf_post|\bset_config\b|\bSET\s+(SESSION|LOCAL|ROLE)\b")) p.Add("transaction control or session change in sql text");
        foreach (var v in views)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(v, @"\.Commit(Async)?\(|new\s+NpgsqlConnection|\.Open\(\)|\.(PostAsync|AppendAuditAsync)\s*\(|\b(PERFORM|CALL)\b|\bf_post", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) p.Add("commit, own connection or post");
            if (GuardScan.CopyApi.IsMatch(v)) p.Add("copy api");
        }
        var code = GuardScan.CodeOnly(text);
        var begins = System.Text.RegularExpressions.Regex.Matches(code, "BeginTransaction").Count;
        var opens = System.Text.RegularExpressions.Regex.Matches(code, "OpenAsync").Count;
        var ownership = file == "SqlGrniReadSession.cs" ? begins + opens == 0 : begins == 1 && opens == 1 && code.Contains("resolver.OpenAsync(", StringComparison.Ordinal) && text.Contains("SET TRANSACTION READ ONLY", StringComparison.Ordinal);
        if (!ownership) p.Add("transaction or connection ownership");
        if (GuardScan.Lex(text).Directives.Count > 0) p.Add("preprocessor directive");
        if (code.Contains("\\u", StringComparison.Ordinal) || code.Contains("\\U", StringComparison.Ordinal)) p.Add("unicode escape");
        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\bpartial\b")) p.Add("partial class");
        return p.Distinct().ToList();
    }

    /// <summary>S-2: the two allow-listed GRNI session files stay read only (narrow-adapter bar, see <see cref="GrniSessionProblems"/>).</summary>
    [Fact]
    public void Grni_read_session_files_are_read_only()
    {
        foreach (var name in GrniSessionFiles) Assert.Empty(GrniSessionProblems(name, Sources().Single(s => s.Item1 == name).Item2));
        Assert.Contains("finally { await _connection.DisposeAsync(); }", Sources().Single(s => s.Item1 == "SqlGrniReadSession.cs").Item2, StringComparison.Ordinal);   // Q-C15 L-6: the connection is disposed even if the transaction dispose throws
    }

    /// <summary>Mutation proof (Q-C15 M-2): each of these additions to a real session file must be reported.</summary>
    [Fact]
    public void Mutation_proof_grni_session_scan_catches_commit_post_connection_and_write_forms()
    {
        foreach (var name in GrniSessionFiles)
        {
            var text = Sources().Single(s => s.Item1 == name).Item2;
            foreach (var bad in new[]
            {
                "var q = \"COMMIT\";", "var q = \"rollback\";", "var q = \"SAVEPOINT a\";", "var q = \"SET TRANSACTION READ WRITE\";", "var q = \"SELECT f_post_entry(1)\";", "var q = \"SELECT 1\" + \"; COMMIT\";",
                "var c = new NpgsqlConnection(\"x\");", "x.Commit();", "await x.CommitAsync();", "var q = \"INSERT INTO t_1 (a) VALUES (1)\";", "var q = \"update t_1 set a = 1\";", "var q = \"SELECT nextval('s')\";",
                "var j = new JournalService();", "using Hasm.Infrastructure.Purchasing;", "await conn.BeginTransactionAsync();", "await conn.OpenAsync();", "var q = \"SET ROLE x\";", "var q = \"SELECT set_config('a','b',false)\";",
            })
                Assert.True(GrniSessionProblems(name, text + "\n" + bad).Count > 0, $"{name} + {bad}");
        }
        var factory = Sources().Single(s => s.Item1 == "SqlGrniReadSessionFactory.cs").Item2;
        Assert.NotEmpty(GrniSessionProblems("SqlGrniReadSessionFactory.cs", factory.Replace("SET TRANSACTION READ ONLY", "SET TRANSACTION")));
    }

    /// <summary>Q-C15 L-1: the allow-list is keyed by file name, so a same-named file in a subfolder would escape it: no two files under Purchasing/ may share a name.</summary>
    [Fact]
    public void Purchasing_sources_have_unique_file_names_so_the_name_keyed_allow_list_cannot_be_evaded()
    {
        Assert.Empty(DuplicateNames(Sources()));
        Assert.Equal(["SqlGrniReadSession.cs"], DuplicateNames([("SqlGrniReadSession.cs", ""), ("SqlGrniReadSession.cs", "")]).ToList());   // the check itself detects a duplicate
    }

    private static IEnumerable<string> DuplicateNames(IEnumerable<(string, string)> files) => files.GroupBy(f => f.Item1, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key);

    [Fact] public void Allow_list_entries_exist_and_carry_a_reason() { foreach (var (k, v) in AllowList) { Assert.False(string.IsNullOrWhiteSpace(v)); Assert.Contains(Sources(), s => s.Item1 == k); } }

    [Fact]
    public void Mutation_proof_forbidden_token_added_to_a_planner_copy_fails_the_scan()
    {
        var planner = Sources().First(s => s.Item1 == "GrniCloseProbe.cs");
        Assert.Empty(Violations([planner]));
        foreach (var token in ForbiddenTokens) Assert.Equal(["GrniCloseProbe.cs"], Violations([(planner.Item1, planner.Item2 + "\n// " + token)]));
        foreach (var form in new[] { "var q = \"insert into x (a) values (1)\";", "var q = \"INSERT/**/INTO x (a)\";", "var q = \"INSERT \" + \"INTO x\";", "var q = \"update {T} set a = 1\";", "var q = \"Delete From x\";", "var q = \"MERGE INTO x USING y\";" })
            Assert.Equal(["GrniCloseProbe.cs"], Violations([("GrniCloseProbe.cs", planner.Item2 + "\n" + form)]));
        foreach (var form in new[] { "x--; var q = \"insert/**/into x (a)\";", "var s = $\"{\"/*\"}\"; var q = \"insert into x (a)\"; var t = $\"{\"*/\"}\";", "var s = $\"{\"//\"}\"; var q = \"INSERT INTO x\";", "var q = \"COPY x FROM STDIN\";", "var c = '\"'; var q = \"insert into x\";" })
            Assert.Equal(["GrniCloseProbe.cs"], Violations([("GrniCloseProbe.cs", planner.Item2 + "\n" + form)]));
        foreach (var form in new[] { "var j = new Journal\u00ADService();", "var j = new Journal\u200DService();", "var j = new Journal\\u0053ervice();", "var j = new \\u004Aournal\\u0053ervice();" })
            Assert.Equal(["GrniCloseProbe.cs"], Violations([("GrniCloseProbe.cs", planner.Item2 + "\n" + form)]));
        Assert.Equal(["PartialNew.cs"], Violations([("PartialNew.cs", "public partial class PurchaseDocumentService { string q = \"insert into t_1 (a) values (1)\"; }")]));
    }
}
