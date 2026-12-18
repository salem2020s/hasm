using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Approvals;

/// <summary>How one route or administrative command relates to the independent-approval framework (plan section 7, finding H2). Every route and command must be classified; the inventory tests fail for an unclassified one.</summary>
public enum RouteClass
{
    /// <summary>Changes who is privileged and may do so ONLY with an Approved request of the framework, consumed in the operation's transaction.</summary>
    Routed,
    /// <summary>Removed: the privilege-granting input is refused (never accepted).</summary>
    Removed,
    /// <summary>The initial administrator: allowed only while no identity administrator exists (re-checked in the transaction).</summary>
    Bootstrap,
    /// <summary>The DR custodian-quorum first grant: refuses until S7.</summary>
    FirstGrantFailClosed,
    /// <summary>Gives no privilege (a read, a revocation, a database-account grant, a backup, audit or key command, an ordinary role).</summary>
    NotPrivilegeGranting,
    /// <summary>Privilege-granting and NOT yet routed; each entry is explicit with its owner question, pinned by a test, and may only shrink (plan OQ-2).</summary>
    PendingRoute,
}

public sealed record RouteRule(RouteClass Class, string Reason);

/// <summary>
/// The classification of EVERY administrative-tool command and of every non-GET route under <c>/api/v1/admin</c> and <c>/api/v1/access</c> (Phase 4.1 S4, plan section 7). The tool refuses an unclassified command at start-up, and
/// <c>PrivilegeRoutingTests</c> enumerates the real command table and the real endpoint data source and fails when a command or route is missing here, when a Routed command has no approval switch, or when a grant command
/// of a role that <see cref="PrivilegedAccess"/> classifies as privileged is not Routed. Adding a command or route without classifying it therefore cannot pass CI.
/// </summary>
public static class ApprovalRouting
{
    private static RouteRule Ok(string why) => new(RouteClass.NotPrivilegeGranting, why);
    private static RouteRule Routed(string why) => new(RouteClass.Routed, why);

