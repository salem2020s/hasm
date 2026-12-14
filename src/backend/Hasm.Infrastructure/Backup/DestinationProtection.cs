using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Hasm.Infrastructure.Backup;

/// <summary>One line of <c>/proc/self/mountinfo</c> (the parts the off-machine rule needs).</summary>
public sealed record MountEntry(string MountPoint, string FsType, string Source, string SuperOptions);

/// <summary>
/// Pure parsing of <c>/proc/self/mountinfo</c> (Phase 4.3 S8d-2, docs/PHASE-4.3-S8D-PLAN.md 4A part 1, Rule A). No file is read here: the caller supplies the text, so the rule is testable and the
/// evidence is exactly what the kernel reported.
/// </summary>
public static class MountInfo
{
    public static IReadOnlyList<MountEntry> Parse(string text)
    {
        var list = new List<MountEntry>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var dash = Array.IndexOf(parts, "-");
            if (dash < 6 || parts.Length < dash + 4) continue;       // a malformed line is skipped here; the longest-mount lookup then fails closed when it was the relevant one
            list.Add(new MountEntry(Unescape(parts[4]), parts[dash + 1], Unescape(parts[dash + 2]), parts[dash + 3]));
        }
        return list;
    }

    /// <summary>The kernel escapes space, tab, newline and backslash as three octal digits.</summary>
    internal static string Unescape(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && IsOct(s, i + 1))
            { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 3), 8)); i += 3; }
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }

    private static bool IsOct(string s, int at) => at + 3 <= s.Length && s.Skip(at).Take(3).All(c => c is >= '0' and <= '7');

    /// <summary>The LONGEST mount point that contains <paramref name="path"/> (component-wise); null when none does.</summary>
    public static MountEntry? Longest(string path, IReadOnlyList<MountEntry> mounts)
    {
        MountEntry? best = null;
        foreach (var m in mounts)
        {
            var mp = m.MountPoint.TrimEnd('/');
            var inside = mp.Length == 0 || path == mp || path.StartsWith(mp + "/", StringComparison.Ordinal);
            if (inside && (best is null || m.MountPoint.TrimEnd('/').Length >= best.MountPoint.TrimEnd('/').Length)) best = m;
        }
        return best;
    }
}

/// <summary>Why a location does or does not count as off-machine (Rule A). Stable tokens, never a path or address.</summary>
public sealed record OffMachineVerdict(bool Qualifies, string Reason);

/// <summary>Rule A of the D-230 protection check (4A part 1): a KERNEL network filesystem whose server address (the <c>addr=</c> super option) is not this machine. Everything else fails closed.</summary>
public static class OffMachineRule
{
    /// <summary>Kernel clients only; FUSE types are never on this list (their source and subtype are free text chosen by whoever mounts).</summary>
    internal static readonly IReadOnlySet<string> KernelNetworkTypes = new HashSet<string>(StringComparer.Ordinal) { "nfs", "nfs4", "cifs", "smb3", "ceph" };

    public static OffMachineVerdict EvaluateLinux(string resolvedPath, IReadOnlyList<MountEntry> mounts, IReadOnlyCollection<string> localAddresses)
    {
        var m = MountInfo.Longest(resolvedPath, mounts);
        if (m is null) return new(false, "mount_not_found");
        if (!KernelNetworkTypes.Contains(m.FsType)) return new(false, "not_a_kernel_network_filesystem");
        string? addr = null;
        foreach (var opt in m.SuperOptions.Split(','))
            if (opt.StartsWith("addr=", StringComparison.Ordinal)) { if (addr is not null) return new(false, "ambiguous_server_address"); addr = opt[5..]; }
        if (addr is null) return new(false, "server_address_missing");
        if (!TryNormalise(addr, out var server)) return new(false, "server_address_unparseable");
        if (IsThisMachine(server)) return new(false, "server_is_this_machine");
        foreach (var local in localAddresses)
        {
            if (!TryNormalise(local, out var l)) return new(false, "local_address_unparseable");        // fail closed: an interface address we cannot read could be the server
            if (l.Equals(server)) return new(false, "server_is_this_machine");
        }
        return new(true, "kernel_network_filesystem_other_host");
    }

