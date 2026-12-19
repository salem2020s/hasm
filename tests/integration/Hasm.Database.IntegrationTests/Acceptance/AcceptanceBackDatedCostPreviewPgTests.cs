using System.Collections.Immutable;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / SRS 21.5 (as far as the engine allows; gap G-6, the posted compensation, is NOT attempted). LOCAL EVIDENCE. A back-dated receipt is only PREVIEWED: the preview shows different downstream costs than the stored ones, and
/// the ORIGINAL cost rows (positions, operations, entries, layers, consumptions) stay byte-identical (row-content hash, not only row counts as in <see cref="CostFlowPreviewTests"/>), no journal entry or audit event is written, and the
/// ledger of the costing stays consistent. Preview and stored values are never mixed: the stored issue amount is unchanged after the preview.
/// </summary>
public class AcceptanceBackDatedCostPreviewPgTests : CostingTestBase
{
    private CostFlowSnapshotService Reader() => new(Resolver, Rbac, null);

    private async Task<string> ContentHash()
    {
        var parts = new List<string>();
        foreach (var t in new[] { CompanySchema.CostPosition.Table, CompanySchema.CostOperation.Table, CompanySchema.CostEntry.Table, CompanySchema.CostLayer.Table, CompanySchema.CostConsumption.Table, CompanySchema.BusinessAudit.Table, CompanySchema.JournalEntry.Table, CompanySchema.JournalLine.Table })
            parts.Add(await Sql<string>($"SELECT COALESCE(md5(string_agg(x::text, ',' ORDER BY x::text)), 'empty') FROM {t} x"));
        return string.Join("|", parts);
    }

    [PostgresTheory]
    [InlineData(CostMethod.Fifo)]
    [InlineData(CostMethod.MovingAverage)]
    public async Task A_back_dated_receipt_preview_changes_the_proposed_downstream_cost_and_leaves_every_original_row_byte_identical(CostMethod method)
    {
        await PrepareCosting(); var item = method == CostMethod.Fifo ? Fifo : Avg;
        await Receive(item, 10, 100); await Move(item, 6, date: D2); var issue = await IssueOf(item, 4, W2, D3);
        var storedIssue = await Sql<decimal>($"SELECT COALESCE(sum({CompanySchema.CostEntry.Amount}), 0) FROM {CompanySchema.CostEntry.Table} WHERE {CompanySchema.CostEntry.OperationId} = '{issue.OperationId}'");
        var before = await ContentHash();
        var proposal = new ProposedFlowOperation(Guid.NewGuid(), D1.AddDays(-1), CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10, 300)]);
        var result = await Reader().PreviewAsync(Admin.Id, Company.Id, item.Id, proposal);
        Assert.True(result.IsOk, result.Code);
        var change = Assert.Single(result.Value!.Changes, c => c.OperationId == issue.OperationId);
        Assert.Equal(method == CostMethod.Fifo ? 120m : 80m, change.ProposedAmount);          // the preview shows the recalculated cost ...
        Assert.NotEqual(Math.Abs(storedIssue), change.ProposedAmount);                          // ... which differs from the stored original
        Assert.Equal(before, await ContentHash());                                              // originals untouched, nothing written anywhere
        Assert.Equal(storedIssue, await Sql<decimal>($"SELECT COALESCE(sum({CompanySchema.CostEntry.Amount}), 0) FROM {CompanySchema.CostEntry.Table} WHERE {CompanySchema.CostEntry.OperationId} = '{issue.OperationId}'"));
        await AssertConsistent();
        // a second identical preview is deterministic and equally harmless
        var again = await Reader().PreviewAsync(Admin.Id, Company.Id, item.Id, proposal);
        Assert.Equal(result.Value.ComparisonFingerprint, again.Value!.ComparisonFingerprint);
        Assert.Equal(before, await ContentHash());
    }
}
