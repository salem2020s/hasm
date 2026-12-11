using System.Security.Cryptography;
using System.Text;

namespace Hasm.Licensing.Contracts;

/// <summary>Installation id derivation shared by client and service: <c>HI-</c> + first 32 upper-case hex characters of SHA-256("HASM-INSTALLATION-ID-v1" 0x00 SPKI). The service refuses a request whose id is not the derivation of its key.</summary>
public static class InstallationIds
{
    public static string Derive(ReadOnlySpan<byte> spki)
    {
        var prefix = Encoding.ASCII.GetBytes("HASM-INSTALLATION-ID-v1\0");
        var b = new byte[prefix.Length + spki.Length];
        prefix.CopyTo(b, 0); spki.CopyTo(b.AsSpan(prefix.Length));
        return "HI-" + Convert.ToHexString(SHA256.HashData(b))[..32];
    }
}

/// <summary>One catalogue entry: an edition code and the models it may be sold under. Commercial data (prices, durations, upgrade paths) is NOT here (opaque plan references in the central catalogue, owner-reserved Q-1/Q-2).</summary>
public sealed record EditionDefinition(string Code, bool Perpetual, bool Subscription);

/// <summary>
/// The central, explicit ENTITLEMENT catalogue (architecture 4.2, owner decision Q-7: an edition is never a free string and never a client assertion). The service refuses licence terms whose edition is not listed; a client derives the edition it
/// expects from this catalogue and its TRUSTED BUILD CONFIGURATION (signed release metadata), never from the entitlement file, the request or user input. Adding an edition is a code review in this one place.
/// The code values below are the only editions of Release 1 that exist in code; the owner extends the list (no prices or commercial terms here).
/// </summary>
public sealed class EditionCatalogue
{
    public static readonly EditionCatalogue Release1 = new([new EditionDefinition("standard", Perpetual: true, Subscription: true)]);

    private readonly Dictionary<string, EditionDefinition> map;
    public EditionCatalogue(IEnumerable<EditionDefinition> editions)
    {
        map = new(StringComparer.Ordinal);
        foreach (var e in editions)
        {
            if (!IsCode(e.Code) || !map.TryAdd(e.Code, e)) throw new ArgumentException("An edition code must be 1..32 characters of [a-z0-9_] and unique.");
        }
    }

    public static bool IsCode(string s) => s.Length is >= 1 and <= 32 && s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
    public IReadOnlyCollection<string> Codes => map.Keys;
    public bool IsKnown(string? code) => code is not null && map.ContainsKey(code);

    /// <summary>True when the edition exists and may be sold under the model (perpetual | subscription).</summary>
    public bool Allows(string? code, string model) => code is not null && map.TryGetValue(code, out var e) && (model == "perpetual" ? e.Perpetual : model == "subscription" && e.Subscription);

    /// <summary>The edition a client expects: the TRUSTED BUILD CONFIGURATION's edition when it is a catalogued code, else null (the caller then refuses everything: fail closed). Never takes a value from a file or a request.</summary>
    public string? ExpectedEdition(TrustedBuildConfig config) => IsKnown(config.Edition) ? config.Edition : null;
}

/// <summary>Values compiled into / signed with the build (release metadata), not user input.</summary>
public sealed record TrustedBuildConfig(string Product, string Edition);
