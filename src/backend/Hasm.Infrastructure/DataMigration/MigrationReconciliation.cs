using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.DataMigration;

/// <summary>Company facts the pure validation needs (read from the company database by a later slice). <c>CurrencyMinorUnits</c> holds every ENABLED currency, the base currency included.
/// <c>DutyProfile</c> is the company's duty profile in force (D-578); it is part of the context fingerprint, so the evidence records it and a change after approval changes the digest.</summary>
public sealed record MigrationContext(string BaseCurrency, IReadOnlyDictionary<string, int> CurrencyMinorUnits, DateOnly Cutover, bool MultiCurrencyEntitled,
    MigrationDutyProfile DutyProfile = MigrationDutyProfile.FourPerson);

/// <summary>
/// Context validation of parsed canonical lines (design section 5.1). Pure. Nothing is rounded, converted or defaulted: an amount finer than the currency's minor units is refused, a base-currency line
/// must carry identical FC and base amounts, a foreign currency needs the multi-currency entitlement, and opening documents and layers must lie before the cutover.
/// </summary>
public static class MigrationValidator
{
    public static IReadOnlyList<MigrationIssue> ValidateTrialBalance(IReadOnlyList<TrialBalanceLine> lines, MigrationContext ctx)
    {
        var issues = new List<MigrationIssue>();
        var keys = new Dictionary<(string, string?, string), int>();
        foreach (var l in lines)
        {
            CheckAmounts(l.RowNo, l.Currency, l.AmountFc, l.AmountBase, ctx, issues);
            var key = (l.AccountCode, l.BranchCode, l.Currency);
            if (keys.TryGetValue(key, out var first)) issues.Add(new MigrationIssue("duplicate_balance_key", l.RowNo, "account_code", first.ToString(CultureInfo.InvariantCulture)));
            else keys[key] = l.RowNo;
        }
        return issues;
    }

    public static IReadOnlyList<MigrationIssue> ValidateOpenItems(IReadOnlyList<OpenItemLine> lines, MigrationContext ctx)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            CheckAmounts(l.RowNo, l.Currency, l.AmountFc, l.AmountBase, ctx, issues);
            if (l.DocumentDate >= ctx.Cutover) issues.Add(new MigrationIssue("document_on_or_after_cutover", l.RowNo, "document_date"));
            if (l.DueDate is { } due && due < l.DocumentDate) issues.Add(new MigrationIssue("due_before_document", l.RowNo, "due_date"));
        }
        return issues;
    }

    public static IReadOnlyList<MigrationIssue> ValidateStock(IReadOnlyList<StockLayerLine> lines, MigrationContext ctx)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            if (!ctx.CurrencyMinorUnits.TryGetValue(ctx.BaseCurrency, out var baseMinor)) { issues.Add(new MigrationIssue("currency_not_enabled", l.RowNo, "value_base", ctx.BaseCurrency)); continue; }
            if (Scale(l.ValueBase) > baseMinor) issues.Add(new MigrationIssue("amount_precision_exceeds_currency", l.RowNo, "value_base"));
            if (l.LayerDate >= ctx.Cutover) issues.Add(new MigrationIssue("layer_on_or_after_cutover", l.RowNo, "layer_date"));
        }
        return issues;
    }

    private static void CheckAmounts(int row, string currency, decimal fc, decimal @base, MigrationContext ctx, List<MigrationIssue> issues)
    {
        if (!ctx.CurrencyMinorUnits.TryGetValue(currency, out var minor)) { issues.Add(new MigrationIssue("currency_not_enabled", row, "currency", currency)); return; }
        if (!ctx.CurrencyMinorUnits.TryGetValue(ctx.BaseCurrency, out var baseMinor)) { issues.Add(new MigrationIssue("currency_not_enabled", row, "amount_base", ctx.BaseCurrency)); return; }
        var foreign = !string.Equals(currency, ctx.BaseCurrency, StringComparison.Ordinal);
        if (foreign && !ctx.MultiCurrencyEntitled) issues.Add(new MigrationIssue("multi_currency_not_entitled", row, "currency", currency));
        if (Scale(fc) > minor) issues.Add(new MigrationIssue("amount_precision_exceeds_currency", row, "amount_fc"));
        if (Scale(@base) > baseMinor) issues.Add(new MigrationIssue("amount_precision_exceeds_currency", row, "amount_base"));
        if (!foreign && fc != @base) issues.Add(new MigrationIssue("base_currency_amount_mismatch", row, "amount_base"));
    }

    /// <summary>Number of significant decimal places (trailing zeros ignored).</summary>
    public static int Scale(decimal v)
    {
        v /= 1.000000000000000000000000000000000m;      // normalizes trailing zeros away
        return (decimal.GetBits(v)[3] >> 16) & 0xFF;
    }
}

