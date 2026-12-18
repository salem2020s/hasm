using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Diagnostics;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Security;
using Hasm.Infrastructure.Updates;
using Hasm.Infrastructure.SystemDatabase;
using Microsoft.Extensions.Configuration;
using Npgsql;

//   Hasm.Admin tracking-precheck <company-id>  /  acknowledge-tracking-quantity-only <company-id> --by <person> --reason <text>  (OQ-3 (b), D-488: the audited quantity-only acknowledgement that activation requires)  /  activate-tracking <company-id> --reason <text>  (Phase 3.8C S2f: the CQ-15 pre-check list; audited, fail-closed activation of tracked-item posting; owner connection)
// Explicit administrative tool. Never started by the API; uses the privileged database account.
// Usage:
//   Hasm.Admin init-system-db [--allow-superuser-for-development]  (also provision-company and migrate-companies: these three refuse a PostgreSQL superuser account unless the switch is given; development and tests only; logged)
//   Hasm.Admin postgres-preflight [--lang en|ar]  (READ-ONLY check of an existing PostgreSQL server, Phase 4.5 E3: configuration, reachability, version, TLS, admin privileges, system database state; changes nothing; exit 0 = ready, 3 = settings invalid, 1 = another check failed)
//   Hasm.Admin grant-company-admin <login> <company-id>  (D-536 OQ-8: WITHOUT --approval, the GENUINE INITIAL PROVISIONING bootstrap of a company: allowed once, only for a company with no Company Administrator history and no consumed permanent marker; afterwards exit 9 and only --approval works)
//   Hasm.Admin grant-company-admin|grant-fiscal-approver|grant-journal-approver|grant-import-approver|grant-cash-account-manager|grant-cash-account-sensitive-viewer <login> <company-id> --approval <request-id>  (Phase 4.1 S4, H2: these grants of a PRIVILEGED role need an Approved request of the independent-approval framework, consumed in the grant's own transaction; without --approval the command refuses, exit 9; a request is created and approved by two different MFA-verified administrators, S4b)
//   Hasm.Admin bootstrap-second-admin <target-login> --operator <first-administrator-login>  (OQ-9 option A: OFFLINE-ONLY, ONCE per installation (permanent marker), only while exactly one identity administrator exists; the operator proves the first administrator's second factor (HASM_BOOTSTRAP_OPERATOR_MFA_CODE or a hidden prompt, never an argument); the target becomes an administrator with MFA ENROLMENT REQUIRED and receives a one-time enrolment code shown once; audited 1352/1353; exit 9 when already consumed or not exactly one administrator)
//   Hasm.Admin approval-request <login> <company-id> --role <key> --operator <administrator-login>  (Phase 4.1 S4a, D-099: files a role.grant.sensitive request as the NAMED identity administrator, whose TOTP the operator supplies in HASM_OPERATOR_MFA_CODE or a hidden prompt; prints the request id)
//   Hasm.Admin approval-request-access <role-create|role-permissions|membership|role-assignment|mfa-policy-downgrade|mfa-coverage-removal|mfa-coverage-membership-removal|mfa-coverage-offline-removal|user-reactivation> <company-id> --executor <login> [kind options] --operator <administrator-login>  (audit 5.2 SA-01/SA-03, D-574, D-596; user-reactivation takes the USER login instead of a company id and --companies <id,id,...>: files a request for a PRIVILEGED API access change; the named executor then performs exactly that change through the API with approvalRequestId; options: AccessApprovalRequestSpec)
//   Hasm.Admin approval-show <request-id>  (read-only: prints the request in readable form with its payload hash; changes nothing)
//   Hasm.Admin grant-preset|revoke-preset <login> <company-id> --preset <key> [--branch <id> | --warehouse <id>] [--approval <request-id>]  (Preview 18, D-677 L-1: offline SCOPED assignment of an operational preset at its own scope kind; privileged presets need an Approved approval-request-preset request)
//   Hasm.Admin approval-request-preset <login> <company-id> --preset <key> [--branch <id> | --warehouse <id>] --operator <administrator-login>  (files the role-grant request bound to company, role, user and scope)
//   Hasm.Admin approval-approve <request-id> --operator <administrator-login> [--confirm-hash <payload hash or prefix of 16+ hex characters>]  (shows the request first and requires the approver to re-type its payload hash, review H-1; approves a request as a DIFFERENT, MFA-enrolled identity administrator; the framework refuses the requester, the target and a non-eligible person; the grant command then consumes it with --approval)
//   Hasm.Admin grant-first-approver <login> <company-id> --token <file>  (Phase 4.1 S4, D-105: the DR custodian-quorum first grant; REFUSES in every case until the S7 verifier exists; audited; exit 1)
//   Hasm.Admin emergency-approval-request create <login> --operator <administrator-login> | emergency-approval-request rotate --operator <administrator-login>  (Phase 4.1 S6b: files the emergency.create / emergency.rotate request as the NAMED MFA-verified administrator; a DIFFERENT administrator approves it with approval-approve)
//   Hasm.Admin emergency-create <login> (--approval <request-id> | --token <file>)  (Phase 4.1 S6b: THE one emergency account: Disabled, never an administrator; the generated password goes to STDOUT and the TOTP secret to STDERR so the two custodians receive them on separate channels, shown ONCE, never stored in plaintext)
//   Hasm.Admin emergency-activate --minutes <1-120> --reason <text> --token <file>  (Phase 4.1 S6b: Q ONLY, a DR custodian-quorum token; REFUSES (dr_verifier_unavailable, exit 1, audited) until the owner-gated persistent S7 stores exist)
//   Hasm.Admin emergency-deactivate [--expired]  (Phase 4.1 S6b: the operator on the host removes access: disables the account, revokes every session, rotates the credentials (new material printed once as for create); --expired acts only when the window ended)
//   Hasm.Admin emergency-rotate (--approval <request-id> | --token <file>)  (Phase 4.1 S6b: re-seals the credentials of the Disabled emergency account, required after use and after any system restore)
//   Hasm.Admin mfa-dr-reset <login> --token <file>  (Phase 4.1 S7b: DR custodian-quorum reset of ONE user's second factor: the target becomes EnrolmentRequired with a one-time enrolment code (printed once); REFUSES (dr_verifier_unavailable) until the owner-gated persistent S7 stores exist; audited)
//   Hasm.Admin layout-check --root <data-root> [--program-root <dir>] [--service-name N] [--service-account A] [--service-account-sid S] [--acl-json <file>]  (READ-ONLY, Phase 4.5 E4 S1: validates the installer layout paths and, with a plain-data ACL snapshot, the least-privilege ACL allow-list; no OS ACL call, writes nothing; exit 0 compliant, 1 refused or non-compliant)
//   Hasm.Admin register-company              (registers a Pending company; prints its id only)
//   Hasm.Admin bootstrap-admin <login> [display name]  (creates the FIRST identity administrator; refuses if one exists)
//   Hasm.Admin provision-company <company-id> (creates + migrates its separate database; safe to repeat/resume)
//   Hasm.Admin migrate-companies [--company <id>]  (applies pending forward-only company migrations to Ready companies; per-company outcome; exit 8 on partial failure)
//   Hasm.Admin grant-company-runtime <company-id> [--rotate-credential]  (creates/updates the company's own least-privilege runtime login role and credential file; idempotent)
//   Hasm.Admin grant-system-runtime           (D-235: converges the API runtime account's privileges on the SYSTEM database to the reviewed catalog, least-privilege for the TOTP secret store; owner account; idempotent; never creates a role)
//   Hasm.Admin grant-cash-account-manager <login> <company-id> | revoke-cash-account-manager <login> <company-id>  (offline delegation of the dedicated, PRIVILEGED Cash Account Manager preset; audited; X4-PRESET-ROLE)
//   Hasm.Admin grant-cash-account-sensitive-viewer <login> <company-id> | revoke-cash-account-sensitive-viewer <login> <company-id>  (offline delegation of the dedicated, PRIVILEGED preset that may read a full bank account number; audited)
//   Hasm.Admin grant-commercial-document-closer <login> <company-id> | revoke-commercial-document-closer <login> <company-id>  (offline delegation of the dedicated short-close preset, D-201; not privileged; audited; X4-PRESET-ROLE)
//   Hasm.Admin grant-company-admin <login> <company-id>  (offline initial/recovery: membership + Company Administrator role; audited)
//   Hasm.Admin grant-import-approver <login> <company-id> | revoke-import-approver <login> <company-id>  (offline delegation of the Import Approver role: approval of imports; audited)
//   Hasm.Admin audit-keygen <key-id>          (creates a new random audit key file with owner-only permissions; never overwrites)
//   Hasm.Admin encryption-keygen <key-id>     (creates a new random master key file for the import/attachment file encryption with owner-only permissions; never overwrites; back it up SEPARATELY from the data)
//   Hasm.Admin audit-verify <system|company-id|business:company-id> [--checkpoint-dir <dir>]   (READ-ONLY integrity verification; exit 0 verified, 6 failed, 7 incomplete)
//   Hasm.Admin audit-export <system|company-id|business:company-id> --out <absolute file> [--from-seq N] [--to-seq M]  (Phase 4.6 S3b: READ-ONLY snapshot of ONE stream into a NEW owner-only export file; never overwrites; exit 0 written, 1 refused, 6 stored chain inconsistent)
//   Hasm.Admin audit-export-verify <export file> [--checkpoint-dir <dir>]  (Phase 4.6 S3b: OFFLINE verification of an export with the key ring and the checkpoint copy when available; exit 0 verified, 6 failed, 7 incomplete)
//   Hasm.Admin audit-copy <export file> --dest <absolute dir> [--allow-incomplete]  (Phase 4.6 S4: verifies the export, then copies it atomically, never overwriting, with a .sha256 sidecar and a read-back check; never deletes the source; exit 0 copied, 6 failed, 7 incomplete, 1 refused)
//   Hasm.Admin audit-retention-report <system|company-id|business:company-id>  (Phase 4.6 S4: READ-ONLY age, size and per-year counts of a stream; policy is indefinite retention, deletion disabled)
//   Hasm.Admin audit-retention-preview <system|company-id|business:company-id> --keep-days N  (Phase 4.6 S4: READ-ONLY, what a policy WOULD remove; NOTHING is deleted and audit deletion is not implemented, owner question 4.6-Q1)
//   Hasm.Admin key-rotation-check [--max-age-days N]  (Phase 4.6 S7: READ-ONLY dry run; lists audit and encryption key ids, ages and status codes, never key material; exit 0 nothing due, 8 advisories, 3 configuration, 1 failure)
//   Hasm.Admin audit-readiness  (QA-01 setup-readiness gate: key + checkpoint directory usable and not writable by others, then verifies the system stream and every Ready company's access and business streams; exit 0 only when every stream is VERIFIED, 6 failed, 7 incomplete; creates NO checkpoint and NO baseline)
//   Hasm.Admin audit-anchor <system|company-id> [--establish-baseline]  (records the head of a sound stream in the checkpoint store; never changes the database)
//   Hasm.Admin backup-company <company-id> <destination-dir>  (Phase 4.3: database + attachment folder of ONE Ready company into a verified set; exit 8 when key ids are missing)
//   Hasm.Admin trial-restore-company <set-dir> <company-id> <attachment-target-dir> [--keep] [--recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--passphrase-stdin]]
//              (restores into a NEW unregistered database, runs the pre-cutover checks, drops it unless --keep; an encrypted set needs the recovery key; audited 2010; exit 0 ok, 8 warnings, 1 failed)
//   Hasm.Admin backup-recovery-test <run-dir> --recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--keys-export <dir>] [--passphrase-stdin]
//              (Phase 4.3 slice 5: verifies, decrypts and restores a whole encrypted run into disposable databases; writes recovery-test.json when passed; audited 2011; exit 0 passed, 8 passed with warnings, 1 failed)
//   Hasm.Admin drop-trial-restore <kept-file>  (drops ONLY the trial database a --keep run recorded in that owner-only file)
//   Hasm.Admin backup-run <root>  (Phase 4.3 slice 4: system database + every Ready company into <root>/<run id>/, run.json last; exit 0 ok, 8 partial, 1 failed, 4 another run in progress)
//   Hasm.Admin backup-signing-keygen  (Phase 4.3 slice 5: a new ECDSA P-256 backup signing key in Hasm__Backup__SigningKeyDirectory, owner-only, never overwrites; audited 2013)
//   Hasm.Admin backup-keys <destination-dir>  (Phase 4.3 slice 5: every key directory as ONE encrypted, signed export; signing PUBLIC keys only; audited 2012)
//   Hasm.Admin backup-retention-plan <root> [--destination <id>] [--json <file>]  (Phase 4.3 slice 6: the D-086 retention preview with every run's keep reasons; reads the databases; deletes nothing; audited 2014)
//   Hasm.Admin backup-retention-apply <root> [--destination <id>]  (Phase 4.3 slice 6: automatic deletion, INACTIVE (D-137): refuses with retention_deletion_inactive, audited 2017)
//   Hasm.Admin backup-hold-place (--run <run-id> | --company <id> [--from <date>] [--to <date>]) --reason <text>  (a backup legal hold; never released by this tool; audited 2018)
//   Hasm.Admin backup-hold-list
//   Hasm.Admin encryption-key-retirement-report <backup-root> [<backup-root> ...] [--all-backup-copies-listed] [--json <file>]
//              (D-181: which encryption master keys may be retired: none that is active, that a live attachment or import original needs, or that a run present in ANY given backup root lists;
//               read-only; retires nothing (D-080(6)); exit 0 complete, 8 incomplete (then no key is retirable), 3 configuration. Fail closed: a root that is missing, not a directory, a
//               symbolic link or without a complete, verified run is a blocker, and so is any entry of a root that is not a run folder, a .deleting-* folder or .retention (a run moved or
//               copied under another name is not read; write --json outside the roots). It reads ONLY the given roots: other destinations, copies and standalone backup-company sets are not seen, so
//               without --all-backup-copies-listed (the operator's attestation that the given roots are every place a backup is kept) the report is incomplete)
//   Hasm.Admin backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first]  (slice 8, S8b: copies every complete signed encrypted run of the primary root that a
//              destination lacks, oldest first, byte for byte into <destination>/<run>.incoming-<hex>, verifies the copy by read-back after flush, writes audit 2040 and then renames it into place;
//              2041 on a failure; --run copies or re-verifies that run; never decrypts, never deletes; exit like backup-run: the worst of the replication result and the destinations' status, 1 > 8 > 0;
//              4 destination busy, 3 invalid or unsafe destination configuration)
//   Hasm.Admin backup-replica-verify [--destination <id>] [--all]  (slice 8, S8c: re-verifies copies already published, each alone against its own SIGNED ciphertext inventory (no primary, never decrypts);
//              by default the newest copy, the newest copy of every company and the copies a legal hold or retention pin names; --all every run folder; a copy that verifies writes 2040 reverified=true, one that
//              does not writes 2042 (once) and is left exactly as it is; exit 0 all verified, 1 a copy corrupt or a destination unreadable, 3 invalid destination configuration, 4 destination busy)
//   Hasm.Admin backup-status <root> [--max-age-hours N]  (READ-ONLY; no database unless backup destinations are configured, then the system audit stream is read in a READ ONLY transaction (S8c): newest complete run; exit 0 ok, 8 partial or missed runs, 1 failed, missing or stale;
//              slice 8: with Hasm__Backup__Destinations configured, also each destination's contribution and the OVERALL status, combined 1 > 8 > 0 (D-186); on a destination folder its root status only)
//   Hasm.Admin backup-retention-preview <root> --keep-last N [--keep-days D]  (READ-ONLY, no database: lists the runs a policy WOULD remove; deletes nothing)
//   Hasm.Admin update-status --state-dir <abs> | update-apply <package.hup> --trust <file> --state-dir <abs> --install-dir <abs> --platform <p> [--installed-version V] [--operator <administrator-login> --approval <request-id> --backup-root <abs>] | update-rollback --state-dir <abs> --install-dir <abs>  (Phase 4.4 apply engine, LW-M1: update-status READ-ONLY; apply and rollback hold the exclusive state lock and refuse update_apply_not_wired until the installer phase supplies the ports; exit 0 ok, 1 refused with a stable code, 2 usage)
//   Hasm.Admin update-verify <package.hup> --trust <file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N]  (Phase 4.4 verifier, D-171 to D-173: READ-ONLY, no database, NO apply path: signature under the publisher trust before the manifest is parsed, entry digests, ZIP rules, one-way trust list, stated compatibility; exit 0 verified, 1 refused with a stable code)
// Configuration comes only from environment variables (Hasm__Database__*); see docs/DEVELOPMENT.md.
// Physical database names are never printed.

const int Ok = 0, Failed = 1, Usage = 2, BadConfig = 3, InProgress = 4, AdminExists = 5, AuditFailed = 6, AuditIncomplete = 7, PartialFailure = 8, ApprovalRequired = 9;

