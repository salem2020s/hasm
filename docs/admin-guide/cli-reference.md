# Hasm.Admin command reference

Source of truth: `src/backend/Hasm.Admin/Program.cs` (the usage comment at lines 19-86, the strict usage switch `validUsage` at lines 129-205, and the usage message at line 208). This file documents ONLY what those lines state. It is machine-checked: `AdminCliReferenceConformanceTests` (tests/unit/Hasm.Infrastructure.Tests/Lw15) fails when a command accepted by the usage switch has no row here, or a row here names a command the switch does not accept.

`Hasm.Admin` is an explicit administrative tool. It is NEVER started by the API and uses the privileged database account. Configuration comes only from environment variables (`Hasm__Database__*`; see `docs/DEVELOPMENT.md`). Physical database names are never printed. A command nobody classified for independent approval is refused with exit 2 (`Program.cs:211-215`).

This reference contains no secret, key, token or one-time code. Secrets are supplied through environment variables or hidden prompts, never as arguments, as the table states.

## Exit codes (`Program.cs:89`)
| Code | Name | Meaning as used by the commands below |
|---|---|---|
| 0 | Ok | success |
| 1 | Failed | the command refused or failed |
| 2 | Usage | wrong arguments, or the command is not classified |
| 3 | BadConfig | configuration invalid |
| 4 | InProgress | another run or a destination is busy |
| 5 | AdminExists | an administrator already exists |
| 6 | AuditFailed | audit verification failed |
| 7 | AuditIncomplete | audit verification incomplete |
| 8 | PartialFailure | partial failure, warnings or advisories |
| 9 | ApprovalRequired | an approved request is required |

Paths marked "absolute" must be fully qualified; a relative path is a usage error (exit 2).

Exit codes in the tables: a code that the usage comment names for the command is stated as written there. Where the comment names none, "0, 1" means only the generic success and failure and was NOT RE-VERIFIED per command in the command's code path; exit 2 (usage) applies to every command and is not repeated.

## Provisioning and database
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `init-system-db` | `init-system-db [--allow-superuser-for-development]` | 0, 1, 2, 3 | refuses a PostgreSQL superuser account unless the development switch is given; the switch is accepted only by `init-system-db`, `provision-company` and `migrate-companies` and is logged (`:121-128`) |
| `postgres-preflight` | `postgres-preflight [--lang en or ar]` | 0, 1, 3 | READ-ONLY check of an existing PostgreSQL server: configuration, reachability, version, TLS, admin privileges, system database state; changes nothing (`:23`) |
| `register-company` | `register-company` | 0, 1 | registers a Pending company; prints its id only (`:33`) |
| `provision-company` | `provision-company <company-id>` | 0, 1 | creates and migrates the company's separate database; safe to repeat or resume (`:35`) |
| `migrate-companies` | `migrate-companies [--company <id>]` | 0, 1, 8 | applies pending forward-only migrations to Ready companies; per-company outcome; exit 8 on partial failure (`:36`) |
| `grant-company-runtime` | `grant-company-runtime <company-id> [--rotate-credential]` | 0, 1 | creates or updates the company's own least-privilege runtime login role and credential file; idempotent (`:37`) |
| `grant-system-runtime` | `grant-system-runtime` | 0, 1 | converges the API runtime account's privileges on the SYSTEM database to the reviewed catalog; owner account; idempotent; never creates a role (`:38`) |

