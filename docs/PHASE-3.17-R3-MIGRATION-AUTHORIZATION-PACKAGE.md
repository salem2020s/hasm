# Phase 3.17 R3: Class B migration authorization package (company migration 0070 PROVISIONAL, allocation records, no posting)

Revision 2 (after the owner decisions Q-R3-1 to 8 of 2026-12-11 and the independent Opus review of `79f4d785`, record `docs/review-records/feature-3.17-r3-local-review.md` on `origin/docs/review-r3`: H-1, H-2, M-1 to M-3, L-1 to L-4 addressed below; the SQL and its hash changed, so the owner presentation uses ONLY the hash in this revision).

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.17-r3-local` (based on `feature/3.17-pfx` `359134b7`, `origin/feature/fx-rate-validation` merged in its own commit). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes this exact diff. The owner decisions Q-R3-1 to 8 do NOT authorize it. No PR is open. Nothing is activated: nothing writes the table in production, no allocatable document type is registered, no permission code exists, D-214 stays closed, no posting.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0070 PROVISIONAL** (0067 = receipt valuation on `feature/3.15-s5-local`, 0068 = sales draft, 0069 = due-date seal on `feature/3.17-pfx`; none on `main`; `origin/main` ends at 0066). **The loader refuses gaps, so this branch does NOT load a company migration set until 0067 to 0069 exist.** The PostgreSQL runs below applied body-identical scratch copies renamed 0067 (due-date seal) and 0068 (this file) (only file names differ; the generated names contain no number), then the files were restored as 0069 and 0070 (`HASM_MIGRATION_NUMBER` overrides the generator number for a scratch run only). The final number follows merge order (`docs/INTEGRATION-STATUS.md`); renumbering changes only the file name and the generator constant `MIGRATION`. |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0070_company_allocation_records.sql` (186 lines, 18874 bytes) |
| sha256 of the SQL file | `c8254d53bf53503593fd1cad82b50d72755266c3ec676b5def937c56954344ba` |
| Generator (single source, `--write` / `--check`, `--check` passes) | `tools/schema/company-0070-allocation-records.cjs`, sha256 `6f0fbf051aba41b8631c574e2841ca9f880570bdc219bf15af6b04c7e10dcb4e` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AllocationRecords.cs`, sha256 `2e4f20e98a6d50668ba33633f80ef3a0385356acb997d4dc0f6db016c42c9053` (registered in `CompanySchema.cs` as `AllocationRecordMap`) |
| The diff is | purely ADDITIVE: ONE new table with constraints, indexes, insert guard and append-only triggers; ONE new BEFORE INSERT trigger (new function) on the EXISTING cash voucher void table; ONE new BEFORE UPDATE trigger with a WHEN clause (new function) on the EXISTING commercial document table. No existing function is replaced (no `ApprovedFunctionReplacements` entry), no existing trigger, constraint, column or row changed, no `DISABLE TRIGGER`, no backfill, no seed, no grant in the SQL (the runtime grant `SELECT, INSERT` is in `CompanyRuntimePrivileges`, applied by `grant-company-runtime`) |

## 2. What it does (impact)
* Table of four row kinds: 1 REQUEST (user A, idempotency key and payload hash), 2 APPROVAL (a different user, repeating the request exactly; this row IS the allocation), 3 UN-ALLOCATION REQUEST (names an approval, an amount up to its remaining amount, mandatory reason, idempotency key), 4 UN-ALLOCATION APPROVAL (a different user, repeating the request; reduces the allocation: partial when below the remainder). Append-only (UPDATE, DELETE and TRUNCATE refused by trigger and by privilege). Every state is derived; the net allocated amount of a source or target is the sum of approvals minus approved un-allocations and never goes negative (PostgreSQL refuses an un-allocation above the remainder). Pending requests of either kind reserve nothing (Q-R3-4).
* The insert guard reads every fact from sealed sources and refuses what it can check: source = approved, not voided cash voucher (approval total of 0064, void row absent) or approved commercial document (sealed gross total); target = approved commercial document; same party (a voucher without a party is refused); same currency; the net allocated amount of source and target never above their totals; the approver differs from the requester (kinds 2 and 4); a document is never source and target at once while its net is above zero; the direction column of a voucher allocation matches the voucher kind. **FX rule (H-1, lead resolution, temporary and reversible):** different currencies refused; in the base currency allowed; in the same non-base currency both sides must be documents with EQUAL sealed rates, otherwise `fx_difference_not_supported` (a genuine exchange difference would arise: supported only after Phase 3.18); a foreign-currency voucher (no rate) is refused. An "unsupported scenario fails closed" rule, NOT a permanent equality requirement (IAS 21). Kinds 2 and 4 take locks in ONE order BEFORE any sum (voucher row, then documents in id order, `FOR NO KEY UPDATE`), READ COMMITTED only (decision D-559).
* The triggers on existing tables: void trigger (every insert into the void table: refuses non-READ-COMMITTED (H-2), takes the voucher row lock, refuses while the voucher's net allocated amount is above zero) and document trigger (only when an APPROVED document changes status, party, currency or sealed gross total: refuses non-READ-COMMITTED and refuses while its net is above zero). For every existing production row both take no action (no allocation exists; partial indexes on voucher, source document, target document, allocation).
* NOT known to PostgreSQL (service-only, stated, review M-2/L-1): whether a document type is a receivable or a payable (Q-PT-4), whether a document type may be a credit SOURCE (an invoice is refused as a source by the service allow-list; PostgreSQL would accept an invoice against an invoice if a direct writer asserts it), and currency minor units (PostgreSQL bounds the scale at 6 decimals). The service allow-list is empty in production (`NoAllocatableDocumentTypes`).
* Open, not enforced (review M-1, Q-R3-9): nothing checks that a voucher's lines hit the party's control account; the whole approval total is allocable; drift risk until B5; no rule invented.
* Locks and runtime privileges: the guards are NOT SECURITY DEFINER and run with the caller's privileges (SELECT on the voucher, approval, void, document and currency tables, row locks `FOR NO KEY UPDATE` on voucher and document rows, held through the runtime role's UPDATE privilege on them); probed as the real least-privileged runtime role, including a full request, approval, un-allocation request and approval.
* Deadlock reasoning: see D-559 in `docs/DECISIONS.md`. Allocation holds voucher row then documents (id order); the existing void path holds cash-account and journal locks and then takes the voucher row inside the new trigger; allocation never takes those locks: no cycle. Validated by tests, not proven beyond them.
* Forward-only: the loader refuses DROP; undoing it on a company database needs a new, separately authorized migration; before activation the only reversal is not applying it. Company isolation: each company is its own physical database; no row-level security claimed.
* NO POSTING: a record creates no journal entry and changes no voucher or document row (tested by comparing journal count and voucher and document revisions and statuses); the counting hook is not called (no posted event; a unit test pins the service source).

## 3. Evidence (executed vs NOT executed)
All PostgreSQL runs on the isolated 5433 cluster via `scripts/test-pg/run-isolated.sh` (scratch numbering of section 1).
| Check | Result |
|---|---|
| `node tools/schema/company-0070-allocation-records.cjs --check` and every other `tools/schema/company-*.cjs` and `system-*.cjs --check` (the older `company-0028`, `0029`, `0040` have one skip line each for the later files) | PASS (all) |
| PostgreSQL `AllocationRecordTests` (new class, **11 tests**) | **PASS 11/11**: full cycle (derived state, audit 3170 to 3173, idempotent retries, journal count and voucher/document rows unchanged, R1 reader net, AR-26 partial un-allocation 60 to 45 to 0, same-user refused, undated documents allocated manually and never suggested); refusals leaving no row and no audit event (over-allocation of source and target, party, voucher without party, direction both ways incl. a receipt against a payable-classified document, currency, unclassified type, unapproved/missing source and target, decimals); direct-SQL rules incl. un-allocation rows (reason, remainder, independence, negative net refused) and append-only; real runtime role; void and reopen/cancel guards; credit-document source branch (service role checks, source limit, role conflict, racing approvals on a source document); FX rule (equal foreign rates allowed; different rates refused in service and PostgreSQL; foreign voucher refused; currency mismatch first); void and document guards at REPEATABLE READ and SERIALIZABLE refused; concurrency (8 requests of 30 on 100: exactly 3; two vouchers on one document; 16 crossing-order approvals without deadlock; two pending requests: exactly the capacity; two racing un-allocation approvals: one); void-versus-approval race (4 rounds); reopen and CANCEL versus approval races (6 rounds); rollback and a second real company (cannot approve, un-allocate or see these records) |
| Mutation checks (SQL mutated in the scratch copy, tests run, SQL restored byte-identical) | M1 no same-user check for the un-allocation approval: 1 test FAILED; M2 no negative-balance guard: 3 FAILED; M3 locks removed: 2 FAILED (concurrency, reopen race); M4 no isolation guard in the void trigger: 1 FAILED. (Earlier revision: lock removal also failed both concurrency tests.) |
| Unit `AllocationSuggesterTests`, `FxSettlementGateTests`, `ExchangeRateValidatorTests`, `OpenItemAgeingTests` | PASS 58/58 (filtered run) |
| Existing PostgreSQL classes touching the changed tables (CashVoucherPostingTests, CashVoucherTests, CommercialApprovalTests, CommercialApiTests, ShortCloseTests, DueDateSealTests, CommercialHardeningTests, CommercialIsolationTests, DocumentLinkApiTests filters) run together with the new class | PASS 36/36 |
| **NOT RUN** | the existing migration-count and provisioning classes (pins in section 7; they cannot load with the 0067 to 0069 gap), the full PostgreSQL and unit suites, hosted CI (no PR), the delta review, endpoints, permission codes, frontend (none exist) |
| Fidelity limit | the cash VOUCHERS are FABRICATED rows (voucher and approval rows inserted as the owner with the 0040/0064 voucher, approval, void and history triggers and the foreign keys to cash account, fiscal year and journal entry disabled); the foreign-currency documents are real approved documents whose currency and sealed rate were set with the document user triggers switched off. The real approval and void paths are covered by their own classes (they pass with the new triggers present). Commercial documents are otherwise real. |

## 4. Owner decisions applied and open questions
Applied (2026-12-11; recorded in `docs/PHASE-3.17.md`, section "R3 allocation records"): Q-R3-1 undated category, manual allocation, never suggested; Q-R3-2 partial un-allocation as an append-only correction; Q-R3-3 maker-checker un-allocation with mandatory reason; Q-R3-4 pending requests reserve nothing; Q-R3-5 explicit classification allow-list (list per `docs/PHASE-3.17-R3-QUESTIONS-CLASSIFIED.md`: sales invoice receivable and supplier invoice payable registrable once the types exist, cash vouchers sources only, everything else refused); Q-R3-6/7 numbering provisional, lock order D-559; Q-R3-8 pins below. Still OPEN: Q-R3-9 (voucher control-account lines), Q-R3-10 (service-only roles), Q-R3-11 (minor units service-only), Q-R3-12 (stable codes for refused void/cancel), Q-R3-13 (unclassified types, Syrian set-off).

## 5. FxSettlementGate semantics implemented (for the pfx branch)
`FxSettlementGate.TryAllow(left, right, baseCurrency, out code)`: missing side, blank currency, blank base currency or different currencies: refused, `fx_settlement_not_supported`; same currency = base: allowed when each rate is null or exactly 1 (central validator), else `invalid_exchange_rate`; same NON-base currency: a side without a rate is refused `fx_difference_not_supported`, an unusable rate `invalid_exchange_rate`, unequal rates `fx_difference_not_supported`, equal valid rates allowed. No tolerance, nothing persisted.

## 6. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"AllocationRecordTests": 11` (executed: 11 discovered, 11 passed). The registry header total must be recomputed BY SCRIPT at merge time. **Not edited here** (workflow untouched; DP-02 bookkeeping after independent review). Also needed at merge time: a `--check` step for `company-0070` in the generator-verification part of `backend.yml` (workflow edit under the CI-change rule: owner instruction required) and a re-check of the number.

