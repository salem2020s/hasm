using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Notes;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Personal notes (W2-S8, D-306, system migration 0044): deterministic opaque names, an additive migration, the runtime grant, the text validator and the limits.</summary>
public class PersonalNoteSchemaTests
{
    private const int Version = 44;

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.system.personal-note.v1:" + token)))[..8].ToLowerInvariant();
    }

    [Fact]
    public void The_names_are_the_deterministic_derivation_of_their_tokens_and_unique()
    {
        var all = typeof(SystemSchema.PersonalNote).GetFields().Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
        Assert.Equal(17, all.Count);
        foreach (var (field, name) in all)
        {
            var token = field == "Table" ? "PersonalNote" : "PersonalNote." + field;
            Assert.Equal(Derive(token), name);
            Assert.Equal(name, SystemSchema.Map[field == "Table" ? "PersonalNote.Table" : token]);
        }
        Assert.Equal(all.Count, all.Values.Distinct().Count());
        Assert.Equal(SystemSchema.Map.Count, SystemSchema.Map.Values.Distinct().Count());
        var elsewhere = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Where(s => s.Version != Version).Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        foreach (var name in all.Values) Assert.DoesNotContain(name, elsewhere);
    }

    [Fact]
    public void The_migration_is_additive_and_creates_only_the_table_its_indexes_and_the_revoke()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == Version);
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        Assert.Single(Regex.Matches(sql, @"\bCREATE\s+TABLE\b"));
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE\s+(UNIQUE\s+)?INDEX\b").Count);
        Assert.DoesNotMatch(new Regex(@"\b(OR\s+REPLACE|DROP|ALTER|INSERT|UPDATE|DELETE|DISABLE|ENABLE|TRIGGER|FUNCTION|EXECUTE|SECURITY\s+DEFINER|search_path|set_config)\b|\bTRUNCATE\b", RegexOptions.IgnoreCase), sql);
        Assert.Empty(Regex.Matches(sql, @"\bpg_\w+"));
        Assert.Contains($"REVOKE ALL ON TABLE {SystemSchema.PersonalNote.Table} FROM PUBLIC", sql);
        Assert.Contains($"REFERENCES {SystemSchema.User.Table} ({SystemSchema.User.Id})", sql);
        Assert.Contains($"octet_length({SystemSchema.PersonalNote.Body}) <= 60000", sql);
        MigrationGuard.EnsureAcceptable(script.Name, script.Sql);
    }

    [Fact]
    public void The_runtime_account_may_read_insert_and_delete_and_update_only_title_body_revision_and_time()
    {
        var grant = SystemRuntimePrivileges.Tables.Single(t => t.Logical == "PersonalNote");
        Assert.Equal(SystemSchema.PersonalNote.Table, grant.Table);
        Assert.Equal(["SELECT", "INSERT", "DELETE"], grant.Privileges);
        Assert.Equal([SystemSchema.PersonalNote.Title, SystemSchema.PersonalNote.Body, SystemSchema.PersonalNote.Revision, SystemSchema.PersonalNote.UpdatedAtUtc], grant.UpdateColumns);
    }

    [Theory]
    [InlineData("ملاحظة عن المورّد ١٢٣", false, true)]
    [InlineData("a‏b؜c", false, true)]                 // right-to-left and Arabic letter marks are kept
    [InlineData("line1\nline2\r\n\tx", true, true)]               // layout characters only where allowed
    [InlineData("line1\nline2", false, false)]
    [InlineData("a\u0000b", true, false)]                          // control
    [InlineData("a‮b", true, false)]                          // bidi override (format)
    [InlineData("a​b", true, false)]                          // zero width space (format)
    [InlineData("a\u2028b", true, false)]                          // line separator
    [InlineData("ab", true, false)]                          // private use
    [InlineData("a￾b", true, false)]                          // noncharacter
    [InlineData("ok \U0001F600", true, true)]                     // an emoji pair is kept
    [InlineData("\U0001F469\u200D\U0001F4BB \U0001F3F3\uFE0F\u200D\U0001F308", false, true)]   // ZWJ emoji sequences (woman technologist, rainbow flag)
    [InlineData("می\u200Cخواهم", false, true)]                    // Persian zero width non-joiner
    [InlineData("a\u200Db\u200Cc", true, true)]
    [InlineData("a\u2060b", true, false)]                          // word joiner (other invisible format characters stay refused)
    [InlineData("a\U000E0041", true, false)]                      // tag character (format, supplementary plane)
    public void Text_is_judged_per_code_point(string text, bool allowLayout, bool expected) => Assert.Equal(expected, PersonalNoteService.CleanText(text, allowLayout));

    [Fact]
    public void An_unpaired_surrogate_is_refused() => Assert.False(PersonalNoteService.CleanText("a" + (char)0xD800 + "b", true));

    [Fact]
    public void Limits_are_clamped_into_their_hard_bounds()
    {
        Assert.Equal(new PersonalNoteLimits(500, 15000), new PersonalNoteLimits().Clamped());
        Assert.Equal(new PersonalNoteLimits(1, 1), new PersonalNoteLimits(-5, 0).Clamped());
        Assert.Equal(new PersonalNoteLimits(5000, 15000), new PersonalNoteLimits(int.MaxValue, int.MaxValue).Clamped());
    }
}
