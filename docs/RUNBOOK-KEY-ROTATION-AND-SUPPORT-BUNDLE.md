# Runbook: key rotation and support bundle (Phase 4.6 S7 text and S5 usage)

Status 2026-12-12. Text only; no command in this document is new except `support-bundle`. The `key-rotation-check` dry-run command of S7 waits for the 4.1 key-ring review and is NOT implemented. Nothing here deletes a key or an audit row.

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
* The file `hasm-support-bundle-<UTC time>.hsb` is encrypted (AES-256-GCM, key from the passphrase by PBKDF2-SHA256, at least 12 characters). The passphrase is typed twice at a hidden prompt or read from stdin; it is never an argument. Give the passphrase to the recipient through a separate channel. Who holds the passphrase is owner question 4.6-Q2 (default: the installation owner chooses).
* The command never overwrites, refuses relative paths, `..`, missing directories and linked directories, and bounds the size (about 4 million characters in total).
* LIMIT: a secret written as free prose without any key name or recognisable pattern cannot be detected; review the log policy that no such text is logged. Audit of bundle creation and the independent-approval step are NOT yet wired (they need S6 and the 4.5 service); until then run the command only as the named administrator.
