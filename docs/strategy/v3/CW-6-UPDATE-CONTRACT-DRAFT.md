# CW-6: update contract (N-9 / UPD-002), DRAFT

DRAFT. Date 2026-12-15. Documentation only; no route exists, no permission code is defined, no behaviour is added. Real apply is gated by T-WIN-005 (signed packages, code-signing certificate, owner VM) and by the OPEN questions Q-UPD-001 (signing-key ceremony/custodian) and Q-UPD-002 (code-signing certificate), both OPEN (DP-21). Matrix rows: N-9, CW-6, section D of `docs/strategy/v3/CLOUD-V3-DEPENDENCY-RESOLUTION-MATRIX-2026-12-15.md`. Vocabulary was read from `src/backend/Hasm.Infrastructure/Updates/`; names not listed here were not verified.

## 1. Approved policy this draft is limited to
* Q-UPD-004 / D-232: applying a PRODUCTION update needs a named MFA-verified administrator AND an independent approval (approval kind `update-apply`).
* D-233: licence entitlement for new feature versions is separate (Phase 4.2); owned versions keep security/bug-fix support; the update apply itself checks no entitlement.
* D-231 Q1/Q3: dedicated offline-custody update-signing key; NEVER automatic rollback after normal business has resumed; update installation is manual, signed, backed up, audited.
* D-173 (preflight, read-only), D-175 (journaled apply, observed-state resume), D-177. Q-UPD-003 (distribution) ACCEPTED-RECOMMENDED.

## 2. Surface that exists today: CLI/engine only
There is NO update HTTP route and no update endpoint in `Hasm.Api` (matrix N-9, grep verified by the matrix author). Commands (`UpdateApplyCommands`): `update-status` (read-only observer, `--state-dir`), `update-apply <package> --trust --state-dir --install-dir --platform [--operator --approval --backup-root ...]`, `update-rollback`. Whether the web client may read update state over HTTP, which fields it may see and its permission code are NOT approved and are NOT defined here (design decision after T-WIN-005; owner-independent lead decision to be recorded in `docs/DECISIONS.md`).

## 3. Existing vocabulary (read from code; for fixtures and display only)
* Journal phase (`UpdateJournalPhase`): `Begin, Intent, Done, Failed, RollbackIntent, RollbackDone, RollbackFailed, Applied, RolledBack, Committed`.
* Outcome (`UpdateOutcome`): `None, InProgress, RollingBack, Applied, RolledBack, RollbackFailed, Committed, ForwardFailed`.
* Journal state fields (`UpdateJournalState`): `Outcome, IntentSteps, DoneSteps, RolledBackSteps, InFlight, FailedStep, FailureCode, PastPointOfNoReturn` and per-step intent details (ids and versions only, never a secret). Journal file `update-journal.jsonl` (hash-chained, owner-only), lock `update.lock`; refusals `journal_corrupt`, `update_in_progress`.
* Preflight (`UpdateJournalPreflight`) findings `{code, subject}`: `system_database_facts_invalid, database_tag_invalid, company_not_ready` (company state must be exactly `Ready`), `migration_journal_missing, migration_journal_incompatible`; others present in the Updates namespace: `version_not_newer, version_out_of_range, platform_unsupported, postgres_unsupported, desktop_client_unsupported, api_compatibility_downgrade, database_level_downgrade`.
* Package integrity (`UpdatePackageVerifier`; files `update-manifest.json`, `update-manifest.json.sig`): `manifest_invalid, manifest_format_unknown, package_digest_mismatch, package_entry_missing, package_entry_unlisted, package_entry_duplicate, package_entry_symlink, package_entry_unsupported, package_malformed, package_missing, package_unreadable, package_path_invalid, package_too_large, package_too_many_entries, package_metadata_too_large, signature_missing, signature_invalid`.
* Trust (`UpdateTrust`): `signing_key_unknown, signing_key_mismatch, signing_key_retired, signing_key_revoked_by_own_list, signing_key_compromised, signing_key_wrong_purpose, trust_list_invalid, trust_list_regression, trust_list_one_way`. Approval: `approval_refused`.
* Gate: `UpdateApplyReadiness` refuses `Hasm:Update:ApplyEnabled=true` (environment `Hasm__Update__ApplyEnabled`) with `update_apply_prerequisites_unbuilt`.
* Staged-rollback status: derived from `Outcome` (`RollingBack`, `RolledBack`, `RollbackFailed`) and `PastPointOfNoReturn`; per D-231 Q3 there is no automatic rollback after reopening, so a status after that point must say recovery follows the separately approved restore procedures.

## 4. Nine unbuilt apply prerequisites (engine work, tests first, behind the gate)
`trial_migration_on_copies`, `preflight_rerun_at_apply`, `run_retention_restore_provisioning_locks`, `update_open_marker_in_other_commands`, `full_health_check`, `forward_resume_command`, `rollback_failure_audit`, `runtime_grants_after_migration`, `update_commit_and_release`. Their owner decisions exist (D-173, D-175, D-231, D-232, D-233, D-177); exercise needs T-WIN-005. Order: T-UPD-002 (Batch 2, L5) after T-WIN-005; T-UPD-003 and T-LNX-005 (L6) after T-UPD-002.

## 5. Open points (owner or lead; register consulted first: Q-UPD-004, D-231/232/233 answer policy only)
* Q-UPD-001 and Q-UPD-002: OPEN, owner/external; gate T-WIN-005 and any real signed apply; they do not gate this draft.
* HTTP read surface, permission code, and which fields reach the web UI: undecided (lead decision after T-WIN-005 design; not an accounting question).
* Final user-facing state names for the UI: must be derived from section 3 with an independent review; not fixed here.
* NOT VERIFIED: completeness of the vocabulary lists (read by grep of string literals and enums, not every code path); behaviour on a real Windows/Linux install.