public enum ControlKind : short { Receivable = 1, Payable = 2, Inventory = 3 }

public sealed record TrialBalanceTotals(decimal BaseDebit, decimal BaseCredit, decimal BaseDifference, IReadOnlyList<CurrencyTotal> ByCurrency)
{
    public bool Balanced => BaseDifference == 0m;
}

/// <summary>FC totals of one currency (information only: an FC trial balance need not balance).</summary>
public sealed record CurrencyTotal(string Currency, decimal FcDebit, decimal FcCredit, decimal BaseDebit, decimal BaseCredit);

/// <summary>One reconciliation key: control kind, account, branch and currency. Amounts are signed (debit positive). Differences are GL minus subledger.</summary>
public sealed record ControlReconciliationRow(ControlKind Kind, string AccountCode, string? BranchCode, string Currency, decimal GlFc, decimal GlBase, decimal SubledgerFc, decimal SubledgerBase)
{
    public decimal FcDifference => GlFc - SubledgerFc;
    public decimal BaseDifference => GlBase - SubledgerBase;
    public bool Reconciled => FcDifference == 0m && BaseDifference == 0m;
}

public sealed record MigrationReconciliationReport(TrialBalanceTotals Totals, IReadOnlyList<ControlReconciliationRow> Rows, IReadOnlyList<MigrationIssue> Issues)
{
    public bool Passed => Issues.Count == 0;
}

/// <summary>
/// Reconciliation of the opening files (design sections 5.2-5.3; owner topics 4 and 5). Pure. The opening trial balance is the ONLY source of every control-account amount; subledger files are reconciled
/// to it with tolerance exactly zero, in FC and in base, per (control kind, account, branch, currency). Nothing is netted away, rounded, revalued or plugged.
/// </summary>
public static class MigrationReconciliation
{
    public static TrialBalanceTotals Totals(IReadOnlyList<TrialBalanceLine> lines)
    {
        decimal dr = 0, cr = 0;
        var byCur = new SortedDictionary<string, (decimal FcDr, decimal FcCr, decimal BDr, decimal BCr)>(StringComparer.Ordinal);
        foreach (var l in lines)
        {
            var t = byCur.TryGetValue(l.Currency, out var x) ? x : default;
            if (l.Side == BalanceSide.Debit) { dr += l.AmountBase; t.FcDr += l.AmountFc; t.BDr += l.AmountBase; }
            else { cr += l.AmountBase; t.FcCr += l.AmountFc; t.BCr += l.AmountBase; }
            byCur[l.Currency] = t;
        }
        return new TrialBalanceTotals(dr, cr, dr - cr, [.. byCur.Select(kv => new CurrencyTotal(kv.Key, kv.Value.FcDr, kv.Value.FcCr, kv.Value.BDr, kv.Value.BCr))]);
    }