## 7. Pins to update at assembly (Q-R3-8; raise the numbers, never weaken)
Each pinned migration count of 66 becomes 66 + the migrations that land before this one + 1 (the generated final number), and the version list `[1 .. 66]`, `AppliedMigrations [67]` and the `Version is ...` filters move accordingly; run the changed classes again. Found by search at this head (file:line):
* `WarehouseTests.cs:62`
* `ChartTests.cs:65`
* `CompanyProvisioningTests.cs:83`
* `CompanyProvisioningTests.cs:216`
* `CompanyProvisioningTests.cs:269`
* `FiscalTests.cs:80`
* `CompanyConfigurationTests.cs:99`
* `CompanyRuntimeTests.cs:257`
* `CompanyRuntimeTests.cs:292`
* `CompanyRuntimeTests.cs:349`
* `CompanyRuntimeTests.cs:373`
* `CompanyRuntimeIsolationTests.cs:186`
* `CompanyRuntimeIsolationTests.cs:611`
* `BranchTests.cs:79`
* `BranchTests.cs:127`
* range filters and journal comparisons over the embedded company scripts that end at the current highest version (review L-6): `PurchaseFoundationTests.cs:499-500`, `ExecutionIntegrityTests.cs:649-650`, `TrackingReconciliationTests.cs:581-582,638`, `TrackingReassignmentTests.cs:637-638,709`, `TrackingLedgerRuntimeAndDrillTests.cs:146-147,201`, `ReversalBeforeOriginalTests.cs:150-191`, `ExpiryCorrectionDrillTests.cs:20-21,79`, `StockPeriodGuardTests.cs:464-519` (`everyVersion`), `PhysicalNamingAcceptanceTests.cs:325`, `PlanExecutionCatalogTests.cs:27`, `NonSuperuserMigrationAccountTests.cs:116`, `MigrationAdminRefusalTests.cs:121`, `WarehouseTests.cs:73-96`, `ChartTests.cs:78-98`: each is re-read at assembly (a range ending at 66 may need no change when it intentionally stops earlier; a "latest" comparison does)
* unit `CompanySchemaTests.cs:54` (the version list) and any other test asserting the highest company migration number; the PostgreSQL registry header in `.github/workflows/backend.yml` (protected, owner instruction); the generator `--check` step list.

