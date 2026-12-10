namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Phase 3.13 S4d-8 slice R1 (docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md sections 3, 5.1, 5.2, 9, 12). The stable codes of the recovery operations. Data until the endpoint slice (R3) exists; each refusal has AR/EN texts under <c>ca.error.*</c>. Exact strings are team names under D-048 (the design names them), pinned by the table test.</summary>
public static class RecoveryCodes
{
    /// <summary>The document is not recoverable now (not Approved or not registered, nothing changed, class A/E/B0 still Pending, class C Draft or Reversed under the open Q3).</summary>
    public const string NotApplicable = "recovery_not_applicable";
    /// <summary>Class B: only an owner-defined rule can resolve it (design Q1, Q2 answered fail-closed A: no operation exists).</summary>
    public const string RequiresResolution = "recovery_requires_resolution";
    /// <summary>Class D: inconsistent data, reported only; no automatic repair (OWNER-FIN-G).</summary>
    public const string Inconsistent = "recovery_inconsistent";
    /// <summary>A dry-run outcome or derived reason with no class entry: fail closed, never treated as recoverable and never as class D.</summary>
    public const string Unclassified = "recovery_unclassified";
    /// <summary>A journal (not Cancelled) or a live zero-value record already exists: a no-op success, nothing is written.</summary>
    public const string AlreadySatisfied = "recovery_already_satisfied";
    /// <summary>The production effect registry is empty (until S4d-8 registers an effect).</summary>
    public const string EffectNotRegistered = "recovery_effect_not_registered";
    /// <summary>5.2 step 5: the effective mapping version differs from the version recorded for the COGS leg.</summary>
    public const string MappingVersionChanged = "recovery_mapping_version_changed";
    /// <summary>5.2 step 6: the inventory accounting version used by the stock posting changed.</summary>
    public const string IssueVersionChanged = "recovery_issue_version_changed";
    /// <summary>Lock timeout or deadlock: rolled back, safe to retry.</summary>
    public const string Busy = "recovery_busy";

    /// <summary>Every code, for the AR/EN text parity test.</summary>
    public static IReadOnlyList<string> All { get; } = [NotApplicable, RequiresResolution, Inconsistent, Unclassified, AlreadySatisfied, EffectNotRegistered, MappingVersionChanged, IssueVersionChanged, Busy];
}

/// <summary>The recovery classes of design section 3. A document whose dry run WOULD POST (the cause was removed) is class A (or C for a Cancelled journal) with operation Rerun.</summary>
public enum RecoveryClass { Unclassified = 0, A = 1, B = 2, B0 = 3, C = 4, D = 5, E = 6 }

/// <summary>What the caller may do next. Only <see cref="Rerun"/> permits a write (and only in R3, behind its own preconditions).</summary>
/// <summary>Value 0 is never produced (kept so that a default value is never a valid operation).</summary>
public enum RecoveryOperation { None = 0, Rerun = 1, NotRecoverable = 2, RequiresResolution = 3, Inconsistent = 4, AlreadySatisfied = 5, EffectNotRegistered = 6, RefusedByEffect = 7, Unclassified = 8 }

/// <summary>The kind of the dry-run outcome of the recheck (5.1): the judge and planner run read-only on the facts of the transaction.</summary>
public enum RecoveryDryRunKind
{
    /// <summary>No dry run was performed (the derived state alone decides, for classes C and D).</summary>
    NotRun = 0,
    /// <summary>The effect would create its draft journal now.</summary>
    WouldPost = 1,
    /// <summary>The effect returned a Pending code (<see cref="RecoveryProbe.DryRunCode"/>).</summary>
    Pending = 2,
    /// <summary>The effect refused (<see cref="RecoveryProbe.DryRunCode"/>): the transaction would roll back with that code.</summary>
    Refused = 3,
    /// <summary>A journal (not Cancelled) or a live zero-value record exists already.</summary>
    AlreadyExists = 4,
    /// <summary>No effect is registered for the type (empty production registry).</summary>
    NoEffect = 5,
}

/// <summary>The facts the classifier needs: the S4b derived reason (candidate set and classes C/D; null if the document is NOT in the S4b pending list, which can never be re-run), the dry-run outcome and whether the dead journal under the key is Reversed (not Cancelled). Every parameter is required: there is no fail-open default (review L-1).</summary>
public sealed record RecoveryProbe(string? DerivedReason, RecoveryDryRunKind DryRun, string? DryRunCode, bool KeyJournalReversed);

