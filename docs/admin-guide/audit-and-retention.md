# Audit: keys, verification, export and retention (administrator guide, DRAFT)

Arabic version: [audit-and-retention.ar.md](audit-and-retention.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every command, option, exit code and message below was read in `src/backend/Hasm.Admin/Program.cs` (cited as `Program.cs:<line>`) or `src/backend/Hasm.Infrastructure/Audit/AuditExportCommands.cs` (cited as `Export.cs:<line>`). Nothing here was run against a real server. **NOT VERIFIED:** behaviour on a production database or a long real audit stream. Full synopses and exit codes are in [cli-reference.md](cli-reference.md) and are not repeated. No human review of the Arabic text is claimed.

## 1. Streams and the verdicts
A **stream** is `system`, a company id, or `business:<company-id>` (`Program.cs:52`). `audit-anchor` takes `system` or a company id in the usage text (`Program.cs:60`) but its error text lists all three forms (`Program.cs:233`).

Verdicts and exit codes used by the verification commands: 0 VERIFIED, 6 FAILED, 7 INCOMPLETE (`Program.cs:52`, `:1035`, `:1042`, `Export.cs:159`). The report prints codes and sequence numbers only: stream, verdict, record count and sequence range, "Verified through sequence", checkpoints and unanchored records, then one line per finding (`Program.cs:2295-2307`). It never prints keys, credentials or event payloads.

## 2. Keys and checkpoints
1. **Create an audit key:** `Hasm.Admin audit-keygen <key-id>` writes a random key file with owner-only permissions into the configured audit key directory, never overwrites, prints only the key id and tells you to back it up and then set `Hasm__Audit__ActiveKeyId` (`Program.cs:302-314`). Failure to create is exit 1; invalid audit configuration is exit 3.
2. **Check key age (read-only):** `Hasm.Admin key-rotation-check [--max-age-days N]` (N 1 to 3650) lists audit and encryption key ids, ages and status codes, never key material; exit 0 nothing due, 8 advisories, 3 configuration, 1 failure (`Program.cs:58`, `:346-356`). Rotation steps per key class are in [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md), not repeated here.
3. **Anchor a stream head:** `Hasm.Admin audit-anchor <stream> [--establish-baseline]` records the head of a sound stream in the checkpoint store and never changes the database. It prints `Stream head anchored at sequence N.` or says the stream is empty. A stream with records and no checkpoint is never baselined automatically; `--establish-baseline` is the explicit, reviewed recovery (`Program.cs:60`, `:1116-1122`, `:1452`).
4. **Readiness gate:** `Hasm.Admin audit-readiness` checks that the key and the checkpoint directory are usable and not writable by others, then verifies the system stream and every Ready company's access and business streams. It creates NO checkpoint and NO baseline. Exit 0 only when every stream is VERIFIED; a business stream without a company runtime credential is reported `NOT VERIFIED` (run `grant-company-runtime <company-id>`) and the result is INCOMPLETE, exit 7 (`Program.cs:59`, `:1423-1453`).

## 3. Verifying a live stream
`Hasm.Admin audit-verify <stream> [--checkpoint-dir <dir>]` is READ-ONLY and uses the least-privilege runtime account (`Program.cs:570`, `:1037-1043`). Exit 0, 6 or 7 as above.  `audit-export` itself points to `audit-verify` when the stored chain is inconsistent (section 4).

During an update the same command has a trial form (`audit-verify <stream> --trial-database <hupdt name> --update-id <id>`); it is refused unless the update switch is on (`Program.cs:280-285`, `:1027-1036`). That path belongs to the update procedure and is not described further here ([updates.md](updates.md)).

## 4. Exporting, verifying and copying evidence
1. **Export:** `Hasm.Admin audit-export <stream> --out <absolute file> [--from-seq N] [--to-seq M]` takes a read-only snapshot of ONE stream into a NEW owner-only file and never overwrites. Exit 0 written, 1 refused, 6 when the stored chain is inconsistent. Refusal codes in the message: `no_records_in_range`, `stream_isolation_violation`, `chain_inconsistent` (run `audit-verify`), `export_too_large` (narrow the range with `--from-seq` and `--to-seq`), `stream_unreadable` (`Program.cs:53`, `Export.cs:83-100`). Success prints the file name, record count, sequence range and the SHA-256 of the file. The export refuses a path inside the update state or installation tree (`Program.cs:263-276`).
2. **Verify the export offline:** `Hasm.Admin audit-export-verify <export file> [--checkpoint-dir <dir>]` needs no database. With the audit key ring and checkpoint copy it can reach VERIFIED; without a key ring or without a checkpoint directory the best possible verdict is INCOMPLETE, and it says so. When the head is not anchored it prints the procedure: run `audit-anchor` for the stream, then export with `--to-seq <the anchored sequence>`; do not make `--allow-incomplete` routine. Every result ends with a note that the manifest's `exportedAt` and any `.sha256` sidecar are informational and NOT evidence (`Program.cs:54`, `:316-327`, `Export.cs:162-189`).
3. **Copy the export to storage:** `Hasm.Admin audit-copy <export file> --dest <absolute dir> [--allow-incomplete]` verifies first and then copies atomically, never overwriting, with a `.sha256` sidecar and a read-back check; it never deletes the source. Exit 0 copied, 6 failed (`export_failed_verification`), 7 incomplete (`export_incomplete`; pass `--allow-incomplete` only deliberately), 1 refused (`Program.cs:55`, `Export.cs:191-204`).

Keep the export file and the checkpoint copies apart (`Export.cs:99`).

## 5. Retention (policy and what the tool does)
The policy is indefinite retention with deletion disabled; audit deletion is not implemented (owner question 4.6-Q1 in the usage text).
- `Hasm.Admin audit-retention-report <stream>` is READ-ONLY: age, size and per-year counts (`Program.cs:56`, `Export.cs:207-216`).
- `Hasm.Admin audit-retention-preview <stream> --keep-days N` (N 1 to 100000) is READ-ONLY: what a policy WOULD remove; NOTHING is deleted (`Program.cs:57`, `Export.cs:17`, `:218-225`).
Both exit 1 with `stream_unreadable` when the stream cannot be read.

Backup retention is a different subject: [backup-restore.md](backup-restore.md) section 8.

## 6. Identity integrity reports (read-only)
- `Hasm.Admin identity-audit-report [--out <file> [--overwrite]]` reconciles user rows against the net state of the verified system audit stream, prints codes, counts and ids and the report hash, and writes only the optional `--out` file (owner-only, never replaced without `--overwrite`). Exit 6 when the report is refused, otherwise 0 (`Program.cs:1097-1115`).
- `Hasm.Admin identity-verify` is READ-ONLY identity integrity verification and prints no key material (`Program.cs:1071-1075`).
Tagging and re-tagging identities are in [identity-and-approvals.md](identity-and-approvals.md).

## 7. Step-to-source checklist
| # | Step | Command | Source |
|---|---|---|---|
| 1 | Create audit key | `audit-keygen <key-id>` | `Program.cs:179`, `:302-314` |
| 2 | Key age check | `key-rotation-check [--max-age-days N]` | `Program.cs:202`, `:346-356` |
| 3 | Anchor stream head | `audit-anchor <stream> [--establish-baseline]` | `Program.cs:204`, `:1116-1122` |
| 4 | Readiness gate | `audit-readiness` | `Program.cs:184`, `:1423-1453` |
| 5 | Verify live stream | `audit-verify <stream> [--checkpoint-dir <dir>]` | `Program.cs:181-183`, `:1037-1043` |
| 6 | Export a stream | `audit-export <stream> --out <file> [--from-seq N] [--to-seq M]` | `Program.cs:185`, `Export.cs:83-100` |
| 7 | Verify export offline | `audit-export-verify <file> [--checkpoint-dir <dir>]` | `Program.cs:186`, `:316-327`, `Export.cs:178-189` |
| 8 | Copy export | `audit-copy <file> --dest <dir> [--allow-incomplete]` | `Program.cs:187`, `Export.cs:193-204` |
| 9 | Retention report | `audit-retention-report <stream>` | `Program.cs:188`, `Export.cs:209-216` |
| 10 | Retention preview | `audit-retention-preview <stream> --keep-days N` | `Program.cs:189`, `Export.cs:218-225` |
| 11 | Identity audit report | `identity-audit-report [--out <file> [--overwrite]]` | `Program.cs:153`, `:1097-1115` |
| 12 | Identity verification | `identity-verify` | `Program.cs:151`, `:1071-1075` |

## 8. Not claimed
- No audit record is ever deleted by any command here; audit deletion is not implemented.
- The checkpoint-store layout, the MAC construction and the exact finding codes of every case are not described (only codes seen in the cited lines).
- The behaviour on a real server and the independent bilingual editorial review are NOT done.
