using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

public class ReportDesignPackageTests
{
    private static ReportDesignBody Body(string nameEn = "Trial") => new(1, "trial_balance", "ميزان", nameEn, new Dictionary<string, string> { ["from"] = "2026-01-01" }, [new("a", "أ", "A"), new("b")], [new("f", "ف", "F", "a+1")]);
    private static string Pkg() => ReportDesignPackage.Export(Body()).Text!;

    [Fact] public void Round_trip_equal() { var r = ReportDesignPackage.Import(Pkg()); Assert.Null(r.Code); Assert.Equal(ReportDesignCodec.Canonical(Body()), ReportDesignCodec.Canonical(r.Body!)); }
    [Fact] public void Export_is_deterministic() { Assert.Equal(Pkg(), Pkg()); }
    [Fact] public void Arabic_survives() { Assert.Equal("ميزان", ReportDesignPackage.Import(Pkg()).Body!.NameAr); }
    [Fact] public void One_byte_tamper_in_body_refused() { var p = Pkg().Replace("\"nameEn\":\"Trial\"", "\"nameEn\":\"Trial2\""); Assert.Equal("package_hash_mismatch", ReportDesignPackage.Import(p).Code); }
    [Fact] public void One_byte_tamper_in_hash_refused() { var p = Pkg(); var i = p.IndexOf("bodySha256", StringComparison.Ordinal) + 14; var c = p[i] == 'a' ? 'b' : 'a'; Assert.Equal("package_hash_mismatch", ReportDesignPackage.Import(p[..i] + c + p[(i + 1)..]).Code); }
    [Fact] public void Package_schema_version_2_refused() { Assert.Equal("package_schema_version_unsupported", ReportDesignPackage.Import(Pkg().Replace("\"packageSchemaVersion\":1", "\"packageSchemaVersion\":2")).Code); }
    [Fact] public void Body_schema_version_2_refused() { var b = Body() with { SchemaVersion = 2 }; var c = ReportDesignCodec.Canonical(b); var p = "{\"body\":" + c + ",\"bodySha256\":\"" + ReportDesignCodec.Sha256(c) + "\",\"packageSchemaVersion\":1}"; Assert.Equal("package_schema_version_unsupported", ReportDesignPackage.Import(p).Code); }
    [Fact] public void Oversize_import_refused() { Assert.Equal("package_too_large", ReportDesignPackage.Import(new string('x', ReportDesignPackage.MaxPackageBytes + 1)).Code); }
    [Fact] public void Oversize_export_refused() { Assert.Equal("package_too_large", ReportDesignPackage.Export(Body(new string('x', ReportDesignCodec.MaxBytes))).Code); }
    [Fact] public void Unknown_package_property_refused() { Assert.Equal("package_unknown_property", ReportDesignPackage.Import(Pkg().TrimEnd('}') + ",\"companyId\":\"x\"}").Code); }
    [Fact] public void Duplicate_package_property_refused() { Assert.Equal("package_invalid_json", ReportDesignPackage.Import(Pkg().TrimEnd('}') + ",\"packageSchemaVersion\":1}").Code); }
    [Fact] public void Unknown_body_property_refused() { var c = ReportDesignCodec.Canonical(Body()).TrimEnd('}') + ",\"evil\":1}"; var p = "{\"body\":" + c + ",\"bodySha256\":\"" + ReportDesignCodec.Sha256(c) + "\",\"packageSchemaVersion\":1}"; Assert.Equal("package_body_invalid", ReportDesignPackage.Import(p).Code); }
    [Fact] public void Duplicate_body_property_refused() { var c = ReportDesignCodec.Canonical(Body()).TrimEnd('}') + ",\"nameEn\":\"dup\"}"; var p = "{\"body\":" + c + ",\"bodySha256\":\"" + ReportDesignCodec.Sha256(c) + "\",\"packageSchemaVersion\":1}"; Assert.Equal("package_invalid_json", ReportDesignPackage.Import(p).Code); }
    [Fact] public void Missing_property_refused() { Assert.Equal("package_missing_property", ReportDesignPackage.Import("{\"packageSchemaVersion\":1}").Code); }
    [Theory] [InlineData("")] [InlineData("not json")] [InlineData("[]")]
    public void Garbage_refused(string text) { Assert.NotNull(ReportDesignPackage.Import(text).Code); }
    [Fact] public void Package_has_exactly_three_properties_and_no_ids() { var p = Pkg(); Assert.False(new Regex("[0-9a-f]{8}-[0-9a-f]{4}-").IsMatch(p)); Assert.DoesNotContain("company", p, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("userId", p, StringComparison.OrdinalIgnoreCase); using var d = System.Text.Json.JsonDocument.Parse(p); Assert.Equal(["body", "bodySha256", "packageSchemaVersion"], d.RootElement.EnumerateObject().Select(x => x.Name)); }
    [Fact] public void Import_returns_body_only_no_side_effect_members() { var names = typeof(ReportDesignPackageImport).GetProperties().Select(p => p.Name).Order(); Assert.Equal(["Body", "Code"], names); }
}
