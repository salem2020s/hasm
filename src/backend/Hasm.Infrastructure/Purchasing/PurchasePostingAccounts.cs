using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Parties;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the purchase posting account resolution (owner decisions of 2026-12-11: Purchasing S6 option A, S7-1 option B; D-571). Part of the future API contract; persisted nowhere.</summary>
public static class PurchaseAccountRefusal
{
    public const string SupplierRoleMissing = "supplier_role_missing";
    public const string SupplierRoleInactive = "supplier_role_inactive";
    public const string SupplierControlAccountMissing = "supplier_control_account_missing";
    public const string SupplierControlAccountNotFound = "supplier_control_account_not_found";
    public const string SupplierControlAccountNotPostable = "supplier_control_account_not_postable";
    public const string SupplierControlAccountInactive = "supplier_control_account_inactive";
    public const string SupplierControlAccountMustBeLiability = "supplier_control_account_must_be_liability";
    public const string SupplierControlAccountCurrencyNotBase = "supplier_control_account_currency_not_base";
    /// <summary>The validated control account belongs to another supplier party than the document (M-1 of the batch 6 review).</summary>
    public const string SupplierControlAccountPartyMismatch = "supplier_control_account_party_mismatch";
    public const string InventoryAccountNotConfigured = "inventory_account_not_configured";
}

/// <summary>The live facts of one chart account (type, group flag, active flag, currency policy and currency) as read in the posting transaction.</summary>
public sealed record PostingAccountFacts(Guid Id, int Type, bool IsGroup, bool IsActive, int Policy, string? Currency);

/// <summary>
/// A supplier liability control account that passed <see cref="SupplierLiabilityAccountResolver"/>. It has no public constructor: the planners accept only this type, so the payable side of a purchase invoice or return can never come from
/// anywhere but the supplier role's own configured, validated control account (owner decision Purchasing S6 option A, 2026-12-11). There is deliberately NO company-default or mapping fallback.
/// </summary>
public sealed record ValidatedSupplierLiabilityAccount
{
    public Guid AccountId { get; }
    /// <summary>The supplier PARTY this account was validated for (the document's supplier id is the party id); the planners refuse a document of any other supplier.</summary>
    public Guid PartyId { get; }
    /// <summary>The supplier party role that carries the account.</summary>
    public Guid RoleId { get; }
    internal ValidatedSupplierLiabilityAccount(Guid accountId, Guid partyId, Guid roleId) { AccountId = accountId; PartyId = partyId; RoleId = roleId; }
}

public sealed record SupplierLiabilityResolution(ValidatedSupplierLiabilityAccount? Account, string? RefusalCode) { public bool Accepted => Account is not null; }

/// <summary>
/// Pure resolution of the payable account (owner decision Purchasing S6 option A): the account is the CONTROL ACCOUNT explicitly configured on the active supplier party role, re-validated against the live chart at posting time (it exists, is postable
/// and active, is a LIABILITY account, and is not limited to a foreign currency: the same rules the role save applies, repeated because the chart may have changed since). A missing role, an inactive role, a missing or an invalid account is refused with a stable code;
/// nothing is guessed and no company default exists.
/// </summary>
public static class SupplierLiabilityAccountResolver
{
    public static SupplierLiabilityResolution Resolve(PartyRoleView? supplierRole, PostingAccountFacts? controlAccount, string? baseCurrency)
    {
        static SupplierLiabilityResolution R(string code) => new(null, code);
        if (supplierRole is null || supplierRole.Role != PartyRoleKind.Supplier) return R(PurchaseAccountRefusal.SupplierRoleMissing);
        if (!supplierRole.IsActive) return R(PurchaseAccountRefusal.SupplierRoleInactive);
        if (supplierRole.ControlAccountId is not { } id || id == Guid.Empty) return R(PurchaseAccountRefusal.SupplierControlAccountMissing);
        if (controlAccount is null || controlAccount.Id != id) return R(PurchaseAccountRefusal.SupplierControlAccountNotFound);
        if (controlAccount.IsGroup) return R(PurchaseAccountRefusal.SupplierControlAccountNotPostable);
        if (!controlAccount.IsActive) return R(PurchaseAccountRefusal.SupplierControlAccountInactive);
        if (controlAccount.Type != (int)AccountType.Liability) return R(PurchaseAccountRefusal.SupplierControlAccountMustBeLiability);
        if (controlAccount.Policy == (int)AccountCurrencyPolicy.Specific && !string.Equals(controlAccount.Currency, baseCurrency, StringComparison.Ordinal)) return R(PurchaseAccountRefusal.SupplierControlAccountCurrencyNotBase);
        return new(new ValidatedSupplierLiabilityAccount(id, supplierRole.PartyId, supplierRole.Id), null);
    }
}

/// <summary>An inventory account resolved by the stock engine's own rule and re-validated by the engine's posting-time check. Constructible only by <see cref="PurchaseInventoryAccountResolver"/>.</summary>
public sealed record ResolvedPurchaseInventoryAccount
{
    public Guid AccountId { get; }
    internal ResolvedPurchaseInventoryAccount(Guid accountId) => AccountId = accountId;
}

public sealed record PurchaseInventoryAccountResolution(ResolvedPurchaseInventoryAccount? Account, string? RefusalCode) { public bool Accepted => Account is not null; }

/// <summary>
/// Pure resolution of the inventory account of a purchase line (owner decision S7-1 option B, 2026-12-11): the stock engine's authoritative per-item-group mapping (<see cref="InventoryAccountResolver"/>: the item's group, then its parents, then the
/// company default of the inventory accounting version) and its posting-time account check (<c>InventoryAccountingService.CheckPostingAccount</c>) are REUSED, never copied: purchasing has no inventory account of its own. Nothing configured is refused
/// <c>inventory_account_not_configured</c>; an invalid account carries the engine's own code.
/// </summary>
public static class PurchaseInventoryAccountResolver
{
    public static PurchaseInventoryAccountResolution Resolve(IReadOnlyDictionary<Guid, Guid> groupAccounts, IEnumerable<Guid> groupChain, Guid? companyDefault, IReadOnlyDictionary<Guid, PostingAccountFacts> chart, string? baseCurrency)
    {
        var id = InventoryAccountResolver.Resolve(groupAccounts, groupChain, companyDefault);
        if (id is null) return new(null, PurchaseAccountRefusal.InventoryAccountNotConfigured);
        var f = chart.TryGetValue(id.Value, out var x) && x.Id == id.Value ? x : null; // an entry whose own Id differs from the resolved id is treated as missing
        var code = InventoryAccountingService.CheckPostingAccount(f is null ? null : new InventoryAccountingService.AccountRow(f.Id, f.Type, f.IsGroup, f.IsActive, f.Policy, f.Currency), true, baseCurrency);
        return code is null ? new(new ResolvedPurchaseInventoryAccount(id.Value), null) : new(null, code);
    }
}
