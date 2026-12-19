# T-QA-006: SRS 21.8 to 21.10 tests and drill procedures (LW-M20 M-C)

Start: recorded in the launch continuation of 2026-12-15 as a named amendment of the BATCH-2-PLAN dependency (T-QA-006 AFTER T-BKP-001): tests and drill scripts only, no production code. This file is a procedure and a pin, not a result: **no drill below has been executed by Local** and nothing here validates real backup or restore of any production installation. That validation is Cloud's (T-BKP-001 is the validation edge). RELEASE1-ACCEPTANCE group G stays NOT MET until then.

Allow-list note: the allowed paths contain no directory for a new PostgreSQL test class for LW-M20 and `scripts/linux/*` is reserved to the gated Linux items (M-E..M-G). The drill steps are therefore written as procedures with exact CLI forms (checked against the CLI reference), and the machine pin is a unit test (`tests/unit/Hasm.Infrastructure.Tests/Lw20/RestoreDrillProcedurePinTests.cs`). The PostgreSQL proofs are the existing classes named below and are reused unchanged.

## Reused references
| SRS scenario | Existing automated evidence (not modified) |
|---|---|
| 21.8 single-company restore without touching other companies or the system database, attachments verified | `tests/integration/Hasm.Database.IntegrationTests/CompanyRestoreIsolationTests.cs` (2 PostgreSQL tests: isolation of a trial restore by per-database content hashes and attachment file bytes; fail-closed inconsistent set) |
| 21.9 cascading menus: hover opens, nothing runs before click or keyboard selection | `src/frontend/apps/web/src/App.test.tsx` test "navigates only by click: hovering a menu expands it without changing the page" (keyboard selection of an enabled item not shown: gap G-8 of the invariants matrix) |
| 21.10 opaque physical names: new database, schema upgrade, backup restore | `tests/integration/Hasm.Database.IntegrationTests/PhysicalNamingAcceptanceTests.cs` (3 PostgreSQL tests; the restore test is the trial path) |

## Results actually observed (2026-12-15, checkout of local/LW-BATCH1)
- `RestoreDrillProcedurePinTests` (unit): 8 passed, 0 failed.
- Reference classes through `scripts/test-pg/local-pg-test.sh` (LOCAL EVIDENCE, subset gate): `CompanyRestoreIsolationTests` 2/2 passed; `PhysicalNamingAcceptanceTests` 3/3 passed; 0 skipped, 0 failed. These are the trial path only (see above).
- The matrix of the invariants (`lw-m18/T-QA-003-INVARIANTS-MATRIX.md`) cites these classes; those two classes were run here, the other cited PostgreSQL classes were not.

## Drill D-1 (21.8): single-company trial restore isolation on a disposable installation
Preconditions: a DEV or TEST installation (never production) with at least two Ready companies, each with parties linked by the same global identity, and attachments (plain and sensitive) in both. An operator with operating-system access (interim mode, D-118). Nothing here prints or records any secret; recovery key paths are passed as file paths only.
1. Record the pre-state: for each company database and the system database, a content hash (the method of `CompanyRestoreIsolationTests`: every public table's rows, every sequence's last value, trigger, function and constraint definitions) and the SHA-256 of every live attachment file.
2. `backup-company <company-id> <absolute destination-dir>` for company A (exit 0; a verified set; exit 8 means key ids are missing: stop and record).
3. `trial-restore-company <set-dir> <company-id> <attachment-target-dir>` (add `--keep` only to inspect; add the recovery key and trust options for an encrypted set). Expect exit 0 and the pre-cutover checks passed.
4. Recompute every hash of step 1. PASS only if company B, the live copy of company A, the system database and every live attachment file are byte-identical to step 1, and the restored copy holds nothing of company B.
5. Negative drill: remove one attachment file from the copy of the set (never from the live folder), run step 3 again. Expect a fail-closed refusal naming the finding and the same unchanged hashes as step 4.
Record: date, operator, installation label, tool version, exit codes, the hash lists (hash values only), PASS or FAIL. Any difference is a FAIL to report to Cloud with the first differing object.

## Drill D-2 (21.9): menu behaviour manual check on the Web shell
1. Open any screen with a cascading menu. Move the pointer over a parent entry: the submenu opens and the URL (hash) does not change.
2. Move over a child entry: nothing happens except highlighting.
3. Using only the keyboard, open the submenu, move to a child and confirm with Enter: only now the route changes. Repeat with Space where the role supports it.
4. A disabled ("Coming soon") entry never navigates by click or Enter.
Record PASS or FAIL per step with the browser and version. The Desktop shell is outside this repository's scope.

## Drill D-3 (21.10): opaque physical names across new database, upgrade and restore
1. New database: provision a new company database. Expect only opaque mapped names (the naming acceptance class proves it automatically).
2. Upgrade: take a populated company database at the previous schema level and run the company migration (`migrate-companies`, see the CLI reference). Expect it equals a new database in schema and keeps its data.
3. Restore: repeat Drill D-1 steps 2 and 3 for the upgraded company and compare the restored copy's catalogue (names and integrity rules) with the source.
4. A DBA reading the catalogue still sees mapped names only; the product makes no claim that hiding names prevents analysis by a DBA (SRS 21.10 text).
Record as in D-1.

## What remains for Cloud (T-BKP-001 and release acceptance)
- Run D-1 to D-3 on real backup media and a production-like installation; record RPO and RTO.
- The live restore cutover (`restore-cutover-*`), an encrypted-set restore through D-1, and the real-tool TLS to the database during backup are not covered by any Local test.
