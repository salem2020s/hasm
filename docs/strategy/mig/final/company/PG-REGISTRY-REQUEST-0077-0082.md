# PostgreSQL expected-count registry request for the company chain 0077-0082 (DP-02 bookkeeping; NOT applied)

> RENUMBERED (D-668, 2026-12-15): numbers and class names in this request follow the dense numbering 0077 report designer (was 0078), 0078 stock reservations (was 0079), 0079 recurring template (was 0080), 0080 reversal dimension guard (was 0081), 0081 FX rate sources (was 0082), 0082 indexed audit evidence (was 0086). Counts are unchanged (class names only). The placeholders 0077/0083/0084/0085 named in older text are no longer needed. Patch hashes quoted here are the CURRENT ones from the r6 package after the header cleanup (L-3) and the renumbering; r4 hashes are void.

`.github/workflows/backend.yml` is protected and is NOT edited here. Date 2026-12-15. Counts below come from source discovery (`grep -c '\[PostgresFact\|\[PostgresRoleFact'` per class on the patched throwaway tree: S6 + chain + pins); nothing was executed (PG NOT RUN).

## 1. New PostgreSQL classes (patch `patches/pg-tests-0077-0082.patch`, sha256 a4c61b63dc6b91260d1ae46fa0ea7a10a416f9221c669200dc9f0c8fc579e8cc)

The patch (tests only, applies after S6, the six chain patches and the pins patch; `git apply --check` verified) adds 7 files under `tests/integration/Hasm.Database.IntegrationTests`: the shared base `ChainPgTestBase` (no facts) and six files with 11 classes. Counts are by source discovery of `[PostgresFact]` and `[PostgresRoleFact]` (no theories) and equal the `dotnet test --list-tests` output of the built integration project (34 tests listed). NOTHING WAS EXECUTED (PG NOT RUN): the counts are source counts, the lead verifies them with `scripts/test-pg/cloud-validate.sh` and corrects a line if discovery or execution differs.

| Class | Facts | Kind | Covers |
|---|---|---|---|
| Chain0077ReportDesignerTests | 3 | PostgresFact | deferred header/version consistency at commit, contiguous immutable versions, hash and JSON-object checks, disabled design, frozen header columns, names only with a new version, never deleted; mutants: row trigger, update trigger |
| Chain0077ReportDesignerRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: new version under the FOR NO KEY UPDATE lock, header column UPDATE list, 42501 for owner/base/version/delete |
| Chain0078ReservationTests | 8 | PostgresFact | R79_01 insert rules and item/warehouse checks, 02 idempotency per creator, 03 update/status machine/expiry/delete, 04 request insert-only and forged stamp/time, 05 selected set only in the request transaction then frozen, 06 approval (maker-checker, different transaction, database time, non-empty, stale, once), 07 resolution release, 08 structure; mutants in 01 to 07 |
| Chain0078ReservationRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: full flow, 42501 on non-release columns, delete, request/approval/selected-set update |
| Chain0079RecurringTemplateTests | 3 | PostgresFact | template frozen columns and mutable columns, skip insert-only and run exclusion, claim and retry refused while paused or skipped; mutants: row, skip, claim and retry triggers |
| Chain0079RecurringTemplateRuntimeRoleTests | 1 | PostgresRoleFact | runtime role claims (FOR SHARE) and skips (FOR NO KEY UPDATE) under the column UPDATE grant, 42501 on frozen columns and the skip table |
| ReversalDimensionGuardTests | 8 | PostgresFact | PA-3 (0080): the six drafted cases (run 6 of 6 on the isolated 5433 cluster as a temporary class, per its draft header) plus the structure and mutant fact (trigger switched off, the redirected header branch then submits) and the transfer case |
| Chain0081FxRateSourceTests | 7 | PostgresFact | sources, kinds (seeded, insert-only, widening by a row, FK), kind-dependent proposal rules, decision (maker-checker, time, link rule, evidence immutability M-3, no re-decide, one confirmed rate), supersede order at commit, spot link to the posting rate, classification written once; mutants per guard |
| Chain0081FxRateSourceRuntimeRoleTests | 1 | PostgresRoleFact | runtime role: decision columns only, kind table SELECT only, classification SELECT/INSERT |
| Chain0082AuditEvidenceIndexTests | 1 | PostgresFact | partial index for event type 1600 exists and serves the subject lookup (plan with sequential scan off) |
| **Total** | **34** | | 10 concrete classes (the base class has none) |

## 2. Exact proposed registry lines for `.github/workflows/backend.yml` (NOT applied; DP-02 raise-only, to be added after the S6 line)

```
                # Company chain 0077 to 0082 (exact SQL to be authorized by the owner; DP-02 raise-only): counts by source discovery of [PostgresFact]/[PostgresRoleFact], no theories (34 in 11 classes); NOT YET EXECUTED, the lead verifies them with cloud-validate.sh and corrects a line if discovery differs
                "Chain0077ReportDesignerTests": 3, "Chain0077ReportDesignerRuntimeRoleTests": 1, "Chain0078ReservationTests": 8, "Chain0078ReservationRuntimeRoleTests": 1,
                "Chain0079RecurringTemplateTests": 3, "Chain0079RecurringTemplateRuntimeRoleTests": 1, "ReversalDimensionGuardTests": 8,
                "Chain0081FxRateSourceTests": 7, "Chain0081FxRateSourceRuntimeRoleTests": 1, "Chain0082AuditEvidenceIndexTests": 1,
```

