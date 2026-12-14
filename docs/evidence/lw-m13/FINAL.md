# LW-M13 FINAL

> RECONCILED by Cloud (review record aeeab58f, M-1) to the final state: final local head 6f11d606, code commit 826b7794; Infra 5327 passed, Api 443 passed, non-PG 204 passed, PG 29/29 LOCAL EVIDENCE only (uncommitted gate overlay; not a Cloud validation), foundation guards 24/24. Statements below marked SUPERSEDED describe an earlier state; git history is the truth for later edits.

Branch `local/LW-M13`, base `origin/main` 245635ed. Non-posting, no migration, no new permission code, no existing file edited (new files only). SUPERSEDED: commit 8e58ea7d (Cloud-reviewed, byte-identical to the owner-approved patch) edits two existing test files, `PurchaseFoundationUnitTests.cs` and `SalesFoundationUnitTests.cs`; commit 826b7794 moved `StrictJson` and merged the `AddHasm...` helpers into the endpoint classes.

| Milestone | Delivered | Commit | Plain tests executed | PG classes (authored / executed) |
|---|---|---|---|---|
| M-A reconciliation report | route, DI helper, contract | 8001cbe7 | 3 + 2 pass | 1 class, 4 facts / 0 |
| M-B template download | list + csv/xlsx download, contract | 82e394c7 | 14 unit + 23 + 9 pass | 1 class, 4 / 0 |
| M-C clearing balance | read service + route, contract | f16b930a | 8 unit + 3 + 1 pass | 1 class, 6 / 0 |
| M-D purchase documents | GET, header, prices, strict reader, contract | 10526f29 | 31 + 1 pass | 2 classes, 6 / 0 |
| M-E purchase accounting | 10 routes (no delete), contract | e8a0447c | 18 + 1 pass | 2 classes, 5 / 0 |
| M-F sales documents | GET + header (inert), contract | 6b8ae2ab | 11 + 1 pass | 2 classes, 3 / 0 |
| M-G consolidation | request files, cross-route hardening | see git log | 2 pass | 1 class, 1 / 0 |

SUPERSEDED (final: Infra 5327/0, Api 443/0, non-PG 204/0 with 3199 PG facts skipped by design, guards 24/24; see VALIDATION.md). Earlier state: whole `tests/unit/Hasm.Infrastructure.Tests` after M-F: 5323 passed, 2 failed (NEEDS N-3: two existing "production is inert" pins that forbid any `Hasm.Api` file naming the purchase / sales services; they fail by design because M-D and M-F add those routes; Local may not edit them). The run after M-C was 5325/0 failed. `Hasm.Api.Tests` was not run.

SUPERSEDED by VALIDATION.md (29 of 29 PG facts executed and passed locally through `local-pg-test.sh` with an uncommitted recursive-discovery overlay of `local-pg-gate.js`; LOCAL EVIDENCE only, Cloud has not executed them). Earlier statement: every real-PostgreSQL class (29 facts in 10 classes): the local PG gate cannot discover classes under `Lw13/` (NEEDS N-1; `local-pg-test.sh --class Lw13RouteHardeningTests` -> "not a test class in the source"). They compile but never ran; expectations on exact service codes (account rule codes, `customer_required`, etc.) are unconfirmed. Also unverified: route behaviour inside the real `Program.cs` pipeline (tests mount via a startup filter).

Decisions (D-048): revision fence 428 / 400 `invalid_if_match` / 412 `revision_conflict` (repo convention, not 409 `stale_revision`); decimals as exact strings; strict hand-parsed JSON bodies; M-B uses `company.imports.upload`; a body failure from a caller without permission answers 403/404 first.

Owner/Cloud items: N-1 (gate recursion), N-3 (two pins), wiring (`WIRING-REQUEST.md`), matrix rows (`ENDPOINT-MATRIX-REQUEST.md`), PG registry (`PG-REGISTRY-REQUEST.md`), error codes, permission notes; owner item P11 (AR-35 clearing mapping) stays open and is assumed nothing by M-C.

Integrate: per milestone, independent. The registry request is APPLIED by the Cloud `protected(registry):` commit of PR 815 (+29, total 3426); the gate now discovers recursively (`local-pg-gate.js` on main); the two pins were corrected by 8e58ea7d. Wiring: only M-A, M-B, M-C are wired; M-D/M-E/M-F stay unwired (activation decision, AR-35); matrix rows pending.
