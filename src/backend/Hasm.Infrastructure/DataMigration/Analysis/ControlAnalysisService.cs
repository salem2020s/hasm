using System.Globalization;

namespace Hasm.Infrastructure.DataMigration.Analysis;

/// <summary>File totals of one (control kind, control account, party, currency): the party-level detail summed per account, reported next to the GL control balance in <see cref="MigrationReconciliationReport.Rows"/>.
/// There is never a second GL balance per party (design 4, settled S-2).</summary>
public sealed record PartyAccountTotal(ControlKind Kind, string AccountCode, string PartyCode, string Currency, int LineCount, decimal FileFc, decimal FileBase);

/// <summary>Outcome of the M2b analysis. Read-only evidence: nothing was written, applied or authorized. <c>PlanHash</c> and <c>EvidenceDigest</c> exist ONLY when no finding of any kind exists (design 3).</summary>
public sealed record ControlAnalysisResult(bool Passed, IReadOnlyList<(string? Template, MigrationIssue Issue)> Issues, MigrationReconciliationReport? Report, string? PlanHash, string? EvidenceDigest,
    IReadOnlyList<(string Template, string FileSha256)> Files, IReadOnlyList<AccountClassification> Classifications, IReadOnlyList<PartyAccountTotal> PartyTotals)
{
    /// <summary>Constant false: the analysis never authorizes an apply (the gate is <c>MigrationPolicy.ApplyAuthorized</c>, D-214).</summary>
    public bool ApplyAuthorized => false;
}

