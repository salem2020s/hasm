using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Preferences;

/// <summary>
/// A small declarative JSON schema for ONE preference key (D-297). Deliberately minimal and closed: scalar, enum, integer range, bounded string, bounded array and object with a fixed property set and
/// NO additional properties, or a bounded map. Nothing is open-ended, so a value can never carry free text of unbounded length (no personal notes), secrets or structure the registry did not name.
/// </summary>
public abstract record PrefSchema
{
    /// <summary>True when <paramref name="v"/> satisfies the schema. Invalid UTF-16 in a string or property name may throw (<see cref="InvalidOperationException"/>); the service maps that to invalid_value.</summary>
    public abstract bool IsValid(JsonElement v);

    /// <summary>
    /// At most <paramref name="maxLen"/> characters (UTF-16 units), valid UTF-16 (no unpaired surrogate) and, judged per CODE POINT (so supplementary planes are covered too), none of: control, format (bidi override,
    /// zero-width, tag characters), line or paragraph separator, private use, unassigned, noncharacter. Arabic letters, digits and marks and other letters and symbols (including an emoji pair) are kept.
    /// </summary>
    internal static bool CleanText(string s, int maxLen)
    {
        if (s.Length > maxLen) return false;
        for (var i = 0; i < s.Length;)
        {
            if (!System.Text.Rune.TryGetRuneAt(s, i, out var r)) return false;                                        // unpaired surrogate
            i += r.Utf16SequenceLength;
            if (r.Value is >= 0xFDD0 and <= 0xFDEF || (r.Value & 0xFFFE) == 0xFFFE) return false;                    // noncharacters
            if (System.Text.Rune.GetUnicodeCategory(r) is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
                or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned
                or System.Globalization.UnicodeCategory.Surrogate) return false;
        }
        return true;
    }
}

/// <summary>JSON true or false.</summary>
public sealed record PBool : PrefSchema
{
    public override bool IsValid(JsonElement v) => v.ValueKind is JsonValueKind.True or JsonValueKind.False;
}

/// <summary>One of a fixed set of strings (compared ordinally).</summary>
public sealed record PEnum(params string[] Allowed) : PrefSchema
{
    public override bool IsValid(JsonElement v) => v.ValueKind == JsonValueKind.String && Allowed.Contains(v.GetString(), StringComparer.Ordinal);
}

/// <summary>A string matching <see cref="Pattern"/> (full match) of at most <see cref="MaxLength"/> characters.</summary>
public sealed record PString(int MaxLength, string? Pattern = null) : PrefSchema
{
    private readonly Regex? regex = Pattern is null ? null : new Regex("^(?:" + Pattern + ")$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public override bool IsValid(JsonElement v) => v.ValueKind == JsonValueKind.String && v.GetString() is { } s && CleanText(s, MaxLength) && (regex is null || regex.IsMatch(s));
}

/// <summary>An integer in [<see cref="Min"/>, <see cref="Max"/>].</summary>
public sealed record PInt(long Min, long Max) : PrefSchema
{
    public override bool IsValid(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n >= Min && n <= Max;
}

/// <summary>A filter value: null, boolean, a plain decimal number (optional minus sign, at most 15 integer digits and 6 decimals, NO exponent, so no overflow, underflow or subnormal form exists), or a short clean string.</summary>
public sealed record PScalar(int MaxStringLength) : PrefSchema
{
    private static readonly Regex PlainNumber = new(@"^-?(0|[1-9][0-9]{0,14})(\.[0-9]{1,6})?$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public override bool IsValid(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.Number => PlainNumber.IsMatch(v.GetRawText()),
        JsonValueKind.String => CleanText(v.GetString()!, MaxStringLength),
        _ => false,
    };
}

/// <summary>An array of at most <see cref="MaxItems"/> items, each valid for <see cref="Item"/>; with <see cref="Unique"/> the items are pairwise different.</summary>
public sealed record PArray(PrefSchema Item, int MaxItems, bool Unique = false) : PrefSchema
{
    public override bool IsValid(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > MaxItems) return false;
        var seen = Unique ? new HashSet<string>(StringComparer.Ordinal) : null;
        foreach (var e in v.EnumerateArray())
        {
            if (!Item.IsValid(e)) return false;
            if (seen is not null && !seen.Add(e.ValueKind == JsonValueKind.String ? "s:" + e.GetString() : "r:" + e.GetRawText())) return false;   // strings by their DECODED value ("a" and "\u0061" are one item)
        }
        return true;
    }
}

/// <summary>An object with exactly the named properties (<see cref="Required"/> ones must be present); any other property is refused; duplicate property names are refused.</summary>
public sealed record PObject(IReadOnlyDictionary<string, PrefSchema> Properties, IReadOnlySet<string> Required) : PrefSchema
{
    public override bool IsValid(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Object) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in v.EnumerateObject())
        {
            if (!Properties.TryGetValue(p.Name, out var schema) || !seen.Add(p.Name) || !schema.IsValid(p.Value)) return false;
        }
        return Required.All(seen.Contains);
    }
}

/// <summary>An object whose property names match <see cref="KeyPattern"/>, with at most <see cref="MaxEntries"/> entries, every value valid for <see cref="Value"/>.</summary>
public sealed record PMap(string KeyPattern, PrefSchema Value, int MaxEntries) : PrefSchema
{
    private readonly Regex keyRegex = new("^(?:" + KeyPattern + ")$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public override bool IsValid(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Object) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in v.EnumerateObject())
        {
            if (seen.Count >= MaxEntries || !seen.Add(p.Name) || !keyRegex.IsMatch(p.Name) || !Value.IsValid(p.Value)) return false;
        }
        return true;
    }
}
