# Q-L17 STATUS

- Work item: Q-L17 backend wiring and functional completion
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A (under the Local lead)
- Working branch: local/q-l17-backend-wiring
- Starting commit: 8778874d3505 (origin/feature/batch-1-2-cloud HEAD)
- Scope: (1) register PgAdvisoryRecurringLeaseStore and host RecurringTickDriver (OFF by default; retry route stays 501, D-663); (2) inventory of written-but-unwired backend services (docs/evidence/queue/q-l17/WIRING-INVENTORY.md) and wiring of WIRE-NOW items, one commit each, Opus-review items in separate marked commits.
- Reservations (single writer): src/backend/Hasm.Api/Program.cs, src/backend/Hasm.Api/**/*ApiSetup.cs, Map/Add registration lines, new wiring tests.
- Not touched: protected files, migrations, PermissionCatalog/presets/PrivilegedAccess, D-214 posting, D-569 licensing, backend.yml registry, Codex UI.
- Start UTC: 2026-12-17
- Status: ACTIVE
