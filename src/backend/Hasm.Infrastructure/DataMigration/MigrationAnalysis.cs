using System.Globalization;

namespace Hasm.Infrastructure.DataMigration;

/// <summary>
/// Read-only snapshot of the company reference data the analysis needs (design section 5.1 last bullet, slice M2). The caller (a later, separately reviewed endpoint slice) fills it with one bounded read-only
/// query set; this type does no I/O. Codes are compared ordinally and exactly (no trimming, no case folding): a lookalike code is an unknown code. <c>ItemInventoryAccount</c> maps every item code to the
/// inventory account the item would use (null when the item has none).
/// </summary>
public sealed class MigrationReferenceData
{
    public IReadOnlySet<string> Accounts { get; }
    public IReadOnlySet<string> Parties { get; }
    public IReadOnlySet<string> Branches { get; }
    public IReadOnlySet<string> Warehouses { get; }
    public IReadOnlySet<string> Units { get; }
    public IReadOnlyDictionary<string, string?> ItemInventoryAccount { get; }

    public MigrationReferenceData(IEnumerable<string> accounts, IEnumerable<string> parties, IEnumerable<string> branches, IEnumerable<string> warehouses, IEnumerable<string> units,
        IReadOnlyDictionary<string, string?> itemInventoryAccount)
    {
        Accounts = new HashSet<string>(accounts, StringComparer.Ordinal);
        Parties = new HashSet<string>(parties, StringComparer.Ordinal);
        Branches = new HashSet<string>(branches, StringComparer.Ordinal);
        Warehouses = new HashSet<string>(warehouses, StringComparer.Ordinal);
        Units = new HashSet<string>(units, StringComparer.Ordinal);
        ItemInventoryAccount = new Dictionary<string, string?>(itemInventoryAccount, StringComparer.Ordinal);
    }
}

/// <summary>Existence checks of parsed lines against <see cref="MigrationReferenceData"/> (pure; never creates, defaults or guesses a reference).</summary>
public static class MigrationReferenceValidator
{
    public static IReadOnlyList<MigrationIssue> ValidateTrialBalance(IReadOnlyList<TrialBalanceLine> lines, MigrationReferenceData refs)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            Need(refs.Accounts, l.AccountCode, "account_unknown", l.RowNo, "account_code", issues);
            if (l.BranchCode is not null) Need(refs.Branches, l.BranchCode, "branch_unknown", l.RowNo, "branch_code", issues);
        }
        return issues;
    }

    public static IReadOnlyList<MigrationIssue> ValidateOpenItems(IReadOnlyList<OpenItemLine> lines, MigrationReferenceData refs)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            Need(refs.Parties, l.PartyCode, "party_unknown", l.RowNo, "party_code", issues);
            Need(refs.Accounts, l.ControlAccountCode, "account_unknown", l.RowNo, "control_account_code", issues);
            if (l.BranchCode is not null) Need(refs.Branches, l.BranchCode, "branch_unknown", l.RowNo, "branch_code", issues);
        }
        return issues;
    }

    public static IReadOnlyList<MigrationIssue> ValidateStock(IReadOnlyList<StockLayerLine> lines, MigrationReferenceData refs)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            var itemKnown = refs.ItemInventoryAccount.TryGetValue(l.ItemCode, out var itemAccount);
            if (!itemKnown) issues.Add(new MigrationIssue("item_unknown", l.RowNo, "item_code", l.ItemCode));
            Need(refs.Warehouses, l.WarehouseCode, "warehouse_unknown", l.RowNo, "warehouse_code", issues);
            Need(refs.Units, l.UnitCode, "unit_unknown", l.RowNo, "unit_code", issues);
            Need(refs.Accounts, l.InventoryAccountCode, "account_unknown", l.RowNo, "inventory_account_code", issues);
            if (l.BranchCode is not null) Need(refs.Branches, l.BranchCode, "branch_unknown", l.RowNo, "branch_code", issues);
            // the stock line must use the account the item would use; an item without an inventory account cannot be migrated as stock
            if (itemKnown && !string.Equals(itemAccount, l.InventoryAccountCode, StringComparison.Ordinal))
                issues.Add(new MigrationIssue("inventory_account_mismatch", l.RowNo, "inventory_account_code", l.ItemCode));
        }
        return issues;
    }

    private static void Need(IReadOnlySet<string> set, string code, string issue, int row, string column, List<MigrationIssue> issues)
    {
        if (!set.Contains(code)) issues.Add(new MigrationIssue(issue, row, column, code));
    }
}

/// <summary>The outcome of one analysis. <c>PlanHash</c> and <c>EvidenceDigest</c> exist ONLY when the whole analysis passed (nothing approvable ever carries a digest of a failed analysis). Every issue is tagged
/// with the template code of its file (null for an analysis-level or reconciliation issue).</summary>
public sealed record MigrationAnalysisResult(bool Passed, IReadOnlyList<(string? Template, MigrationIssue Issue)> Issues, MigrationReconciliationReport? Report, string? PlanHash, string? EvidenceDigest,
    IReadOnlyList<(string Template, string FileSha256)> Files);

