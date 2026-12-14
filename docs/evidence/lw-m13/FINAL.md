# LW-M13 FINAL

Branch `local/LW-M13`, base `origin/main` 245635ed. Non-posting, no migration, no new permission code, no existing file edited (new files only).

| Milestone | Delivered | Commit | Plain tests executed | PG classes (authored / executed) |
|---|---|---|---|---|
| M-A reconciliation report | route, DI helper, contract | 8001cbe7 | 3 + 2 pass | 1 class, 4 facts / 0 |
| M-B template download | list + csv/xlsx download, contract | 82e394c7 | 14 unit + 23 + 9 pass | 1 class, 4 / 0 |
| M-C clearing balance | read service + route, contract | f16b930a | 8 unit + 3 + 1 pass | 1 class, 6 / 0 |
| M-D purchase documents | GET, header, prices, strict reader, contract | 10526f29 | 31 + 1 pass | 2 classes, 6 / 0 |
| M-E purchase accounting | 10 routes (no delete), contract | e8a0447c | 18 + 1 pass | 2 classes, 5 / 0 |
| M-F sales documents | GET + header (inert), contract | 6b8ae2ab | 11 + 1 pass | 2 classes, 3 / 0 |
| M-G consolidation | request files, cross-route hardening | see git log | 2 pass | 1 class, 1 / 0 |

Executed regression: whole `tests/unit/Hasm.Infrastructure.Tests` after M-F: 5323 passed, 2 failed (NEEDS N-3: two existing "production is inert" pins that forbid any `Hasm.Api` file naming the purchase / sales services; they fail by design because M-D and M-F add those routes; Local may not edit them). The run after M-C was 5325/0 failed. `Hasm.Api.Tests` was not run.

NOT VERIFIED: every real-PostgreSQL class (29 facts in 10 classes): the local PG gate cannot discover classes under `Lw13/` (NEEDS N-1; `local-pg-test.sh --class Lw13RouteHardeningTests` -> "not a test class in the source"). They compile but never ran; expectations on exact service codes (account rule codes, `customer_required`, etc.) are unconfirmed. Also unverified: route behaviour inside the real `Program.cs` pipeline (tests mount via a startup filter).

Decisions (D-048): revision fence 428 / 400 `invalid_if_match` / 412 `revision_conflict` (repo convention, not 409 `stale_revision`); decimals as exact strings; strict hand-parsed JSON bodies; M-B uses `company.imports.upload`; a body failure from a caller without permission answers 403/404 first.

Owner/Cloud items: N-1 (gate recursion), N-3 (two pins), wiring (`WIRING-REQUEST.md`), matrix rows (`ENDPOINT-MATRIX-REQUEST.md`), PG registry (`PG-REGISTRY-REQUEST.md`), error codes, permission notes; owner item P11 (AR-35 clearing mapping) stays open and is assumed nothing by M-C.

Integrate: per milestone, independent. Fix N-1 first, run the 10 PG classes, wire, add matrix rows; for M-D and M-F update the two pins.
