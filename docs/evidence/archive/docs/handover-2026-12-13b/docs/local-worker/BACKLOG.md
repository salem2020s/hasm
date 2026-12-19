# Claude Local backlog (maintained by Cloud; continuous development, no waiting for merges unless a genuine technical dependency)

**Rule (owner 2026-12-13):** Claude Local always has a package; a package never waits for the preceding package to MERGE unless the dependency below says so; Cloud reviews and merges delivered packages phase by phase; scopes of packages never overlap. Local never reviews, merges, classifies approval routing, edits migrations or protected files.

| Package | Phases (scope) | Genuine dependency | State (2026-12-13 evening handover) |
|---|---|---|---|
| LW-M1 | 3.8E, 3.23, 4.4 apply engine | none | DELIVERED `local/LW-M1` 5e1b2518. Opus review: request changes (M-1 valuation snapshot, M-2 update lock, M-3 staging mutation test, M-4 rollback refusal; Lows). Cloud branch `claude/lw-m1-integration` 759642c2 fixes all four plus Lows and integrates (routing classification, Program.cs hook, registry +5 classes, header 3185). Opus review of that head RUNNING; then PR + hosted CI + merge. |
| LW-M2 | 3.17 R4/R5, 3.8C S2.0, 4.2 L4b/L4c service layer | none | READY and launch command issued (owner execution NOT CONFIRMED at handover). Deliver with `/finish`. |
| LW-M3 | 3.21 run service, 3.20 service + V-36 five conditions, 3.26 print backend, 5.1 stage 3 plan | migrations 0072-0075 on main: SATISFIED (PR #787, merge 0ac1236a) | READY (`ASSIGNMENT-LW-M3.md`); launcher entry in `claude/lw-m1-setup` b684af16. May run in a second console next to LW-M2 (two Local agents allowed) or after it. |
| LW-M4 | 3.15 S3 and 3.16 S3 document skeletons (TEST composition, no effect), contracts, PG tests written | none (S1/S2 merged; 3.15 D-492 pricing stays deferred) | READY (`ASSIGNMENT-LW-M4.md`, commit eb9c0160); launcher entry added. Disjoint paths, BUT launcher b684af16 cannot run two packages at once (launch terminates the distro): QUEUED after LW-M3. LW-M6 outline: 3.23 remaining reports after 3.17 R4/R5 merge, 3.27 M2 non-financial parts, 4.5 Linux-testable installer items |
| LW-M5 | 3.16 remaining sales slices (non-posting), 3.15 S6 register (blocked: a NEW S6 design revision with SQL hash is required), 3.22 inter-branch posting/mapping | owner accounting answers, D-214 (posting stays closed) | BLOCKED parts recorded; split out the non-posting parts when LW-M4 is written |
| Not for Local | 3.8D costing replay/revaluation (Critical, Cloud + Opus), 4.1 S4-S8, 4.3 slice 7 cutover (security/backup critical), 5.2 hardening, UI (Codex) | - | Cloud / Codex |

Cloud keeps this table current at every merge or delivery; the next package is written BEFORE the current one finishes.
