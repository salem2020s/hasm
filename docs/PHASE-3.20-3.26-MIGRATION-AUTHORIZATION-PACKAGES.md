# Phase 3.20 / 3.21 / 3.26 (B6 drafts): Class B migration authorization packages (company migrations 0073, 0074, 0075 PROVISIONAL)

Status: **PACKAGES FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL OF EACH MIGRATION (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/b6-drafts-local` (based on `origin/batch/inert-backend-1` `8c543851`, which holds the pure `StatementMatcher`, `RecurrenceSchedule` and `ClearingBalanceReport`). The three migration files exist ONLY on this branch; they must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes the exact diff of EACH. No PR is open. Nothing is activated: no service is registered in dependency injection, no endpoint, no permission code, no preset template, no preset code, no posting.

Package format follows `docs/PHASE-3.15-S5-MIGRATION-AUTHORIZATION-PACKAGE.md` (on `origin/feature/3.15-s5-local`). One package per migration, independent of the others (each can be authorized, renumbered or rejected on its own); they do not reference each other.

## 0. Numbering, contiguity and renumbering (all three)
* Provisional numbers **0073, 0074, 0075** (lead allocation). `origin/main` and the base end at `0066_company_purchase_accounting_mapping.sql`; `0067` (receipt valuation) and `0069` (due date seal) exist on other branches; the loader refuses gaps, so THIS BRANCH DOES NOT LOAD AS A STANDALONE COMPANY MIGRATION SET and its committed pinned migration counts (66) are deliberately unchanged. The final number of each is allocated by merge order in `docs/INTEGRATION-STATUS.md`.
* The generated names contain no number (seed does not include it). To renumber: change the default number in the generator (or set `HASM_MIGRATION_NUMBER=00NN`), re-run `--write`, rename nothing else; the SQL body is identical except the `-- Migration NNNN` header line. For the PostgreSQL evidence below the three files were generated with the scratch numbers **0067, 0068, 0069** (contiguous after 0066) by `HASM_MIGRATION_NUMBER` and run on the isolated 5433 cluster; the SQL body is byte-identical to the committed 0073/0074/0075 files except the header number.
* Shared generator engine: `tools/schema/lib-b6-generator.cjs` (sha256 `fe9c5a85ee89ed9fb8d0415eaa8663b4ed0845dd91969de91d395c396b01dc39`). One older generator needed a skip line for the later file that references its names (`tools/schema/company-0035-cash-bank.cjs`, the same mechanism as the existing skip lines; `--check` of every `tools/schema/*.cjs` passes).
* Migration guard (`MigrationGuard`): the three files pass it unchanged (no DROP, no TRUNCATE statement other than `BEFORE TRUNCATE` triggers, no `DELETE FROM`, no `pg_*` name, no SECURITY DEFINER, no search_path, no trigger switching). The first drafts were REFUSED by it (`pg_advisory_xact_lock`, `TG_OP = 'TRUNCATE'`) and were corrected in the SQL, not allow-listed.
* Runtime privileges are not in the SQL (as for 0067): they are in `CompanyRuntimePrivileges` (`Tables` and the column-level `ColumnUpdates`), applied by `grant-company-runtime`; this is a code change in the same branch (listed per package).

---

# Package A: 3.21 recurring run ledger (company migration 0073)

## A.1 Identity of the diff
| Item | Value |
|---|---|
| Provisional number | **0073** (scratch run number for the evidence: 0067) |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0073_company_recurring_run_ledger.sql` (67 lines, 4795 bytes) |
| sha256 of the SQL file | `9732882e17d7e2bbf8559babc531ab959b164f9bec484add4e129b3b3c1b8193` |
| Generator (single source, `--write` / `--check`; `--check` passes) | `tools/schema/company-0073-recurring-run-ledger.cjs`, sha256 `959f8cd2b4f435f1ef1d33457dddfc06bb17bd8dda9a7530c3dd80c65b10d4e0` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.RecurringRun.cs`, sha256 `8a369d0e022c57cffbadaee89698ed2f10f7d172d37d2aa3224165fe5f90a934` |
| Service (inert, unregistered) | `src/backend/Hasm.Infrastructure/Recurring/RecurringRunLedgerService.cs`, sha256 `acef6ff78c5bf9500b4d465dbab9018fb1dae407481f829f05a88c0f440750bc` |
| The diff is | purely ADDITIVE: the whole SQL file is new; no existing object is replaced, altered or read for any posting |

## A.2 What it does (impact)
* ONE new table (`one row per (template, cycle)`: status Claimed/Produced/Failed, attempt counter, claim, optional produced document type and id, failure reason, revision), ONE partial unique index (a produced document id belongs to one run only), its guard function, a refuse function and THREE triggers (insert/update guard, delete refusal, truncate refusal). No existing object is replaced or modified; nothing is seeded; no row is read for any posting.
* Idempotency is PostgreSQL's: UNIQUE (template_id, cycle_index) is the key of `RecurrenceSchedule.IdempotencyKey`; the service claims with INSERT .. ON CONFLICT DO NOTHING, so any number of concurrent schedulers create exactly one row and one audit event per cycle (probed with 16 concurrent claims).
* Guard (PostgreSQL, never trusted to the service): a row is born Claimed, attempt 1, revision 1; identity (id, template, cycle index, cycle date) never changes; transitions only Claimed to Produced or Failed (attempt, claim unchanged) and Failed to Claimed (attempt + 1); Produced is final; revision advances by one; a failed run keeps its reason (1 to 200 characters), a produced run its document.
* Not in this migration (decisions that are NOT invented): the template model (so template_id has no foreign key yet and the table stays inert until it exists), auto approval and posting (AR-34 stays an owner question), permissions and scheduling, alerts.
* Service (not registered, no endpoint): claim (rule and cycle date validated with the pure `RecurrenceSchedule`, a cycle that is not yet due is refused), complete, fail, retry, get, list; every change commits with one authenticated audit event (2500 to 2503); a duplicate claim writes nothing.

## A.3 Forward-only, rollback, isolation
* The loader refuses DROP, so the migration is **forward-only** (as 0044 to 0066). Undoing it on a company database would need a new, separately authorized migration. Before activation nothing depends on it; the only reversal is not applying it (the file is branch-only until authorized).
* Company isolation: each company is its own PostgreSQL database; the objects live per company database and read only that database. There is no row-level security in company databases, none is claimed. The runtime role gets only the privileges listed in section A.4.
* Never DELETE or TRUNCATE (privilege refused AND triggers refuse, also for the owner role).

## A.4 Runtime privileges (code change in `CompanyRuntimePrivileges.cs`, not SQL)
* `RecurringRun`: table SELECT, INSERT; column-level UPDATE only on Status, DocumentType, DocumentId, FailureReason, Attempt, ClaimedBy, ClaimedAtUtc, CompletedAtUtc, Revision (NOT the identity columns). No DELETE, TRUNCATE, REFERENCES or TRIGGER.

## A.5 Evidence (executed vs NOT executed), isolated PostgreSQL 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared`
| Check | Result |
|---|---|
| `node tools/schema/company-0073-recurring-run-ledger.cjs --check` and every other `tools/schema/*.cjs --check` | PASS |
| Migration guard (company set loads and provisions) | PASS (scratch numbering 0067) |
| PostgreSQL `RecurringRunLedgerTests` (new class) | **PASS 8/8** (8 of the 27 of the combined filter run; discovery count by source: 8): claimed once and second claim finds the existing run without a row or event; 16 concurrent claims of one cycle give exactly one creation, 4 distinct cycles all succeed, 5 events for 5 runs; not due / out of range / invalid rule refused with nothing written; completion once, same document refused for a second run (rolled back), revision and state conflicts; failure kept with reason, retry counted, history in the audit stream; forged rows, identity change, delete, truncate refused by PostgreSQL; a second company has its own ledger (company isolation); REAL runtime role (PostgresRoleFact): transitions allowed, DELETE, TRUNCATE and identity update denied |
| Fail-closed / audit | every refusal wrote no row and no audit event (asserted) |
| **NOT RUN** | full PostgreSQL suite; full Playwright/frontend (no frontend change); Tauri build; hosted CI (no PR); independent review; mutation testing of the new tests |

## A.6 Registry delta (NOT applied; no count edited)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"RecurringRunLedgerTests": 8` (executed: 8 discovered, 8 passed). Header total recomputed BY SCRIPT at merge time. Also at merge time: a `--check` step for `company-0073` in the generator-verification part of `backend.yml` (a workflow edit under the CI-change rule: owner instruction required).

## A.7 The exact SQL (the whole new file `0073_company_recurring_run_ledger.sql`)
```sql
-- Migration 0073: recurring run ledger (Phase 3.21 slice a). Forward-only and ADDITIVE: ONE new table, its guard function and triggers; no existing object is replaced or modified; nothing is seeded; runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT, INSERT, UPDATE; never DELETE or TRUNCATE).
-- INERT: nothing registers a recurring template, nothing schedules or claims a cycle in production, and nothing creates a document from a cycle (no posting, no approval, auto approval stays an open owner question, AR-34): the table stays empty.
-- WHAT IT IS: one row per (template, cycle). The unique (template, cycle index) pair IS the idempotency key (Recurring/RecurrenceSchedule.IdempotencyKey): a second claim of the same cycle, from any number of concurrent
-- schedulers, finds the existing row and creates nothing. A run is Claimed (1), then Produced (2: the document it created, FINAL, and one cycle document can belong to one run only) or Failed (3: kept with its reason;
-- a retry moves it back to Claimed and counts the attempt; the history of a cycle is never deleted). template_id is an opaque uuid: the template model itself is a later slice (no FK until it exists).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0073-recurring-run-ledger.cjs (logical dictionary: CompanySchema.RecurringRun.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_b0b1603a (
    c_cbf6bfab uuid NOT NULL,
    c_24bb196e uuid NOT NULL,
    c_6e9a181b integer NOT NULL,
    c_fb9688a3 date NOT NULL,
    c_534a3649 smallint NOT NULL,
    c_ce7a93ac text NULL,
    c_8a1395c2 uuid NULL,
    c_6c4b2c94 text NULL,
    c_c96ac947 integer NOT NULL,
    c_fed537eb uuid NOT NULL,
    c_0c460cf8 timestamptz NOT NULL,
    c_e5776c29 timestamptz NULL,
    c_84248def bigint NOT NULL,
    CONSTRAINT k_c4e35219 PRIMARY KEY (c_cbf6bfab),
    CONSTRAINT k_ab040465 UNIQUE (c_24bb196e, c_6e9a181b),
    CONSTRAINT k_2058d5f0 CHECK (c_6e9a181b >= 0 AND c_c96ac947 >= 1 AND c_84248def >= 1 AND c_534a3649 IN (1, 2, 3)
        AND (c_ce7a93ac IS NULL OR (c_ce7a93ac = btrim(c_ce7a93ac) AND char_length(c_ce7a93ac) BETWEEN 1 AND 64))
        AND (c_6c4b2c94 IS NULL OR (c_6c4b2c94 = btrim(c_6c4b2c94) AND char_length(c_6c4b2c94) BETWEEN 1 AND 200))),
    CONSTRAINT k_8917c1bb CHECK (
        (c_534a3649 = 1 AND c_ce7a93ac IS NULL AND c_8a1395c2 IS NULL AND c_6c4b2c94 IS NULL AND c_e5776c29 IS NULL)
        OR (c_534a3649 = 2 AND c_ce7a93ac IS NOT NULL AND c_8a1395c2 IS NOT NULL AND c_6c4b2c94 IS NULL AND c_e5776c29 IS NOT NULL)
        OR (c_534a3649 = 3 AND c_ce7a93ac IS NULL AND c_8a1395c2 IS NULL AND c_6c4b2c94 IS NOT NULL AND c_e5776c29 IS NOT NULL))
);
-- one cycle document belongs to ONE run: a document id can never be produced twice
CREATE UNIQUE INDEX k_85b5241e ON t_b0b1603a (c_ce7a93ac, c_8a1395c2) WHERE c_8a1395c2 IS NOT NULL;

CREATE FUNCTION f_4c6f886a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_534a3649 <> 1 OR NEW.c_c96ac947 <> 1 OR NEW.c_84248def <> 1 THEN
            RAISE EXCEPTION 'a recurring run is claimed first (status 1, attempt 1, revision 1)'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_cbf6bfab IS DISTINCT FROM OLD.c_cbf6bfab OR NEW.c_24bb196e IS DISTINCT FROM OLD.c_24bb196e
       OR NEW.c_6e9a181b IS DISTINCT FROM OLD.c_6e9a181b OR NEW.c_fb9688a3 IS DISTINCT FROM OLD.c_fb9688a3 THEN
        RAISE EXCEPTION 'the identity of a recurring run (template, cycle) never changes'; END IF;
    IF OLD.c_534a3649 = 2 THEN RAISE EXCEPTION 'a produced recurring run is final'; END IF;
    IF NEW.c_84248def <> OLD.c_84248def + 1 THEN RAISE EXCEPTION 'the revision of a recurring run advances by one'; END IF;
    IF OLD.c_534a3649 = 1 AND NEW.c_534a3649 IN (2, 3) THEN
        IF NEW.c_c96ac947 <> OLD.c_c96ac947 OR NEW.c_fed537eb <> OLD.c_fed537eb OR NEW.c_0c460cf8 <> OLD.c_0c460cf8 THEN
            RAISE EXCEPTION 'completing a recurring run does not change its claim'; END IF;
        RETURN NEW;
    END IF;
    IF OLD.c_534a3649 = 3 AND NEW.c_534a3649 = 1 THEN
        IF NEW.c_c96ac947 <> OLD.c_c96ac947 + 1 THEN RAISE EXCEPTION 'a retry counts one more attempt'; END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'this recurring run status change is not allowed';
END;
$$;
CREATE FUNCTION f_72f91726() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'recurring run rows are never deleted';
END;
$$;
CREATE TRIGGER r_b5e8a784 BEFORE INSERT OR UPDATE ON t_b0b1603a FOR EACH ROW EXECUTE FUNCTION f_4c6f886a();
CREATE TRIGGER r_f4714f48 BEFORE DELETE ON t_b0b1603a FOR EACH ROW EXECUTE FUNCTION f_72f91726();
CREATE TRIGGER r_3981d10f BEFORE TRUNCATE ON t_b0b1603a FOR EACH STATEMENT EXECUTE FUNCTION f_72f91726();
```

---

# Package B: 3.20(a) bank reconciliation: statement imports, lines, sessions, matches (company migration 0074)

## B.1 Identity of the diff
| Item | Value |
|---|---|
| Provisional number | **0074** (scratch run number for the evidence: 0068) |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0074_company_bank_reconciliation.sql` (204 lines, 14357 bytes) |
| sha256 of the SQL file | `322d484479fbb69a2b03beadceb3e6927ec020251720e483bb9eab60be80e167` |
| Generator (single source, `--write` / `--check`; `--check` passes) | `tools/schema/company-0074-bank-reconciliation.cjs`, sha256 `1499ba17db6b27264855ab3e8761b4956a4bd21d082ef420eee5c859a962d61d` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.BankReconciliation.cs`, sha256 `8273ce64dc812d078b77cd9f8072ab87213993f30d67d34220e9a826e56b65e7` |
| Service (inert, unregistered) | `src/backend/Hasm.Infrastructure/BankReconciliation/BankReconciliationService.cs`, sha256 `d2dd4f292ceda1b2468342b83f5e464ca579d527123d910a3e3fb08e02cfeb64` |
| The diff is | purely ADDITIVE: the whole SQL file is new; no existing object is replaced, altered or read for any posting |

## B.2 What it does (impact)
* FOUR new tables (statement import, statement line, reconciliation session, match), their guard and refuse functions, the new indexes (partial indexes on ACTIVE matches by statement line and by ledger line) and triggers. It REFERENCES (foreign keys, reads) the existing cash account table and the journal line and journal entry tables; it modifies none of them and adds no trigger to them. Nothing is seeded, nothing posts.
* Imports are unique by (bank account, file sha256): the same file is never imported twice. Lines are append-only, in the currency of the bank account (PostgreSQL), and carry an occurrence index and a duplicate key that PostgreSQL RECOMPUTES (sha256 of the LENGTH-PREFIXED fields date, amount, currency, reference, external id, occurrence: every field is written as <UTF-8 byte length>:<value>, so no value can shift into its neighbour; this encoding is permanent once merged) and that is unique per bank account: an overlapping re-import creates no duplicate; identical lines inside one file are legitimate (occurrence 1, 2, 3).
* A match links a statement line to a POSTED ledger line (journal entry status 4) on the general-ledger account the bank account is bound to, in the statement currency and the same direction, with a positive amount. Under a per-bank-account row lock (the cash account row FOR NO KEY UPDATE; READ COMMITTED only, refused otherwise) PostgreSQL checks that the sum of the ACTIVE matches of a statement line never exceeds its amount and the sum of the ACTIVE matches of a ledger line never exceeds its own amount, so partial and one-to-many matches are exact, a line is used once and only up to its remaining amount, and a difference stays visible (never written off). Only status-4 (Posted) ledger lines can be matched: lines of a posted entry that was LATER REVERSED (status 5) cannot be matched, and an existing match on such a line stays active (reported by the later report slice). Several OPEN sessions per bank account are allowed (no unique index; no over-matching results because the sums are global): intended or not is owner question B-Q2. Void and close are, like an insert, accepted under READ COMMITTED only (a stale snapshot cannot see a closed session as open). A match is never deleted: it is voided (who, when) while its session is open, which frees its amount; a closed session is frozen (close takes the same row lock, so a close and a concurrent match are serialised).
* The lock on the cash account row blocks other writers of that one account row for the duration of a match transaction (short). Lock order: match, void and close take FOR NO KEY UPDATE on the cash account row; every journal-line insert on the bound ledger account takes FOR SHARE on it (migration 0064); by inspection no deadlock cycle, but a transaction matching on two bank accounts against a two-account draft could deadlock (detected and retryable). Contention is NOT measured (NOT VERIFIED beyond the 8-way concurrent test)..
* Not in this migration (NOT invented, owner questions): tolerances, bank file formats and parsers (the service takes already-parsed lines), separate adjustment documents for fees and differences and the approval of a reconciliation (3.20(c): its decisions are NOT answered, so nothing is implemented), separation of duties on session close. A later reversal of a matched journal entry is not blocked here (limitation, reported by the later report slice).
* Service (not registered, no endpoint): import (validated, counted duplicates), open and close a session, match, void, and two readers that feed the pure `StatementMatcher` with the unmatched remainders; audit events 2510 to 2514.

## B.3 Forward-only, rollback, isolation
* The loader refuses DROP, so the migration is **forward-only** (as 0044 to 0066). Undoing it on a company database would need a new, separately authorized migration. Before activation nothing depends on it; the only reversal is not applying it (the file is branch-only until authorized).
* Company isolation: each company is its own PostgreSQL database; the objects live per company database and read only that database. There is no row-level security in company databases, none is claimed. The runtime role gets only the privileges listed in section B.4.
* Never DELETE or TRUNCATE (privilege refused AND triggers refuse, also for the owner role).

## B.4 Runtime privileges (code change in `CompanyRuntimePrivileges.cs`, not SQL)
* `BankStatementImport`, `BankStatementLine`: SELECT, INSERT. `BankReconciliationSession`: SELECT, INSERT; column UPDATE only on Status, ClosedBy, ClosedAtUtc, Revision. `BankMatch`: SELECT, INSERT; column UPDATE only on VoidedBy, VoidedAtUtc. No DELETE, TRUNCATE, REFERENCES or TRIGGER. The match guard locks the cash account row, which needs the UPDATE privilege the runtime role already holds on that table.

## B.5 Evidence (executed vs NOT executed), isolated PostgreSQL 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared`
| Check | Result |
|---|---|
| `--check` of `company-0074`, `company-0035-cash-bank` (skip line added) and all others | PASS |
| Migration guard | PASS after two corrections (first draft refused: advisory lock function, TG_OP = truncate) |
| PostgreSQL `BankReconciliationTests` (new class) | **PASS 14/14** (review round 1 found 11 plus 3 new: key collision pair and extreme amounts, cross-file identical line reported by position, REPEATABLE READ and SERIALIZABLE void/close refused): import creates lines, same file refused, overlap creates no duplicate; identical lines get occurrences and a re-import adds none; invalid statements, foreign currency, cash box, forged duplicate key, append-only and no delete/truncate; full match uses both lines up, over-match refused, void frees amounts; partial and one-to-many exact with visible remainders; posted-only, bound account, currency, direction, other account and closed session refused (every refusal wrote nothing); 8 concurrent matches of 20 on one ledger line of 100 give exactly 5 successes and a sum of 100; the pure `StatementMatcher` suggestions are accepted by PostgreSQL and leave nothing unmatched; direct SQL bypass refused (SERIALIZABLE, amount edit, delete, truncate, reopening a session); second company isolation; REAL runtime role: allowed transitions, DELETE/TRUNCATE/amount edit denied |
| **NOT RUN** | full PostgreSQL suite; matches under load; hosted CI; independent review; mutation testing; 3.20(c) (not implemented) |

## B.6 Registry delta (NOT applied; no count edited)
New class: `"BankReconciliationTests": 14`. Header total recomputed by script at merge time. `--check` step for `company-0074` in `backend.yml` needs the owner's workflow instruction.

## B.7 The exact SQL (the whole new file `0074_company_bank_reconciliation.sql`)
```sql
-- Migration 0074: bank reconciliation (Phase 3.20 slice a). Forward-only and ADDITIVE: FOUR new tables, their guard functions and triggers; no existing object is replaced or modified; nothing is seeded; runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE only on the close columns of a session and the void columns of a match; never DELETE or TRUNCATE).
-- INERT: nothing imports a statement, opens a session or writes a match in production, and NOTHING POSTS: a match is a link between a statement line and an existing POSTED ledger line of the bank account's bound general-ledger
-- account; differences, fees and adjustments are NOT written off here (separate approved documents are an open owner question, ARQ; tolerances and bank file formats are open as well, so none is encoded).
-- WHAT IT IS: (1) statement imports of ONE bank account, unique by file hash (the same file is never imported twice); (2) their lines, append-only, each with an occurrence index and a duplicate key that PostgreSQL RECOMPUTES
-- (sha256 of date, amount, currency, reference, external id and occurrence) and that is unique per bank account (an overlapping re-import creates no duplicate line); a line is in the currency of the bank account; (3) reconciliation sessions
-- (open, then closed, forever); (4) matches: statement line to ledger line with a positive matched amount. PostgreSQL judges every match under a per-bank-account row lock (the cash account row, FOR NO KEY UPDATE; READ COMMITTED only): the session is open and belongs to the bank
-- account, the ledger line is POSTED, on the account the bank account is bound to, in the statement currency and of the same direction as the statement line, the sum of the ACTIVE matches of a statement line never exceeds its amount and
-- the sum of the ACTIVE matches of a ledger line never exceeds its own amount (a line is used once and only up to its remaining amount, partial and one-to-many matches are therefore exact and visible). A match is never deleted: it is voided
-- (who, when) while its session is open, which frees its amount.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0074-bank-reconciliation.cjs (logical dictionary: CompanySchema.BankReconciliation.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_8706be74 (
    c_d958ac9d uuid NOT NULL,
    c_28cad2c9 uuid NOT NULL,
    c_40385018 char(64) NOT NULL,
    c_6332624e integer NOT NULL,
    c_f58763ea uuid NOT NULL,
    c_063acba0 timestamptz NOT NULL,
    CONSTRAINT k_a0712c6c PRIMARY KEY (c_d958ac9d),
    CONSTRAINT k_40ce0611 FOREIGN KEY (c_28cad2c9) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_92895034 UNIQUE (c_28cad2c9, c_40385018),
    CONSTRAINT k_0bd84d44 UNIQUE (c_d958ac9d, c_28cad2c9),
    CONSTRAINT k_0f30f139 CHECK (c_40385018 ~ '^[0-9a-f]{64}$' AND c_6332624e > 0)
);
CREATE FUNCTION f_4082f429() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_28cad2c9 AND a.c_5fe39862 = 2) THEN
        RAISE EXCEPTION 'a statement belongs to a bank account (not a cash box)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_e4d1f411() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank statement imports are append-only';
END;
$$;
CREATE TRIGGER r_58acb346 BEFORE INSERT ON t_8706be74 FOR EACH ROW EXECUTE FUNCTION f_4082f429();
CREATE TRIGGER r_4f354092 BEFORE UPDATE ON t_8706be74 FOR EACH ROW EXECUTE FUNCTION f_e4d1f411();
CREATE TRIGGER r_a095c880 BEFORE DELETE ON t_8706be74 FOR EACH ROW EXECUTE FUNCTION f_e4d1f411();
CREATE TRIGGER r_564590d0 BEFORE TRUNCATE ON t_8706be74 FOR EACH STATEMENT EXECUTE FUNCTION f_e4d1f411();

CREATE TABLE t_cf25c8cf (
    c_25e8f33e uuid NOT NULL,
    c_46ed1fcf uuid NOT NULL,
    c_e0577897 uuid NOT NULL,
    c_3c52b00d integer NOT NULL,
    c_aaaeba54 date NOT NULL,
    c_d171e60d numeric(20,4) NOT NULL,
    c_51fd83e1 char(3) NOT NULL,
    c_005a5432 text NULL,
    c_c3908425 text NULL,
    c_3a839750 integer NOT NULL,
    c_47e0f5fa char(64) NOT NULL,
    CONSTRAINT k_545642e3 PRIMARY KEY (c_25e8f33e),
    CONSTRAINT k_b9a74862 FOREIGN KEY (c_46ed1fcf, c_e0577897) REFERENCES t_8706be74 (c_d958ac9d, c_28cad2c9),
    CONSTRAINT k_94c42318 UNIQUE (c_46ed1fcf, c_3c52b00d),
    CONSTRAINT k_929c45fa UNIQUE (c_e0577897, c_47e0f5fa),
    CONSTRAINT k_62d9c002 UNIQUE (c_25e8f33e, c_e0577897),
    CONSTRAINT k_e6eed21f CHECK (c_3c52b00d > 0 AND c_d171e60d <> 0 AND c_3a839750 >= 1 AND c_51fd83e1 ~ '^[A-Z]{3}$' AND c_47e0f5fa ~ '^[0-9a-f]{64}$'
        AND (c_005a5432 IS NULL OR (c_005a5432 = btrim(c_005a5432) AND char_length(c_005a5432) BETWEEN 1 AND 200))
        AND (c_c3908425 IS NULL OR (c_c3908425 = btrim(c_c3908425) AND char_length(c_c3908425) BETWEEN 1 AND 200)))
);
CREATE FUNCTION f_fa9d40fa() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur text;
    expected text;
    parts text[];
BEGIN
    SELECT btrim(a.c_844ff4fc) INTO cur FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_e0577897;
    IF cur IS DISTINCT FROM btrim(NEW.c_51fd83e1) THEN RAISE EXCEPTION 'a statement line is in the currency of its bank account'; END IF;
    -- unambiguous encoding (permanent): every field is written as <byte length>:<value>, so no value can shift into a neighbouring field
    parts := ARRAY[to_char(NEW.c_aaaeba54, 'YYYY-MM-DD'), to_char(NEW.c_d171e60d, 'FM9999999999999990.0000'), btrim(NEW.c_51fd83e1), coalesce(NEW.c_005a5432, ''), coalesce(NEW.c_c3908425, ''), NEW.c_3a839750::text];
    expected := encode(sha256(convert_to((SELECT string_agg(octet_length(convert_to(f, 'UTF8'))::text || ':' || f, '' ORDER BY ord) FROM unnest(parts) WITH ORDINALITY AS u(f, ord)), 'UTF8')), 'hex');
    IF NEW.c_47e0f5fa <> expected THEN RAISE EXCEPTION 'the duplicate key of a statement line is derived by the database and does not match'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_a3909ceb() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank statement lines are append-only';
END;
$$;
CREATE TRIGGER r_334036c8 BEFORE INSERT ON t_cf25c8cf FOR EACH ROW EXECUTE FUNCTION f_fa9d40fa();
CREATE TRIGGER r_28e3e37e BEFORE UPDATE ON t_cf25c8cf FOR EACH ROW EXECUTE FUNCTION f_a3909ceb();
CREATE TRIGGER r_dc27c46a BEFORE DELETE ON t_cf25c8cf FOR EACH ROW EXECUTE FUNCTION f_a3909ceb();
CREATE TRIGGER r_06de16f5 BEFORE TRUNCATE ON t_cf25c8cf FOR EACH STATEMENT EXECUTE FUNCTION f_a3909ceb();

CREATE TABLE t_06d25a7a (
    c_d3974da8 uuid NOT NULL,
    c_72417592 uuid NOT NULL,
    c_e2e7a981 smallint NOT NULL,
    c_52c50b95 uuid NOT NULL,
    c_33f701ad timestamptz NOT NULL,
    c_6364521a uuid NULL,
    c_b1c3b85c timestamptz NULL,
    c_faf95834 bigint NOT NULL,
    CONSTRAINT k_2c51ba87 PRIMARY KEY (c_d3974da8),
    CONSTRAINT k_f1d282c3 FOREIGN KEY (c_72417592) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_3c09aa1a UNIQUE (c_d3974da8, c_72417592),
    CONSTRAINT k_79f634c0 CHECK (c_faf95834 >= 1 AND c_e2e7a981 IN (1, 2) AND ((c_e2e7a981 = 2) = (c_6364521a IS NOT NULL AND c_b1c3b85c IS NOT NULL))
        AND ((c_6364521a IS NULL) = (c_b1c3b85c IS NULL)))
);
CREATE INDEX k_b6b035f1 ON t_06d25a7a (c_72417592, c_e2e7a981);
CREATE FUNCTION f_6ade8d44() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_e2e7a981 <> 1 OR NEW.c_faf95834 <> 1 THEN RAISE EXCEPTION 'a reconciliation session starts open at revision 1'; END IF;
        IF NOT EXISTS (SELECT 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_72417592 AND a.c_5fe39862 = 2) THEN
            RAISE EXCEPTION 'a reconciliation session belongs to a bank account (not a cash box)'; END IF;
        RETURN NEW;
    END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reconciliation sessions are closed under READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = OLD.c_72417592 FOR NO KEY UPDATE;   -- the same row lock as a match insert: a close and a concurrent match are serialised
    IF NEW.c_d3974da8 <> OLD.c_d3974da8 OR NEW.c_72417592 <> OLD.c_72417592 OR NEW.c_52c50b95 <> OLD.c_52c50b95 OR NEW.c_33f701ad <> OLD.c_33f701ad THEN
        RAISE EXCEPTION 'the identity of a reconciliation session never changes'; END IF;
    IF NOT (OLD.c_e2e7a981 = 1 AND NEW.c_e2e7a981 = 2 AND NEW.c_faf95834 = OLD.c_faf95834 + 1) THEN
        RAISE EXCEPTION 'a reconciliation session is only closed (once, revision +1); a closed session never changes'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_b4602b8e() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reconciliation sessions are never deleted';
END;
$$;
CREATE TRIGGER r_673ce94c BEFORE INSERT OR UPDATE ON t_06d25a7a FOR EACH ROW EXECUTE FUNCTION f_6ade8d44();
CREATE TRIGGER r_9df33630 BEFORE DELETE ON t_06d25a7a FOR EACH ROW EXECUTE FUNCTION f_b4602b8e();
CREATE TRIGGER r_01641a8b BEFORE TRUNCATE ON t_06d25a7a FOR EACH STATEMENT EXECUTE FUNCTION f_b4602b8e();

CREATE TABLE t_834037ce (
    c_5dca1736 uuid NOT NULL,
    c_c6b278d4 uuid NOT NULL,
    c_2c9e6762 uuid NOT NULL,
    c_fd5a5055 uuid NOT NULL,
    c_cce95318 uuid NOT NULL,
    c_d03bea70 numeric(20,4) NOT NULL,
    c_e8e037df uuid NOT NULL,
    c_206168e2 timestamptz NOT NULL,
    c_106f9f1f uuid NULL,
    c_0a7ccc44 timestamptz NULL,
    CONSTRAINT k_013f2120 PRIMARY KEY (c_5dca1736),
    CONSTRAINT k_6a64c51a FOREIGN KEY (c_c6b278d4, c_2c9e6762) REFERENCES t_06d25a7a (c_d3974da8, c_72417592),
    CONSTRAINT k_fa600054 FOREIGN KEY (c_fd5a5055, c_2c9e6762) REFERENCES t_cf25c8cf (c_25e8f33e, c_e0577897),
    CONSTRAINT k_b399de81 FOREIGN KEY (c_cce95318) REFERENCES t_783c8d98 (c_5ffa4fb6),
    CONSTRAINT k_3593ea30 CHECK (c_d03bea70 > 0 AND ((c_106f9f1f IS NULL) = (c_0a7ccc44 IS NULL)))
);
-- the invariant sums read ACTIVE matches by statement line and by ledger line: partial indexes on exactly those rows
CREATE INDEX k_a6e5d372 ON t_834037ce (c_fd5a5055) WHERE c_0a7ccc44 IS NULL;
CREATE INDEX k_fabd7b95 ON t_834037ce (c_cce95318) WHERE c_0a7ccc44 IS NULL;
CREATE INDEX k_2702750e ON t_834037ce (c_c6b278d4);
CREATE FUNCTION f_f62cf017() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    sline numeric;
    scur text;
    jacct uuid;
    jcur text;
    jsigned numeric;
    jstatus smallint;
    bound uuid;
    used numeric;
BEGIN
    IF TG_OP = 'UPDATE' THEN
        -- ONLY the void marker may be set, once, in an open session; like an insert, READ COMMITTED only (a stale snapshot must not see a closed session as open)
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
        IF NEW.c_5dca1736 <> OLD.c_5dca1736 OR NEW.c_c6b278d4 <> OLD.c_c6b278d4 OR NEW.c_2c9e6762 <> OLD.c_2c9e6762 OR NEW.c_fd5a5055 <> OLD.c_fd5a5055
           OR NEW.c_cce95318 <> OLD.c_cce95318 OR NEW.c_d03bea70 <> OLD.c_d03bea70 OR NEW.c_e8e037df <> OLD.c_e8e037df OR NEW.c_206168e2 <> OLD.c_206168e2 THEN
            RAISE EXCEPTION 'a bank match never changes except by being voided'; END IF;
        IF OLD.c_0a7ccc44 IS NOT NULL OR NEW.c_0a7ccc44 IS NULL THEN RAISE EXCEPTION 'a bank match is voided once and stays voided'; END IF;
        PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = OLD.c_2c9e6762 FOR NO KEY UPDATE;
        IF (SELECT x.c_e2e7a981 FROM t_06d25a7a x WHERE x.c_d3974da8 = OLD.c_c6b278d4) <> 1 THEN RAISE EXCEPTION 'a match of a closed reconciliation session cannot be voided'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_0a7ccc44 IS NOT NULL THEN RAISE EXCEPTION 'a bank match is created active'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_2c9e6762 FOR NO KEY UPDATE;
    SELECT x.c_e2e7a981 INTO st FROM t_06d25a7a x WHERE x.c_d3974da8 = NEW.c_c6b278d4 AND x.c_72417592 = NEW.c_2c9e6762;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a match belongs to an open reconciliation session of the bank account'; END IF;
    SELECT x.c_d171e60d, btrim(x.c_51fd83e1) INTO sline, scur FROM t_cf25c8cf x WHERE x.c_25e8f33e = NEW.c_fd5a5055 AND x.c_e0577897 = NEW.c_2c9e6762;
    IF sline IS NULL THEN RAISE EXCEPTION 'the statement line belongs to the bank account of the session'; END IF;
    SELECT a.c_320d83b3 INTO bound FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_2c9e6762;
    SELECT j.c_e6bfb072, btrim(j.c_7a2c36af), j.c_d0e33fe9 - j.c_a1befb78, e.c_4e4c6448 INTO jacct, jcur, jsigned, jstatus
      FROM t_783c8d98 j JOIN t_f3158869 e ON e.c_14f317c6 = j.c_39596059 WHERE j.c_5ffa4fb6 = NEW.c_cce95318;
    IF jstatus IS NULL THEN RAISE EXCEPTION 'the ledger line does not exist'; END IF;
    IF jstatus <> 4 THEN RAISE EXCEPTION 'only a POSTED ledger line can be matched'; END IF;
    IF jacct <> bound THEN RAISE EXCEPTION 'the ledger line is not on the general-ledger account of the bank account'; END IF;
    IF jcur <> scur THEN RAISE EXCEPTION 'the ledger line and the statement line are in different currencies'; END IF;
    IF jsigned = 0 OR sign(jsigned) <> sign(sline) THEN RAISE EXCEPTION 'the ledger line and the statement line are in opposite directions'; END IF;
    SELECT coalesce(sum(x.c_d03bea70), 0) INTO used FROM t_834037ce x WHERE x.c_fd5a5055 = NEW.c_fd5a5055 AND x.c_0a7ccc44 IS NULL;
    IF used + NEW.c_d03bea70 > abs(sline) THEN RAISE EXCEPTION 'the matches of a statement line would exceed its amount'; END IF;
    SELECT coalesce(sum(x.c_d03bea70), 0) INTO used FROM t_834037ce x WHERE x.c_cce95318 = NEW.c_cce95318 AND x.c_0a7ccc44 IS NULL;
    IF used + NEW.c_d03bea70 > abs(jsigned) THEN RAISE EXCEPTION 'the matches of a ledger line would exceed its amount'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_a2d09d7f() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank matches are never deleted';
END;
$$;
CREATE TRIGGER r_14ca4732 BEFORE INSERT OR UPDATE ON t_834037ce FOR EACH ROW EXECUTE FUNCTION f_f62cf017();
CREATE TRIGGER r_e6a64f27 BEFORE DELETE ON t_834037ce FOR EACH ROW EXECUTE FUNCTION f_a2d09d7f();
CREATE TRIGGER r_d8dba059 BEFORE TRUNCATE ON t_834037ce FOR EACH STATEMENT EXECUTE FUNCTION f_a2d09d7f();
```

---

# Package C: 3.26(a) print template data model (company migration 0075)

## C.1 Identity of the diff
| Item | Value |
|---|---|
| Provisional number | **0075** (scratch run number for the evidence: 0069) |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0075_company_print_templates.sql` (120 lines, 7535 bytes) |
| sha256 of the SQL file | `2b39056267cc32b2a2d323f88aa5c9087336f63eb6a84aa893c5044a1e899b41` |
| Generator (single source, `--write` / `--check`; `--check` passes) | `tools/schema/company-0075-print-templates.cjs`, sha256 `7e3073ab5a9083a108a1cf1f906e3d31b5a36dbaf2fcfaec0336693f3f1f5c57` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.PrintTemplates.cs`, sha256 `8b9888d44f783868995907eb7ba14e91c514c55a421d587efa1bf956ce3a2932` |
| Service (inert, unregistered) | `src/backend/Hasm.Infrastructure/PrintTemplates/PrintTemplateService.cs`, sha256 `88b210d906a6c99e31973e875d367d3f57e4eb9fd916ad5e230aabf9ed7daf79` |
| The diff is | purely ADDITIVE: the whole SQL file is new; no existing object is replaced, altered or read for any posting |

## C.2 What it does (impact)
* THREE new tables (template, immutable numbered version, per-document seal), guard and refuse functions and triggers. Nothing is seeded: NO preset template, NO preset code (the code and document type are supplied by the caller and validated by pattern). Purely additive; references no existing table.
* A template (code unique, document type, paper size A4 = 1, A5 = 2, thermal = 3, names, active flag) never changes its code, type or paper size (a different layout is a new template) and is never deleted (deactivate instead). Versions are append-only and contiguously numbered from 1 (PostgreSQL re-checks the number under the template row lock), the body is a JSON object of at most 1,048,576 characters (not bytes) and its sha256 is recomputed and compared by PostgreSQL; a version can be added only to an ACTIVE template. A seal binds ONE document (type, id) to ONE version of an ACTIVE template of that type, once, with the body hash copied and verified: a historic document reproduces its original template even after newer versions (acceptance criterion of 3.26).
* Not in this migration (belongs to the UI track or is undecided): the rendering engine, the designer UI, the structure of the body, barcode and thermal layout, language handling; the seal is written by a later approval/print slice.
* Service (not registered, no endpoint): create, add version, deactivate/reactivate, seal, get, list, and the sealed version of a document (what a reprint uses); audit events 2520 to 2523.

## C.3 Forward-only, rollback, isolation
* The loader refuses DROP, so the migration is **forward-only** (as 0044 to 0066). Undoing it on a company database would need a new, separately authorized migration. Before activation nothing depends on it; the only reversal is not applying it (the file is branch-only until authorized).
* Company isolation: each company is its own PostgreSQL database; the objects live per company database and read only that database. There is no row-level security in company databases, none is claimed. The runtime role gets only the privileges listed in section C.4.
* Never DELETE or TRUNCATE (privilege refused AND triggers refuse, also for the owner role).

## C.4 Runtime privileges (code change in `CompanyRuntimePrivileges.cs`, not SQL)
* `PrintTemplate`: SELECT, INSERT; column UPDATE only on NameAr, NameEn, IsActive, Revision, UpdatedAtUtc (NOT code, type or paper size). `PrintTemplateVersion`, `PrintTemplateSeal`: SELECT, INSERT. No DELETE, TRUNCATE, REFERENCES or TRIGGER.

## C.5 Evidence (executed vs NOT executed), isolated PostgreSQL 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared`
| Check | Result |
|---|---|
| `--check` of `company-0075` and all others | PASS |
| Migration guard | PASS |
| PostgreSQL `PrintTemplateTests` (new class) | **PASS 5/5**: nothing seeded, duplicate code and invalid input refused, inactive template cannot get a version or a seal; versions contiguous with the hash derived by PostgreSQL, invalid JSON bodies refused, gap and forged hash refused, update/delete/truncate refused; 8 concurrent new versions are numbered 1 to 8 without gap or duplicate; a document is sealed once, a second seal is refused, the reprint reproduces version 1 after version 2 exists, document-type mismatch refused; REAL runtime role: create, version, rename allowed; DELETE, TRUNCATE, version edit and code edit denied |
| **NOT RUN** | rendering tests and visual checks (no engine yet); full PostgreSQL suite; hosted CI; independent review; mutation testing |

## C.6 Registry delta (NOT applied; no count edited)
New class: `"PrintTemplateTests": 5`. Header total recomputed by script at merge time. `--check` step for `company-0075` in `backend.yml` needs the owner's workflow instruction.

## C.7 The exact SQL (the whole new file `0075_company_print_templates.sql`)
```sql
-- Migration 0075: print template data model (Phase 3.26 slice a). Forward-only and ADDITIVE: THREE new tables, their guard functions and triggers; no existing object is replaced or modified; nothing is seeded (NO preset template,
-- NO preset code); runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE of the names, the active flag and the revision of a template; never DELETE or TRUNCATE).
-- INERT: no rendering engine and no designer exist, nothing prints from these tables, no document references them yet; they stay empty. The layout body is an opaque JSON object whose structure is defined by the later rendering slice.
-- WHAT IT IS: a template (per document type and paper size A4 = 1, A5 = 2, thermal = 3) with IMMUTABLE contiguously numbered versions (a change is a new version; PostgreSQL derives the number and recomputes the sha256 of the body)
-- and a SEAL per document: the version used when a document was approved or printed, written once and never changed, so a historic document reproduces its original template (acceptance criterion of 3.26).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0075-print-templates.cjs (logical dictionary: CompanySchema.PrintTemplates.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_f5fe0380 (
    c_88ece6ff uuid NOT NULL,
    c_aa774c74 text NOT NULL,
    c_2031be40 text NOT NULL,
    c_b04e6916 smallint NOT NULL,
    c_e14df453 text NULL,
    c_5c449b44 text NULL,
    c_37549580 boolean NOT NULL,
    c_81a45338 bigint NOT NULL,
    c_b4a71837 uuid NOT NULL,
    c_b3bffa1d timestamptz NOT NULL,
    c_28e97be1 timestamptz NOT NULL,
    CONSTRAINT k_db086d2c PRIMARY KEY (c_88ece6ff),
    CONSTRAINT k_55a12ac0 UNIQUE (c_aa774c74),
    CONSTRAINT k_e6dac06c CHECK (c_81a45338 >= 1 AND c_b04e6916 IN (1, 2, 3) AND c_aa774c74 ~ '^[A-Z0-9][A-Z0-9._-]{0,29}$' AND c_2031be40 ~ '^[a-z][a-z0-9_]{0,63}$'
        AND (c_e14df453 IS NOT NULL OR c_5c449b44 IS NOT NULL)
        AND (c_e14df453 IS NULL OR (c_e14df453 = btrim(c_e14df453) AND char_length(c_e14df453) BETWEEN 1 AND 120))
        AND (c_5c449b44 IS NULL OR (c_5c449b44 = btrim(c_5c449b44) AND char_length(c_5c449b44) BETWEEN 1 AND 120)))
);
CREATE INDEX k_1d4c987a ON t_f5fe0380 (c_2031be40);
CREATE FUNCTION f_34f11799() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_81a45338 <> 1 THEN RAISE EXCEPTION 'a print template starts at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_88ece6ff <> OLD.c_88ece6ff OR NEW.c_aa774c74 <> OLD.c_aa774c74 OR NEW.c_2031be40 <> OLD.c_2031be40 OR NEW.c_b04e6916 <> OLD.c_b04e6916
       OR NEW.c_b4a71837 <> OLD.c_b4a71837 OR NEW.c_b3bffa1d <> OLD.c_b3bffa1d THEN
        RAISE EXCEPTION 'the code, document type and paper size of a print template never change (a different layout is a new template)'; END IF;
    IF NEW.c_81a45338 <> OLD.c_81a45338 + 1 THEN RAISE EXCEPTION 'the revision of a print template advances by one'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_316f8246() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print templates are never deleted (deactivate instead)';
END;
$$;
CREATE TRIGGER r_ad302c22 BEFORE INSERT OR UPDATE ON t_f5fe0380 FOR EACH ROW EXECUTE FUNCTION f_34f11799();
CREATE TRIGGER r_85b5a892 BEFORE DELETE ON t_f5fe0380 FOR EACH ROW EXECUTE FUNCTION f_316f8246();
CREATE TRIGGER r_3fcfba50 BEFORE TRUNCATE ON t_f5fe0380 FOR EACH STATEMENT EXECUTE FUNCTION f_316f8246();

CREATE TABLE t_78662cda (
    c_88131840 uuid NOT NULL,
    c_4bf68e6e integer NOT NULL,
    c_7d9fdbcb text NOT NULL,
    c_d2d69a3e char(64) NOT NULL,
    c_cf9ee7c3 uuid NOT NULL,
    c_a23656e6 timestamptz NOT NULL,
    CONSTRAINT k_bbdf3c6d PRIMARY KEY (c_88131840, c_4bf68e6e),
    CONSTRAINT k_d4cc9582 FOREIGN KEY (c_88131840) REFERENCES t_f5fe0380 (c_88ece6ff),
    CONSTRAINT k_99a040ab CHECK (c_4bf68e6e >= 1 AND c_d2d69a3e ~ '^[0-9a-f]{64}$' AND char_length(c_7d9fdbcb) BETWEEN 2 AND 1048576)
);
CREATE FUNCTION f_b5c0a22d() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    active boolean;
    last_version integer;
BEGIN
    -- the template row is the lock that serialises concurrent new versions of ONE template
    SELECT x.c_37549580 INTO active FROM t_f5fe0380 x WHERE x.c_88ece6ff = NEW.c_88131840 FOR NO KEY UPDATE;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'a version is added to an active print template only'; END IF;
    SELECT coalesce(max(y.c_4bf68e6e), 0) INTO last_version FROM t_78662cda y WHERE y.c_88131840 = NEW.c_88131840;
    IF NEW.c_4bf68e6e <> last_version + 1 THEN RAISE EXCEPTION 'print template versions are numbered contiguously from 1'; END IF;
    IF jsonb_typeof(NEW.c_7d9fdbcb::jsonb) <> 'object' THEN RAISE EXCEPTION 'the body of a print template version is a JSON object'; END IF;
    IF NEW.c_d2d69a3e <> encode(sha256(convert_to(NEW.c_7d9fdbcb, 'UTF8')), 'hex') THEN RAISE EXCEPTION 'the body hash of a print template version is derived by the database and does not match'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_acd8ad7c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print template versions are immutable';
END;
$$;
CREATE TRIGGER r_54c3d18b BEFORE INSERT ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_b5c0a22d();
CREATE TRIGGER r_e3e07166 BEFORE UPDATE ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_acd8ad7c();
CREATE TRIGGER r_d0b3cbfc BEFORE DELETE ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_acd8ad7c();
CREATE TRIGGER r_7db26f2c BEFORE TRUNCATE ON t_78662cda FOR EACH STATEMENT EXECUTE FUNCTION f_acd8ad7c();

CREATE TABLE t_daa494ff (
    c_263c67df text NOT NULL,
    c_21fab8cf uuid NOT NULL,
    c_b3d97270 uuid NOT NULL,
    c_8e4a8f51 integer NOT NULL,
    c_20ec2caf char(64) NOT NULL,
    c_4e7f2010 uuid NOT NULL,
    c_fbe58429 timestamptz NOT NULL,
    CONSTRAINT k_98f852e9 PRIMARY KEY (c_263c67df, c_21fab8cf),
    CONSTRAINT k_d6a3ea86 FOREIGN KEY (c_b3d97270, c_8e4a8f51) REFERENCES t_78662cda (c_88131840, c_4bf68e6e),
    CONSTRAINT k_7a555540 CHECK (c_263c67df ~ '^[a-z][a-z0-9_]{0,63}$' AND c_20ec2caf ~ '^[0-9a-f]{64}$')
);
CREATE FUNCTION f_9bb2dd46() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dtype text;
    active boolean;
    sha text;
BEGIN
    SELECT x.c_2031be40, x.c_37549580 INTO dtype, active FROM t_f5fe0380 x WHERE x.c_88ece6ff = NEW.c_b3d97270;
    IF dtype IS DISTINCT FROM NEW.c_263c67df THEN RAISE EXCEPTION 'the template is not a template of this document type'; END IF;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'an inactive print template cannot be sealed onto a document'; END IF;
    SELECT y.c_d2d69a3e INTO sha FROM t_78662cda y WHERE y.c_88131840 = NEW.c_b3d97270 AND y.c_4bf68e6e = NEW.c_8e4a8f51;
    IF sha IS DISTINCT FROM NEW.c_20ec2caf THEN RAISE EXCEPTION 'the sealed body hash differs from the version'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_df522baa() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'the print template seal of a document is written once and never changes';
END;
$$;
CREATE TRIGGER r_63009eb5 BEFORE INSERT ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_9bb2dd46();
CREATE TRIGGER r_18599031 BEFORE UPDATE ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_df522baa();
CREATE TRIGGER r_e0cdc0d7 BEFORE DELETE ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_df522baa();
CREATE TRIGGER r_87251aff BEFORE TRUNCATE ON t_daa494ff FOR EACH STATEMENT EXECUTE FUNCTION f_df522baa();
```

---

# Common: evidence summary, pins, open questions, limits

## T.1 Combined evidence (executed)
* Head of this document's commit base: `c9fd8aa3`. PostgreSQL on the isolated 5433 cluster, scratch numbers 0067 to 0069 for the three files (byte-identical body): the three classes together **27/27 passed** after review round 1 (8 + 14 + 5; first round 24/24) (`scripts/test-pg/run-oneshot.sh --force-shared --build --filter ...`; a SUBSET run, exit 4 by design, never a verification of the full suite).
* Unit project `Hasm.Infrastructure.Tests` with the scratch numbering: 3541 passed, **3 failed, all expected pin fallout** (see T.2). The pure-domain B6 tests (8) are inside the 3541. Review round 1 (record `docs/review-records/B6-drafts-local-review.md` on `origin/docs/review-b6`): M-1 (void under REPEATABLE READ), M-2 (key encoding), M-3 (owner question B-Q1 plus reporting), M-4 (counts), M-5 (three mutation survivors), L-1 to L-5 are addressed; the three mutation tests were run by the author as removal mutants (see T.1b).

## T.1b Removal mutations run by the author (scratch numbering, each mutant must be KILLED by a test)
See the result line appended by the author below.

## T.2 Pinned tests and registry that need reconciliation at merge (NOT edited on this branch, deliberately)
The committed files are 0073 to 0075 with a gap after 0066 (loader contiguity), so this branch cannot be a green company migration set; editing pins here would only create conflicts with the other queued migration branches. At merge time, in merge order:
1. `CompanySchemaTests.System_and_company_migration_sets_are_separate`: the expected company version list gains the three final numbers.
2. `ConfigurationSchemaContractTests.Company_migrations_create_only_the_approved_tables_until_financial_probes_exist`: the approved table list gains 8 tables (`RecurringRun`, `BankStatementImport`, `BankStatementLine`, `BankReconciliationSession`, `BankMatch`, `PrintTemplate`, `PrintTemplateVersion`, `PrintTemplateSeal`).
3. `TrackingLedgerSchemaDerivationTests.The_runtime_catalog_grants_the_gate_select_only_and_exactly_the_planned_column_limited_updates`: the expected number of column-limited update entries goes from 3 to 7 (four new entries).
4. The PostgreSQL pinned journal counts (`66L` in 12 places of `BranchTests`, `ChartTests`, `CompanyConfigurationTests`, `CompanyProvisioningTests`, `CompanyRuntimeIsolationTests`, `CompanyRuntimeTests`, `FiscalTests`, `WarehouseTests`) rise by 3 plus whatever merges before.
5. `.github/workflows/backend.yml`: registry lines for the three classes (8, 14, 5; +27 in the header total, by script) under standing authorization DP-02 after independent review, and three generator `--check` steps (workflow edit: owner instruction required).

## T.3 Open owner questions (not answered, nothing invented; affected parts stay unimplemented or fail closed)
* **B-Q1 (deduplication across files, 3.20)**: PostgreSQL treats two lines of one account with the same date, amount, currency, reference, external id and occurrence index as ONE line, also when they come from different statement files. A genuine second transaction that is identical in all these fields and arrives in a later, non-overlapping file therefore is NOT created. Fail-safe in the draft: it is never dropped silently: the import result lists the positions of every skipped line (`SkippedLineNos`) so the caller must show them for review. Which rule is right is a business decision NOT taken here. Options: (a) dedupe within the overlapping date range only; (b) include the statement file sequence/balance in the key; (c) manual review of every skipped line (the draft's default). Until decided, the draft keeps the content key plus the reporting.
* **B-Q2**: may a bank account have several open reconciliation sessions at the same time (the draft allows it)? Also: lines of a reversed journal entry cannot be matched (status 5) and existing matches on them stay active: report, auto-void or block?
* 3.20(c): bank file formats and parsers; matching tolerances; separate adjustment documents for fees and differences and their approval; reconciliation approval and separation of duties on close. Recorded; NOT implemented. Also: whether a match of a later reversed journal entry must be auto-voided or reported.
* 3.21: the template model and its permissions; conditional auto approval and posting (AR-34); alerts; catch-up bound.
* 3.22(a): the inter-branch clearing account mapping per company and its approver (AR-35) stays an owner question; nothing for it is in these packages.
* 3.26: body structure, rendering engine, designer: UI track (Codex); whether a seal is written at approval or at first print.

## T.4 Limitations and NOT VERIFIED
* No independent review has been performed (this branch is local drafting; the Class B gate needs an independent full-diff review before the owner is asked).
* Not measured under load; no mutation testing of the new tests; no frontend, Tauri or hosted-CI evidence; no full PostgreSQL suite.
* The services have no authorization layer, no endpoint and no dependency-injection registration by design (activation is a later, separately reviewed slice that also needs permission codes and system-database role grants).
* New audit event types 2500 to 2503, 2510 to 2514 and 2520 to 2523 were chosen as the next free ranges after 2403 in the repository; allocate or move them in the register at merge time.

Result (author, scratch numbers 0067 to 0069, `run-isolated.sh`): with the baseline all 27 tests pass; with FOUR removal mutants applied at once (0073 retry attempt + 1 check, 0075 version contiguity check, 0075 seal body-hash check, 0074 READ COMMITTED refusal on the void path and on session close) exactly four tests fail, one per mutant: `PostgreSQL_refuses_a_forged_row...` (retry), `Versions_are_immutable_contiguous...` (contiguity, valid hash with a gap), `A_document_is_sealed_once...` (forged seal hash), `A_match_cannot_be_voided_or_a_session_closed_from_a_stale_snapshot...` (REPEATABLE READ and SERIALIZABLE). The reviewer's other mutants (document uniqueness, ledger over-match, posted, closed-session void, direction) were killed in the review run.