Header total: the registry header `(N tests, checked per class ...)` rises by 34. With the S6 patch applied first the header reads 3747 (S6 patch), so the final header after this request is **3781**; recompute from the actual base if the order differs. The existing rows named in section 3 stay unchanged (the pins patch adds no facts).

## 3. Registry rows that stay as they are

BranchTests, ChartTests, CompanyConfigurationTests, CompanyProvisioningTests, CompanyRuntimeIsolationTests, CompanyRuntimeTests, ExecutionIntegrityTests, FiscalTests, PurchaseFoundationTests, WarehouseTests (the pins patch edits assertions only), ReportDesignerRunTests 6 and ReportDesignerIsolationTests 5 (in-memory store, already registered). The unit file `CompanyChain0077To0081ColumnUpdatePinTests` (5 facts) is in the unit project, which the registry does not cover (unit total 6325).

## 3a. Honest limits of these classes

NOT RUN anywhere: expected SQLSTATEs and messages are derived from the generator drafts and were checked by reading, so a first PostgreSQL run may need small corrections (the lead corrects counts and the author fixes assertions). Known assumptions: the spot-link fact (F82_06) builds its posting rate through the real `ExchangeRateService` after inserting the company currencies and settings as `CommercialTestBase` does; the item type 2 of R79_01 is accepted by `CreateItemAsync`; the runtime-role facts need the role-capable cluster; R79_03 waits 3 seconds for the expiry case; the `TRUNCATE ... CASCADE` refusals assert the message of the NAMED table (see section 5, L-2). A mutant switches a trigger or constraint off on the disposable test database (owner DDL in the test), then expects the refused statement to succeed, which proves the fact exercises that guard.

## 4. Pin-count arithmetic the lead needs for the owner request

Pins patch sha256 `70d59c6c000d18413861b8424301c14c309dbccb1a35b444d490a220ff0a3872`. Final top version 82 (the six ready migrations 0077..0082 are contiguous after the S6 register 0076; no placeholder is needed, D-668): every journal count 75/76 becomes 82, the scratch `Extra` migration is `0083_extra` so it stays above the top, `[77]` becomes `[83]`, 77L becomes 83L and 76L 'bad' counts 82L.

## 5. Review Lows closed (company-pgtests-review-2026-12-15.md)

- L-1: A86_01 now asserts that an EXPLAIN for event type 1601 (sequential scan off) does NOT name the index; the tautology and the unproven append-only sentence are gone.
- L-2: every TRUNCATE ... CASCADE refusal asserts the message of the NAMED table (TRUNCATE fires the named table's trigger first, cascaded tables after), so removing one table's guard flips its fact.
- L-3: kept as documented: a mutant switches off a whole row trigger, which proves that the guard function is the enforcer of the refused statement, not which of its rules; each mutated statement was traced to pass every CHECK and foreign key of its table.
- L-4: R79_01 adds the three tracked item kinds (lot, serial, expiry), a future creation time, an inactive item and an inactive warehouse (owner UPDATE of the active flag).
- L-5: the four role facts call FindViolationsAsync and HasRequiredAccessAsync (helper AssertGrants).
- Local V2 intake M-1: a separate patch `patches/pg-tests-local-v2-m1.patch` (sha256 b6a5d8b5c3b734fbcda7472b8eae6b5eb82cdeb2be44184af7c065e80965235f, applies to Lw21/AllocationOpenGateTests.cs of the integration head) adds ONE fact to AllocationOpenGateTests (count 1 to 2): a source voucher at a branch the holder cannot see is answered like an unknown source id (same status, field error sourceId / allocation_source_not_found) and nothing is recorded. It uses only the documented M-1 behaviour; exact status code is compared to the unknown-id answer, not hard-coded.

New counts: the 0077-0082 request is now 34 + 0 new facts in its 10 concrete classes (R79_01 grew inside its fact; the count stays 8) = 34; with the Local V2 fact the registry rises by 35 in total: the proposed AllocationOpenGateTests row is 2 (local-v2-pg-registry-request.md says 1, +1), and the header total after S6 (3747) + 34 + the 13 of the Local V2 request + 1 = **3795** (recompute from the actual base).

## 6. Delta review (company-pgtests-delta-review-2026-12-15.md) fixes

- M-1: the inactive-warehouse fixture of R79_01 also advances `Warehouse.ActivationEpoch` by one (guard f_bf193561 of 0005). M-2: `NewGoodsItem` creates a 0-decimal base unit when the item is serial (`serial_item_needs_whole_unit`). L-3: the request-table TRUNCATE asserts "resolution request is written once", independent of the cascade order. L-1: section 3a corrected.
- L-2 (accepted, not added): a retry WHEN-clause fact with a non-paused template is covered by the happy retry in T80_03 and the retry-trigger mutant; mutants for the two deferred 0077 consistency triggers are not added because their facts already fail without them (a header or version written alone would then commit instead of raising P0001 at commit), so the existing refused-at-commit assertions are the mutation check.
- Patch sha256 now a4c61b63dc6b91260d1ae46fa0ea7a10a416f9221c669200dc9f0c8fc579e8cc (34 facts, 10 concrete classes, counts unchanged).
