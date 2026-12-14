using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.TrackingReports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>LW-M14 M-G: the report documents carry the balance rows exactly (state, days, expiry as the rows hold them) and the definitions use only existing codes. No database.</summary>
public class TrackingReportUnitTests
{
    private static TrackingBalanceRow Row(string lot, string state, int? days, DateOnly? exp, decimal qty = 3m) =>
        new("lot", Guid.NewGuid(), "ITEM", Guid.NewGuid(), "W1", lot, null, qty, null, exp, exp, false, state, days);

    private static async Task<List<ReportRow>> Rows(ReportDocument d)
    {
        var list = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) list.Add(r);
        return list;
    }

    [Fact]
    public async Task The_balance_and_register_documents_map_each_row_one_to_one_in_the_given_order_with_the_existing_state_words()
    {
        var rows = new[] { Row("B", TrackingExpiryStates.Expired, -2, new DateOnly(2026, 11, 7)), Row("A", TrackingExpiryStates.ExpiringSoon, 5, new DateOnly(2026, 11, 14), 1.250m), Row("Z", TrackingExpiryStates.Valid, null, null) };
        var data = new TrackingBalanceReportData(rows, 3, 30, new DateOnly(2026, 11, 9));
        foreach (var register in new[] { false, true })
        {
            var doc = TrackingReportDocuments.Balances(new TrackingBalanceReport(data, false), register);
            Assert.Equal(register ? TrackingReportDocuments.RegisterId : TrackingReportDocuments.BalancesId, doc.ReportId);
            Assert.Equal(3, doc.RowCount);
            var mapped = await Rows(doc);
            Assert.Equal(["B", "A", "Z"], mapped.Select(r => (string?)r.Cells[3]));
            Assert.Equal([-2L, 5L, null], mapped.Select(r => (long?)r.Cells[11]));
            Assert.Equal(1.250m, mapped[1].Cells[5]);   // exact quantity, never rounded
            Assert.Empty(doc.Notices ?? []);
        }
    }

    [Fact]
    public void A_partial_scope_adds_a_notice_and_the_definitions_use_existing_permission_codes_outside_the_shared_list()
    {
        var data = new TrackingBalanceReportData([], 0, 30, new DateOnly(2026, 11, 9));
        var doc = TrackingReportDocuments.Balances(new TrackingBalanceReport(data, true), false);
        Assert.Contains(doc.Notices!, n => n.Code == "partial_scope");
        foreach (var d in TrackingReportDefinitions.All)
        {
            Assert.Equal(PermissionCatalog.Codes.StockTrackingView, d.ViewPermission);
            Assert.Equal(PermissionCatalog.Codes.StockBalanceExport, d.ExportPermission);
            Assert.DoesNotContain(ReportDefinitions.All, x => x.Id == d.Id);
        }
        Assert.Equal(3, TrackingReportDefinitions.All.Select(d => d.Id).Distinct().Count());
    }
}
