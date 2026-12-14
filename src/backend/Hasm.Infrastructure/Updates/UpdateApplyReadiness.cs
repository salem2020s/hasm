namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The fail-closed readiness gate of the wired <c>update-apply</c> / <c>update-rollback</c> (review M-4 of CT-1). The code ships INERT: <c>Hasm__Update__ApplyEnabled=true</c> is REFUSED with <c>update_apply_prerequisites_unbuilt</c> while this list is non-empty,
/// so the switch cannot activate a half-delivered apply. An item leaves the list only in the change that builds it (and its tests); <c>docs/PHASE-4.4.md</c> describes each one. Nothing here is an accounting rule.
/// </summary>
public static class UpdateApplyReadiness
{
    public const string Refusal = "update_apply_prerequisites_unbuilt";
    public const string SwitchName = "Hasm:Update:ApplyEnabled";

    /// <summary>Stable names of the D-173/D-175/D-176 parts that are NOT built yet.</summary>
    public static IReadOnlyList<string> UnbuiltPrerequisites { get; } =
    [
        "trial_migration_on_copies",                 // D-173 preflight check 4 (and the check 6 before/after role comparison)
        "preflight_rerun_at_apply",                  // D-175 step 1: checks 1-3 and 5-7 again inside the apply
        "run_retention_restore_provisioning_locks",  // D-175 step 2: the backup run, retention, restore and provisioning locks held for the window
        "update_open_marker_in_other_commands",      // only update-apply and update-rollback check the marker; grant-company-runtime, provision-company, register-company, approvals, backups are not stopped
        "full_health_check",                         // D-175 step 8: schema gate, catalog privilege proof, audit-verify heads, key ids, new-binary health mode (only the migration-name comparison exists)
        "forward_resume_command",                    // after a failure in reopen or an ambiguous stop in the point of no return the roles stay NOLOGIN and no command resumes forward
        "rollback_failure_audit",                    // no audit event when a rollback itself fails (rollback_grants_failed)
        "runtime_grants_after_migration",            // the privilege part of grant-company-runtime / grant-system-runtime needs a no-LOGIN mode; tables added by an update are not granted to the runtime roles
        "update_commit_and_release",                 // update-commit (trust-list hook) and update-release (journal archive, marker removal, copies release)
    ];

    /// <summary>Whether the real ports may be wired for the given switch value: only the exact text <c>true</c> asks for it, and the request is refused while a prerequisite is unbuilt.</summary>
    public static (bool Wire, string? RefusalCode) Decide(string? switchValue)
    {
        if (!string.Equals(switchValue, "true", StringComparison.Ordinal)) return (false, null);
        return UnbuiltPrerequisites.Count > 0 ? (false, Refusal) : (true, null);
    }
}
