using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.14 slice S3b (company migration 0065), no database needed: the opaque names are the deterministic derivation of their tokens, the migration is ADDITIVE (nothing dropped, nothing altered, no function replaced, so no entry of
/// <c>MigrationGuard.ApprovedFunctionReplacements</c> is needed), creates no review table (the gate is the one of migration 0064), the gate is enforced by the approval guard itself, and the journal guards return OLD on DELETE
/// (a BEFORE DELETE trigger that returned NEW would cancel the delete silently and hide the refusal of the older guard).
/// </summary>
public class CashTransferApprovalSchemaTests
{
    private const string Number = "0065";
    private static string Sql => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == int.Parse(Number)).Sql;

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_token_and_unique_in_the_company_dictionary()
    {
        string Expected(string token)
        {
            var last = token.Split('.')[^1];
            var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)") ? "k_" : "c_";
            return prefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.cash-transfer-approval.v1:" + token)))[..8];
        }
        foreach (var token in new[] { "CashTransferApproval", "CashTransferApproval.TransferId", "CashTransferApproval.JournalEntryId", "CashTransferApproval.UqNumber", "CashTransferApproval.FnGuard", "CashTransferApproval.FnFinal",
            "CashTransferApproval.TrFinal", "CashTransferVoid", "CashTransferVoid.FnCoherent", "CashTransferEntryGuard.FnGuard", "CashTransferEntryGuard.TrOwned", "CashTransferEntryGuard.FnLine" })
            Assert.Equal(Expected(token), CompanySchema.Map[token] is { } mapped ? mapped : null);
        var all = CompanySchema.Map.Values.ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void The_migration_is_additive_replaces_no_function_creates_no_review_table_and_is_inert_without_the_review_rows()
    {
        var sql = Sql;
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bALTER\b", sql);
        Assert.DoesNotMatch(@"\bCREATE OR REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY DEFINER\b", sql);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|UPDATE\s+t_|DELETE\s+FROM)", sql);                 // the guards read and refuse, they never write
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE TABLE\b").Count);                              // the approval and the void row; the review table and the gate function are those of migration 0064
        Assert.DoesNotContain(CompanySchema.CashPostingReview.Table + " (", sql);
        Assert.DoesNotContain("CREATE FUNCTION " + CompanySchema.CashPostingReview.FnOpen, sql);
        // the gate is enforced by the approval guard itself, as its first rule after the append-only check, through the function of 0064
        var approval = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransferApproval.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains($"IF NOT {CompanySchema.CashPostingReview.FnOpen}() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;", approval);
        Assert.True(approval.IndexOf("cash_posting_gate_closed", StringComparison.Ordinal) < approval.IndexOf("cash_transfer_not_found", StringComparison.Ordinal));
        Assert.Contains("NEW." + CompanySchema.CashTransferApproval.ApprovedBy + " IN (t.created_by, t.updated_by, t.submitted_by)", approval);   // the independent approver, in PostgreSQL as well
        Assert.Contains("<> 2 THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'", approval);   // exactly two lines
        // a trigger on an EXISTING table that returns NEW on DELETE would cancel the delete: the entry and line guards return OLD
        var entry = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransferEntryGuard.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;", entry);
        var line = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransferEntryGuard.FnLine}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;", line);
        // the guards of 0041 and 0064 are untouched: every function this migration creates has a new name
        Assert.All(Regex.Matches(sql, @"CREATE FUNCTION (f_[0-9a-f]{8})").Select(m => m.Groups[1].Value), name => Assert.DoesNotContain(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version < 65), s => s.Sql.Contains("CREATE FUNCTION " + name, StringComparison.Ordinal)));
    }

    [Fact]
    public void The_runtime_role_inserts_the_approval_and_void_rows_and_nothing_else()
    {
        string[] Of(string table) => [.. CompanyRuntimePrivileges.Tables.Single(t => t.Table == table).Privileges.Order(StringComparer.Ordinal)];
        Assert.Equal(["INSERT", "SELECT"], Of(CompanySchema.CashTransferApproval.Table));
        Assert.Equal(["INSERT", "SELECT"], Of(CompanySchema.CashTransferVoid.Table));
        Assert.Equal(["SELECT"], Of(CompanySchema.CashPostingReview.Table));                      // still never written by the application
        Assert.DoesNotContain(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table is var x && (x == CompanySchema.CashTransferApproval.Table || x == CompanySchema.CashTransferVoid.Table));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }

    /// <summary>D-213: the posted balance and the pending credits are ONE statement (one snapshot); both account rows are locked FOR UPDATE, in id order, before the funds check is called.</summary>
    [Fact]
    public void The_funds_check_is_one_statement_after_the_ordered_lock_of_both_accounts_and_the_reversal_checks_the_target()
    {
        var source = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Cash", "CashTransferPostingService.cs"));
        var body = source[source.IndexOf("private static async Task RequireFundsAsync", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("// ====", StringComparison.Ordinal)];
        Assert.Equal(1, Regex.Matches(body, @"new NpgsqlCommand\(").Count);
        Assert.Equal(1, Regex.Matches(body, @"ExecuteScalarAsync").Count);
        Assert.Contains("IN (4, 5) THEN", body);
        Assert.Contains("IN (1, 2, 3, 4, 5)", body);
        Assert.Contains("ORDER BY {CA.Id} FOR UPDATE", source);                                      // both rows, in id order
        var approve = source[source.IndexOf("public Task<ConfigResult<CashTransferView>> ApproveAsync", StringComparison.Ordinal)..];
        Assert.True(approve.IndexOf("LockAccountsAsync(work", StringComparison.Ordinal) < approve.IndexOf("RequireFundsAsync(work, cur.Amount, fromGl", StringComparison.Ordinal));   // the source is checked at approval
        var reverse = source[source.IndexOf("public Task<ConfigResult<CashTransferView>> ReverseAsync", StringComparison.Ordinal)..];
        Assert.True(reverse.IndexOf("LockAccountsAsync(work", StringComparison.Ordinal) < reverse.IndexOf("RequireFundsAsync(work, cur.Amount, toGl", StringComparison.Ordinal));        // the TARGET is checked at the reversal of a posted transfer
        Assert.DoesNotContain("RequireFundsAsync(work, cur.Amount, fromGl", reverse);
    }

    [Fact]
    public void The_soft_closed_period_follows_the_permission_and_no_code_path_inserts_a_review_row()
    {
        var cash = Path.Combine(Root(), "src", "backend");
        var source = File.ReadAllText(Path.Combine(cash, "Hasm.Infrastructure", "Cash", "CashTransferPostingService.cs"));
        // PA-1 (D-157, D-545): the gate takes the caller's soft-closed permission (never a literal true), the default is false, and the management service derives it from company.journalsoftclosed.post at company scope
        Assert.Contains("FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.TransferDate, allowSoftClosed, ct)", source);
        Assert.DoesNotContain("allowSoftClosed: true", source); Assert.DoesNotContain("TransferDate, true", source); Assert.DoesNotContain("reversalDate.Value, true", source);
        Assert.Contains("bool allowSoftClosed = false", source);
        var mgmt = File.ReadAllText(Path.Combine(cash, "Hasm.Infrastructure", "Cash", "CashTransferManagementService.cs"));
        Assert.Contains("access.IsAllowedAsync(userId, companyId, PermissionCatalog.Codes.JournalSoftClosedPost, ScopeTarget.Company, ct)", mgmt);
        Assert.Contains("posting!.ApproveAsync(userId, companyId, id, revision, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, soft, ct)", mgmt);   // review L-3: the derived value is what is passed
        Assert.Contains("posting!.ReverseAsync(userId, companyId, id, revision, reason, reversalDate, soft, ct)", mgmt);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(source, @"bool allowSoftClosed = false").Count);
        // the D-214 gate stays closed: no C# file writes the review table (PR 702 review L-4: aliases, interpolated and qualified names, lower-case SQL and the physical name are all covered)
        var physical = CompanySchema.CashPostingReview.Table;
        var offenders = Directory.EnumerateFiles(cash, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (f, text: File.ReadAllText(f))).Where(x =>
            {
                var aliases = Regex.Matches(x.text, @"using\s+(\w+)\s*=\s*[\w.]*CashPostingReview\s*;").Select(m => m.Groups[1].Value).Append("CashPostingReview").Distinct();
                var names = string.Join("|", aliases.Select(Regex.Escape));
                return Regex.IsMatch(x.text, $@"(?is)\b(insert\s+into|copy)\s+[^;]{{0,40}}?(\{{(?:CompanySchema\.)?(?:{names})\.Table\}}|{physical})");
            }).Select(x => x.f).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_review_insert_scan_recognises_every_spelling_of_such_a_statement()
    {
        var physical = CompanySchema.CashPostingReview.Table;
        foreach (var text in new[] { "INSERT INTO {CompanySchema.CashPostingReview.Table} (a)", "insert into {PR.Table} (a)", "Insert  Into " + physical + " (a)", "INSERT INTO {CashPostingReview.Table}(a)" })
            Assert.Matches($@"(?is)\b(insert\s+into|copy)\s+[^;]{{0,40}}?(\{{(?:CompanySchema\.)?(?:PR|CashPostingReview)\.Table\}}|{physical})", text);
    }
}
