using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Owner decisions of 2026-12-11 (D-571): S6 option A (payable = the supplier role's configured, validated liability control account, no company-default fallback) and S7-1 option B (inventory account = the stock engine's own mapping and posting check). Pure; no database.</summary>
public class PurchasePostingAccountsTests
{
    private static readonly Guid Acc = Guid.NewGuid();
    private static PartyRoleView Role(Guid? control, PartyRoleKind kind = PartyRoleKind.Supplier, bool active = true) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "S1", "Supplier", kind, active, PartyPaymentMode.Credit, 30, null, control, null, null, 1);
    private static PostingAccountFacts Liab(int type = (int)AccountType.Liability, bool group = false, bool active = true, int policy = (int)AccountCurrencyPolicy.Base, string? cur = null, Guid? id = null) => new(id ?? Acc, type, group, active, policy, cur);

    [Fact]
    public void Valid_role_account_is_accepted_and_is_the_only_source()
    {
        var r = SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(), "USD");
        Assert.True(r.Accepted); Assert.Equal(Acc, r.Account!.AccountId);
        Assert.True(SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(policy: (int)AccountCurrencyPolicy.Specific, cur: "USD"), "USD").Accepted);
        Assert.True(SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(policy: (int)AccountCurrencyPolicy.Any), "USD").Accepted);
    }

    [Fact]
    public void Missing_role_is_refused() =>
        Assert.Equal(PurchaseAccountRefusal.SupplierRoleMissing, SupplierLiabilityAccountResolver.Resolve(null, Liab(), "USD").RefusalCode);

    [Fact]
    public void Customer_role_is_not_a_supplier_role() =>
        Assert.Equal(PurchaseAccountRefusal.SupplierRoleMissing, SupplierLiabilityAccountResolver.Resolve(Role(Acc, PartyRoleKind.Customer), Liab(), "USD").RefusalCode);

    [Fact]
    public void Inactive_role_is_refused() =>
        Assert.Equal(PurchaseAccountRefusal.SupplierRoleInactive, SupplierLiabilityAccountResolver.Resolve(Role(Acc, active: false), Liab(), "USD").RefusalCode);

    [Fact]
    public void Missing_mapping_is_refused_even_when_a_liability_account_exists_elsewhere()
    {
        // no company default exists: the only account on offer is not the role's, so it is never used
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountMissing, SupplierLiabilityAccountResolver.Resolve(Role(null), Liab(), "USD").RefusalCode);
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountMissing, SupplierLiabilityAccountResolver.Resolve(Role(Guid.Empty), Liab(), "USD").RefusalCode);
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountNotFound, SupplierLiabilityAccountResolver.Resolve(Role(Acc), null, "USD").RefusalCode);
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountNotFound, SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(id: Guid.NewGuid()), "USD").RefusalCode);
    }

    [Theory]
    [InlineData((int)AccountType.Asset)]
    [InlineData((int)AccountType.Equity)]
    [InlineData((int)AccountType.Revenue)]
    [InlineData((int)AccountType.Expense)]
    public void Non_liability_account_is_refused(int type) =>
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountMustBeLiability, SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(type), "USD").RefusalCode);

    [Fact]
    public void Group_inactive_and_foreign_currency_accounts_are_refused()
    {
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountNotPostable, SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(group: true), "USD").RefusalCode);
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountInactive, SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(active: false), "USD").RefusalCode);
        Assert.Equal(PurchaseAccountRefusal.SupplierControlAccountCurrencyNotBase, SupplierLiabilityAccountResolver.Resolve(Role(Acc), Liab(policy: (int)AccountCurrencyPolicy.Specific, cur: "EUR"), "USD").RefusalCode);
    }

    [Fact]
    public void Planners_take_only_the_validated_type_and_refuse_when_absent()
    {
        Assert.Equal(DirectInvoiceRefusal.SupplierControlAccountMissing, DirectSupplierInvoicePlanner.Plan(new(Guid.NewGuid(), "USD", null, 2, 0m, 0m, [new(Guid.NewGuid(), 1m, 10m, 0m, null, new ResolvedPurchaseInventoryAccount(Guid.NewGuid()))]), new Dictionary<Guid, Hasm.Infrastructure.Purchasing.TaxDeclaration>(), null, "USD").RefusalCode);
    }

    // ---- S7-1 option B: the engine's own rule (item group, then parents, then the version default) and its posting-time check ----
    private static readonly Guid G1 = Guid.NewGuid(), G2 = Guid.NewGuid(), Def = Guid.NewGuid(), Inv1 = Guid.NewGuid();
    private static PostingAccountFacts Asset(Guid id, bool group = false, bool active = true, int policy = (int)AccountCurrencyPolicy.Base, string? cur = null, int type = (int)AccountType.Asset) => new(id, type, group, active, policy, cur);

    [Fact]
    public void Inventory_account_follows_the_engine_resolution_order()
    {
        var chart = new Dictionary<Guid, PostingAccountFacts> { [Inv1] = Asset(Inv1), [Def] = Asset(Def) };
        var map = new Dictionary<Guid, Guid> { [G2] = Inv1 };
        Assert.Equal(Inv1, PurchaseInventoryAccountResolver.Resolve(map, [G1, G2], Def, chart, "USD").Account!.AccountId);   // nearest mapped ancestor wins
        Assert.Equal(Def, PurchaseInventoryAccountResolver.Resolve(new Dictionary<Guid, Guid>(), [G1, G2], Def, chart, "USD").Account!.AccountId);   // then the company default of the engine version
        Assert.Equal(PurchaseAccountRefusal.InventoryAccountNotConfigured, PurchaseInventoryAccountResolver.Resolve(new Dictionary<Guid, Guid>(), [G1], null, chart, "USD").RefusalCode);
    }

    [Fact]
    public void Inventory_account_is_rechecked_with_the_engines_own_codes()
    {
        var map = new Dictionary<Guid, Guid> { [G1] = Inv1 };
        string? Code(PostingAccountFacts? f) => PurchaseInventoryAccountResolver.Resolve(map, [G1], null, f is null ? new Dictionary<Guid, PostingAccountFacts>() : new() { [Inv1] = f }, "USD").RefusalCode;
        Assert.Equal("inventory_account_not_found", Code(null));
        Assert.Equal("inventory_account_not_postable", Code(Asset(Inv1, group: true)));
        Assert.Equal("inventory_account_inactive", Code(Asset(Inv1, active: false)));
        Assert.Equal("inventory_account_must_be_asset", Code(Asset(Inv1, type: (int)AccountType.Expense)));
        Assert.Equal("inventory_account_currency_not_base", Code(Asset(Inv1, policy: (int)AccountCurrencyPolicy.Specific, cur: "EUR")));
        Assert.Null(Code(Asset(Inv1)));
    }

    [Fact]
    public void The_validated_account_carries_the_party_and_the_role_of_the_supplier_it_was_validated_for()
    {
        var role = Role(Acc);
        var r = SupplierLiabilityAccountResolver.Resolve(role, Liab(), "USD");
        Assert.Equal(role.PartyId, r.Account!.PartyId); Assert.Equal(role.Id, r.Account.RoleId);
    }

    [Fact]
    public void A_chart_entry_whose_id_differs_from_the_resolved_inventory_account_is_treated_as_missing()
    {
        var acc = Guid.NewGuid();
        var chart = new Dictionary<Guid, PostingAccountFacts> { [acc] = new(Guid.NewGuid(), (int)AccountType.Asset, false, true, (int)AccountCurrencyPolicy.Base, null) };
        var r = PurchaseInventoryAccountResolver.Resolve(new Dictionary<Guid, Guid>(), [], acc, chart, "USD");
        Assert.False(r.Accepted);
        Assert.NotNull(r.RefusalCode);
    }
}
