# Troubleshooting the administration tool and the Linux scripts (administrator guide, DRAFT)

Arabic version: [troubleshooting.ar.md](troubleshooting.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every code, message and exit code below was read in `src/backend/Hasm.Admin/Program.cs` (cited as `Program.cs:<line>`), in `scripts/linux/*`, or in the code named next to it. Only codes that appear in the cited lines are listed: this is NOT the complete set of codes the product can produce, and the meaning of a code beyond its name and the cited behaviour is NOT DESCRIBED. Nothing was reproduced on a real server. HTTP API error codes are a separate catalogue: [../api-reference/error-codes.md](../api-reference/error-codes.md) and [../api-reference/CONVENTIONS.md](../api-reference/CONVENTIONS.md); they are not repeated. No human review of the Arabic text is claimed.

## 1. First steps for any failure
1. Read the exit code, then the last message. Every refusal of `Hasm.Admin` says "nothing was changed" or names what was left; messages carry stable codes and never keys, passwords or physical database names (`Program.cs:93`).
2. Look the exit code up in section 2, then the code in sections 3 to 8.
3. For a configuration problem run `Hasm.Admin postgres-preflight [--lang en|ar]` (read-only; on Linux `bash check-postgres.sh`, see [linux-operations.md](linux-operations.md) section 3).
4. If you must send diagnostics, create a support bundle (section 9); never copy `admin.env` or logs by hand.

## 2. Exit codes of `Hasm.Admin` (`Program.cs:95`)
| Code | Name | Typical cause in the source |
|---|---|---|
| 0 | Ok | success |
| 1 | Failed | the command refused or failed; also refused by the update-open gate or by the output-path gate (`Program.cs:257-276`) |
| 2 | Usage | wrong or missing arguments (the full usage text is printed, `Program.cs:233`); a command not classified for independent approval (`Program.cs:237-240`); a secret or code that must come from a variable or prompt when input is redirected |
| 3 | BadConfig | invalid database, audit, encryption or backup settings (`Program.cs:572-576`); the encryption key ring is unavailable; a closed workflow; retention deletion inactive |
| 4 | InProgress | another run or a destination is busy |
| 5 | AdminExists | `bootstrap-admin` when an identity administrator already exists |
| 6 | AuditFailed | audit verification failed or the stored chain is inconsistent |
| 7 | AuditIncomplete | audit verification incomplete |
| 8 | PartialFailure | partial failure, warnings or advisories |
| 9 | ApprovalRequired | an approved request is required, or an approval was refused |

## 3. Backup and restore
Source of this table: `Program.cs:1730-1738` (exit by code), `:1665-1666`, `:1691`, `:1607` (warnings), `:489-497` (`backup-status` lines).
| Code or text | Exit | What to check |
|---|---|---|
| `backup_encryption_not_configured`, `recovery_key_invalid`, `signing_key_unavailable`, `unencrypted_ack_invalid`, `unencrypted_ack_with_recovery_key` | 3 | recovery public key and signing key settings ([backup-restore.md](backup-restore.md) sections 1 and 3); never use the unencrypted development setting in production |
| `attachment_storage_not_configured`, `database_not_configured`, `destination_config_invalid`, `destination_duplicate`, `destination_overlaps_source`, `destination_unknown`, `symbolic_link_refused`, `retention_below_minimum`, `invalid_run_id` | 3 | `Hasm__Backup__Destinations` and the attachment and database settings; a destination is never skipped |
| `recovery_keygen_on_server` | 3 | `backup-recovery-keygen` is refused where `Hasm__Database__*` settings exist; run it on an offline workstation |
| `run_in_progress`, `company_busy`, `destination_busy`, `retention_in_progress` | 4 | another run, company backup or replication holds the lock; wait and retry |
| `recovery_key_required`, `unencrypted_set_refused` | 1 | a trial restore of an encrypted set needs `--recovery-key` and a trust option |
| `key_ids_missing` (warning) | 8 | the key directory lacks key ids the set needs; back up the missing keys, then `backup-keys` |
| `link_check_unavailable` (warning) | 8 | replica independence from other storage was not checked on this platform |
| `Backup status: <code> (exit <n>)` | 0, 8 or 1 | partial or missed runs (8), failed, missing or stale (1) |
| `[WARNING] company_missed_runs`, `incomplete_runs`, `unreadable_reports`, `retention_deletion_incomplete` | 8 | read the lines printed by `backup-status`; an unreadable `run.json` means investigate before relying on the newest run |
| `audit_unreadable` | non-zero overall status | with destinations configured, the system audit stream could not be read |
| a corrupt replica (`Re-verification ... CORRUPT`) | 1 | the copy is left as it is: move the folder away, then `backup-replicate` (`Program.cs:1686`) |
| `retention_deletion_inactive` | 3 | `backup-retention-apply` is not active by design; nothing is deleted |
| any other `<command> stopped (<code>)` | 1 | the code names the stage; PostgreSQL failures print only `PostgreSQL error <SqlState>` (`Program.cs:1722`, `:1742`) |

## 4. Audit
| Code or text | Exit | What to check |
|---|---|---|
| verdict FAILED in `audit-verify` | 6 | do not trust the stream; keep the evidence and escalate; compare with an anchored export |
| verdict INCOMPLETE | 7 | missing key ring, checkpoint directory, or unanchored head (`audit-anchor`) |
| `audit-readiness` `NOT VERIFIED: stream business:<id>` | 7 | run `grant-company-runtime <company-id>` or restore the credential file (`Program.cs:1439`) |
| `Audit readiness: NOT READY` | 6 or 7 | a stream with records and no checkpoint is never baselined automatically; `audit-anchor --establish-baseline` is the explicit, reviewed recovery (`Program.cs:1452`) |
| `audit-export refused (no_records_in_range)`, `(stream_isolation_violation)`, `(export_too_large)`, `(stream_unreadable)` | 1 | range, stream name, narrow with `--from-seq`/`--to-seq` |
| `audit-export refused (chain_inconsistent)` | 6 | run `audit-verify` first |
| `audit-copy refused (export_incomplete)` | 7 | the export could not be fully verified; `--allow-incomplete` only deliberately |
| `audit-copy refused (export_failed_verification)` | 6 | the export fails verification; nothing was copied |
| "no audit key ring is available" / "no checkpoint directory is given" | 7 (best verdict) | give `--checkpoint-dir` or configure the audit key directory |
| `The key could not be created (it may already exist ...)` (`audit-keygen`, `encryption-keygen`) | 1 | existing keys are never overwritten |

## 5. Identity and approvals
Source: `Program.cs:662-675`, `:786-788`, `:813-833`, `:934-935`, `:1016-1024`.
| Code or text | Exit | What to check |
|---|---|---|
| `approval_not_found` | 1 (show, approve) | the request id |
| `approval_integrity_failed`, `approval_not_pending: <status>`, `confirmation_hash_mismatch` | 9 | the request changed, is no longer pending, or the typed hash differs from the one `approval-show` printed |
| `Refused (<code>)` after filing or approving | 9 | the framework refused (requester equals approver, target, ineligible person, not enrolled); use a DIFFERENT enrolled identity administrator |
| `Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted.` | 2 | input is redirected and no code variable is set |
| `marker_consumed`, `bootstrap_event_exists`, `not_exactly_one_administrator` (`bootstrap-second-admin`) | 9 | the one-time bootstrap is consumed or the precondition does not hold; no retry path exists in this tool |
| `This company is past its initial provisioning ...` (`grant-company-admin`) | 9 | use `--approval <request-id>` |
| `grants a privileged role and needs --approval <request id>` | 9 | file and approve a request first |
| `This revocation would remove the user's coverage by the company MFA policy ...` | 9 | file an `approval-request-access mfa-coverage-offline-removal` request, approve it, then rerun with `--approval` |
| `The user is not an active member of this company` | 1 | membership is never created by the grant commands |
| `dr_verifier_unavailable` (`emergency-activate`, `mfa-dr-reset`, `grant-first-approver`) | 1 | expected today: these refuse until the owner-gated persistent stores exist |
| emergency refusals `approval_not_found`, `not_approved`, `operation_not_wired`, `payload_mismatch`, `expired`, `cooling_off`, `epoch_mismatch`, `already_executed` | 9 | the approval is missing, not approved, mismatched or used; other emergency causes exit 1 |
| "The encryption key ring is not available" | 3 | `Hasm__Encryption__KeyDirectory` and `Hasm__Encryption__ActiveKeyId` |

## 6. Updates
| Code or text | Exit | What to check |
|---|---|---|
| `Refused: update_apply_not_wired` | 1 | expected: apply, rollback, resume, commit and release are not wired ([updates.md](updates.md) section 1) |
| `Refused: update_apply_prerequisites_unbuilt. Hasm__Update__ApplyEnabled cannot be used until these are built: ...` | 1 | expected: the switch cannot activate apply today; unset it |
| `Refused: <package code>. Nothing was changed.` (`update-verify`, `update-preflight`) | 1 | the code names the failed check; get a correct package and trust file |
| `Refused: file_unreadable`, `package_malformed`, `database_unreachable` | 1 | file permissions or path; package; database settings and reachability |
| `Refused: <marker code>. Nothing was changed.` for any other command | 1 | an update is open; mutating commands refuse until it is released (`Program.cs:249-261`) |

## 7. Linux scripts
| Script | Exit | Meaning |
|---|---|---|
| `install-layout.sh` | 2 | usage or not a package directory |
| `install-layout.sh` | 4 | package integrity check failed (manifest missing, empty or malformed; extra or missing file; checksum mismatch; duplicate entry; unsafe path; symlink or special file; file name with a newline); nothing changed, also in `--dry-run` |
| `install-layout.sh` | 1 | not root and not `--dry-run` |
| `check-postgres.sh` | 1, 2, 3 | unreadable env file or missing assembly; usage; refused TLS mode or insecure transport (then the `postgres-preflight` code) |
| `V3-health-smoke.sh` | 2, 3, 4 | not alive or unexpected answer; alive but not ready (503: database not reachable); usage refused |
Sources: `scripts/linux/install-layout.sh:9-50`, `scripts/linux/check-postgres.sh:12-32`, `scripts/linux/V3-health-smoke.sh:1-56`.

## 8. PostgreSQL pre-flight
`postgres-preflight` prints `[status] id: message` per check and then the result; exit 0 ready, 3 settings invalid, 1 another check failed; an unexpected error prints "The preflight failed with an unexpected error; nothing was changed." (`Program.cs:394-416`). The check identifiers and their messages come from `PostgresPreflight` and are NOT listed here.

## 9. Support bundle
`Hasm.Admin support-bundle --out <absolute dir> [--log-dir <absolute dir>] [--passphrase-stdin]` writes ONE new encrypted file with a generated name: the tool and OS versions, the `Hasm__*` settings with secrets redacted, and the tails of logs from `--log-dir`; no database and no company data are read. The passphrase comes from a hidden prompt (twice) or standard input, never an argument; send the bundle only together with the passphrase through a separate channel. Refusals print `Refused: <code>` (`support_bundle_failed` for an unexpected failure), no partial file is left, exit 1; wrong usage or redirected input without `--passphrase-stdin` is exit 2 (`Program.cs:358-382`). Redaction limits and the key-rotation steps are in [../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md](../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md) and [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md).

## 10. Step-to-source checklist
| # | Step | Command | Source |
|---|---|---|---|
| 1 | Read the exit code | exit code table | `Program.cs:95` |
| 2 | Usage and classification refusals | any command | `Program.cs:231-241` |
| 3 | Pre-flight | `postgres-preflight [--lang en|ar]` | `Program.cs:203`, `:394-416` |
| 4 | Backup status | `backup-status <root> [--max-age-hours N]` | `Program.cs:224-225`, `:418-501` |
| 5 | Backup exit mapping | backup commands | `Program.cs:1730-1738` |
| 6 | Audit verdicts | `audit-verify`, `audit-readiness` | `Program.cs:1037-1043`, `:1423-1453` |
| 7 | Approval refusals | `approval-*` | `Program.cs:662-675`, `:728-731` |
| 8 | Update refusals | `update-*` | `Program.cs:280-300`, `:341-343` |
| 9 | Linux scripts | `install-layout.sh`, `check-postgres.sh`, `V3-health-smoke.sh` | `scripts/linux/` |
| 10 | Support bundle | `support-bundle --out <dir> [...]` | `Program.cs:201`, `:358-382` |

## 11. Not claimed
This guide is not a catalogue of every code; it does not describe recovery from a corrupted database, a lost key or a lost recovery key (key retirement and recovery decisions are owner and Cloud matters), and nothing in it was reproduced on a real server.
