using System.Text.RegularExpressions;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.FlowMode;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S4c (D-331): the pure parts of the AG-5 evidence provider (no database): a vacuous commercial track is refused before any statement runs, and the provider holds no write statement.</summary>
public class FlowModeEvidenceUnitTests
{
    private static string BackendFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", "backend", .. parts]));
    }

    private static ReconciliationFlowModeEvidence Provider(ICommercialDocumentTypeRegistry types) => new(new CommercialPhysicalEffectRegistry([]), types);

    [Fact]
    public async Task A_registry_without_an_executing_sales_type_is_refused_as_vacuous_before_any_statement_runs()
    {
        // production today: only purchase_order (role 0); a purchase type with an executing role is not a sales type either; no work object is needed because nothing is read
        var production = new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)]);
        Assert.Equal(ReconciliationFlowModeEvidence.VacuousCommercialTrack, await Provider(production).RefusalAsync(null!, "sales_outbound", default));
        var purchaseOnly = new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.GoodsReceipt], null, null, [(PurchaseDocumentTypes.GoodsReceipt, PhysicalRole.ExecutesAlways)]);
        Assert.Equal(ReconciliationFlowModeEvidence.VacuousCommercialTrack, await Provider(purchaseOnly).RefusalAsync(null!, "sales_outbound", default));
        Assert.Equal(ReconciliationFlowModeEvidence.VacuousCommercialTrack, await Provider(new CommercialDocumentTypeRegistry([])).RefusalAsync(null!, "sales_outbound", default));
    }

    [Fact]
    public void A_registry_with_an_executing_sales_type_is_not_vacuous_and_the_vacuity_text_is_never_a_client_code()
    {
        Assert.True(Hasm.Infrastructure.CommercialAccounting.CommercialAccountingPending.HasExecutingTypes(new CommercialDocumentTypeRegistry(["del"], null, null, [("del", PhysicalRole.ExecutesAlways)])));
        Assert.True(Hasm.Infrastructure.CommercialAccounting.CommercialAccountingPending.HasExecutingTypes(new CommercialDocumentTypeRegistry(["inv"], null, null, [("inv", PhysicalRole.ExecutesInDirectMode)])));
        Assert.False(Hasm.Infrastructure.CommercialAccounting.CommercialAccountingPending.HasExecutingTypes(new CommercialDocumentTypeRegistry(["ret"], null, null, [("ret", PhysicalRole.Return)])));
        // the refusal texts are internal: the service answers only the one existing client code
        Assert.Equal("both_modes_requires_reconciliation_evidence", FlowModePolicyService.BothModesRefusal);
    }

    [Fact]
    public void The_provider_reads_only_through_the_shared_section_definition_and_holds_no_write_statement_or_transaction_control()
    {
        var source = BackendFile("Hasm.Infrastructure", "FlowMode", "ReconciliationFlowModeEvidence.cs");
        Assert.Contains("CommercialReconciliationService.SectionsAsync", source);
        Assert.Contains("TypesWithoutEffectiveLineAsync", source);   // D-331 L1 (S4d-4): the mapping requirement is read through the (read only) pending definition, never by SQL in the provider
        Assert.DoesNotMatch(new Regex(@"\b(INSERT|UPDATE|DELETE|TRUNCATE|ALTER|DROP|CREATE)\b|CommitAsync|RollbackAsync|NpgsqlCommand", RegexOptions.IgnoreCase), source);
    }
}
