using Hasm.Infrastructure.Access;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// System 0050 (D-677 L-1; operational preset matrix 2026-12-18 at 06ff735b, reviewed P18-T2/P18-T3): historical tests pinned "no preset role holds code X" for codes the matrix
/// now places in an operational preset. Those tests keep their guarantee for every EARLIER preset (<see cref="Before0050"/>) and additionally pin, per code, the EXACT set of holders the
/// matrix names (<see cref="AssertHeldOnlyAsTheMatrixSays"/>), so a code can neither drift into an earlier preset (for example Company Administrator) nor into another operational preset.
/// </summary>
internal static class PresetHolders
{
    public static bool IsOperational(Guid id)
    {
        var s = id.ToString();
        return s.StartsWith("5c1b0f6e-0000-4a00-8000-0000000000", StringComparison.Ordinal) && Convert.ToInt32(s[^2..], 16) is >= 0x0f and <= 0x2f;
    }

    public static IEnumerable<KeyValuePair<Guid, (string Key, IReadOnlySet<string> Permissions)>> Before0050 => PresetRoles.Definitions.Where(d => !IsOperational(d.Key));

    public static IReadOnlyCollection<Guid> OperationalIds => PresetRoles.Definitions.Keys.Where(IsOperational).ToList();

    private static readonly Dictionary<string, string[]> Matrix = new(StringComparer.Ordinal)
    {
        ["company.allocations.allocate"] = ["receivables-clerk"],
        ["company.allocations.unallocate.approve"] = ["allocation-approver"],
        ["company.allocations.unallocate.request"] = ["receivables-clerk"],
        ["company.allocations.view"] = ["allocation-approver", "receivables-clerk"],
        ["company.attachmentquota.configure"] = ["attachment-quota-administrator"],
        ["company.cashtransfers.cancel"] = ["cashier"],
        ["company.cashtransfers.create"] = ["cashier"],
        ["company.cashtransfers.submit"] = ["cashier"],
        ["company.cashtransfers.update"] = ["cashier"],
        ["company.cashvouchers.cancel"] = ["cashier"],
        ["company.cashvouchers.create"] = ["cashier"],
        ["company.cashvouchers.submit"] = ["cashier"],
        ["company.cashvouchers.update"] = ["cashier"],
        ["company.cheques.register"] = ["cheque-clerk"],
        ["company.cheques.view"] = ["cheque-clerk"],
        ["company.commercialaccounting.approve"] = ["commercial-accounting-approver"],
        ["company.commercialaccounting.configure"] = ["commercial-accounting-configurer"],
        ["company.commercialaccounting.view"] = ["commercial-accounting-approver", "commercial-accounting-configurer"],
        ["company.commercialdocs.flow"] = ["sales-clerk"],
        ["company.compensationplans.approve"] = ["compensation-approver"],
        ["company.compensationplans.create"] = ["compensation-planner"],
        ["company.compensationplans.execute"] = ["compensation-planner"],
        ["company.documentreports.export"] = ["receivables-clerk"],
        ["company.exchangerates.closing.approve"] = ["fx-approver"],
        ["company.flowmode.approve"] = ["flow-mode-approver"],
        ["company.flowmode.configure"] = ["flow-mode-configurer"],
        ["company.flowmode.view"] = ["flow-mode-approver", "flow-mode-configurer"],
        ["company.fxrevaluation.approve"] = ["fx-approver"],
        ["company.fxrevaluation.request"] = ["fx-accountant"],
        ["company.migration.accept"] = ["migration-approver"],
        ["company.migration.apply"] = ["migration-operator"],
        ["company.migration.approve"] = ["migration-approver"],
        ["company.migration.prepare"] = ["migration-operator"],
        ["company.migration.profile.approve"] = ["migration-approver"],
        ["company.migration.profile.request"] = ["migration-operator"],
        ["company.numbering.export"] = ["numbering-exporter"],
        ["company.printtemplates.design"] = ["print-designer"],
        ["company.printtemplates.print"] = ["print-operator"],
        ["company.printtemplates.publish"] = ["print-publisher"],
        ["company.printtemplates.retire"] = ["print-publisher"],
        ["company.purchasemappings.approve"] = ["purchase-mapping-approver"],
        ["company.purchasemappings.configure"] = ["purchase-mapping-configurer"],
        ["company.purchasemappings.view"] = ["purchase-mapping-approver", "purchase-mapping-configurer"],
        ["company.purchasing.pricing.update"] = ["purchase-pricing-manager"],
        ["company.purchasing.update"] = ["purchasing-clerk"],
        ["company.purchasing.view"] = ["purchasing-clerk"],
        ["company.receivables.view"] = ["receivables-clerk"],
        ["company.reconciliation.acknowledge"] = ["reconciliation-reviewer"],
        ["company.reconciliation.export"] = ["reconciliation-preparer"],
        ["company.reconciliation.import"] = ["reconciliation-preparer"],
        ["company.reconciliation.match"] = ["reconciliation-preparer"],
        ["company.reconciliation.review"] = ["reconciliation-reviewer"],
        ["company.reconciliation.view"] = ["reconciliation-preparer", "reconciliation-reviewer"],
        ["company.recurring.create"] = ["recurring-operator"],
        ["company.recurring.retry"] = ["recurring-operator"],
        ["company.recurring.skip"] = ["recurring-operator"],
        ["company.recurring.update"] = ["recurring-operator"],
        ["company.recurring.view"] = ["recurring-operator"],
        ["company.reportdesigner.design"] = ["report-designer"],
        ["company.reportdesigner.run"] = ["report-designer"],
        ["company.reportdesigner.share"] = ["report-designer"],
        ["company.reservations.create"] = ["storekeeper"],
        ["company.reservations.release"] = ["storekeeper"],
        ["company.reservations.view"] = ["storekeeper"],
        ["company.sales.update"] = ["sales-clerk"],
        ["company.sales.view"] = ["sales-clerk"],
        ["company.stockbalance.export"] = ["stock-balance-exporter"],
        ["company.stockreassignment.approve"] = ["stock-reassignment-approver"],
        ["company.stockreassignment.create"] = ["inventory-controller"],
        ["company.stockreassignment.submit"] = ["inventory-controller"],
        ["company.stockreassignment.view"] = ["inventory-controller", "stock-reassignment-approver"],
        ["company.stocktracking.configure"] = ["inventory-controller"],
        ["company.stocktracking.export"] = ["inventory-controller"],
        ["company.stocktracking.view"] = ["inventory-controller"],
    };

    /// <summary>Every code held ONLY by operational presets, with its holders, taken from PresetRoles at system 0050 (matrix 2026-12-18 at 06ff735b; P18-T3: 0 mismatches).
    /// The code is held by exactly the operational presets the matrix names, or by no preset at all when the matrix names none.</summary>
    public static void AssertHeldOnlyAsTheMatrixSays(string code)
    {
        var expected = Matrix.TryGetValue(code, out var keys) ? keys : [];
        var actual = PresetRoles.Definitions.Where(d => d.Value.Permissions.Contains(code)).ToList();
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Select(d => d.Value.Key).Order(StringComparer.Ordinal));
        Assert.All(actual, d => Assert.True(IsOperational(d.Key), $"{code} is held by the earlier preset {d.Value.Key}"));
    }
}