var command = args.Length > 0 ? args[0] : null;
Guid companyId = Guid.Empty;
AuditStream auditStream = default;
UpdateTrialAuditVerifyCommand.Parsed? trialAuditVerify = null;
string? checkpointDirOverride = null;
Guid? onlyCompany = null;
var rotateCredential = false;
Guid? approvalRequestId = null;
string? approvalConfirmHash = null;
byte[]? confirmedHashBytes = null;
AccessApprovalRequestSpec? accessRequest = null;
PresetGrantSpec? presetSpec = null;   // Preview 18: grant-preset, revoke-preset, approval-request-preset
int emergencyMinutes = 0; string? emergencyReason = null, emergencyTokenFile = null, emergencyKind = null, emergencyOperator = null; var emergencyExpiredOnly = false;
var keepTrial = false;
string? tagReportHash = null, tagDispositionsFile = null, identityOperator = null;
var maxAgeHours = 26;
string? recoveryKeyFile = null, signingTrustFile = null, signingPublicKeyFile = null, keysExportDir = null;
string? holdRun = null, holdReason = null, planJson = null;
List<string> retirementRoots = [];
var retirementScopeAttested = false;
Guid? holdCompany = null;
DateOnly? holdFrom = null, holdTo = null;
var passphraseStdin = false;
string? replicateRun = null, replicateDestination = null, retentionDestination = null;
var replicateNewestFirst = false;
var verifyAll = false;
var keepLast = 0;
string? updateTrustFile = null, updateInstallDir = null, updateDbSpaceAck = null;
string? bundleOutDir = null, bundleLogDir = null; bool bundlePassStdin = false; int keyRotationMaxAge = KeyRotationCheck.DefaultMaxActiveAgeDays;
string? layoutRoot = null, layoutProgramRoot = null, layoutServiceAccount = null, layoutAclJson = null, layoutServiceSid = null;
var layoutServiceName = "HASM";
var updateEnv = new UpdateEnvironment();
int? keepDays = null;
AuditStream? auditStreamOrNull = null; AuditExportArgs? auditExportArgs = null; AuditVerifyArgs? auditVerifyArgs = null; AuditCopyArgs? auditCopyArgs = null; AuditPreviewArgs? auditPreviewArgs = null;
// Owner decision 2026-11-22 (Q3): the migrating commands refuse a PostgreSQL superuser account. The override exists for development and tests only, is accepted by these three commands
// only (any other command that receives it fails the usage check) and is logged on every use. It is never read from configuration.
var allowSuperuserForDevelopment = false;
if (command is "init-system-db" or "provision-company" or "migrate-companies" && args.Contains(MigrationAccountPolicy.OverrideSwitch, StringComparer.Ordinal))
{
    allowSuperuserForDevelopment = true;
    args = [.. args.Where(a => !string.Equals(a, MigrationAccountPolicy.OverrideSwitch, StringComparison.Ordinal))];
}
var validUsage = command switch
{
    "init-system-db" or "register-company" or "grant-system-runtime" => args.Length == 1,
    "bootstrap-admin" => args.Length is 2 or 3,
    "bootstrap-second-admin" => args.Length == 4 && args[2] == "--operator" && !string.IsNullOrWhiteSpace(args[1]) && !string.IsNullOrWhiteSpace(args[3]),
    // D-099 named-administrator commands of the approval framework: the operator names an identity administrator and proves that person's TOTP (HASM_OPERATOR_MFA_CODE or a hidden prompt, never an argument)
    "approval-request" => args.Length == 7 && args[3] == "--role" && ApprovalRouting.RoutedCommands.Contains("grant-" + args[4]) && ApprovalRouting.GrantedPreset.ContainsKey("grant-" + args[4]) && args[5] == "--operator" && !string.IsNullOrWhiteSpace(args[1]) && !string.IsNullOrWhiteSpace(args[6])
        && Guid.TryParse(args[2], out companyId) && companyId != Guid.Empty,
    "approval-request-access" => (accessRequest = AccessApprovalRequestSpec.TryParse(args)) is not null,
    // Preview 18 (D-677 L-1): the generic SCOPED preset commands; the preset's own scope kind only, the approval is bound to the scope (PresetGrantSpec)
    "approval-request-preset" => (presetSpec = PresetGrantSpec.TryParse(args)) is not null && (companyId = presetSpec.CompanyId) != Guid.Empty,
    "grant-preset" or "revoke-preset"
        => (presetSpec = PresetGrantSpec.TryParse(args)) is not null && (companyId = presetSpec.CompanyId) != Guid.Empty && ((approvalRequestId = presetSpec.ApprovalId) is null || approvalRequestId is not null),
    // audit 5.2 review H-1: the approver sees the request and confirms its payload hash (typed at the prompt or --confirm-hash <hash or prefix of at least 16 hex characters>)
    "approval-approve" => (args.Length == 4 || (args.Length == 6 && args[4] == "--confirm-hash" && !string.IsNullOrWhiteSpace(args[5]) && (approvalConfirmHash = args[5]) is not null)) && args[2] == "--operator" && !string.IsNullOrWhiteSpace(args[3]) && Guid.TryParse(args[1], out var approveGuid) && approveGuid != Guid.Empty && (approvalRequestId = approveGuid) is not null,
    "approval-show" => args.Length == 2 && Guid.TryParse(args[1], out var showGuid) && showGuid != Guid.Empty && (approvalRequestId = showGuid) is not null,
    "identity-tag" => args.Length is 1 or 2 || (args.Length == 7 && args[1] == "--report-hash" && args[2].Length == 64 && args[2].All(Uri.IsHexDigit) && args[3] == "--dispositions" && !string.IsNullOrWhiteSpace(args[4]) && args[5] == "--operator" && !string.IsNullOrWhiteSpace(args[6]) && (tagReportHash = args[2]) is not null && (tagDispositionsFile = args[4]) is not null && (identityOperator = args[6]) is not null),
    "identity-verify" => args.Length == 1,
    "identity-retag" => args.Length == 3 && args[1] == "--operator" && !string.IsNullOrWhiteSpace(args[2]) && (identityOperator = args[2]) is not null,
    "identity-audit-report" => args.Length == 1 || (args.Length is 3 or 4 && args[1] == "--out" && !string.IsNullOrWhiteSpace(args[2]) && (args.Length == 3 || args[3] == "--overwrite")),
    "provision-company" => args.Length == 2 && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty,
    "migrate-companies" => args.Length == 1
        || (args.Length == 3 && args[1] == "--company" && Guid.TryParse(args[2], out var only) && only != Guid.Empty && (onlyCompany = only) is not null),
    "grant-company-runtime" => (args.Length == 2 || (args.Length == 3 && (rotateCredential = args[2] == "--rotate-credential")))
        && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty,
    "tracking-precheck" => args.Length == 2 && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty,
    "acknowledge-tracking-quantity-only" => args.Length == 6 && args[2] == "--by" && !string.IsNullOrWhiteSpace(args[3]) && args[4] == "--reason" && !string.IsNullOrWhiteSpace(args[5]) && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty,
    "activate-tracking" => args.Length == 4 && args[2] == "--reason" && !string.IsNullOrWhiteSpace(args[3]) && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty,
    // H2 (Phase 4.1 S4): a grant of a PRIVILEGED role takes an optional trailing --approval <request id>; without it the command refuses (exit 9) after the usual validation. Revocations and the non-privileged closer keep their old shape.
    "grant-company-admin" or "grant-fiscal-approver" or "grant-journal-approver" or "grant-import-approver" or "grant-cash-account-manager" or "grant-cash-account-sensitive-viewer"
        => (args.Length == 3 || (args.Length == 5 && args[3] == "--approval" && Guid.TryParse(args[4], out var approvalGuid) && approvalGuid != Guid.Empty && (approvalRequestId = approvalGuid) is not null))
            && Guid.TryParse(args[2], out companyId) && companyId != Guid.Empty,
    // Phase 4.1 S6b / S7b: the emergency account and the DR reset. Authorization is exactly one of --approval <id> (N + A) or --token <file> (Q); activate and mfa-dr-reset take the token only.
    "emergency-approval-request" => (args.Length == 5 && args[1] == "create" && LoginName.TryNormalize(args[2], out _) && args[3] == "--operator" && !string.IsNullOrWhiteSpace(args[4]) && (emergencyKind = "create") is not null && (emergencyOperator = args[4]) is not null)
        || (args.Length == 4 && args[1] == "rotate" && args[2] == "--operator" && !string.IsNullOrWhiteSpace(args[3]) && (emergencyKind = "rotate") is not null && (emergencyOperator = args[3]) is not null),
    "emergency-create" => args.Length == 4 && LoginName.TryNormalize(args[1], out _) && ((args[2] == "--approval" && Guid.TryParse(args[3], out var emergencyCreateGuid) && emergencyCreateGuid != Guid.Empty && (approvalRequestId = emergencyCreateGuid) is not null) || (args[2] == "--token" && !string.IsNullOrWhiteSpace(args[3]) && (emergencyTokenFile = args[3]) is not null)),
    "emergency-activate" => args.Length == 7 && args[1] == "--minutes" && int.TryParse(args[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out emergencyMinutes) && args[3] == "--reason" && !string.IsNullOrWhiteSpace(args[4]) && (emergencyReason = args[4]) is not null && args[5] == "--token" && !string.IsNullOrWhiteSpace(args[6]) && (emergencyTokenFile = args[6]) is not null,
    "emergency-deactivate" => args.Length == 1 || (args.Length == 2 && args[1] == "--expired" && (emergencyExpiredOnly = true)),
    "emergency-rotate" => args.Length == 3 && ((args[1] == "--approval" && Guid.TryParse(args[2], out var emergencyRotateGuid) && emergencyRotateGuid != Guid.Empty && (approvalRequestId = emergencyRotateGuid) is not null) || (args[1] == "--token" && !string.IsNullOrWhiteSpace(args[2]) && (emergencyTokenFile = args[2]) is not null)),
    "mfa-dr-reset" => args.Length == 4 && LoginName.TryNormalize(args[1], out _) && args[2] == "--token" && !string.IsNullOrWhiteSpace(args[3]) && (emergencyTokenFile = args[3]) is not null,
    "grant-first-approver" => args.Length == 5 && args[3] == "--token" && !string.IsNullOrWhiteSpace(args[4]) && Guid.TryParse(args[2], out companyId) && companyId != Guid.Empty,
    "revoke-fiscal-approver" or "revoke-journal-approver" or "revoke-import-approver"
        or "revoke-cash-account-manager" or "revoke-cash-account-sensitive-viewer" or "grant-commercial-document-closer" or "revoke-commercial-document-closer"
        => (args.Length == 3 || (command.StartsWith("revoke-", StringComparison.Ordinal) && args.Length == 5 && args[3] == "--approval" && Guid.TryParse(args[4], out var revokeApprovalGuid) && revokeApprovalGuid != Guid.Empty && (approvalRequestId = revokeApprovalGuid) is not null))   // D-596 M-3 (review 2, G-1): a revocation that removes the MFA-policy coverage of the user takes --approval of an Approved mfa-coverage-offline-removal request
            && Guid.TryParse(args[2], out companyId) && companyId != Guid.Empty,
    "audit-keygen" => args.Length == 2 && AuditKeyRing.IsValidKeyId(args[1]),
    "encryption-keygen" => args.Length == 2 && KekRing.IsValidKeyId(args[1]),
    "audit-verify" => (args.Length == 6 && (trialAuditVerify = UpdateTrialAuditVerifyCommand.Parse(args)) is not null && (auditStream = trialAuditVerify.Stream) == trialAuditVerify.Stream)   // CLOUD-OPS-1 C08: one stream on an owned trial copy
        || (trialAuditVerify is null && AuditStream.TryParse(args.Length > 1 ? args[1] : null, out auditStream)
            && (args.Length == 2 || (args.Length == 4 && args[2] == "--checkpoint-dir" && !string.IsNullOrWhiteSpace(checkpointDirOverride = args[3])))),
    "audit-readiness" => args.Length == 1,
    "audit-export" => (auditExportArgs = AuditCliArgs.ParseExport(args)) is not null,
    "audit-export-verify" => (auditVerifyArgs = AuditCliArgs.ParseVerify(args)) is not null,
    "audit-copy" => (auditCopyArgs = AuditCliArgs.ParseCopy(args)) is not null,
    "audit-retention-report" => (auditStreamOrNull = AuditCliArgs.ParseRetentionReport(args)) is not null,
    "audit-retention-preview" => (auditPreviewArgs = AuditCliArgs.ParsePreview(args)) is not null,
    "update-verify" => ParseUpdateVerifyArgs(allowSpaceOptions: false),
    // Phase 4.4 CT-1 (D-232): files the approval request of ONE package for ONE platform as the named MFA-verified administrator; a DIFFERENT administrator approves it (approval-approve); update-apply then consumes it (--approval)
    "update-approval-request" => args.Length == 6 && Path.IsPathFullyQualified(args[1]) && args[2] == "--platform" && Hasm.Infrastructure.Updates.UpdateApplyCommands.IsSafePlatform(args[3]) && args[4] == "--operator" && !string.IsNullOrWhiteSpace(args[5]),
    "update-health" => args.Length == 1 || UpdateCatalogProof.ParseTag(args) is not null,                                                    // CLOUD-OPS-1 C10: the new binary's read-only health mode
    "update-resume" => Hasm.Admin.Commands.UpdateResumeCommand.IsValid(args),               // CLOUD-OPS-1 C11 (REQUEST-006)
    "update-commit" => Hasm.Admin.Commands.UpdateCommitCommand.IsValid(args),               // CLOUD-OPS-1 C12 (REQUEST-007)
    "update-release" => Hasm.Admin.Commands.UpdateReleaseCommand.IsValid(args),
    "migrate-database" => UpdateTrialDatabaseCommand.IsValid(args),   // CLOUD-OPS-1 C07: the NEW tool's database-explicit mode, restricted to owned trial copies
    "update-status" or "update-apply" or "update-rollback" => Hasm.Infrastructure.Updates.UpdateApplyCommands.IsValid(args),   // Phase 4.4 (LW-M1): usage parsing lives with the logic
    "update-preflight" => ParseUpdatePreflightArgs(),
    "layout-check" => ParseLayoutCheckArgs(),
    "support-bundle" => ParseSupportBundleArgs(),
    "key-rotation-check" => args.Length == 1 || (args.Length == 3 && args[1] == "--max-age-days" && int.TryParse(args[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out keyRotationMaxAge) && keyRotationMaxAge is >= 1 and <= 3650),
    "postgres-preflight" => args.Length == 1 || (args.Length == 3 && args[1] == "--lang" && args[2] is "en" or "ar"),
    "audit-anchor" => AuditStream.TryParse(args.Length > 1 ? args[1] : null, out auditStream) && (args.Length == 2 || (args.Length == 3 && args[2] == "--establish-baseline")),
    "backup-company" => args.Length == 3 && Guid.TryParse(args[1], out companyId) && companyId != Guid.Empty && Path.IsPathFullyQualified(args[2]),
    "trial-restore-company" => args.Length >= 4 && Guid.TryParse(args[2], out companyId) && companyId != Guid.Empty && Path.IsPathFullyQualified(args[1]) && Path.IsPathFullyQualified(args[3])
        && ParseRestoreFlags(4, allowKeep: true, allowKeysExport: false),
    "backup-recovery-test" => args.Length >= 2 && Path.IsPathFullyQualified(args[1]) && ParseRestoreFlags(2, allowKeep: false, allowKeysExport: true) && recoveryKeyFile is not null,
    "drop-trial-restore" => args.Length == 2 && Path.IsPathFullyQualified(args[1]),
    "backup-recovery-keygen" => args.Length >= 2 && args.Length <= 4 && Path.IsPathFullyQualified(args[1]) && args.Skip(2).All(a => a is "--separate-passphrases" or "--passphrase-stdin") && args.Skip(2).Distinct().Count() == args.Length - 2,
    "backup-run" => args.Length == 2 && Path.IsPathFullyQualified(args[1]),
    "backup-replicate" => ParseReplicateArgs(),
    "backup-replica-verify" => ParseVerifyArgs(),
    "backup-signing-keygen" => args.Length == 1,
    "backup-keys" => args.Length == 2 && Path.IsPathFullyQualified(args[1]),
    "backup-retention-plan" => Path.IsPathFullyQualified(args.Length > 1 ? args[1] : "") && ParseRetentionPlanFlags(),
    "backup-retention-apply" => Path.IsPathFullyQualified(args.Length > 1 ? args[1] : "") && ParseRetentionApplyFlags(),
    // Owner-reserved workflows (CUTOVER-ACT, S8d-3): strictly parsed, then ALWAYS refused and audited (ClosedBackupCommands); nothing is read, filed or changed
    "restore-cutover-request" or "restore-cutover-execute" or "restore-cutover-resume" or "backup-destination-retire-request" or "backup-destination-retire-approve"
        or "backup-destination-attest" or "backup-destination-attest-revoke" or "backup-destination-confirm-independence" => ClosedBackupCommands.Parse(args, BackupAudit.Operator()) is not null,
    "backup-hold-place" => ParseHoldFlags(),
    "backup-hold-list" => args.Length == 1,
    "encryption-key-retirement-report" => ParseRetirementArgs(),
    "backup-status" => Path.IsPathFullyQualified(args.Length > 1 ? args[1] : "") && (args.Length == 2
        || (args.Length == 4 && args[2] == "--max-age-hours" && int.TryParse(args[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out maxAgeHours) && maxAgeHours is >= 1 and <= 8760)),
    "backup-retention-preview" => Path.IsPathFullyQualified(args.Length > 1 ? args[1] : "") && (args.Length is 4 or 6) && args[2] == "--keep-last"
        && int.TryParse(args[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out keepLast) && keepLast is >= 1 and <= 100000
        && (args.Length == 4 || (args[4] == "--keep-days" && int.TryParse(args[5], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var kd) && kd is >= 0 and <= 100000 && (keepDays = kd) is not null)),
    _ => false,
};
if (!validUsage)
{
    Console.Error.WriteLine("Usage: Hasm.Admin audit-export <system|company-id|business:company-id> --out <absolute file> [--from-seq N] [--to-seq M] | audit-export-verify <export file> [--checkpoint-dir <dir>] | audit-copy <export file> --dest <absolute dir> [--allow-incomplete] | audit-retention-report <stream> | audit-retention-preview <stream> --keep-days N | update-status --state-dir <abs> | update-approval-request <package.hup> --platform <p> --operator <administrator-login> | update-apply <package.hup> --trust <file> --state-dir <abs> --install-dir <abs> --platform <p> [--installed-version V] [--operator <administrator-login> --approval <request-id> --backup-root <abs>] | update-rollback --state-dir <abs> --install-dir <abs> | update-preflight <package.hup> --trust <file> [same stated facts as update-verify] [--install-dir <absolute dir>] [--db-space-ack <text>] | update-verify <package.hup> --trust <file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N] | key-rotation-check [--max-age-days N] | support-bundle --out <dir> [--log-dir <dir>] [--passphrase-stdin] | layout-check --root <data-root> [--program-root <dir>] [--service-name N] [--service-account A] [--service-account-sid S] [--acl-json <file>] | init-system-db | postgres-preflight [--lang en|ar] | register-company | migrate-companies [--company <id>] | grant-company-runtime <company-id> [--rotate-credential] | grant-system-runtime | bootstrap-admin <login> [display name] | bootstrap-second-admin <target-login> --operator <first-administrator-login> | approval-request <login> <company-id> --role <company-admin|fiscal-approver|journal-approver|import-approver|cash-account-manager|cash-account-sensitive-viewer> --operator <administrator-login> | approval-request-access <role-create|role-permissions|membership|role-assignment|mfa-policy-downgrade|mfa-coverage-removal|mfa-coverage-membership-removal|mfa-coverage-offline-removal|user-reactivation> <company-id> --executor <login> [kind options; mfa-coverage-offline-removal takes --user --role and NO --executor] --operator <administrator-login> | approval-show <request-id> | approval-approve <request-id> --operator <administrator-login> [--confirm-hash <hash>] | identity-audit-report [--out <file> [--overwrite]] | identity-tag --report-hash <hash of the reviewed identity-audit-report> --dispositions <absolute file of: user-id accept reason, one per line> --operator <named security operator> (bare identity-tag is refused) | identity-verify | identity-retag --operator <named security operator> | provision-company <company-id> | tracking-precheck <company-id> | acknowledge-tracking-quantity-only <company-id> --by <responsible person> --reason <text> | activate-tracking <company-id> --reason <text> | grant-company-admin <login> <company-id> | grant-fiscal-approver <login> <company-id> | grant-journal-approver <login> <company-id> | grant-import-approver <login> <company-id> | revoke-import-approver <login> <company-id> [--approval <id>] | revoke-journal-approver <login> <company-id> [--approval <id>] | revoke-fiscal-approver <login> <company-id> [--approval <id>] | revoke-cash-account-manager <login> <company-id> [--approval <id>] | revoke-cash-account-sensitive-viewer <login> <company-id> [--approval <id>] | revoke-commercial-document-closer <login> <company-id> [--approval <id>] | audit-keygen <key-id> | encryption-keygen <key-id> | audit-verify <system|company-id|business:company-id> [--checkpoint-dir <dir>] | audit-anchor <system|company-id|business:company-id> [--establish-baseline] | audit-readiness | backup-company <company-id> <destination-dir> | trial-restore-company <set-dir> <company-id> <attachment-target-dir> [--keep] [--recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--passphrase-stdin]] | backup-recovery-test <run-dir> --recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--keys-export <dir>] [--passphrase-stdin] | drop-trial-restore <kept-file> | backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin] | backup-run <root> | backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first] | backup-replica-verify [--destination <id>] [--all] | backup-signing-keygen | backup-keys <destination-dir> | backup-retention-plan <root> [--json <file>] | backup-retention-apply <root> [--destination <id>] | restore-cutover-request|restore-cutover-execute|restore-cutover-resume and backup-destination-retire-request|retire-approve|attest|attest-revoke|confirm-independence (closed: they refuse and audit) | backup-hold-place (--run <run-id> | --company <id> [--from <yyyy-mm-dd>] [--to <yyyy-mm-dd>]) --reason <text> | backup-hold-list | encryption-key-retirement-report <backup-root> [<backup-root> ...] [--all-backup-copies-listed] [--json <file>] | backup-status <root> [--max-age-hours N] | backup-retention-preview <root> --keep-last N [--keep-days D]  (all paths absolute)");
    return Usage;
}
// H2 (Phase 4.1 S4): a command nobody classified (docs/PHASE-4.1-S4-PLAN.md section 7) is refused; PrivilegeRoutingTests fails for a command missing from ApprovalRouting.AdminCommands
if (command is null || !ApprovalRouting.AdminCommands.ContainsKey(command))
{
    Console.Error.WriteLine("This command is not classified for independent approval; refused.");
    return Usage;
}

var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
var auditOptions = AuditOptions.FromConfiguration(configuration);

// Phase 4.4 (LW-M1 engine; CT-1 database steps): update-status is read-only. update-apply and update-rollback are INERT by default: without the explicit activation switch Hasm__Update__ApplyEnabled=true (set by the installer phase 4.5, never by default)
// the ports stay null and both refuse (update_apply_not_wired) before any change. With it, the real ports are built after the database configuration is loaded (UpdateCommandAsync below); the D-232 named MFA-verified administrator and
// the independent approval are consumed BEFORE any change.
// CLOUD-OPS-1 C01 (REQUEST-001, D-175 step 2): FIRST gate before any command dispatch: while an update is open every mutating command refuses and changes nothing; the state directory comes from configuration, never from an argument.
var commandStateDir = command switch
{
    "update-apply" or "update-rollback" => UpdateApplyCommands.StateDirOf(args),
    "update-resume" => UpdateForwardResume.Parse(args)?.StateDir,
    "update-commit" or "update-release" => UpdateCommitRelease.Parse(args)?.StateDir,
    _ => null,
};
if (UpdateMarkerCommandGate.Evaluate(command, configuration[UpdateMarkerCommandGate.StateDirectoryKey], string.Equals(configuration[UpdateApplyReadiness.SwitchName], "true", StringComparison.Ordinal), configuration[UpdateMarkerCommandGate.ChildOfKey], commandStateDir) is { } markerRefusal)
{
    Console.Error.WriteLine($"Refused: {markerRefusal}. Nothing was changed.");
    return Failed;
}
// CLOUD-OPS-1 C02 (REQUEST-001 F-2): the report and export commands that write an operator-chosen file refuse a path inside the update state or installation tree BEFORE anything is created.
var outputPathOfCommand = command switch
{
    "support-bundle" => bundleOutDir,
    "identity-audit-report" => args.Length >= 3 ? args[2] : null,
    "encryption-key-retirement-report" or "backup-retention-plan" => planJson,
    "audit-export" => auditExportArgs?.OutPath,
    "audit-copy" => auditCopyArgs?.Destination,
    _ => null,
};
if (UpdateOutputPathCommandGate.Evaluate(command, outputPathOfCommand, configuration[UpdateMarkerCommandGate.StateDirectoryKey], configuration[UpdateOutputPathCommandGate.InstallDirectoryKey], string.Equals(configuration[UpdateApplyReadiness.SwitchName], "true", StringComparison.Ordinal)) is { } outputRefusal)
{
    Console.Error.WriteLine($"Refused: {outputRefusal}. Nothing was written.");
    return Failed;
}
var updateGate = UpdateApplyReadiness.Decide(configuration[UpdateApplyReadiness.SwitchName]);
var updateOwnCommand = command is "update-apply" or "update-rollback" or "update-resume" or "update-commit" or "update-release";
var updateWired = updateOwnCommand && updateGate.Wire;
if ((command == "migrate-database" || trialAuditVerify is not null) && !updateGate.Wire)
{
    // L4: the trial-copy migration belongs to the update and is inert with it: same switch, same readiness refusal, nothing is read or connected
    Console.Error.WriteLine($"Refused: {updateGate.RefusalCode ?? "update_apply_not_wired"}. Nothing was changed.");
    return 1;
}
if (updateOwnCommand && updateGate.RefusalCode is { } notReady)
{
    // fail closed (review M-4 of CT-1): the switch is refused, with the list, while a prerequisite of the apply is unbuilt; nothing is read or changed
    Console.Error.WriteLine($"Refused: {notReady}. Hasm__Update__ApplyEnabled cannot be used until these are built: {string.Join(", ", UpdateApplyReadiness.UnbuiltPrerequisites)}. Nothing was changed.");
    return 1;
}
if (Hasm.Infrastructure.Updates.UpdateApplyCommands.Commands.Contains(command) && !updateWired)
    return Hasm.Infrastructure.Updates.UpdateApplyCommands.Run(args, Console.Out, Console.Error, ports: null);
if (!updateWired)
{
    // C11/C12: not reachable while the switch is off: each refuses update_apply_not_wired before anything is read
    if (command == "update-resume") return Hasm.Admin.Commands.UpdateResumeCommand.Run(args, Console.Out, Console.Error, ports: null);
    if (command == "update-commit") return Hasm.Admin.Commands.UpdateCommitCommand.Run(args, Console.Out, Console.Error, ports: null);
    if (command == "update-release") return Hasm.Admin.Commands.UpdateReleaseCommand.Run(args, Console.Out, Console.Error, ports: null);
}

if (command == "audit-keygen")
{
    // No database involved. The key is written to the configured key directory with owner-only permissions; only its id is printed.
    try
    {
        auditOptions.EnsureValid(requireActiveKey: false, requireCheckpoints: false);
        FileAuditKeyRing.Generate(auditOptions.KeyDirectory!, args[1]);
        Console.WriteLine($"Audit key '{args[1]}' created. Back it up now (see docs/DEVELOPMENT.md), then set Hasm__Audit__ActiveKeyId to activate it.");
        return Ok;
    }
    catch (AuditConfigurationException ex) { Console.Error.WriteLine(LogRedactor.RedactText(ex.Message)); return BadConfig; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("The key could not be created (it may already exist; existing keys are never overwritten)."); return Failed; }
}

if (command is "audit-export-verify" or "audit-copy")
{
    // Phase 4.6 S3b/S4: OFFLINE, no database. The key ring is used when available and the checkpoint copy when given or configured; otherwise the best verdict is Incomplete. Nothing is printed but codes and counts.
    try
    {
        var (evidenceKeys, evidenceStore) = AuditExportCommands.LoadEvidence(auditOptions, command == "audit-copy" ? null : auditVerifyArgs!.CheckpointDir);
        return command == "audit-copy"
            ? await AuditExportCommands.RunCopyAsync(auditCopyArgs!, evidenceKeys, evidenceStore, Console.Out, Console.Error)
            : await AuditExportCommands.RunVerifyAsync(auditVerifyArgs!, evidenceKeys, evidenceStore, Console.Out, Console.Error);
    }
    catch (Exception) { Console.Error.WriteLine($"{command} failed unexpectedly; nothing was changed."); return Failed; }   // fail closed, no stack trace
}

if (command == "update-verify")
{
    // Phase 4.4 verifier: READ-ONLY, no database, nothing extracted or executed, NO apply path. Prints only stable codes and manifest facts after a verified signature.
    try
    {
        var trust = UpdateTrust.Parse(File.ReadAllBytes(updateTrustFile!));
        var result = UpdatePackageVerifier.VerifyFile(args[1], trust, updateEnv);
        Console.WriteLine($"Verified: package version {result.Manifest.Version} signed by {result.SigningKeyId}. Nothing was changed.");
        Console.WriteLine("Checked: " + string.Join(", ", result.ChecksPerformed));
        if (result.ChecksSkipped.Count > 0) Console.WriteLine("Not checked (no facts given): " + string.Join(", ", result.ChecksSkipped));
        return Ok;
    }
    catch (UpdatePackageException ex) { Console.Error.WriteLine($"Refused: {ex.Code}. Nothing was changed."); return Failed; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Refused: file_unreadable. Nothing was changed."); return Failed; }
    catch (Exception) { Console.Error.WriteLine("Refused: package_malformed. Nothing was changed."); return Failed; } // fail closed, no stack trace
}

if (command == "key-rotation-check")
{
    // Phase 4.6 S7: READ-ONLY dry run over the key directories (no database, nothing written). Prints key ids, ages and fixed status codes only, never key material, paths or exception text.
    var auditKeyOptions = AuditOptions.FromConfiguration(configuration);
    var encKeyOptions = EncryptionOptions.FromConfiguration(configuration);
    return KeyRotationCheck.Run(
    [
        new("audit-mac-keys", auditKeyOptions.KeyDirectory, auditKeyOptions.ActiveKeyId, FileAuditKeyRing.Extension, AuditKeyRing.IsValidKeyId, auditKeyOptions.AllowInsecureFilePermissions, []),
        new("encryption-master-keys", encKeyOptions.KeyDirectory, encKeyOptions.ActiveKeyId, FileKekRing.Extension, KekRing.IsValidKeyId, encKeyOptions.AllowInsecureFilePermissions, encKeyOptions.IdentityPreviousKeyIds),
    ], DateTimeOffset.UtcNow, keyRotationMaxAge, Console.Out, Console.Error);
}

if (command == "support-bundle")
{
    // Phase 4.6 S5: READ-ONLY with respect to HASM (no database, no company data). Writes ONE new encrypted file with a generated name; the passphrase comes from stdin or a hidden prompt, never an argument.
    try
    {
        string? pass;
        if (bundlePassStdin) pass = Console.IsInputRedirected ? Console.In.ReadLine() : ReadHidden("Bundle passphrase (hidden): ");   // never echoed on a terminal
        else if (Console.IsInputRedirected) { Console.Error.WriteLine("Run interactively to be prompted, or pass --passphrase-stdin."); return Usage; }
        else { pass = ReadHidden("Bundle passphrase: "); var again = ReadHidden("Bundle passphrase (again): "); if (pass != again) { Console.Error.WriteLine("The passphrases did not match; nothing was written."); return Failed; } }
        var now = DateTimeOffset.UtcNow;
        var entries = new List<SupportBundleEntry>
        {
            new("environment.txt", $"hasm-admin-version={typeof(SupportBundle).Assembly.GetName().Version?.ToString(3)}\nos={System.Runtime.InteropServices.RuntimeInformation.OSDescription}\nruntime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}\n"),
            new("configuration.txt", SupportBundle.RenderConfiguration(Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                .Where(e => e.Key is string k && k.StartsWith("Hasm__", StringComparison.Ordinal)).Select(e => new KeyValuePair<string, string?>((string)e.Key, e.Value as string)))),
        };
        if (bundleLogDir is not null) entries.AddRange(SupportBundle.ReadLogTails(bundleLogDir));
        var enc = SupportBundle.Encrypt(SupportBundle.BuildPlain(entries, now), pass ?? "");
        var name = SupportBundle.WriteToDirectory(bundleOutDir!, enc, now);
        Console.WriteLine($"Support bundle written: {name} ({enc.Length} bytes, encrypted; secrets redacted; no company data). Send it only together with the passphrase through a separate channel.");
        return Ok;
    }
    catch (SupportBundleException ex) { Console.Error.WriteLine($"Refused: {ex.Code}. No bundle was written (a partial file is removed); nothing else was changed."); return Failed; }
    catch (Exception) { Console.Error.WriteLine("Refused: support_bundle_failed. No bundle was written (a partial file is removed); nothing else was changed."); return Failed; } // fail closed, no stack trace
}

if (command == "layout-check")
{
    // Phase 4.5 E4 S1: READ-ONLY layout and ACL allow-list report from plain data. No OS ACL call, nothing is written or changed.
    try
    {
        return LayoutCheck.Run(new LayoutCheckOptions(layoutRoot!, layoutProgramRoot, layoutServiceName, layoutServiceAccount, layoutAclJson, layoutServiceSid), Environment.GetEnvironmentVariable, Console.Out, Console.Error);
    }
    catch (Exception) { Console.Error.WriteLine("Refused: layout_check_failed. Nothing was changed."); return Failed; } // fail closed, no stack trace
}

if (command == "postgres-preflight")
{
    // Phase 4.5 E3: READ-ONLY. Read-only sessions only; nothing is created or changed; no credential, host or database name is printed. Exit: 0 ready, 3 settings invalid, 1 any other failure.
    var arabic = args.Length == 3 && args[2] == "ar";
    PreflightConsole.EnsureUtf8();
    try
    {
        PreflightFacts facts;
        try { facts = await PostgresPreflight.ProbeAsync(HasmDatabaseOptions.FromConfiguration(configuration)); }
        catch (DatabaseConfigurationException) { facts = new PreflightFacts { ConfigurationProblems = ["invalid"] }; }
        var checks = PostgresPreflight.Evaluate(facts, MigrationScript.LoadEmbedded());
        foreach (var c in checks) Console.WriteLine($"[{PreflightMessages.StatusLabel(c.Status, arabic)}] {c.Id}: {PreflightMessages.For(c.Code, arabic)}");
        var ready = PostgresPreflight.Passed(checks);
        Console.WriteLine(ready ? (arabic ? "النتيجة: الخادم جاهز (لم يتم تغيير أي شيء)." : "Result: ready (nothing was changed).") : (arabic ? "النتيجة: غير جاهز (لم يتم تغيير أي شيء)." : "Result: NOT ready (nothing was changed)."));
        return PostgresPreflight.ExitCode(checks);
    }
    catch (Exception)
    {
        // Fail closed without a stack trace or any exception text (it could carry connection details).
        Console.Error.WriteLine(arabic ? "فشل الفحص المسبق بخطأ غير متوقع؛ لم يتم تغيير أي شيء." : "The preflight failed with an unexpected error; nothing was changed.");
        return Failed;
    }
}

if (command is "backup-status" or "backup-retention-preview")
{
    // Read-only and without any database: usable by an operating-system monitor with no credentials at all (D-071). Nothing is written or deleted.
    // the server's own signing PUBLIC keys are the trust anchor for monitoring (an attacker controlling the server could forge a status anyway); restores use the operator's recovery-kit trust list
    var statusOptions = BackupOptions.FromConfiguration(configuration);
    var runs = BackupRunStatus.List(args[1], BackupMaterialLoader.ServerTrust(statusOptions));
    if (statusOptions.UnencryptedDevTestOnly is not null) Console.WriteLine(BackupGuard.DegradedStatus);
    var now = DateTimeOffset.UtcNow;
    if (command == "backup-retention-preview")
    {
        var selected = BackupRunStatus.RetentionPreview(runs, now, keepLast, keepDays);
        Console.WriteLine($"Retention PREVIEW (nothing is deleted; deletion is an owner decision, package 4.3-2): {runs.Count(r => r.IsComplete)} complete run(s), {selected.Count} would be removed by --keep-last {keepLast}{(keepDays is { } d ? $" --keep-days {d}" : "")}.");
        foreach (var id in selected) Console.WriteLine($"  would remove: {id}");
        Console.WriteLine($"Never selected: the newest complete run; incomplete run(s): {runs.Count(r => !r.IsComplete && !r.HasReportFile)}; unreadable report(s): {runs.Count(r => r.IsUnreadable)}.");
        return Ok;
    }
    // slice 8 (D-183, D-184): the destinations are read and checked FIRST; an invalid or unsafe configuration is a refusal (exit 3) returned alone, never a skipped destination.
    // backup-status on a destination folder gives that folder's ROOT status only (D-186): it has no view of the primary or of the other destinations.
    IReadOnlyList<CheckedDestination> destinations;
    bool onDestination;
    try
    {
        var configured = BackupDestinations.FromConfiguration(configuration);
        onDestination = BackupDestinations.IsDestinationPath(args[1], configured);
        destinations = BackupDestinations.Check(configured, onDestination ? null : args[1],
            [AttachmentOptions.FromConfiguration(configuration).StorageDirectory, EncryptionOptions.FromConfiguration(configuration).KeyDirectory, auditOptions.KeyDirectory, statusOptions.SigningKeyDirectory]);
    }
    catch (BackupException ex)
    {
        Console.Error.WriteLine($"backup-status refused ({ex.Code}{(ex.Cause is null ? "" : $": {ex.Cause}")}). Fix Hasm__Backup__Destinations; no destination is ever skipped.");
        return BadConfig;
    }
    var rootExit = RootStatus();
    if (onDestination)
    {
        Console.WriteLine("This folder is a configured backup destination: its ROOT status only (no view of the primary or of the other destinations).");
        return rootExit;
    }
    var readinessTrust = BackupMaterialLoader.ServerTrust(statusOptions);
    var readinessOptions = RetentionOptions.FromConfiguration(configuration);
    if (destinations.Count == 0)
    {
        Console.WriteLine("Replicas: none (no backup destination configured).");
        foreach (var line in DeletionReadiness.Lines(DeletionReadiness.Locations(readinessOptions, destinations, args[1], readinessTrust, null, auditReadable: true))) Console.WriteLine(line);
        return rootExit;
    }
    // slice 8 (S8c): with destinations configured the system audit stream is read, read-only, for the last re-verification of each copy (2040 reverified, 2042 corrupt); an unreadable stream is a failure
    ReplicaAuditState? auditState = null;
    var auditReadable = true;
    try { auditState = await ReplicaAuditReader.ReadAsync(HasmDatabaseOptions.FromConfiguration(configuration).BuildSystemConnectionString(admin: true)); }
    catch (Exception ex) when (ex is BackupException or ArgumentException or InvalidOperationException or Hasm.Infrastructure.Configuration.DatabaseConfigurationException) { auditReadable = false; }
    var reports = ReplicaStatusReport.Evaluate(destinations, args[1], BackupMaterialLoader.ServerTrust(statusOptions), now, TimeSpan.FromHours(maxAgeHours), auditState);
    foreach (var line in reports.SelectMany(r => r.Lines)) Console.WriteLine(line);
    if (!auditReadable) Console.WriteLine("  [FAILURE] audit_unreadable (the system audit stream could not be read, so re-verification results are unknown)");
    // S8d (5.9): the readiness of deletion at the primary and each destination, reason codes only. This status read is informational (the audit rows are read as stored), so it never makes a run count as accounted for.
    foreach (var line in DeletionReadiness.Lines(DeletionReadiness.Locations(readinessOptions, destinations, args[1], readinessTrust, auditState, auditReadable))) Console.WriteLine(line);
    var contributions = reports.Select(r => r.Findings).ToList();
    if (!auditReadable) contributions.Add([new ReplicaFinding("audit_unreadable", 1)]);
    var overall = ReplicaStatus.Overall(rootExit, contributions);
    Console.WriteLine($"Overall backup status (primary root and every configured destination, D-186): exit {overall}.");
    return overall;

    int RootStatus()
    {
    var status = BackupRunStatus.Evaluate(runs, now, TimeSpan.FromHours(maxAgeHours));
    Console.WriteLine($"Backup status: {status.Code} (exit {status.ExitCode}).");
    if (status.Latest is { } latest)
    {
        Console.WriteLine($"Newest complete run {latest.RunId}: {latest.Verdict}, finished {(now - latest.FinishedUtc).TotalHours:0.0} hour(s) ago, duration {latest.DurationMs / 1000.0:0.0} s; system {latest.System.Outcome}; companies: {latest.Companies.Count(c => c.Outcome == "ok")} ok, {latest.Companies.Count(c => c.Outcome == "ok_missing_keys")} missing keys, {latest.Companies.Count(c => c.Outcome == "busy")} busy, {latest.Companies.Count(c => c.Outcome == "failed")} failed, {latest.Skipped} not Ready.");
        Console.WriteLine($"Encrypted: {(latest.Encrypted ? "yes" : "no (keep the backup root on an encrypted volume)")}; data excluded from the system dump: {string.Join(", ", latest.Excluded)}.");
    }
    foreach (var (company, n) in status.MissedRuns) Console.WriteLine($"  [WARNING] company_missed_runs company={company} consecutive={n}");
    if (status.IncompleteRuns > 0) Console.WriteLine($"  [WARNING] incomplete_runs count={status.IncompleteRuns} (older than 24 hours, never deleted)");
    if (status.UnreadableRuns > 0) Console.WriteLine($"  [WARNING] unreadable_reports count={status.UnreadableRuns} (a damaged or altered run.json; investigate before relying on the newest run)");
    // slice 6 (D-136): a deletion that started and did not finish is never silent
    var deleting = RetentionInventory.DeletingFolderCount(args[1]);
    if (deleting > 0)
    {
        Console.WriteLine($"  [WARNING] retention_deletion_incomplete count={deleting} (the next backup-retention-apply completes it)");
        if (status.ExitCode == 0) { Console.WriteLine("Backup status: retention_deletion_incomplete (exit 8)."); return 8; }
    }
    return status.ExitCode;
    }
}

if (command == "backup-recovery-keygen")
{
    // Phase 4.3 slice 5 (D-085, D-089): run on an OFFLINE workstation. Refused where database settings exist, so it is not run on a configured server by accident; the private key is written only
    // passphrase-encrypted, in two copies. Passphrases come from a prompt (twice) or, for scripted use, from standard input (--passphrase-stdin); never from an argument or a variable.
    if (Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(k => k.StartsWith("Hasm__Database__", StringComparison.OrdinalIgnoreCase)))
    {
        Console.Error.WriteLine("backup-recovery-keygen refused (recovery_keygen_on_server): Hasm__Database__* settings are present. Generate the recovery key pair on an offline workstation; only the PUBLIC key goes to the server.");
        return BadConfig;
    }
    var separate = args.Contains("--separate-passphrases");
    var fromStdin = args.Contains("--passphrase-stdin");
    if (!fromStdin && Console.IsInputRedirected) { Console.Error.WriteLine("Run interactively to be prompted, or pass --passphrase-stdin."); return Usage; }
    string? Ask(string label)
    {
        var first = fromStdin ? Console.In.ReadLine() : ReadHidden($"{label}: ");
        var again = fromStdin ? Console.In.ReadLine() : ReadHidden($"{label} (again): ");
        if (first is null || first != again) { Console.Error.WriteLine("The passphrases did not match; nothing was written."); return null; }
        if (first.Length < RecoveryKeys.MinimumPassphraseLength) { Console.Error.WriteLine($"A recovery passphrase needs at least {RecoveryKeys.MinimumPassphraseLength} characters (or six diceware words); nothing was written."); return null; }
        return first;
    }
    var p1 = Ask(separate ? "Passphrase for copy 1" : "Recovery key passphrase");
    if (p1 is null) return Failed;
    var p2 = separate ? Ask("Passphrase for copy 2 (a different custodian)") : p1;
    if (p2 is null) return Failed;
    if (separate && p1 == p2) { Console.Error.WriteLine("Separate passphrases must differ; nothing was written."); return Failed; }
    try
    {
        var pair = RecoveryKeys.Generate(separate ? [p1, p2] : [p1]);
        var files = RecoveryKit.Write(args[1], pair);
        Console.WriteLine($"Recovery key pair {pair.KeyId} written to {args[1]}:");
        foreach (var f in files) Console.WriteLine($"  {f}");
        Console.WriteLine($"Put ONLY {pair.KeyId}.pub.pem on the server (Hasm__Backup__RecoveryPublicKeyFile). Move copy-1 and copy-2 to two separate offline media held apart (separate custodians when the passphrases differ),");
        Console.WriteLine($"keep {pair.KeyId}.sha256 with each copy, then delete the private-key files from this workstation. Run backup-recovery-test before relying on the key (D-085).");
        return Ok;
    }
    catch (BackupException ex) { Console.Error.WriteLine($"backup-recovery-keygen stopped ({ex.Code}); nothing usable was written."); return Failed; }
}

if (command == "identity-tag" && tagReportHash is null)
{
    // Owner decision OD-3 (identity integrity plan section 7): tagging the existing users blesses whatever the rows say NOW, including a row a runtime-credential holder wrote. It is therefore NOT available until the
    // reviewed reconciliation report of slice S-2c exists and the command is bound to that report. Until then an upgraded installation keeps its untagged users locked out (OD-2: no compatibility mode); a fresh
    // installation creates its first administrator tagged through bootstrap-admin. Nothing is read or written here.
    Console.Error.WriteLine("identity-tag without a reviewed report is refused. Owner decision OD-3 requires a reviewed reconciliation report (slice S-2c of docs/IDENTITY-INTEGRITY-PLAN.md) before any existing user is tagged: run identity-audit-report, review it, then identity-tag --report-hash <its hash> --dispositions <absolute file> --operator <named security operator>. Nothing was changed.");
    return Failed;
}

if (command == "encryption-keygen")
{
    // No database involved. The master key is written to the configured key directory with owner-only permissions; only its id is printed.
    var enc = EncryptionOptions.FromConfiguration(configuration);
    if (enc.KeyDirectory is null) { Console.Error.WriteLine($"{EncryptionOptions.SectionName}:KeyDirectory is required."); return BadConfig; }
    try
    {
        FileKekRing.Generate(enc.KeyDirectory, args[1]);
        Console.WriteLine($"Encryption key (key-encryption key) '{args[1]}' created. Back it up now, SEPARATELY from the encrypted data and the database (without it encrypted files cannot be read), then set Hasm__Encryption__ActiveKeyId to use it for new files. Older keys must stay in the directory until every file was re-wrapped.");
        return Ok;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("The key could not be created (it may already exist; existing keys are never overwritten)."); return Failed; }
}

HasmDatabaseOptions options;
try
{
    options = HasmDatabaseOptions.FromConfiguration(configuration);
    if (allowSuperuserForDevelopment) options.AllowSuperuserMigrationAccountForDevelopment();
    // Verification and anchoring are read-only with respect to the database and use the least-privilege runtime account.
    options.EnsureValid(requireAdmin: trialAuditVerify is not null || command is not ("audit-verify" or "audit-anchor" or "identity-audit-report" or "identity-verify" or "audit-readiness" or "audit-export" or "audit-retention-report" or "audit-retention-preview"));
}
catch (DatabaseConfigurationException ex)
{
    Console.Error.WriteLine(LogRedactor.RedactText(ex.Message));
    return BadConfig;
}

if (updateWired) return await UpdateCommandAsync(args, options, configuration, auditOptions);

try
{
    switch (command)
    {
        case "init-system-db":
        {
            Console.WriteLine($"Initializing system database ({options}).");
            var result = await new SystemDatabaseInitializer(options).InitializeAsync();
            Console.WriteLine(result.DatabaseCreated ? "System database created." : "System database already exists (left unchanged).");
            Console.WriteLine(result.AppliedMigrations.Count == 0
                ? $"Schema up to date; {result.AlreadyApplied} migration(s) already applied."
                : $"Applied migration(s): {string.Join(", ", result.AppliedMigrations.Select(v => v.ToString("0000")))}.");
            return Ok;
        }
        case "register-company":
        {
            var company = await new CompanyRegistry(options.BuildSystemConnectionString(admin: true)).RegisterPendingAsync();
            Console.WriteLine($"Registered company {company.Id} (Pending). Run: provision-company {company.Id}");
            return Ok;
        }
        case "bootstrap-admin":
        {
            // The password is never accepted on the command line (process listings, shell history).
            var password = Environment.GetEnvironmentVariable("HASM_BOOTSTRAP_ADMIN_PASSWORD");
            if (string.IsNullOrEmpty(password))
            {
                if (Console.IsInputRedirected)
                {
                    Console.Error.WriteLine("Set HASM_BOOTSTRAP_ADMIN_PASSWORD or run interactively to be prompted.");
                    return Usage;
                }
                password = ReadHidden("Password: ");
                if (password != ReadHidden("Repeat password: "))
                {
                    Console.Error.WriteLine("Passwords do not match.");
                    return Usage;
                }
            }

            AuthOptions authOptions;
            try { authOptions = AuthOptions.FromConfiguration(new ConfigurationBuilder().AddEnvironmentVariables().Build()); }
            catch (AuthConfigurationException ex) { Console.Error.WriteLine(LogRedactor.RedactText(ex.Message)); return BadConfig; }

            // Administrative tool: the privileged account is acceptable here (never in the API runtime).
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            await using var store = new IdentityStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))));   // the first administrator is created TAGGED: no key ring, no administrator (fails closed)
            var auth = new AuthService(store, new PasswordService(authOptions.Pbkdf2Iterations), authOptions);
            CreateUserResult? result;
            try { result = await auth.BootstrapAdministratorAsync(args[1], args.Length == 3 ? args[2] : args[1], password); }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId): the administrator is created with an integrity tag and cannot be created without it. Nothing was changed."); return BadConfig; }
            if (result is null)
            {
                Console.Error.WriteLine("An identity administrator already exists; nothing was changed.");
                return AdminExists;
            }
            switch (result.Status)
            {
                case CreateUserStatus.Created:
                    Console.WriteLine($"Initial identity administrator created (id {result.User!.Id}).");
                    return Ok;
                case CreateUserStatus.WeakPassword:
                    Console.Error.WriteLine($"Password rejected: {string.Join(", ", result.PasswordProblems!)} (minimum {PasswordPolicy.MinLength} characters).");
                    return Usage;
                default:
                    Console.Error.WriteLine($"Not created: {result.Status}.");
                    return Usage;
            }
        }
        case "approval-request":
        case "approval-approve":
        case "approval-show":
        case "approval-request-access":
        case "approval-request-preset":
        {
            // D-099: the operator is a NAMED identity administrator whose second factor is proven here; the framework then applies its own rules (eligibility, separation of duties, freshness) exactly as for any actor.
            if (command is "approval-show" or "approval-approve")
            {
                // audit 5.2 review H-1: the request is loaded, verified and shown BEFORE anything is asked or approved; approval-show never changes state and needs no second factor
                var showTrail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
                try
                {
                    await using var reader = BuildApprovals(options, configuration, auditOptions, showTrail);
                    var shown = await reader.GetAsync(approvalRequestId!.Value);
                    if (shown is null) { Console.Error.WriteLine("Refused (approval_not_found); nothing was changed."); return Failed; }
                    foreach (var line in await ApprovalDescriber.DescribeAsync(options.BuildSystemConnectionString(admin: true), shown)) Console.WriteLine(line);
                    if (command == "approval-show") return shown.IntegrityOk ? Ok : Failed;
                    if (!shown.IntegrityOk) { Console.Error.WriteLine("Refused (approval_integrity_failed); nothing was changed."); return ApprovalRequired; }
                    if (shown.Status != ApprovalStatus.Pending) { Console.Error.WriteLine($"Refused (approval_not_pending: {shown.Status}); nothing was changed."); return ApprovalRequired; }
                    var confirmation = approvalConfirmHash;
                    if (confirmation is null)
                    {
                        if (Console.IsInputRedirected) { Console.Error.WriteLine("Review the request above, then supply --confirm-hash <payload hash or a prefix of at least 16 hex characters>; nothing was changed."); return Usage; }
                        Console.Write($"Re-type the payload SHA-256 (or its first {ApprovalDescriber.MinConfirmHexLength}+ hex characters) to approve exactly this request: ");
                        confirmation = Console.ReadLine();
                    }
                    if (ApprovalDescriber.ConfirmationMatches(confirmation, shown)) confirmedHashBytes = shown.PayloadHash;
                    else { Console.Error.WriteLine("Refused (confirmation_hash_mismatch): the typed hash does not match the shown payload hash; nothing was changed."); return ApprovalRequired; }
                }
                catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
            }
            var operatorLogin = command == "approval-request" ? args[6] : command == AccessApprovalRequestSpec.Command ? accessRequest!.OperatorLogin : command == PresetGrantSpec.Request ? presetSpec!.OperatorLogin! : args[3];
            var code = Environment.GetEnvironmentVariable("HASM_OPERATOR_MFA_CODE");
            if (string.IsNullOrWhiteSpace(code))
            {
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted."); return Usage; }
                code = ReadHidden("Authenticator code of the named administrator: ");
            }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            try
            {
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                await using var identity = new IdentityStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, identityKeys);
                await using var mfaStore = new MfaStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), keys: identityKeys);
                var proof = new OperatorMfaProof(options.BuildSystemConnectionString(admin: true), identityKeys, new MfaVerifier(mfaStore, new MfaAttemptLimiter(identity, TimeProvider.System), TimeProvider.System), TimeProvider.System);
                var (actor, cause) = await proof.ProveAsync(operatorLogin, code);
                if (actor is null) { Console.Error.WriteLine($"Refused ({cause}); nothing was changed."); return Failed; }
                await using var approvals = BuildApprovals(options, configuration, auditOptions, trail);
                if (command == AccessApprovalRequestSpec.Command)
                {
                    var spec = accessRequest!;
                    var offlineKind = spec.Kind == AccessChangeApprovals.KindMfaCoverageOfflineRemoval;   // the administrative tool is the executor: no executor login
                    var executorId = offlineKind ? Guid.Empty : LoginName.TryNormalize(spec.ExecutorLogin, out var normalizedExecutor) ? await UserIdOfAsync(options, normalizedExecutor) : Guid.Empty;
                    if (executorId == Guid.Empty && !offlineKind) { Console.Error.WriteLine("No user with the executor login; nothing was changed."); return Failed; }
                    Guid? targetUser = null;
                    if (spec.UserLogin is { } userLogin)
                    {
                        var id = LoginName.TryNormalize(userLogin, out var normalizedUser) ? await UserIdOfAsync(options, normalizedUser) : Guid.Empty;
                        if (id == Guid.Empty) { Console.Error.WriteLine("No user with the target login; nothing was changed."); return Failed; }
                        targetUser = id;
                    }
                    ApprovalPayload payload;
                    try { payload = spec.Payload(executorId, targetUser); }
                    catch (ArgumentException) { Console.Error.WriteLine("The request does not fit an approval payload; nothing was changed."); return Usage; }
                    var filedAccess = await approvals.RequestAsync(actor, ApprovalOperation.RoleGrantSensitive, payload);
                    if (!filedAccess.IsOk) { Console.Error.WriteLine($"Refused ({filedAccess.Code}); nothing was changed."); return ApprovalRequired; }
                    Console.WriteLine($"Approval request {filedAccess.Value!.Id} filed ({spec.Kind}); a DIFFERENT enrolled identity administrator must approve it (approval-approve), then {(offlineKind ? $"run the revoke-*-approver command with --approval {filedAccess.Value.Id}" : $"the named executor performs exactly this change through the API with approvalRequestId {filedAccess.Value.Id}")}.");
                    Console.WriteLine($"Payload: {payload.Json}");
                    return Ok;
                }
                if (command == PresetGrantSpec.Request)
                {
                    var spec = presetSpec!;
                    var targetUser = LoginName.TryNormalize(spec.Login, out var normalizedPresetTarget) ? await UserIdOfAsync(options, normalizedPresetTarget) : Guid.Empty;
                    if (targetUser == Guid.Empty) { Console.Error.WriteLine("No user with that login; nothing was changed."); return Failed; }
                    if (!PrivilegedAccess.IsPrivilegedRole(spec.RoleId, PresetRoles.Definitions[spec.RoleId].Permissions)) { Console.Error.WriteLine($"The preset {spec.PresetKey} is not privileged and is granted without an approval; nothing was filed."); return Usage; }
                    var presetPayload = spec.Scope == ScopeKind.Company ? ApprovalPayload.RoleGrant(spec.CompanyId, spec.RoleId, targetUser) : ApprovalPayload.ScopedRoleGrant(spec.CompanyId, spec.RoleId, targetUser, spec.Scope, spec.ScopeId!.Value);
                    var filedPreset = await approvals.RequestAsync(actor, ApprovalOperation.RoleGrantSensitive, presetPayload);
                    if (!filedPreset.IsOk) { Console.Error.WriteLine($"Refused ({filedPreset.Code}); nothing was changed."); return ApprovalRequired; }
                    Console.WriteLine($"Approval request {filedPreset.Value!.Id} filed (preset {spec.PresetKey}, {(spec.Scope == ScopeKind.Company ? "company-wide" : $"{spec.Scope.ToString().ToLowerInvariant()} {spec.ScopeId}")}); a DIFFERENT enrolled identity administrator must approve it, then run grant-preset with the same arguments and --approval {filedPreset.Value.Id}.");
                    Console.WriteLine($"Payload: {presetPayload.Json}");
                    return Ok;
                }
                if (command == "approval-request")
                {
                    var targetId = LoginName.TryNormalize(args[1], out var normalizedTarget) ? await UserIdOfAsync(options, normalizedTarget) : Guid.Empty;
                    if (targetId == Guid.Empty) { Console.Error.WriteLine("No user with that login; nothing was changed."); return Failed; }
                    var roleId = ApprovalRouting.GrantedPreset["grant-" + args[4]];
                    var filed = await approvals.RequestAsync(actor, ApprovalOperation.RoleGrantSensitive, ApprovalPayload.RoleGrant(companyId, roleId, targetId));
                    if (!filed.IsOk) { Console.Error.WriteLine($"Refused ({filed.Code}); nothing was changed."); return ApprovalRequired; }
                    Console.WriteLine($"Approval request {filed.Value!.Id} filed (role grant {args[4]}); a DIFFERENT enrolled identity administrator must approve it, then run the grant command with --approval {filed.Value.Id}.");
                    return Ok;
                }
                var approved = await approvals.ApproveConfirmedAsync(actor, approvalRequestId!.Value, null, confirmedHashBytes!);
                if (!approved.IsOk) { Console.Error.WriteLine($"Refused ({approved.Code}); nothing was changed."); return ApprovalRequired; }
                Console.WriteLine($"Approval request {approved.Value!.Id} approved; run the grant command with --approval {approved.Value.Id}.");
                return Ok;
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
        }
        case "update-approval-request":
        {
            var code = Environment.GetEnvironmentVariable("HASM_OPERATOR_MFA_CODE");
            if (string.IsNullOrWhiteSpace(code))
            {
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted."); return Usage; }
                code = ReadHidden("Authenticator code of the named administrator: ");
            }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            try
            {
                var payload = UpdateApprovalPayload.For(UpdateApprovalPayload.PackageSha256(args[1]), args[3]);
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                await using var identity = new IdentityStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, identityKeys);
                await using var mfaStore = new MfaStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), keys: identityKeys);
                var proof = new OperatorMfaProof(options.BuildSystemConnectionString(admin: true), identityKeys, new MfaVerifier(mfaStore, new MfaAttemptLimiter(identity, TimeProvider.System), TimeProvider.System), TimeProvider.System);
                var (actor, cause) = await proof.ProveAsync(args[5], code);
                if (actor is null) { Console.Error.WriteLine($"Refused ({cause}); nothing was changed."); return Failed; }
                await using var approvals = BuildApprovals(options, configuration, auditOptions, trail);
                var filed = await approvals.RequestAsync(actor, ApprovalOperation.UpdateApply, payload);
                if (!filed.IsOk) { Console.Error.WriteLine($"Refused ({filed.Code}); nothing was changed."); return ApprovalRequired; }
                Console.WriteLine($"Approval request {filed.Value!.Id} filed (update.apply, package {payload.TargetRef}); a DIFFERENT enrolled identity administrator must approve it (approval-approve), then run update-apply with --operator and --approval {filed.Value.Id}.");
                return Ok;
            }
            catch (IOException) { Console.Error.WriteLine("Refused (file_unreadable); nothing was changed."); return Failed; }
            catch (UnauthorizedAccessException) { Console.Error.WriteLine("Refused (file_unreadable); nothing was changed."); return Failed; }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
        }
        case "bootstrap-second-admin":
        {
            // OQ-9 option A: no reusable bypass. The operator's TOTP is never an argument (process listings, history).
            var code = Environment.GetEnvironmentVariable("HASM_BOOTSTRAP_OPERATOR_MFA_CODE");
            if (string.IsNullOrWhiteSpace(code))
            {
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_BOOTSTRAP_OPERATOR_MFA_CODE or run interactively to be prompted."); return Usage; }
                code = ReadHidden("Authenticator code of the first administrator: ");
            }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            SecondAdministratorResult outcome;
            try
            {
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                await using var identity = new IdentityStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, identityKeys);
                await using var mfaStore = new MfaStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), keys: identityKeys);
                var verifier = new MfaVerifier(mfaStore, new MfaAttemptLimiter(identity, TimeProvider.System), TimeProvider.System);
                await using var bootstrap = new SecondAdministratorBootstrapService(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, identityKeys, verifier);
                outcome = await bootstrap.BootstrapAsync(args[3], code, args[1], ApprovalClaim.AdminToolExecutor());
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
            if (!outcome.IsOk)
            {
                Console.Error.WriteLine($"Refused ({outcome.Cause}); nothing was changed. The refusal was audited.");
                return outcome.Cause is "marker_consumed" or "bootstrap_event_exists" or "not_exactly_one_administrator" ? ApprovalRequired : Failed;
            }
            Console.WriteLine("The second identity administrator was created and the one-time bootstrap is permanently consumed. The new administrator must enrol an authenticator before they can approve anything.");
            Console.WriteLine($"One-time enrolment code (valid {SecondAdministratorBootstrapService.CodeLifetime.TotalHours:0} hours, shown ONLY now, hand it over out of band): {outcome.EnrolmentCode}");
            return Ok;
        }
        case "grant-company-admin":
        {
            // Offline initial/recovery administration: no HTTP endpoint exists for this. The Company Administrator is a privileged role, so a grant normally needs an Approved request of the independent-approval framework (--approval),
            // consumed in the grant's own transaction. OWNER DECISION D-536 (OQ-8): WITHOUT --approval the command is the GENUINE INITIAL PROVISIONING bootstrap: it succeeds only for a company that never had a Company Administrator and
            // never consumed its permanent bootstrap marker (transactionally enforced and audited); after that, or after any administrator history, it refuses (exit 9) and the approved path is the only one. Audited without an actor user.
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            await using var access = new AccessService(options.BuildSystemConnectionString(admin: true), TimeProvider.System, PermissionCatalog.Default, trail) { OfflineOperator = OfflineOperator.Current() };
            ApprovalClaim? claim = null;
            AccessService.BootstrapStatus status;
            try
            {
                if (approvalRequestId is null) status = await access.BootstrapInitialCompanyAdministratorAsync(args[1], companyId, ApprovalClaim.AdminToolExecutor());
                else
                {
                    await using var approvals = BuildApprovals(options, configuration, auditOptions, trail);
                    claim = new ApprovalClaim(approvals, approvalRequestId.Value, ApprovalClaim.AdminToolExecutor());
                    status = await access.BootstrapCompanyAdministratorAsync(args[1], companyId, default, claim);
                }
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId): the approval cannot be verified. Nothing was changed."); return BadConfig; }
            switch (status)
            {
                case AccessService.BootstrapStatus.Granted:
                    Console.WriteLine(approvalRequestId is null ? "Company membership and the Company Administrator role were granted (initial provisioning; the company's bootstrap is now permanently consumed)." : "Company membership and the Company Administrator role were granted (approval consumed).");
                    return Ok;
                case AccessService.BootstrapStatus.AlreadyAdministrator:
                    Console.WriteLine("The user is already a Company Administrator of this company; nothing changed (the approval was not consumed).");
                    return Ok;
                case AccessService.BootstrapStatus.CompanyUnavailable:
                    Console.Error.WriteLine("The company does not exist or is not Ready; nothing was changed.");
                    return Failed;
                case AccessService.BootstrapStatus.NotInitialProvisioning:
                    Console.Error.WriteLine("This company is past its initial provisioning (a Company Administrator was granted before, or its bootstrap was consumed): the grant needs --approval <request id> of an Approved request (docs/PHASE-4.1-S4-PLAN.md); nothing was changed.");
                    return ApprovalRequired;
                case AccessService.BootstrapStatus.ApprovalRefused:
                    Console.Error.WriteLine($"The approval was refused ({claim?.RefusalCode}); nothing was changed.");
                    return ApprovalRequired;
                default:
                    Console.Error.WriteLine("No active user with that login; nothing was changed.");
                    return Failed;
            }
        }
        case "grant-first-approver":
        {
            // D-105 first grant by a DR custodian-quorum token: fail closed until the S7 verifier exists. Reads the token file (bounded), never prints it, always refuses, audits the refusal.
            string token;
            try
            {
                var info = new FileInfo(args[4]);
                if (!info.Exists || info.Length is 0 or > 65536) { Console.Error.WriteLine("The token file is missing or has an invalid size; refused."); return Failed; }
                token = File.ReadAllText(args[4]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("The token file is unreadable; refused."); return Failed; }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            await using var approvals = BuildApprovals(options, configuration, auditOptions, trail);
            var targetUser = LoginName.TryNormalize(args[1], out var normalizedLogin) ? await UserIdOfAsync(options, normalizedLogin) : Guid.Empty;
            var firstGrant = new FirstGrantService(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, approvals);
            var outcome = await firstGrant.GrantAsync(token, companyId, targetUser, ApprovalClaim.AdminToolExecutor());
            Console.Error.WriteLine($"The first grant was refused ({outcome.Code}); nothing was changed. The DR token verifier is not available before Phase 4.1 slice S7.");
            return Failed;
        }
        case "emergency-approval-request":
        {
            var opCode = Environment.GetEnvironmentVariable("HASM_OPERATOR_MFA_CODE");
            if (string.IsNullOrWhiteSpace(opCode))
            {
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted."); return Usage; }
                opCode = ReadHidden("Authenticator code of the named administrator: ");
            }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            try
            {
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                await using var identity = new IdentityStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, identityKeys);
                await using var mfaStore = new MfaStore(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), keys: identityKeys);
                var proof = new OperatorMfaProof(options.BuildSystemConnectionString(admin: true), identityKeys, new MfaVerifier(mfaStore, new MfaAttemptLimiter(identity, TimeProvider.System), TimeProvider.System), TimeProvider.System);
                var (actor, cause) = await proof.ProveAsync(emergencyOperator!, opCode);
                if (actor is null) { Console.Error.WriteLine($"Refused ({cause}); nothing was changed."); return Failed; }
                await using var approvals = BuildApprovals(options, configuration, auditOptions, trail);
                ApprovalPayload payload;
                ApprovalOperation operation;
                if (emergencyKind == "create") { payload = EmergencyApprovals.CreatePayload(LoginName.TryNormalize(args[2], out var createLogin) ? createLogin : ""); operation = ApprovalOperation.EmergencyCreate; }
                else
                {
                    var emergencyId = await EmergencyUserIdAsync(options);
                    if (emergencyId == Guid.Empty) { Console.Error.WriteLine("There is no emergency account to rotate; nothing was changed."); return Failed; }
                    payload = EmergencyApprovals.RotatePayload(emergencyId); operation = ApprovalOperation.EmergencyRotate;
                }
                var filed = await approvals.RequestAsync(actor, operation, payload);
                if (!filed.IsOk) { Console.Error.WriteLine($"Refused ({filed.Code}); nothing was changed."); return ApprovalRequired; }
                Console.WriteLine($"Approval request {filed.Value!.Id} filed (emergency {emergencyKind}); a DIFFERENT enrolled identity administrator must approve it (approval-approve), then run emergency-{emergencyKind} with --approval {filed.Value.Id}.");
                return Ok;
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
        }
        case "emergency-create":
        case "emergency-activate":
        case "emergency-deactivate":
        case "emergency-rotate":
        case "mfa-dr-reset":
        {
            // Phase 4.1 S6b / S7b. The token file is read bounded and never printed; credentials go to separate channels and are never logged; every refusal is audited by the service and nothing else is written.
            string? token = null;
            if (emergencyTokenFile is not null)
            {
                token = ReadTokenFile(emergencyTokenFile);
                if (token is null) { Console.Error.WriteLine("The token file is missing, unreadable or has an invalid size; refused."); return Failed; }
            }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            var executor = ApprovalClaim.AdminToolExecutor();
            try
            {
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                var systemConnection = options.BuildSystemConnectionString(admin: true);
                if (command == "mfa-dr-reset")
                {
                    await using var dr = new DrResetService(systemConnection, TimeProvider.System, trail, identityKeys);
                    var reset = await dr.ResetAsync(args[1], token!, executor);
                    if (!reset.IsOk) { Console.Error.WriteLine($"Refused ({reset.Code}); nothing was changed. The refusal was audited. The DR token verifier is not available until the owner-gated S7 stores exist."); return Failed; }
                    Console.WriteLine("The user's second factor was reset: the user must sign in with the password and enrol a new authenticator; every session was revoked. This tool grants no login.");
                    Console.WriteLine($"One-time enrolment code (valid {DrResetService.CodeLifetime.TotalHours:0} hours, shown ONLY now; hand it to the verified subject out of band): {reset.EnrolmentCode}");
                    if (!reset.AlertDelivered) Console.Error.WriteLine("WARNING: the in-app alert could not be written (the audit event is committed). Raise the alert manually.");
                    return Ok;
                }
                await using var approvals = approvalRequestId is not null ? BuildApprovals(options, configuration, auditOptions, trail) : null;
                await using var emergency = new EmergencyAccountService(systemConnection, TimeProvider.System, trail, identityKeys, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), new PasswordService(), approvals);
                EmergencyAuthorization Auth() => approvalRequestId is { } id ? EmergencyAuthorization.Approval(new ApprovalClaim(approvals!, id, executor)) : EmergencyAuthorization.Token(token ?? "");
                EmergencyResult result;
                switch (command)
                {
                    case "emergency-create": result = await emergency.CreateAsync(args[1], Auth(), executor); break;
                    case "emergency-activate": result = await emergency.ActivateAsync(emergencyMinutes, emergencyReason!, Auth(), executor); break;
                    case "emergency-rotate": result = await emergency.RotateAsync(Auth(), executor); break;
                    default:
                        var expired = emergencyExpiredOnly ? await emergency.ExpireDueAsync(executor) : await emergency.DeactivateAsync(executor);
                        if (expired is null) { Console.WriteLine("No emergency window is due; nothing was changed."); return Ok; }
                        result = expired;
                        break;
                }
                if (!result.IsOk)
                {
                    Console.Error.WriteLine($"Refused ({result.Cause}); nothing was changed. The refusal was audited.");
                    return result.Cause is "approval_not_found" or "not_approved" or "operation_not_wired" or "payload_mismatch" or "expired" or "cooling_off" or "epoch_mismatch" or "already_executed" ? ApprovalRequired : Failed;
                }
                if (result.Until is { } until) Console.WriteLine($"The emergency account is ACTIVE until {until:u} (no extension; another activation is another audited action).");
                if (result.Password is not null)
                {
                    Console.WriteLine("CUSTODIAN A: the emergency account password (seal it offline; it is shown only now):");
                    Console.WriteLine(result.Password);
                    Console.Error.WriteLine("CUSTODIAN B: the emergency account authenticator secret, base32 (seal it offline on a SEPARATE medium; it is shown only now):");
                    Console.Error.WriteLine(result.TotpSecret);
                }
                if (!result.AlertDelivered) Console.Error.WriteLine("WARNING: the in-app alert could not be written (the audit event is committed). Raise the alert manually.");
                return Ok;
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
        }
        case "grant-preset":
        case "revoke-preset":
        {
            // Preview 18 (D-677 L-1): offline, scoped assignment of an assignable preset (OfflinePresetGrants). A PRIVILEGED preset needs --approval of an Approved request
            // filed with approval-request-preset (bound to company, role, user and scope) and approved by a DIFFERENT identity administrator; the request is consumed in the grant's own transaction.
            var spec = presetSpec!;
            var granting = command == "grant-preset";
            var privileged = PrivilegedAccess.IsPrivilegedRole(spec.RoleId, PresetRoles.Definitions[spec.RoleId].Permissions);
            if (granting && privileged && spec.ApprovalId is null) { Console.Error.WriteLine($"grant-preset {spec.PresetKey} grants a privileged role and needs --approval <request id> of an Approved approval-request-preset request; nothing was changed."); return ApprovalRequired; }
            if (granting && !privileged && spec.ApprovalId is not null) { Console.Error.WriteLine($"The preset {spec.PresetKey} is not privileged; it is granted without --approval. Nothing was changed."); return Usage; }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            await using var approvals = spec.ApprovalId is not null ? BuildApprovals(options, configuration, auditOptions, trail) : null;
            var claim = approvals is null ? null : new ApprovalClaim(approvals, spec.ApprovalId!.Value, ApprovalClaim.AdminToolExecutor());
            await using var access = new AccessService(options.BuildSystemConnectionString(admin: true), TimeProvider.System, PermissionCatalog.Default, trail, new AdminCompanyScopeValidator(options)) { OfflineOperator = OfflineOperator.Current() };
            var where = spec.Scope == ScopeKind.Company ? "company-wide" : $"at {spec.Scope.ToString().ToLowerInvariant()} {spec.ScopeId}";
            AccessService.FiscalApproverStatus status;
            try
            {
                status = granting ? await access.GrantPresetScopedOfflineAsync(spec.Login, spec.CompanyId, spec.RoleId, spec.Scope, spec.ScopeId, default, claim)
                    : await access.RevokePresetScopedOfflineAsync(spec.Login, spec.CompanyId, spec.RoleId, spec.Scope, spec.ScopeId, default, claim);
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId): the approval cannot be verified. Nothing was changed."); return BadConfig; }
            switch (status)
            {
                case AccessService.FiscalApproverStatus.Granted: Console.WriteLine($"The {spec.PresetKey} role was granted {where}."); return Ok;
                case AccessService.FiscalApproverStatus.AlreadyApprover: Console.WriteLine($"The user already holds {spec.PresetKey} {where}; nothing changed."); return Ok;
                case AccessService.FiscalApproverStatus.Revoked: Console.WriteLine($"The {spec.PresetKey} role was removed {where}."); return Ok;
                case AccessService.FiscalApproverStatus.NotApprover: Console.WriteLine($"The user does not hold {spec.PresetKey} {where}; nothing changed."); return Ok;
                case AccessService.FiscalApproverStatus.ScopeInvalid: Console.Error.WriteLine("The branch or warehouse is not an ACTIVE one of this company (or cannot be verified); nothing was changed."); return Failed;
                case AccessService.FiscalApproverStatus.PresetNotAssignable: Console.Error.WriteLine("This preset is not assignable with grant-preset; nothing was changed."); return Usage;
                case AccessService.FiscalApproverStatus.CompanyUnavailable: Console.Error.WriteLine("The company does not exist or is not Ready; nothing was changed."); return Failed;
                case AccessService.FiscalApproverStatus.ApprovalRefused: Console.Error.WriteLine($"The approval was refused ({claim?.RefusalCode}); nothing was changed."); return ApprovalRequired;
                case AccessService.FiscalApproverStatus.ApprovalRequired: Console.Error.WriteLine("This revocation would remove the user's coverage by the company MFA policy and needs --approval <request id> of an Approved mfa-coverage-offline-removal request; nothing was changed."); return ApprovalRequired;
                case AccessService.FiscalApproverStatus.NotMember: Console.Error.WriteLine("The user is not an active member of this company (membership is never created by this command); nothing was changed."); return Failed;
                default: Console.Error.WriteLine("No active user with that login; nothing was changed."); return Failed;
            }
        }
        case "grant-fiscal-approver":
        case "revoke-fiscal-approver":
        case "grant-journal-approver":
        case "revoke-journal-approver":
        case "grant-import-approver":
        case "revoke-import-approver":
        case "grant-cash-account-manager":
        case "revoke-cash-account-manager":
        case "grant-cash-account-sensitive-viewer":
        case "revoke-cash-account-sensitive-viewer":
        case "grant-commercial-document-closer":
        case "revoke-commercial-document-closer":
        {
            // Offline delegation of the Fiscal Approver role (approval of exceptional fiscal reopenings). No HTTP endpoint exists for this: a company administrator
            // cannot grant a permission they do not hold, so this is the supported way to create the first approver and the recovery path. Audited without an actor user.
            var granting = command.StartsWith("grant-", StringComparison.Ordinal);
            var closer = command.EndsWith("commercial-document-closer", StringComparison.Ordinal);
            // H2 (Phase 4.1 S4): every grant of a PRIVILEGED role (all grants but the non-privileged closer, D-254) needs --approval <request id>, consumed in the grant's own transaction; a revocation takes an OPTIONAL --approval, needed only when it removes the user's MFA-policy coverage (D-596 M-3, review 2 G-1).
            if (granting && !closer && approvalRequestId is null) { Console.Error.WriteLine($"{command} grants a privileged role and needs --approval <request id> of an Approved request (docs/PHASE-4.1-S4-PLAN.md); nothing was changed."); return ApprovalRequired; }
            var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            await using var approvals = (granting && !closer) || (!granting && approvalRequestId is not null) ? BuildApprovals(options, configuration, auditOptions, trail) : null;
            var claim = approvals is null ? null : new ApprovalClaim(approvals, approvalRequestId!.Value, ApprovalClaim.AdminToolExecutor());
            await using var access = new AccessService(options.BuildSystemConnectionString(admin: true), TimeProvider.System, PermissionCatalog.Default, trail) { OfflineOperator = OfflineOperator.Current() };
            var importRole = command.EndsWith("import-approver", StringComparison.Ordinal);
            var journalRole = command.EndsWith("journal-approver", StringComparison.Ordinal);
            var cashManager = command.EndsWith("cash-account-manager", StringComparison.Ordinal);
            var cashViewer = command.EndsWith("cash-account-sensitive-viewer", StringComparison.Ordinal);
            var roleName = closer ? "Commercial Document Closer" : cashManager ? "Cash Account Manager" : cashViewer ? "Cash Account Sensitive Viewer" : importRole ? "Import Approver" : journalRole ? "Journal Approver" : "Fiscal Approver";
            AccessService.FiscalApproverStatus status;
            try
            {
                status = closer
                ? (granting ? await access.GrantCommercialDocumentCloserOfflineAsync(args[1], companyId) : await access.RevokeCommercialDocumentCloserOfflineAsync(args[1], companyId, default, claim))
                : cashManager
                ? (granting ? await access.GrantCashAccountManagerOfflineAsync(args[1], companyId, default, claim) : await access.RevokeCashAccountManagerOfflineAsync(args[1], companyId, default, claim))
                : cashViewer
                ? (granting ? await access.GrantCashAccountSensitiveViewerOfflineAsync(args[1], companyId, default, claim) : await access.RevokeCashAccountSensitiveViewerOfflineAsync(args[1], companyId, default, claim))
                : importRole
                ? (granting ? await access.GrantImportApproverOfflineAsync(args[1], companyId, default, claim) : await access.RevokeImportApproverOfflineAsync(args[1], companyId, default, claim))
                : journalRole
                ? (granting ? await access.GrantJournalApproverOfflineAsync(args[1], companyId, default, claim) : await access.RevokeJournalApproverOfflineAsync(args[1], companyId, default, claim))
                : (granting ? await access.GrantFiscalApproverOfflineAsync(args[1], companyId, default, claim) : await access.RevokeFiscalApproverOfflineAsync(args[1], companyId, default, claim));
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId): the approval cannot be verified. Nothing was changed."); return BadConfig; }
            switch (status)
            {
                case AccessService.FiscalApproverStatus.Granted:
                    Console.WriteLine($"The {roleName} role was granted (company-wide).");
                    return Ok;
                case AccessService.FiscalApproverStatus.AlreadyApprover:
                    Console.WriteLine($"The user is already a {roleName} of this company; nothing changed.");
                    return Ok;
                case AccessService.FiscalApproverStatus.Revoked:
                    Console.WriteLine($"The {roleName} role was removed.");
                    if (!granting && claim is { ApprovedBy: null }) Console.WriteLine($"Note: this revocation did not need the approval {claim.RequestId}; it was NOT consumed and stays Approved.");
                    return Ok;
                case AccessService.FiscalApproverStatus.NotApprover:
                    Console.WriteLine($"The user is not a {roleName} of this company; nothing changed.");
                    if (!granting && claim is { ApprovedBy: null }) Console.WriteLine($"Note: the approval {claim.RequestId} was NOT consumed and stays Approved.");
                    return Ok;
                case AccessService.FiscalApproverStatus.CompanyUnavailable:
                    Console.Error.WriteLine("The company does not exist or is not Ready; nothing was changed.");
                    return Failed;
                case AccessService.FiscalApproverStatus.ApprovalRefused:
                    Console.Error.WriteLine($"The approval was refused ({claim?.RefusalCode}); nothing was changed.");
                    return ApprovalRequired;
                case AccessService.FiscalApproverStatus.ApprovalRequired:
                    Console.Error.WriteLine("This revocation would remove the user's coverage by the company MFA policy and needs --approval <request id> of an Approved mfa-coverage-offline-removal request (approval-request-access mfa-coverage-offline-removal <company-id> --user <login> --role <role-id> --operator <administrator-login>); nothing was changed.");
                    return ApprovalRequired;
                case AccessService.FiscalApproverStatus.NotMember:
                    Console.Error.WriteLine("The user is not an active member of this company (membership is never created by this command); nothing was changed.");
                    return Failed;
                default:
                    Console.Error.WriteLine("No active user with that login; nothing was changed.");
                    return Failed;
            }
        }
        case "audit-verify" when trialAuditVerify is not null:
        {
            // CLOUD-OPS-1 C08: READ-ONLY verification of one stream on an owned trial copy; refusals happen before the copy is connected, the live databases are never addressed
            var (keys, store) = BuildAuditEvidence(auditOptions, null, requireActiveKey: false);
            await using var trialOps = new NpgsqlUpdateDatabaseOps(options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true)), new PgBackupTool(options));
            var (trialRefusal, trialVerdict) = await UpdateTrialAuditVerifyCommand.RunAsync(trialAuditVerify, n => trialOps.DatabaseExistsAsync(n, CancellationToken.None), (n, id) => trialOps.IsOwnedByUpdateAsync(n, id, CancellationToken.None),
                async (n, stream) => { var r = await new AuditVerifier(options.BuildCompanyAdminConnectionString(n), keys, store).VerifyAsync(stream); PrintReport(r); return r.Verdict; });
            if (trialRefusal is not null) { Console.Error.WriteLine($"Refused: {trialRefusal}. The live databases were not touched."); return Failed; }
            return trialVerdict switch { AuditVerdict.Verified => Ok, AuditVerdict.Failed => AuditFailed, _ => AuditIncomplete };
        }
        case "audit-verify":
        {
            var (keys, store) = BuildAuditEvidence(auditOptions, checkpointDirOverride, requireActiveKey: false);
            var report = await new AuditVerifier(await VerifierConnectionAsync(options, auditStream), keys, store).VerifyAsync(auditStream);
            PrintReport(report);
            return report.Verdict switch { AuditVerdict.Verified => Ok, AuditVerdict.Failed => AuditFailed, _ => AuditIncomplete };
        }
        case "audit-readiness":
            return await AuditReadinessAsync(options, auditOptions);
        case "audit-export":
        case "audit-retention-report":
        case "audit-retention-preview":
        {
            // Phase 4.6 S3b/S4: READ ONLY snapshot of ONE stream (least-privilege runtime account, like audit-verify); no write statement exists in this path, and audit deletion is not implemented.
            var readStream = command == "audit-export" ? auditExportArgs!.Stream : command == "audit-retention-report" ? auditStreamOrNull!.Value : auditPreviewArgs!.Stream;
            var recordSource = new PostgresAuditRecordSource(await VerifierConnectionAsync(options, readStream));
            return command switch
            {
                "audit-export" => await AuditExportCommands.RunExportAsync(auditExportArgs!, recordSource, TimeProvider.System, Console.Out, Console.Error),
                "audit-retention-report" => await AuditExportCommands.RunRetentionReportAsync(readStream, recordSource, TimeProvider.System, Console.Out, Console.Error),
                _ => await AuditExportCommands.RunRetentionPreviewAsync(auditPreviewArgs!, recordSource, TimeProvider.System, Console.Out, Console.Error),
            };
        }
        case "identity-tag":
        case "identity-verify":
        case "identity-retag":
        {
            // Identity integrity S-2c part 2 and S-4 (owner decisions OD-3, OD-6). identity-verify is read-only; identity-tag (reviewed form only) tags exactly the users the operator reviewed and accepted by name, bound to the report hash;
            // identity-retag re-signs user rows from a previous accepted key to the active key. Key material is never printed; every write is audited by the service.
            var encryptionIdentity = EncryptionOptions.FromConfiguration(configuration);
            if (encryptionIdentity.KeyDirectory is null) { Console.Error.WriteLine($"{EncryptionOptions.SectionName}:KeyDirectory is required."); return BadConfig; }
            var identityKeysOffline = new IdentityKeys(new FileKekRing(encryptionIdentity), encryptionIdentity.IdentityPreviousKeyIds);
            try
            {
                if (command == "identity-verify")
                {
                    var (usage, sessionsByKey, challengesByKey) = await IdentityRotation.ReadUsageAsync(await VerifierConnectionAsync(options, AuditStream.System), identityKeysOffline, TimeProvider.System);
                    Console.Write(IdentityRotation.Render(usage, sessionsByKey, challengesByKey));
                    return Ok;
                }
                var identityTrail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
                var identityAdmin = options.BuildSystemConnectionString(admin: true);
                if (command == "identity-retag")
                {
                    var retag = await IdentityRotation.RetagUsersAsync(identityAdmin, identityKeysOffline, TimeProvider.System, identityTrail, identityOperator);
                    if (!retag.Ok) { Console.Error.WriteLine($"Refused or aborted ({retag.Refusal}); {retag.Retagged} user(s) were re-tagged before this (each has its own audit event). Set {EncryptionOptions.SectionName}:IdentityPreviousKeyIds to the previous key id first if none is configured."); return Failed; }
                    Console.WriteLine($"identity-retag: {retag.Retagged} re-tagged, {retag.AlreadyActive} already under the active key, {retag.Untagged} untagged and {retag.InvalidNotRetagged} invalid left untouched, {retag.Failed} failed, {retag.BelowAnchor} left below their anchor bound (investigate: a stale row was written back), {retag.Remaining} still under another key.");
                    Console.WriteLine(retag.Completed ? "COMPLETED: no user row is left under another key. Run identity-verify for the sessions and challenges still live." : "NOT COMPLETED: run identity-retag again after resolving the rows above (nothing is retired by this command).");
                    return retag.Completed ? Ok : Failed;
                }
                var dispositions = IdentityDispositions.ParseFile(tagDispositionsFile);
                var readConnection = await VerifierConnectionAsync(options, AuditStream.System);
                var (auditKeys, auditCheckpoints) = BuildAuditEvidence(auditOptions, null, requireActiveKey: false);
                var tagged = await IdentityReviewedTagging.TagReviewedAsync(identityAdmin, readConnection, new AuditVerifier(readConnection, auditKeys, auditCheckpoints), identityKeysOffline, TimeProvider.System, identityTrail, tagReportHash!, dispositions, identityOperator);
                if (!tagged.Ok) { Console.Error.WriteLine($"Refused ({tagged.Refusal}); nothing was tagged. Review a fresh identity-audit-report and pass its hash and a disposition file that names only taggable users."); return Failed; }
                Console.WriteLine($"identity-tag: {tagged.Tagged} user(s) tagged under report {tagged.ReportHash}; {tagged.NoDisposition} without a disposition, {tagged.RefusedAdministrator} administrator(s) (mandatory password reset and second-factor re-enrolment, owner decision OD-3), {tagged.RefusedEmergency} emergency row(s) and {tagged.RefusedFlagged} flagged row(s) not tagged; {tagged.AlreadyTagged} already tagged; {tagged.InvalidTag} with an invalid tag untouched.");
                return Ok;
            }
            catch (EncryptionUnavailableException) { Console.Error.WriteLine("The identity key is unavailable; nothing was changed."); return Failed; }
        }
        case "identity-audit-report":
        {
            // READ-ONLY (identity integrity S-2c, owner decision OD-3): the user rows reconciled against the net state of the verified system audit stream. Prints codes, counts and ids and the report hash; writes only the optional --out file.
            var (keys, store) = BuildAuditEvidence(auditOptions, null, requireActiveKey: false);
            var encryption = EncryptionOptions.FromConfiguration(configuration);
            IdentityKeys? identityKeys = encryption.KeyDirectory is null ? null : new IdentityKeys(new FileKekRing(encryption), encryption.IdentityPreviousKeyIds);
            var reportConnection = await VerifierConnectionAsync(options, AuditStream.System);
            var result = await IdentityAuditReport.BuildAsync(reportConnection, new AuditVerifier(reportConnection, keys, store), identityKeys);
            var text = IdentityAuditReport.Render(result);
            Console.Write(text);
            if (args.Length >= 3 && !result.Refused)
            {
                // F-393: owner-only file from creation, no write through a link, never replaced without --overwrite (atomic replace); a relative --out is resolved against the current directory.
                var written = await ReportFileWriter.WriteAsync(args[2], text, overwrite: args.Length == 4);
                if (written.Outcome == ReportFileWriter.Outcome.AlreadyExists) { Console.Error.WriteLine("The --out file already exists; nothing was written (pass --overwrite to replace it)."); return Failed; }
                if (written.Outcome != ReportFileWriter.Outcome.Written) { Console.Error.WriteLine($"The --out file could not be written ({(written.Outcome == ReportFileWriter.Outcome.Failed ? LogRedactor.RedactText(written.Error) : "missing folder, directory or no permission")}); nothing was written."); return Failed; }
            }
            return result.Refused ? AuditFailed : Ok;
        }
        case "audit-anchor":
        {
            var (keys, store) = BuildAuditEvidence(auditOptions, null, requireActiveKey: true);
            var anchored = await new AuditVerifier(await VerifierConnectionAsync(options, auditStream), keys, store).AnchorHeadAsync(auditStream, TimeProvider.System, args.Length == 3);
            Console.WriteLine(anchored is { } seq ? $"Stream head anchored at sequence {seq}." : "The stream is empty; nothing to anchor.");
            return Ok;
        }
        case "backup-company":
        case "trial-restore-company":
        case "drop-trial-restore":
        case "backup-run":
        case "backup-replicate":
        case "backup-replica-verify":
        case "backup-recovery-test":
            return await BackupCommandAsync(command!, args, companyId, keepTrial, options, configuration, new RestoreArgs(recoveryKeyFile, signingTrustFile, signingPublicKeyFile, keysExportDir, passphraseStdin), new ReplicateArgs(replicateRun, replicateDestination, replicateNewestFirst, verifyAll));
        case "backup-signing-keygen":
        case "backup-keys":
            return await BackupKeyCommandAsync(command!, args, options, configuration, auditOptions);
        case "encryption-key-retirement-report":
            return await KeyRetirementCommandAsync(retirementRoots, retirementScopeAttested, options, configuration, planJson);
        case "restore-cutover-request":
        case "restore-cutover-execute":
        case "restore-cutover-resume":
        case "backup-destination-retire-request":
        case "backup-destination-retire-approve":
        case "backup-destination-attest":
        case "backup-destination-attest-revoke":
        case "backup-destination-confirm-independence":
        {
            // CUTOVER-ACT / S8d-3: closed. The refusal is the audited result; exit 3 like every closed gate.
            var closed = ClosedBackupCommands.Parse(args, BackupAudit.Operator())!;
            var closedTrail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            Console.Error.WriteLine($"{closed.Command} refused ({closed.RefusalCode}); nothing was read, filed or changed. This workflow is not activated.");
            await TryAuditAsync(options.BuildSystemConnectionString(admin: true), closedTrail, closed.AuditEvent, closed.AuditDetail);
            return 3;
        }
        case "backup-retention-plan":
        case "backup-retention-apply":
        case "backup-hold-place":
        case "backup-hold-list":
            return await RetentionCommandAsync(command!, args, options, configuration, auditOptions, planJson, new BackupHoldRequest(holdRun, holdCompany, holdFrom, holdTo, holdReason), retentionDestination);
        case "update-preflight":
        {
            // Phase 4.4 preflight check 3 (D-173): READ-ONLY. Verifies the package, then compares the live migration journals; no apply, no trial migration, nothing changed.
            try
            {
                var preTrust = UpdateTrust.Parse(File.ReadAllBytes(updateTrustFile!));
                var verified = UpdatePackageVerifier.VerifyFile(args[1], preTrust, updateEnv);
                // CLOUD-OPS-1 C05 (REQUEST-003): the SAME runner the apply re-runs (D-175 step 1); the findings are exactly its findings, in check order
                var preResult = await UpdatePreflightRunner.RunAsync(new LiveUpdatePreflightFacts(options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true))), verified.Manifest, updateInstallDir, updateDbSpaceAck, CancellationToken.None);
                var findings = preResult.Findings.ToList();
                var spaceRun = preResult.SpaceChecked;
                foreach (var f in findings) Console.Error.WriteLine($"Refused: {f.Code} ({f.Tag}).");
                var ok = findings.Count == 0;
                Console.WriteLine(ok
                    ? $"Preflight ok for package version {verified.Manifest.Version}: {preResult.LiveDatabases} database(s); checks 3, 5 (database part) and 6 (snapshot readable only)" + (spaceRun ? " and 7" : "; check 7 NOT run (no --install-dir)") + ". Trial migration was NOT run. Nothing was changed."
                    : "Preflight refused. Nothing was changed.");
                return ok ? Ok : Failed;
            }
            catch (UpdatePackageException ex) { Console.Error.WriteLine($"Refused: {ex.Code}. Nothing was changed."); return Failed; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Refused: file_unreadable. Nothing was changed."); return Failed; }
            catch (Exception ex) when (ex is NpgsqlException) { Console.Error.WriteLine("Refused: database_unreachable. Nothing was changed."); return Failed; }
        }
        case "update-health" when args.Length == 3:
        {
            // CLOUD-OPS-1 C09: READ-ONLY catalog privilege proof of one target (system or a company) against THIS build's catalog; exit 0 holds, 1 differs, 2 unreadable. Codes only.
            var catalogRc = await UpdateCatalogProof.RunAsync(UpdateCatalogProof.ParseTag(args)!, options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true)), CancellationToken.None);
            if (catalogRc != UpdateCatalogProof.Passed) Console.Error.WriteLine(catalogRc == UpdateCatalogProof.Differs ? "Refused: health_catalog_failed." : "Refused: health_catalog_unavailable.");
            else Console.WriteLine("catalog ok");
            return catalogRc;
        }
        case "update-health":
        {
            // CLOUD-OPS-1 C10 (REQUEST-005): READ-ONLY health mode of THIS binary (the NEW tool during the health step): the configuration validated above, the audit options valid, the system database reachable. Prints a stable word only.
            try
            {
                auditOptions.EnsureValid(requireActiveKey: false, requireCheckpoints: false);
                await using var healthConn = new NpgsqlConnection(options.BuildSystemConnectionString(admin: true));
                await healthConn.OpenAsync();
                await using var one = new NpgsqlCommand("SELECT 1", healthConn);
                if (await one.ExecuteScalarAsync() is not 1) { Console.Error.WriteLine("Refused: health_database_unreachable."); return Failed; }
                Console.WriteLine("healthy");
                return Ok;
            }
            catch (Exception) { Console.Error.WriteLine("Refused: health_check_failed. Nothing was changed."); return Failed; }
        }
        case "migrate-database":
        {
            // CLOUD-OPS-1 C07 (REQUEST-004): migrates ONE owned trial copy through the approved migration path; every refusal happens before the target is connected
            var trialArgs = UpdateTrialDatabaseCommand.Parse(args)!;
            await using var trialOps = new NpgsqlUpdateDatabaseOps(options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true)), new PgBackupTool(options));
            var refusal = await UpdateTrialDatabaseCommand.RunAsync(trialArgs, n => trialOps.DatabaseExistsAsync(n, CancellationToken.None), (n, id) => trialOps.IsOwnedByUpdateAsync(n, id, CancellationToken.None),
                async (n, kind) => await new MigrationRunner(options.BuildCompanyAdminConnectionString(n)) { AllowSuperuser = options.AllowSuperuserMigrationAccount }.ApplyAsync(kind == UpdateTargetKind.System ? MigrationScript.LoadEmbedded() : MigrationScript.LoadEmbeddedCompany()));
            if (refusal is not null) { Console.Error.WriteLine($"Refused: {refusal}. The live databases were not touched."); return Failed; }
            Console.WriteLine("Trial copy migrated.");
            return Ok;
        }
        case "migrate-companies":
        {
            var registry = new CompanyRegistry(options.BuildSystemConnectionString(admin: true));
            var outcomes = await new CompanyMigrator(options, registry).MigrateAsync(onlyCompany);
            foreach (var o in outcomes)
            {
                Console.WriteLine(o.Line());
                if (o.Detail is not null) Console.Error.WriteLine($"  {options.Scrub(o.Detail)}");   // a migration refusal names its triggers (table.trigger); nothing was re-enabled
            }
            var failed = outcomes.Count(o => o.Status == CompanyMigrationStatus.Failed);
            var busy = outcomes.Count(o => o.Status == CompanyMigrationStatus.Busy);
            var skipped = outcomes.Count(o => o.Status == CompanyMigrationStatus.NotReady);
            var done = outcomes.Count(o => o.Status is CompanyMigrationStatus.Migrated or CompanyMigrationStatus.UpToDate);
            Console.WriteLine($"Summary: {outcomes.Count} company(ies): {done} current, {failed} failed, {busy} busy, {skipped} not Ready (skipped).");
            if (outcomes.Any(o => o.Status == CompanyMigrationStatus.Migrated))
                Console.WriteLine("Run grant-company-runtime for each migrated company so the runtime role receives privileges on newly created tables.");
            if (failed > 0) return done > 0 ? PartialFailure : Failed;
            if (busy > 0) return InProgress;
            return onlyCompany is not null && skipped > 0 ? Failed : Ok;
        }
        case "grant-system-runtime":
        {
            // Owner decision D-235. Codes and logical table names only; never a role name, a physical name or a secret.
            SystemRuntimeGrantResult granted;
            var grantTrail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            var grantSystemConnection = options.BuildSystemConnectionString(admin: true);
            var grantOperator = OfflineOperator.Current();
            // The audit setup is validated BEFORE anything is changed (the same checks as a real write); the grant and its event then commit in ONE system-database transaction.
            if (!await PreflightGrantAuditAsync(grantSystemConnection, grantTrail, "grant-system-runtime")) return AuditFailed;
            try { granted = await SystemRuntimeAdministration.GrantAsync(options, (grantTrail, f => new AuditEventData(OfflineRuntimeGrantAuditEvents.SystemRuntimeGranted, Detail: OfflineRuntimeGrantAudit.GrantedDetail("system", f.Violations.Count, grantOperator)))); }
            catch (SystemRuntimeGrantException ex)
            {
                Console.Error.WriteLine($"grant-system-runtime stopped ({ex.Code}): {LogRedactor.RedactText(ex.Message)}");
                await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.SystemRuntimeGrantRefused, OfflineRuntimeGrantAudit.RefusedDetail("system", ex.Code, grantOperator));
                return Failed;
            }
            catch (Exception ex) when (ex is AuditConfigurationException or AuditUnavailableException or AuditIntegrityException)
            {
                Console.Error.WriteLine($"grant-system-runtime: the audit event could not be written ({(ex is AuditUnavailableException u ? u.Code : ex is AuditIntegrityException i ? i.Code : "audit_not_configured")}); the grant transaction was rolled back (only database-level narrowing statements may have run).");
                return AuditFailed;
            }
            catch (Exception ex) when (ex is PostgresException or NpgsqlException)
            {
                await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.SystemRuntimeGrantRefused, OfflineRuntimeGrantAudit.RefusedDetail("system", "database_error", grantOperator, "failed"));
                throw;
            }
            Console.WriteLine("The runtime account now holds exactly the system catalog. Re-run after every system migration and after restoring a system database.");
            foreach (var note in granted.Findings.Notes) Console.WriteLine($"note: {note}");
            foreach (var violation in granted.Findings.Violations) Console.Error.WriteLine($"violation: {violation}");
            if (granted.Findings.Violations.Count > 0)
            {
                Console.Error.WriteLine("The TOTP secret store is still not least-privilege (another role holds access, or the runtime account has attributes this command does not change). The API refuses to start until this is corrected.");
                return Failed;
            }
            return Ok;
        }
        case "acknowledge-tracking-quantity-only":
        {
            // Phase 3.8C OQ-3 option (b) (D-485 (2), D-488): the offline, audited company acknowledgement that serial tracking is QUANTITY-ONLY and gives NO specific-identification costing. Owner connection; no endpoint, no UI, no default. No cost effect.
            var ackSvc = new TrackingActivationService(options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true)), AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance), TimeProvider.System);
            switch (await ackSvc.AcknowledgeQuantityOnlyAsync(companyId, args[3], args[5]))
            {
                case TrackingAcknowledgementOutcome.Recorded: Console.WriteLine("Recorded and audited: serial tracking is quantity-only and gives no specific-identification costing. Nothing else was changed (activation is a separate act)."); return Ok;
                case TrackingAcknowledgementOutcome.AlreadyAcknowledged: Console.WriteLine("Already acknowledged; nothing changed."); return Ok;
                default: Console.Error.WriteLine("The company does not exist or is not Ready; nothing was changed."); return Failed;
            }
        }
        case "tracking-precheck":
        case "activate-tracking":
        {
            // Phase 3.8C S2f (D-482): the offline CQ-15 pre-check and the audited, fail-closed activation of tracked-item posting for ONE company. Owner connection; no endpoint or UI exists; nothing calls this by default.
            var svc = new TrackingActivationService(options, new CompanyRegistry(options.BuildSystemConnectionString(admin: true)), AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance), TimeProvider.System);
            if (command == "tracking-precheck")
            {
                var list = await svc.PreCheckAsync(companyId);
                if (list is null) { Console.Error.WriteLine("The company does not exist or is not Ready."); return Failed; }
                foreach (var l in list) Console.WriteLine($"{l.ItemCode}\t{l.ItemId}\twarehouse {l.WarehouseId}\tstock {l.PositionQuantity}\ttracked {l.TrackedQuantity}");
                var ack = await svc.GetAcknowledgementAsync(companyId);
                Console.WriteLine(ack is null
                    ? "Quantity-only acknowledgement: NOT recorded (activation is refused until acknowledge-tracking-quantity-only is run: serial tracking is quantity-only and gives NO specific-identification costing)."
                    : $"Quantity-only acknowledgement: recorded by {ack.AcknowledgedBy} at {ack.AcknowledgedAtUtc:u}; reason: {ack.Reason}");
                Console.WriteLine(list.Count == 0 ? "No tracked item holds stock without tracking." : $"{list.Count} line(s): switch the tracking flags of these items OFF (allowed while no tracking balance exists) before activation.");
                return list.Count == 0 ? Ok : Failed;
            }
            var res = await svc.ActivateAsync(companyId, args[3]);
            switch (res.Outcome)
            {
                case TrackingActivationOutcome.Activated: Console.WriteLine($"Tracked-item posting is ACTIVE for this company (gate revision {res.Revision}); audited."); return Ok;
                case TrackingActivationOutcome.AlreadyActive: Console.WriteLine("Already active; nothing changed."); return Ok;
                case TrackingActivationOutcome.CompanyUnavailable: Console.Error.WriteLine("The company does not exist or is not Ready; nothing was changed."); return Failed;
                case TrackingActivationOutcome.RefusedPreCheck:
                    Console.Error.WriteLine($"{TrackingActivationCodes.PreCheckNotEmpty}: {res.Legacy.Count} tracked item line(s) hold stock without tracking (run tracking-precheck); nothing was changed; the refusal was audited.");
                    return Failed;
                case TrackingActivationOutcome.RefusedNotAcknowledged:
                    Console.Error.WriteLine($"{TrackingActivationCodes.QuantityOnlyNotAcknowledged}: activation stays refused until the company acknowledges that serial tracking is quantity-only (run acknowledge-tracking-quantity-only); nothing was changed; the refusal was audited.");
                    return Failed;
                default:
                    Console.Error.WriteLine($"{TrackingActivationCodes.ReconciliationFailed}: {res.Discrepancies.Count} discrepancy(ies): {string.Join(", ", res.Discrepancies.Take(10).Select(d => d.Check))}; nothing was changed; the refusal was audited.");
                    return Failed;
            }
        }
        case "grant-company-runtime":
        {
            var registry = new CompanyRegistry(options.BuildSystemConnectionString(admin: true));
            RuntimeGrantResult result;
            var grantTrail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
            var grantSystemConnection = options.BuildSystemConnectionString(admin: true);
            var grantOperator = OfflineOperator.Current();
            // Validated BEFORE anything is changed. The company database is another database than the system stream, so the event cannot share the grant's transaction: it is written after the grant (residual gap in docs/DEVELOPMENT.md).
            if (!await PreflightGrantAuditAsync(grantSystemConnection, grantTrail, "grant-company-runtime")) return AuditFailed;
            try { result = await new CompanyRuntimeProvisioner(options, registry).GrantAsync(companyId, rotateCredential); }
            catch (CompanyRuntimeProvisioningException ex)
            {
                Console.Error.WriteLine($"grant-company-runtime stopped ({ex.Code}): {LogRedactor.RedactText(ex.Message)}");
                var outcome = ex.Code == CompanyRuntimeProvisioningException.CredentialInstallFailed ? "failed_partial" : "refused";
                await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.CompanyRuntimeGrantRefused, OfflineRuntimeGrantAudit.RefusedDetail("company", ex.Code, grantOperator, outcome), companyId);
                return Failed;
            }
            catch (CompanyCredentialException ex)
            {
                Console.Error.WriteLine($"grant-company-runtime stopped ({ex.Code}): the credential store is unusable or unsafe.");
                await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.CompanyRuntimeGrantRefused, OfflineRuntimeGrantAudit.RefusedDetail("company", ex.Code, grantOperator), companyId);
                return Failed;
            }
            catch (Exception ex) when (ex is CompanyNotFoundException or PostgresException or NpgsqlException)
            {
                await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.CompanyRuntimeGrantRefused, OfflineRuntimeGrantAudit.RefusedDetail("company", ex is CompanyNotFoundException ? "company_not_found" : "database_error", grantOperator, ex is CompanyNotFoundException ? "refused" : "failed"), companyId);
                throw;
            }
            if (result.Outcome == RuntimeGrantOutcome.InProgressElsewhere)
            {
                Console.Error.WriteLine("Another process is working on this company; nothing was done.");
                return InProgress;
            }
            if (!await TryAuditGrantAsync(grantSystemConnection, grantTrail, OfflineRuntimeGrantAuditEvents.CompanyRuntimeGranted,
                    OfflineRuntimeGrantAudit.GrantedDetail("company", 0, grantOperator, result.RoleCreated, result.CredentialWritten, result.LoginVerified), companyId)) return AuditFailed;
            Console.WriteLine(result.RoleCreated ? "Runtime login role created." : "Runtime login role already existed (verified safe).");
            Console.WriteLine(result.CredentialWritten ? "A new credential was generated and installed in the credential directory (never printed)." : "Existing credential kept.");
            Console.WriteLine("Runtime privileges applied and verified: this company database only; no ownership, DDL, or audit modification.");
            if (!result.CredentialPresent)
            {
                Console.Error.WriteLine("No credential file exists for this company (the role was created outside this tool). Install its credential or run again with --rotate-credential.");
                return Failed;
            }
            Console.WriteLine(result.LoginVerified ? "Runtime login and schema gate verified." : "Runtime login could not be verified.");
            return result.LoginVerified ? Ok : Failed;
        }
        default: // provision-company
        {
            Console.WriteLine($"Provisioning company {companyId} ({options}).");
            var registry = new CompanyRegistry(options.BuildSystemConnectionString(admin: true));
            var result = await new CompanyProvisioner(options, registry).ProvisionAsync(companyId);
            switch (result.Outcome)
            {
                case ProvisioningOutcome.InProgressElsewhere:
                    Console.Error.WriteLine("Another process is provisioning this company; nothing was done.");
                    return InProgress;
                case ProvisioningOutcome.AlreadyReady:
                    Console.WriteLine("Company is already Ready; mapping verified, nothing changed.");
                    return Ok;
                default:
                    Console.WriteLine(result.DatabaseCreated ? "Company database created." : "Company database already existed (resumed).");
                    Console.WriteLine($"Company is Ready (attempt {result.Attempt}); applied migration(s): {(result.AppliedMigrations.Count == 0 ? "none" : string.Join(", ", result.AppliedMigrations.Select(v => v.ToString("0000"))))}.");
                    return Ok;
            }
        }
    }
}
catch (AuditConfigurationException ex)
{
    Console.Error.WriteLine(LogRedactor.RedactText(ex.Message));
    return BadConfig;
}
catch (AuditUnavailableException ex)
{
    Console.Error.WriteLine($"{command} stopped: audit protection is unavailable or the stream is inconsistent ({ex.Code}); nothing was changed.");
    if (AuditHint(ex.Code) is { } hint) Console.Error.WriteLine(hint);
    return command is "audit-anchor" or "audit-readiness" ? AuditFailed : Failed;
}
catch (CompanyNotFoundException)
{
    Console.Error.WriteLine($"{command} stopped: the company is not registered; nothing was changed.");
    return Failed;
}
catch (PostgresException ex) when (command is "migrate-companies" or "grant-company-runtime" or "grant-system-runtime")
{
    // PostgreSQL messages may quote object names; only the SQLSTATE is printed.
    Console.Error.WriteLine($"{command} failed: PostgreSQL error {ex.SqlState}.");
    return Failed;
}
catch (Exception ex)
{
    // Never print connection strings or secrets; scrub the message and omit stack traces.
    // For provisioning failures the company is marked Failed centrally; its database is never dropped.
    Console.Error.WriteLine($"{command} failed: {ex.GetType().Name}: {LogRedactor.RedactText(options.Scrub(ex.Message))}");
    return Failed;
}

