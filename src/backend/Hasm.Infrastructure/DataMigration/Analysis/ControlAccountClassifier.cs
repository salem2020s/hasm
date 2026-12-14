namespace Hasm.Infrastructure.DataMigration.Analysis;

public enum ControlAccountStatus : short
{
    /// <summary>No configuration assigns the account a control kind and it carries no register: ordinary GL.</summary>
    Ordinary = 0,
    /// <summary>Exactly one control kind, no register.</summary>
    Classified = 1,
    /// <summary>More than one kind, or a kind together with a register-bound role: refused, never resolved by priority.</summary>
    Conflicting = 2,
    /// <summary>A register the v1 templates cannot populate is bound to the account (and no control kind): a balance blocks acceptance.</summary>
    RegisterBound = 3,
}

/// <summary>Result for one chart account. All lists are sorted ordinally so the result never depends on input order.</summary>
public sealed record AccountClassification(string AccountCode, ControlAccountStatus Status, IReadOnlyList<ControlKind> Kinds, IReadOnlyList<string> RegisterBoundReasons, IReadOnlyList<ControlKind> InactiveOnlyKinds)
{
    public ControlKind? Kind => Status == ControlAccountStatus.Classified ? Kinds[0] : null;
}

/// <summary>Register-bound reason tokens (stable evidence strings; one row per account role of design section 2, revision 3).</summary>
public static class RegisterBoundReasons
{
    public const string ChequeReceivable = "cheque_policy_receivable";
    public const string ChequeUnderCollection = "cheque_policy_under_collection";
    public const string ChequeReturned = "cheque_policy_returned";
    public const string UnbilledReceivable = "commercial_unbilled_receivable";
    public const string NegativeStockObligation = "inventory_negative_stock_obligation";
    public const string ReceiptCounterGrni = "inventory_receipt_counter_grni";
}

/// <summary>
/// Read-only derivation of the control kind set per chart account (design section 2; revision 3). Pure: no I/O, no clock, no randomness. Kinds come ONLY from explicit configuration
/// (customer/supplier role accounts, commercial mapping receivable accounts, inventory accounts); never from an account number, name, type or balance sign. Every explicit reference counts, active
/// or not, current or historical (fail closed, precedent CashVoucherService). Cash/bank-bound accounts, the inventory issue/adjustment/variance counter accounts and the commercial issue counter
/// account (KC, unsettable while COGS clearing is refused) are deliberately NOT register-bound.
/// </summary>
public sealed class ControlAccountClassifier
{
    private readonly Dictionary<string, AccountClassification> _byAccount;

    private ControlAccountClassifier(Dictionary<string, AccountClassification> byAccount) => _byAccount = byAccount;

    public static ControlAccountClassifier Build(ControlConfigurationSnapshot config, IReadOnlyDictionary<string, string?> itemInventoryAccount)
    {
        ArgumentNullException.ThrowIfNull(config); ArgumentNullException.ThrowIfNull(itemInventoryAccount);
        // (account, kind) -> true when at least one LIVE source assigns it (active role, current version, item account)
        var kinds = new Dictionary<(string, ControlKind), bool>();
        var bound = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        void Kind(string? account, ControlKind kind, bool live)
        {
            if (string.IsNullOrEmpty(account)) return;
            kinds[(account, kind)] = kinds.TryGetValue((account, kind), out var was) && was || live;
        }
        void Bound(string? account, string reason)
        {
            if (string.IsNullOrEmpty(account)) return;
            if (!bound.TryGetValue(account, out var s)) bound[account] = s = new SortedSet<string>(StringComparer.Ordinal);
            s.Add(reason);
        }

        foreach (var r in config.PartyRoles) Kind(r.ControlAccountCode, r.Role == ControlPartyRole.Customer ? ControlKind.Receivable : ControlKind.Payable, r.IsActive);
        foreach (var v in config.MappingVersions)
        {
            foreach (var l in v.Lines) { Kind(l.ReceivableAccountCode, ControlKind.Receivable, v.IsCurrent); Bound(l.UnbilledReceivableAccountCode, RegisterBoundReasons.UnbilledReceivable); }
        }
        foreach (var v in config.InventoryVersions)
        {
            Kind(v.DefaultInventoryAccountCode, ControlKind.Inventory, v.IsCurrent);
            foreach (var g in v.GroupAccountCodes) Kind(g, ControlKind.Inventory, v.IsCurrent);
            Bound(v.ObligationAccountCode, RegisterBoundReasons.NegativeStockObligation);
            Bound(v.ReceiptCounterAccountCode, RegisterBoundReasons.ReceiptCounterGrni);
        }
        foreach (var kv in itemInventoryAccount) Kind(kv.Value, ControlKind.Inventory, true);
        foreach (var c in config.ChequePolicies)
        {
            Bound(c.ReceivableAccountCode, RegisterBoundReasons.ChequeReceivable);
            Bound(c.UnderCollectionAccountCode, RegisterBoundReasons.ChequeUnderCollection);
            Bound(c.ReturnedAccountCode, RegisterBoundReasons.ChequeReturned);
        }

        var accounts = new SortedSet<string>(kinds.Keys.Select(k => k.Item1).Concat(bound.Keys), StringComparer.Ordinal);
        var result = new Dictionary<string, AccountClassification>(StringComparer.Ordinal);
        foreach (var a in accounts)
        {
            var ks = kinds.Where(k => k.Key.Item1 == a).OrderBy(k => (short)k.Key.Item2).ToList();
            var kindList = ks.Select(k => k.Key.Item2).ToList();
            var inactiveOnly = ks.Where(k => !k.Value).Select(k => k.Key.Item2).ToList();
            var reasons = bound.TryGetValue(a, out var rs) ? rs.ToList() : [];
            var status = (kindList.Count, reasons.Count) switch
            {
                (0, > 0) => ControlAccountStatus.RegisterBound,
                ( > 1, _) or ( > 0, > 0) => ControlAccountStatus.Conflicting,
                (1, 0) => ControlAccountStatus.Classified,
                _ => ControlAccountStatus.Ordinary,
            };
            result[a] = new AccountClassification(a, status, kindList, reasons, inactiveOnly);
        }
        return new ControlAccountClassifier(result);
    }

    /// <summary>The classification of an account; an account no configuration mentions is <see cref="ControlAccountStatus.Ordinary"/>.</summary>
    public AccountClassification Get(string accountCode) =>
        _byAccount.TryGetValue(accountCode, out var c) ? c : new AccountClassification(accountCode, ControlAccountStatus.Ordinary, [], [], []);

    /// <summary>Every classified account in ordinal order (the evidence of what the analysis relied on).</summary>
    public IReadOnlyList<AccountClassification> All => [.. _byAccount.Values.OrderBy(c => c.AccountCode, StringComparer.Ordinal)];

    /// <summary>The map the M2a analyzer takes: ONLY accounts with exactly one kind and no register binding. Conflicting and register-bound accounts are never in it, so the analyzer can never reconcile against them.</summary>
    public IReadOnlyDictionary<string, ControlKind> ControlMap =>
        _byAccount.Values.Where(c => c.Status == ControlAccountStatus.Classified).ToDictionary(c => c.AccountCode, c => c.Kinds[0], StringComparer.Ordinal);
}
