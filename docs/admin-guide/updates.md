# Updates: verify, pre-flight, approval and status (administrator guide, DRAFT)

Arabic version: [updates.ar.md](updates.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every command, option, exit code and message below was read in `src/backend/Hasm.Admin/Program.cs` (cited as `Program.cs:<line>`) or in `src/backend/Hasm.Infrastructure/Updates/` (cited by file name). Nothing here was run against a real server or a real update package. No human review of the Arabic text is claimed.

## 1. What works today and what does NOT
| Capability | State, as stated by the source |
|---|---|
| Verify a package (`update-verify`) | READ-ONLY, no database, NO apply path (`Program.cs:91`, `:329-344`) |
| Pre-flight a package against the live databases (`update-preflight`) | READ-ONLY; the trial migration is NOT run (`Program.cs:1157-1178`) |
| File the approval request for one package and one platform (`update-approval-request`) | works as a request; a different administrator approves it with `approval-approve` (`Program.cs:735-762`) |
| Read the state of an update (`update-status`) | READ-ONLY (`UpdateApplyCommands.cs:138-148`) |
| Apply an update (`update-apply`), roll back (`update-rollback`), resume, commit, release | **NOT WIRED.** They refuse with `update_apply_not_wired` and change nothing (`Program.cs:90`, `:292-300`, `UpdateApplyCommands.cs:94-95`). |

**The apply path cannot be switched on today.** Setting `Hasm__Update__ApplyEnabled=true` does not activate it: the command is refused with `update_apply_prerequisites_unbuilt` while two prerequisites are unbuilt (`run_retention_restore_provisioning_locks` and `runtime_grants_after_migration`) and prints that list (`Program.cs:246-247`, `:286-291`, `UpdateApplyReadiness.cs:13-24`). Do not describe or plan an upgrade as available. Installer and licensing steps are outside this guide and are owner-gated.

## 2. Verify a package (read-only)
`Hasm.Admin update-verify <absolute package.hup> --trust <absolute file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N]`.
- The signature is checked under the publisher trust BEFORE the manifest is parsed; then the entry digests, the ZIP rules, the one-way trust list and the compatibility facts you state (`Program.cs:91`).
- Each option may appear at most once; paths must be absolute; numbers digits only (`Program.cs:1901-1927`).
- Success prints `Verified: package version <v> signed by <key id>. Nothing was changed.`, then `Checked: ...` and `Not checked (no facts given): ...`. A compatibility check is only performed for a fact you supplied, so supply every fact (`Program.cs:336-338`).
- Failure prints `Refused: <code>. Nothing was changed.` and exits 1. Codes seen in the source include `signature_missing`, `signature_invalid`, `signing_key_unknown`, `signing_key_retired`, `signing_key_compromised`, `package_digest_mismatch`, `package_malformed`, `package_entry_symlink`, `trust_list_regression`, `version_not_newer`, `database_level_downgrade`, `platform_unsupported`, `postgres_unsupported`, `desktop_client_unsupported`, `api_compatibility_downgrade`, `file_unreadable` (`Program.cs:341-343`, `Updates/UpdatePackageVerifier.cs` and neighbours). The meaning of each code beyond its name is NOT DESCRIBED here.

## 3. Pre-flight (read-only)
`Hasm.Admin update-preflight <absolute package.hup> --trust <file> [the same stated facts] [--install-dir <absolute dir>] [--db-space-ack <text>]` verifies the package, then compares the live migration journals; no apply, no trial migration, nothing changed.
- It needs the database settings (privileged account).
- On success: `Preflight ok for package version <v>: <n> database(s); checks 3, 5 (database part) and 6 (snapshot readable only)`, plus `and 7` when `--install-dir` is given, otherwise `check 7 NOT run (no --install-dir)`; and `Trial migration was NOT run. Nothing was changed.`
- Failures print `Refused: <code> (<tag>).` per finding, exit 1; an unreachable database is `Refused: database_unreachable` (`Program.cs:1157-1178`).
- `update-verify` refuses `--install-dir` and `--db-space-ack`; only `update-preflight` accepts them (`Program.cs:1899`, `:1915-1916`).

## 4. Approval of one package for one platform
1. `Hasm.Admin update-approval-request <absolute package.hup> --platform <p> --operator <administrator-login>`. The operator's second factor is read from `HASM_OPERATOR_MFA_CODE` or a hidden prompt (never an argument; with redirected input and no variable the command stops with exit 2). It files the request bound to the SHA-256 of the package and the platform, and prints `Approval request <id> filed (update.apply, package ...)` with the next step (`Program.cs:192`, `:735-762`). A file that cannot be read: `Refused (file_unreadable)`, exit 1; a refusal by the framework: exit 9.
2. A DIFFERENT enrolled identity administrator approves it: `approval-approve <request-id> --operator <login>` ([identity-and-approvals.md](identity-and-approvals.md) section 3).
3. The printed next step is `update-apply ... --operator ... --approval <id>`, which is NOT WIRED today (section 1). The platform name accepts only letters, digits, `-`, `_`, `.` up to 32 characters (`UpdateApplyCommands.cs:34`).

## 5. Status of an update
`Hasm.Admin update-status --state-dir <absolute dir>` is READ-ONLY. It prints `Update state: <outcome>. Records: <n>. Steps done: <a>/<b> started.` and, as applicable, `Interrupted in step: ...`, `Failed step: ... (<code>)`, a torn-tail note, `Rollback failed: an operator must act (update-rollback to retry).` and `Past the point of no return: forward only.` (`UpdateApplyCommands.cs:138-148`). The rollback instruction is the tool's text; `update-rollback` itself is not wired today.

## 6. Other update commands (for completeness; not usable as an upgrade)
`update-health` (READ-ONLY health probe of this binary: configuration valid, system database reachable; prints `healthy`) and `update-health --catalog <system or company-id>` (proves runtime-role privileges against this build's catalog; exit 0, 1 or 2) are used by the update's health step (`Program.cs:193`, `:1179-1201`). `migrate-database` and the trial form of `audit-verify` act only on a trial copy that an update marked as its own and are refused unless the update switch is on (`Program.cs:280-285`, `:1202-1212`). While an update is open, every mutating command refuses and changes nothing (`Program.cs:249-261`).

## 7. Step-to-source checklist
| # | Step | Command | Source |
|---|---|---|---|
| 1 | Verify package | `update-verify <pkg> --trust <file> [facts]` | `Program.cs:190`, `:329-344`, `:1901-1927` |
| 2 | Pre-flight | `update-preflight <pkg> --trust <file> [facts] [--install-dir <dir>] [--db-space-ack <text>]` | `Program.cs:199`, `:1157-1178` |
| 3 | File approval request | `update-approval-request <pkg> --platform <p> --operator <login>` | `Program.cs:192`, `:735-762` |
| 4 | Approve | `approval-approve <request-id> --operator <login>` | `Program.cs:148`, `:728-731` |
| 5 | Update state | `update-status --state-dir <dir>` | `Program.cs:198`, `UpdateApplyCommands.cs:138-148` |
| 6 | Apply, rollback, resume, commit, release (NOT WIRED) | `update-apply`, `update-rollback`, `update-resume`, `update-commit`, `update-release` | `Program.cs:194-198`, `:292-300`, `UpdateApplyReadiness.cs:13-24` |

## 8. Not claimed
- No update has been applied, rolled back or released by this documentation or by Local. The apply path is inert and cannot be enabled today.
- The format and creation of the package, the publisher trust list and the signing keys are NOT described (no command to create them is in the usage text); update signing is owner-gated.
- Windows and Linux installer behaviour for updates is NOT VERIFIED and outside this guide.