// Actionable text for the audit codes an operator meets during setup (codes only; never paths, keys or event content). The recovery steps stay explicit and manual (D-261..D-263).
static string? AuditHint(string code) => code switch
{
    "audit_checkpoint_permissions" => "Fix: the checkpoint directory (Hasm__Audit__CheckpointDirectory) must be writable only by the service account, SYSTEM and Administrators; remove inherited write access for broad groups (Windows: Authenticated Users/Users), then retry. No audit event was written.",
    "audit_key_permissions" => "Fix: the audit key directory (Hasm__Audit__KeyDirectory) must be readable only by the service account, SYSTEM and Administrators; remove inherited broad access, then retry.",
    "audit_checkpoint_busy" => "Another process is writing this stream's checkpoint file right now; no audit event was written. Retry in a moment.",
    "audit_checkpoint_unavailable" => "Fix: make the checkpoint directory (Hasm__Audit__CheckpointDirectory) existing, writable by the service account and not full, then retry.",
    "audit_baseline_missing" => "Events exist but no protected checkpoint does. This is never repaired automatically: review the stream with audit-verify, then, only if you trust its current content, record the baseline explicitly with audit-anchor <stream> --establish-baseline (an audited, deliberate recovery).",
    _ => null,
};

// QA-01: setup-readiness gate. Proves that audited operations can anchor their heads and that every existing stream verifies COMPLETE. Writes nothing to the database and creates no checkpoint.
static async Task<int> AuditReadinessAsync(HasmDatabaseOptions options, AuditOptions audit)
{
    const int Ok = 0, AuditFailed = 6, AuditIncomplete = 7;
    audit.EnsureValid(requireActiveKey: true, requireCheckpoints: true);
    var keys = new FileAuditKeyRing(audit);
    keys.GetActive();
    var writable = new FileCheckpointStore(audit.CheckpointDirectory!, !audit.AllowInsecureFilePermissions);
    var store = new FileCheckpointStore(audit.CheckpointDirectory!, enforcePermissions: false);
    var registry = new CompanyRegistry(options.BuildSystemConnectionString(admin: false));
    var skipped = 0;
    var streams = new List<AuditStream> { AuditStream.System };
    foreach (var c in (await registry.ListAsync()).Where(c => c.State == ProvisioningState.Ready))
    {
        streams.Add(AuditStream.ForCompany(c.Id));
        var credential = options.CompanyCredentialDirectory is null ? null : await new FileCompanyCredentialStore(options.CompanyCredentialDirectory).GetAsync(c.Id);
        if (credential is not null) streams.Add(AuditStream.ForBusiness(c.Id));
        else { skipped++; Console.WriteLine($"NOT VERIFIED: stream business:{c.Id} was not checked (no company runtime credential: run grant-company-runtime {c.Id}; if it was already granted the credential file is missing)."); }
    }
    var worst = Ok;
    foreach (var stream in streams)
    {
        await writable.EnsureWritableAsync(stream.Key);          // the directory (created owner-only when absent), its permissions and a real scratch write: the cause of QA-01
        var report = await new AuditVerifier(await VerifierConnectionAsync(options, stream), keys, store).VerifyAsync(stream);
        Console.WriteLine($"{stream.Key}: {report.Verdict.ToString().ToUpperInvariant()} ({report.Events} record(s), {report.Checkpoints} checkpoint(s))");
        if (report.Verdict == AuditVerdict.Verified) continue;
        PrintReport(report);
        worst = report.Verdict == AuditVerdict.Failed ? AuditFailed : worst == AuditFailed ? worst : AuditIncomplete;
    }
    if (worst == Ok && skipped > 0) { Console.WriteLine($"Audit readiness: INCOMPLETE ({skipped} expected stream(s) were not checked, see the NOT VERIFIED lines)."); return AuditIncomplete; }
    Console.WriteLine(worst == Ok ? "Audit readiness: COMPLETE (checkpoint store usable, every expected stream verified)." : "Audit readiness: NOT READY. A stream with records and no checkpoint is never baselined automatically; see audit-anchor --establish-baseline (explicit, reviewed recovery).");
    return worst;
}

