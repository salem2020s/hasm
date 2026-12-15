using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.14 slice S3a, no database needed: the amount rules of a transfer, the permission codes and their classification, the runtime grants, the derivation and shape of company migration 0041, and the guards that the slice has
/// NO approval, numbering, journal or reversal surface and stays clear of the ledger (D-214: financial posting for cash and bank is closed until the independent accounting and security reviews).
/// </summary>
public class CashTransferUnitTests
{
    private const string Number = "0041";   // a renumbering changes this constant, the generator constant and regenerates the files
    private static readonly string[] Entities = ["CashTransfer", "CashTransferEvent", "CashTransferAccountGuard"];

    [Fact]
    public void An_amount_is_positive_within_the_journal_range_and_has_no_more_decimals_than_the_base_currency()
    {
        Assert.Null(CashTransferRules.AmountError(0.001m, 3));
        Assert.Null(CashTransferRules.AmountError(CashVoucherRules.MaxAmount, 2));
        Assert.Equal("required", CashTransferRules.AmountError(null, 2));
        Assert.Equal("out_of_range", CashTransferRules.AmountError(0m, 2));
        Assert.Equal("out_of_range", CashTransferRules.AmountError(-1m, 2));
        Assert.Equal("out_of_range", CashTransferRules.AmountError(CashVoucherRules.MaxAmount + 0.01m, 2));
        Assert.Equal("too_many_decimals", CashTransferRules.AmountError(1.001m, 2));
        Assert.Equal("too_many_decimals", CashTransferRules.AmountError(1.5m, 0));
    }

    // ---- permissions, classification, audit

    [Fact]
    public void The_resource_carries_exactly_the_actions_that_have_a_route_and_no_post_or_reject_code_exists()
    {
        var codes = PermissionCatalog.Default.All.Where(p => p.Resource.Key == "company.cashtransfers").Select(p => p.Code).Order(StringComparer.Ordinal).ToArray();
        // S3b adds approve and reverse, both with a route that is inert behind the D-214 gate; post and reject have no code (the journal workflow posts; rejection needs a guard replacement, an owner question)
        Assert.Equal(["company.cashtransfers.approve", "company.cashtransfers.cancel", "company.cashtransfers.create", "company.cashtransfers.print" /* CU-1 (D-642): catalogue-only per-family print code, in no preset */, "company.cashtransfers.reverse", "company.cashtransfers.submit", "company.cashtransfers.update", "company.cashtransfers.view"], codes);
        Assert.All(PermissionCatalog.Default.All.Where(p => p.Resource.Key == "company.cashtransfers"), p => Assert.Equal(ScopeKind.Branch, p.Resource.Scope));
        foreach (var later in new[] { "post", "reject" }) Assert.False(PermissionCatalog.Default.TryGet("company.cashtransfers." + later, out _), later);
        Assert.All(codes, code => Assert.All(PresetRoles.Definitions.Where(d => d.Value.Permissions.Contains(code)), d => Assert.Equal(PresetRoles.CashApproverId, d.Key)));   // in no preset role except the Cash Approver (PA-7 migration 0046), and there only approve, reverse and view
        Assert.All(codes.Where(c => !c.EndsWith(".approve") && !c.EndsWith(".reverse") && !c.EndsWith(".view")), code => Assert.DoesNotContain(PresetRoles.Definitions, d => d.Value.Permissions.Contains(code)));
    }

