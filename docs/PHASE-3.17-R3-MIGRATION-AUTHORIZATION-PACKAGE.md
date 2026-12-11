# Phase 3.17 R3: Class B migration authorization package (company migration 0070 PROVISIONAL, allocation records, no posting)

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.17-r3-local` (based on `feature/3.17-pfx` `359134b7`, `origin/feature/fx-rate-validation` merged in its own commit). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes this exact diff. No PR is open. Nothing is activated: nothing writes the table in production, no allocatable document type is registered, no permission code exists, D-214 stays closed, no posting.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0070 PROVISIONAL** (0067 = receipt valuation on `feature/3.15-s5-local`, 0068 = sales draft, 0069 = due-date seal on `feature/3.17-pfx`; all not on `main`; `origin/main` ends at 0066). **The loader refuses gaps, so this branch does NOT load a company migration set until 0067 to 0069 exist.** The PostgreSQL runs below applied body-identical scratch copies renamed 0067 (due-date seal) and 0068 (this file) (only the file names differ; the generated names contain no number), then the files were restored as 0069 and 0070. The final number follows merge order (`docs/INTEGRATION-STATUS.md`); renumbering changes only the file name and the generator constant `MIGRATION` and needs a number re-check, not a new logic review. |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0070_company_allocation_records.sql` (148 lines, 14661 bytes) |
| sha256 of the SQL file | `4e893e5ccd1a17b8d4b8bbba209bac706e5ce3495583a7b5893090392edac21d` |
| Generator (single source, `--write` / `--check`, `--check` passes; env `HASM_MIGRATION_NUMBER` overrides the number for a scratch run only) | `tools/schema/company-0070-allocation-records.cjs`, sha256 `18a15513e831a735d7ec45d7f75f4a5a2a02a3237154b3e6c5c04db6156c5fcf` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AllocationRecords.cs`, sha256 `bca4b6696292caa67157eb26136c7709501e7abf0e118966632d7396171364fd` (registered in `CompanySchema.cs` as `AllocationRecordMap`) |
| The diff is | purely ADDITIVE: ONE new table with its constraints, indexes, insert guard function and append-only triggers; ONE new BEFORE INSERT trigger (new function) on the EXISTING cash voucher void table; ONE new BEFORE UPDATE trigger with a WHEN clause (new function) on the EXISTING commercial document table. No existing function is replaced (no `ApprovedFunctionReplacements` entry), no existing trigger, constraint, column or row is changed, no `DISABLE TRIGGER`, no backfill, no seed, no grant in the SQL (the runtime grant `SELECT, INSERT` is in `CompanyRuntimePrivileges`, applied by `grant-company-runtime`) |

## 2. What it does (impact)
* Table of three row kinds: 1 REQUEST (user A, with an idempotency key and payload hash), 2 APPROVAL (user B, a different user, repeating the request exactly; this row IS the allocation), 3 UN-ALLOCATION (reverses one approval, with a reason). Append-only (UPDATE, DELETE and TRUNCATE refused by trigger and by privilege). The state is derived: a request is requested until an approval refers to it; an approval is active until an un-allocation refers to it. One answer per row (unique reference).
* The insert guard re-derives every fact from sealed sources and refuses anything else: source = approved, not voided cash voucher (approval total of 0064, void row absent) or approved commercial document (sealed gross total); target = approved commercial document; same party on both sides (a voucher without a party is refused); same currency (a different currency is refused: not supported until 3.18; a different rate of the same currency is allowed, D-472); a receipt voucher only for direction 1 and a payment voucher only for 2; the active allocations of the source and of the target never above their totals; the approver differs from the requester; a document is never source and target at once while active. Kind 2 and 3 take locks in ONE order BEFORE any sum (voucher row, then documents in id order, FOR NO KEY UPDATE) and only at READ COMMITTED; a request takes no lock and reserves nothing.
* The two triggers on existing tables fire only when relevant: the void trigger on every insert into the void table (takes the voucher row lock, refuses while an allocation of the voucher is active), the document trigger only when an APPROVED document changes status, party, currency or sealed gross total (refuses while an allocation of the document is active). For every existing production row both take no action (no allocation exists; the lookups are indexed: partial indexes on voucher, source document, target document).
* NOT known to PostgreSQL: whether a commercial document is a receivable or a payable document (type classification of 3.15/3.16 is not built, Q-PT-4). The direction column is asserted by the writing service, which refuses every type its injected registry does not classify.
* Locks and runtime privileges: the guards are NOT SECURITY DEFINER and run with the caller's privileges (SELECT on the voucher, approval, void, document tables, row locks FOR NO KEY UPDATE on the voucher and document rows, which the runtime role holds through its UPDATE privilege on them); probed as the real least-privileged runtime role.
* Deadlock reasoning: allocation holds voucher row then documents (id order); the existing void path holds the cash-account and journal locks and then takes the voucher row inside the new void trigger; allocation never takes the cash-account lock, so no cycle exists. NOT VERIFIED beyond the tests (16 concurrent cross-order approvals, no deadlock).
* Forward-only: the loader refuses DROP, so undoing it on a company database needs a new, separately authorized migration. Before activation nothing depends on it; the only reversal available is not applying it. Company isolation: each company is its own physical database; the objects are created per company database and read only that database. No row-level security is claimed.
* NO POSTING: a record creates no journal entry and changes no voucher or document row (tested by comparing journal count and voucher and document revisions and statuses); the counting hook is not called (no posted event; a unit test pins the service source).

## 3. Evidence (executed vs NOT executed)
All PostgreSQL runs on the isolated 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared`, with the scratch numbering of section 1.
| Check | Result |
|---|---|
| `node tools/schema/company-0070-allocation-records.cjs --check` and every other `tools/schema/company-*.cjs` and `system-*.cjs --check` (the older `company-0028`, `0029`, `0040` needed one skip line each for the later files, as for 0066 and 0069) | PASS (all) |
| PostgreSQL `AllocationRecordTests` (new class, 7 tests) | **PASS 7/7**: full cycle with derived state, audit events (3170 to 3172), idempotent retries, journal count and voucher and document rows unchanged, R1 open-item reader subtracting active allocations; refusals (over-allocation of source and target, party, voucher without party, direction both ways, currency, unclassified type, unapproved/missing source and target, decimals, validation) leaving no row and no audit event; direct-SQL enforcement of every rule, append-only, real runtime role (UPDATE/DELETE/TRUNCATE denied, request/approval/un-allocation and refusal work with its privileges); void and reopen/cancel guards, voided voucher refused at request and at approval; concurrency (8 requests of 30 on a voucher of 100: exactly 3 approvals; two vouchers on one document: exactly one; 16 crossing-order approvals: no deadlock, limits hold; approval versus un-allocation); concurrent reopen versus approval (3 rounds); rollback of a failed transaction and a second real company (isolation) |
| Mutation check | the two voucher and document lock statements removed from the scratch SQL: both concurrency tests FAILED (the tests detect the race); the SQL was restored byte-identical (sha256 above) |
| Unit `AllocationSuggesterTests` (5 facts, 1 theory of 5 cases) with `ExchangeRateValidatorTests` and `OpenItemAgeingTests` | PASS 46/46 (filtered run) |
| Existing PostgreSQL classes touching the changed tables (CashVoucherPostingTests, CommercialApprovalTests, ShortCloseTests, DueDateSealTests, CommercialHardeningTests, CommercialIsolationTests, DocumentLinkApiTests filters) | PASS 21/21 |
| **NOT RUN** | the existing migration-count and provisioning classes (they pin 66 migrations and cannot load with the gap; they need +1 each, plus 0067 to 0069, at merge time), the full PostgreSQL suite, the full unit project, hosted GitHub CI (no PR), the independent (Opus) review, endpoints, permission codes, frontend (none exist) |
| Fidelity limit | the cash VOUCHERS in the tests are FABRICATED rows (a voucher row and its approval row inserted as the owner with the 0040/0064 voucher, approval, void and history triggers and the foreign keys to cash account, fiscal year and journal entry disabled); the real approval path sits behind the D-214 gate. The real approval and void paths are covered by their own classes (CashVoucherPostingTests passes with the new void trigger present). Commercial documents are real (real submit and approval services). |