    /// <param name="controlAccounts">Every AR, AP and inventory control account of the company, by account code.</param>
    public static MigrationReconciliationReport Reconcile(string baseCurrency, IReadOnlyList<TrialBalanceLine> trialBalance, IReadOnlyDictionary<string, ControlKind> controlAccounts,
        IReadOnlyList<OpenItemLine> receivables, IReadOnlyList<OpenItemLine> payables, IReadOnlyList<StockLayerLine> stock)
    {
        var issues = new List<MigrationIssue>();
        var totals = Totals(trialBalance);
        if (!totals.Balanced) issues.Add(new MigrationIssue("trial_balance_not_balanced", Detail: totals.BaseDifference.ToString(CultureInfo.InvariantCulture)));

        // FC residual per (account, branch, foreign currency) of the trial balance. DEFENCE IN DEPTH: after reading and validation (strictly positive amounts, one line per key) a residual line
        // (FC 0, base non-zero) is already refused as amount_not_positive; this check keeps the rule true if the calculator is ever fed unvalidated or aggregated lines.
        foreach (var g in trialBalance.GroupBy(l => (l.AccountCode, l.BranchCode, l.Currency)).OrderBy(g => g.Key.AccountCode, StringComparer.Ordinal).ThenBy(g => g.Key.BranchCode, StringComparer.Ordinal).ThenBy(g => g.Key.Currency, StringComparer.Ordinal))
        {
            if (g.Key.Currency == baseCurrency) continue;
            var fc = g.Sum(Signed(l => l.AmountFc));
            var b = g.Sum(Signed(l => l.AmountBase));
            if ((fc == 0m) != (b == 0m)) issues.Add(new MigrationIssue("fc_residual_unexplained", g.Min(l => l.RowNo), "amount_base", $"{g.Key.AccountCode}/{g.Key.Currency}"));
        }

        var keys = new SortedDictionary<(ControlKind, string, string, string), (decimal GlFc, decimal GlBase, decimal SubFc, decimal SubBase)>(OrdinalKeyOrder);
        static (ControlKind, string, string, string) Key(ControlKind k, string acc, string? br, string cur) => (k, acc, br ?? "", cur);

        foreach (var l in trialBalance)
        {
            if (!controlAccounts.TryGetValue(l.AccountCode, out var kind)) continue;
            if (kind == ControlKind.Inventory && l.Currency != baseCurrency) { issues.Add(new MigrationIssue("inventory_control_foreign_currency", l.RowNo, "currency", l.AccountCode)); continue; }
            var k = Key(kind, l.AccountCode, l.BranchCode, l.Currency);
            var v = keys.TryGetValue(k, out var x) ? x : default;
            var sign = l.Side == BalanceSide.Debit ? 1m : -1m;
            v.GlFc += sign * l.AmountFc; v.GlBase += sign * l.AmountBase;
            keys[k] = v;
        }

        void Sub(ControlKind expected, string account, string? branch, string currency, decimal fc, decimal @base, int row, string column)
        {
            if (!controlAccounts.TryGetValue(account, out var kind)) { issues.Add(new MigrationIssue("subledger_account_not_control", row, column, account)); return; }
            if (kind != expected) { issues.Add(new MigrationIssue("control_kind_mismatch", row, column, account)); return; }
            var k = Key(kind, account, branch, currency);
            var v = keys.TryGetValue(k, out var x) ? x : default;
            v.SubFc += fc; v.SubBase += @base;
            keys[k] = v;
        }
        foreach (var r in receivables) Sub(ControlKind.Receivable, r.ControlAccountCode, r.BranchCode, r.Currency, r.AmountFc, r.AmountBase, r.RowNo, "control_account_code");
        foreach (var p in payables) Sub(ControlKind.Payable, p.ControlAccountCode, p.BranchCode, p.Currency, -p.AmountFc, -p.AmountBase, p.RowNo, "control_account_code");
        foreach (var s in stock) Sub(ControlKind.Inventory, s.InventoryAccountCode, s.BranchCode, baseCurrency, s.ValueBase, s.ValueBase, s.RowNo, "inventory_account_code");

        var rows = keys.Select(kv => new ControlReconciliationRow(kv.Key.Item1, kv.Key.Item2, kv.Key.Item3.Length == 0 ? null : kv.Key.Item3, kv.Key.Item4,
            kv.Value.GlFc, kv.Value.GlBase, kv.Value.SubFc, kv.Value.SubBase)).ToList();
        foreach (var r in rows.Where(r => !r.Reconciled))
            issues.Add(new MigrationIssue("control_balance_mismatch", Column: null,
                Detail: string.Create(CultureInfo.InvariantCulture, $"{r.Kind}/{r.AccountCode}/{r.BranchCode}/{r.Currency}: fc {r.FcDifference}, base {r.BaseDifference}")));
        return new MigrationReconciliationReport(totals, rows, issues);
    }

    /// <summary>Culture-independent key order (the evidence digest depends on it).</summary>
    private static readonly IComparer<(ControlKind, string, string, string)> OrdinalKeyOrder = Comparer<(ControlKind, string, string, string)>.Create((a, b) =>
    {
        var c = ((short)a.Item1).CompareTo((short)b.Item1);
        if (c == 0) c = string.CompareOrdinal(a.Item2, b.Item2);
        if (c == 0) c = string.CompareOrdinal(a.Item3, b.Item3);
        return c == 0 ? string.CompareOrdinal(a.Item4, b.Item4) : c;
    });

    private static Func<TrialBalanceLine, decimal> Signed(Func<TrialBalanceLine, decimal> amount) => l => l.Side == BalanceSide.Debit ? amount(l) : -amount(l);
}