    /// <summary>Strips an IPv6 zone id and maps IPv4-mapped IPv6 to IPv4.</summary>
    internal static bool TryNormalise(string text, out IPAddress address)
    {
        address = IPAddress.None;
        var t = text.Trim();
        if (t.StartsWith('[') && t.EndsWith(']')) t = t[1..^1];
        var zone = t.IndexOf('%');
        if (zone >= 0) t = t[..zone];
        if (!IPAddress.TryParse(t, out var parsed)) return false;
        if (parsed.AddressFamily == AddressFamily.InterNetworkV6 && parsed.IsIPv4MappedToIPv6) parsed = parsed.MapToIPv4();
        address = parsed;
        return true;
    }

    internal static bool IsThisMachine(IPAddress a)
    {
        if (IPAddress.IsLoopback(a)) return true;                                 // 127.0.0.0/8 and ::1
        if (a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)) return true;  // 0.0.0.0 and ::
        return false;
    }

    /// <summary>The addresses of every interface of this host, read now. Production helper; the rule itself takes the list so it is testable.</summary>
    public static IReadOnlyList<string> ReadLocalAddresses() =>
        [.. System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address.ToString())];
}

/// <summary>
/// Everything the protection check needs to know about ONE destination, read fresh by the caller (never cached across commands). Each field is the result of a verification that already exists
/// elsewhere (the S8c re-hash, the authenticated audit read, the key check, the recovery test) or is supplied by a test; the evaluator itself reads nothing and writes nothing.
/// </summary>
public sealed record ProtectionEvidence(
    string DestinationId,
    bool Retired,
    bool Reachable,
    OffMachineVerdict OffMachine,
    bool AttestationRecorded,
    bool CopyExists,
    bool IntegrityVerified,
    bool EncryptedAndSigned,
    bool KeysAvailable,
    bool RecoveryTestFresh,
    bool IndependenceConfirmed,
    bool AuditAuthenticated);

/// <summary>The outcome of the protection check: sufficient only when at least one location qualifies; <see cref="Reasons"/> holds the stable reason of every location that does not.</summary>
public sealed record ProtectionResult(bool Sufficient, IReadOnlyList<string> Qualifying, IReadOnlyDictionary<string, string> Reasons, string? Refusal);

/// <summary>
/// The D-230 protection check (docs/PHASE-4.3-S8D-PLAN.md section 4 and 4A; owner decision D-230): deletion needs at least one VERIFIED, ENCRYPTED, RECOVERABLE copy stored independently of the
/// primary machine, with its keys evidenced. Pure and fail closed: a missing or unverifiable part means "not qualifying", never "unknown means yes". Wired as an extra layer INSIDE the retention
/// executor; it is independent of the code gate in both directions (opening the gate does not make this pass, and this passing does not open the gate).
/// </summary>
public static class DestinationProtection
{
    /// <summary>
    /// Rule B (the device-bound attestation) is built but does NOT count as off-machine evidence until the owner approves it in a PR that changes this constant (owner decision OFFMACHINE-ATTESTATION,
    /// D-264: the strict default stands). Pinned by a unit test.
    /// </summary>
    public const bool OffMachineAttestationCounts = false;

    public static ProtectionResult Evaluate(IReadOnlyList<ProtectionEvidence> locations, IReadOnlyList<string> unaccountedDestinationIds)
    {
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        var qualifying = new List<string>();
        if (unaccountedDestinationIds.Count > 0)
            return new(false, [], locations.ToDictionary(l => l.DestinationId, _ => "destination_unaccounted", StringComparer.Ordinal), "destination_unaccounted");
        foreach (var l in locations)
        {
            var why = WhyNot(l);
            if (why is null) qualifying.Add(l.DestinationId); else reasons[l.DestinationId] = why;
        }
        if (qualifying.Count > 0) return new(true, qualifying, reasons, null);
        var refusal = locations.Count == 0 ? "destination_protection_missing" : FirstRefusal(reasons.Values);
        return new(false, [], reasons, refusal);
    }

