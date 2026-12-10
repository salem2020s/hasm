using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q11(c): the content rule for the single initial settings file the installer may create in <c>config\</c> (design section 4: operator settings and connection settings WITHOUT secrets). Pure and fail closed:
/// the bytes must be one small, strict JSON object; no key (at any depth, compared after removing everything that is not a letter or digit, so case, dashes, dots, spaces and zero-width characters do not matter) may look like a secret
/// or end in "key"; no string value may carry an embedded credential, a URL with user information, an Authorization scheme, key material or a long unbroken base64/hex run. This is a denylist backstop, NOT proof that a file is free of
/// secrets: the installer must still emit only values it generated itself from the layout and operator-chosen non-secret settings; it never reads or stores a secret. Known trade-off: it prefers refusing a plausible non-secret value to accepting a secret.
/// </summary>
public static partial class SettingsContentGuard
{
    public const int MaxBytes = 64 * 1024;

    // Compared against the NORMALISED key name (lower-case letters and digits only).
    private static readonly string[] SecretKeyFragments =
    [
        "password", "passwd", "pwd", "passphrase", "passcode", "secret", "privatekey", "apikey", "accesskey", "accountkey", "signingkey", "encryptionkey", "masterkey", "licensekey", "sharedaccess",
        "credential", "pfx", "connectionstring", "connstr", "bearer", "authorization", "jwt", "hmac", "salt",
    ];

    // Whole-name matches (a fragment such as "pin" or "auth" would hit unrelated words if matched inside a name).
    private static readonly HashSet<string> SecretKeyNames = new(StringComparer.Ordinal) { "pin", "pass", "auth", "token", "cookie", "keyring" };

    // These end in "key" or hold the words token, cookie or keyring but are plain configuration (a column, a lifetime, a name, a path), not secrets.
    private static readonly HashSet<string> BenignKeyNames = new(StringComparer.Ordinal)
    {
        "primarykey", "foreignkey", "sortkey", "partitionkey", "tokenlifetimeminutes", "tokenlifetimeseconds", "tokenlifetime", "tokenexpiryminutes", "cookiename", "cookiepath", "cookiedomain", "keyringpath", "keyringdirectory", "tokenendpoint", "tokenheadername",
    };

    [GeneratedRegex(@"(?<![a-z])(password|passwd|pwd|pass|pin|passphrase|secret|accountkey|sharedaccesskey|accesskey|apikey|api_key|api-key|token|credential|authorization)\s*[=:]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CredentialAssignment();

    // scheme://user:pass@host  (user information in a URL)
    [GeneratedRegex(@"[a-z][a-z0-9+.\-]*://[^/\s@]*:[^/\s@]*@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlWithUserInfo();

    [GeneratedRegex(@"^\s*(bearer|basic|digest|negotiate|ntlm)\s+\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationScheme();

    [GeneratedRegex(@"[A-Za-z0-9+/_\-=]{24,}", RegexOptions.CultureInvariant)]
    private static partial Regex CandidateRun();

    private static string Code(string c) => c;

    private static string Normalize(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool SecretLikeKey(string name)
    {
        var n = Normalize(name);
        if (BenignKeyNames.Contains(n)) return false;
        return n.EndsWith("key", StringComparison.Ordinal) || n.EndsWith("keys", StringComparison.Ordinal)
            || SecretKeyNames.Contains(n) || n.Contains("token", StringComparison.Ordinal) || n.Contains("cookie", StringComparison.Ordinal) || n.Contains("keyring", StringComparison.Ordinal)
            || SecretKeyFragments.Any(f => n.Contains(f, StringComparison.Ordinal));
    }

    // A lower-case, dash-separated name or host label with short words (for example a host or an identifier with a GUID in it) is not key material.
    private static bool NameLike(string run) =>
        run.Any(c => c == '-') && !run.Any(c => c is '+' or '/' or '=' or '_') && !run.Any(char.IsUpper) && run.Split('-').All(seg => seg.Length <= 20);

    private static bool KeyMaterial(string run)
    {
        if (NameLike(run)) return false;
        if (run.Length >= 40) return true;
        var hexOnly = run.All(Uri.IsHexDigit);
        if (hexOnly && run.Length >= 32) return true; // 128-bit hex keys and longer
        return run.Any(char.IsUpper) && run.Any(char.IsLower) && run.Any(char.IsDigit); // 24+ mixed-case alphanumeric run: random-looking
    }

    private static bool SecretLikeValue(string value)
    {
        // zero-width and other format characters are removed first so they cannot split a marker
        var clean = new string(value.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray());
        if (clean.Contains("-----begin", StringComparison.OrdinalIgnoreCase)) return true;
        if (CredentialAssignment().IsMatch(clean) || UrlWithUserInfo().IsMatch(clean) || AuthorizationScheme().IsMatch(clean)) return true;
        return CandidateRun().Matches(clean).Any(m => KeyMaterial(m.Value));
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
