namespace Hasm.Infrastructure.Tests;

/// <summary>N-6 (reviews M-4, M-7 to M-9): the shared lexer behind every source-text guard. Each case is a compiled-string regression of an evasion form found in review rounds 1 to 3.</summary>
public class GuardScanLexerTests
{
    [Theory]
    [InlineData("var a = \"//\"; X();", "X();")]
    [InlineData("var a = \"/*\"; X(); var b = \"*/\";", "X();")]
    [InlineData("var a = $\"{\"/*\"}\"; X(); var b = $\"{\"*/\"}\";", "X();")]
    [InlineData("var a = $\"{\"//\"}\"; X();", "X();")]
    [InlineData("var a = $@\"{\"//\"}\"; X();", "X();")]
    [InlineData("var a = $\"\"\"{\"//\"}\"\"\"; X();", "X();")]
    [InlineData("var c = '\"'; X(); var d = \"x\";", "X();")]
    [InlineData("var a = \"http://x\"; X();", "X();")]
    [InlineData("var a = @\"c:\\dir\\\"; X();", "X();")]
    [InlineData("var a = \"\\\"//\"; X();", "X();")]
    [InlineData("var a = $\"{x:0.00}//\"; X();", "X();")]
    [InlineData("var a = $\"{{//}}\"; X();", "X();")]
    [InlineData("var a = $\"{(true ? \"a\" : \"b\")}\"; X();", "X();")]
    [InlineData("var a = $\"{Foo(\"}\")}\"; X();", "X();")]
    public void Literal_content_never_hides_the_code_after_it(string source, string visible)
    {
        Assert.Contains(visible, GuardScan.CodeOnly(source));
        Assert.Contains(visible, GuardScan.CodeNoStrings(source));
        Assert.Single(GuardScan.CallSites(source, "X"), c => !c.IsDeclaration);
    }

    [Theory]
    [InlineData("var a = @\"\"\"\"; X(); var b = \"y\";")]
    [InlineData("var a = @\"\"\"x\"\"\"; X();")]
    [InlineData("\n#region \"\nX();\n#endregion \"\n")]
    [InlineData("\n  #pragma warning disable CS1591 \" \nX();")]
    [InlineData("\n#region it's\nX();")]
    public void Verbatim_quotes_and_directive_text_never_desynchronise_the_lexer(string source)
    {
        Assert.Contains("X();", GuardScan.CodeNoStrings(source));
        Assert.Single(GuardScan.CallSites(source, "X"), c => !c.IsDeclaration);
    }

    [Fact]
    public void Unicode_escapes_in_identifiers_are_decoded_once_in_the_lexer_and_literal_text_is_left_alone()
    {
        Assert.Contains("var X = 1;", GuardScan.CodeOnly("var \\u0058 = 1;"));
        Assert.Contains("var X = 1;", GuardScan.CodeNoStrings("var \\u0058 = 1;"));
        Assert.Contains("PlanAsync", GuardScan.CodeNoStrings("x.\\u0050lanAsync(1);"));
        Assert.Contains("PlanAsync", GuardScan.CodeNoStrings("x.\\U00000050lanAsync(1);"));
        Assert.Single(GuardScan.CallSites("await \\u0050repare(a, true);", "Prepare"), c => !c.IsDeclaration);
        Assert.Contains("\\u0058", GuardScan.CodeOnly("var s = \"\\u0058\"; // \\u0058"));               // inside a literal: untouched
        Assert.DoesNotContain("\\u0058", GuardScan.CodeOnly("var s = \"x\"; // \\u0058"));                // inside a comment: removed
        Assert.Contains("\\u00ZZ", GuardScan.CodeOnly("var \\u00ZZ = 1;"));                                     // not a valid escape: left as written
    }

    [Fact]
    public void Invisible_format_characters_are_dropped_from_code_and_counted_but_literal_text_is_kept()
    {
        foreach (var form in new[] { "var X\u00AD = 1;", "var X\u200D = 1;", "var X\u2060 = 1;", "var X\\u00AD = 1;", "var X\\u200D = 1;" })
        {
            var lx = GuardScan.Lex(form);
            Assert.Contains("var X = 1;", lx.Code); Assert.Contains("var X = 1;", lx.Bare);
            Assert.True(lx.FormatChars > 0);
        }
        Assert.True(GuardScan.Lex("var X\\u0058 = 1;").IdentifierEscapes > 0);
        Assert.Equal(0, GuardScan.Lex("var s = \"a\u00ADb\"; // c\u00ADd").FormatChars);                 // literal text and comments are not code
        Assert.Contains("a\u00ADb", GuardScan.CodeOnly("var s = \"a\u00ADb\";"));
        Assert.Single(GuardScan.CallSites("await Prepare\u00ADNeg(a, true);", "PrepareNeg"), c => !c.IsDeclaration);
    }

    [Fact]
    public void Directives_are_collected_and_opaque()
    {
        Assert.Equal(["#region \"", "#endregion \""], GuardScan.Lex("\n#region \"\nvar a = 1;\n#endregion \"\n").Directives);
    }