## 4. Open questions
See `docs/PHASE-3.17.md`, section "R3 allocation records" (Q-R3-1 to Q-R3-8), among them: the lock order (the brief named D-351, whose register text is gross representability; the existing 0030 document-link order is used), un-allocation without a second user, no reservation by a request, whole un-allocation only, document direction classification, provisional number and audit block.

## 5. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"AllocationRecordTests": 7` (executed: 7 discovered, 7 passed). The registry header total must be recomputed BY SCRIPT at merge time. **Not edited here** (workflow file untouched; counts are bookkeeping under DP-02 after independent review and validation against the then-current `main`). Also needed at merge time: a `--check` step for `company-0070` in the generator-verification part of `backend.yml` (a workflow edit under the CI-change rule: owner instruction required), the migration-count renumbering of the pinned tests, and a re-check of the number.

## 6. The exact SQL (the whole new file, `0070_company_allocation_records.sql`)
```sql
-- Migration 0070: allocation records of vouchers and credit documents against open receivable or payable documents (Phase 3.17 slice R3, docs/PHASE-3.17.md section 5, Q-R2). Forward-only and ADDITIVE: ONE new table
-- with its insert guard and append-only triggers, plus ONE new trigger on the EXISTING cash voucher void table and ONE new trigger on the EXISTING commercial document table. No existing function, trigger, constraint, column or row
-- is replaced or modified; nothing is seeded or backfilled; runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT, INSERT).
-- NO POSTING, INERT: a record here creates NO journal entry, changes NO voucher or document, and moves NO cash. Nothing writes the table in production (no invoice, note or allocation service is registered or exposed, nobody holds a permission), so the table stays empty and the
-- two triggers on existing tables take no action for any existing row. Financial posting for cash and bank stays closed by D-214; allocation across currencies is refused until Phase 3.18.
-- WHAT IT IS: an append-only record of three kinds of row. Kind 1 REQUEST (a proposal by one user, with an idempotency key), kind 2 APPROVAL (another user approves exactly that request; this row is the allocation), kind 3 UN-ALLOCATION (reverses exactly one approval, with a reason).
-- Nothing is ever updated or deleted: the state of an allocation (requested, active, unallocated) is DERIVED from the rows that refer to it. The amounts are in the currency of both sides (same currency only, fail closed).
-- PostgreSQL derives every fact from the sealed sources and refuses anything else: an APPROVED, not voided cash voucher (approval row of migration 0064, total from the approval) or an APPROVED commercial document (sealed gross total) as the source; an APPROVED commercial document
-- as the target; the same party on both sides (a voucher without a party is refused); the same currency on both sides (a different currency is refused until Phase 3.18; a different RATE of the same currency is NOT a reason to refuse, IAS 21, D-472); a receipt voucher only
-- for a receivable and a payment voucher only for a payable; the sum of the active allocations of the source never above its total and of the target never above its sealed gross total; one document is never a source and a target at the same time while an allocation is active.
-- WHAT IT DOES NOT KNOW: whether a commercial document is a receivable or a payable document (its type classification belongs to the 3.15/3.16 type registrations, not built): the direction is asserted by the writing service, which refuses every type that is not classified.
-- Concurrency: the approval and the un-allocation take their locks in ONE fixed order (the voucher row, then the documents in id order, both FOR NO KEY UPDATE) BEFORE they read any sum, at READ COMMITTED only, so two allocations of one voucher or one document serialize and
-- the second sees the first. A voucher cannot be voided or reversed and a document cannot be cancelled, reopened, repriced or re-assigned while an allocation of it is active (two new triggers; they take the same lock first); an un-allocation must come first.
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
    CONSTRAINT k_faf0e982 CHECK (
        c_03d82457 IN (1, 2, 3) AND c_06e456a8 IN (1, 2) AND c_847032d3 IN (1, 2) AND c_c335d276 > 0 AND c_f0c78f35 ~ '^[A-Z]{3}$'
        AND ((c_847032d3 = 1 AND c_807d2e39 IS NOT NULL AND c_5bd89989 IS NULL)
          OR (c_847032d3 = 2 AND c_807d2e39 IS NULL AND c_5bd89989 IS NOT NULL AND c_5bd89989 <> c_9cd7bc57))
        AND ((c_03d82457 = 1 AND c_928d6c73 IS NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NOT NULL AND char_length(c_33ec97d7) BETWEEN 8 AND 64 AND c_91523c59 ~ '^[0-9a-f]{64}$')
          OR (c_03d82457 = 2 AND c_928d6c73 IS NOT NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL)
          OR (c_03d82457 = 3 AND c_928d6c73 IS NOT NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL AND c_089e991d = btrim(c_089e991d) AND char_length(c_089e991d) BETWEEN 1 AND 500))
    )
);
-- ONE approval per request and ONE un-allocation per approval (a row refers to the row it answers, exactly once)
CREATE UNIQUE INDEX k_9a084c61 ON t_82af8567 (c_928d6c73) WHERE c_928d6c73 IS NOT NULL;
-- a retry of a request by the same user with the same key finds the original (the service compares the payload hash)
CREATE UNIQUE INDEX k_d4e23e11 ON t_82af8567 (c_8ef82c10, c_33ec97d7) WHERE c_03d82457 = 1;
CREATE INDEX k_b8f7fb5c ON t_82af8567 (c_807d2e39) WHERE c_807d2e39 IS NOT NULL AND c_03d82457 = 2;
CREATE INDEX k_09edfa04 ON t_82af8567 (c_5bd89989) WHERE c_5bd89989 IS NOT NULL AND c_03d82457 = 2;
CREATE INDEX k_e338239b ON t_82af8567 (c_9cd7bc57) WHERE c_03d82457 = 2;
CREATE INDEX k_c1f67f9d ON t_82af8567 (c_d0e3f598, c_cea17a31);

-- INSERT guard. LOCK ORDER (one order for every writer, taken BEFORE any sum is read, and only by approval and un-allocation): the voucher row, then the source and target documents in id order, all FOR NO KEY UPDATE.
-- A request takes no lock and reserves nothing: it only has to be valid when written (an advisory early refusal); the approval repeats every check under the locks, so a stale request is refused, never accepted.
CREATE FUNCTION f_54e7bd11() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ref record;
    s_total numeric; s_party uuid; s_ccy text; s_kind smallint; s_status smallint; s_used numeric;
    t_total numeric; t_party uuid; t_ccy text; t_status smallint; t_used numeric;
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: an allocation is written at READ COMMITTED (the lock and sum reads below depend on it)';
    END IF;
    NEW.c_cea17a31 := clock_timestamp();
    IF NEW.c_03d82457 IN (2, 3) THEN
        SELECT * INTO ref FROM t_82af8567 a WHERE a.c_6442016e = NEW.c_928d6c73;
        IF NOT FOUND OR ref.c_03d82457 <> NEW.c_03d82457 - 1 THEN RAISE EXCEPTION 'allocation_reference_invalid: a row answers exactly the row of the kind before it'; END IF;
        IF (ref.c_06e456a8, ref.c_847032d3, ref.c_807d2e39, ref.c_5bd89989, ref.c_9cd7bc57, ref.c_d0e3f598, ref.c_f0c78f35, ref.c_c335d276)
           IS DISTINCT FROM (NEW.c_06e456a8, NEW.c_847032d3, NEW.c_807d2e39, NEW.c_5bd89989, NEW.c_9cd7bc57, NEW.c_d0e3f598, NEW.c_f0c78f35, NEW.c_c335d276) THEN
            RAISE EXCEPTION 'allocation_reference_mismatch: an approval and an un-allocation repeat the request exactly';
        END IF;
        IF NEW.c_03d82457 = 2 AND NEW.c_8ef82c10 = ref.c_8ef82c10 THEN RAISE EXCEPTION 'allocation_approver_not_independent: the approver of an allocation is not the user who requested it'; END IF;
        IF NEW.c_847032d3 = 1 THEN PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_807d2e39 FOR NO KEY UPDATE; END IF;
        PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_5bd89989, NEW.c_9cd7bc57) ORDER BY d.c_cceb8d4c FOR NO KEY UPDATE;
        IF NEW.c_03d82457 = 3 THEN RETURN NEW; END IF;
    END IF;
    -- source
    IF NEW.c_847032d3 = 1 THEN
        SELECT v.c_9654ba02, v.c_29bf6274, v.c_341dcfaf, a.c_5e88ab59 INTO s_kind, s_party, s_ccy, s_total
          FROM t_05fb4037 v JOIN t_e989281f a ON a.c_ffa8fc07 = v.c_9d4a288c WHERE v.c_9d4a288c = NEW.c_807d2e39;
        IF NOT FOUND THEN RAISE EXCEPTION 'allocation_source_not_approved: the voucher is not approved'; END IF;
        IF EXISTS (SELECT 1 FROM t_c48bc2df x WHERE x.c_11aa2cdb = NEW.c_807d2e39) THEN RAISE EXCEPTION 'allocation_source_voided: the voucher is voided or reversed'; END IF;
        IF s_party IS NULL THEN RAISE EXCEPTION 'allocation_voucher_party_missing: a voucher without a party reference cannot be allocated'; END IF;
        IF NOT ((s_kind = 1 AND NEW.c_06e456a8 = 1) OR (s_kind = 2 AND NEW.c_06e456a8 = 2)) THEN RAISE EXCEPTION 'allocation_direction_mismatch: a receipt allocates against a receivable and a payment against a payable'; END IF;
        SELECT coalesce(sum(a.c_c335d276), 0) INTO s_used FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_807d2e39 AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e);
    ELSE
        SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d INTO s_status, s_party, s_ccy, s_total
          FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_5bd89989;
        IF NOT FOUND OR s_status <> 3 OR s_total IS NULL THEN RAISE EXCEPTION 'allocation_source_not_approved: the source document is not approved'; END IF;
        IF EXISTS (SELECT 1 FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_5bd89989 AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e)) THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
        SELECT coalesce(sum(a.c_c335d276), 0) INTO s_used FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_5bd89989 AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e);
    END IF;
    IF s_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF s_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the source is in another currency (not supported until Phase 3.18)'; END IF;
    IF NEW.c_c335d276 > s_total - s_used THEN RAISE EXCEPTION 'allocation_exceeds_open_amount: more than the open amount of the source'; END IF;
    -- target
    SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d INTO t_status, t_party, t_ccy, t_total
      FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_9cd7bc57;
    IF NOT FOUND OR t_status <> 3 OR t_total IS NULL THEN RAISE EXCEPTION 'allocation_target_not_approved: the target document is not approved'; END IF;
    IF t_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF t_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the target is in another currency (not supported until Phase 3.18)'; END IF;
    IF EXISTS (SELECT 1 FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_9cd7bc57 AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e)) THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
    SELECT coalesce(sum(a.c_c335d276), 0) INTO t_used FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_9cd7bc57 AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e);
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

-- a voucher with an active allocation is never voided or reversed (the void row of migration 0064 is written by the privileged reverse action). The voucher row is locked first, exactly like the allocation, so the two serialize:
-- whichever comes second sees the other's committed state.
CREATE FUNCTION f_4a4942ce() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_11aa2cdb FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_11aa2cdb AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e)) THEN
        RAISE EXCEPTION 'allocation_voucher_has_active_allocations: un-allocate before voiding or reversing the voucher';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_3c05eb57 BEFORE INSERT ON t_c48bc2df FOR EACH ROW EXECUTE FUNCTION f_4a4942ce();

-- an approved document with an active allocation (as source or target) never leaves the approved state and never changes party, currency or sealed gross total (cancel, reopen or re-approval are refused). The trigger runs only when one of
-- these columns changes. A concurrent allocation holds the row lock first (FOR NO KEY UPDATE), so this statement waits for it and then sees the committed allocation.
CREATE FUNCTION f_80c55fdc() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM t_82af8567 a WHERE (a.c_5bd89989 = OLD.c_cceb8d4c OR a.c_9cd7bc57 = OLD.c_cceb8d4c) AND a.c_03d82457 = 2 AND NOT EXISTS (SELECT 1 FROM t_82af8567 u WHERE u.c_928d6c73 = a.c_6442016e)) THEN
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