/// <summary>
/// Slice M2 (pure, unwired): the stateless analysis of design section 9 P1. Takes already read canonical files (whole-file results), the company context and the reference snapshot and returns the issues, the exact
/// reconciliation report, the plan hash and the evidence digest. Zero writes, no I/O, no clock, no randomness: the same inputs always give the same result. It never applies anything and never authorizes an apply.
/// </summary>
public static class MigrationAnalyzer
{
    public static MigrationAnalysisResult Analyze(MigrationContext ctx, string? timeZoneId, IReadOnlyDictionary<string, ControlKind> controlAccounts, MigrationReferenceData refs,
        MigrationFileResult<TrialBalanceLine>? trialBalance, MigrationFileResult<OpenItemLine>? receivables, MigrationFileResult<OpenItemLine>? payables, MigrationFileResult<StockLayerLine>? stock)
    {
        ArgumentNullException.ThrowIfNull(ctx); ArgumentNullException.ThrowIfNull(controlAccounts); ArgumentNullException.ThrowIfNull(refs);
        var issues = new List<(string?, MigrationIssue)>();
        var files = new List<(string Template, string Sha)>();
        var refs4 = new List<MigrationEvidence.FileRef>();

        void Add(string? t, IEnumerable<MigrationIssue> list) { foreach (var i in list) issues.Add((t, i)); }
        var slotMismatch = false;
        bool Take<T>(MigrationFileResult<T>? f, MigrationTemplateKind expectedKind)
        {
            if (f is null) return false;
            var code = f.Template?.Code;
            if (!f.IsOk) { Add(code, f.Issues.Count > 0 ? f.Issues : [new MigrationIssue("file_refused")]); return true; }
            // a result for another template can never stand in for the expected one (a payables file passed as receivables is refused)
            if (f.Template is null || f.Template.Kind != expectedKind || f.FileSha256 is null) { issues.Add((code, new MigrationIssue("template_unknown"))); slotMismatch = true; return true; }
            files.Add((f.Template.Code, f.FileSha256));
            refs4.Add(new MigrationEvidence.FileRef(f.Template, f.FileSha256));
            return true;
        }
        var any = false;
        any |= Take(trialBalance, MigrationTemplateKind.OpeningTrialBalance);
        any |= Take(receivables, MigrationTemplateKind.OpeningReceivables);
        any |= Take(payables, MigrationTemplateKind.OpeningPayables);
        any |= Take(stock, MigrationTemplateKind.OpeningStock);
        if (!any) issues.Add((null, new MigrationIssue("analysis_empty")));

        // partial import: subledgers cannot be analysed (or later applied) without the trial balance they must reconcile to
        if (trialBalance is null && (receivables is not null || payables is not null || stock is not null)) issues.Add((null, new MigrationIssue("trial_balance_required")));

        // duplicate import: the same exact bytes supplied for two templates
        foreach (var g in files.GroupBy(f => f.Sha, StringComparer.Ordinal).Where(g => g.Count() > 1))
            issues.Add((null, new MigrationIssue("duplicate_file_in_analysis", Detail: g.Key)));

        // the company timezone is part of the plan; an unknown, empty or invalid id refuses and never throws
        var tzOk = !string.IsNullOrWhiteSpace(timeZoneId);
        if (tzOk)
        {
            try { _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId!); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException or System.Security.SecurityException) { tzOk = false; }
        }
        if (!tzOk) issues.Add((null, new MigrationIssue("timezone_unknown")));

        // a result read for another template is never reconciled (no report built from misplaced lines)
        var allOk = !slotMismatch && (trialBalance?.IsOk ?? true) && (receivables?.IsOk ?? true) && (payables?.IsOk ?? true) && (stock?.IsOk ?? true);
        MigrationReconciliationReport? report = null;
        if (allOk && any)
        {
            var tb = trialBalance?.Lines ?? [];
            var ar = receivables?.Lines ?? [];
            var ap = payables?.Lines ?? [];
            var st = stock?.Lines ?? [];
            if (trialBalance is { IsOk: true })
            {
                Add("opening_trial_balance", MigrationValidator.ValidateTrialBalance(tb, ctx)); Add("opening_trial_balance", MigrationReferenceValidator.ValidateTrialBalance(tb, refs));
            }
            if (receivables is { IsOk: true }) { Add("opening_receivables", MigrationValidator.ValidateOpenItems(ar, ctx)); Add("opening_receivables", MigrationReferenceValidator.ValidateOpenItems(ar, refs)); }
            if (payables is { IsOk: true }) { Add("opening_payables", MigrationValidator.ValidateOpenItems(ap, ctx)); Add("opening_payables", MigrationReferenceValidator.ValidateOpenItems(ap, refs)); }
            if (stock is { IsOk: true }) { Add("opening_stock", MigrationValidator.ValidateStock(st, ctx)); Add("opening_stock", MigrationReferenceValidator.ValidateStock(st, refs)); }
            report = MigrationReconciliation.Reconcile(ctx.BaseCurrency, tb, controlAccounts, ar, ap, st);
            Add(null, report.Issues);
        }

        var passed = issues.Count == 0 && report is { Passed: true };
        string? plan = null, digest = null;
        if (passed)
        {
            plan = MigrationEvidence.PlanHash(refs4, ctx.Cutover, timeZoneId!);
            digest = MigrationEvidence.EvidenceDigest(plan, MigrationEvidence.ContextFingerprint(ctx, controlAccounts), report!);
        }
        return new MigrationAnalysisResult(passed, issues, report, plan, digest, [.. files.OrderBy(f => f.Template, StringComparer.Ordinal)]);
    }
}
