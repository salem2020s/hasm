using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.14 slice S2b (company migration 0064, D-522), no database needed: the opaque names are the deterministic derivation of their tokens, the migration is ADDITIVE (nothing dropped, nothing altered, no function replaced, so no
/// entry of <c>MigrationGuard.ApprovedFunctionReplacements</c> is needed), the gate is enforced by the approval guard itself, and the journal guards return OLD on DELETE (a BEFORE DELETE trigger that returned NEW would cancel the delete
/// silently and hide the refusal of the older guard).
/// </summary>
public class CashVoucherApprovalSchemaTests
{
    private const string Number = "0064";
    private static string Sql => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == int.Parse(Number)).Sql;

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_token_and_unique_in_the_company_dictionary()
    {
        string Expected(string token)
        {
            var last = token.Split('.')[^1];
            var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)") ? "k_" : "c_";
            return prefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.cash-voucher-approval.v1:" + token)))[..8];
        }
        foreach (var token in new[] { "CashPostingReview", "CashPostingReview.Kind", "CashPostingReview.FnGuard", "CashPostingReview.FnOpen", "CashVoucherApproval", "CashVoucherApproval.JournalEntryId", "CashVoucherApproval.UqNumber", "CashVoucherApproval.FnGuard",
            "CashVoucherApproval.FnFinal", "CashVoucherApproval.TrFinal", "CashVoucherVoid", "CashVoucherVoid.FnCoherent", "CashVoucherEntryGuard.FnGuard", "CashVoucherEntryGuard.TrOwned", "CashVoucherAccountBalanceGuard.FnGuard" })
            Assert.Equal(Expected(token), CompanySchema.Map[token] is { } mapped ? mapped : null);
        var all = CompanySchema.Map.Values.ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void The_migration_is_additive_replaces_no_function_and_is_inert_without_the_review_rows()
    {
        var sql = Sql;
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bALTER\b", sql);
        Assert.DoesNotMatch(@"\bCREATE OR REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY DEFINER\b", sql);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|UPDATE\s+t_|DELETE\s+FROM)", sql);                 // the guards read and refuse, they never write
        Assert.Equal(3, Regex.Matches(sql, @"\bCREATE TABLE\b").Count);
        // the gate is enforced by the approval guard itself, as its first rule after the append-only check
        var approval = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashVoucherApproval.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains($"IF NOT {CompanySchema.CashPostingReview.FnOpen}() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;", approval);
        Assert.True(approval.IndexOf("cash_posting_gate_closed", StringComparison.Ordinal) < approval.IndexOf("cash_voucher_not_found", StringComparison.Ordinal));
        Assert.Contains("NEW." + CompanySchema.CashVoucherApproval.ApprovedBy + " IN (v.created_by, v.updated_by, v.submitted_by)", approval);   // the independent approver, in PostgreSQL as well
        // the gate opens only with BOTH reviews
        Assert.Matches(@"= 2;", Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashPostingReview.FnOpen}\(\).*?\$\$;", RegexOptions.Singleline).Value);
        // a trigger on an EXISTING table that returns NEW on DELETE would cancel the delete: the entry guard returns OLD
        var entry = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashVoucherEntryGuard.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;", entry);
        var line = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashVoucherEntryGuard.FnLine}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;", line);
        // the guards of 0040 and 0041 are untouched: this migration names no CREATE FUNCTION of theirs (the names it creates are all new)
        Assert.All(Regex.Matches(sql, @"CREATE FUNCTION (f_[0-9a-f]{8})").Select(m => m.Groups[1].Value), name => Assert.DoesNotContain(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version < 64), s => s.Sql.Contains("CREATE FUNCTION " + name, StringComparison.Ordinal)));
    }

    [Fact]
    public void The_runtime_role_reads_the_review_table_and_inserts_the_approval_and_void_rows_and_nothing_else()
    {
        string[] Of(string table) => [.. CompanyRuntimePrivileges.Tables.Single(t => t.Table == table).Privileges.Order(StringComparer.Ordinal)];
        Assert.Equal(["SELECT"], Of(CompanySchema.CashPostingReview.Table));                      // the two reviews are written on the owner connection, never by the application
        Assert.Equal(["INSERT", "SELECT"], Of(CompanySchema.CashVoucherApproval.Table));
        Assert.Equal(["INSERT", "SELECT"], Of(CompanySchema.CashVoucherVoid.Table));
        Assert.DoesNotContain(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table is var x && (x == CompanySchema.CashPostingReview.Table || x == CompanySchema.CashVoucherApproval.Table || x == CompanySchema.CashVoucherVoid.Table));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }

    /// <summary>R2-L1 (D-213): the posted balance and the pending credits are ONE statement (one snapshot). Splitting them into two reads would let an entry post between the reads and be counted in neither.</summary>
    [Fact]
    public void The_funds_check_reads_the_posted_balance_and_the_pending_credits_in_one_statement_after_the_account_row_lock()
    {
        var source = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Cash", "CashVoucherPostingService.cs"));
        var body = source[source.IndexOf("private static async Task RequireFundsAsync", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("// ====", StringComparison.Ordinal)];
        Assert.Equal(1, Regex.Matches(body, @"new NpgsqlCommand\(").Count);
        Assert.Equal(1, Regex.Matches(body, @"ExecuteScalarAsync").Count);
        Assert.Contains("IN (4, 5) THEN", body);                 // the posted side and ...
        Assert.Contains("IN (1, 2, 3, 4, 5)", body);             // ... the pending side are in the same query
        // the account row is locked FOR UPDATE before the funds check is called
        var approve = source[source.IndexOf("public Task<ConfigResult<CashVoucherView>> ApproveAsync", StringComparison.Ordinal)..];
        Assert.True(approve.IndexOf("FOR UPDATE", StringComparison.Ordinal) < approve.IndexOf("RequireFundsAsync(work", StringComparison.Ordinal));
    }
}