/// <summary>The classification. <see cref="Code"/> is the stable recovery code (null for Rerun); <see cref="ReportedReason"/> is the effect's own reason (Pending or refusal code) or the derived reason, for display (design Q8).</summary>
public sealed record RecoveryClassification(RecoveryClass Class, RecoveryOperation Operation, string? Code, string? ReportedReason);

/// <summary>
/// The PURE recovery classifier (S4d-8 R1, INERT: nothing calls it before R2). The class comes from the DRY RUN, not from the derived reason (review M-3), except for classes C and D which the derived state alone determines.
/// Exhaustive by construction: every code of <see cref="CommercialAccountingPendingReasons.All"/> and every effect code is mapped or the result is <see cref="RecoveryCodes.Unclassified"/> (fail closed). No database, clock or randomness.
/// </summary>
public static class RecoveryClassifier
{
    // Copies of the revenue planner Pending codes: the planner stays unreferenced by other production files (its inertness test), so the values are repeated here.
    private static class Planner
    {
        public const string ResidualNegative = "accounting_residual_negative";
        public const string TaxNotSupported = "accounting_tax_not_supported";
        public const string CurrencyNotSupported = "accounting_currency_not_supported";
        public const string ConfigurationInvalid = "accounting_configuration_invalid";
        public const string EventExceedsDocument = "accounting_event_exceeds_document";
        public const string EventEmpty = "accounting_event_empty";
    }

    // Copies of the fiscal period gate codes (FiscalModel PostingPeriodCheck), pinned by a test.
    private static class Period
    {
        public const string None = "no_fiscal_period";
        public const string FinalClosed = "fiscal_period_final_closed";
        public const string SoftClosed = "fiscal_period_soft_closed";
    }

    private static readonly HashSet<string> ClassA = new(StringComparer.Ordinal)
    {
        CommercialAccountingPendingReasons.ConfigurationMissing, CommercialAccountingPendingReasons.TriggerUnresolved, CommercialAccountingPendingReasons.PeriodClosed,
        CommercialAccountingPendingReasons.PeriodMissing, CommercialAccountingPendingReasons.EffectMissing,
    };
    private static readonly HashSet<string> ClassB = new(StringComparer.Ordinal) { CommercialAccountingEffectCodes.SnapshotNotRepresentable, Planner.ResidualNegative };
    private static readonly HashSet<string> ClassD = new(StringComparer.Ordinal)
    {
        CommercialAccountingPendingReasons.CogsInconsistent, CommercialAccountingPendingReasons.UnbilledInconsistent, CommercialAccountingPendingReasons.RecordJournalConflict, CommercialAccountingPendingReasons.JournalWithoutRecord,
    };
    /// <summary>Class E: the other Pending codes of the effect source (judge pendings and the remaining planner refusals), enumerated, never guessed.</summary>
    private static readonly HashSet<string> ClassE = CommercialEffectReasons.Pendings.Concat(
    [
        Planner.TaxNotSupported, Planner.CurrencyNotSupported, Planner.ConfigurationInvalid,
        Planner.EventExceedsDocument, Planner.EventEmpty,
    ]).Where(c => !ClassA.Contains(c)).ToHashSet(StringComparer.Ordinal);
    /// <summary>The refusals the effect can return (they roll back with their code).</summary>
    private static readonly HashSet<string> EffectRefusals = CommercialEffectReasons.Refusals.Concat([CommercialAccountingEffectCodes.AmountOutOfRange, CommercialAccountingEffectCodes.EffectInconsistent]).ToHashSet(StringComparer.Ordinal);

    /// <summary>Every code the classifier maps, for the exhaustiveness tests.</summary>
    public static IReadOnlyCollection<string> KnownCodes { get; } = [.. ClassA, .. ClassB, .. ClassD, .. ClassE, .. EffectRefusals, CommercialAccountingEffectCodes.ZeroValueEvent,
        CommercialAccountingPendingReasons.EffectPending, CommercialAccountingPendingReasons.EffectFailed];

    private static RecoveryClassification Unclassified(string? reported) => new(RecoveryClass.Unclassified, RecoveryOperation.Unclassified, RecoveryCodes.Unclassified, reported);

