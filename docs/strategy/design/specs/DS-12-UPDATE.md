# DS-12 Software update screens (check, preflight report, apply progress, rollback)

Label: PHASE-DERIVED from `docs/PHASE-4.4.md` (CLI only: `update-verify`, `update-preflight`, `update-apply`, `update-commit`, `update-rollback`, `update-status`); NO HTTP contract exists (T-UPD-003 must write it first). NEEDS FIDELITY REVIEW and contract-blocked. Task: T-UI-007 (update). The UI is a thin presentation of server-produced reports; the operator must be a named administrator with MFA (D-099) and `update-apply` needs an approval (Q2): the UI never performs verification, backup or migration itself.

## 1. Screen
`bounded` width, Tabs: **Status** (current version, last update journal outcome, `update-status`), **Package** (select package file, shows `update-verify` result: signature/compatibility/version, desktop client range of the package (D-177)), **Preflight** (report of checks: package, backup requirement D-174 via `backup-status`, trial migration on disposable copies per database with failing database TAG and migration on `trial_migration_failed`, roles unchanged (`role_changed_by_update`), space (typed acknowledgement `db_space_unconfirmed` when PostgreSQL is remote), clients), **Apply** (progress timeline of journaled steps: quiesce, own full backup, migrate, switch, health check, commit; each step with state and timestamp), **History** (journal entries read-only).
Sticky bar: Run preflight, Apply (disabled until preflight passed on the current package hash; confirm dialog states "users are disconnected and the system is read-only during the update"), Roll back (only where the contract says a rollback is possible), Cancel/Close.

## 2. States
During apply the app is quiesced: the shell shows a maintenance page for other users (server decision); the administrator sees progress by polling `update-status` (poll interval from server header, otherwise 5 s; no busy loop). Failure shows the stable refusal code translated plus the journal step; rollback result shown. Apply is not resumable from the UI after a crash: shows the recovery instruction from the server text.

## 3. Acceptance
Apply never enabled without a passing preflight bound to the same package hash; no client-side version comparison logic beyond display; progress and result announced via live region; AR/EN; desktop Tauri build shows the same screen (the Tauri updater of the client is a separate adapter; not part of this spec).
Missing for completion: HTTP contract for the six commands, polling semantics, authorization model (MFA step-up flow), whether Web clients stay connected. Traceability: ROADMAP 4.4; D-174, D-177, D-099.
