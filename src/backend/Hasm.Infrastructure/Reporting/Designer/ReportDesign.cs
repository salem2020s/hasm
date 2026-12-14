using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>An output column: a base report column key or a formula name, optional bilingual title override, optional subtotal (money, integer and plain numbers only).</summary>
public sealed record DesignColumn(string Key, string? TitleAr = null, string? TitleEn = null, bool Subtotal = false);

/// <summary>A computed column. The expression is the closed grammar of <see cref="FormulaParser"/>; the name is a new key that must not collide with a base column.</summary>
public sealed record DesignFormula(string Name, string TitleAr, string TitleEn, string Expression);

public sealed record DesignSort(string Key, bool Descending = false);

/// <summary>A chart specification (type bar, line or pie; one category column; 1 to 4 numeric series). Drawing is the UI's and the renderers' concern; the engine produces the data series.</summary>
public sealed record DesignChart(string Type, string Category, IReadOnlyList<string> Series, string? TitleAr = null, string? TitleEn = null);

/// <summary>
/// The saved design: DATA, never code. Versioned JSON (<see cref="CurrentSchemaVersion"/>), at most 64 KiB, parsed strictly (an unknown or duplicated property is refused). It names a base report definition, filters that are
/// defaults for the run (the runner may override only the base definition's own parameters), output columns, formulas, grouping, sorting and one optional chart.
/// </summary>
public sealed record ReportDesignBody(
    int SchemaVersion, string BaseDefinitionId, string NameAr, string NameEn, IReadOnlyDictionary<string, string>? Filters, IReadOnlyList<DesignColumn> Columns,
    IReadOnlyList<DesignFormula>? Formulas = null, IReadOnlyList<string>? GroupBy = null, IReadOnlyList<DesignSort>? Sort = null, DesignChart? Chart = null);

public enum ReportDesignVisibility { Private = 1, Company = 2 }

/// <summary>Strict (de)serialization and the content hash. The canonical text is what is stored and hashed; the hash covers the whole body.</summary>
public static class ReportDesignCodec
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 12,
        WriteIndented = false,
        NumberHandling = JsonNumberHandling.Strict,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Parses a design body. Refuses (null + code): oversize (<c>design_too_large</c>), malformed or unknown/duplicate property, wrong type (<c>design_invalid_json</c>).</summary>
    public static ReportDesignBody? TryParse(string? json, out string? errorCode)
    {
        errorCode = null;
        if (string.IsNullOrWhiteSpace(json)) { errorCode = "design_invalid_json"; return null; }
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) { errorCode = "design_too_large"; return null; }
        try
        {
            var body = JsonSerializer.Deserialize<ReportDesignBody>(json, Options);
            if (body is null) errorCode = "design_invalid_json";
            return body;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { errorCode = "design_invalid_json"; return null; }
    }

    /// <summary>The canonical JSON (camelCase, no whitespace, filters ordered by name) that is stored and hashed.</summary>
    public static string Canonical(ReportDesignBody body)
    {
        var normalized = body with { Filters = body.Filters is null ? null : new SortedDictionary<string, string>(body.Filters.ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal), StringComparer.Ordinal) };
        return JsonSerializer.Serialize(normalized, Options);
    }

    public static string Sha256(string canonicalJson) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson))).ToLowerInvariant();
}
