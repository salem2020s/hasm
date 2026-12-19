using System.Text;
using System.Text.Json;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record ReportDesignPackageExport(string? Text, string? Code);
public sealed record ReportDesignPackageImport(ReportDesignBody? Body, string? Code);

/// <summary>
/// B2-RPT-2 (ROADMAP 3.25, D-638/D-663): portable package = <c>{"body":&lt;canonical body&gt;,"bodySha256":"..","packageSchemaVersion":1}</c>. Import returns a validated BODY only; it enables, stores and authorizes NOTHING (the base-report permission is checked at run time).
/// The package carries no company or user id (the body has none). Strict: oversize, unknown or duplicate property, hash mismatch and an unknown schema version are refused with stable codes.
/// </summary>
public static class ReportDesignPackage
{
    public const int PackageSchemaVersion = 1;
    public const int MaxPackageBytes = ReportDesignCodec.MaxBytes + 512;

    public const string TooLarge = "package_too_large";
    public const string InvalidJson = "package_invalid_json";
    public const string UnknownProperty = "package_unknown_property";
    public const string MissingProperty = "package_missing_property";
    public const string SchemaVersionUnsupported = "package_schema_version_unsupported";
    public const string HashMismatch = "package_hash_mismatch";
    public const string BodyInvalid = "package_body_invalid";

    public static ReportDesignPackageExport Export(ReportDesignBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var canonical = ReportDesignCodec.Canonical(body);
        if (Encoding.UTF8.GetByteCount(canonical) > ReportDesignCodec.MaxBytes) return new(null, TooLarge);
        return new("{\"body\":" + canonical + ",\"bodySha256\":\"" + ReportDesignCodec.Sha256(canonical) + "\",\"packageSchemaVersion\":" + PackageSchemaVersion + "}", null);
    }

    public static ReportDesignPackageImport Import(string? package)
    {
        static ReportDesignPackageImport No(string c) => new(null, c);
        if (string.IsNullOrWhiteSpace(package)) return No(InvalidJson);
        if (Encoding.UTF8.GetByteCount(package) > MaxPackageBytes) return No(TooLarge);
        try
        {
            using var doc = JsonDocument.Parse(package, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return No(InvalidJson);
            string? hash = null; string? bodyRaw = null; int? version = null; var seen = 0;
            foreach (var p in root.EnumerateObject())
            {
                seen++;
                switch (p.Name)
                {
                    case "packageSchemaVersion": if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetInt32(out var v)) return No(InvalidJson); version = v; break;
                    case "bodySha256": if (p.Value.ValueKind != JsonValueKind.String) return No(InvalidJson); hash = p.Value.GetString(); break;
                    case "body": if (p.Value.ValueKind != JsonValueKind.Object) return No(InvalidJson); bodyRaw = p.Value.GetRawText(); break;
                    default: return No(UnknownProperty);
                }
            }
            if (hash is null || bodyRaw is null || version is null) return No(MissingProperty);
            if (version != PackageSchemaVersion) return No(SchemaVersionUnsupported);
            if (!string.Equals(ReportDesignCodec.Sha256(bodyRaw), hash, StringComparison.Ordinal)) return No(HashMismatch);
            var body = ReportDesignCodec.TryParse(bodyRaw, out var code);
            if (body is null) return No(code == "design_too_large" ? TooLarge : BodyInvalid);
            if (body.SchemaVersion != ReportDesignCodec.CurrentSchemaVersion) return No(SchemaVersionUnsupported);
            if (!string.Equals(ReportDesignCodec.Canonical(body), bodyRaw, StringComparison.Ordinal)) return No(HashMismatch);   // not the canonical form that was hashed
            return new(body, null);
        }
        catch (JsonException) { return No(InvalidJson); }
    }
}
