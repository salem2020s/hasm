using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Tests;

/// <summary>The preset roles that existed BEFORE the operational presets of system migration 0050 (D-677 L-1): the 13 earlier ones.
/// Older tests pin "no preset holds code X" for codes that stay outside the original presets; the operational presets are pinned
/// code by code against the owner's matrix in <see cref="OperationalPresetTests"/> instead.</summary>
internal static class LegacyPresets
{
    public static IEnumerable<KeyValuePair<Guid, (string Key, IReadOnlySet<string> Permissions)>> Definitions =>
        PresetRoles.Definitions.Where(d => !IsOperational(d.Key));

    public static bool IsOperational(Guid id)
    {
        var s = id.ToString();
        return s.StartsWith("5c1b0f6e-0000-4a00-8000-0000000000", StringComparison.Ordinal) && Convert.ToInt32(s[^2..], 16) is >= 0x0f and <= 0x2d;
    }
}