// Phase 4.3 backup commands (D-058): stable codes, counts, the company id and operator file paths only; never a physical database name, a password or tool output.
/// <summary>
/// Phase 4.4 CT-1: the wired update-apply / update-rollback (only when Hasm__Update__ApplyEnabled=true). update-apply proves the named administrator's second factor and builds the D-232 gate BEFORE any change; a missing operator, approval or backup root
/// refuses with a stable code and changes nothing. update-rollback needs no new approval (it only undoes an approved update from the journal) and never claims or backs up.
/// </summary>
static async Task<int> UpdateCommandAsync(string[] args, HasmDatabaseOptions options, IConfiguration configuration, AuditOptions auditOptions)
{
    const int Failed = 1, BadConfig = 3;
    try
    {
        var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
        var systemConnection = options.BuildSystemConnectionString(admin: true);
        await using var ops = new NpgsqlUpdateDatabaseOps(options, new CompanyRegistry(systemConnection), new PgBackupTool(options));
        if (args[0] is "update-commit" or "update-release")
        {
            // C12 (REQUEST-007): the named administrator proves the second factor BEFORE anything is read or changed (D-232 pattern, like update-apply)
            var named = UpdateCommitRelease.Parse(args)!;
            var mfaCode = Environment.GetEnvironmentVariable("HASM_OPERATOR_MFA_CODE");
            if (string.IsNullOrWhiteSpace(mfaCode))
            {
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted. Nothing was changed."); return Failed; }
                mfaCode = ReadHidden("Authenticator code of the named administrator: ");
            }
            var keyRing = new FileKekRing(EncryptionOptions.FromConfiguration(configuration));
            var idKeys = new IdentityKeys(keyRing);
            await using var idStore = new IdentityStore(systemConnection, TimeProvider.System, trail, idKeys);
            await using var mfa = new MfaStore(systemConnection, TimeProvider.System, trail, new TotpSecretProtector(keyRing), keys: idKeys);
            var (who, why) = await new OperatorMfaProof(systemConnection, idKeys, new MfaVerifier(mfa, new MfaAttemptLimiter(idStore, TimeProvider.System), TimeProvider.System), TimeProvider.System).ProveAsync(named.Operator, mfaCode);
            if (who is null) { Console.Error.WriteLine($"Refused: {why ?? "operator_proof_required"}. Nothing was changed."); return Failed; }
            var writer = new SystemStreamUpdateAuditWriter(systemConnection, trail);
            if (args[0] == "update-commit")
            {
                var (commitPorts, refusal) = await UpdateCommitWiring.TryBuildAsync(named.StateDir, configuration[UpdateCommitWiring.TrustFileKey], writer, named.Operator);   // N3: a tampered candidate is its own audited refusal
                if (commitPorts is null) { Console.Error.WriteLine($"Refused: {refusal}. Nothing was changed."); return Failed; }
                return Hasm.Admin.Commands.UpdateCommitCommand.Run(args, Console.Out, Console.Error, commitPorts);
            }
            return Hasm.Admin.Commands.UpdateReleaseCommand.Run(args, Console.Out, Console.Error, new UpdateReleasePorts(ops, writer));
        }
        // CLOUD-OPS-1 C03/C04: ONE holder per apply or rollback; disposed in the finally below (after a ForwardFailed the locks stay held until then, by design)
        await using var windowLocks = new UpdateWindowLockHolder(new NpgsqlUpdateWindowLocks(options));
        IUpdateApprovalGate gate = new RefusingUpdateApprovalGate("approval_required");
        IUpdatePreUpdateBackup backup = new DelegateUpdatePreUpdateBackup(_ => Task.FromResult<string?>(null));
        if (args[0] == "update-apply")
        {
            var backupRoot = UpdateApplyCommands.BackupRootOf(args);
            if (backupRoot is null) { Console.Error.WriteLine("Refused: backup_root_required. Nothing was changed."); return Failed; }
            if (UpdateApplyCommands.ApprovalArguments(args) is { } named)
            {
                var code = Environment.GetEnvironmentVariable("HASM_OPERATOR_MFA_CODE");
                if (string.IsNullOrWhiteSpace(code))
                {
                    if (Console.IsInputRedirected) { Console.Error.WriteLine("Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted. Nothing was changed."); return Failed; }
                    code = ReadHidden("Authenticator code of the named administrator: ");
                }
                var identityKeys = new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration)));
                await using var identity = new IdentityStore(systemConnection, TimeProvider.System, trail, identityKeys);
                await using var mfaStore = new MfaStore(systemConnection, TimeProvider.System, trail, new TotpSecretProtector(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))), keys: identityKeys);
                var proof = new OperatorMfaProof(systemConnection, identityKeys, new MfaVerifier(mfaStore, new MfaAttemptLimiter(identity, TimeProvider.System), TimeProvider.System), TimeProvider.System);
                var (actor, cause) = await proof.ProveAsync(named.Operator, code);
                gate = actor is null
                    ? new RefusingUpdateApprovalGate(cause ?? "operator_proof_required")
                    : new ApprovalServiceUpdateGate(BuildApprovals(options, configuration, auditOptions, trail), trail, systemConnection, actor, named.Approval);
            }
            var backupOptions = BackupOptions.FromConfiguration(configuration);
            IReadOnlyList<string?> protectedDirs = [AuditOptions.FromConfiguration(configuration).KeyDirectory, backupOptions.SigningKeyDirectory];
            backup = new DelegateUpdatePreUpdateBackup(async ct =>
            {
                var material = BackupGuard.Resolve(backupOptions) == BackupProtection.Encrypted ? BackupMaterialLoader.Load(backupOptions) : null;
                // C04: the window already holds the backup run lock on its own session; the backup runs ON that session (a second lock from another session would be refused run_in_progress)
                var heldRun = windowLocks.Held(UpdateWindowLockKind.BackupRun) as UpdateWindowSessionLock ?? throw new UpdateApplyException("window_locks_unavailable");
                var service = new BackupRunService(options, AttachmentOptions.FromConfiguration(configuration), EncryptionOptions.FromConfiguration(configuration), protectedDirectories: protectedDirs);
                var (report, _) = await heldRun.WithConnectionAsync(conn => service.RunOnHeldLockAsync(backupRoot, conn, material, ct));
                return report.Verdict == "ok" ? report.RunId : null;     // only a complete success is a recovery point (D-174)
            });
        }
        var ports = await UpdateDatabasePorts.CreateAsync(ops, new UpdateToolMigrator(), backup, new SystemStreamUpdateAuditWriter(systemConnection, trail), gate, windowLocks, new LiveUpdatePreflightFacts(options, new CompanyRegistry(systemConnection)), new UpdateTrialPorts(new StreamedUpdateTrialCopier(new PgBackupTool(options), ops), new UpdateTrialToolMigrator(), new UpdateTrialProofsAdapter(ops, new UpdateToolRunner())), new UpdateHealthProofsAdapter(new UpdateToolRunner(), new StoredAuditKeyIdsReader(options, new CompanyRegistry(systemConnection)), keyId => new FileAuditKeyRing(auditOptions).Find(keyId) is not null), default, args[0] == "update-rollback" ? UpdateApplyCommands.StateDirOf(args) : args[0] == "update-resume" ? UpdateForwardResume.Parse(args)?.StateDir : null, UpdateApplyCommands.DbSpaceAckOf(args));
        return args[0] == "update-resume" ? Hasm.Admin.Commands.UpdateResumeCommand.Run(args, Console.Out, Console.Error, ports) : UpdateApplyCommands.Run(args, Console.Out, Console.Error, ports);
    }
    catch (EncryptionUnavailableException) { Console.Error.WriteLine("The encryption key ring is not available (Hasm__Encryption__KeyDirectory and Hasm__Encryption__ActiveKeyId). Nothing was changed."); return BadConfig; }
    catch (Exception ex) when (ex is UpdateApplyException or UpdateJournalException) { Console.Error.WriteLine($"Refused: {(ex as UpdateApplyException)?.Code ?? (ex as UpdateJournalException)!.Code}. Nothing was changed."); return Failed; }
    catch (Exception) { Console.Error.WriteLine("Refused: update_failed. See update-status."); return Failed; }       // fail closed, no stack trace
}