## Identity administrators and approvals
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `emergency-approval-request` | `emergency-approval-request create <login> --operator <administrator-login>` or `emergency-approval-request rotate --operator <administrator-login>` | 0, 1 | Phase 4.1 S6b: files the emergency create or rotate request as the NAMED MFA-verified administrator; a DIFFERENT administrator approves it with `approval-approve` |
| `emergency-create` | `emergency-create <login> (--approval <request-id> or --token <file>)` | 0, 1 | creates THE one emergency account (Disabled, never an administrator); the generated password goes to STDOUT and the TOTP secret to STDERR (two custodians, shown once, not stored in plaintext) |
| `emergency-activate` | `emergency-activate --minutes <1-120> --reason <text> --token <file>` | 0, 1 | DR custodian-quorum token only; REFUSES (`dr_verifier_unavailable`, exit 1, audited) until the owner-gated persistent stores exist |
| `emergency-deactivate` | `emergency-deactivate [--expired]` | 0, 1 | the host operator removes access: disables the account, revokes every session, rotates the credentials (new material printed once); `--expired` acts only when the window ended |
| `emergency-rotate` | `emergency-rotate (--approval <request-id> or --token <file>)` | 0, 1 | re-seals the credentials of the Disabled emergency account, required after use and after any system restore |
| `mfa-dr-reset` | `mfa-dr-reset <login> --token <file>` | 0, 1 | DR custodian-quorum reset of ONE user's second factor: the target becomes EnrolmentRequired with a one-time enrolment code (printed once); REFUSES (`dr_verifier_unavailable`) until the owner-gated persistent stores exist; audited |
| `bootstrap-admin` | `bootstrap-admin <login> [display name]` | 0, 1, 5 | creates the FIRST identity administrator; refuses if one exists (`:34`) |
| `bootstrap-second-admin` | `bootstrap-second-admin <target-login> --operator <first-administrator-login>` | 0, 1, 9 | OFFLINE-ONLY, once per installation, only while exactly one identity administrator exists; the operator proves the first administrator's second factor through `HASM_BOOTSTRAP_OPERATOR_MFA_CODE` or a hidden prompt, never an argument; the target becomes an administrator with MFA enrolment required and receives a one-time enrolment code shown once; exit 9 when already consumed or not exactly one administrator (`:26`) |
| `approval-request` | `approval-request <login> <company-id> --role <key> --operator <administrator-login>` | 0, 1, 2 | files a sensitive role-grant request as the NAMED identity administrator, whose TOTP the operator supplies in `HASM_OPERATOR_MFA_CODE` or a hidden prompt; prints the request id; role keys: company-admin, fiscal-approver, journal-approver, import-approver, cash-account-manager, cash-account-sensitive-viewer (`:27`, `:208`) |
| `approval-request-access` | `approval-request-access <kind> <company-id> --executor <login> [kind options] --operator <administrator-login>` | 0, 1, 2 | files a request for a PRIVILEGED API access change; kinds: role-create, role-permissions, membership, role-assignment, mfa-policy-downgrade, mfa-coverage-removal, mfa-coverage-membership-removal, mfa-coverage-offline-removal, user-reactivation; `user-reactivation` takes the USER login instead of a company id and `--companies <id,id,...>`; `mfa-coverage-offline-removal` takes `--user` and `--role` and NO `--executor`; the executor then performs exactly that change through the API with `approvalRequestId` (`:28`, `:208`) |
| `approval-request-preset` | `approval-request-preset <login> <company-id> --preset <key> [--branch <id> \| --warehouse <id>] --operator <administrator-login>` | 0, 1, 2, 9 | files the role-grant request of a PRIVILEGED preset for `grant-preset` (company-wide payload `role-grant`, scoped payload `role-grant-scoped` with the branch or warehouse); a DIFFERENT administrator approves it with `approval-approve` |
| `approval-show` | `approval-show <request-id>` | 0, 1, 2 | READ-ONLY: prints the request in readable form with its payload hash; changes nothing (`:29`) |
| `approval-approve` | `approval-approve <request-id> --operator <administrator-login> [--confirm-hash <hash>]` | 0, 1, 2 | shows the request first and requires the approver to re-type its payload hash (or give a prefix of at least 16 hex characters); approves as a DIFFERENT, MFA-enrolled identity administrator; the framework refuses the requester, the target and a non-eligible person (`:30`) |
| `grant-first-approver` | `grant-first-approver <login> <company-id> --token <file>` | 1 | the custodian-quorum first grant; REFUSES in every case until its verifier exists; audited (`:31`) |
| `identity-audit-report` | `identity-audit-report [--out <file> [--overwrite]]` | 0, 1 | identity audit report; no further description in the usage text (`:142`, `:208`) |
| `identity-tag` | `identity-tag --report-hash <64-hex> --dispositions <absolute file> --operator <login>` | 0, 1, 2 | tags only the users of a reviewed reconciliation report (exit 0 when tagged; 1 on a refusal or an unavailable identity key); without `--report-hash` it is refused with exit 1 and nothing is read (`:150` parser, `:541-548`, `:1060-1095`) |
| `identity-verify` | `identity-verify` | 0, 1 | READ-ONLY identity integrity verification; prints no key material (`:1059`) |
| `identity-retag` | `identity-retag --operator <administrator-login>` | 0, 1, 2 | re-signs user rows from a previously accepted key to the active key; audited (`:1067`) |

