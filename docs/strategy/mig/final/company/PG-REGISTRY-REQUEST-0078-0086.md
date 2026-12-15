# PostgreSQL expected-count registry request for the company chain 0078-0086 (DP-02 bookkeeping; NOT applied)

`.github/workflows/backend.yml` is protected and is NOT edited here. Date 2026-12-15. Counts below come from source discovery (`grep -c '\[PostgresFact\|\[PostgresRoleFact'` per class on the patched throwaway tree: S6 + chain + pins); nothing was executed (PG NOT RUN).

## 1. New PostgreSQL classes (patch `patches/pg-tests-0078-0086.patch`, sha256 4d4d4b64093ac18b5e101f729bdaa7d53cfc3651dedb1c5f00e94e1869f7a026)

The patch (tests only, applies after S6, the six chain patches and the pins patch; `git apply --check` verified) adds 7 files under `tests/integration/Hasm.Database.IntegrationTests`: the shared base `ChainPgTestBase` (no facts) and six files with 11 classes. Counts are by source discovery of `[PostgresFact]` and `[PostgresRoleFact]` (no theories) and equal the `dotnet test --list-tests` output of the built integration project (34 tests listed). NOTHING WAS EXECUTED (PG NOT RUN): the counts are source counts, the lead verifies them with `scripts/test-pg/cloud-validate.sh` and corrects a line if discovery or execution differs.

| Class | Facts | Kind | Covers |
|---|---|---|---|
| Chain0078ReportDesignerTests | 3 | PostgresFact | deferred header/version consistency at commit, contiguous immutable versions, hash and JSON-object checks, disabled design, frozen header columns, names only with a new version, never deleted; mutants: row trigger, update trigger |
| Chain0078ReportDesignerRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: new version under the FOR NO KEY UPDATE lock, header column UPDATE list, 42501 for owner/base/version/delete |
| Chain0079ReservationTests | 8 | PostgresFact | R79_01 insert rules and item/warehouse checks, 02 idempotency per creator, 03 update/status machine/expiry/delete, 04 request insert-only and forged stamp/time, 05 selected set only in the request transaction then frozen, 06 approval (maker-checker, different transaction, database time, non-empty, stale, once), 07 resolution release, 08 structure; mutants in 01 to 07 |
| Chain0079ReservationRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: full flow, 42501 on non-release columns, delete, request/approval/selected-set update |
| Chain0080RecurringTemplateTests | 3 | PostgresFact | template frozen columns and mutable columns, skip insert-only and run exclusion, claim and retry refused while paused or skipped; mutants: row, skip, claim and retry triggers |
| Chain0080RecurringTemplateRuntimeRoleTests | 1 | PostgresRoleFact | runtime role claims (FOR SHARE) and skips (FOR NO KEY UPDATE) under the column UPDATE grant, 42501 on frozen columns and the skip table |
| ReversalDimensionGuardTests | 8 | PostgresFact | PA-3 (0081): the six drafted cases (run 6 of 6 on the isolated 5433 cluster as a temporary class, per its draft header) plus the structure and mutant fact (trigger switched off, the redirected header branch then submits) and the transfer case |
| Chain0082FxRateSourceTests | 7 | PostgresFact | sources, kinds (seeded, insert-only, widening by a row, FK), kind-dependent proposal rules, decision (maker-checker, time, link rule, evidence immutability M-3, no re-decide, one confirmed rate), supersede order at commit, spot link to the posting rate, classification written once; mutants per guard |
| Chain0082FxRateSourceRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: decision columns only, kind table SELECT only, classification SELECT/INSERT |
| Chain0086AuditEvidenceIndexTests | 1 | PostgresFact | partial index for event type 1600 exists and serves the subject lookup (plan with sequential scan off) |
| **Total** | **34** | | 11 classes (the base class has none) |

## 2. Exact proposed registry lines for `.github/workflows/backend.yml` (NOT applied; DP-02 raise-only, to be added after the S6 line)

```
                # Company chain 0078 to 0086 (exact SQL to be authorized by the owner; DP-02 raise-only): counts by source discovery of [PostgresFact]/[PostgresRoleFact], no theories (34 in 11 classes); NOT YET EXECUTED, the lead verifies them with cloud-validate.sh and corrects a line if discovery differs
                "Chain0078ReportDesignerTests": 3, "Chain0078ReportDesignerRuntimeRoleTests": 1, "Chain0079ReservationTests": 8, "Chain0079ReservationRuntimeRoleTests": 1,
                "Chain0080RecurringTemplateTests": 3, "Chain0080RecurringTemplateRuntimeRoleTests": 1, "ReversalDimensionGuardTests": 8,
                "Chain0082FxRateSourceTests": 7, "Chain0082FxRateSourceRuntimeRoleTests": 1, "Chain0086AuditEvidenceIndexTests": 1,
```

Header total: the registry header `(N tests, checked per class ...)` rises by 34. With the S6 patch applied first the header reads 3747 (S6 patch), so the final header after this request is **3781**; recompute from the actual base if the order differs. The existing rows named in section 3 stay unchanged (the pins patch adds no facts).

## 3. Registry rows that stay as they are

BranchTests, ChartTests, CompanyConfigurationTests, CompanyProvisioningTests, CompanyRuntimeIsolationTests, CompanyRuntimeTests, ExecutionIntegrityTests, FiscalTests, PurchaseFoundationTests, WarehouseTests (the pins patch edits assertions only), ReportDesignerRunTests 6 and ReportDesignerIsolationTests 5 (in-memory store, already registered). The unit file `CompanyChain0078To0082ColumnUpdatePinTests` (5 facts) is in the unit project, which the registry does not cover (unit total 6325).

## 3a. Honest limits of these classes

NOT RUN anywhere: expected SQLSTATEs and messages are derived from the generator drafts and were checked by reading, so a first PostgreSQL run may need small corrections (the lead corrects counts and the author fixes assertions). Known assumptions: the spot-link fact (F82_06) builds its posting rate through the real `ExchangeRateService` after inserting the company currencies and settings as `CommercialTestBase` does; the item type 2 of R79_01 is accepted by `CreateItemAsync`; the runtime-role facts need the role-capable cluster; R79_03 waits 3 seconds for the expiry case; the `TRUNCATE ... CASCADE` refusals assert the SQLSTATE only (which table's trigger fires first is not defined). A mutant switches a trigger or constraint off on the disposable test database (owner DDL in the test), then expects the refused statement to succeed, which proves the fact exercises that guard.

## 4. Pin-count arithmetic the lead needs for the owner request

Pins patch sha256 `f6b089430235b1535b767b2da2aa4ba906080b462a90eae6541d91bb7b0567b6`. Final top version 86 (0077 and 0083-0085 real): every journal count 75/76 becomes 86, the scratch `Extra` migration is `0087_extra` so it stays above the top, `[77]` becomes `[87]`, 77L becomes 87L and 76L 'bad' counts 86L.
