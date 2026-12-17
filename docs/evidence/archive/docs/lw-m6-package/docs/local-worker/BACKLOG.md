# Claude Local backlog (maintained by Cloud; continuous development, no waiting for merges unless a genuine technical dependency)

**Rule (owner 2026-12-13):** Claude Local always has a package; a package never waits for the preceding package to MERGE unless the dependency below says so; Cloud reviews and merges delivered packages phase by phase; scopes of packages never overlap. Local never reviews, merges, classifies approval routing, edits migrations or protected files.

| Package | Phases (scope) | Genuine dependency | State |
|---|---|---|---|
| LW-M1 | 3.8E, 3.23, 4.4 apply engine | none | DELIVERED (local/LW-M1 5e1b2518); review: 4 Mediums found, Cloud branch claude/lw-m1-integration fixing and integrating |
| LW-M2 | 3.17 R4/R5, 3.8C S2.0, 4.2 L4b/L4c service layer | none (no migration; MIGRATION-REQUESTs for S2a/S2b and licensing tables) | READY (`ASSIGNMENT-LW-M2.md`) |
| LW-M3 | 3.21 recurring run service (0073), 3.26 print backend (0075), 3.20 bank reconciliation service + V-36 (0074), 5.1 stage 3 load validation | migrations 0072-0075 merged on main (PR #787) | READY (`ASSIGNMENT-LW-M3.md`); launch only after #787 is on main |
| LW-M4 | 3.23 remaining reports (after R-slices), 3.24 mixed-currency reports (after 3.18 decisions), 4.6 remaining slices, 4.5 installer E-items that are Linux-testable | 3.17 R4/R5 merged (reports), Q-FX answers (3.24 mixed currency), otherwise none | outline |
| LW-M5 | 3.16 remaining sales slices, 3.15 S6 register (new S6 design revision required first), 3.22 inter-branch posting/mapping | owner accounting answers and D-214 (posting stays closed): only non-posting parts | blocked on owner items; split out when unblocked |
| LW-M6 | 4.0 V-7 real-backend scenarios (preferences, assistance guide finding, two-company membership), PostgreSQL test-gap closure (preference, session/lockout, access grant) with Local-run PG tests | none (no migration, no protected file; harness edits additive only) | READY (`ASSIGNMENT-LW-M6.md`); check COORDINATION (l)/(n) for `src/frontend/e2e-fullstack/*` at launch |
| not for Local | 3.8D costing replay/revaluation (Critical, Opus review and Cloud authorship), 4.1 S4-S8 and 4.3 slice 7 (security/backup critical), UI (Codex) | - | Cloud / Codex |

Cloud keeps this table current at every merge; the next package is written BEFORE the current one finishes.