## Company role delegation (offline)
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `grant-company-admin` | `grant-company-admin <login> <company-id> [--approval <request-id>]` | 0, 1, 9 | WITHOUT `--approval`: the genuine initial provisioning of a company, allowed once, only for a company with no Company Administrator history and no consumed permanent marker; afterwards exit 9 and only `--approval` works (`:24-25`, `:42`) |
| `grant-fiscal-approver` | `grant-fiscal-approver <login> <company-id> --approval <request-id>` | 0, 1, 9 | a PRIVILEGED role: needs an Approved request of the independent-approval framework, consumed in the grant's own transaction; without it the command refuses, exit 9 (`:25`) |
| `grant-journal-approver` | `grant-journal-approver <login> <company-id> --approval <request-id>` | 0, 1, 9 | as above (`:25`) |
| `grant-import-approver` | `grant-import-approver <login> <company-id> --approval <request-id>` | 0, 1, 9 | delegation of the Import Approver role; as above (`:25`, `:43`) |
| `grant-cash-account-manager` | `grant-cash-account-manager <login> <company-id> --approval <request-id>` | 0, 1, 9 | the dedicated PRIVILEGED Cash Account Manager preset; audited (`:25`, `:39`) |
| `grant-cash-account-sensitive-viewer` | `grant-cash-account-sensitive-viewer <login> <company-id> --approval <request-id>` | 0, 1, 9 | the dedicated PRIVILEGED preset that may read a full bank account number; audited (`:25`, `:40`) |
| `grant-commercial-document-closer` | `grant-commercial-document-closer <login> <company-id>` | 0, 1 | the dedicated short-close preset; not privileged; audited (`:41`) |
| `grant-preset` | `grant-preset <login> <company-id> --preset <key> [--branch <id> \| --warehouse <id>] [--approval <request-id>]` | 0, 1, 2, 9 | Preview 18 (D-677 L-1): offline SCOPED assignment of an assignable operational preset (system 0046, 0049, 0050) at its own scope kind only (Company: no option; Branch: `--branch`; Warehouse: `--warehouse`, an ACTIVE target of the company); a privileged preset needs an Approved `approval-request-preset` request bound to company, preset, user and scope; Company Administrator and the presets with their own command are refused; audited |
| `revoke-preset` | `revoke-preset <login> <company-id> --preset <key> [--branch <id> \| --warehouse <id>] [--approval <request-id>]` | 0, 1, 2, 9 | removes ONE scoped preset assignment (revoked, never deleted); `--approval` only when the revocation removes the user's MFA-policy coverage (D-596 M-3); audited |
| `revoke-fiscal-approver` | `revoke-fiscal-approver <login> <company-id> [--approval <id>]` | 0, 1, 9 | a revocation that removes the user's MFA-policy coverage takes `--approval` of an Approved offline-removal request (`:158`) |
| `revoke-journal-approver` | `revoke-journal-approver <login> <company-id> [--approval <id>]` | 0, 1, 9 | as above |
| `revoke-import-approver` | `revoke-import-approver <login> <company-id> [--approval <id>]` | 0, 1, 9 | as above |
| `revoke-cash-account-manager` | `revoke-cash-account-manager <login> <company-id> [--approval <id>]` | 0, 1, 9 | as above |
| `revoke-cash-account-sensitive-viewer` | `revoke-cash-account-sensitive-viewer <login> <company-id> [--approval <id>]` | 0, 1, 9 | as above |
| `revoke-commercial-document-closer` | `revoke-commercial-document-closer <login> <company-id> [--approval <id>]` | 0, 1, 9 | as above |

