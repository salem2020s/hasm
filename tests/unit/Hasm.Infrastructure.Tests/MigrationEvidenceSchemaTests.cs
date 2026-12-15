// CANDIDATE unit tests (no PostgreSQL) for company migration 0084, migration evidence retention. Destination once authorized:
// tests/unit/Hasm.Infrastructure.Tests/MigrationEvidenceSchemaTests.cs. They read the GENERATED migration text (Migrations/0084_company_migration_evidence.sql) and parse what the SQL says; no C# copy of the rules is the oracle.
// Not compiled, not run: NOT VERIFIED. Expected count to register: 5 facts.
//
// MUTATION LIST: see STATUS-INDEX.md "Mutation mirror": 22 mutations of the SQL were applied by a node re-implementation of these five facts; the table there says which unit fact kills each one and which
// mutations only the PostgreSQL facts can kill (they are NOT claimed as killed by this file). The facts parse CONDITIONS (state sets, comparisons, assignments, WHEN clauses, statement lists), not message texts.
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using At = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using St = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationStage;
using Ei = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceItem;
using Eh = Hasm.Infrastructure.CompanyDatabase.CompanySchema.MigrationEvidenceRetain;

namespace Hasm.Infrastructure.Tests;

public sealed class MigrationEvidenceSchemaTests
{
    private static string Raw => File.ReadAllText(Path.Combine(FindRoot(), "src", "backend", "Hasm.Infrastructure", "CompanyDatabase", "Migrations", "0084_company_migration_evidence.sql"));
    private static string Code => string.Join('\n', Raw.Split('\n').Where(l => !l.TrimStart().StartsWith("--")));
    private static string FindRoot() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent; return d!.FullName; }
    private static string Function(string name) { var m = Regex.Match(Code, $@"CREATE FUNCTION {name}\(\).*?\n\$\$;", RegexOptions.Singleline); Assert.True(m.Success, name); return m.Value; }
    private static string FunctionOfTrigger(string trigger) { var m = Regex.Match(Code, $@"CREATE TRIGGER {trigger} .*? EXECUTE FUNCTION (f_[0-9a-f]{{8}})\(\)"); Assert.True(m.Success, trigger); return m.Groups[1].Value; }
    private static string Body(string function) => Regex.Match(function, @"BEGIN\n(.*)\nEND;", RegexOptions.Singleline).Groups[1].Value.Trim();

    [Fact] public void No_purge_path_exists_and_no_retention_period_or_seed_is_encoded()
    {
        var code = Code;
        Assert.DoesNotMatch(new Regex(@"\b(interval|months?|years?|retain_?until|expires?|expiry|purge_?after)\b", RegexOptions.IgnoreCase), code);
        Assert.DoesNotContain("INSERT INTO", code); Assert.DoesNotContain("DELETE FROM", code); Assert.DoesNotContain("COPY ", code); Assert.DoesNotMatch(new Regex(@"\b(DROP|ALTER|GRANT|REVOKE)\b"), code);
        Assert.Equal(2, Regex.Matches(code, "CREATE TABLE ").Count); Assert.Equal(7, Regex.Matches(code, "CREATE TRIGGER ").Count); Assert.Equal(5, Regex.Matches(code, "CREATE FUNCTION ").Count);
        foreach (var guard in new[] { Function(FunctionOfTrigger(Ei.TrRow)), Function(FunctionOfTrigger(Eh.TrRow)) }) Assert.StartsWith("IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION '", Body(guard));   // UPDATE (and anything but INSERT) is the first statement's refusal
        foreach (var refuse in new[] { Ei.FnRefuse, Eh.FnRefuse }) Assert.Matches(@"^RAISE EXCEPTION '[^']*';$", Body(Function(refuse)));      // the refuse function consists of the RAISE alone
        Assert.DoesNotMatch(new Regex($@"UNIQUE INDEX"), code);                                                                                       // no uniqueness rule beyond one item per attachment and the hold sequence
        Assert.Contains($"UNIQUE ({Ei.AttachmentId})", code);
    }

    [Fact] public void Guards_are_not_security_definer_and_every_table_refuses_delete_and_truncate()
    {
        Assert.DoesNotContain("SECURITY DEFINER", Code, StringComparison.OrdinalIgnoreCase);
        foreach (var (row, delete, truncate, table, refuse) in new[] { (Ei.TrRow, Ei.TrDelete, Ei.TrTruncate, Ei.Table, Ei.FnRefuse), (Eh.TrRow, Eh.TrDelete, Eh.TrTruncate, Eh.Table, Eh.FnRefuse) })
        {
            Assert.Matches($@"CREATE TRIGGER {row} BEFORE INSERT OR UPDATE ON {table} FOR EACH ROW EXECUTE FUNCTION f_[0-9a-f]{{8}}\(\);", Code);
            Assert.Matches($@"CREATE TRIGGER {delete} BEFORE DELETE ON {table} FOR EACH ROW EXECUTE FUNCTION {refuse}\(\);", Code);
            Assert.Matches($@"CREATE TRIGGER {truncate} BEFORE TRUNCATE ON {table} FOR EACH STATEMENT EXECUTE FUNCTION {refuse}\(\);", Code);
        }
    }

    [Fact] public void The_item_guard_requires_a_prepared_stage_and_an_encrypted_attachment_of_the_stage_and_copies_the_facts()
    {
        var g = Function(FunctionOfTrigger(Ei.TrRow));
        Assert.Matches($@"stg\.{St.State} NOT IN \(2, 3, 4, 5\) THEN RAISE EXCEPTION", g);                                                              // the exact state set (the stage machine's Prepared..Accepted)
        Assert.Matches($@"WHERE x\.{St.Id} = NEW\.{Ei.StageId} FOR NO KEY UPDATE;", g);
        Assert.Matches($@"IF NOT FOUND OR att\.{At.SubjectKind} <> 'migration_evidence' OR att\.{At.SubjectId} <> NEW\.{Ei.StageId} THEN", g);              // kind and subject
        Assert.Matches($@"att\.{At.State} <> 1 THEN RAISE EXCEPTION", g); Assert.Matches($@"att\.{At.Sensitivity} <> 2 THEN RAISE EXCEPTION", g);        // active, encrypted
        var assigns = Regex.Matches(g, @"NEW\.(c_[0-9a-f]{8}) := ([^;]+);").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToHashSet();
        Assert.Equal(new HashSet<(string, string)> { (Ei.ContentSha256, $"att.{At.Sha256}"), (Ei.SizeBytes, $"att.{At.SizeBytes}"), (Ei.PlanHash, $"stg.{St.PlanHash}"), (Ei.EvidenceDigest, $"stg.{St.EvidenceDigest}"), (Ei.RecordedAtUtc, "now()") }, assigns);   // copied exactly, never coalesced
        var table = Regex.Match(Code, $@"CREATE TABLE {Ei.Table} \(.*?\n\);", RegexOptions.Singleline).Value;
        Assert.Contains($"{Ei.Role} IN (1, 2)", table); Assert.Contains($"(({Ei.Role} = 1) = ({Ei.TemplateCode} IS NOT NULL))", table);
    }

    [Fact] public void The_hold_guard_alternates_and_a_release_needs_another_user_and_read_committed()
    {
        var g = Function(FunctionOfTrigger(Eh.TrRow));
        Assert.Matches($@"IF NEW\.{Eh.Action} = 1 AND last_action = 1 THEN RAISE EXCEPTION", g);
        Assert.Matches($@"IF NEW\.{Eh.Action} = 2 AND last_action IS DISTINCT FROM 1 THEN RAISE EXCEPTION", g);
        Assert.Matches($@"IF NEW\.{Eh.Action} = 2 AND NEW\.{Eh.Actor} = last_actor THEN RAISE EXCEPTION", g);
        Assert.Contains("IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION", g);
        Assert.Contains($"NEW.{Eh.Seq} := coalesce(last_seq, 0) + 1;", g); Assert.Contains("FOR NO KEY UPDATE;", g);
        Assert.Contains($"ORDER BY y.{Eh.Seq} DESC LIMIT 1", g); Assert.Contains($"UNIQUE ({Eh.StageId}, {Eh.Seq})", Code);
    }

    [Fact] public void The_attachment_removal_trigger_depends_only_on_the_row_and_refuses_unconditionally()
    {
        Assert.Matches($@"CREATE TRIGGER {Ei.TrAttachmentRemoval} BEFORE UPDATE ON {At.Table} FOR EACH ROW WHEN \(OLD\.{At.State} IS DISTINCT FROM NEW\.{At.State} AND OLD\.{At.SubjectKind} = 'migration_evidence'\) EXECUTE FUNCTION {Ei.FnAttachmentGuard}\(\);", Code);
        Assert.Matches(@"^RAISE EXCEPTION '[^']*';$", Body(Function(Ei.FnAttachmentGuard)));              // no table lookup, no snapshot, no condition: refuses at every isolation level
        Assert.DoesNotContain(At.KeyId, Code);                                                              // re-wrapping the key id is not touched
    }
}
