using System.Text.Json;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q11(c): the content rule for the single initial settings file the installer may create in <c>config\</c> (design section 4: operator settings and connection settings WITHOUT secrets). Pure and fail closed:
/// the bytes must be one small, strict JSON object; no key (at any depth) may look like a secret, no string value may carry an embedded credential or key material. This is a denylist backstop, not proof that a file is free of secrets
/// (the installer must still only emit values it generated itself); it never reads or stores a secret.
/// </summary>
public static class SettingsContentGuard
{
    public const int MaxBytes = 64 * 1024;

    private static readonly string[] SecretKeyFragments =
    [
        "password", "passwd", "pwd", "secret", "privatekey", "private_key", "apikey", "api_key", "token", "credential", "pfx", "passphrase", "connectionstring", "sharedaccess", "bearer", "cookie",
    ];

    private static readonly string[] SecretValueFragments =
    [
        "password=", "pwd=", "passwd=", "-----begin", "bearer ", "secret=", "accountkey=", "sharedaccesskey=",
    ];

    private static string Code(string c) => c;

    /// <summary>Returns a stable code, or null when the content is acceptable.</summary>
    public static string? Check(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return Code("settings_unreadable");
        if (bytes.Length > MaxBytes) return Code("settings_too_large");
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Code("settings_not_object");
            return Walk(doc.RootElement);
        }
        catch (JsonException) { return Code("settings_malformed"); }
    }

    private static string? Walk(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in e.EnumerateObject())
                {
                    if (!seen.Add(prop.Name)) return Code("settings_duplicate_key");
                    var n = prop.Name.ToLowerInvariant();
                    if (SecretKeyFragments.Any(f => n.Contains(f, StringComparison.Ordinal))) return Code("settings_secret_like_key");
                    var inner = Walk(prop.Value);
                    if (inner is not null) return inner;
                }
                return null;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                {
                    var inner = Walk(item);
                    if (inner is not null) return inner;
                }
                return null;
            case JsonValueKind.String:
                var v = (e.GetString() ?? "").ToLowerInvariant();
                return SecretValueFragments.Any(f => v.Contains(f, StringComparison.Ordinal)) ? "settings_secret_like_value" : null;
            default:
                return null;
        }
    }
}
