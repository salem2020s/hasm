# Hand-off to ChatGPT (technical management): LB launch (Cloud, 2026-12-15)

ChatGPT owns Local runtime, delivery and automation tooling only. It does not edit the assignment content, accounting decisions, protected files or migrations.

- Launch base SHA: `<LAUNCH-SHA: filled by the lead>` (branch `feature/batch-1-2-cloud` lineage; Local starts only from this SHA).
- Assignment: `docs/local-worker/v4/backend/LB-LAUNCH-ASSIGNMENT-2026-12-15.md`; prerequisites: `docs/local-worker/v4/backend/LB-TEST-PREREQUISITES-2026-12-15.md`. Phases LB-1, LB-2, LB-3 as ONE continuous assignment; activation gates and merge authority unchanged.
- Local branches to provision: `<LOCAL-BRANCH-LIST: filled by the lead>` (default `local/lb-launch`, optionally `local/lb-1`, `local/lb-2`, `local/lb-3`; checkpoint branches `local/lb-<n>-review-<slice>`).
- Exclusive write allowlist (machine-verifiable): `<ALLOWLIST: copy from the reservation lines of the assignment, filled by the lead>`. Core: `src/backend/Hasm.Infrastructure/Updates/**`, `src/backend/Hasm.Admin/Commands/*.cs`, `src/backend/Hasm.Infrastructure/BankReconciliation/Source/**`, `src/backend/Hasm.Infrastructure/OfflineDrafts/**`, `src/backend/Hasm.Api/LocalWork/OfflineDrafts*.cs`, `docs/PHASE-4.4.md` (implementation notes only), new `Update*`, `StatementSource*`, `OfflineDraft*` test files plus edits to the existing `Update*` test files and existing `Updates/*.cs`, `docs/api-contracts/offline-drafts.md`, `docs/evidence/lb-1|2|3/**`.
- Forbidden list to enforce: `<DENYLIST: filled by the lead>`; minimum: `.github/**`, `tools/verify/**`, `CLAUDE.md`, `docs/COORDINATION.md`, `Program.cs`, `*Setup.cs`, migrations and generators, PermissionCatalog, PrivilegedAccess, presets, `backend.yml`.
- Runtime needs: push at least every 15 minutes to the assigned `local/*` branch (D-635) with remote head verification; PostgreSQL only through `scripts/test-pg/local-pg-test.sh`; owner NuGet prefetch for the launch SHA before the first PostgreSQL run; resource policy per `LB-TEST-PREREQUISITES`.
- Activation: `local_workers_enabled` and the PIN stay with the lead and owner; this file does not activate anything.