## Inventory tracking activation
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `tracking-precheck` | `tracking-precheck <company-id>` | 0, 1 | the pre-check list for activating tracked-item posting (`:19`) |
| `acknowledge-tracking-quantity-only` | `acknowledge-tracking-quantity-only <company-id> --by <person> --reason <text>` | 0, 1 | the audited quantity-only acknowledgement that activation requires (`:19`) |
| `activate-tracking` | `activate-tracking <company-id> --reason <text>` | 0, 1 | audited, fail-closed activation of tracked-item posting; owner connection (`:19`) |

## Keys and audit
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `audit-keygen` | `audit-keygen <key-id>` | 0, 1 | creates a new random audit key file with owner-only permissions; never overwrites (`:44`) |
| `encryption-keygen` | `encryption-keygen <key-id>` | 0, 1 | creates a new random master key file for the import and attachment file encryption with owner-only permissions; never overwrites; back it up SEPARATELY from the data (`:45`) |
| `key-rotation-check` | `key-rotation-check [--max-age-days N]` | 0, 1, 3, 8 | READ-ONLY dry run; lists audit and encryption key ids, ages and status codes, never key material; N from 1 to 3650 (`:52`, `:177`) |
| `audit-verify` | `audit-verify <system or company-id or business:company-id> [--checkpoint-dir <dir>]` | 0, 6, 7 | READ-ONLY integrity verification (`:46`); the update's trial step runs `audit-verify <stream> --trial-database <hupdt name> --update-id <id>` (refused unless the update switch is on, the name is that update's trial copy and the copy carries its ownership mark) |
| `audit-readiness` | `audit-readiness` | 0, 6, 7 | the setup-readiness gate; exit 0 only when every stream is verified; creates NO checkpoint and NO baseline (`:53`) |
| `audit-anchor` | `audit-anchor <system or company-id> [--establish-baseline]` | 0, 1 | records the head of a sound stream in the checkpoint store; never changes the database (`:54`) |
| `audit-export` | `audit-export <stream> --out <absolute file> [--from-seq N] [--to-seq M]` | 0, 1, 6 | READ-ONLY snapshot of ONE stream into a NEW owner-only file; never overwrites (`:47`) |
| `audit-export-verify` | `audit-export-verify <export file> [--checkpoint-dir <dir>]` | 0, 6, 7 | OFFLINE verification of an export (`:48`) |
| `audit-copy` | `audit-copy <export file> --dest <absolute dir> [--allow-incomplete]` | 0, 1, 6, 7 | verifies the export, copies it atomically with a `.sha256` sidecar and a read-back check; never deletes the source (`:49`) |
| `audit-retention-report` | `audit-retention-report <stream>` | 0, 1 | READ-ONLY age, size and per-year counts; the policy is indefinite retention, deletion disabled (`:50`) |
| `audit-retention-preview` | `audit-retention-preview <stream> --keep-days N` | 0, 1 | READ-ONLY: what a policy WOULD remove; NOTHING is deleted and audit deletion is not implemented (`:51`) |