/// <summary>
/// Phase 3.27 slice M2b (code only, unwired): derives the control-account classification from an explicit configuration snapshot, runs the existing M2a <see cref="MigrationAnalyzer"/> with it and adds the
/// M2b findings (register-bound balances, kind conflicts, unmapped control accounts, per-party binding, abnormal sign, inactive-only references). Strictly read-only: no I/O, no clock, no randomness, no
/// ledger write; the same inputs always give the same result. Fails closed: any finding withholds the plan hash and evidence digest. <c>ApplyAuthorized</c> is always false (D-214 gate untouched).
/// </summary>
public static class ControlAnalysisService
{
    public static ControlAnalysisResult Analyze(MigrationContext ctx, string? timeZoneId, ControlConfigurationSnapshot config, MigrationReferenceData refs,
        MigrationFileResult<TrialBalanceLine>? trialBalance, MigrationFileResult<OpenItemLine>? receivables, MigrationFileResult<OpenItemLine>? payables, MigrationFileResult<StockLayerLine>? stock)
    {
        ArgumentNullException.ThrowIfNull(ctx); ArgumentNullException.ThrowIfNull(config); ArgumentNullException.ThrowIfNull(refs);
        var classifier = ControlAccountClassifier.Build(config, refs.ItemInventoryAccount);
        var baseResult = MigrationAnalyzer.Analyze(ctx, timeZoneId, classifier.ControlMap, refs, trialBalance, receivables, payables, stock);

        var tb = trialBalance is { IsOk: true } ? trialBalance.Lines : [];
        var ar = receivables is { IsOk: true } ? receivables.Lines : [];
        var ap = payables is { IsOk: true } ? payables.Lines : [];
        var st = stock is { IsOk: true } ? stock.Lines : [];
        // lines of a file whose template is not the expected one are never analysed (the base analysis refuses the slot)
        if (trialBalance?.Template?.Kind != MigrationTemplateKind.OpeningTrialBalance) tb = [];
        if (receivables?.Template?.Kind != MigrationTemplateKind.OpeningReceivables) ar = [];
        if (payables?.Template?.Kind != MigrationTemplateKind.OpeningPayables) ap = [];
        if (stock?.Template?.Kind != MigrationTemplateKind.OpeningStock) st = [];

        var extras = new List<(string? Template, MigrationIssue Issue)>();
        var used = new SortedSet<string>(StringComparer.Ordinal);
        var refusedAccounts = new HashSet<string>(StringComparer.Ordinal);

        void Account(string template, string account, int row, string column, bool subledger)
        {
            used.Add(account);
            var c = classifier.Get(account);
            switch (c.Status)
            {
                case ControlAccountStatus.RegisterBound:
                    refusedAccounts.Add(account);
                    extras.Add((template, new MigrationIssue("subledger_bound_not_migratable_v1", row, column, account)));
                    break;
                case ControlAccountStatus.Conflicting:
                    refusedAccounts.Add(account);
                    extras.Add((template, new MigrationIssue("control_kind_conflict", row, column, account)));
                    break;
                case ControlAccountStatus.Ordinary when subledger && refs.Accounts.Contains(account):
                    extras.Add((template, new MigrationIssue("control_account_unmapped", row, column, account)));
                    break;
            }
        }
        foreach (var l in tb) Account("opening_trial_balance", l.AccountCode, l.RowNo, "account_code", false);
        foreach (var l in ar) Account("opening_receivables", l.ControlAccountCode, l.RowNo, "control_account_code", true);
        foreach (var l in ap) Account("opening_payables", l.ControlAccountCode, l.RowNo, "control_account_code", true);
        foreach (var l in st) Account("opening_stock", l.InventoryAccountCode, l.RowNo, "inventory_account_code", true);

        foreach (var i in PartyControlBinding.BindReceivables(ar, config)) extras.Add(("opening_receivables", i));
        foreach (var i in PartyControlBinding.BindPayables(ap, config)) extras.Add(("opening_payables", i));

        // KC (commercial issue counter) cannot be set while COGS clearing is refused; a value means clearing was activated and its register status needs the design re-review before ordinary GL (design 2): fail closed
        foreach (var v in config.InventoryVersions.Where(v => !string.IsNullOrEmpty(v.CommercialIssueCounterAccountCode)).OrderBy(v => v.Version))
            extras.Add((null, new MigrationIssue("commercial_issue_counter_not_reviewed", Detail: v.CommercialIssueCounterAccountCode)));

        foreach (var a in used)
        {
            var c = classifier.Get(a);
            if (c.Status == ControlAccountStatus.Classified && c.InactiveOnlyKinds.Count > 0)
                extras.Add((null, new MigrationIssue("control_reference_inactive_only", Detail: a)));
        }

        if (baseResult.Report is { } report)
        {
            foreach (var r in report.Rows)
            {
                var abnormal = r.Kind == ControlKind.Receivable ? r.GlBase < 0m || r.GlFc < 0m : r.Kind == ControlKind.Payable && (r.GlBase > 0m || r.GlFc > 0m);
                if (abnormal)
                    extras.Add((null, new MigrationIssue("control_balance_abnormal_sign", Column: null,
                        Detail: string.Create(CultureInfo.InvariantCulture, $"{r.Kind}/{r.AccountCode}/{r.BranchCode}/{r.Currency}: fc {r.GlFc}, base {r.GlBase}"))));
            }
        }

        // a refused (conflicting or register-bound) account is reported with its specific code, not as "not a control account"
        var issues = new List<(string? Template, MigrationIssue Issue)>();
        foreach (var t in baseResult.Issues)
            if (!(t.Issue.Code == "subledger_account_not_control" && t.Issue.Detail is { } d && refusedAccounts.Contains(d))) issues.Add(t);
        issues.AddRange(extras.OrderBy(e => e.Template ?? "", StringComparer.Ordinal).ThenBy(e => e.Issue.RowNo).ThenBy(e => e.Issue.Code, StringComparer.Ordinal)
            .ThenBy(e => e.Issue.Column ?? "", StringComparer.Ordinal).ThenBy(e => e.Issue.Detail ?? "", StringComparer.Ordinal));

        var passed = baseResult.Passed && extras.Count == 0;
        return new ControlAnalysisResult(passed, issues, baseResult.Report, passed ? baseResult.PlanHash : null, passed ? baseResult.EvidenceDigest : null, baseResult.Files,
            classifier.All, PartyTotals(ar, ap));
    }

    private static IReadOnlyList<PartyAccountTotal> PartyTotals(IReadOnlyList<OpenItemLine> ar, IReadOnlyList<OpenItemLine> ap)
    {
        static IEnumerable<PartyAccountTotal> Of(ControlKind kind, IReadOnlyList<OpenItemLine> lines) =>
            lines.GroupBy(l => (l.ControlAccountCode, l.PartyCode, l.Currency))
                .Select(g => new PartyAccountTotal(kind, g.Key.ControlAccountCode, g.Key.PartyCode, g.Key.Currency, g.Count(), g.Sum(l => l.AmountFc), g.Sum(l => l.AmountBase)));
        return [.. Of(ControlKind.Receivable, ar).Concat(Of(ControlKind.Payable, ap))
            .OrderBy(t => (short)t.Kind).ThenBy(t => t.AccountCode, StringComparer.Ordinal).ThenBy(t => t.PartyCode, StringComparer.Ordinal).ThenBy(t => t.Currency, StringComparer.Ordinal)];
    }
}