static ApprovalService BuildApprovals(HasmDatabaseOptions options, IConfiguration configuration, AuditOptions auditOptions, AuditTrail trail) =>
    new(options.BuildSystemConnectionString(admin: true), TimeProvider.System, trail, new FileAuditKeyRing(auditOptions), new IdentityKeys(new FileKekRing(EncryptionOptions.FromConfiguration(configuration))));

static string? ReadTokenFile(string path)
{
    try
    {
        var info = new FileInfo(path);
        return !info.Exists || info.Length is 0 or > 65536 ? null : File.ReadAllText(path);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
}

static async Task<Guid> EmergencyUserIdAsync(HasmDatabaseOptions options)
{
    await using var conn = new Npgsql.NpgsqlConnection(options.BuildSystemConnectionString(admin: true));
    await conn.OpenAsync();
    await using var cmd = new Npgsql.NpgsqlCommand($"SELECT {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Id} FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag.IsEmergency}", conn);
    return await cmd.ExecuteScalarAsync() is Guid g ? g : Guid.Empty;
}

static async Task<Guid> UserIdOfAsync(HasmDatabaseOptions options, string normalizedLogin)
{
    await using var conn = new NpgsqlConnection(options.BuildSystemConnectionString(admin: true));
    await conn.OpenAsync();
    await using var cmd = new NpgsqlCommand($"SELECT {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Id} FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Login} = @l", conn);
    cmd.Parameters.AddWithValue("l", normalizedLogin);
    return await cmd.ExecuteScalarAsync() is Guid id ? id : Guid.Empty;
}

static async Task<int> BackupCommandAsync(string command, string[] args, Guid companyId, bool keep, HasmDatabaseOptions options, IConfiguration configuration, RestoreArgs restore, ReplicateArgs replicate)
{
    const int Ok = 0, Failed = 1, BadConfig = 3, InProgress = 4, Warnings = 8;
    var backupOptions = BackupOptions.FromConfiguration(configuration);
    var trail = AuditTrail.FromOptions(AuditOptions.FromConfiguration(configuration), TimeProvider.System, AnchorWatch.Instance);
    var systemConnection = options.BuildSystemConnectionString(admin: true);
    // review M4 of #116: the audit and backup signing key directories are protected like the attachment and encryption ones
    IReadOnlyList<string?> protectedDirs = [AuditOptions.FromConfiguration(configuration).KeyDirectory, backupOptions.SigningKeyDirectory];
    var service = new CompanyBackupService(options, AttachmentOptions.FromConfiguration(configuration), EncryptionOptions.FromConfiguration(configuration), protectedDirectories: protectedDirs);
    BackupMaterial? material = null;
    try
    {
        if (command is "backup-company" or "backup-run")
        {
            // slice 5 (D-095): encrypted and signed by default; an unencrypted set only with the exact DEV/TEST acknowledgement, never silently
            if (BackupGuard.Resolve(backupOptions) == BackupProtection.Encrypted) material = BackupMaterialLoader.Load(backupOptions);
            else Console.Error.WriteLine($"WARNING {BackupGuard.DegradedStatus}: the set is NOT encrypted or signed (Hasm__Backup__UnencryptedDevTestOnly); never use this in production (D-088).");
        }
        switch (command)
        {
            case "backup-company":
            {
                IReadOnlyList<string> missingKeys;
                if (material is not null)
                {
                    var e = await service.BackupCompanyEncryptedAsync(companyId, args[2], material);
                    Console.WriteLine($"Encrypted, signed backup of company {companyId} written and verified: {e.Manifest.Files.Count - 1} attachment file(s), {e.Manifest.Company!.KeyIdsRequired.Count} key id(s) needed, company migration level {e.Manifest.Company.CompanyMigrationVersion:0000}; recovery key {e.Manifest.RecoveryKeyId}, signing key {e.Manifest.SigningKeyId}.");
                    missingKeys = e.MissingKeyIds;
                }
                else
                {
                    var r = await service.BackupCompanyAsync(companyId, args[2]);
                    Console.WriteLine($"UNENCRYPTED (DEV/TEST only) backup of company {companyId} written and verified: {r.Manifest.Attachments.Count} attachment file(s), {r.Manifest.KeyIdsRequired.Count} key id(s) needed, company migration level {r.Manifest.CompanyMigrationVersion:0000}.");
                    if (r.StagingFoldersSwept > 0) Console.WriteLine($"Stale staging folder(s) of earlier runs removed: {r.StagingFoldersSwept}.");
                    missingKeys = r.MissingKeyIds;
                }
                Console.WriteLine("Back up the key directories with backup-keys (D-087); never alongside the sets.");
                if (missingKeys.Count == 0) return Ok;
                Console.Error.WriteLine($"WARNING key_ids_missing: the key directory lacks {missingKeys.Count} key id(s) the set needs: {string.Join(", ", missingKeys)}.");
                return Warnings;
            }
            case "trial-restore-company":
            {
                // slice 5: an encrypted set needs the operator's recovery key and trust list; an unencrypted set is accepted only under THIS reader's DEV/TEST acknowledgement (D-095, review M1)
                // slice 8 (D-184): a trial restore never writes its attachment staging into, or around, a configured backup destination
                BackupDestinations.RefuseInsideDestination(args[3], BackupDestinations.FromConfiguration(configuration));
                // (checked before any key is loaded or anything is restored)
                RestoreKeys? keys = null;
                if (CompanyBackupService.IsEncryptedSet(args[1])) keys = restore.RecoveryKeyFile is null ? throw new BackupException("recovery_key_required") : LoadRestoreKeys(restore);
                else if (!BackupGuard.UnencryptedReadAllowed(backupOptions)) throw new BackupException("unencrypted_set_refused");
                else Console.Error.WriteLine($"WARNING {BackupGuard.DegradedStatus}: restoring an UNENCRYPTED, unsigned set (DEV/TEST only).");
                TrialRestoreResult r;
                try { r = await service.TrialRestoreAsync(args[1], companyId, args[3], keep, keys, allowUnencrypted: keys is null && BackupGuard.UnencryptedReadAllowed(backupOptions)); }
                finally { keys?.Recovery.Dispose(); }
                Console.WriteLine($"Trial restore of company {companyId}: {r.Verdict switch { TrialRestoreVerdict.Ok => "OK", TrialRestoreVerdict.OkWithWarnings => "OK WITH WARNINGS", _ => "FAILED" }}.");
                Console.WriteLine($"Attachment files restored: {r.AttachmentFiles} (without a row: {r.UnreferencedFiles}); company migration level {(r.MigrationVersion is { } v ? v.ToString("0000") : "unknown")}.");
                foreach (var f in r.Failures) Console.WriteLine($"  [FAILURE] {f.Code} count={f.Count}");
                foreach (var w in r.Warnings) Console.WriteLine($"  [WARNING] {w.Code} count={w.Count}");
                Console.WriteLine(r.KeptFile is { } kept
                    ? $"The trial database was KEPT; it is recorded in {kept} (owner-only). Remove it with: drop-trial-restore {kept}"
                    : "The trial database was dropped. Nothing was registered and no live database or folder was touched.");
                Console.WriteLine($"Measured trial restore time: {r.Elapsed.TotalSeconds:0.0} s (record it in the drill log; see docs/DEVELOPMENT.md).");
                Console.WriteLine("This is a trial restore: the cutover and the audited restore acknowledgement are not available (BLOCKED).");
                // D-118: a restore operation; the system-stream event names the operator, key ids, the company and a TAG of the trial database (never its name). Fail closed when it cannot be written.
                if (!await TryAuditAsync(systemConnection, trail, BackupAuditEvents.TrialRestore,
                    $"trial restore operator={BackupAudit.Operator()} company={companyId:D} outcome=completed verdict={r.Verdict.ToString().ToLowerInvariant()} encrypted={(r.Encrypted ? "yes" : "no")} recovery={r.RecoveryKeyId ?? "none"} signing={r.SigningKeyId ?? "none"} db={r.DatabaseTag ?? "none"} kept={(r.KeptFile is null ? "no" : "yes")}",
                    companyId)) return Failed;
                return r.Verdict switch { TrialRestoreVerdict.Ok => Ok, TrialRestoreVerdict.OkWithWarnings => Warnings, _ => Failed };
            }
            case "backup-recovery-test":
            {
                var keys = LoadRestoreKeys(restore);
                var work = Path.Combine(Path.GetTempPath(), "hasm-recovery-test-" + Guid.NewGuid().ToString("N"));
                RecoveryTestResult t;
                try { t = await new RecoveryTestService(options, AttachmentOptions.FromConfiguration(configuration), EncryptionOptions.FromConfiguration(configuration)).RunAsync(args[1], keys, restore.KeysExport, work); }
                finally { keys.Recovery.Dispose(); }
                Console.WriteLine($"Recovery test of run {t.RunId}: {(t.Passed ? "PASSED" : "FAILED")} in {t.Elapsed.TotalSeconds:0.0} s; recovery key {t.RecoveryKeyId}, signing key {t.SigningKeyId}; {t.Companies.Count} company set(s) restored into disposable databases (dropped); key export {(t.KeyExportChecked ? "checked" : "NOT checked")}.");
                foreach (var f in t.Failures) Console.WriteLine($"  [FAILURE] {f.Code} count={f.Count}");
                foreach (var w in t.Warnings) Console.WriteLine($"  [WARNING] {w.Code} count={w.Count}");
                if (!await TryAuditAsync(systemConnection, trail, BackupAuditEvents.RecoveryTest,
                    $"recovery test operator={BackupAudit.Operator()} run={t.RunId} outcome=completed verdict={(t.Passed ? "passed" : "failed")} recovery={t.RecoveryKeyId} signing={t.SigningKeyId} key_export={(t.KeyExportChecked ? "yes" : "no")} db={string.Join(',', t.DatabaseTags)} companies={string.Join(',', t.Companies.Select(c => c.ToString("N")))}"))
                    return Failed;
                if (!t.Passed) return Failed;
                RecoveryTestService.WriteProof(args[1], t, DateTimeOffset.UtcNow);
                Console.WriteLine($"recovery-test.json written to the run folder: backup-status now counts recovery key {t.RecoveryKeyId} as tested (D-085). Remove the private-key file from this machine now (runbook).");
                return t.Warnings.Count == 0 ? Ok : Warnings;
            }
            case "backup-run":
            {
                // slice 8 (D-183, D-184): the destinations are read and checked BEFORE anything is written; an invalid or unsafe configuration is exit 3 and is never skipped
                var destinations = await CheckedDestinationsAsync(args[1], configuration, backupOptions, systemConnection, trail);
                var (report, runDir) = await new BackupRunService(options, AttachmentOptions.FromConfiguration(configuration), EncryptionOptions.FromConfiguration(configuration), protectedDirectories: protectedDirs).RunAsync(args[1], material);
                Console.WriteLine($"Backup run {report.RunId}: {report.Verdict.ToUpperInvariant()} in {report.DurationMs / 1000.0:0.0} s; written to {runDir} (run.json written last).");
                Console.WriteLine($"System database: {report.System.Outcome}{(report.System.Code is { } sc ? $" ({sc})" : "")}, {report.System.DurationMs / 1000.0:0.0} s; data excluded: {string.Join(", ", report.Excluded)}.");
                foreach (var c in report.Companies) Console.WriteLine($"  Company {c.CompanyId}: {c.Outcome}{(c.Code is { } cc ? $" ({cc})" : "")}, {c.DurationMs / 1000.0:0.0} s, {c.AttachmentFiles} attachment file(s)");
                if (report.Skipped > 0) Console.WriteLine($"  Not Ready (skipped): {report.Skipped}");
                foreach (var w in report.Warnings ?? []) Console.Error.WriteLine($"WARNING {w}: the run lock connection was lost during the run (check idle_session_timeout of the admin role and the network); the sets were written and verified.");
                if (report.MissingKeyIds.Count > 0) Console.Error.WriteLine($"WARNING key_ids_missing: the key directory lacks {report.MissingKeyIds.Count} key id(s) the sets need: {string.Join(", ", report.MissingKeyIds)}.");
                Console.WriteLine(material is not null
                    ? "The run is encrypted to the offline recovery key and signed (run.status.json is the only readable file). Back up the key directories with backup-keys. The run is not one point in time across databases."
                    : $"{BackupGuard.DegradedStatus}: the run is NOT encrypted; DEV/TEST only. The run is not one point in time across databases.");
                var runExit = report.Verdict switch { "ok" => Ok, "partial" => Warnings, _ => Failed };
                if (destinations.Count == 0) return runExit;
                return BackupSeverity.Worst(runExit, await ReplicateAfterRunAsync(destinations, args[1], report, material is not null, options, backupOptions, ProtectedDirectoriesOf(configuration, backupOptions), systemConnection, trail));
            }
            case "backup-replica-verify":
            {
                var destinations = await CheckedDestinationsAsync(null, configuration, backupOptions, systemConnection, trail);
                if (destinations.Count == 0)
                {
                    Console.Error.WriteLine("backup-replica-verify: no backup destination is configured (Hasm__Backup__Destinations); nothing to verify.");
                    return BadConfig;
                }
                var trust = RequireTrust(backupOptions);
                var outcomes = await new ReplicaVerifyService(options, trust, new SystemReplicaEvents(systemConnection, trail)).VerifyAsync(destinations, new ReplicaVerifyRequest(replicate.Destination, replicate.All));
                foreach (var o in outcomes)
                    Console.WriteLine($"Re-verification {o.RunId} at destination {o.DestinationId}: {o.Result.ToUpperInvariant()}{(o.Check is { } c ? $" ({c})" : "")}"
                        + (o.Result == "corrupt" ? (o.Reported ? "; reported (audit 2042); the copy is left exactly as it is: move the folder away, then run backup-replicate" : "; already reported earlier (no new 2042); the copy is left as it is") : ""));
                var bad = outcomes.Count(o => !o.IsVerified);
                Console.WriteLine($"Re-verification: {outcomes.Count(o => o.IsVerified)} copy(ies) verified again, {bad} not ({(replicate.All ? "every run folder" : "default selection: newest copy, newest per company, held and pinned runs")}).");
                // review U2 of PR 214: where the hard-link count could not be read nothing is claimed about independence, and the operator is told once
                var unavailable = outcomes.Any(o => o.LinkCheckUnavailable);
                if (unavailable) Console.WriteLine("  [WARNING] link_check_unavailable (the hard-link count of the copies could not be read on this platform, so their independence from other storage was not checked)");
                return bad > 0 ? Failed : unavailable ? Warnings : Ok;
            }
            case "backup-replicate":
            {
                var destinations = await CheckedDestinationsAsync(args[1], configuration, backupOptions, systemConnection, trail);
                if (destinations.Count == 0)
                {
                    Console.Error.WriteLine("backup-replicate: no backup destination is configured (Hasm__Backup__Destinations); nothing to copy.");
                    return BadConfig;
                }
                var trust = RequireTrust(backupOptions);
                var result = await new ReplicationService(options, trust, new SystemReplicaEvents(systemConnection, trail)) { ProtectedDirectories = ProtectedDirectoriesOf(configuration, backupOptions) }
                    .ReplicateAsync(args[1], destinations, new ReplicationRequest(replicate.Run, replicate.Destination, replicate.NewestFirst));
                PrintOutcomes(result.Outcomes);
                Console.WriteLine($"Replication pass: {result.Outcomes.Count(o => o.IsVerified)} copy(ies) verified, {result.Outcomes.Count(o => !o.IsVerified)} failed; {result.NotReplicable} run(s) of the primary are never replicated (failed, unsigned, unencrypted or unclean).");
                var selected = replicate.Destination is null ? destinations : [.. destinations.Where(d => d.Destination.Id == replicate.Destination)];
                var reports = ReplicaStatusReport.Evaluate(selected, args[1], trust, DateTimeOffset.UtcNow, TimeSpan.FromHours(26));
                foreach (var line in reports.SelectMany(r => r.Lines)) Console.WriteLine(line);
                var failed = result.Outcomes.Any(o => !o.IsVerified);
                var replicationExit = failed ? (result.Outcomes.Any(o => o.IsVerified) ? Warnings : Failed) : Ok;
                return BackupSeverity.Worst(new[] { replicationExit }.Concat(reports.Select(r => r.ExitCode)));
            }
            default: // drop-trial-restore
                await service.DropTrialRestoreAsync(args[1]);
                Console.WriteLine("The kept trial database was dropped and its file removed.");
                return Ok;
        }
    }
    catch (BackupException ex)
    {
        Console.Error.WriteLine($"{command} stopped ({ex.Code}{(ex.Cause is null ? "" : $", cause {ex.Cause}")}).");
        // review L3 of #128 (D-118): a REFUSED trial restore or recovery test is a restore attempt and is audited too (outcome refused, the code; never a name)
        if (command is "trial-restore-company")
            await TryAuditAsync(systemConnection, trail, BackupAuditEvents.TrialRestore,
                $"trial restore operator={BackupAudit.Operator()} company={companyId:D} outcome=refused code={(BackupRunFiles.IsCode(ex.Code) ? ex.Code : "refused")}", companyId);
        else if (command is "backup-recovery-test")
            await TryAuditAsync(systemConnection, trail, BackupAuditEvents.RecoveryTest,
                $"recovery test operator={BackupAudit.Operator()} run={(BackupRunFiles.IsRunId(Path.GetFileName(Path.TrimEndingDirectorySeparator(args[1]))) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(args[1])) : "unknown")} outcome=refused code={(BackupRunFiles.IsCode(ex.Code) ? ex.Code : "refused")}");
        return ex.Code switch
        {
            "attachment_storage_not_configured" or "database_not_configured" or "destination_config_invalid" or "retention_below_minimum"
                or "symbolic_link_refused" or "destination_duplicate" or "destination_overlaps_source" or "destination_unknown" or "invalid_run_id" => BadConfig,
            // slice 5 (D-095): encryption is the default; a missing or contradictory configuration is a configuration error, never a silent fallback
            "backup_encryption_not_configured" or "unencrypted_ack_invalid" or "unencrypted_ack_with_recovery_key" or "recovery_key_invalid" or "signing_key_unavailable" => BadConfig,
            "company_busy" or "run_in_progress" or "destination_busy" or "retention_in_progress" => InProgress,
            _ => Failed,
        };
    }
    catch (PostgresException ex)
    {
        Console.Error.WriteLine($"{command} failed: PostgreSQL error {ex.SqlState}.");
        return Failed;
    }
}

// Phase 4.3 slice 8 (S8b): destinations and replication for backup-run and backup-replicate.
static async Task<IReadOnlyList<CheckedDestination>> CheckedDestinationsAsync(string? primaryRoot, IConfiguration configuration, BackupOptions backupOptions, string systemConnection, AuditTrail trail)
{
    try
    {
        var configured = BackupDestinations.FromConfiguration(configuration);
        return BackupDestinations.Check(configured, primaryRoot, ProtectedDirectoriesOf(configuration, backupOptions));
    }
    catch (BackupException ex) when (ex.Code is "destination_config_invalid" or "retention_below_minimum" or "symbolic_link_refused" or "destination_duplicate" or "destination_overlaps_source")
    {
        // D-188: a refused destination is audited (best effort: the command is refused anyway and nothing was written); the cause names an id, never a path
        var id = ex.Cause is { } c && c.StartsWith("destination ", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(c[12..], @"^[a-z0-9-]{1,32}\z") ? c[12..] : null;
        try { await new SystemReplicaEvents(systemConnection, trail).RefusedAsync(id, ex.Code, CancellationToken.None); }
        catch (Exception audit) when (audit is AuditConfigurationException or AuditUnavailableException or NpgsqlException or InvalidOperationException) { Console.Error.WriteLine("The system audit event 2043 could not be written; the refusal stands."); }
        throw;
    }
}

// review L1 of #214: without a trusted signing key nothing can be verified; a command that needs verification refuses as a configuration error instead of reporting every copy corrupt
static SigningTrust RequireTrust(BackupOptions backupOptions)
{
    var trust = BackupMaterialLoader.ServerTrust(backupOptions);
    if (trust is null || trust.Count == 0) throw new BackupException("signing_key_unavailable");
    return trust;
}

static IReadOnlyList<string?> ProtectedDirectoriesOf(IConfiguration configuration, BackupOptions backupOptions) =>
    [AttachmentOptions.FromConfiguration(configuration).StorageDirectory, EncryptionOptions.FromConfiguration(configuration).KeyDirectory, AuditOptions.FromConfiguration(configuration).KeyDirectory, backupOptions.SigningKeyDirectory];

static void PrintOutcomes(IEnumerable<ReplicaOutcome> outcomes)
{
    foreach (var o in outcomes)
        Console.WriteLine($"Replication {o.RunId} -> destination {o.DestinationId}: {o.Result.ToUpperInvariant()}{(o.Code is { } c ? $" ({c})" : "")}"
            + (o.IsVerified ? $", {o.Files} file(s), {o.Bytes} byte(s), {o.DurationMs / 1000.0:0.0} s (verified by read-back after flush)" : ""));
}

// After a run: copy it to every destination, then the exit code is the worst (1 > 8 > 0) of the replication result of THIS run and the destinations' status after the copy (D-186); the run's own code is combined by the caller.
static async Task<int> ReplicateAfterRunAsync(IReadOnlyList<CheckedDestination> destinations, string primaryRoot, BackupRunReport report, bool encrypted, HasmDatabaseOptions options, BackupOptions backupOptions, IReadOnlyList<string?> protectedDirectories, string systemConnection, AuditTrail trail)
{
    var trust = BackupMaterialLoader.ServerTrust(backupOptions) ?? new SigningTrust([]);
    var replicationExit = 0;
    if (report.Verdict == "failed") Console.WriteLine("The run failed and is not replicated (D-182); the destinations are reported as they are.");
    else
    {
        var result = await new ReplicationService(options, trust, new SystemReplicaEvents(systemConnection, trail)) { ProtectedDirectories = protectedDirectories }.ReplicateAsync(primaryRoot, destinations, new ReplicationRequest(report.RunId));
        PrintOutcomes(result.Outcomes);
        replicationExit = ReplicationService.ReplicationCode(result.Outcomes, report.RunId, destinations.Count);
        if (replicationExit != 0) Console.Error.WriteLine($"WARNING {(replicationExit == 1 ? "replication_failed" : "replication_incomplete")}: not every configured destination holds a verified copy of run {report.RunId}.");
        if (!encrypted) Console.Error.WriteLine("WARNING replica_unencrypted_refused: an unencrypted DEV/TEST run is never copied (D-088).");
    }
    var reports = ReplicaStatusReport.Evaluate(destinations, primaryRoot, trust, DateTimeOffset.UtcNow, TimeSpan.FromHours(26));
    foreach (var line in reports.SelectMany(r => r.Lines)) Console.WriteLine(line);
    return BackupSeverity.Worst(new[] { replicationExit }.Concat(reports.Select(r => r.ExitCode)));
}

// Phase 4.3 slice 5 key commands (D-087, D-092, D-094, D-118). Interim mode: operating-system access, no named administrator with MFA until Phase 4.1 (D-099; a dated limitation). Both write a
// system-stream audit event; when it cannot be written the command fails closed and removes what it created.
static async Task<int> BackupKeyCommandAsync(string command, string[] args, HasmDatabaseOptions options, IConfiguration configuration, AuditOptions auditOptions)
{
    const int Ok = 0, Failed = 1, BadConfig = 3;
    var backupOptions = BackupOptions.FromConfiguration(configuration);
    var encryption = EncryptionOptions.FromConfiguration(configuration);
    var attachments = AttachmentOptions.FromConfiguration(configuration);
    var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
    var system = options.BuildSystemConnectionString(admin: true);
    try
    {
        if (command == "backup-signing-keygen")
        {
            if (backupOptions.SigningKeyDirectory is not { } dir || !Path.IsPathFullyQualified(dir)) { Console.Error.WriteLine("Hasm__Backup__SigningKeyDirectory (absolute) is required."); return BadConfig; }
            KeyExport.CheckDestination(dir, [attachments.StorageDirectory, encryption.KeyDirectory, auditOptions.KeyDirectory]);
            var (keyId, publicPem) = BackupSigningKeys.Generate(dir);
            try { await BackupAudit.WriteAsync(system, trail, BackupAuditEvents.SigningKeyGenerated, $"backup signing key generated operator={BackupAudit.Operator()} signing={keyId}"); }
            catch
            {
                foreach (var f in new[] { keyId + BackupSigningKeys.PrivateSuffix, keyId + BackupSigningKeys.PublicSuffix }) try { File.Delete(Path.Combine(dir, f)); } catch (IOException) { }
                throw;
            }
            Console.WriteLine($"Backup signing key {keyId} created (owner-only; the private key never leaves this directory and is never exported).");
            Console.WriteLine($"Public key SHA-256: {Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(publicPem)))}. Record it in the recovery kit.");
            Console.WriteLine($"Set Hasm__Backup__SigningKeyId={keyId} to use it, then run backup-keys so the recovery kit holds the new public key (D-093).");
            return Ok;
        }
        // backup-keys: always needs the recovery key and the signing key, even when the DEV/TEST acknowledgement is set (D-095)
        if (BackupGuard.Resolve(backupOptions) != BackupProtection.Encrypted) throw new BackupException("backup_encryption_not_configured");
        if (encryption.KeyDirectory is null) { Console.Error.WriteLine("Hasm__Encryption__KeyDirectory is required."); return BadConfig; }
        var destination = KeyExport.CheckDestination(args[1], [attachments.StorageDirectory, encryption.KeyDirectory, auditOptions.KeyDirectory, backupOptions.SigningKeyDirectory]);
        // slice 8 (D-184, D-087): the key export never lies inside, or contains, a configured backup destination
        BackupDestinations.RefuseInsideDestination(destination, BackupDestinations.FromConfiguration(configuration));
        var material = BackupMaterialLoader.Load(backupOptions);
        KeyExportManifest m;
        try { m = await KeyExport.WriteAsync(destination, encryption.KeyDirectory, auditOptions.KeyDirectory, backupOptions.SigningKeyDirectory!, material, DateTimeOffset.UtcNow); }
        finally { material.Recovery.Dispose(); material.Signer.Dispose(); }
        try
        {
            await BackupAudit.WriteAsync(system, trail, BackupAuditEvents.KeysExported, $"backup keys exported operator={BackupAudit.Operator()} recovery={m.RecoveryKeyId} signing={m.SigningKeyId} "
                + $"encryption={string.Join(',', m.EncryptionKeyIds)} audit={string.Join(',', m.AuditKeyIds)} signing_public={string.Join(',', m.SigningPublicKeyIds)}");
        }
        catch { try { Directory.Delete(destination, true); } catch (IOException) { } throw; }
        Console.WriteLine($"Key export written and verified to {args[1]}: {m.EncryptionKeyIds.Count} encryption key(s), {m.AuditKeyIds.Count} audit key(s), {m.SigningPublicKeyIds.Count} signing PUBLIC key(s); encrypted to recovery key {m.RecoveryKeyId}, signed by {m.SigningKeyId}.");
        Console.WriteLine($"Move it to the recovery kit, away from the backup sets; keep {KeyExport.TrustListName} with every kit copy and mark retired or compromised signing keys there (D-093). Signing private keys are never exported.");
        return Ok;
    }
    catch (BackupException ex)
    {
        Console.Error.WriteLine($"{command} stopped ({ex.Code}); nothing usable was written.");
        return ex.Code is "backup_encryption_not_configured" or "recovery_key_invalid" or "signing_key_unavailable" or "destination_config_invalid" or "retention_below_minimum" ? BadConfig : Failed;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{command} stopped: the key files could not be written (existing keys are never overwritten); nothing usable was written.");
        return Failed;
    }
}

// layout-check --root <data root> plus optional --program-root, --service-name, --service-account, --acl-json; each option at most once. Windows paths are validated by the layout rules, not by the host's path parser.
bool ParseSupportBundleArgs()
{
    // support-bundle --out <abs dir> [--log-dir <abs dir>] [--passphrase-stdin]
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (var i = 1; i < args.Length;)
    {
        if (!seen.Add(args[i])) return false;
        if (args[i] == "--passphrase-stdin") { bundlePassStdin = true; i++; continue; }
        if (i + 1 >= args.Length || !Path.IsPathFullyQualified(args[i + 1])) return false;
        switch (args[i]) { case "--out": bundleOutDir = args[i + 1]; break; case "--log-dir": bundleLogDir = args[i + 1]; break; default: return false; }
        i += 2;
    }
    return bundleOutDir is not null;
}

bool ParseLayoutCheckArgs()
{
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (var i = 1; i < args.Length; i += 2)
    {
        if (i + 1 >= args.Length || !seen.Add(args[i]) || string.IsNullOrWhiteSpace(args[i + 1])) return false;
        var v = args[i + 1];
        switch (args[i])
        {
            case "--root": layoutRoot = v; break;
            case "--program-root": layoutProgramRoot = v; break;
            case "--service-name": layoutServiceName = v; break;
            case "--service-account": layoutServiceAccount = v; break;
            case "--service-account-sid": layoutServiceSid = v; break;
            case "--acl-json" when Path.IsPathFullyQualified(v): layoutAclJson = v; break;
            default: return false;
        }
    }
    return layoutRoot is not null;
}

// update-preflight takes the update-verify arguments (package, --trust, stated facts) plus --install-dir and --db-space-ack (check 7); update-verify refuses those two (L-1). It additionally reads the live journals (read-only).
bool ParseUpdatePreflightArgs() => ParseUpdateVerifyArgs(allowSpaceOptions: true);

// update-verify <package> --trust <file> plus optional stated facts, each option at most once.
bool ParseUpdateVerifyArgs(bool allowSpaceOptions)
{
    if (args.Length < 4 || !Path.IsPathFullyQualified(args[1])) return false;
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (var i = 2; i < args.Length; i += 2)
    {
        if (i + 1 >= args.Length || !seen.Add(args[i])) return false;
        var v = args[i + 1];
        bool Num(out int n) => int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n);
        switch (args[i])
        {
            case "--trust" when Path.IsPathFullyQualified(v): updateTrustFile = v; break;
            case "--install-dir" when allowSpaceOptions && Path.IsPathFullyQualified(v): updateInstallDir = v; break;
            case "--db-space-ack" when allowSpaceOptions && !string.IsNullOrWhiteSpace(v): updateDbSpaceAck = v; break;
            case "--installed-version": updateEnv = updateEnv with { InstalledVersion = v }; break;
            case "--platform": updateEnv = updateEnv with { Platform = v }; break;
            case "--desktop-version": updateEnv = updateEnv with { DesktopClientVersion = v }; break;
            case "--postgres-major" when Num(out var pg): updateEnv = updateEnv with { PostgresMajor = pg }; break;
            case "--system-level" when Num(out var sl): updateEnv = updateEnv with { SystemLevel = sl }; break;
            case "--company-level" when Num(out var cl): updateEnv = updateEnv with { CompanyLevel = cl }; break;
            case "--api-level" when Num(out var al): updateEnv = updateEnv with { ApiCompatibilityLevel = al }; break;
            default: return false;
        }
    }
    return updateTrustFile is not null;
}

// encryption-key-retirement-report: one or more absolute backup roots, then the optional attestation --all-backup-copies-listed, then an optional --json <file>.
bool ParseRetirementArgs()
{
    var end = args.Length;
    if (end >= 4 && args[end - 2] == "--json" && Path.IsPathFullyQualified(args[end - 1])) { planJson = args[end - 1]; end -= 2; }
    if (end >= 3 && args[end - 1] == "--all-backup-copies-listed") { retirementScopeAttested = true; end--; }
    for (var i = 1; i < end; i++)
        if (!Path.IsPathFullyQualified(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal)) return false;
    retirementRoots = [.. args[1..end].Distinct(StringComparer.Ordinal)];
    return retirementRoots.Count >= 1;
}

// backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first] (slice 8, S8b); each option at most once.
bool ParseRetentionPlanFlags()
{
    // backup-retention-plan <root> [--destination <id>] [--json <absolute file>] (each at most once)
    for (var i = 2; i < args.Length; i += 2)
    {
        if (i + 1 >= args.Length) return false;
        switch (args[i])
        {
            case "--json" when planJson is null && Path.IsPathFullyQualified(args[i + 1]): planJson = args[i + 1]; break;
            case "--destination" when retentionDestination is null && args[i + 1].Length is >= 1 and <= 64 && args[i + 1].All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_'): retentionDestination = args[i + 1]; break;
            default: return false;
        }
    }
    return true;
}

bool ParseRetentionApplyFlags()
{
    // backup-retention-apply <root> [--destination <id>]: the id is a label for the audit tokens; the gate stays closed (S8d-2), so nothing is read or deleted either way
    for (var i = 2; i < args.Length; i += 2)
    {
        if (i + 1 >= args.Length) return false;
        switch (args[i])
        {
            case "--destination" when retentionDestination is null && args[i + 1].Length is >= 1 and <= 64 && args[i + 1].All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_'): retentionDestination = args[i + 1]; break;   // the same id rule as backup-retention-plan
            default: return false;
        }
    }
    return true;
}

bool ParseReplicateArgs()
{
    if (args.Length < 2 || !Path.IsPathFullyQualified(args[1])) return false;
    for (var i = 2; i < args.Length; i++)
    {
        var value = i + 1 < args.Length ? args[i + 1] : null;
        switch (args[i])
        {
            case "--run" when replicateRun is null && value is not null && BackupRunFiles.IsRunId(value): replicateRun = value; i++; break;
            case "--destination" when replicateDestination is null && value is not null && System.Text.RegularExpressions.Regex.IsMatch(value, @"^[a-z0-9-]{1,32}\z"): replicateDestination = value; i++; break;
            case "--newest-first" when !replicateNewestFirst: replicateNewestFirst = true; break;
            default: return false;
        }
    }
    return true;
}

// backup-replica-verify [--destination <id>] [--all] (slice 8, S8c); each option at most once.
bool ParseVerifyArgs()
{
    for (var i = 1; i < args.Length; i++)
    {
        var value = i + 1 < args.Length ? args[i + 1] : null;
        switch (args[i])
        {
            case "--destination" when replicateDestination is null && value is not null && System.Text.RegularExpressions.Regex.IsMatch(value, @"^[a-z0-9-]{1,32}\z"): replicateDestination = value; i++; break;
            case "--all" when !verifyAll: verifyAll = true; break;
            default: return false;
        }
    }
    return true;
}

// The options of backup-hold-place (slice 6): exactly one scope, an optional date range for a company, and a reason.
bool ParseHoldFlags()
{
    for (var i = 1; i < args.Length; i++)
    {
        var value = i + 1 < args.Length ? args[i + 1] : null;
        switch (args[i])
        {
            case "--run" when holdRun is null && value is not null && BackupRunFiles.IsRunId(value): holdRun = value; i++; break;
            case "--company" when holdCompany is null && Guid.TryParse(value, out var g) && g != Guid.Empty: holdCompany = g; i++; break;
            case "--from" when holdFrom is null && DateOnly.TryParseExact(value, "yyyy-MM-dd", out var f): holdFrom = f; i++; break;
            case "--to" when holdTo is null && DateOnly.TryParseExact(value, "yyyy-MM-dd", out var t): holdTo = t; i++; break;
            case "--reason" when holdReason is null && !string.IsNullOrWhiteSpace(value): holdReason = value; i++; break;
            default: return false;
        }
    }
    return (holdRun is null) != (holdCompany is null) && holdReason is not null && (holdCompany is not null || (holdFrom is null && holdTo is null));
}

// The encryption-key retirement report (D-179..D-181). Read-only; no audit event (it changes nothing; retiring a key is a separate, independently approved operation, D-080(6)).
static async Task<int> KeyRetirementCommandAsync(IReadOnlyList<string> roots, bool scopeAttested, HasmDatabaseOptions options, IConfiguration configuration, string? json)
{
    const int Ok = 0, Failed = 1, BadConfig = 3, Incomplete = 8;
    var encryption = EncryptionOptions.FromConfiguration(configuration);
    if (encryption.KeyDirectory is null) { Console.Error.WriteLine($"{EncryptionOptions.SectionName}:KeyDirectory is required."); return BadConfig; }
    var service = new EncryptionKeyRetirementService(options, AttachmentOptions.FromConfiguration(configuration), Hasm.Infrastructure.Imports.ImportOptions.FromConfiguration(configuration), encryption);
    KeyRetirementReport report;
    try { report = await service.ReportAsync(FileKekRing.ListKeyIds(encryption.KeyDirectory), encryption.ActiveKeyId, roots, BackupMaterialLoader.ServerTrust(BackupOptions.FromConfiguration(configuration)), scopeAttested); }
    catch (Exception ex) when (ex is Npgsql.NpgsqlException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine("encryption-key-retirement-report stopped: the system database or a key directory could not be read."); return Failed; }
    foreach (var k in report.Keys)
        Console.WriteLine(k.Retirable
            ? $"  {k.KeyId} RETIRABLE WITHIN THE SCANNED SCOPE (retiring it needs independent approval, D-080(6); keep it with every older backup kit)"
            : $"  {k.KeyId} keep: {string.Join(", ", k.Reasons)}");
    foreach (var b in report.Blockers) Console.WriteLine($"  [BLOCKER] {b}");
    // the scope, printed with EVERY report (review H1 of PR 182): what was read and what the tool cannot see
    Console.WriteLine($"Scope: the live sensitive attachments and import originals of every registered company, and EVERY run present (also one that retention would delete) in ONLY these {roots.Count} backup root(s):");
    foreach (var root in roots) Console.WriteLine($"  {root}");
    Console.WriteLine("NOT seen: any other backup destination or copy (another disk, an off-site or offline copy), standalone backup-company sets (they can hold attachment envelopes under a key), "
        + "uploads in flight and orphan files. Inside a root only run folders (named by a run id) are read: any other entry there (a run moved or copied under another name, a nested folder, "
        + "a hidden entry, a file) is a blocker (backup_root_unrecognised_entry), never \"not needed\"; so is anything in .retention other than retention tombstones, and anything "
        + "inside a run folder that a run does not hold, such as another run copied into it (backup_run_unrecognised_content).");
    Console.WriteLine(scopeAttested
        ? "The operator attested (--all-backup-copies-listed) that the roots above are every place a backup of this installation is kept. If that is not true, do not retire any key."
        : "No attestation (--all-backup-copies-listed) was given that the roots above are every place a backup is kept: the tool cannot know, so no key is reported retirable.");
    Console.WriteLine($"Generated {report.GeneratedUtc:yyyy-MM-ddTHH:mm:ssZ} (UTC). The report describes that moment only.");
    Console.WriteLine(report.Complete
        ? $"Encryption-key retirement report (D-181): {report.Keys.Count} key(s), {report.Keys.Count(k => k.Retirable)} retirable within the scanned scope."
        : $"Encryption-key retirement report (D-181) INCOMPLETE ({report.Blockers.Count} blocker(s)): no key may be retired.");
    if (json is not null)
    {
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        AuditFilePermissions.CreateOwnerOnlyFile(json, bytes);
        Console.WriteLine($"Report written to {json}.");
    }
    return report.Complete ? Ok : Incomplete;
}

// Phase 4.3 slice 6 retention commands (D-130..D-139). Interim mode: operating-system access (dated limitation); every command writes its audit event and fails closed when it cannot.
static async Task<int> RetentionCommandAsync(string command, string[] args, HasmDatabaseOptions options, IConfiguration configuration, AuditOptions auditOptions, string? planJson, BackupHoldRequest hold, string? destinationId = null)
{
    const int Ok = 0, Failed = 1, BadConfig = 3, InProgress = 4;
    var backupOptions = BackupOptions.FromConfiguration(configuration);
    var retention = RetentionOptions.FromConfiguration(configuration);
    var trail = AuditTrail.FromOptions(auditOptions, TimeProvider.System, AnchorWatch.Instance);
    var systemConnection = options.BuildSystemConnectionString(admin: true);
    var service = new RetentionService(options, retention);
    try
    {
        switch (command)
        {
            case "backup-hold-place":
            {
                var id = await new BackupHoldStore(options, trail).PlaceAsync(hold.Run, hold.Company, hold.From, hold.To, hold.Reason!, BackupAudit.Operator());
                Console.WriteLine($"Backup legal hold {id:D} placed ({(hold.Run is not null ? $"run {hold.Run}" : $"company {hold.Company:D}, runs started {hold.From?.ToString("yyyy-MM-dd") ?? "any time"} to {hold.To?.ToString("yyyy-MM-dd") ?? "any time"}")}). It takes effect at once.");
                Console.WriteLine("It cannot be released by this tool until the Phase 4.1 named login and independent approval exist (D-134).");
                return Ok;
            }
            case "backup-hold-list":
            {
                await using var conn = new Npgsql.NpgsqlConnection(systemConnection);
                await conn.OpenAsync();
                var holds = await BackupHoldStore.ListAsync(conn, CancellationToken.None);
                foreach (var h in holds)
                    Console.WriteLine($"  {h.Id:D} {(h.Released ? "released" : "ACTIVE")} {(h.Scope == 1 ? $"run {h.RunId}" : $"company {h.CompanyId:D} from {h.From?.ToString("yyyy-MM-dd") ?? "any"} to {h.To?.ToString("yyyy-MM-dd") ?? "any"}")}");
                Console.WriteLine($"{holds.Count(h => !h.Released)} active backup legal hold(s).");
                return Ok;
            }
            case "backup-retention-plan":
            {
                var trust = BackupMaterialLoader.ServerTrust(backupOptions);
                // S8d-1: the destinations (checked like every command) and the AUTHENTICATED audit facts (one full verification pass; nothing is used above the verified prefix)
                IReadOnlyList<CheckedDestination> destinations;
                try
                {
                    var configured = BackupDestinations.FromConfiguration(configuration);
                    if (BackupDestinations.IsDestinationPath(args[1], configured)) { Console.Error.WriteLine("backup-retention-plan: give the PRIMARY root; use --destination <id> for a destination."); return BadConfig; }
                    destinations = BackupDestinations.Check(configured, args[1],
                        [AttachmentOptions.FromConfiguration(configuration).StorageDirectory, EncryptionOptions.FromConfiguration(configuration).KeyDirectory, auditOptions.KeyDirectory, backupOptions.SigningKeyDirectory]);
                }
                catch (BackupException ex)
                {
                    Console.Error.WriteLine($"backup-retention-plan refused ({ex.Code}{(ex.Cause is null ? "" : $": {ex.Cause}")}). Fix Hasm__Backup__Destinations; no destination is ever skipped.");
                    return BadConfig;
                }
                ReplicaAuditState? audit = null; var auditReadable = true;
                if (destinations.Count > 0)
                {
                    try
                    {
                        var evidence = BuildAuditEvidence(auditOptions, null, requireActiveKey: false);
                        audit = await ReplicaAuditReader.ReadVerifiedAsync(systemConnection, evidence.Keys, evidence.Store);
                    }
                    catch (Exception ex) when (ex is BackupException or AuditConfigurationException) { auditReadable = false; }
                }
                var located = await service.PlanLocationAsync(args[1], destinationId, destinations, trust, audit);
                var (plan, inputs) = (located.Plan, located.Inputs);
                Console.WriteLine($"Retention plan for {(destinationId is null ? "the primary root" : $"destination {destinationId}")} (a PREVIEW: nothing is deleted, nothing is written except audit 2014):");
                foreach (var d in plan.Runs)
                    Console.WriteLine(d.Eligible ? $"  {d.RunId} ELIGIBLE (automatic deletion is INACTIVE: nothing is deleted)" : $"  {d.RunId} keep: {string.Join(", ", d.Reasons)}");
                var byReason = plan.Runs.SelectMany(d => d.Reasons).GroupBy(r => r).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}").ToList();
                Console.WriteLine($"Retention plan (D-086): {plan.Runs.Count} run(s), {plan.Eligible.Count()} eligible, plan {plan.PlanHash}; keep reasons: {string.Join(", ", byReason)}.");
                Console.WriteLine($"Key inventory of the retained runs: {(plan.KeyInventoryComplete ? "complete" : "INCOMPLETE (backup_inventory_incomplete): no key may be retired")}; recovery key(s) still needed: {string.Join(", ", plan.RecoveryKeysNeeded)}.");
                if (inputs.DeletingFolders.Count > 0) Console.WriteLine($"  [WARNING] retention_deletion_incomplete count={inputs.DeletingFolders.Count}");
                if (destinations.Count > 0)
                {
                    Console.WriteLine("Replication check: the PREVIEW uses the light check (folder, signed status equal to the primary's, signed inventory bound to it); an apply would re-verify every byte first.");
                    if (audit is { UnverifiedRemainder: true }) Console.WriteLine($"  [FAILURE] audit_unverified (the system audit chain verifies only through sequence {audit.VerifiedThroughSeq}; later records were not used)");
                    if (destinationId is null)                                                   // a destination's own plan does not classify the primary's runs
                    foreach (var (run, ids) in located.Pending.MissingAt.Where(kv => kv.Value.Count > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal))
                        Console.WriteLine($"  {run} replication_pending at {string.Join(", ", ids)}");
                }
                var locations = DeletionReadiness.Locations(retention, destinations, args[1], trust, audit, auditReadable);
                foreach (var line in DeletionReadiness.Lines(locations)) Console.WriteLine(line);
                foreach (var line in DeletionReadiness.Notice(locations)) Console.WriteLine(line);
                if (!await TryAuditAsync(systemConnection, trail, BackupAuditEvents.RetentionEvaluated,
                    $"backup retention evaluated operator={BackupAudit.Operator()} runs={plan.Runs.Count} eligible={plan.Eligible.Count()} plan={plan.PlanHash} inventory={(plan.KeyInventoryComplete ? "complete" : "incomplete")} reasons={string.Join(',', byReason)} destination={located.Location}"))
                    return Failed;
                if (planJson is not null)
                {
                    var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(plan, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
                    AuditFilePermissions.CreateOwnerOnlyFile(planJson, json);
                    Console.WriteLine($"Plan written to {planJson}.");
                }
                return Ok;
            }
            default: // backup-retention-apply
            {
                if (destinationId is not null)
                {
                    // L2: the destination must be CONFIGURED and the root given must be that destination's folder; anything else is refused before the (closed) apply is even attempted
                    IReadOnlyList<BackupDestination> configuredDestinations;
                    try { configuredDestinations = BackupDestinations.FromConfiguration(configuration); }
                    catch (BackupException ex) { Console.Error.WriteLine($"backup-retention-apply refused ({ex.Code}). Fix Hasm__Backup__Destinations."); return BadConfig; }
                    var wanted = configuredDestinations.FirstOrDefault(d => string.Equals(d.Id, destinationId, StringComparison.Ordinal));
                    if (wanted is null) { Console.Error.WriteLine("backup-retention-apply refused (destination_unknown); nothing was deleted."); return BadConfig; }
                    if (!string.Equals(Path.GetFullPath(args[1]).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(wanted.Path).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal))
                    { Console.Error.WriteLine("backup-retention-apply refused (destination_root_mismatch); nothing was deleted."); return BadConfig; }
                }
                var r = await service.ApplyAsync(args[1], BackupMaterialLoader.ServerTrust(backupOptions), backupOptions, trail, BackupAudit.Operator(), default, destinationId);
                foreach (var id in r.Deleted) Console.WriteLine($"  deleted {id}");
                foreach (var (id, code) in r.Skipped) Console.WriteLine($"  [SKIPPED] {id} {code}");
                return r.Skipped.Count > 0 ? 8 : Ok;
            }
        }
    }
    catch (BackupException ex)
    {
        Console.Error.WriteLine($"{command} stopped ({ex.Code}); nothing was deleted.");
        return ex.Code switch
        {
            "retention_deletion_inactive" or "retention_below_minimum" or "retention_config_invalid" or "retention_time_zone_invalid" or "backup_encryption_not_configured"
                or "unencrypted_ack_invalid" or "unencrypted_ack_with_recovery_key" or "restore_safeguards_missing" => BadConfig,
            "run_in_progress" or "restore_in_progress" => InProgress,
            _ => Failed,
        };
    }
    catch (Exception ex) when (ex is AuditConfigurationException or AuditUnavailableException)
    {
        Console.Error.WriteLine($"{command} stopped: the system audit event could not be written; nothing was changed (D-139).");
        return Failed;
    }
    catch (IOException)
    {
        Console.Error.WriteLine($"{command} stopped: a file could not be written (an existing file is never overwritten).");
        return Failed;
    }
}

// The restore options of trial-restore-company and backup-recovery-test (slice 5).
bool ParseRestoreFlags(int from, bool allowKeep, bool allowKeysExport)
{
    for (var i = from; i < args.Length; i++)
    {
        var hasValue = i + 1 < args.Length && Path.IsPathFullyQualified(args[i + 1]);
        switch (args[i])
        {
            case "--keep" when allowKeep && !keepTrial: keepTrial = true; break;
            case "--passphrase-stdin" when !passphraseStdin: passphraseStdin = true; break;
            case "--recovery-key" when recoveryKeyFile is null && hasValue: recoveryKeyFile = args[++i]; break;
            case "--signing-trust" when signingTrustFile is null && signingPublicKeyFile is null && hasValue: signingTrustFile = args[++i]; break;
            case "--signing-public-key" when signingTrustFile is null && signingPublicKeyFile is null && hasValue: signingPublicKeyFile = args[++i]; break;
            case "--keys-export" when allowKeysExport && keysExportDir is null && hasValue: keysExportDir = args[++i]; break;
            default: return false;
        }
    }
    // the key options come together: a recovery key without a trust anchor (or the reverse) is a usage error
    return (recoveryKeyFile is null) == (signingTrustFile is null && signingPublicKeyFile is null) && (!passphraseStdin || recoveryKeyFile is not null);
}

// The recovery PRIVATE key is read from the operator's file and decrypted with a passphrase from a prompt or standard input (review M3 of #116: never an argument or an environment variable); it lives in
// memory only and is disposed by the caller.
static RestoreKeys LoadRestoreKeys(RestoreArgs a)
{
    var trust = a.TrustFile is not null ? BackupMaterialLoader.LoadTrustList(a.TrustFile) : BackupMaterialLoader.TrustFromPublicKey(a.PublicKeyFile!);
    if (!a.PassphraseStdin && Console.IsInputRedirected) throw new BackupException("passphrase_missing");
    var passphrase = a.PassphraseStdin ? Console.In.ReadLine() : ReadHidden("Recovery key passphrase: ");
    if (string.IsNullOrEmpty(passphrase)) throw new BackupException("passphrase_missing");
    string pem;
    try { pem = File.ReadAllText(a.RecoveryKeyFile!); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new BackupException("recovery_key_unreadable"); }
    return new RestoreKeys(RecoveryPrivateKey.FromEncryptedPem(pem, passphrase), trust);
}

// Validates the whole audit setup before an offline grant changes anything (AuditFailed = exit 6, "the audit trail is not usable"); nothing was changed.
static async Task<bool> PreflightGrantAuditAsync(string systemConnection, AuditTrail trail, string command)
{
    try { await OfflineRuntimeGrantAudit.PreflightAsync(systemConnection, trail); return true; }
    catch (Exception ex) when (ex is AuditConfigurationException or AuditUnavailableException or AuditIntegrityException or NpgsqlException or InvalidOperationException)
    {
        Console.Error.WriteLine($"{command} refused: the audit trail is not usable ({(ex is AuditUnavailableException a ? a.Code : ex is AuditIntegrityException i ? i.Code : ex is AuditConfigurationException ? "audit_not_configured" : "audit_write_failed")}); nothing was changed. Configure the audit keys and checkpoint directory and anchor the system stream first (docs/DEVELOPMENT.md).");
        return false;
    }
}

// Writes one grant audit event after the fact (refusals, and the company grant); false (with a message) when it cannot be written: the command then exits 6.
static async Task<bool> TryAuditGrantAsync(string systemConnection, AuditTrail trail, short eventType, string detail, Guid? subject = null)
{
    try { await OfflineRuntimeGrantAudit.WriteAsync(systemConnection, trail, eventType, detail, subject); return true; }
    catch (Exception ex) when (ex is AuditConfigurationException or AuditUnavailableException or NpgsqlException or InvalidOperationException)
    {
        Console.Error.WriteLine($"The system audit event {eventType} could not be written ({(ex is AuditUnavailableException a ? a.Code : ex is AuditConfigurationException ? "audit_not_configured" : "audit_write_failed")}); the operation is reported as FAILED. The grant itself may already have been applied.");
        return false;
    }
}

// Writes one backup audit event; false (with a message) when it cannot be written: the command then fails closed (D-118).
static async Task<bool> TryAuditAsync(string systemConnection, AuditTrail trail, short eventType, string detail, Guid? subject = null)
{
    try { await BackupAudit.WriteAsync(systemConnection, trail, eventType, detail, subject); return true; }
    catch (Exception ex) when (ex is AuditConfigurationException or AuditUnavailableException or NpgsqlException or InvalidOperationException)
    {
        Console.Error.WriteLine($"The system audit event {eventType} could not be written ({(ex is AuditUnavailableException a ? a.Code : ex is AuditConfigurationException ? "audit_not_configured" : "audit_write_failed")}); the operation is reported as FAILED (D-118).");
        return false;
    }
}

// Business streams live in the company database and are read with that company runtime role (least privilege).
static async Task<string> VerifierConnectionAsync(HasmDatabaseOptions options, AuditStream stream)
{
    if (!stream.IsBusiness) return options.BuildSystemConnectionString(admin: false);
    if (options.CompanyCredentialDirectory is null) throw new DatabaseConfigurationException("Invalid database configuration: Hasm:Database:CompanyCredentialDirectory is required.");
    var company = await new CompanyRegistry(options.BuildSystemConnectionString(admin: false)).GetAsync(stream.CompanyId!.Value) ?? throw new CompanyNotFoundException(stream.CompanyId.Value);
    var role = CompanyRuntimeRole.NameFor(company.PhysicalDatabaseName);
    var credential = await new FileCompanyCredentialStore(options.CompanyCredentialDirectory).GetAsync(company.Id);
    if (credential is null || credential.Username != role) throw new DatabaseConfigurationException("No runtime credential is provisioned for this company; run grant-company-runtime.");
    return options.BuildCompanyRuntimeConnectionString(company.PhysicalDatabaseName, role, credential.Password);
}

static string ReadHidden(string prompt)
{
    Console.Error.Write(prompt);
    var sb = new System.Text.StringBuilder();
    while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
    {
        if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; }
        else if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
    }
    Console.Error.WriteLine();
    return sb.ToString();
}