    public static RecoveryClassification Classify(RecoveryProbe probe)
    {
        ArgumentNullException.ThrowIfNull(probe);
        if (!Enum.IsDefined(probe.DryRun)) throw new ArgumentOutOfRangeException(nameof(probe), probe.DryRun, "Unknown dry-run kind.");
        var derived = probe.DerivedReason;
        // classes C and D are decided by the derived state alone (a derived reason that is not in the S4b set is unclassified, never silently ignored)
        if (derived is not null)
        {
            if (derived.Length == 0 || !CommercialAccountingPendingReasons.All.Contains(derived)) return Unclassified(derived);
            if (ClassD.Contains(derived)) return new(RecoveryClass.D, RecoveryOperation.Inconsistent, RecoveryCodes.Inconsistent, derived);
            if (derived == CommercialAccountingPendingReasons.EffectPending) return new(RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, derived);   // Draft or awaiting approval: the journal workflow posts it
            if (derived == CommercialAccountingPendingReasons.EffectFailed && probe.KeyJournalReversed) return new(RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, derived);   // Reversed keeps the key (D-327); the owner rule Q3 is open: fail closed
        }
        switch (probe.DryRun)
        {
            case RecoveryDryRunKind.NoEffect: return new(RecoveryClassOf(derived), RecoveryOperation.EffectNotRegistered, RecoveryCodes.EffectNotRegistered, derived);
            case RecoveryDryRunKind.AlreadyExists: return new(RecoveryClassOf(derived), RecoveryOperation.AlreadySatisfied, RecoveryCodes.AlreadySatisfied, derived);
            case RecoveryDryRunKind.WouldPost:
                // the ONLY write-allowing outcome (review M-1): a Rerun needs a derived class A reason, or a Cancelled (not Reversed, handled above) failed journal; a document absent from the S4b pending list is never re-run.
                // Limitation (review L-4): the earlier cause (class E or B0) that held the document is not kept once the dry run would post; the derived reason is reported.
                if (derived == CommercialAccountingPendingReasons.EffectFailed) return new(RecoveryClass.C, RecoveryOperation.Rerun, null, derived);
                return derived is not null && ClassA.Contains(derived) ? new(RecoveryClass.A, RecoveryOperation.Rerun, null, derived) : Unclassified(derived);
            case RecoveryDryRunKind.Refused:
                // the effect repeats the period gate and REFUSES with the period codes; at recovery a missing or closed period is Pending class A (design section 9, invariant 5), never a refusal (review M-2).
                // Journal-service abort codes (the effect relays them as refusals) stay unclassified on purpose: they are not enumerated and are never treated as recoverable.
                if (probe.DryRunCode is Period.None) return ClassifyPending(CommercialAccountingPendingReasons.PeriodMissing);
                if (probe.DryRunCode is Period.FinalClosed or Period.SoftClosed) return ClassifyPending(CommercialAccountingPendingReasons.PeriodClosed);
                return !string.IsNullOrEmpty(probe.DryRunCode) && EffectRefusals.Contains(probe.DryRunCode)
                    ? new(RecoveryClassOf(derived), RecoveryOperation.RefusedByEffect, probe.DryRunCode, probe.DryRunCode)
                    : Unclassified(probe.DryRunCode);
            case RecoveryDryRunKind.Pending: return ClassifyPending(probe.DryRunCode);
            default:   // NotRun: a candidate with no dry run cannot be classified beyond C and D
                return Unclassified(derived);
        }
    }

    private static RecoveryClass RecoveryClassOf(string? derived) => derived == CommercialAccountingPendingReasons.EffectFailed ? RecoveryClass.C : RecoveryClass.A;

    private static RecoveryClassification ClassifyPending(string? code)
    {
        if (string.IsNullOrEmpty(code)) return Unclassified(code);
        if (ClassA.Contains(code)) return new(RecoveryClass.A, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, code);
        if (ClassB.Contains(code)) return new(RecoveryClass.B, RecoveryOperation.RequiresResolution, RecoveryCodes.RequiresResolution, code);
        if (code == CommercialAccountingEffectCodes.ZeroValueEvent) return new(RecoveryClass.B0, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, code);   // slice 5b record API is not designed for an approved document
        if (ClassE.Contains(code)) return new(RecoveryClass.E, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, code);
        return Unclassified(code);
    }
}
