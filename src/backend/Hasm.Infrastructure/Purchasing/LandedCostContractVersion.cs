using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Purchasing;

public enum LandedChargeSign { Cost = 1, Reduction = 2 }

/// <summary>A charge type of a company contract version: code, names, sign and permitted allocation bases. Company DATA; HASM seeds none.</summary>
public sealed record LandedCostChargeType(string Code, string NameAr, string NameEn, LandedChargeSign Sign, IReadOnlySet<AllocationBase> PermittedBases);

/// <summary>An immutable contract version. <see cref="ApprovedBy"/> is null until approved; the hash covers the whole type list.</summary>
public sealed record LandedCostContractVersion(int Number, IReadOnlyList<LandedCostChargeType> Types, string ContentHash, Guid Author, Guid? ApprovedBy)
{
    public bool IsApproved => ApprovedBy is not null;
}

public static class LandedCostContractCodes
{
    public const string Missing = "landed_cost_contract_missing";
    public const string Invalid = "landed_cost_contract_invalid";
    public const string SelfApproval = "landed_cost_contract_self_approval";
    public const string NotFound = "landed_cost_contract_version_not_found";
    public const string AlreadyApproved = "landed_cost_contract_already_approved";
    public const string TypeNotCapitalisable = LandedCostRefusal.ChargeTypeNotApproved;
    public const string BaseNotPermitted = "landed_cost_allocation_base_not_permitted";
}

/// <summary>
/// B2-PUR-1 (contract section 5, D-218): versioned, append-only contract versions kept in memory (no persistence, no accounts). Approval is a separate append-only record by a user different from the author; an approved version never changes.
/// A company without an approved version gets <see cref="LandedCostContractCodes.Missing"/>. Thread-safe.
/// </summary>
public sealed class LandedCostContractVersions
{
    private readonly object _gate = new();
    private readonly List<(int Number, IReadOnlyList<LandedCostChargeType> Types, string Hash, Guid Author)> _versions = [];
    private readonly Dictionary<int, Guid> _approvals = [];

    public static string Hash(IReadOnlyList<LandedCostChargeType> types)
    {
        var sb = new StringBuilder();
        foreach (var t in types.OrderBy(t => t.Code, StringComparer.Ordinal))
            sb.Append(t.Code).Append('|').Append(t.NameAr).Append('|').Append(t.NameEn).Append('|').Append(((int)t.Sign).ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(string.Join(',', t.PermittedBases.Select(b => (int)b).Order())).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Appends a new draft version; returns its number, or a refusal code when the list is empty, a code repeats, a name or base set is empty, or the author is empty.</summary>
    public (int? Number, string? Code) Append(Guid author, IEnumerable<LandedCostChargeType> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var list = types.Select(t => t with { PermittedBases = new HashSet<AllocationBase>(t.PermittedBases) }).ToList();
        if (author == Guid.Empty || list.Count == 0 || list.Select(t => t.Code).Distinct(StringComparer.Ordinal).Count() != list.Count
            || list.Any(t => string.IsNullOrWhiteSpace(t.Code) || string.IsNullOrWhiteSpace(t.NameAr) || string.IsNullOrWhiteSpace(t.NameEn) || !Enum.IsDefined(t.Sign) || t.PermittedBases.Count == 0 || t.PermittedBases.Any(b => !Enum.IsDefined(b))))
            return (null, LandedCostContractCodes.Invalid);
        lock (_gate)
        {
            var n = _versions.Count + 1;
            _versions.Add((n, list, Hash(list), author));
            return (n, null);
        }
    }

    public string? Approve(int number, Guid approver)
    {
        lock (_gate)
        {
            if (number < 1 || number > _versions.Count) return LandedCostContractCodes.NotFound;
            if (approver == Guid.Empty) return LandedCostContractCodes.Invalid;
            if (_versions[number - 1].Author == approver) return LandedCostContractCodes.SelfApproval;
            if (!_approvals.TryAdd(number, approver)) return LandedCostContractCodes.AlreadyApproved;
            return null;
        }
    }

    public LandedCostContractVersion? Get(int number)
    {
        lock (_gate) return number < 1 || number > _versions.Count ? null : View(number);
    }

    private LandedCostContractVersion View(int n) { var v = _versions[n - 1]; return new(v.Number, v.Types.Select(t => t with { PermittedBases = t.PermittedBases.ToFrozenSet() }).ToList().AsReadOnly(), v.Hash, v.Author, _approvals.TryGetValue(n, out var a) ? a : null); }

    /// <summary>The highest approved version; null (so callers refuse with landed_cost_contract_missing) when none is approved.</summary>
    public LandedCostContractVersion? CurrentApproved()
    {
        lock (_gate) { for (var n = _versions.Count; n >= 1; n--) if (_approvals.ContainsKey(n)) return View(n); return null; }
    }

    /// <summary>Refusal code for a charge of <paramref name="typeCode"/> under <paramref name="baseUsed"/>, or null when permitted.</summary>
    public string? CheckCharge(string? typeCode, AllocationBase baseUsed)
    {
        var cur = CurrentApproved();
        if (cur is null) return LandedCostContractCodes.Missing;
        var t = cur.Types.FirstOrDefault(x => string.Equals(x.Code, typeCode, StringComparison.Ordinal));
        if (t is null) return LandedCostContractCodes.TypeNotCapitalisable;
        return t.PermittedBases.Contains(baseUsed) ? null : LandedCostContractCodes.BaseNotPermitted;
    }

    public int Count { get { lock (_gate) return _versions.Count; } }
}