    /// <summary>The first reason, in a fixed severity order, that explains why no location qualifies (the audit 2017 reason of the refusal).</summary>
    private static string FirstRefusal(IEnumerable<string> reasons)
    {
        var set = reasons.ToHashSet(StringComparer.Ordinal);
        foreach (var code in new[] { "keys_unavailable", "protection_unverified", "destination_protection_missing" })
            if (set.Contains(code)) return code;
        return "destination_protection_missing";
    }

    internal static string? WhyNot(ProtectionEvidence e)
    {
        if (e.Retired) return "destination_retired";
        if (!e.Reachable) return "protection_unverified";
        if (!e.AuditAuthenticated) return "protection_unverified";                                     // 4B: an unauthenticated audit fact is never evidence
        var offMachine = e.OffMachine.Qualifies || (OffMachineAttestationCounts && e.AttestationRecorded);
        if (!offMachine) return "destination_protection_missing";
        if (!e.CopyExists || !e.EncryptedAndSigned) return "protection_unverified";
        if (!e.IntegrityVerified) return "protection_unverified";
        if (!e.KeysAvailable) return "keys_unavailable";
        if (!e.RecoveryTestFresh) return "protection_unverified";
        if (!e.IndependenceConfirmed) return "protection_unverified";                                  // part 8: on every host, in addition to Rule A
        return null;
    }

    /// <summary>
    /// Part 7: after removing a run from <paramref name="removedFrom"/>, every run retention keeps must still be held by at least one qualifying location. <paramref name="keptRunHolders"/> maps each
    /// kept run id to the qualifying location ids that hold it BEFORE the removal; deleting from the last qualifying holder of a kept run is <c>remaining_copies_insufficient</c>.
    /// </summary>
    public static string? RemainingCopies(string removedFrom, IReadOnlyDictionary<string, IReadOnlySet<string>> keptRunHolders)
    {
        foreach (var (_, holders) in keptRunHolders)
        {
            var remaining = holders.Where(h => !string.Equals(h, removedFrom, StringComparison.Ordinal)).ToList();
            if (remaining.Count == 0) return "remaining_copies_insufficient";
        }
        return null;
    }

    /// <summary>Retirement (5.7): the qualifying set WITHOUT the destination must not become empty while the destination itself qualifies.</summary>
    public static bool RetirementRemovesLastProtection(IReadOnlyList<ProtectionEvidence> locations, string destinationId)
    {
        var all = Evaluate(locations, []);
        if (!all.Qualifying.Contains(destinationId, StringComparer.Ordinal)) return false;
        return Evaluate([.. locations.Where(l => !string.Equals(l.DestinationId, destinationId, StringComparison.Ordinal))], []).Qualifying.Count == 0;
    }

    /// <summary>The destination ids ever seen in the verified audit stream (2040) that are neither configured nor retired (5.7 "unaccounted removal").</summary>
    public static IReadOnlyList<string> Unaccounted(IEnumerable<string> everSeen, IEnumerable<string> configured, IEnumerable<string> retired)
    {
        var known = configured.Concat(retired).ToHashSet(StringComparer.Ordinal);
        return [.. everSeen.Distinct(StringComparer.Ordinal).Where(id => !known.Contains(id)).OrderBy(id => id, StringComparer.Ordinal)];
    }

    internal static string Describe(ProtectionResult r) => string.Create(CultureInfo.InvariantCulture, $"sufficient={r.Sufficient} qualifying={r.Qualifying.Count} refusal={r.Refusal ?? "none"}");
}
