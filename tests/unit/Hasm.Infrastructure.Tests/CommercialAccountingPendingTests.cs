using System.Text.RegularExpressions;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S4b (D-327): the pure parts of the derived pending state (no database): the event key, the reason codes, the types the derivation considers, the dormant production case, the probe registration and the read-only source.</summary>
public class CommercialAccountingPendingUnitTests
{
    private static string BackendFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", "backend", .. parts]));
    }

    [Fact]
    public void The_event_key_and_the_reason_codes_are_stable()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Assert.Equal("commdoc:11111111-2222-3333-4444-555555555555:accounting:revenue", CommercialAccountingEventKey.Of(id, CommercialAccountingEventKey.Revenue));
        Assert.Throws<ArgumentException>(() => CommercialAccountingEventKey.Of(Guid.Empty, "revenue"));
        Assert.True(CommercialAccountingEventKey.Of(id, "revenue").Length <= 100);   // the journal source key limit
        Assert.Equal(["accounting_configuration_missing", "accounting_trigger_unresolved", "accounting_period_closed", "accounting_period_missing", "accounting_effect_missing", "accounting_effect_pending", "accounting_effect_failed", "accounting_cogs_inconsistent", "accounting_unbilled_inconsistent", "accounting_record_journal_conflict", "accounting_journal_without_record"], CommercialAccountingPendingReasons.All);
        Assert.Equal(CommercialReconciliationRefusals.UnbilledInconsistent, CommercialAccountingPendingReasons.UnbilledInconsistent);   // S4d-6d: the finding and the approval refusal share ONE code (the finding is not an approval refusal: its own text under ca.finding is a later screen slice)
        Assert.Equal(RevenueJournalProtectionCodes.RecordJournalConflict, CommercialAccountingPendingReasons.RecordJournalConflict);
        Assert.Equal(CommercialAccountingPendingReasons.All.Count, CommercialAccountingPendingReasons.All.Distinct().Count());
    }

    [Fact]
    public void Only_executing_non_purchase_types_are_considered_by_their_declared_role()
    {
        var types = new CommercialDocumentTypeRegistry(["inv", "del", "ord", "ret", PurchaseDocumentTypes.GoodsReceipt, "twice"], null, null,
            [("inv", PhysicalRole.ExecutesInDirectMode), ("del", PhysicalRole.ExecutesAlways), ("ord", PhysicalRole.None), ("ret", PhysicalRole.Return), (PurchaseDocumentTypes.GoodsReceipt, PhysicalRole.ExecutesAlways),
             ("twice", PhysicalRole.ExecutesAlways), ("twice", PhysicalRole.ExecutesInDirectMode), ("unregistered", PhysicalRole.ExecutesAlways)]);
        var (role1, role2) = CommercialAccountingPending.TypesOf(types);
        Assert.Equal(["inv"], role1);   // a type declared with two roles is an inconsistent composition (RoleOf answers none) and is never considered
        Assert.Equal(["del"], role2);   // order (role 0), return (role 3), the purchase goods receipt and an unregistered type are not
    }

    [Fact]
    public void The_paired_type_is_the_unique_invoices_pair_with_the_matching_executing_role_and_the_reconciliation_key_is_stable()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Assert.Equal("commdoc:11111111-2222-3333-4444-555555555555:accounting:reconciliation", CommercialAccountingEventKey.Of(id, CommercialAccountingEventKey.Reconciliation));
        PhysicalRole[] roles = [PhysicalRole.ExecutesInDirectMode, PhysicalRole.ExecutesAlways, PhysicalRole.None];
        CommercialDocumentTypeRegistry Reg(params (string, string, CommercialLinkKind)[] pairs) => new(["inv", "inv2", "del", "ord"], pairs, null, [("inv", roles[0]), ("inv2", roles[0]), ("del", roles[1]), ("ord", roles[2])]);
        var one = Reg(("del", "inv", CommercialLinkKind.Invoices), ("ord", "inv", CommercialLinkKind.Invoices), ("del", "ord", CommercialLinkKind.Invoices), ("del", "inv", CommercialLinkKind.Fulfils));
        Assert.Equal("del", CommercialAccountingPending.PairedTypeOf(one, "inv", CarrierDocumentRole.Invoice));   // the order (role 0) is never the pair
        Assert.Equal("inv", CommercialAccountingPending.PairedTypeOf(one, "del", CarrierDocumentRole.Delivery));
        var two = Reg(("del", "inv", CommercialLinkKind.Invoices), ("del", "inv2", CommercialLinkKind.Invoices));
        Assert.Null(CommercialAccountingPending.PairedTypeOf(two, "del", CarrierDocumentRole.Delivery));   // several candidates: nothing is guessed
        Assert.Null(CommercialAccountingPending.PairedTypeOf(Reg(), "inv", CarrierDocumentRole.Invoice));   // none
        var (docs, pairs) = CommercialAccountingPending.PairsOf(one);
        Assert.Equal(["inv", "inv2", "del"], docs);
        Assert.Equal(["del", null, "inv"], pairs);
    }

    [Fact]
    public async Task Production_registers_no_executing_sales_type_so_the_probe_never_blocks_and_never_touches_the_database()
    {
        var production = new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)]);
        var (role1, role2) = CommercialAccountingPending.TypesOf(production);
        Assert.Empty(role1); Assert.Empty(role2);
        var probe = new CommercialAccountingPendingCloseProbe(production);
        Assert.True(probe.Implemented);
        Assert.False(((IPeriodCloseProbe)probe).ModuleAbsent);
        Assert.Equal("commercial_accounting_pending", probe.Domain);
        Assert.False(await probe.HasBlockersAsync(Guid.NewGuid(), new FiscalPeriodView(Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), FiscalPeriodState.Open, null, 1), null!, null!, default));
    }

    [Fact]
    public void The_domain_is_a_required_close_check_so_an_unregistered_probe_is_reported_as_unimplemented_and_the_application_registers_it()
    {
        Assert.Contains(CommercialAccountingPendingCloseProbe.DomainName, PeriodCloseGuard.RequiredDomains);
        Assert.Contains(CommercialAccountingPendingCloseProbe.DomainName, new PeriodCloseGuard().UnimplementedDomains);
        var registry = new CommercialDocumentTypeRegistry([]);
        Assert.DoesNotContain(CommercialAccountingPendingCloseProbe.DomainName, new PeriodCloseGuard([new CommercialAccountingPendingCloseProbe(registry)]).UnimplementedDomains);
        Assert.Contains("CommercialAccountingPendingCloseProbe", BackendFile("Hasm.Api", "Company", "FiscalEndpoints.cs"));
    }

    [Fact]
    public void The_derivation_and_the_section_contain_no_write_statement_one_query_serves_both_and_the_section_is_implemented()
    {
        var write = new Regex(@"\b(INSERT|UPDATE|DELETE|MERGE|TRUNCATE)\b", RegexOptions.IgnoreCase);
        var source = BackendFile("Hasm.Infrastructure", "CommercialAccounting", "CommercialAccountingPending.cs");
        Assert.DoesNotMatch(write, Regex.Replace(source, @"///[^\n]*", ""));   // doc comments may use the words; the code may not
        var service = BackendFile("Hasm.Infrastructure", "Commercial", "CommercialReconciliationService.cs");
        Assert.Contains("CommercialAccountingPending.ReportAsync", service);
        Assert.Contains("CommercialAccountingPending.HasPendingAsync", source);   // the probe
        Assert.Equal(1, Regex.Matches(source, @"internal static readonly string Derived").Count);   // ONE SQL definition
        Assert.Equal(2, Regex.Matches(source, @"\{Derived\}").Count);   // used by the report (one grouped pass) and by the probe, defined once
        Assert.DoesNotContain("commercial_accounting_track_not_built", Regex.Replace(service, @"UnavailableReason = ""[^""]*""", ""));
    }
}