    /// <summary>Preset role granted by each routed or grant command, for the tie to <see cref="PrivilegedAccess"/>.</summary>
    public static IReadOnlyDictionary<string, Guid> GrantedPreset { get; } = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        ["grant-company-admin"] = PresetRoles.CompanyAdministratorId,
        ["grant-fiscal-approver"] = PresetRoles.FiscalApproverId,
        ["grant-journal-approver"] = PresetRoles.JournalApproverId,
        ["grant-import-approver"] = PresetRoles.ImportApproverId,
        ["grant-cash-account-manager"] = PresetRoles.CashAccountManagerId,
        ["grant-cash-account-sensitive-viewer"] = PresetRoles.CashAccountSensitiveViewerId,
        ["grant-commercial-document-closer"] = PresetRoles.CommercialDocumentCloserId,
    };

    public static IReadOnlyDictionary<string, RouteRule> AdminCommands { get; } = new Dictionary<string, RouteRule>(StringComparer.Ordinal)
    {
        ["bootstrap-admin"] = new(RouteClass.Bootstrap, "creates the FIRST identity administrator only; refused (exit 5) once one exists, checked inside the transaction"),
        ["bootstrap-second-admin"] = new(RouteClass.Bootstrap, "OQ-9 option A: promotes the SECOND identity administrator exactly once per installation (permanent MAC marker), only while exactly one active, MFA-enrolled administrator exists and its TOTP is proven; the target becomes EnrolmentRequired; offline tool only"),
        ["approval-request"] = Ok("files a request as a named, MFA-proven identity administrator; grants nothing (the grant command consumes the Approved request)"),
        ["approval-approve"] = Ok("approves a request as a DIFFERENT named, MFA-proven identity administrator; grants nothing by itself"),
        ["approval-show"] = Ok("read-only: prints a stored request in readable form with its payload hash (audit 5.2 review H-1); changes nothing"),
        ["approval-request-access"] = Ok("audit 5.2 SA-01/SA-03 (D-574): files a request for a privileged API access change (role creation, permission widening, membership, assignment, MFA-policy downgrade) as a named, MFA-proven identity administrator; grants nothing (the API route consumes the Approved request)"),
        ["emergency-approval-request"] = Ok("files ONE approval request (operation emergency.create or emergency.rotate, payload bound to the login or the account) as the named MFA-verified administrator; grants nothing and changes nothing else: inert until a DIFFERENT administrator approves it and the emergency command consumes it (Phase 4.1 S6b)"),
        ["emergency-create"] = Ok("creates THE one emergency account (Phase 4.1 S6b): Disabled, never an administrator, no role, fixed allow-list (EmergencyAccessPolicy), refuses a second one; consumes an Approved emergency.create request (--approval) or a DR token; prints the generated credentials once to the operator; offline tool only"),
        ["emergency-activate"] = Ok("opens a bounded (1-120 minute) window of the emergency account: Q ONLY (DR token, --token); fails closed (dr_verifier_unavailable) until the owner-gated S7 stores exist; grants no role and no approval right (Phase 4.1 S6b)"),
        ["emergency-deactivate"] = Ok("removes access: disables the emergency account, revokes every session and rotates its credentials (operator on the host; also used by --expired); grants nothing (Phase 4.1 S6b)"),
        ["emergency-rotate"] = Ok("re-seals the emergency account's credentials while it is Disabled: consumes an Approved emergency.rotate request (--approval) or a DR token; grants nothing (Phase 4.1 S6b)"),
        ["mfa-dr-reset"] = Ok("DR custodian-quorum reset of ONE user's second factor (Q, --token): fails closed (dr_verifier_unavailable) until the owner-gated S7 stores exist; never yields a session and never disables MFA: the target becomes EnrolmentRequired with a one-time enrolment code (Phase 4.1 S7b)"),
        ["grant-first-approver"] = new(RouteClass.FirstGrantFailClosed, "DR quorum first grant (D-105): refuses until the S7 verifier exists; no switch"),
        ["grant-company-admin"] = Routed("Company Administrator preset: privileged (PrivilegedAccess.IsPrivilegedRole); with --approval the approved path, WITHOUT it only the D-536 genuine initial provisioning bootstrap (once per company, permanent marker, refuses after any administrator history)"),
        ["grant-fiscal-approver"] = Routed("Fiscal Approver preset: approve action is privileged"),
        ["grant-journal-approver"] = Routed("Journal Approver preset: approve action is privileged"),
        ["grant-import-approver"] = Routed("Import Approver preset: approve action is privileged"),
        ["grant-cash-account-manager"] = Routed("Cash Account Manager preset: PRIVILEGED (D-158)"),
        ["grant-cash-account-sensitive-viewer"] = Routed("Cash Account Sensitive Viewer preset: PRIVILEGED (D-155, D-158)"),
        ["grant-preset"] = Routed("Preview 18 (D-677 L-1) generic scoped preset grant: every PRIVILEGED assignable preset needs --approval of an Approved approval-request-preset request bound to company, role, user and scope (refused without it by the tool AND by AccessService.GrantPresetScopedOfflineAsync); an ordinary preset (OfflinePresetGrants, PrivilegedAccess.IsPrivilegedRole) is granted directly"),
        ["revoke-preset"] = Ok("removes one scoped preset assignment; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, same rule as the other offline revocations)"),
        ["approval-request-preset"] = Ok("files a role-grant request bound to company, preset, user and scope as a named, MFA-proven identity administrator; grants nothing (grant-preset consumes the Approved request)"),
        ["grant-commercial-document-closer"] = Ok("Commercial Document Closer preset is NOT privileged (D-254); tied to PrivilegedAccess by a test, so a classification drift fails"),
        ["revoke-fiscal-approver"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"), ["revoke-journal-approver"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"), ["revoke-import-approver"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"),
        ["revoke-cash-account-manager"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"), ["revoke-cash-account-sensitive-viewer"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"), ["revoke-commercial-document-closer"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"),
        ["grant-system-runtime"] = Ok("database privileges of the API runtime ACCOUNT (reviewed catalog), not a user privilege"),
        ["grant-company-runtime"] = Ok("database privileges of the API runtime ACCOUNT, not a user privilege"),
        ["init-system-db"] = Ok("schema migration"), ["register-company"] = Ok("registry row, no user privilege"), ["provision-company"] = Ok("schema migration"), ["migrate-companies"] = Ok("schema migration"),
        ["identity-tag"] = Ok("tags existing rows; changes no privilege (the reviewed form only, bound to the report hash, administrators never tagged)"), ["identity-audit-report"] = Ok("read-only report"),
        ["identity-verify"] = Ok("read-only key usage report"), ["identity-retag"] = Ok("re-signs user rows from a previous accepted key to the active key; changes no field and no privilege"),
        ["tracking-precheck"] = Ok("read-only"), ["acknowledge-tracking-quantity-only"] = Ok("company setting, no user privilege"), ["activate-tracking"] = Ok("company setting, no user privilege"),
        ["audit-keygen"] = Ok("key generation"), ["encryption-keygen"] = Ok("key generation"), ["audit-verify"] = Ok("read-only"), ["audit-readiness"] = Ok("read-only"), ["audit-anchor"] = Ok("audit anchoring"),
        ["layout-check"] = Ok("read-only installer layout validation (Phase 4.5 E4 S1)"),
        ["support-bundle"] = Ok("writes one NEW encrypted diagnostics file; no database, no company data, no privilege (Phase 4.6 S5; audit of bundle creation and the 4.1 independent approval are NOT delivered, tracked as TR-4.6-BUNDLE-AUDIT-APPROVAL in docs/PHASE-4.6.md)"),
        ["key-rotation-check"] = Ok("read-only dry run: lists key ids and ages, prints no key material, creates and changes nothing (Phase 4.6 S7)"),
        ["audit-export"] = Ok("read-only: READ ONLY snapshot of one audit stream written to one NEW owner-only file, never overwrites; grants no privilege (Phase 4.6 S3b; routing export/copy through the 4.1 independent approval is an owner-reserved option NOT applied, docs/PHASE-4.6.md)"),
        ["audit-export-verify"] = Ok("read-only offline verification of an export file; no database, creates and changes nothing, no privilege (Phase 4.6 S3b)"),
        ["audit-copy"] = Ok("copies a verified export to one NEW file and sidecar, never overwrites, never deletes the source; no database, no privilege (Phase 4.6 S4)"),
        ["audit-retention-report"] = Ok("read-only report; no deletion exists (4.6-Q1 open, Phase 4.6 S4)"),
        ["audit-retention-preview"] = Ok("read-only preview of what a policy WOULD remove; nothing is deleted and no deletion exists (4.6-Q1 open, Phase 4.6 S4)"),
        ["update-status"] = Ok("read-only: prints the state of the update journal (codes and counts only); creates and changes nothing (Phase 4.4, LW-M1)"),
        ["update-apply"] = Ok("MUTATING (installation files, active-version pointer, update journal, database copies, runtime-role NOLOGIN window, database renames on rollback) but grants no user privilege. With ports (UpdateDatabasePorts) it is gated IN-PROCESS before any change by the D-232 (Q2) named MFA-verified administrator (--operator) AND an independent Approved request of operation update.apply (--approval, UpdateApprovalGate, single use, payload bound to the package digest and platform); it refuses update_apply_not_wired without ports. Not Routed in this table because it grants no role (RoutedCommands is the grant set)"),
        ["update-rollback"] = Ok("MUTATING (compensates a started update before the point of no return; refuses after it with rollback_not_offered, D-176) but grants no user privilege; restores the previous state by rename and role attributes from the journal, so it needs no new approval: it only undoes an approved update; refuses update_apply_not_wired without ports"),
        ["update-health"] = Ok("read-only health probe of this binary (CLOUD-OPS-1 C10, D-175 step 8): validates the configuration and opens the system database; writes and changes nothing"),
        ["update-resume"] = Ok("MUTATING (forward resume of an update that failed after the point of no return, D-176; refuses every other journal state with a stable code) but grants no user privilege; acts only from the journal, needs no new approval"),
        ["update-commit"] = Ok("MUTATING (records the commit of an Applied update and installs the successor trust list atomically) by the named MFA-verified administrator; grants no user privilege"),
        ["update-release"] = Ok("MUTATING (drops only this update's marked pre-update copies, removes its own marker, archives the journal by rename, never deletes retained evidence) by the named MFA-verified administrator; grants no user privilege"),
        ["migrate-database"] = Ok("MUTATING only a disposable trial copy of an update (CLOUD-OPS-1 C07, D-173 check 4): runs the approved migration scripts on a database named exactly hupdt + update id + digest that carries THIS update's ownership mark; refuses every other name before connecting; grants no user privilege and never touches a live database"),
        ["update-approval-request"] = Ok("files ONE approval request (operation update.apply, payload bound to a package digest and platform) as the named MFA-verified administrator; changes nothing else and grants no privilege: the request is inert until a DIFFERENT administrator approves it and update-apply consumes it (Phase 4.4 CT-1, D-232)"),
        ["update-verify"] = Ok("read-only verifier"), ["update-preflight"] = Ok("read-only: verifies the package, then only reads the live migration journals; changes nothing"), ["postgres-preflight"] = Ok("read-only"),
        ["backup-company"] = Ok("backup"), ["trial-restore-company"] = Ok("trial restore into a disposable database"), ["backup-recovery-test"] = Ok("backup verification"), ["drop-trial-restore"] = Ok("removes a disposable database"),
        ["backup-recovery-keygen"] = Ok("key generation"), ["backup-run"] = Ok("backup"), ["backup-replicate"] = Ok("backup copy"), ["backup-replica-verify"] = Ok("backup verification"),
        ["backup-signing-keygen"] = Ok("key generation"), ["backup-keys"] = Ok("key export"), ["backup-retention-plan"] = Ok("backup retention"), ["backup-retention-apply"] = Ok("backup retention"),
        ["restore-cutover-request"] = Ok("CLOSED (CUTOVER-ACT): refuses restore_cutover_unavailable and audits 2027; reads and changes nothing and grants no privilege. When activated it files a restore.execute request that a DIFFERENT administrator must approve (D-144)"),
        ["restore-cutover-execute"] = Ok("CLOSED (CUTOVER-ACT): refuses restore_cutover_unavailable and audits 2027; changes nothing. When activated it consumes an Approved restore.execute request (single use, D-144)"),
        ["restore-cutover-resume"] = Ok("CLOSED (CUTOVER-ACT): refuses restore_cutover_unavailable and audits 2027; changes nothing"),
        ["backup-destination-retire-request"] = Ok("CLOSED (S8d-3): refuses destination_retirement_unavailable and audits 2046; changes nothing. Its approval operation does not exist yet (needs the S4 authorization rows)"),
        ["backup-destination-retire-approve"] = Ok("CLOSED (S8d-3): refuses destination_retirement_unavailable and audits 2046; approves nothing"),
        ["backup-destination-attest"] = Ok("CLOSED (S8d-3): refuses attestation_unavailable and audits 2046; records nothing (an attestation never counts as protection, D-264)"),
        ["backup-destination-attest-revoke"] = Ok("CLOSED (S8d-3): refuses attestation_unavailable and audits 2046; changes nothing"),
        ["backup-destination-confirm-independence"] = Ok("CLOSED (S8d-3): refuses independence_confirmation_unavailable and audits 2046; records nothing (D-265)"),
        ["backup-hold-place"] = Ok("backup retention"), ["backup-hold-list"] = Ok("read-only"), ["encryption-key-retirement-report"] = Ok("read-only report"), ["backup-status"] = Ok("read-only"), ["backup-retention-preview"] = Ok("read-only"),
    };

    private const string ApiRouted = "ROUTED (audit 5.2 SA-01, owner option A, D-574): when the change is privileged by AccessChangeApprovals (PrivilegedAccess, D-096, fail closed) the service consumes an Approved request bound to company, executor and the exact change, in the change's own transaction (single use; the executor is neither the approver nor the target); plus actor-holds-every-permission and a fresh second factor (SA-02)";

    public static IReadOnlyDictionary<string, RouteRule> ApiRoutes { get; } = new Dictionary<string, RouteRule>(StringComparer.OrdinalIgnoreCase)
    {
        ["POST /api/v1/admin/users"] = new(RouteClass.Removed, "isIdentityAdministrator = true is refused (403 admin_approval_required): an administrator comes only from bootstrap-admin; promoting or creating one through an approved request has NO consumer yet (slice S4b, plan OQ-8)"),
        ["POST /api/v1/admin/users/{id:guid}/state"] = Routed("re-activating an identity administrator restores central privilege: refused 409 admin_approval_required until S4b adds the request id (the store consumes an Approved request in its transaction); every other state change reduces privilege"),
        ["POST /api/v1/admin/parties/proposals/{id:guid}/approve"] = Ok("shared party registry decision, no user privilege"),
        ["POST /api/v1/admin/parties/proposals/{id:guid}/reject"] = Ok("shared party registry decision, no user privilege"),
        ["POST /api/v1/access/roles"] = Routed(ApiRouted + "; privileged when the new role holds any privileged permission"),
        ["PUT /api/v1/access/roles/{id:guid}/permissions"] = Routed(ApiRouted + "; privileged when a privileged permission is ADDED (it widens every holder); an approver who holds the role may not approve"),
        ["POST /api/v1/access/roles/{id:guid}/deactivate"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"),
        ["POST /api/v1/access/members"] = Routed(ApiRouted + "; membership alone grants no permission, so it is privileged exactly when the (re-)granted membership makes a still-unrevoked privileged assignment of the user effective again"),
        ["DELETE /api/v1/access/members/{userId:guid}"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"),
        ["POST /api/v1/access/assignments"] = Routed(ApiRouted + "; privileged when the role is privileged (PrivilegedAccess.IsPrivilegedRole)"),
        ["DELETE /api/v1/access/assignments/{id:guid}"] = Ok("removes a privilege; a revocation that would remove the user's MFA-policy coverage needs --approval of an Approved mfa-coverage-offline-removal request (D-596 M-3, review 2 G-1), checked inside the service"),
        // the other mutating routes of the two endpoint classes that reach the identity and access services (review M-1): authentication and session routes, none of which changes anyone's privilege
        ["POST /api/v1/auth/login"] = Ok("authentication"), ["POST /api/v1/auth/logout"] = Ok("ends the caller's own session"), ["POST /api/v1/auth/change-password"] = Ok("the caller's own password"),
        ["POST /api/v1/auth/mfa/verify"] = Ok("second factor of a login"), ["POST /api/v1/auth/mfa/step-up"] = Ok("second factor of the current session"),
        ["POST /api/v1/auth/mfa/enrol/begin"] = Ok("the caller's own enrolment"), ["POST /api/v1/auth/mfa/enrol/confirm"] = Ok("the caller's own enrolment"),
        ["POST /api/v1/session/company"] = Ok("selects a company the caller is already a member of"), ["DELETE /api/v1/session/company"] = Ok("clears the selection"),
        ["PUT /api/v1/access/mfa-policy"] = Routed("company MFA policy (audit 5.2 SA-03, owner option A, D-574): the route accepts raises AND downgrades. A raise is direct (access.mfapolicy.update, fresh MFA, caller enrolled); a DOWNGRADE (all to roles/off, roles to off, or removing a covered role) consumes an Approved request bound to company, executor, starting revision and new policy, in the change's transaction"),
    };

    /// <summary>The route keys that are PendingRoute: pinned by a test (the set can only shrink, never grow, without an explicit decision).</summary>
    public static IReadOnlyList<string> PendingRoutes => [.. ApiRoutes.Where(r => r.Value.Class == RouteClass.PendingRoute).Select(r => r.Key).Order(StringComparer.Ordinal)];

    /// <summary>Commands that must carry <c>--approval &lt;request id&gt;</c>.</summary>
    public static IReadOnlyList<string> RoutedCommands => [.. AdminCommands.Where(c => c.Value.Class == RouteClass.Routed).Select(c => c.Key).Order(StringComparer.Ordinal)];
}