    [Fact]
    public void Verbatim_identifier_calls_and_non_declaration_shapes_are_calls_and_only_a_full_shape_is_a_declaration()
    {
        Assert.False(GuardScan.CallSites("x.@M(a, true);", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("var q = from d in docs select M(a, d, true);", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("var q = from d in docs group M(a, true) by d;", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("var q = flag?M(a, true):null;", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("var q = flag ? M(a, true) : null;", "M").Single().IsDeclaration);
        Assert.True(GuardScan.CallSites("private async Task<int?> M(Guid a, bool t = false) { return 1; }", "M").Single().IsDeclaration);
        Assert.True(GuardScan.CallSites("int M(int a) => a;", "M").Single().IsDeclaration);
        Assert.True(GuardScan.CallSites("void M<T>(T a) where T : class { }", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("int M(int a);", "M").Single().IsDeclaration);          // no body: fail closed, a call
    }

    [Theory]
    [InlineData("var q = \"\\x0069nsert into {JE.Table} (a)\";")]
    [InlineData("var q = \"\\U00000069nsert into {JE.Table} (a)\";")]
    [InlineData("var q = \"insert\\finto {JE.Table} (a)\";")]
    [InlineData("var q = \"insert\\vinto {JE.Table} (a)\";")]
    [InlineData("var q = \"insert/*/* x */*/ into {JE.Table} (a)\";")]
    [InlineData("var q = \"/* a /* b */ c */insert into {JE.Table} (a)\";")]
    [InlineData("var q = \"ALTER TABLE {JE.Table} DISABLE TRIGGER ALL\";")]
    [InlineData("var q = \"DROP TABLE {JE.Table}\";")]
    [InlineData("var q = \"create or replace function f() returns void\";")]
    [InlineData("var q = $@\"update \"\"{T}\"\" set a = 1\";")]
    public void Sql_escapes_nested_comments_ddl_and_quoted_targets_are_seen(string source) => Assert.NotEmpty(GuardScan.ForeignWrites(source, []));

    [Fact]
    public void Real_comments_are_removed_and_text_inside_literals_is_blanked_in_the_bare_view()
    {
        Assert.DoesNotContain("hidden", GuardScan.CodeOnly("var a = 1; // hidden\n/* hidden */ var b = 2;"));
        Assert.DoesNotContain("secret", GuardScan.CodeNoStrings("var a = \"secret\"; var b = '\"'; var c = $\"secret {x * 0.1} secret\";"));
        Assert.Contains("x * 0.1", GuardScan.CodeNoStrings("var c = $\"secret {x * 0.1} secret\";"));
        Assert.Contains("(double)x", GuardScan.CodeNoStrings("var c = $\"{(double)x}\";"));
        Assert.DoesNotContain("0.00", GuardScan.CodeNoStrings("var c = $\"{x:0.00}\";"));
    }

    [Fact]
    public void Sql_comments_are_removed_inside_literal_text_only_never_across_csharp_code()
    {
        // a C# decrement or "--" string earlier on the line must not remove a following write (review M-8)
        Assert.NotEmpty(GuardScan.ForeignWrites("x--; var q = \"INSERT/**/INTO {JE.Table} (a)\";", []));
        Assert.NotEmpty(GuardScan.ForeignWrites("var d = \"--\"; var q = \"insert/**/into {JE.Table} (a)\";", []));
        Assert.NotEmpty(GuardScan.ForeignWrites("var q = \"SELECT 1 --\\ninsert into {JE.Table} (a)\";", []));
        Assert.NotEmpty(GuardScan.ForeignWrites("var q = \"INSERT\" + \" INTO {JE.Table} (a)\";", []));
        Assert.NotEmpty(GuardScan.ForeignWrites("var q = \"/*\" + \"*/insert into {JE.Table}\";", []));
        Assert.NotEmpty(GuardScan.ForeignWrites("var q = $@\"UPDATE {JE.Table}\r\nSET a = 1\";", []));
        Assert.Empty(GuardScan.ForeignWrites("var q = \"SELECT 1 FOR NO KEY UPDATE OF l\";", []));
        Assert.NotEmpty(GuardScan.UnlistedSqlCalls("var q = \"SELECT f_post_entry/**/(1)\";", []));
        Assert.NotEmpty(GuardScan.UnlistedSqlCalls("var c = '\"'; var q = \"SELECT f_post_entry(1)\";", []));
        Assert.NotEmpty(GuardScan.UnlistedSqlCalls("var q = \"SELECT \\\"f_post_entry\\\"(1)\";", []));
        Assert.NotEmpty(GuardScan.UnlistedSqlCalls("var q = \"commit\";", []));
        Assert.NotEmpty(GuardScan.UnlistedSqlCalls("var q = \"Perform f()\";", []));
    }

    [Fact]
    public void Using_directives_and_aliases_are_found_anywhere_including_verbatim_identifiers()
    {
        Assert.Equal(["using @SIC = global::A.B;"], GuardScan.UsingLines("namespace Q;\nusing @SIC = global::A.B;\nclass C { }"));
        Assert.Equal(["using SIC = global :: A . B ;"], GuardScan.UsingLines("namespace Q; using SIC = global :: A . B ;"));
        Assert.Equal(["global using X;"], GuardScan.UsingLines("global using X;"));
        Assert.Empty(GuardScan.UsingLines("class C { void M() { using var q = new X(); using (var r = new Y()) { } var s = \"using Z = A.B;\"; } }"));
    }

    [Fact]
    public void Call_sites_tell_calls_from_declarations_by_the_type_token()
    {
        Assert.True(GuardScan.CallSites("Task<X?> M(Guid g) { }", "M").Single().IsDeclaration);
        Assert.True(GuardScan.CallSites("private async Task M(Guid g) { }", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("var r = await M(Wrap(w, 1), a);", "M").Single().IsDeclaration);
        Assert.False(GuardScan.CallSites("x.M(work as W, a);", "M").Single().IsDeclaration);
        Assert.Equal(["work as W", "a"], GuardScan.CallSites("var r = M(work as W, a);", "M").Single().Args!);
        Assert.Null(GuardScan.CallSites("var g = x.M;", "M").Single().Args);
    }
}
