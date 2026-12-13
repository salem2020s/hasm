# Claude Local backlog (maintained by Cloud; continuous development, no waiting for merges unless a genuine technical dependency)

**Rule (owner 2026-12-13):** Claude Local always has a package; a package never waits for the preceding package to MERGE unless the dependency below says so; Cloud reviews and merges delivered packages phase by phase; scopes of packages never overlap. Local never reviews, merges, classifies approval routing, edits migrations or protected files.

| Package | Phases (scope) | Genuine dependency | State |
|---|---|---|---|
| LW-M1 | 3.8E, 3.23, 4.4 apply engine | none | DELIVERED (local/LW-M1 5e1b2518); review: 4 Mediums found, Cloud branch claude/lw-m1-integration fixing and integrating |
| LW-M2 | 3.17 R4/R5, 3.8C S2.0, 4.2 L4b/L4c service layer | none (no migration; MIGRATION-REQUESTs for S2a/S2b and licensing tables) | DELIVERED (local/LW-M2 4b60818e; integration PR #792 open) |
| LW-M3 | 3.21 recurring run service (0073), 3.26 print backend (0075), 3.20 bank reconciliation service + V-36 (0074), 5.1 stage 3 load validation | migrations 0072-0075 merged on main (PR #787) | DELIVERED (local/LW-M3 b207218f; integration PR #794 open) |
| LW-M4 | 3.15 S3 (goods receipt, supplier invoice, purchase return skeletons) and 3.16 S3 (delivery, invoice, return skeletons), TEST composition, no effect (`ASSIGNMENT-LW-M4.md`) | none | CLOSED. Outcome: the S3 skeletons already existed on main (slice evidence was not verified before assignment); Local delivered 33 unit tests and 21 PostgreSQL tests (written, NOT executed) at local commit 3831ad4c (4b1c8cde per the lead's later note; NOT on origin, NOT VERIFIED here); no further LW-M4 scope |
| LW-M5 | 3.16 remaining sales slices, 3.15 S6 register, 3.22 inter-branch posting/mapping | owner accounting answers and D-214 (posting stays closed) | BLOCKED on owner items; nothing eligible without posting |
| LW-M6 | 3.23 operational report endpoints and exports, 3.8E valuation endpoint, 3.17 party statement and ageing export, 3.19 cheque report export, then small V-7 real-backend scenarios (4.0) | none (no migration; PR #793 owns the 3.24 endpoint and is excluded) | READY (`ASSIGNMENT-LW-M6.md`, rewritten 2026-12-13: replaces the tests-only V-7 scope; slice evidence inside) |
| LW-M7 | 3.25 visual report designer backend engine (model, formulas, grouping, chart data, authorization-safe execution, export, security suite) | none; persistence = MIGRATION-REQUEST, store behind an interface | READY (`ASSIGNMENT-LW-M7.md`; Opus security review by Cloud) |
| LW-M8 | 3.26 document and print engine (A4/A5/thermal PDF, barcode, print and template endpoints, sealed reprint) | PR #794 merged (PrintTemplate lifecycle/rendering) and Cloud answers N-326-1/3/7 | GATED (`ASSIGNMENT-LW-M8.md`) |
| LW-M9 | 3.20 reconciliation API (no close) and 3.21 recurring management API | PR #794 merged; N-320-2..5 stay with Cloud/owner | GATED (`ASSIGNMENT-LW-M9.md`) |
| checked and NOT eligible (2026-12-13, slice level) | 4.7 backend (needs a migration and owner question 4.7-Q1; `feature/4.7-5x-local`), 4.5 wizard (Windows evidence NOT VERIFIED, needs 4.1/4.4 activation), 3.12 remainder (Cloud, security), 3.14/3.15/3.16/3.17/3.18/3.19/3.22 posting parts (D-214), 3.24 mixed currency (Q-FX), 3.27 M2+ (owner items), 5.1 stage 2 (reference environment UNKNOWN), 5.3 (owner acceptance) | - | - |
| not for Local | 3.8D costing replay/revaluation (Critical, Opus review and Cloud authorship), 4.1 S4-S8 and 4.3 slice 7 (security/backup critical), UI (Codex) | - | Cloud / Codex |

Cloud keeps this table current at every merge; the next package is written BEFORE the current one finishes.

Concurrency: up to four Local agents; M6 and M7 are launchable now, M8 and M9 after PR #794 merges. `PermissionCatalog.cs`, the backend.yml registry and `errorCodes.test.ts` are Cloud-owned: every package writes requests, never edits them. `scripts/test-pg/local-pg-test.sh` is on `origin/claude/local-pg-runner` (fcc3cbb0), NOT on main at 17273f7e: until it merges, Local PostgreSQL runs are NOT VERIFIED.