/// <summary>Deterministic hashes binding an approval and the reconciliation evidence to exact inputs (design section 5.4).</summary>
public static class MigrationEvidence
{
    public sealed record FileRef(MigrationTemplate Template, string FileSha256);

    /// <summary>SHA-256 over a canonical, length-prefixed serialization of the templates and versions, file hashes (ordered by template kind, then hash), cutover date and company timezone id.</summary>
    public static string PlanHash(IReadOnlyList<FileRef> files, DateOnly cutover, string timeZoneId)
    {
        var sb = new StringBuilder();
        Field(sb, "hasm.migration.plan.v1");
        Field(sb, cutover.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Field(sb, timeZoneId);
        foreach (var f in files.OrderBy(f => (short)f.Template.Kind).ThenBy(f => f.FileSha256, StringComparer.Ordinal))
        {
            Field(sb, f.Template.Code); Field(sb, f.Template.Version.ToString(CultureInfo.InvariantCulture)); Field(sb, f.FileSha256);
        }
        return Hash(sb);
    }

    /// <summary>SHA-256 over the company context a reconciliation was computed with: base currency, every enabled currency with its minor units (ordinal order), cutover, multi-currency
    /// entitlement, duty profile (D-578) and the control-account classification (ordinal order). A change in any of them between approval and apply changes the evidence digest.</summary>
    public static string ContextFingerprint(MigrationContext ctx, IReadOnlyDictionary<string, ControlKind> controlAccounts)
    {
        var sb = new StringBuilder();
        Field(sb, "hasm.migration.context.v1");
        Field(sb, ctx.BaseCurrency);
        Field(sb, ctx.Cutover.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Field(sb, ctx.MultiCurrencyEntitled ? "multi" : "single");
        Field(sb, "profile:" + ((short)ctx.DutyProfile).ToString(CultureInfo.InvariantCulture));
        Field(sb, "currencies");
        foreach (var kv in ctx.CurrencyMinorUnits.OrderBy(k => k.Key, StringComparer.Ordinal)) { Field(sb, kv.Key); Field(sb, kv.Value.ToString(CultureInfo.InvariantCulture)); }
        Field(sb, "controls");
        foreach (var kv in controlAccounts.OrderBy(k => k.Key, StringComparer.Ordinal)) { Field(sb, kv.Key); Field(sb, ((short)kv.Value).ToString(CultureInfo.InvariantCulture)); }
        return Hash(sb);
    }

    /// <summary>SHA-256 over the plan hash, the context fingerprint and the canonical serialization of the report (totals, rows, issues in their deterministic order). Frozen at Prepare; Approve and
    /// Apply recompute it and must obtain the same value.</summary>
    public static string EvidenceDigest(string planHash, string contextFingerprint, MigrationReconciliationReport report)
    {
        var sb = new StringBuilder();
        Field(sb, "hasm.migration.evidence.v1");
        Field(sb, planHash);
        Field(sb, contextFingerprint);
        var t = report.Totals;
        Field(sb, N(t.BaseDebit)); Field(sb, N(t.BaseCredit)); Field(sb, N(t.BaseDifference));
        foreach (var c in t.ByCurrency) { Field(sb, c.Currency); Field(sb, N(c.FcDebit)); Field(sb, N(c.FcCredit)); Field(sb, N(c.BaseDebit)); Field(sb, N(c.BaseCredit)); }
        Field(sb, "rows");
        foreach (var r in report.Rows)
        {
            Field(sb, ((short)r.Kind).ToString(CultureInfo.InvariantCulture)); Field(sb, r.AccountCode); Field(sb, r.BranchCode ?? "\u0000"); Field(sb, r.Currency);
            Field(sb, N(r.GlFc)); Field(sb, N(r.GlBase)); Field(sb, N(r.SubledgerFc)); Field(sb, N(r.SubledgerBase));
        }
        Field(sb, "issues");
        foreach (var i in report.Issues) { Field(sb, i.Code); Field(sb, i.RowNo.ToString(CultureInfo.InvariantCulture)); Field(sb, i.Column ?? "\u0000"); Field(sb, i.Detail ?? "\u0000"); }
        return Hash(sb);
    }

    /// <summary>Canonical number text: invariant, trailing zeros removed (1.50 and 1.5 serialize identically).</summary>
    private static string N(decimal v) => (v / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    private static void Field(StringBuilder sb, string value) => sb.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append(';');

    private static string Hash(StringBuilder sb) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
}