static (AuditKeyRing Keys, ICheckpointStore Store) BuildAuditEvidence(AuditOptions audit, string? checkpointDirOverride, bool requireActiveKey)
{
    audit.EnsureValid(requireActiveKey, requireCheckpoints: checkpointDirOverride is null);
    var dir = checkpointDirOverride ?? audit.CheckpointDirectory!;
    return (new FileAuditKeyRing(audit), new FileCheckpointStore(dir, enforcePermissions: false));
}

static void PrintReport(AuditVerificationReport r)
{
    // Codes and sequence numbers only: no keys, no credentials, no event payloads.
    Console.WriteLine($"Stream: {r.Stream}");
    Console.WriteLine($"Verdict: {r.Verdict.ToString().ToUpperInvariant()}");
    Console.WriteLine($"Records: {r.Events}" + (r.FirstSeq is { } f ? $" (sequence {f}..{r.LastSeq})" : ""));
    Console.WriteLine($"Verified through sequence: {r.VerifiedThroughSeq}");
    Console.WriteLine($"Checkpoints: {r.Checkpoints} (last valid anchored sequence: {(r.LastCheckpointSeq?.ToString() ?? "none")}; unanchored records: {r.UnanchoredEvents})");
    if (r.LegacyUnprotectedRows > 0) Console.WriteLine($"Legacy rows predating the chain (not authenticated): {r.LegacyUnprotectedRows}");
    foreach (var finding in r.Findings)
        Console.WriteLine($"  [{finding.Severity.ToString().ToUpperInvariant()}] {finding.Code}{(finding.Seq is { } q ? $" seq={q}" : "")}: {finding.Message}");
    if (r.FindingsOmitted > 0) Console.WriteLine($"  ... {r.FindingsOmitted} further finding(s) omitted.");
}

/// <summary>The restore options parsed from the command line (slice 5).</summary>
sealed record ReplicateArgs(string? Run, string? Destination, bool NewestFirst, bool All);
sealed record RestoreArgs(string? RecoveryKeyFile, string? TrustFile, string? PublicKeyFile, string? KeysExport, bool PassphraseStdin);

/// <summary>The options of backup-hold-place (slice 6).</summary>
sealed record BackupHoldRequest(string? Run, Guid? Company, DateOnly? From, DateOnly? To, string? Reason);

/// <summary>QA-01: the process-wide anchor-failure watcher of this tool (see <see cref="AnchorFailureWatch"/>); the exit code is forced to 6 when the process ends after a failed anchor.</summary>
static class AnchorWatch
{
    public static readonly AnchorFailureWatch Instance = Create();

    private static AnchorFailureWatch Create()
    {
        var watch = new AnchorFailureWatch(Console.Error);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Environment.ExitCode = watch.ExitCodeFor(Environment.ExitCode);
        return watch;
    }
}
