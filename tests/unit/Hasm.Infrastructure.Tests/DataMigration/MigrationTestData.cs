using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

/// <summary>Synthetic, passing opening data set shared by the DATA-09..15 tests (cutover 2027-01-01, base SYP; one customer, one supplier, one item). Nothing here touches a database.</summary>
internal static class MigrationTestData
{
    public static readonly ImportOptions Limits = new();
    public static readonly DateOnly Cutover = new(2027, 1, 1);
    public const string Zone = "Asia/Damascus";

    public static MigrationContext Ctx() => new("SYP", new Dictionary<string, int> { ["SYP"] = 2, ["USD"] = 2 }, Cutover, MultiCurrencyEntitled: true);

    public static MigrationReferenceData Refs() => new(["1100", "1200", "1250", "1300", "1400", "2100", "2200", "2300", "3100"], ["C1", "C2", "S1", "S2"], ["B1"], ["W1"], ["PCS"],
        new Dictionary<string, string?> { ["IT1"] = "1300" });

    public static ControlConfigurationSnapshot Config() => new(
        [new PartyRoleConfig("C1", ControlPartyRole.Customer, true, "1200"), new PartyRoleConfig("S1", ControlPartyRole.Supplier, true, "2100")],
        [new CommercialMappingVersionConfig(1, true, [new MappingLineConfig("sales_invoice", true, "1200", null)])],
        [new InventoryAccountingVersionConfig(1, true, "1300", [], null, null, null, null, null, null)], null);

    public const string TbOk = "source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\nT1,1200,,SYP,debit,1000.50,1000.50\nT2,1300,,SYP,debit,400,400\nT3,2100,,SYP,credit,300,300\nT4,3100,,SYP,credit,1100.50,1100.50\n";
    private const string OiHdr = "source_ref,party_code,control_account_code,document_date,currency,amount_fc,amount_base\n";
    public const string ArOk = OiHdr + "A1,C1,1200,2026-12-01,SYP,1000.50,1000.50\n";
    public const string ApOk = OiHdr + "P1,S1,2100,2026-12-01,SYP,300,300\n";
    public const string StOk = "source_ref,item_code,warehouse_code,unit_code,inventory_account_code,layer_date,quantity,value_base\nL1,IT1,W1,PCS,1300,2026-11-01,4,400\n";

    public static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);
    public static MigrationFileResult<TrialBalanceLine> Tb(string s = TbOk) => CanonicalMigrationReader.ReadTrialBalance("tb.csv", B(s), Limits);
    public static MigrationFileResult<OpenItemLine> Ar(string s = ArOk) => CanonicalMigrationReader.ReadReceivables("ar.csv", B(s), Limits);
    public static MigrationFileResult<OpenItemLine> Ap(string s = ApOk) => CanonicalMigrationReader.ReadPayables("ap.csv", B(s), Limits);
    public static MigrationFileResult<StockLayerLine> St(string s = StOk) => CanonicalMigrationReader.ReadStock("st.csv", B(s), Limits);

    public static ControlAnalysisResult Analyze(MigrationFileResult<TrialBalanceLine>? tb, MigrationFileResult<OpenItemLine>? ar, MigrationFileResult<OpenItemLine>? ap, MigrationFileResult<StockLayerLine>? st,
        ControlConfigurationSnapshot? cfg = null, MigrationReferenceData? refs = null) => ControlAnalysisService.Analyze(Ctx(), Zone, cfg ?? Config(), refs ?? Refs(), tb, ar, ap, st);

    public static ControlAnalysisResult Passing() => Analyze(Tb(), Ar(), Ap(), St());
}
