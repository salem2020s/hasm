# Runbook: key rotation and support bundle (Phase 4.6 S7 text and S5 usage)

Status 2026-12-13. `support-bundle` and `key-rotation-check` (section 4) are the new commands. Nothing here deletes a key or an audit row.

## 1. General rules
* Rotate by ADDING a new key and switching the active id. Never delete an old key file while records, backups or files that name it exist (they become unverifiable or unreadable; deletion of a key needs independent approval, D-080(6)).
* Back up every new key SEPARATELY from the data and the database before activating it. Raw keys are never stored in PostgreSQL, tickets, chat or the support bundle.
* After each rotation restart the service (keys are cached per process) and run `Hasm.Admin audit-readiness` (exit 0 expected).

## 2. Per key class
| Key | Create | Activate | Keep | Verify afterwards |
|---|---|---|---|---|
| Audit MAC key | `Hasm.Admin audit-keygen <new-id>` | set `Hasm__Audit__ActiveKeyId=<new-id>`, restart | all old key files in `Hasm__Audit__KeyDirectory` | `audit-readiness`, `audit-verify system` |
| Attachment encryption KEK | `Hasm.Admin encryption-keygen <new-id>` | set `Hasm__Encryption__ActiveKeyId`, restart | all old keys until every file is re-wrapped; retirement uses `encryption-key-retirement-report` and independent approval | open an encrypted attachment; `encryption-key-retirement-report` |
| Backup signing / recovery keys | `backup-signing-keygen`, `backup-recovery-keygen` (recovery pair on an OFFLINE workstation; only the public key goes to the server) | configure the new public key / id | old recovery private keys for as long as older backups exist | `backup-recovery-test`, `backup-status` |
| Licence verification key (4.2) | not yet in scope: added when 4.2 slice 1 lands | n/a | n/a | n/a |
| Session keys (4.1) | n/a: 12-hour grace is defined in `docs/IDENTITY-INTEGRITY-PLAN.md`; follow it | n/a | n/a | n/a |

## 3. Support bundle (S5)
`Hasm.Admin support-bundle --out <absolute existing directory> [--log-dir <absolute log directory>] [--passphrase-stdin]`
* Contents are an allow-list: environment facts, `Hasm__*` configuration with secrets replaced, the newest three daily log tails (each line redacted again). NO company data rows, no database access, no key material.
* The file `hasm-support-bundle-<UTC time>.hsb` is encrypted (AES-256-GCM, key from the passphrase by PBKDF2-SHA256 with 600 000 iterations recorded in the file header, at least 12 characters and at least 4 different characters). The passphrase is typed twice at a hidden prompt or read from stdin; it is never an argument. Give the passphrase to the recipient through a separate channel. Who holds the passphrase is owner question 4.6-Q2 (default: the installation owner chooses).
* The command never overwrites, refuses relative paths, `..`, a missing `--out` directory, and an `--out` directory or `--log-dir` that is a link or lies below a link; a missing or linked `--log-dir` is an error, not an empty bundle. The file is created owner-only (0600) where the operating system supports it (on Windows the code sets no explicit ACL: the file inherits the folder's permissions, so choose a protected folder; the Windows write path is covered by a forced-branch unit test only and is NOT VERIFIED natively) and a partial file is removed if writing fails. A log tail that had to be cut loses its partial first line. The command bounds the size (about 4 million characters in total).
* LIMIT: a secret written as free prose without any key name or recognisable pattern cannot be detected; review the log policy that no such text is logged. Audit of bundle creation, the 4.1 independent-approval step and the `health` and `schema/migration levels` contents are NOT delivered and no slice of the Phase 4.6 table delivers them yet (tracker row TR-4.6-BUNDLE-AUDIT-APPROVAL in `docs/PHASE-4.6.md`); until then run the command only as the named administrator.

## 4. Key rotation dry run (S7)
`Hasm.Admin key-rotation-check [--max-age-days N]` (default 365) is READ-ONLY: no database, nothing created, changed or deleted. For the audit MAC keys (`Hasm__Audit__*`) and the encryption master keys (`Hasm__Encryption__*`) it prints each key id, its age in days (last write time of the key file), whether it is the active or a retained key and a status code (`ok`, `ok_permissions_not_checked` when the insecure-permissions test switch is set, `permissions_open`, `unreadable_or_invalid`, `link_refused`, `open_timeout`). It prints NO key material, no path and no exception text; a file whose name is not a valid key id is never listed.
* Findings: `rotation_due` (active key at or above the advisory age; the threshold is a configurable default, not an accounting rule), `previous_key_file_missing` (an id in `Hasm__Encryption__IdentityPreviousKeyIds` has no key file).
* Findings also include `insecure_permissions_switch_set` (`AllowInsecureFilePermissions` is true: permissions are not checked; exit 8, never 0).
* Exit: 0 nothing indicated; 8 advisories (including a RETAINED key with open permissions); 3 configuration missing or invalid, or the ACTIVE key file missing or unusable, including `permissions_open` (the service refuses such a key, so audit or encryption would stop); 2 wrong arguments; 1 failure, including `too_many_key_files` (more than 256 files in a directory).
* The age is the key file's last write time: a copied or restored file looks younger and can hide `rotation_due`. Treat the age as an advisory, and keep your own record of when each key was created.
* Race residual: opening and reading one key file is bounded to about 2 seconds. If a FIFO or device is swapped over a key file between listing and open (this needs write access to the owner-only key directory), the file is reported `open_timeout` (advisory 8; exit 3 if it is the active key) and the command still exits; the abandoned worker thread ends with the process. A symlink swapped in after the check can at most make a link report `ok` (status only, nothing is printed from its content). A leading UTF-8 BOM in a key file is accepted, as by the services.
* Not covered (no key directory read by this command): backup signing and recovery keys (use `backup-status`, `backup-recovery-test`), the licence verification key (4.2) and session keys (4.1 grace).