## 8. The exact SQL (the whole new file, `0070_company_allocation_records.sql`)
```sql
-- Migration 0070: allocation records of vouchers and credit documents against open receivable or payable documents (Phase 3.17 slice R3, docs/PHASE-3.17.md section 5, Q-R2, owner decisions Q-R3-1 to 8 of 2026-12-11).
-- Forward-only and ADDITIVE: ONE new table with its insert guard and append-only triggers, plus ONE new trigger on the EXISTING cash voucher void table and ONE new trigger on the EXISTING commercial document table. No existing function, trigger,
-- constraint, column or row is replaced or modified; nothing is seeded or backfilled; runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT, INSERT).
-- NO POSTING, INERT: a record here creates NO journal entry, changes NO voucher or document, and moves NO cash. Nothing writes the table in production (no invoice, note or allocation service is registered or exposed, nobody holds a permission), so the table stays empty and the
-- two triggers on existing tables take no action for any existing row. Financial posting for cash and bank stays closed by D-214; allocation across currencies is refused until Phase 3.18.
-- WHAT IT IS: an append-only record of four kinds of row. Kind 1 REQUEST (a proposal by one user, with an idempotency key), kind 2 APPROVAL (a DIFFERENT user approves exactly that request; this row is the allocation), kind 3 UN-ALLOCATION REQUEST (names the approval, an amount up to
-- its remaining amount, a reason, an idempotency key), kind 4 UN-ALLOCATION APPROVAL (a user different from the requester approves exactly that request; it reduces the allocation by that amount, a partial un-allocation when the amount is below the remainder).
-- Nothing is ever updated or deleted: the allocated amount of an approval is its amount minus its approved un-allocations, and every state is DERIVED. Amounts are in the currency of both sides (same currency only, fail closed). A pending request reserves nothing (Q-R3-4).
-- PostgreSQL reads every fact from the sealed sources and refuses anything else it can check: an APPROVED, not voided cash voucher (approval row of migration 0064, total from the approval) or an APPROVED commercial document (sealed gross total) as the source; an APPROVED commercial document
-- as the target; the same party on both sides (a voucher without a party is refused); the same currency on both sides (a different currency is refused until Phase 3.18); in a non-base currency the sealed exchange rate of the source and of the target document must be EQUAL and a voucher (which carries no rate) is refused:
-- any other combination would produce an exchange difference, which is supported only after Phase 3.18 (fx_difference_not_supported; a temporary FAIL-CLOSED rule for an unsupported scenario, NOT a permanent equality requirement, IAS 21); base-currency documents are always allowed; the direction
-- column of a voucher allocation must match the voucher kind (receipt = 1, payment = 2; the direction of a DOCUMENT is asserted by the writing service); the NET allocated amount of the source never above its total and of the target never above its sealed gross total; an un-allocation never above the remaining amount of its allocation (the net never goes negative);
-- one document is never a source and a target at the same time while its net allocated amount is above zero.
-- WHAT IT DOES NOT KNOW: whether a commercial document is a receivable or a payable document (its type classification belongs to the 3.15/3.16 type registrations, not built): the direction is asserted by the writing service, which refuses every type that is not on its explicit allow-list.
-- Concurrency (decision D-559): the approval (kind 2) and the un-allocation approval (kind 4) take their locks in ONE fixed order (the voucher row, then the documents in id order, both FOR NO KEY UPDATE) BEFORE they read any sum, at READ COMMITTED only, so two writers of one voucher
-- or document serialize and the second sees the first. A voucher cannot be voided or reversed and a document cannot be cancelled, reopened, repriced or re-assigned while its net allocated amount is above zero (two new triggers; they take the same lock first); an un-allocation must come first.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0070-allocation-records.cjs (logical dictionary: CompanySchema.AllocationRecords.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_82af8567 (
    c_6442016e uuid NOT NULL,
    c_03d82457 smallint NOT NULL,
    c_06e456a8 smallint NOT NULL,
    c_847032d3 smallint NOT NULL,
    c_807d2e39 uuid NULL,
    c_5bd89989 uuid NULL,
    c_9cd7bc57 uuid NOT NULL,
    c_d0e3f598 uuid NOT NULL,
    c_f0c78f35 char(3) NOT NULL,
    c_c335d276 numeric(28,6) NOT NULL,
    c_928d6c73 uuid NULL,
    c_621978c4 uuid NULL,
    c_089e991d text NULL,
    c_33ec97d7 varchar(64) NULL,
    c_91523c59 char(64) NULL,
    c_8ef82c10 uuid NOT NULL,
    c_cea17a31 timestamptz NOT NULL,
    CONSTRAINT k_ef74615f PRIMARY KEY (c_6442016e),
    CONSTRAINT k_97e71a9a FOREIGN KEY (c_807d2e39) REFERENCES t_05fb4037 (c_9d4a288c),
    CONSTRAINT k_8398c16b FOREIGN KEY (c_5bd89989) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_95f07918 FOREIGN KEY (c_9cd7bc57) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_1c53c9e2 FOREIGN KEY (c_d0e3f598) REFERENCES t_8edce6b0 (c_3f494703),
    CONSTRAINT k_7c913e96 FOREIGN KEY (c_928d6c73) REFERENCES t_82af8567 (c_6442016e),
    CONSTRAINT k_cfd4f506 FOREIGN KEY (c_621978c4) REFERENCES t_82af8567 (c_6442016e),
    CONSTRAINT k_faf0e982 CHECK (
        c_03d82457 IN (1, 2, 3, 4) AND c_06e456a8 IN (1, 2) AND c_847032d3 IN (1, 2) AND c_c335d276 > 0 AND c_f0c78f35 ~ '^[A-Z]{3}$'
        AND ((c_847032d3 = 1 AND c_807d2e39 IS NOT NULL AND c_5bd89989 IS NULL)
          OR (c_847032d3 = 2 AND c_807d2e39 IS NULL AND c_5bd89989 IS NOT NULL AND c_5bd89989 <> c_9cd7bc57))
        AND ((c_03d82457 = 1 AND c_928d6c73 IS NULL AND c_621978c4 IS NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NOT NULL AND char_length(c_33ec97d7) BETWEEN 8 AND 64 AND c_91523c59 ~ '^[0-9a-f]{64}$')
          OR (c_03d82457 = 2 AND c_928d6c73 IS NOT NULL AND c_621978c4 IS NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL)
          OR (c_03d82457 = 3 AND c_928d6c73 IS NULL AND c_621978c4 IS NOT NULL AND c_33ec97d7 IS NOT NULL AND char_length(c_33ec97d7) BETWEEN 8 AND 64 AND c_91523c59 ~ '^[0-9a-f]{64}$'
              AND c_089e991d = btrim(c_089e991d) AND char_length(c_089e991d) BETWEEN 1 AND 500)
          OR (c_03d82457 = 4 AND c_928d6c73 IS NOT NULL AND c_621978c4 IS NOT NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL
              AND c_089e991d = btrim(c_089e991d) AND char_length(c_089e991d) BETWEEN 1 AND 500))
    )
);
-- ONE answer per request (an approval answers a request, an un-allocation approval answers an un-allocation request)
CREATE UNIQUE INDEX k_9a084c61 ON t_82af8567 (c_928d6c73) WHERE c_928d6c73 IS NOT NULL;
-- a retry of a request (kind 1 or 3) by the same user with the same key finds the original (the service compares the payload hash)
CREATE UNIQUE INDEX k_d4e23e11 ON t_82af8567 (c_8ef82c10, c_33ec97d7) WHERE c_03d82457 IN (1, 3);
CREATE INDEX k_b8f7fb5c ON t_82af8567 (c_807d2e39) WHERE c_807d2e39 IS NOT NULL AND c_03d82457 IN (2, 4);
CREATE INDEX k_09edfa04 ON t_82af8567 (c_5bd89989) WHERE c_5bd89989 IS NOT NULL AND c_03d82457 IN (2, 4);
CREATE INDEX k_e338239b ON t_82af8567 (c_9cd7bc57) WHERE c_03d82457 IN (2, 4);
CREATE INDEX k_c23ec93c ON t_82af8567 (c_621978c4) WHERE c_621978c4 IS NOT NULL;
CREATE INDEX k_c1f67f9d ON t_82af8567 (c_d0e3f598, c_cea17a31);

-- INSERT guard. LOCK ORDER (one order for every writer, taken BEFORE any sum is read, and only by kinds 2 and 4): the voucher row, then the source and target documents in id order, all FOR NO KEY UPDATE.
-- A request (kinds 1 and 3) takes no lock and reserves nothing: it only has to be valid when written (an advisory early refusal); the approval repeats every check under the locks, so a stale request is refused, never accepted.
CREATE FUNCTION f_54e7bd11() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ref record; alloc record;
    s_total numeric; s_party uuid; s_ccy text; s_kind smallint; s_status smallint; s_used numeric;
    t_total numeric; t_party uuid; t_ccy text; t_status smallint; t_used numeric;
    remaining numeric; s_rate numeric; t_rate numeric; base_ccy text;
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: an allocation is written at READ COMMITTED (the lock and sum reads below depend on it)';
    END IF;
    NEW.c_cea17a31 := clock_timestamp();
    IF NEW.c_03d82457 IN (2, 4) THEN
        SELECT * INTO ref FROM t_82af8567 a WHERE a.c_6442016e = NEW.c_928d6c73;
        IF NOT FOUND OR ref.c_03d82457 <> NEW.c_03d82457 - 1 THEN RAISE EXCEPTION 'allocation_reference_invalid: a row answers exactly the request of the kind before it'; END IF;
        IF (ref.c_06e456a8, ref.c_847032d3, ref.c_807d2e39, ref.c_5bd89989, ref.c_9cd7bc57, ref.c_d0e3f598, ref.c_f0c78f35, ref.c_c335d276, ref.c_621978c4, ref.c_089e991d)
           IS DISTINCT FROM (NEW.c_06e456a8, NEW.c_847032d3, NEW.c_807d2e39, NEW.c_5bd89989, NEW.c_9cd7bc57, NEW.c_d0e3f598, NEW.c_f0c78f35, NEW.c_c335d276, NEW.c_621978c4, NEW.c_089e991d) THEN
            RAISE EXCEPTION 'allocation_reference_mismatch: an approval repeats the request exactly';
        END IF;
        IF NEW.c_8ef82c10 = ref.c_8ef82c10 THEN RAISE EXCEPTION 'allocation_approver_not_independent: the approver of a request is not the user who made it'; END IF;
    END IF;
    IF NEW.c_03d82457 IN (3, 4) THEN
        SELECT * INTO alloc FROM t_82af8567 a WHERE a.c_6442016e = NEW.c_621978c4;
        IF NOT FOUND OR alloc.c_03d82457 <> 2 THEN RAISE EXCEPTION 'allocation_reference_invalid: an un-allocation names an approved allocation'; END IF;
        IF (alloc.c_06e456a8, alloc.c_847032d3, alloc.c_807d2e39, alloc.c_5bd89989, alloc.c_9cd7bc57, alloc.c_d0e3f598, alloc.c_f0c78f35)
           IS DISTINCT FROM (NEW.c_06e456a8, NEW.c_847032d3, NEW.c_807d2e39, NEW.c_5bd89989, NEW.c_9cd7bc57, NEW.c_d0e3f598, NEW.c_f0c78f35) THEN
            RAISE EXCEPTION 'allocation_reference_mismatch: an un-allocation repeats the allocation it reduces';
        END IF;
    END IF;
    IF NEW.c_03d82457 IN (2, 4) THEN
        IF NEW.c_847032d3 = 1 THEN PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_807d2e39 FOR NO KEY UPDATE; END IF;
        PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_5bd89989, NEW.c_9cd7bc57) ORDER BY d.c_cceb8d4c FOR NO KEY UPDATE;
    END IF;
    IF NEW.c_03d82457 IN (3, 4) THEN
        -- the remaining amount of the allocation: its amount minus its approved un-allocations (read under the locks for kind 4); the net never goes negative
        SELECT alloc.c_c335d276 - coalesce(sum(u.c_c335d276), 0) INTO remaining FROM t_82af8567 u WHERE u.c_621978c4 = NEW.c_621978c4 AND u.c_03d82457 = 4;
        IF NEW.c_c335d276 > remaining THEN RAISE EXCEPTION 'allocation_unallocation_exceeds_remaining: more than the remaining amount of the allocation'; END IF;
        RETURN NEW;
    END IF;
    -- source
    IF NEW.c_847032d3 = 1 THEN
        SELECT v.c_9654ba02, v.c_29bf6274, v.c_341dcfaf, a.c_5e88ab59 INTO s_kind, s_party, s_ccy, s_total
          FROM t_05fb4037 v JOIN t_e989281f a ON a.c_ffa8fc07 = v.c_9d4a288c WHERE v.c_9d4a288c = NEW.c_807d2e39;
        IF NOT FOUND THEN RAISE EXCEPTION 'allocation_source_not_approved: the voucher is not approved'; END IF;
        IF EXISTS (SELECT 1 FROM t_c48bc2df x WHERE x.c_11aa2cdb = NEW.c_807d2e39) THEN RAISE EXCEPTION 'allocation_source_voided: the voucher is voided or reversed'; END IF;
        IF s_party IS NULL THEN RAISE EXCEPTION 'allocation_voucher_party_missing: a voucher without a party reference cannot be allocated'; END IF;
        IF NOT ((s_kind = 1 AND NEW.c_06e456a8 = 1) OR (s_kind = 2 AND NEW.c_06e456a8 = 2)) THEN RAISE EXCEPTION 'allocation_direction_mismatch: a receipt allocates against a receivable and a payment against a payable'; END IF;
        SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO s_used FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_807d2e39 AND a.c_03d82457 IN (2, 4);
    ELSE
        SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d, d.c_e05c15dc INTO s_status, s_party, s_ccy, s_total, s_rate
          FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_5bd89989;
        IF NOT FOUND OR s_status <> 3 OR s_total IS NULL THEN RAISE EXCEPTION 'allocation_source_not_approved: the source document is not approved'; END IF;
        IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_5bd89989 AND a.c_03d82457 IN (2, 4)) > 0 THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
        SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO s_used FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_5bd89989 AND a.c_03d82457 IN (2, 4);
    END IF;
    IF s_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF s_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the source is in another currency (not supported until Phase 3.18)'; END IF;
    IF NEW.c_c335d276 > s_total - s_used THEN RAISE EXCEPTION 'allocation_exceeds_open_amount: more than the open amount of the source'; END IF;
    -- target
    SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d, d.c_e05c15dc INTO t_status, t_party, t_ccy, t_total, t_rate
      FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_9cd7bc57;
    IF NOT FOUND OR t_status <> 3 OR t_total IS NULL THEN RAISE EXCEPTION 'allocation_target_not_approved: the target document is not approved'; END IF;
    IF t_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF t_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the target is in another currency (not supported until Phase 3.18)'; END IF;
    -- exchange differences are supported only after Phase 3.18: in a non-base currency both sides must be documents with the SAME sealed rate (a voucher carries no rate: refused); the base currency is always allowed
    SELECT cc.c_6da45b20 INTO base_ccy FROM t_f5bc326a cc WHERE cc.c_5cdc1bc7;
    IF base_ccy IS NULL OR NEW.c_f0c78f35::text <> base_ccy::text THEN
        IF base_ccy IS NULL OR NEW.c_847032d3 = 1 OR s_rate IS NULL OR t_rate IS NULL OR s_rate <> t_rate THEN
            RAISE EXCEPTION 'fx_difference_not_supported: a genuine exchange difference would arise; supported only after Phase 3.18';
        END IF;
    END IF;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_9cd7bc57 AND a.c_03d82457 IN (2, 4)) > 0 THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
    SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO t_used FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_9cd7bc57 AND a.c_03d82457 IN (2, 4);
    IF NEW.c_c335d276 > t_total - t_used THEN RAISE EXCEPTION 'allocation_exceeds_open_amount: more than the open amount of the target'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a55951e2 BEFORE INSERT ON t_82af8567 FOR EACH ROW EXECUTE FUNCTION f_54e7bd11();

CREATE FUNCTION f_5722cb79() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'allocation records are append-only';
END;
$$;
CREATE TRIGGER r_e2064554 BEFORE UPDATE OR DELETE ON t_82af8567 FOR EACH ROW EXECUTE FUNCTION f_5722cb79();
CREATE TRIGGER r_a2dfa712 BEFORE TRUNCATE ON t_82af8567 FOR EACH STATEMENT EXECUTE FUNCTION f_5722cb79();

-- a voucher with a net allocated amount above zero is never voided or reversed (the void row of migration 0064 is written by the privileged reverse action). The voucher row is locked first, exactly like the allocation, so the two serialize:
-- whichever comes second sees the other's committed state.
CREATE FUNCTION f_4a4942ce() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: a voucher is voided or reversed at READ COMMITTED (the lock and the allocation read below depend on it)';
    END IF;
    PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_11aa2cdb FOR NO KEY UPDATE;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_11aa2cdb AND a.c_03d82457 IN (2, 4)) > 0 THEN
        RAISE EXCEPTION 'allocation_voucher_has_active_allocations: un-allocate before voiding or reversing the voucher';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_3c05eb57 BEFORE INSERT ON t_c48bc2df FOR EACH ROW EXECUTE FUNCTION f_4a4942ce();

-- an approved document with a net allocated amount above zero (as source or target) never leaves the approved state and never changes party, currency or sealed gross total (cancel, reopen or re-approval are refused). The trigger runs only when one of
-- these columns changes. A concurrent allocation holds the row lock first (FOR NO KEY UPDATE), so this statement waits for it and then sees the committed allocation.
CREATE FUNCTION f_80c55fdc() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: an approved document changes status, party, currency or total at READ COMMITTED (the allocation read below depends on it)';
    END IF;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE (a.c_5bd89989 = OLD.c_cceb8d4c OR a.c_9cd7bc57 = OLD.c_cceb8d4c) AND a.c_03d82457 IN (2, 4)) > 0 THEN
        RAISE EXCEPTION 'allocation_document_has_active_allocations: un-allocate before cancelling, reopening or changing the document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_64a594ba BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW
    WHEN (OLD.c_8cb62046 = 3 AND (NEW.c_8cb62046 IS DISTINCT FROM OLD.c_8cb62046 OR NEW.c_b2463fae IS DISTINCT FROM OLD.c_b2463fae
        OR NEW.c_496bb3d6 IS DISTINCT FROM OLD.c_496bb3d6 OR NEW.c_f510980d IS DISTINCT FROM OLD.c_f510980d))
    EXECUTE FUNCTION f_80c55fdc();
```
