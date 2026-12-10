using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q11(c): the content rule for the single initial settings file the installer may create in <c>config\</c> (design section 4: operator settings and connection settings WITHOUT secrets). Pure and fail closed:
/// the bytes must be one small, strict JSON object; no key (at any depth, compared after removing case, dashes, underscores, dots and spaces) may look like a secret or end in "key"; no string value may carry an embedded credential,
/// a URL with user information, an Authorization scheme, key material or a long unbroken base64/hex run. This is a denylist backstop, NOT proof that a file is free of secrets: the installer must still emit only values it generated
/// itself from the layout and operator-chosen non-secret settings; it never reads or stores a secret.
/// </summary>
public static partial class SettingsContentGuard
{
    public const int MaxBytes = 64 * 1024;
    private const int KeyMaterialRun = 40;

    // Compared against the NORMALISED key name (lower case, no '-', '_', '.', ' ').
    private static readonly string[] SecretKeyFragments =
    [
        "password", "passwd", "pwd", "passphrase", "secret", "privatekey", "apikey", "accesskey", "accountkey", "signingkey", "encryptionkey", "masterkey", "licensekey", "sharedaccess",
        "token", "credential", "pfx", "connectionstring", "bearer", "cookie", "authorization", "jwt", "hmac", "keyring", "salt",
    ];

    [GeneratedRegex(@"(password|passwd|pwd|passphrase|secret|accountkey|sharedaccesskey|accesskey|apikey|api_key|api-key|token|credential|authorization)\s*[=:]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CredentialAssignment();

    // scheme://user:pass@host  (user information in a URL)
    [GeneratedRegex(@"[a-z][a-z0-9+.\-]*://[^/\s@]*:[^/\s@]*@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlWithUserInfo();

    [GeneratedRegex(@"^\s*(bearer|basic|digest|negotiate|ntlm)\s+\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationScheme();

    [GeneratedRegex(@"[A-Za-z0-9+/_\-=]{40,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongKeyMaterialRun();

    private static string Code(string c) => c;

    private static string Normalize(string name) => new(name.Where(c => c is not ('-' or '_' or '.' or ' ')).Select(char.ToLowerInvariant).ToArray());

    private static bool SecretLikeKey(string name)
    {
        var n = Normalize(name);
        return n.EndsWith("key", StringComparison.Ordinal) || n.EndsWith("keys", StringComparison.Ordinal) || SecretKeyFragments.Any(f => n.Contains(f, StringComparison.Ordinal));
    }

    private static bool SecretLikeValue(string value)
    {
        var v = value.ToLowerInvariant();
        return v.Contains("-----begin", StringComparison.Ordinal)
            || CredentialAssignment().IsMatch(value) || UrlWithUserInfo().IsMatch(value) || AuthorizationScheme().IsMatch(value) || LongKeyMaterialRun().IsMatch(value);
    }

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
                    if (SecretLikeKey(prop.Name)) return Code("settings_secret_like_key");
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
                return SecretLikeValue(e.GetString() ?? "") ? Code("settings_secret_like_value") : null;
            default:
                return null;
        }
    }
}