## Backup, restore and replication
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `backup-company` | `backup-company <company-id> <absolute destination-dir>` | 0, 1, 8 | database plus attachment folder of ONE Ready company into a verified set; exit 8 when key ids are missing (`:55`) |
| `trial-restore-company` | `trial-restore-company <set-dir> <company-id> <attachment-target-dir> [--keep] [--recovery-key <file> (--signing-trust <file> or --signing-public-key <pem>) [--passphrase-stdin]]` | 0, 1, 8 | restores into a NEW unregistered database, runs the pre-cutover checks, drops it unless `--keep`; an encrypted set needs the recovery key (`:56-57`) |
| `drop-trial-restore` | `drop-trial-restore <kept-file>` | 0, 1 | drops ONLY the trial database a `--keep` run recorded in that owner-only file (`:60`) |
| `backup-recovery-test` | `backup-recovery-test <run-dir> --recovery-key <file> (--signing-trust <file> or --signing-public-key <pem>) [--keys-export <dir>] [--passphrase-stdin]` | 0, 1, 8 | verifies, decrypts and restores a whole encrypted run into disposable databases; writes `recovery-test.json` when passed (`:58-59`) |
| `backup-recovery-keygen` | `backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin]` | 0, 1 | generates recovery key material into the given directory; the usage text gives no further description (`:185`, `:208`) |
| `backup-run` | `backup-run <absolute root>` | 0, 1, 4, 8 | system database plus every Ready company into `<root>/<run id>/`, `run.json` last (`:61`) |
| `backup-signing-keygen` | `backup-signing-keygen` | 0, 1 | a new ECDSA P-256 backup signing key in `Hasm__Backup__SigningKeyDirectory`, owner-only, never overwrites; audited (`:62`) |
| `backup-keys` | `backup-keys <absolute destination-dir>` | 0, 1 | every key directory as ONE encrypted, signed export; signing PUBLIC keys only; audited (`:63`) |
| `backup-retention-plan` | `backup-retention-plan <absolute root> [--destination <id>] [--json <file>]` | 0, 1 | the retention preview with every run's keep reasons; reads the databases; deletes nothing; audited (`:64`) |
| `backup-retention-apply` | `backup-retention-apply <absolute root> [--destination <id>]` | 3 | automatic deletion is INACTIVE: refuses with `retention_deletion_inactive` (exit 3, BadConfig, like `destination_unknown` and `destination_root_mismatch`), audited (`:65`, `:2161-2163`, `:2177`) |
| `backup-hold-place` | `backup-hold-place (--run <run-id> or --company <id> [--from <yyyy-mm-dd>] [--to <yyyy-mm-dd>]) --reason <text>` | 0, 1 | a backup legal hold; never released by this tool; audited (`:66`) |
| `backup-hold-list` | `backup-hold-list` | 0, 1 | lists the backup legal holds (`:67`) |
| `encryption-key-retirement-report` | `encryption-key-retirement-report <backup-root> [<backup-root> ...] [--all-backup-copies-listed] [--json <file>]` | 0, 3, 8 | READ-ONLY: which encryption master keys may be retired; retires nothing; without `--all-backup-copies-listed` (the operator's attestation that the given roots are every place a backup is kept) the report is incomplete and no key is retirable (`:68-73`) |
| `backup-replicate` | `backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first]` | 0, 1, 3, 4, 8 | copies every complete signed encrypted run that a destination lacks, byte for byte, verifies by read-back, then renames into place; never decrypts, never deletes (`:74-77`) |
| `backup-replica-verify` | `backup-replica-verify [--destination <id>] [--all]` | 0, 1, 3, 4 | re-verifies copies already published, each alone against its own signed ciphertext inventory; never decrypts (`:78-80`) |
| `backup-status` | `backup-status <absolute root> [--max-age-hours N]` | 0, 1, 8 | READ-ONLY newest complete run; N from 1 to 8760 (`:81-82`, `:199-200`) |
| `backup-retention-preview` | `backup-retention-preview <absolute root> --keep-last N [--keep-days D]` | 0, 1 | READ-ONLY, no database: lists the runs a policy WOULD remove; deletes nothing (`:83`) |

## Closed workflows (refuse and audit)
These are strictly parsed, then ALWAYS refused and audited with exit 3 like every closed gate; nothing is read, filed or changed (`Program.cs:193-195`, `:1145-1150`). They are reserved for the owner's later decision.

| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `restore-cutover-request` | `restore-cutover-request` | 3 | closed |
| `restore-cutover-execute` | `restore-cutover-execute` | 3 | closed |
| `restore-cutover-resume` | `restore-cutover-resume` | 3 | closed |
| `backup-destination-retire-request` | `backup-destination-retire-request` | 3 | closed |
| `backup-destination-retire-approve` | `backup-destination-retire-approve` | 3 | closed |
| `backup-destination-attest` | `backup-destination-attest` | 3 | closed |
| `backup-destination-attest-revoke` | `backup-destination-attest-revoke` | 3 | closed |
| `backup-destination-confirm-independence` | `backup-destination-confirm-independence` | 3 | closed |

The arguments of the closed commands are validated by `ClosedBackupCommands.Parse` and are NOT DOCUMENTED here.

## Updates, layout and support
| Command | Synopsis | Exit codes | Notes |
|---|---|---|---|
| `update-verify` | `update-verify <package.hup> --trust <file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N]` | 0, 1 | READ-ONLY, no database, NO apply path: signature under the publisher trust before the manifest is parsed, entry digests, ZIP rules, one-way trust list, stated compatibility (`:85`) |
| `update-preflight` | `update-preflight <package.hup> --trust <file> [same stated facts as update-verify] [--install-dir <absolute dir>] [--db-space-ack <text>]` | 0, 1 | pre-flight check of a package; the usage text gives no further description (`:174`, `:208`) |
| `update-approval-request` | `update-approval-request <absolute package.hup> --platform <p> --operator <administrator-login>` | 0, 1, 2 | files the approval request of ONE package for ONE platform as the named MFA-verified administrator; a DIFFERENT administrator approves it with `approval-approve`; `update-apply` then consumes it (`:171-172`) |
| `update-status` | `update-status --state-dir <abs>` | 0, 1 | READ-ONLY (`:84`) |
| `update-apply` | `update-apply <package.hup> --trust <file> --state-dir <abs> --install-dir <abs> --platform <p> [--installed-version V] [--operator <administrator-login> --approval <request-id> --backup-root <abs>]` | 0, 1 | holds the exclusive state lock and refuses `update_apply_not_wired` until the installer phase supplies the ports (`:84`) |
| `update-rollback` | `update-rollback --state-dir <abs> --install-dir <abs>` | 0, 1 | holds the exclusive state lock and refuses `update_apply_not_wired` until the installer phase supplies the ports (`:84`) |
| `update-resume` | `update-resume --state-dir <abs> --install-dir <abs>` | 0, 1 | forward resume after the point of no return only; refuses `update_apply_not_wired` while the activation switch is off |
| `update-commit` | `update-commit --state-dir <abs> --operator <administrator-login>` | 0, 1 | named MFA-verified administrator; installs the successor trust list atomically; refuses `update_apply_not_wired` while the switch is off |
| `update-release` | `update-release --state-dir <abs> --operator <administrator-login>` | 0, 1 | named MFA-verified administrator; drops only this update's marked copies, archives the journal by rename; refuses `update_apply_not_wired` while the switch is off |
| `update-health` | `update-health` | 0, 1 | READ-ONLY health probe of this binary (configuration valid, system database reachable); `update-health --catalog <system or company-id>` (exit 0, 1, 2) proves the runtime role privileges of one target against this build's catalog (update health step only) |
| `migrate-database` | `migrate-database --database <trial name> --kind system\|company --update-id <id>` | 0, 1 | migrates ONE owned `hupdt` trial copy of an update; refuses every other name before connecting |
| `layout-check` | `layout-check --root <data-root> [--program-root <dir>] [--service-name N] [--service-account A] [--service-account-sid S] [--acl-json <file>]` | 0, 1 | READ-ONLY: validates the installer layout paths and, with a plain-data ACL snapshot, the least-privilege ACL allow-list; no OS ACL call, writes nothing (`:32`) |
| `support-bundle` | `support-bundle --out <dir> [--log-dir <dir>] [--passphrase-stdin]` | 0, 1 | support bundle; the usage text gives no further description (`:176`, `:208`) |

## Sources
- `src/backend/Hasm.Admin/Program.cs:19-215`
