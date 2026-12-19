namespace Hasm.Infrastructure.Sales;

/// <summary>Append-only override record (PHASE-3.16 Q-S4). <see cref="PermissionCode"/> is supplied by the caller; no permission code is created here.</summary>
public sealed record SalesOverrideRecord(Guid Id, Guid Actor, string Reason, string PermissionCode, decimal OriginalValue, decimal OverriddenValue, Guid Approver);

public sealed record SalesOverrideGate(bool Enabled = false);

public static class SalesOverrideCodes
{
    public const string NotEnabled = "sales_override_not_enabled";
    public const string ReasonRequired = "sales_override_reason_required";
    public const string ReasonTooLong = "sales_override_reason_too_long";
    public const string PermissionMissing = "sales_override_permission_missing";
    public const string ApproverRequired = "sales_override_approver_required";
    public const string SelfApproval = "sales_override_self_approval";
    public const string ValueUnchanged = "sales_override_value_unchanged";
    public const string ValueInvalid = "sales_override_value_invalid";
}

/// <summary>B2-SAL-4 (Q-S4 answered A): overrides are refused by default; when enabled: mandatory bounded reason, a caller-supplied permission code, a different approver and a changed value. Pure validator plus an in-memory append-only log.</summary>
public static class SalesOverrideValidator
{
    public const int MaxReasonLength = 500;

    public static string? Validate(SalesOverrideGate gate, SalesOverrideRecord r)
    {
        ArgumentNullException.ThrowIfNull(gate); ArgumentNullException.ThrowIfNull(r);
        if (!gate.Enabled) return SalesOverrideCodes.NotEnabled;
        if (string.IsNullOrWhiteSpace(r.PermissionCode)) return SalesOverrideCodes.PermissionMissing;
        if (string.IsNullOrWhiteSpace(r.Reason)) return SalesOverrideCodes.ReasonRequired;
        if (r.Reason.Trim().Length > MaxReasonLength) return SalesOverrideCodes.ReasonTooLong;
        if (r.OriginalValue < 0m || r.OverriddenValue < 0m) return SalesOverrideCodes.ValueInvalid;
        if (r.Approver == Guid.Empty || r.Actor == Guid.Empty) return SalesOverrideCodes.ApproverRequired;
        if (r.Approver == r.Actor) return SalesOverrideCodes.SelfApproval;
        if (r.OriginalValue == r.OverriddenValue) return SalesOverrideCodes.ValueUnchanged;
        return null;
    }
}

public sealed class SalesOverrideLog(SalesOverrideGate gate)
{
    private readonly object _gate = new();
    private readonly List<SalesOverrideRecord> _rows = [];

    public string? Append(SalesOverrideRecord r)
    {
        var code = SalesOverrideValidator.Validate(gate, r);
        if (code is not null) return code;
        lock (_gate) _rows.Add(r with { Reason = r.Reason.Trim() });
        return null;
    }

    public IReadOnlyList<SalesOverrideRecord> Rows { get { lock (_gate) return [.. _rows]; } }
}
