namespace Hasm.Infrastructure.DataMigration.Analysis;

/// <summary>
/// Per-party control-account binding of opening items (design 2a). Pure and fail closed. A line must name its party's OWN control account: payables (D-571, Purchasing S6 option A: no company-default,
/// no mapping fallback), receivables per OQ-1 option C until the owner answers (the line account must equal the customer role account AND the receivable candidate set M of the current commercial
/// mapping must be exactly that one account). The binding never corrects, defaults or guesses an account.
/// </summary>
public static class PartyControlBinding
{
    /// <summary>The receivable candidate set M (design 2a): distinct <c>ReceivableAccountCode</c> over every line of every CURRENT mapping version whose document type creates a customer receivable. Ordinal order.</summary>
    public static IReadOnlyList<string> ReceivableCandidates(ControlConfigurationSnapshot config) =>
        [.. config.MappingVersions.Where(v => v.IsCurrent).SelectMany(v => v.Lines).Where(l => l.CreatesCustomerReceivable && !string.IsNullOrEmpty(l.ReceivableAccountCode))
            .Select(l => l.ReceivableAccountCode!).Distinct(StringComparer.Ordinal).OrderBy(a => a, StringComparer.Ordinal)];

    public static IReadOnlyList<MigrationIssue> BindPayables(IReadOnlyList<OpenItemLine> lines, ControlConfigurationSnapshot config)
    {
        var issues = new List<MigrationIssue>();
        foreach (var l in lines)
        {
            var role = ResolveRole(config, l, ControlPartyRole.Supplier, "supplier_role_missing", "supplier_role_inactive", "supplier_control_account_missing", issues, out var account);
            if (role && !string.Equals(account, l.ControlAccountCode, StringComparison.Ordinal))
                issues.Add(new MigrationIssue("party_control_account_mismatch", l.RowNo, "control_account_code", l.PartyCode));
        }
        return issues;
    }

    public static IReadOnlyList<MigrationIssue> BindReceivables(IReadOnlyList<OpenItemLine> lines, ControlConfigurationSnapshot config)
    {
        var issues = new List<MigrationIssue>();
        if (lines.Count == 0) return issues;
        var m = ReceivableCandidates(config);
        // company level, reported once (never per line): the authoritative mapping account is not determinable
        if (m.Count == 0) issues.Add(new MigrationIssue("control_mapping_missing"));
        else if (m.Count > 1) issues.Add(new MigrationIssue("control_mapping_ambiguous", Detail: string.Join(",", m)));
        foreach (var l in lines)
        {
            var role = ResolveRole(config, l, ControlPartyRole.Customer, "customer_role_missing", "customer_role_inactive", "customer_control_account_missing", issues, out var account);
            if (!role) continue;
            var sameAsRole = string.Equals(account, l.ControlAccountCode, StringComparison.Ordinal);
            // with exactly one candidate the line account must also be that candidate; with none or several the company-level finding already blocks
            var sameAsMapping = m.Count != 1 || string.Equals(m[0], l.ControlAccountCode, StringComparison.Ordinal);
            if (!sameAsRole || !sameAsMapping) issues.Add(new MigrationIssue("party_control_account_mismatch", l.RowNo, "control_account_code", l.PartyCode));
        }
        return issues;
    }

    /// <summary>Resolves the single ACTIVE role of the party. Returns true only when exactly one active role with an account exists; otherwise adds the refusal (a party with more than one active role of the same kind is ambiguous).</summary>
    private static bool ResolveRole(ControlConfigurationSnapshot config, OpenItemLine l, ControlPartyRole kind, string missing, string inactive, string noAccount, List<MigrationIssue> issues, out string? account)
    {
        account = null;
        var roles = config.PartyRoles.Where(r => r.Role == kind && string.Equals(r.PartyCode, l.PartyCode, StringComparison.Ordinal)).ToList();
        if (roles.Count == 0) { issues.Add(new MigrationIssue(missing, l.RowNo, "party_code", l.PartyCode)); return false; }
        var active = roles.Where(r => r.IsActive).ToList();
        if (active.Count == 0) { issues.Add(new MigrationIssue(inactive, l.RowNo, "party_code", l.PartyCode)); return false; }
        if (active.Count > 1) { issues.Add(new MigrationIssue("control_mapping_ambiguous", l.RowNo, "party_code", l.PartyCode)); return false; }
        if (string.IsNullOrEmpty(active[0].ControlAccountCode)) { issues.Add(new MigrationIssue(noAccount, l.RowNo, "party_code", l.PartyCode)); return false; }
        account = active[0].ControlAccountCode;
        return true;
    }
}