    [Fact]
    public void View_create_submit_and_cancel_are_ordinary_and_the_unclassified_update_is_privileged()
    {
        Assert.Contains("company.cashtransfers", PrivilegedAccess.OrdinaryResources);
        Assert.DoesNotContain("company.cashtransfers", PrivilegedAccess.PrivilegedResources);
        foreach (var ordinary in new[] { "view", "create", "submit", "cancel" }) Assert.False(PrivilegedAccess.IsPrivilegedPermission("company.cashtransfers." + ordinary), ordinary);
        Assert.True(PrivilegedAccess.IsPrivilegedPermission("company.cashtransfers.update"));     // not classified by the plan: privileged (D-096, when in doubt), as for vouchers (D-268)
        Assert.True(PrivilegedAccess.IsPrivilegedPermission("company.cashtransfers.approve"));    // a code that does not exist is privileged (fail closed)
        Assert.False(PrivilegedAccess.IsPrivilegedRole(null, ["company.cashtransfers.view", "company.cashtransfers.create", "company.cashtransfers.submit", "company.cashtransfers.cancel"]));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(null, ["company.cashtransfers.view", "company.cashtransfers.update"]));
    }

    [Fact]
    public void The_audit_codes_are_inside_the_allocated_block_and_apart_from_the_account_master_and_the_vouchers()
    {
        short[] codes = [CashTransferAuditEvents.Created, CashTransferAuditEvents.Updated, CashTransferAuditEvents.Submitted, CashTransferAuditEvents.Cancelled, CashTransferAuditEvents.Approved, CashTransferAuditEvents.Reversed];
        Assert.Equal(new short[] { 2130, 2131, 2132, 2133, 2134, 2135 }, codes);   // 2134 and 2135 are S3b
        var all = typeof(CashTransferAuditEvents).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (short)f.GetRawConstantValue()!).ToArray();
        Assert.Equal(codes.Order(), all.Order());
        short[] vouchers = [.. typeof(CashVoucherAuditEvents).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (short)f.GetRawConstantValue()!)];
        Assert.Empty(codes.Intersect(vouchers));
        Assert.All(codes, c => Assert.InRange(c, (short)2100, (short)2199));
        Assert.All(codes, c => Assert.True(c > 2129, "2115-2129 are left to the later voucher slice"));
    }

    // ---- no approval, numbering, journal or reversal surface (D-214)

    [Fact]
    public void The_services_expose_exactly_the_operations_of_the_slice()
    {
        string[] expected = ["CancelAsync", "CreateAsync", "GetAsync", "ListAsync", "ListPagedAsync", "SubmitAsync", "UpdateAsync"];
        Assert.Equal(expected, typeof(CashTransferService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).Select(m => m.Name).Distinct().Order(StringComparer.Ordinal).ToArray());
        // S3b: the management service adds the two inert actions, the posting service has exactly these two
        Assert.Equal(expected.Concat(["ApproveAsync", "ReverseAsync"]).Order(StringComparer.Ordinal).ToArray(), typeof(CashTransferManagementService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).Select(m => m.Name).Distinct().Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["ApproveAsync", "ReverseAsync"], typeof(CashTransferPostingService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).Select(m => m.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["Cancelled", "Draft", "Submitted"], Enum.GetNames<CashTransferStatus>().Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["Cancelled", "Created", "Submitted", "Updated"], Enum.GetNames<CashTransferEventKind>().Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(new short[] { 1, 2, 3, 5 }, Enum.GetValues<CashTransferEventKind>().Select(k => (short)k).Order().ToArray());
        // the S3a service, the state and event enums never gain a withdrawal, a rejection, a numbering or a posting: approval is a separate table and a separate service (company migration 0065)
        foreach (var type in new[] { typeof(CashTransferService), typeof(CashTransferEventKind), typeof(CashTransferStatus), typeof(CashTransferRules) })
            Assert.DoesNotContain(type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly), m => Regex.IsMatch(m.Name, "Withdraw|Approve|Reject|Revers|Number|Post(?!gres)", RegexOptions.IgnoreCase) && m.Name != "ApprovalAsync");
        Assert.DoesNotContain(typeof(CashTransferAuditEvents).GetFields(), f => Regex.IsMatch(f.Name, "Withdraw|Reject|Number|Post", RegexOptions.IgnoreCase));
        // the view carries the approval only as ONE derived object (the transfer row itself never moves)
        Assert.DoesNotContain(typeof(CashTransferView).GetProperties(), p => Regex.IsMatch(p.Name, "Number|Journal|Entry|Posted|Revers"));
        Assert.Contains(typeof(CashTransferView).GetProperties(), p => p.Name == "Approval");
        // the input names no branch and no currency: they are the accounts' (D-211 Q7)
        Assert.DoesNotContain(typeof(CashTransferInput).GetProperties(), p => Regex.IsMatch(p.Name, "Branch|Currency|Rate"));
    }

    private static DirectoryInfo Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!;
    }

    [Fact]
    public void The_transfer_code_references_neither_the_journal_nor_the_numbering_nor_the_fiscal_gate_and_maps_no_later_route()
    {
        var root = Root().FullName;
        // the S3a files (the service, the model) stay clear of the ledger writers; the S3b posting path is the separate file CashTransferPostingService.cs (pinned by CashTransferApprovalSchemaTests and CashTransferUnitTests), the management service and the endpoints only call it
        string[] posting = ["CashTransferPostingService.cs", "CashTransferManagementService.cs"];
        var files = Directory.EnumerateFiles(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Cash"), "CashTransfer*.cs").Where(f => !posting.Contains(Path.GetFileName(f))).Append(Path.Combine(root, "src", "backend", "Hasm.Api", "Company", "CashTransferEndpoints.cs")).ToList();
        Assert.Equal(3, files.Count);
        // JournalEntry (the READ of an approved transfer's entry status) is allowed in the service; the writers and the numbering are not. The endpoints call the management service by the names ApproveAsync and ReverseAsync.
        var forbidden = new Regex(@"\b(JournalService|JournalManagementService|NumberingService|NumberingManagementService|FiscalPeriodGate|DocumentSource|CreateInWorkAsync|PostAsync|RejectAsync|DocumentTypes|JournalLine|NumberIssue|NumberCounter|NumberingRule)\b");
        var code = files.SelectMany(f => File.ReadAllLines(f).Select((line, i) => (f, line, n: i + 1))).Where(x => !x.line.TrimStart().StartsWith("//")).ToList();
        Assert.Empty(code.Where(x => forbidden.IsMatch(x.line)).Select(x => $"{Path.GetFileName(x.f)}:{x.n}"));
        var routes = code.Where(x => x.f.EndsWith("CashTransferEndpoints.cs", StringComparison.Ordinal)).SelectMany(x => Regex.Matches(x.line, @"g\.Map(Get|Post|Put|Patch|Delete)\(""([^""]*)""").Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}")).ToArray();
        Assert.Equal(["Get ", "Post ", "Get /{id:guid}", "Put /{id:guid}", "Post /{id:guid}/submit", "Post /{id:guid}/cancel", "Post /{id:guid}/approve", "Post /{id:guid}/reverse"], routes);
        var absent = new Regex(@"(?i)withdraw|WithdrawAsync|/reject|/decision|/post\b|/reversal|/number|/journal|MapDelete");
        Assert.Empty(code.Where(x => absent.IsMatch(x.line)).Select(x => $"{Path.GetFileName(x.f)}:{x.n}"));
        // every route that can receive a request body declares the action limit (RequestSizeLimitTests holds the rule for the whole API); the body has no collection, so it is never document-sized
        var endpoints = File.ReadAllText(files.Single(f => f.EndsWith("CashTransferEndpoints.cs", StringComparison.Ordinal)));
        Assert.Equal(6, Regex.Matches(endpoints, @"WithMetadata\(Hasm\.Api\.Hosting\.RequestLimits\.Action\)").Count);
        Assert.DoesNotContain("512 * 1024", endpoints);
    }

    // ---- runtime grants

    [Fact]
    public void The_runtime_role_updates_only_the_transfer_row_and_never_deletes_anything()
    {
        string[] Of(string table) => [.. CompanyRuntimePrivileges.Tables.Single(t => t.Table == table).Privileges.Order(StringComparer.Ordinal)];
        Assert.Equal(["INSERT", "SELECT", "UPDATE"], Of(CompanySchema.CashTransfer.Table));
        Assert.Equal(["INSERT", "SELECT"], Of(CompanySchema.CashTransferEvent.Table));
    }

    // ---- the migration

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"hasm.company.{Number}.cash-transfers.v1:" + token)))[..8].ToLowerInvariant();
    }

    [Fact]
    public void Every_cash_transfer_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_no_other_name()
    {
        var entries = CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0])).ToList();
        Assert.True(entries.Count > 40);
        Assert.Equal(2, entries.Count(e => !e.Key.Contains('.')));
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.Empty(names.Where(others.Contains));
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.Empty(names.Where(system.Contains));
    }

    [Fact]
    public void The_migration_is_additive_creates_two_guarded_tables_seeds_nothing_and_never_touches_the_ledger_or_the_numbering()
    {
        var sql = Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == int.Parse(Number)).Sql, "--[^\n]*", "");
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bALTER\b", sql);
        Assert.DoesNotMatch(@"\bCREATE OR REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY DEFINER\b", sql);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+t_", sql);                 // the guards read and refuse, they never write
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE TABLE\b").Count);
        foreach (var entity in new[] { "CashTransfer", "CashTransferEvent" })
        {
            var table = CompanySchema.Map[entity];
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
            Assert.Contains($"CREATE TRIGGER {CompanySchema.Map[entity + ".TrRow"]} BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);
            Assert.Contains($"CREATE TRIGGER {CompanySchema.Map[entity + ".TrTruncate"]} BEFORE TRUNCATE ON {table}", sql);
        }
        Assert.Contains($"CREATE UNIQUE INDEX {CompanySchema.CashTransfer.UqIdempotency}", sql);
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {CompanySchema.CashTransfer.TrHistory} AFTER INSERT OR UPDATE ON {CompanySchema.CashTransfer.Table} DEFERRABLE INITIALLY DEFERRED", sql);
        Assert.Contains($"CREATE TRIGGER {CompanySchema.CashTransferAccountGuard.TrRow} BEFORE UPDATE ON {CompanySchema.CashAccount.Table}", sql);
        // the only existing tables it names are the cash account, the branch and the company currency (no journal, numbering, fiscal, cost-center or party table)
        string[] allowed = [CompanySchema.CashAccount.Table, CompanySchema.Branch.Table, CompanySchema.CompanyCurrency.Table, CompanySchema.CashTransfer.Table, CompanySchema.CashTransferEvent.Table];
        Assert.Empty(Regex.Matches(sql, @"\bt_[0-9a-f]{8}\b").Select(m => m.Value).Distinct().Except(allowed));
        // the only status transitions the guard admits (draft 1, submitted 2, cancelled 5); from submitted (2) ONLY the cancellation: submitted -> draft (a withdrawal) and approved 3 / rejected 4 are refused
        Assert.Contains($"(OLD.{CompanySchema.CashTransfer.Status} = 1 AND NEW.{CompanySchema.CashTransfer.Status} IN (1, 2, 5)) OR (OLD.{CompanySchema.CashTransfer.Status} = 2 AND NEW.{CompanySchema.CashTransfer.Status} = 5)", sql);
        Assert.DoesNotContain($"OLD.{CompanySchema.CashTransfer.Status} = 2 AND NEW.{CompanySchema.CashTransfer.Status} IN", sql);
        Assert.DoesNotContain($"NEW.{CompanySchema.CashTransferEvent.Kind} = 4", sql);
        Assert.DoesNotMatch(@"(?i)withdr", sql);
        Assert.DoesNotMatch(@"(?i)\b(official|approved|posted|journal)\b", sql);
    }

    /// <summary>D-211 Q7 as decided: both accounts in the transfer's branch and in the base currency, different accounts; anything else is refused by PostgreSQL itself.</summary>
    [Fact]
    public void The_account_rule_requires_two_different_active_accounts_of_one_branch_in_the_base_currency_and_locks_them_in_id_order()
    {
        var sql = MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == int.Parse(Number)).Sql;
        var body = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransfer.FnAccounts}\(.*?\) RETURNS void LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        foreach (var code in new[] { "cash_base_currency_not_selected", "cash_transfer_same_account", "cash_transfer_account_inactive", "cash_transfer_branch_mismatch", "cash_transfer_currency_not_base", "cash_transfer_account_not_found" })
            Assert.Contains($"'{code}'", body);
        Assert.Contains($"ORDER BY x.{CompanySchema.CashAccount.Id} FOR SHARE", body);
        Assert.Contains("IF v_seen <> 2", body);
        Assert.Contains($"{CompanySchema.CashTransfer.FromAccountId} <> {CompanySchema.CashTransfer.ToAccountId}", sql);   // the table constraint as well
    }

    /// <summary>The lesson of review M1 of PR 247, applied from the start: the guard on the cash account row refuses every isolation level other than READ COMMITTED as its FIRST statement.</summary>
    [Fact]
    public void The_account_guard_refuses_every_isolation_level_other_than_read_committed_before_anything_else()
    {
        var sql = MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == int.Parse(Number)).Sql;
        var body = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransferAccountGuard.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Matches(@"^\s*BEGIN\s+IF current_setting\('transaction_isolation'\) <> 'read committed' THEN RAISE EXCEPTION 'cash accounts are changed at READ COMMITTED only'; END IF;", body);
        Assert.Equal(1, Regex.Matches(sql, @"current_setting\('transaction_isolation'\)").Count);
        // both directions of a transfer freeze the account and keep it from deactivation
        Assert.Equal(2, Regex.Matches(body, $"t\\.{CompanySchema.CashTransfer.FromAccountId} = OLD\\.{CompanySchema.CashAccount.Id} OR t\\.{CompanySchema.CashTransfer.ToAccountId} = OLD\\.{CompanySchema.CashAccount.Id}").Count);
        var events = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.CashTransferEvent.FnGuard}\(\) RETURNS trigger LANGUAGE plpgsql AS \$\$(.*?)\$\$;", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains($"NEW.{CompanySchema.CashTransferEvent.Kind} = 5 AND (NEW.{CompanySchema.CashTransferEvent.Reason} IS NULL OR NEW.{CompanySchema.CashTransferEvent.Reason} !~ '[^[:space:]]')", events);
        Assert.Contains($"p.{CompanySchema.CashTransferEvent.ToStatus} = NEW.{CompanySchema.CashTransferEvent.FromStatus}", events);
    }
}
