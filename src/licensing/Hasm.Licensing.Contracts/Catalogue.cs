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

/// <summary>The licence MODEL (how the right is held): a concept SEPARATE from the edition and from the deployment model. Signed field <c>model</c>.</summary>
public static class LicenceModels
{
    public const string Perpetual = "perpetual", Subscription = "subscription";
    public static bool IsKnown(string? m) => m is Perpetual or Subscription;
}

/// <summary>The DEPLOYMENT model (where it runs): SEPARATE from the edition and from the licence model. Signed field <c>deployment</c>.</summary>
public static class DeploymentModels
{
    public const string Standalone = "standalone", Server = "server";
    public static bool IsKnown(string? d) => d is Standalone or Server;
}

/// <summary>
/// One catalogue entry: the EDITION (product edition, for example "HASM Standard" = code <c>standard</c>) and nothing else. An edition does NOT imply a licence model or a deployment model: every edition may be held under any
/// <see cref="LicenceModels"/> and run in any <see cref="DeploymentModels"/> unless a later, explicit rule of the central plan catalogue says otherwise. Commercial data (prices, durations, upgrade paths) is NOT here (owner-reserved Q-1/Q-2).
/// </summary>
public sealed record EditionDefinition(string Code);

/// <summary>
/// The central, explicit ENTITLEMENT catalogue (architecture 4.2, owner decision Q-7: an edition is never a free string and never a client assertion). The service refuses licence terms whose edition is not listed; a client derives the edition it
/// expects from this catalogue and its TRUSTED BUILD CONFIGURATION (signed release metadata), never from the entitlement file, the request or user input. Adding an edition is a code review in this one place.
/// The code values below are the only editions of Release 1 that exist in code; the owner extends the list (no prices or commercial terms here).
/// </summary>
public sealed class EditionCatalogue
{
    public static readonly EditionCatalogue Release1 = new([new EditionDefinition("standard")]);   // owner decision: "standard" is the only Release 1 edition identifier (product edition "HASM Standard")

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

    /// <summary>The edition a client expects: the TRUSTED BUILD CONFIGURATION's edition when it is a catalogued code, else null (the caller then refuses everything: fail closed). Never takes a value from a file or a request.</summary>
    public string? ExpectedEdition(TrustedBuildConfig config) => IsKnown(config.Edition) ? config.Edition : null;
}

/// <summary>Values compiled into / signed with the build (release metadata), not user input.</summary>
public sealed record TrustedBuildConfig(string Product, string Edition);
