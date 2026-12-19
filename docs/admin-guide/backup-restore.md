# Backup, restore and recovery drills (administrator guide, DRAFT)

Arabic version: [backup-restore.ar.md](backup-restore.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every command, option, exit code and message below was read in `src/backend/Hasm.Admin/Program.cs` (cited as `Program.cs:<line>`) or in the code it dispatches to. Nothing here was run against a real server. **NOT VERIFIED:** any backup or restore on a production host, on real backup media, or on Linux/Windows servers; the restore drill is a later owner or Cloud run (`docs/evidence/lw-batch1/lw-m20/T-QA-006-DRILLS.md`). No human review of the Arabic text is claimed.

Every command has its full synopsis and exit codes in [cli-reference.md](cli-reference.md); this guide only orders them into procedures and does not repeat that table. Where this guide and `cli-reference.md` differ, the source line cited here decides (see "Differences found" at the end).

## 1. How to run a command
`Hasm.Admin` is an explicit administrative tool, never started by the API, and uses the privileged database account (`Program.cs:20`). On a Linux server the units run it as `/usr/bin/dotnet /opt/hasm/admin/Hasm.Admin.dll <command>` (`deploy/linux/hasm-backup.service`); settings come from `/etc/hasm/admin.env` (`deploy/linux/admin.env.example`). Configuration comes only from environment variables (`Program.cs:92`). All paths marked absolute must be fully qualified (`Program.cs:205-217`). Exit codes: see [cli-reference.md](cli-reference.md).

Settings used by the backup commands (names as in the source): `Hasm__Backup__RecoveryPublicKeyFile` (`Program.cs:534`), `Hasm__Backup__SigningKeyDirectory` (`Program.cs:68`, `:1816`), `Hasm__Backup__SigningKeyId` (`Program.cs:1827`), `Hasm__Backup__Destinations` (`Program.cs:1679`, `:1699`), `Hasm__Backup__UnencryptedDevTestOnly` (`Program.cs:1585`; development and test only).

## 2. Safety rules stated by the source
- Encryption is the default: a backup with no recovery key and signing key configured is refused as a configuration error, exit 3, never a silent fallback (`Program.cs:1734-1735`, `BackupOptions.cs`).
- An unencrypted set exists only for development and test behind an explicit setting, prints a DEGRADED warning, and is never to be used in production (`Program.cs:1585`).
- Back up the key directories separately from the data with `backup-keys` (`Program.cs:1605`, `:1847`). Without the keys encrypted files cannot be read (`Program.cs:558`).
- A backup run is not one point in time across databases (`Program.cs:1668-1669`).
- Backup deletion is not active; nothing in this guide deletes a backup (`Program.cs:71`, section 8).
- The live restore cutover is not available: it is BLOCKED (`Program.cs:1631`, section 9).

## 3. One-time key setup
1. **Recovery key pair (on an OFFLINE workstation, not the server).** `Hasm.Admin backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin]`. It refuses (`recovery_keygen_on_server`, exit 3) where `Hasm__Database__*` settings are present. Passphrases are prompted twice or read from standard input, minimum length enforced by the tool; with `--separate-passphrases` the two copies get different passphrases. Only the public key `<key id>.pub.pem` goes to the server (`Hasm__Backup__RecoveryPublicKeyFile`); move copy-1 and copy-2 to two separate offline media and delete the private-key files from the workstation (`Program.cs:503-539`).
2. **Backup signing key (on the server).** `Hasm.Admin backup-signing-keygen` creates an ECDSA P-256 key in `Hasm__Backup__SigningKeyDirectory`, owner-only, never overwrites, audited. It prints the public-key SHA-256 (record it in the recovery kit) and tells you to set `Hasm__Backup__SigningKeyId`, then run `backup-keys` (`Program.cs:1814-1829`).
3. **Encryption master key** (for attachments and imports): `Hasm.Admin encryption-keygen <key-id>`; back it up separately from data (`Program.cs:550-562`).

## 4. Taking backups
- **All companies:** `Hasm.Admin backup-run <absolute root>` writes the system database and every Ready company into `<root>/<run id>/`, `run.json` last. Exit 0 ok, 8 partial, 1 failed, 4 another run in progress (`Program.cs:67`, `:1656-1673`). On Linux the unit `hasm-backup.service` runs it for `/srv/hasm-backups`, and `hasm-backup.timer` starts it daily at 02:17 (`deploy/linux/hasm-backup.timer`).
- **One company:** `Hasm.Admin backup-company <company-id> <absolute destination-dir>`. Exit 8 when the key directory lacks key ids the set needs (`Program.cs:1589-1609`).
- **Keys:** `Hasm.Admin backup-keys <absolute destination-dir>` exports every key directory as ONE encrypted, signed export containing only signing PUBLIC keys; it always needs the recovery key and signing key and refuses a destination inside a configured backup destination (`Program.cs:1830-1848`).
- With `Hasm__Backup__Destinations` configured, `backup-run` then copies the run to every destination and the exit code is the worst of the run and the replication result (`Program.cs:1658-1672`, `:1784-1800`).

## 5. Monitoring
`Hasm.Admin backup-status <absolute root> [--max-age-hours N]` (N from 1 to 8760; default 26) is READ-ONLY and needs no database settings unless destinations are configured. It prints `Backup status: <code> (exit <n>).` and the newest complete run; warnings name incomplete runs, unreadable `run.json` and unfinished retention deletions. Exit 0 ok, 8 partial or missed runs, 1 failed, missing or stale (`Program.cs:87`, `:418-501`). On Linux `hasm-backup-status.timer` runs it hourly with `--max-age-hours 26` and a non-zero exit fails the unit; wire your monitoring to unit failure (`deploy/linux/hasm-backup-status.service`, `docs/runbooks/linux/INSTALL.md` section 3).

## 6. Replication to destinations (optional)
- `Hasm.Admin backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first]` copies every complete signed encrypted run a destination lacks, byte for byte, verifies by read-back, then renames it into place. It never decrypts and never deletes. Without a configured destination it refuses (exit 3) (`Program.cs:80-83`, `:1694-1713`).
- `Hasm.Admin backup-replica-verify [--destination <id>] [--all]` re-verifies copies already published; a corrupt copy is reported (audit 2042) and left exactly as it is: move the folder away, then run `backup-replicate` (`Program.cs:84-86`, `:1674-1693`).

## 7. Restore drills
These are trial restores only: they never touch live databases or folders.
1. **Trial restore of one company:** `Hasm.Admin trial-restore-company <set-dir> <company-id> <attachment-target-dir> [--keep] [--recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--passphrase-stdin]]`. It restores into a NEW unregistered database, runs the pre-cutover checks and drops it unless `--keep`. An encrypted set needs the recovery key (missing: `recovery_key_required`). Exit 0 ok, 8 warnings, 1 failed. It prints the measured restore time to record in the drill log, and states that the cutover and the audited restore acknowledgement are not available (`Program.cs:62-63`, `:1610-1637`). The attachment target may not lie inside a configured backup destination (`Program.cs:1614`).
2. **Remove a kept trial database:** `Hasm.Admin drop-trial-restore <kept-file>` drops ONLY the database that the `--keep` run recorded in that owner-only file (`Program.cs:66`, `:1714-1717`).
3. **Whole-run recovery test:** `Hasm.Admin backup-recovery-test <run-dir> --recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--keys-export <dir>] [--passphrase-stdin]` verifies, decrypts and restores a whole encrypted run into disposable databases (dropped afterwards). When it passes it writes `recovery-test.json`, after which `backup-status` counts the recovery key as tested; remove the private-key file from the machine afterwards. Exit 0 passed, 8 passed with warnings, 1 failed (`Program.cs:64-65`, `:1638-1655`).
4. **Procedure for the isolation drill** (backup one company, trial restore, compare hashes, negative drill) is the written procedure D-1 in `docs/evidence/lw-batch1/lw-m20/T-QA-006-DRILLS.md`; it is a procedure, not a result. **NOT VERIFIED:** it has not been run on production-like media.

## 8. Retention and legal holds
- `Hasm.Admin backup-retention-preview <root> --keep-last N [--keep-days D]` is READ-ONLY without a database and lists what a policy WOULD remove; the newest complete run is never selected (`Program.cs:89`, `:426-433`).
- `Hasm.Admin backup-retention-plan <root> [--destination <id>] [--json <file>]` is a preview that reads the databases, deletes nothing and writes audit event 2014; `--json` writes the plan to a new owner-only file (`Program.cs:70`, `:2094-2151`).
- `Hasm.Admin backup-hold-place (--run <run-id> | --company <id> [--from <yyyy-mm-dd>] [--to <yyyy-mm-dd>]) --reason <text>` places a legal hold at once; this tool cannot release it. `backup-hold-list` lists the holds (`Program.cs:72-73`, `:2077-2093`).
- `Hasm.Admin backup-retention-apply <root> [--destination <id>]` is INACTIVE: it writes audit 2017 and refuses with `retention_deletion_inactive`, nothing is deleted. Source maps this refusal to exit 3 (`Program.cs:71`, `:2177`, `RetentionService.cs:352-357`).
- `Hasm.Admin encryption-key-retirement-report <backup-root> [<backup-root> ...] [--all-backup-copies-listed] [--json <file>]` is READ-ONLY and retires nothing. Without the attestation flag the report is incomplete (exit 8) and no key is reported retirable; only the given roots are read (`Program.cs:74-79`, `:2027-2062`).

## 9. Closed workflows
`restore-cutover-request`, `restore-cutover-execute`, `restore-cutover-resume`, `backup-destination-retire-request`, `backup-destination-retire-approve`, `backup-destination-attest`, `backup-destination-attest-revoke` and `backup-destination-confirm-independence` always refuse and are audited; nothing is read, filed or changed; the message says "This workflow is not activated" and the exit code is 3 (`Program.cs:1136-1151`). A live restore into production therefore cannot be done with this tool.

## 10. Step-to-source checklist
| # | Step | Command | Source |
|---|---|---|---|
| 1 | Recovery key pair offline | `backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin]` | `Program.cs:210`, `:503-539` |
| 2 | Backup signing key | `backup-signing-keygen` | `Program.cs:214`, `:1814-1829` |
| 3 | Encryption master key | `encryption-keygen <key-id>` | `Program.cs:180`, `:550-562` |
| 4 | Back up all companies | `backup-run <root>` | `Program.cs:211`, `:1656-1673` |
| 5 | Back up one company | `backup-company <company-id> <dir>` | `Program.cs:205`, `:1589-1609` |
| 6 | Export keys | `backup-keys <dir>` | `Program.cs:215`, `:1830-1848` |
| 7 | Monitor | `backup-status <root> [--max-age-hours N]` | `Program.cs:224-225`, `:418-501` |
| 8 | Replicate | `backup-replicate <root> [...]` | `Program.cs:212`, `:1694-1713` |
| 9 | Re-verify copies | `backup-replica-verify [--destination <id>] [--all]` | `Program.cs:213`, `:1674-1693` |
| 10 | Trial restore | `trial-restore-company <set-dir> <company-id> <target-dir> [...]` | `Program.cs:206-207`, `:1610-1637` |
| 11 | Drop kept trial database | `drop-trial-restore <kept-file>` | `Program.cs:209`, `:1714-1717` |
| 12 | Whole-run recovery test | `backup-recovery-test <run-dir> --recovery-key <file> ...` | `Program.cs:208`, `:1638-1655` |
| 13 | Retention preview (no database) | `backup-retention-preview <root> --keep-last N [--keep-days D]` | `Program.cs:226-228`, `:426-433` |
| 14 | Retention plan | `backup-retention-plan <root> [--destination <id>] [--json <file>]` | `Program.cs:216`, `:2094-2151` |
| 15 | Legal hold place and list | `backup-hold-place ...`, `backup-hold-list` | `Program.cs:221-222`, `:2077-2093` |
| 16 | Retention apply (inactive) | `backup-retention-apply <root> [--destination <id>]` | `Program.cs:217`, `:2152-2169`, `:2177` |
| 17 | Key retirement report | `encryption-key-retirement-report <root>... [--all-backup-copies-listed] [--json <file>]` | `Program.cs:223`, `:2027-2062` |
| 18 | Closed workflows | eight `restore-cutover-*` and `backup-destination-*` commands | `Program.cs:218-220`, `:1136-1151` |
| 19 | Nightly backup and hourly status (Linux) | units `hasm-backup.service`, `hasm-backup.timer`, `hasm-backup-status.service`, `hasm-backup-status.timer` | `deploy/linux/` (file names), `docs/runbooks/linux/INSTALL.md` section 3 |

## 11. Differences found and not claimed
- `cli-reference.md` lists exit 1 for `backup-retention-apply` and for the eight closed commands; the source returns 3 for them (`Program.cs:2177`, `:1150`). Recorded as a request to Cloud (`docs/evidence/queue/CLOUD-REQUESTS.md`); this guide follows the source.
- Not described because not in the usage text or not verified: the contents of `Hasm__Backup__Destinations` (read by `BackupDestinations.FromConfiguration`), the retention option names, and the layout inside a run folder beyond `run.json`.
- Not claimed: that a restore works on a production server, that the timers run correctly on a real Linux host, or that the Arabic text had an independent editorial review.
