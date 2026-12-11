# Phase 3.20 / 3.21 / 3.26 (B6 drafts): Class B migration authorization packages (company migrations 0073, 0074, 0075 PROVISIONAL)

Status: **PACKAGES FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL OF EACH MIGRATION (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/b6-drafts-local` (based on `origin/batch/inert-backend-1` `8c543851`, which holds the pure `StatementMatcher`, `RecurrenceSchedule` and `ClearingBalanceReport`). The three migration files exist ONLY on this branch; they must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes the exact diff of EACH. No PR is open. **0074 was REDESIGNED on 2026-12-11 (revision 2) under the owner policy for bank import and reconciliation; its first draft hash is void and the new hash is in Package B.1; 0073 and 0075 are unchanged.** Nothing is activated: no service is registered in dependency injection, no endpoint, no permission code, no preset template, no preset code, no posting.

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
* Service (not registered, no endpoint): claim (rule and cycle date validated with the pure `RecurrenceSchedule`, a cycle that is not yet due is refused), complete, fail, retry, get, list; every change commits with one authenticated audit event (2700 to 2703); a duplicate claim writes nothing.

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

# Package B: 3.20(a) bank reconciliation: statement imports, lines with evidence-based classification and manual review, one open session per account, matches, reversal flags (company migration 0074, REDESIGNED, revision 5)

> **REVISION 5 (2026-12-11), after the delta review of revision 4 (`docs/review-records/3.20-0074-rev4-review.md` on `origin/docs/review-3.20-0074-rev4`, approve with Lows L-1 to L-3, all closed here).** Four earlier 0074 hashes are VOID and NOT authorized: revision 4 `755eaf117f3f29428e628b85e2aea726a6b10800df7c9c3990fd52e5870a5af9`, revision 3 `c736044e7d0d315285afe826c0f678794e9976163e6b05713bfe8c146c5ab8da`, revision 2 `883c1b42044100ea6a655e4d8bd6b0da77042271d7ea21050e9ffa64de260f1c` and revision 1 `322d484479fbb69a2b03beadceb3e6927ec020251720e483bb9eab60be80e167`. Any authorization for those hashes does not apply. 0073 and 0075 are unchanged byte for byte (sha256 `9732882e17d7e2bbf8559babc531ab959b164f9bec484add4e129b3b3c1b8193` and `2b39056267cc32b2a2d323f88aa5c9087336f63eb6a84aa893c5044a1e899b41`, verified with `sha256sum`).
>
> **Revision 4 Lows and how revision 5 answers them.** L-1 (SQL): the independent reviewer also cannot be a user who VOIDED a match of the session (`VoidedBy`), besides the opener and the matchers; test Q1. L-2 (tests): a test where the matcher is a different user than the opener (so the matcher exclusion is not masked by the opener rule) and a test that a close cannot replace or alter the recorded reviewer or the review time (probe Q4); both mutants are killed. L-3 (parser): a `statement_no` column that is filled in some rows and blank in others refuses the whole file (the statement number is ONE value for the whole file); test.
>
> **REVISION 4 (2026-12-11), kept for the record, after the independent re-review of revision 3 (`docs/review-records/3.20-0074-rev3-review.md` on `origin/docs/review-3.20-0074-rev3`, request changes: M-1 to M-4, L-1 to L-4).** Three earlier 0074 hashes are VOID and NOT authorized: revision 1 `322d484479fbb69a2b03beadceb3e6927ec020251720e483bb9eab60be80e167`, revision 2 `883c1b42044100ea6a655e4d8bd6b0da77042271d7ea21050e9ffa64de260f1c` and revision 3 `c736044e7d0d315285afe826c0f678794e9976163e6b05713bfe8c146c5ab8da`. Any authorization for those hashes does not apply. 0073 and 0075 are unchanged byte for byte (sha256 `9732882e17d7e2bbf8559babc531ab959b164f9bec484add4e129b3b3c1b8193` and `2b39056267cc32b2a2d323f88aa5c9087336f63eb6a84aa893c5044a1e899b41`, verified with `sha256sum`).
>
> **Revision 3 findings and how revision 4 answers them.** M-1: contradicting evidence from ANY earlier line now takes precedence over a duplicate verdict from another line (the line is held, basis 9; probe P1 is a permanent test). M-2: the close trigger refuses a closer who acknowledged a reversal flag of a match of THIS session (also a flag acknowledged while the session was open; probe P2 is a permanent test). M-3: the independent review is now a REAL, separate step: the reviewer performs their own action (`ReviewSessionAsync`) that records `ReviewedBy`/`ReviewedAtUtc` and moves the revision while the session stays open; the session must be close-ready; the reviewer cannot be the opener or a matcher of the session; a reviewed session accepts no further match or void; the later close requires the existing review and a closer other than the reviewer and other than any acknowledger of its flags; a close that names a reviewer in the same update is refused (probe P3 is a permanent test). The header and B.0 now claim only what PostgreSQL proves (different ids written in separate, ordered steps) and the binding activation conditions of B.8 say what it cannot prove. M-4: the original record text is MANDATORY (`NOT NULL`, 1 to 4000 characters in PostgreSQL; the service refuses a line without it; the parser refuses the whole file when a record exceeds the limit instead of dropping it; probes P4 and P5 are permanent tests). L-1: the parser refuses malformed quoting (characters after a closing quote, a quote inside an unquoted field; probe P6). L-2: the statement number is taken only from the source file (optional canonical column `statement_no`, one value per file), otherwise null, so basis 5 is never used on a typed-in number. L-3: `CanonicalCsvParser.ParseBytes` decodes strictly (invalid UTF-8 refuses the file) and returns the hash of exactly the parsed bytes; passing it as the file hash is a binding activation condition (B.8). L-4: two tests kill the previously surviving mutants (candidate filter `disposition IN (1, 3)`, and the accepted-first ordering of the related line, eight chances against a random tie-break).
>
> **Earlier history (revisions 2 and 3, kept for the record).** Revision 2 answered the first independent review (`docs/review-records/3.20-0074-rev2-review.md`, H-1: READ COMMITTED guard of the classification; M-1; M-2: concurrency tests; M-3: audit codes; L-1 to L-5) and revision 3 folded in the owner policy for 3.20(c): canonical CSV (implemented as the pure `CanonicalCsvParser`) and XLSX (same column contract; NOT implemented here, needs a reviewed library) first; MT940 and CAMT.053 only later as independently reviewed, versioned adapters where reliable specifications and fixtures exist; required fields bank account scope, date, signed amount, currency; bank transaction id, value date, reference, statement sequence and running balance preserved only where reliably given and never invented; unsupported or ambiguous input refused as a whole; original source evidence kept (import: source format, parser version, file hash; line: original record text); deduplication only on reliable identity or reviewed statement evidence, ambiguous identical records go to durable manual review; monetary tolerance ZERO at currency precision (there is no tolerance anywhere; the pure matcher's date window only generates SUGGESTIONS and amounts must be equal); NO automatic write-off or adjustment journal (adjustments belong to the normal authorized document workflows with mapped accounts and independent approval); an independent reviewer is required before a reconciliation is finally closed; a closed reconciliation is immutable. Audit codes of the batch are 2700 to 2703 (recurring run), 2710 to 2719 and 2730 (bank), 2720 to 2723 (print templates), outside the sales block 2500-2599 and the cheque codes.

## B.0 Owner policy and where PostgreSQL enforces it
| Owner policy (bank import and reconciliation) | Enforcement in migration 0074 (revision 4) |
|---|---|
| Never silently discard potentially distinct bank transactions merely because visible values match | NO line is ever skipped or dropped: the old duplicate key, `ON CONFLICT DO NOTHING`, occurrence index and skipped-line list are gone. Every supplied line is stored, append-only. Identical lines inside ONE file are both accepted (two rows of the same statement). |
| Prefer stable bank transaction identifiers | `ExternalId` (the bank's transaction id) is judged FIRST by the line guard under the per-account lock: same id and same date, amount, currency = recognised duplicate (basis 4); same id with other values = held for review (basis 7); a new id never collides with a different id even when all visible values match (distinct, basis 2). Backstop: unique partial index on (account, ExternalId) for accepted lines. |
| Reliable statement sequence or balance evidence | Next in order: equal statement number plus sequence (basis 5, duplicate, unless a known balance contradicts it), equal running balance (basis 6, duplicate), different known balances (basis 3, DISTINCT, decisive). Position and balance that contradict each other are held (basis 9), and a contradiction from ANY earlier line takes precedence over a duplicate verdict from another. The statement number is taken only from the source file; the original record text of every line is mandatory. |
| Ambiguous matches go to manual review with durable audit evidence | Same visible values as a line of an EARLIER import and no decisive evidence = held for review (disposition 3, basis 8). PostgreSQL derives disposition, basis and the related line (the caller cannot choose: any supplied value is overwritten). A held line cannot be matched until a reviewer records an append-only decision in `BankLineReview` (1 = distinct transaction, 2 = duplicate; one final decision per line; note 1 to 500 characters; PostgreSQL refuses a decision on a line that is not held). Durable evidence: the line row itself (disposition, basis, related line), the decision row, and one audit event per held line (2515), per recognised duplicate (2516) and per decision (2517). A recognised duplicate is kept and can never be matched. |
| One open reconciliation session per bank account (Release 1) | Unique partial index on (bank account) where Status = open, plus the per-account row lock on insert (concurrent opens: exactly one succeeds, the others get a clear refusal `session_already_open`). Another bank account has its own open session. A new session opens only after the previous is closed. |
| Independent review before final closure (owner policy 3.20(c)) | Two recorded steps in separate actions (migration comment and B.8): REVIEW (`ReviewedBy`/`ReviewedAtUtc`, revision +1, session stays open) by a user id that is not the opener and not a matcher or voider of a match of the session, only when the session is close-ready, after which it accepts no match or void; then CLOSE (revision +1) which requires the existing review, by a closer other than the reviewer who did not acknowledge a flag of the session. CHECK and trigger; a closed session never changes. PostgreSQL proves different ids in separate ordered steps; it does NOT prove that an id belongs to an authenticated, authorized person (binding activation condition B.8). Zero tolerance, no write-off: the SQL has no tolerance, no adjustment table and no journal write. |
| Importer cannot decide its own held line (D-572) | The decision guard refuses a decider who imported the statement of the line. |
| Never silently mutate closed reconciliations after reversals | A closed session, its matches and its lines stay byte for byte unchanged (existing triggers: close once, void only in an open session). When the journal entry of a matched ledger line is later reversed (status 5), `BankMatchFlag` records it durably (PostgreSQL accepts a flag only for an ACTIVE match whose ledger line was reversed; audit 2518); the flag is acknowledged once, with a note and the reviewer (audit 2519), never auto-voided and never edited into the closed session. The acknowledger cannot be the closer of the session of the match (guard), and an UNACKNOWLEDGED flag of an active match blocks CLOSING the next session of the bank account (opening is never blocked; a voided match needs no acknowledgement). The reversal scan runs inside the service close and by an explicit call; it only reports (flags), it never voids. The session trigger also refuses a close while an active match of the session rests on a reversed ledger line that has no flag yet (race with the scan). New matches on reversed lines stay refused (only status 4 can be matched). |

## B.1 Identity of the diff
| Item | Value |
|---|---|
| Number | **0074** (unchanged; provisional, scratch run number for the evidence: 0068) |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0074_company_bank_reconciliation.sql` (402 lines, 33019 bytes) |
| sha256 of the SQL file (NEW, revision 5; from `sha256sum`) | `730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b` |
| Superseded, VOID (not authorized) | revision 4 `755eaf117f3f29428e628b85e2aea726a6b10800df7c9c3990fd52e5870a5af9`; revision 3 `c736044e7d0d315285afe826c0f678794e9976163e6b05713bfe8c146c5ab8da`; revision 2 `883c1b42044100ea6a655e4d8bd6b0da77042271d7ea21050e9ffa64de260f1c`; revision 1 `322d484479fbb69a2b03beadceb3e6927ec020251720e483bb9eab60be80e167` |
| Generator (single source, `--write` / `--check`; `--check` passes) | `tools/schema/company-0074-bank-reconciliation.cjs`, sha256 `73cb2a4e9c902cfe7006ef9dfbd0168b7cb448d4559246c5d462853d7ea4edbe` |
| Shared generator engine (unchanged) | `tools/schema/lib-b6-generator.cjs`, sha256 `fe9c5a85ee89ed9fb8d0415eaa8663b4ed0845dd91969de91d395c396b01dc39` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.BankReconciliation.cs`, sha256 `c665b89f2347d12a361b26f61787aad4fd435b1964a8f6bc7cb3910416862a3c` |
| Service (inert, unregistered) | `src/backend/Hasm.Infrastructure/BankReconciliation/BankReconciliationService.cs`, sha256 `17708c02077a0be871e419a25e4e54d664e7b246ca8eea8907fa9db45dbee94c` |
| Canonical CSV parser (pure, no I/O) | `src/backend/Hasm.Infrastructure/BankReconciliation/CanonicalCsvParser.cs`, sha256 `d52e1d4d820afe4c4f831aa5f1f16e56260e7bc06b416bc7dec01edd583af640` |
| The diff is | purely ADDITIVE: the whole SQL file is new; no existing object is replaced, altered or read for any posting; no trigger is added to an existing table |

## B.2 What it does (impact)
* SIX new tables (revision 3 adds columns, no table) (statement import, statement line, line review decision, reconciliation session, match, match reversal flag), their guard and refuse functions, the new indexes and triggers. It REFERENCES (foreign keys, reads) the existing cash account, journal line and journal entry tables; it modifies none of them. Nothing is seeded, nothing posts.
* Imports are unique by (bank account, file sha256): the same file bytes are refused loudly (no line is lost: the first import already holds them). An import may carry a statement number (1 to 50 characters). Lines are append-only, in the currency of the bank account (PostgreSQL), with optional bank transaction identifier, statement sequence and running balance. PostgreSQL classifies each line under a per-bank-account row lock (the cash account row FOR NO KEY UPDATE, so concurrent imports of one account are serialised and each sees every earlier line): see B.0 and the comment block of the SQL. The classification evidence is stored with the line (`Disposition` 1 accepted / 2 recognised duplicate / 3 held; `Basis` 1 to 9; `RelatedLineId`).
* A match links an ACCEPTED statement line (or a held line a reviewer accepted as distinct) to a POSTED ledger line (journal entry status 4) on the general-ledger account the bank account is bound to, in the statement currency and the same direction, with a positive amount, under the per-account row lock (READ COMMITTED only). Recognised duplicates and undecided or rejected held lines are refused (`statement_line_duplicate`, `statement_line_in_review`). The sum of the ACTIVE matches of a statement line never exceeds its amount and the sum of the ACTIVE matches of a ledger line never exceeds its own amount (partial and one-to-many matches exact, differences never written off). A match is never deleted: it is voided while its session is open.
* Reversal flags (`BankMatchFlag`, one per match): see B.0. Service `RecordReversalFlagsAsync` is idempotent (a call with nothing to flag is not a mutation and writes no audit event); acknowledgement is a revision-free one-way transition (open to acknowledged) by column-limited UPDATE.
* Lock order: match, void, close, session insert, line insert and flag insert take FOR NO KEY UPDATE on the one cash account row of the bank account; every journal-line insert on the bound ledger account takes FOR SHARE on it (migration 0064); by inspection no deadlock cycle, but a transaction matching on two bank accounts against a two-account draft could deadlock (detected and retryable). Imports hold the account row lock for the duration of the import transaction (up to 10000 lines): contention NOT measured.
* Not in this migration (NOT invented, owner questions): tolerances, bank file formats and parsers (the service takes already-parsed lines; statement number, sequence and running balance are optional inputs a parser may supply), separate adjustment documents for fees and differences and the approval of a reconciliation (3.20(c)), separation of duties between importer, reviewer and closer. What the later slice does with a reversed original (the reversal line becomes a normal candidate of the next session) is a report slice.
* Service (not registered, no endpoint; audit events 2710 to 2719 and 2730): import (validated; every line stored; outcome per line; source format and parser version recorded), `DecideLineAsync`, `LinesInReviewAsync`, open and close a session, match, void, `RecordReversalFlagsAsync`, `AcknowledgeReversalAsync`, `ListFlagsAsync`, and two readers that feed the pure `StatementMatcher` (the statement reader returns only matchable lines); `ReviewSessionAsync` (the independent review step, scan first) and `CloseSessionAsync` (needs the review, another user, scan first).

## B.3 Forward-only, rollback, isolation
* The loader refuses DROP, so the migration is **forward-only** (as 0044 to 0066). Undoing it on a company database would need a new, separately authorized migration. Before activation nothing depends on it; the only reversal is not applying it (the file is branch-only until authorized).
* Company isolation: each company is its own PostgreSQL database; the objects live per company database and read only that database. There is no row-level security in company databases, none is claimed. The runtime role gets only the privileges listed in section B.4.
* Never DELETE or TRUNCATE (privilege refused AND triggers refuse, also for the owner role).

## B.4 Runtime privileges (code change in `CompanyRuntimePrivileges.cs`, not SQL)
* `BankStatementImport`, `BankStatementLine`, `BankLineReview`: SELECT, INSERT. `BankReconciliationSession`: SELECT, INSERT; column UPDATE only on Status, ClosedBy, ClosedAtUtc, ReviewedBy, ReviewedAtUtc, Revision. `BankMatch`: SELECT, INSERT; column UPDATE only on VoidedBy, VoidedAtUtc. `BankMatchFlag`: SELECT, INSERT; column UPDATE only on Status, ReviewedBy, ReviewedAtUtc, ReviewNote. No DELETE, TRUNCATE, REFERENCES or TRIGGER. The guards lock the cash account row, which needs the UPDATE privilege the runtime role already holds on that table.

## B.5 Evidence (executed vs NOT executed), isolated PostgreSQL cluster via `scripts/test-pg/run-isolated.sh` (scratch numbers 0067 to 0069 in a throwaway worktree, SQL body byte-identical to the committed 0074 except the header number, verified with `diff`)
| Check | Result |
|---|---|
| `--check` of `company-0074` and every `tools/schema/company-00*.cjs` | PASS |
| PostgreSQL bank class and pure parser class (`BankReconciliationTests` 40, `CanonicalCsvParserTests` 25) | **PASS** together with the other B6 classes: 78/78 (`RecurringRunLedgerTests` 8, `BankReconciliationTests` 40, `PrintTemplateTests` 5, `CanonicalCsvParserTests` 25 pure cases). New in revision 5: the voider exclusion, the matcher-without-opener test, the close-cannot-alter-the-reviewer test (reviewer id and review time), mixed filled/blank `statement_no` refusals. |
| Removal mutants (author) | Three new removal mutants applied at once to the scratch SQL (voider exclusion, matcher exclusion (both removed from the independence check), the guard that a close never changes the recorded review): exactly the three tests written for them failed (voider, matcher, replace-reviewer), 37 of 40 passed. The mutants of revisions 2 to 4 are unchanged and were not re-applied in this run. Baseline restored afterwards (78/78). |
| **NOT RUN** | full PostgreSQL suite, unit project (pins: see T.2, expected fallout only), hosted CI, independent review of THIS revision (a short delta review follows), matches and imports under load, XLSX, MT940 and CAMT.053 (not implemented) |

## B.6 Registry delta (NOT applied, no count edited)
`"BankReconciliationTests"`: 14 becomes **40**, new class `"CanonicalCsvParserTests": 25` (pure test, no PostgreSQL). Header total recomputed by script at merge time (the B6 classes together: 8 + 40 + 5 + 25 = 78). `--check` step for `company-0074` in `backend.yml` needs the owner's workflow instruction.

## B.7 The exact SQL (the whole new file `0074_company_bank_reconciliation.sql`, sha256 above)
```sql
-- Migration 0074: bank reconciliation (Phase 3.20 slice a). Forward-only and ADDITIVE: SIX new tables, their guard functions, indexes and triggers, no existing object is replaced or modified, nothing is seeded, runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE only on the close columns of a session, the void columns of a match and the acknowledgement columns of a reversal flag, never DELETE or TRUNCATE).
-- INERT: nothing imports a statement, opens a session or writes a match in production, and NOTHING POSTS: a match is a link between a statement line and an existing POSTED ledger line of the bank account's bound general-ledger
-- account, differences, fees and adjustments are NOT written off here (separate approved documents are an open owner question, ARQ, tolerances and bank file formats are open as well, so none is encoded).
-- OWNER POLICY (2026-12-11), enforced by PostgreSQL as far as a database can: (0) the source of every import is recorded (format 1 CSV, 2 XLSX, 3 MT940, 4 CAMT.053, parser version, file hash) and the ORIGINAL RECORD TEXT of every line is mandatory, tolerance is ZERO (a match is an exact amount at currency precision,
-- nothing is ever written off or adjusted here). (1) NO statement line is ever discarded because its visible values match another line: every supplied line is stored. PostgreSQL itself classifies each new line (the caller cannot choose): ACCEPTED (1), recognised DUPLICATE (2, with the earlier line it repeats)
-- or HELD FOR REVIEW (3, with the line it resembles) from, in order of preference, the stable bank transaction identifier (same account), the statement number plus sequence of the line within it, and the running balance after the line (descriptions are compared trimmed, case-folded and whitespace-normalised,
-- a different balance proves another transaction only when the statement position also differs, contradicting evidence from ANY earlier line holds the line), a line whose visible values match an earlier line of ANOTHER import without decisive evidence is held for MANUAL REVIEW: it cannot be matched until a reviewer
-- records a durable, append-only decision (accept as a distinct transaction, or reject as a duplicate) with a note, by a user other than the importer. (2) ONE open reconciliation session per bank account (Release 1, a unique partial index). (3) A reconciliation is finished in TWO recorded steps: a REVIEW by a user id that is
-- not the opener and not a matcher or voider of the session, only when the session is close-ready (it then accepts no further match or void), and a CLOSE by a user id other than the reviewer who has not acknowledged a reversal flag of it, a closed session and its matches NEVER change. PostgreSQL proves that these are different ids
-- written in separate recorded steps in this order, it can NOT authenticate who a user id really is nor prove that the user holds a permission: the activation slice must bind each id to the authenticated principal and its permission (binding activation condition). (4) When a matched ledger line is later reversed (journal entry status 5), a durable flag records it
-- for acknowledgement (never an automatic void, never a silent edit, acknowledgement by a user other than the closer of the session), a session cannot be reviewed or closed while an active match rests on a reversed ledger line that has no flag, and no session of a bank account can be closed while the account holds an
-- unacknowledged reversal flag of an active match (opening a session is never blocked).
-- WHAT IT IS: (1) statement imports of ONE bank account, unique by file hash (the same file bytes are refused loudly, no line is lost), with an optional statement number, (2) their lines, append-only, in the currency of the bank account, with an
-- optional bank transaction identifier, statement sequence and running balance, (3) review decisions of held lines, (4) reconciliation sessions (open, then closed, forever), (5) matches: statement line to ledger line with a positive matched amount.
-- PostgreSQL judges every match under a per-bank-account row lock (the cash account row, FOR NO KEY UPDATE, READ COMMITTED only): the session is open and belongs to the bank account, the statement line is accepted (or a held line accepted by review), the ledger line is POSTED,
-- on the account the bank account is bound to, in the statement currency and of the same direction as the statement line, the sum of the ACTIVE matches of a statement line never exceeds its amount and the sum of the ACTIVE matches of a ledger line
-- never exceeds its own amount (partial and one-to-many matches are therefore exact and visible). A match is never deleted: it is voided (who, when) while its session is open, which frees its amount, (6) reversal flags.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0074-bank-reconciliation.cjs (logical dictionary: CompanySchema.BankReconciliation.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_8706be74 (
    c_d958ac9d uuid NOT NULL,
    c_28cad2c9 uuid NOT NULL,
    c_40385018 char(64) NOT NULL,
    c_dd5482ca text NULL,
    c_ef55fd1c smallint NOT NULL,
    c_caed2f40 text NOT NULL,
    c_6332624e integer NOT NULL,
    c_f58763ea uuid NOT NULL,
    c_063acba0 timestamptz NOT NULL,
    CONSTRAINT k_a0712c6c PRIMARY KEY (c_d958ac9d),
    CONSTRAINT k_40ce0611 FOREIGN KEY (c_28cad2c9) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_92895034 UNIQUE (c_28cad2c9, c_40385018),
    CONSTRAINT k_0bd84d44 UNIQUE (c_d958ac9d, c_28cad2c9),
    CONSTRAINT k_0f30f139 CHECK (c_40385018 ~ '^[0-9a-f]{64}$' AND c_6332624e > 0 AND c_ef55fd1c IN (1, 2, 3, 4) AND c_caed2f40 = btrim(c_caed2f40) AND char_length(c_caed2f40) BETWEEN 1 AND 30
        AND (c_dd5482ca IS NULL OR (c_dd5482ca = btrim(c_dd5482ca) AND char_length(c_dd5482ca) BETWEEN 1 AND 50)))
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

-- Disposition: 1 accepted, 2 recognised duplicate (RelatedLineId = the earlier line it repeats), 3 held for manual review (RelatedLineId = the line it resembles). Disposition and Basis are DERIVED BY POSTGRESQL (whatever the caller supplies is overwritten).
-- Basis: 1 new (no candidate), 2 distinct by bank identifier, 3 distinct by running balance AND statement position (both known, both differ), 4 duplicate by bank identifier, 5 duplicate by statement position, 6 duplicate by running balance,
--        7 review: bank identifier reused with other values, 8 review: same visible values and no decisive evidence, 9 review: position and balance evidence contradict (same position with another balance, or the same balance at another position of the same statement).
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
    c_15adec0a integer NULL,
    c_3f25c937 numeric(20,4) NULL,
    c_6ab7432e text NOT NULL,
    c_40a8737c smallint NOT NULL,
    c_72b53edc smallint NOT NULL,
    c_9b64db35 uuid NULL,
    CONSTRAINT k_545642e3 PRIMARY KEY (c_25e8f33e),
    CONSTRAINT k_b9a74862 FOREIGN KEY (c_46ed1fcf, c_e0577897) REFERENCES t_8706be74 (c_d958ac9d, c_28cad2c9),
    CONSTRAINT k_94c42318 UNIQUE (c_46ed1fcf, c_3c52b00d),
    CONSTRAINT k_62d9c002 UNIQUE (c_25e8f33e, c_e0577897),
    CONSTRAINT k_68b1e64e FOREIGN KEY (c_9b64db35, c_e0577897) REFERENCES t_cf25c8cf (c_25e8f33e, c_e0577897),
    CONSTRAINT k_e6eed21f CHECK (c_3c52b00d > 0 AND c_d171e60d <> 0 AND c_51fd83e1 ~ '^[A-Z]{3}$' AND (c_15adec0a IS NULL OR c_15adec0a >= 1) AND char_length(c_6ab7432e) BETWEEN 1 AND 4000
        AND ((c_40a8737c = 1 AND c_72b53edc IN (1, 2, 3) AND c_9b64db35 IS NULL)
          OR (c_40a8737c = 2 AND c_72b53edc IN (4, 5, 6) AND c_9b64db35 IS NOT NULL)
          OR (c_40a8737c = 3 AND c_72b53edc IN (7, 8, 9) AND c_9b64db35 IS NOT NULL))
        AND (c_005a5432 IS NULL OR (c_005a5432 = btrim(c_005a5432) AND char_length(c_005a5432) BETWEEN 1 AND 200))
        AND (c_c3908425 IS NULL OR (c_c3908425 = btrim(c_c3908425) AND char_length(c_c3908425) BETWEEN 1 AND 200)))
);
-- backstop of the identifier rule: one ACCEPTED line per bank transaction identifier and bank account (a held line is not accepted until a reviewer decides)
CREATE UNIQUE INDEX k_8f44acb1 ON t_cf25c8cf (c_e0577897, c_c3908425) WHERE c_c3908425 IS NOT NULL AND c_40a8737c = 1;
CREATE INDEX k_cf5afc54 ON t_cf25c8cf (c_e0577897, c_c3908425) WHERE c_c3908425 IS NOT NULL;   -- the identifier lookup of the classification reads held and duplicate lines too
CREATE INDEX k_5241c279 ON t_cf25c8cf (c_e0577897, c_aaaeba54, c_d171e60d);
CREATE FUNCTION f_fa9d40fa() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v_cur text;
    v_stmt text;
    v_prior uuid;
    c record;
    v_ncand integer := 0;
    v_ref text;
    v_pos boolean;
    v_posdiff boolean;
    v_samestmt_diffseq boolean;
    v_known boolean;
    v_equal boolean;
    v_dup uuid;
    v_dup_basis smallint;
    v_conflict uuid;
    v_none uuid;
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank statement lines are classified under READ COMMITTED only'; END IF;   -- a stale snapshot would miss lines committed by a concurrent import
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_e0577897 FOR NO KEY UPDATE;   -- imports of one bank account are serialised: the classification below sees every earlier line
    SELECT btrim(a.c_844ff4fc) INTO v_cur FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_e0577897;
    IF v_cur IS DISTINCT FROM btrim(NEW.c_51fd83e1) THEN RAISE EXCEPTION 'a statement line is in the currency of its bank account'; END IF;
    SELECT x.c_dd5482ca INTO v_stmt FROM t_8706be74 x WHERE x.c_d958ac9d = NEW.c_46ed1fcf;
    NEW.c_9b64db35 := NULL;
    v_ref := CASE WHEN NEW.c_005a5432 IS NULL THEN NULL ELSE lower(regexp_replace(btrim(NEW.c_005a5432), '[[:space:]]+', ' ', 'g')) END;   -- descriptions are compared trimmed, case-folded and whitespace-normalised
    -- 1. the stable bank transaction identifier decides first (equal identifier AND equal date, amount and currency: the same transaction; equal identifier with other values: an anomaly for a human)
    IF NEW.c_c3908425 IS NOT NULL THEN
        SELECT x.c_25e8f33e INTO v_prior FROM t_cf25c8cf x JOIN t_8706be74 i ON i.c_d958ac9d = x.c_46ed1fcf
         WHERE x.c_e0577897 = NEW.c_e0577897 AND x.c_c3908425 = NEW.c_c3908425 AND x.c_aaaeba54 = NEW.c_aaaeba54 AND x.c_d171e60d = NEW.c_d171e60d
           AND btrim(x.c_51fd83e1) = btrim(NEW.c_51fd83e1) ORDER BY (x.c_40a8737c = 1) DESC, i.c_063acba0, x.c_3c52b00d, x.c_25e8f33e LIMIT 1;
        IF v_prior IS NOT NULL THEN NEW.c_40a8737c := 2; NEW.c_72b53edc := 4; NEW.c_9b64db35 := v_prior; RETURN NEW; END IF;
        SELECT x.c_25e8f33e INTO v_prior FROM t_cf25c8cf x JOIN t_8706be74 i ON i.c_d958ac9d = x.c_46ed1fcf
         WHERE x.c_e0577897 = NEW.c_e0577897 AND x.c_c3908425 = NEW.c_c3908425 ORDER BY (x.c_40a8737c = 1) DESC, i.c_063acba0, x.c_3c52b00d, x.c_25e8f33e LIMIT 1;
        IF v_prior IS NOT NULL THEN NEW.c_40a8737c := 3; NEW.c_72b53edc := 7; NEW.c_9b64db35 := v_prior; RETURN NEW; END IF;
    END IF;
    -- 2. lines of EARLIER imports with the same visible values (two identical lines inside ONE file are two rows of that file and are both accepted); two different identifiers are different transactions
    FOR c IN SELECT x.c_25e8f33e AS id, x.c_c3908425 AS ext, x.c_15adec0a AS seq, x.c_3f25c937 AS bal, i.c_dd5482ca AS stmt
               FROM t_cf25c8cf x JOIN t_8706be74 i ON i.c_d958ac9d = x.c_46ed1fcf
              WHERE x.c_e0577897 = NEW.c_e0577897 AND x.c_46ed1fcf <> NEW.c_46ed1fcf AND x.c_40a8737c IN (1, 3)
                AND x.c_aaaeba54 = NEW.c_aaaeba54 AND x.c_d171e60d = NEW.c_d171e60d AND btrim(x.c_51fd83e1) = btrim(NEW.c_51fd83e1) AND (CASE WHEN x.c_005a5432 IS NULL THEN NULL ELSE lower(regexp_replace(btrim(x.c_005a5432), '[[:space:]]+', ' ', 'g')) END) IS NOT DISTINCT FROM v_ref
              ORDER BY i.c_063acba0, x.c_3c52b00d, x.c_25e8f33e
    LOOP
        IF NEW.c_c3908425 IS NOT NULL AND c.ext IS NOT NULL THEN CONTINUE; END IF;
        v_ncand := v_ncand + 1;
        v_pos := v_stmt IS NOT NULL AND c.stmt IS NOT NULL AND v_stmt = c.stmt AND NEW.c_15adec0a IS NOT NULL AND c.seq IS NOT NULL AND NEW.c_15adec0a = c.seq;                    -- same statement number and sequence
        v_posdiff := v_stmt IS NOT NULL AND c.stmt IS NOT NULL AND NEW.c_15adec0a IS NOT NULL AND c.seq IS NOT NULL AND NOT v_pos;                                                         -- the position is known on both sides and differs
        v_samestmt_diffseq := v_posdiff AND v_stmt = c.stmt;
        v_known := NEW.c_3f25c937 IS NOT NULL AND c.bal IS NOT NULL;
        v_equal := v_known AND NEW.c_3f25c937 = c.bal;
        IF v_equal THEN
            IF v_samestmt_diffseq THEN
                IF v_conflict IS NULL THEN v_conflict := c.id; END IF;    -- the same balance at another position of the same statement: contradicting evidence, a human decides
            ELSIF v_dup IS NULL THEN v_dup := c.id; v_dup_basis := CASE WHEN v_pos THEN 5 ELSE 6 END; END IF;
        ELSIF v_pos THEN
            IF v_known THEN
                IF v_conflict IS NULL THEN v_conflict := c.id; END IF;    -- the same position with another balance: contradicting evidence
            ELSIF v_dup IS NULL THEN v_dup := c.id; v_dup_basis := 5; END IF;
        ELSIF v_known AND v_posdiff THEN
            NULL;   -- another balance AND another statement position: decisive evidence of a DIFFERENT transaction
        ELSIF v_none IS NULL THEN
            v_none := c.id;   -- anything else (no balance, or another balance without a comparable position) is not decisive
        END IF;
    END LOOP;
    IF v_conflict IS NOT NULL THEN NEW.c_40a8737c := 3; NEW.c_72b53edc := 9; NEW.c_9b64db35 := v_conflict;   -- contradicting evidence from ANY earlier line takes precedence over a duplicate verdict from another
    ELSIF v_dup IS NOT NULL THEN NEW.c_40a8737c := 2; NEW.c_72b53edc := v_dup_basis; NEW.c_9b64db35 := v_dup;
    ELSIF v_none IS NOT NULL THEN NEW.c_40a8737c := 3; NEW.c_72b53edc := 8; NEW.c_9b64db35 := v_none;
    ELSE NEW.c_40a8737c := 1; NEW.c_72b53edc := CASE WHEN v_ncand > 0 THEN 3 WHEN NEW.c_c3908425 IS NOT NULL THEN 2 ELSE 1 END; END IF;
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

-- the durable, append-only decision of a human on a line held for review (Decision 1 = a distinct transaction: it may be matched; 2 = a duplicate: it never can); one decision per line, final
CREATE TABLE t_c8869bc2 (
    c_211096ce uuid NOT NULL,
    c_7247182f uuid NOT NULL,
    c_ef6eb9f1 uuid NOT NULL,
    c_08f5aecb smallint NOT NULL,
    c_b18b26f1 text NOT NULL,
    c_e25dd391 uuid NOT NULL,
    c_1943275c timestamptz NOT NULL,
    CONSTRAINT k_f35a0ac4 PRIMARY KEY (c_211096ce),
    CONSTRAINT k_e850b921 FOREIGN KEY (c_ef6eb9f1, c_7247182f) REFERENCES t_cf25c8cf (c_25e8f33e, c_e0577897),
    CONSTRAINT k_a025f873 UNIQUE (c_ef6eb9f1),
    CONSTRAINT k_fbf25467 CHECK (c_08f5aecb IN (1, 2) AND c_b18b26f1 = btrim(c_b18b26f1) AND char_length(c_b18b26f1) BETWEEN 1 AND 500)
);
CREATE FUNCTION f_f1bd8eb0() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_cf25c8cf x WHERE x.c_25e8f33e = NEW.c_ef6eb9f1 AND x.c_e0577897 = NEW.c_7247182f AND x.c_40a8737c = 3) THEN
        RAISE EXCEPTION 'only a statement line held for review can be decided'; END IF;
    IF EXISTS (SELECT 1 FROM t_cf25c8cf x JOIN t_8706be74 i ON i.c_d958ac9d = x.c_46ed1fcf WHERE x.c_25e8f33e = NEW.c_ef6eb9f1 AND i.c_f58763ea = NEW.c_e25dd391) THEN
        RAISE EXCEPTION 'the importer of a statement line cannot decide it (an independent reviewer is required)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_58f45acd() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank line review decisions are append-only';
END;
$$;
CREATE TRIGGER r_0ebac013 BEFORE INSERT ON t_c8869bc2 FOR EACH ROW EXECUTE FUNCTION f_f1bd8eb0();
CREATE TRIGGER r_d7a69169 BEFORE UPDATE ON t_c8869bc2 FOR EACH ROW EXECUTE FUNCTION f_58f45acd();
CREATE TRIGGER r_ceb42f02 BEFORE DELETE ON t_c8869bc2 FOR EACH ROW EXECUTE FUNCTION f_58f45acd();
CREATE TRIGGER r_98f6b79d BEFORE TRUNCATE ON t_c8869bc2 FOR EACH STATEMENT EXECUTE FUNCTION f_58f45acd();

CREATE TABLE t_06d25a7a (
    c_d3974da8 uuid NOT NULL,
    c_72417592 uuid NOT NULL,
    c_e2e7a981 smallint NOT NULL,
    c_52c50b95 uuid NOT NULL,
    c_33f701ad timestamptz NOT NULL,
    c_6364521a uuid NULL,
    c_b1c3b85c timestamptz NULL,
    c_d65fb11f uuid NULL,
    c_ceb3e03c timestamptz NULL,
    c_faf95834 bigint NOT NULL,
    CONSTRAINT k_2c51ba87 PRIMARY KEY (c_d3974da8),
    CONSTRAINT k_f1d282c3 FOREIGN KEY (c_72417592) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_3c09aa1a UNIQUE (c_d3974da8, c_72417592),
    CONSTRAINT k_79f634c0 CHECK (c_faf95834 >= 1 AND c_e2e7a981 IN (1, 2) AND ((c_e2e7a981 = 2) = (c_6364521a IS NOT NULL AND c_b1c3b85c IS NOT NULL))
        AND ((c_6364521a IS NULL) = (c_b1c3b85c IS NULL))
        AND (c_e2e7a981 <> 2 OR c_d65fb11f IS NOT NULL) AND ((c_d65fb11f IS NULL) = (c_ceb3e03c IS NULL))
        AND (c_d65fb11f IS NULL OR (c_d65fb11f <> c_52c50b95 AND c_d65fb11f IS DISTINCT FROM c_6364521a)))
);
-- Release 1: ONE open reconciliation session per bank account
CREATE UNIQUE INDEX k_97e35b3a ON t_06d25a7a (c_72417592) WHERE c_e2e7a981 = 1;
CREATE FUNCTION f_6ade8d44() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_e2e7a981 <> 1 OR NEW.c_faf95834 <> 1 OR NEW.c_d65fb11f IS NOT NULL THEN RAISE EXCEPTION 'a reconciliation session starts open, unreviewed, at revision 1'; END IF;
        IF NOT EXISTS (SELECT 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_72417592 AND a.c_5fe39862 = 2) THEN
            RAISE EXCEPTION 'a reconciliation session belongs to a bank account (not a cash box)'; END IF;
        RETURN NEW;
    END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reconciliation sessions are closed under READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = OLD.c_72417592 FOR NO KEY UPDATE;   -- the same row lock as a match insert: a close and a concurrent match are serialised
    IF NEW.c_d3974da8 <> OLD.c_d3974da8 OR NEW.c_72417592 <> OLD.c_72417592 OR NEW.c_52c50b95 <> OLD.c_52c50b95 OR NEW.c_33f701ad <> OLD.c_33f701ad THEN
        RAISE EXCEPTION 'the identity of a reconciliation session never changes'; END IF;
    -- two steps, each its own recorded action: (1) REVIEW by another user while the session is open (status stays open), (2) CLOSE by a user other than the reviewer; a closed session never changes
    IF NOT (OLD.c_e2e7a981 = 1 AND NEW.c_e2e7a981 IN (1, 2) AND NEW.c_faf95834 = OLD.c_faf95834 + 1) THEN
        RAISE EXCEPTION 'a reconciliation session is reviewed once and then closed once (revision +1 each); a closed session never changes'; END IF;
    IF NEW.c_e2e7a981 = 1 THEN
        IF OLD.c_d65fb11f IS NOT NULL OR NEW.c_d65fb11f IS NULL THEN RAISE EXCEPTION 'a reconciliation session is reviewed once while it is open'; END IF;
        IF NEW.c_d65fb11f = OLD.c_52c50b95 OR EXISTS (SELECT 1 FROM t_834037ce m WHERE m.c_c6b278d4 = OLD.c_d3974da8 AND (m.c_e8e037df = NEW.c_d65fb11f OR m.c_106f9f1f = NEW.c_d65fb11f)) THEN
            RAISE EXCEPTION 'the independent reviewer of a session cannot be the user who opened it or matched or voided in it'; END IF;
    ELSE
        IF OLD.c_d65fb11f IS NULL THEN RAISE EXCEPTION 'a reconciliation session is closed only after its independent review'; END IF;
        IF NEW.c_d65fb11f IS DISTINCT FROM OLD.c_d65fb11f OR NEW.c_ceb3e03c IS DISTINCT FROM OLD.c_ceb3e03c THEN RAISE EXCEPTION 'the review of a session never changes'; END IF;
        IF NEW.c_6364521a = OLD.c_d65fb11f THEN RAISE EXCEPTION 'a reconciliation session is closed by a user other than its independent reviewer'; END IF;
        IF EXISTS (SELECT 1 FROM t_bd613dea f JOIN t_834037ce m ON m.c_5dca1736 = f.c_c86c542f WHERE m.c_c6b278d4 = OLD.c_d3974da8 AND f.c_6b8d57dd = NEW.c_6364521a) THEN
            RAISE EXCEPTION 'the closer of a session cannot have acknowledged a reversal flag of it'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM t_834037ce m JOIN t_783c8d98 j ON j.c_5ffa4fb6 = m.c_cce95318 JOIN t_f3158869 e ON e.c_14f317c6 = j.c_39596059
                WHERE m.c_c6b278d4 = OLD.c_d3974da8 AND m.c_0a7ccc44 IS NULL AND e.c_4e4c6448 <> 4
                  AND NOT EXISTS (SELECT 1 FROM t_bd613dea f WHERE f.c_c86c542f = m.c_5dca1736)) THEN
        RAISE EXCEPTION 'a session with an active match on a reversed ledger line that has no reversal flag yet cannot be closed (run the reversal scan)'; END IF;
    -- an unacknowledged reversal flag of ANY active match of the bank account does not block opening a session but blocks closing the next one (a voided match needs no acknowledgement)
    IF EXISTS (SELECT 1 FROM t_bd613dea f JOIN t_834037ce m ON m.c_5dca1736 = f.c_c86c542f WHERE f.c_29746bf6 = OLD.c_72417592 AND f.c_f50f98af = 1 AND m.c_0a7ccc44 IS NULL) THEN
        RAISE EXCEPTION 'a bank account with an unacknowledged reversal flag cannot close a reconciliation session'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_3b35ea9a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_72417592 FOR NO KEY UPDATE;   -- a concurrent open waits for the first and then meets the unique index with a clear refusal
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_b4602b8e() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reconciliation sessions are never deleted';
END;
$$;
CREATE TRIGGER r_120e18ae BEFORE INSERT ON t_06d25a7a FOR EACH ROW EXECUTE FUNCTION f_3b35ea9a();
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
    CONSTRAINT k_86d4f94d UNIQUE (c_5dca1736, c_2c9e6762),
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
    sdisp smallint;
    rvw uuid;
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
        IF EXISTS (SELECT 1 FROM t_06d25a7a x WHERE x.c_d3974da8 = OLD.c_c6b278d4 AND x.c_d65fb11f IS NOT NULL) THEN RAISE EXCEPTION 'a reviewed session accepts no change of its matches'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_0a7ccc44 IS NOT NULL THEN RAISE EXCEPTION 'a bank match is created active'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_2c9e6762 FOR NO KEY UPDATE;
    SELECT x.c_e2e7a981, x.c_d65fb11f INTO st, rvw FROM t_06d25a7a x WHERE x.c_d3974da8 = NEW.c_c6b278d4 AND x.c_72417592 = NEW.c_2c9e6762;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a match belongs to an open reconciliation session of the bank account'; END IF;
    IF rvw IS NOT NULL THEN RAISE EXCEPTION 'a reviewed session accepts no further matches'; END IF;
    SELECT x.c_d171e60d, btrim(x.c_51fd83e1), x.c_40a8737c INTO sline, scur, sdisp FROM t_cf25c8cf x WHERE x.c_25e8f33e = NEW.c_fd5a5055 AND x.c_e0577897 = NEW.c_2c9e6762;
    IF sline IS NULL THEN RAISE EXCEPTION 'the statement line belongs to the bank account of the session'; END IF;
    IF sdisp = 2 THEN RAISE EXCEPTION 'a statement line recognised as a duplicate cannot be matched'; END IF;
    IF sdisp = 3 AND NOT EXISTS (SELECT 1 FROM t_c8869bc2 rv WHERE rv.c_ef6eb9f1 = NEW.c_fd5a5055 AND rv.c_08f5aecb = 1) THEN
        RAISE EXCEPTION 'a statement line held for review cannot be matched until a reviewer accepts it as a distinct transaction'; END IF;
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

-- the durable record that an ACTIVE match (of a closed or an open session) now rests on a ledger line whose journal entry was reversed (status 5). The match itself and its closed session are NEVER changed; a human acknowledges the flag once, with a note.
CREATE TABLE t_bd613dea (
    c_47e96467 uuid NOT NULL,
    c_c86c542f uuid NOT NULL,
    c_29746bf6 uuid NOT NULL,
    c_f50f98af smallint NOT NULL,
    c_4a1fbc07 uuid NOT NULL,
    c_236a4e92 timestamptz NOT NULL,
    c_6b8d57dd uuid NULL,
    c_29c56a80 timestamptz NULL,
    c_72399025 text NULL,
    CONSTRAINT k_251b2e2e PRIMARY KEY (c_47e96467),
    CONSTRAINT k_4cf45fd8 FOREIGN KEY (c_c86c542f, c_29746bf6) REFERENCES t_834037ce (c_5dca1736, c_2c9e6762),
    CONSTRAINT k_c64b8ad6 UNIQUE (c_c86c542f),
    CONSTRAINT k_f900aaa0 CHECK (c_f50f98af IN (1, 2) AND ((c_f50f98af = 2) = (c_6b8d57dd IS NOT NULL AND c_29c56a80 IS NOT NULL AND c_72399025 IS NOT NULL))
        AND ((c_6b8d57dd IS NULL) = (c_29c56a80 IS NULL)) AND (c_72399025 IS NULL OR (c_72399025 = btrim(c_72399025) AND char_length(c_72399025) BETWEEN 1 AND 500)))
);
CREATE FUNCTION f_4478c33b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_f50f98af <> 1 THEN RAISE EXCEPTION 'a reversal flag starts open'; END IF;
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reversal flags are written under READ COMMITTED only'; END IF;
        PERFORM 1 FROM t_1f78861e a WHERE a.c_a448c834 = NEW.c_29746bf6 FOR NO KEY UPDATE;
        IF NOT EXISTS (SELECT 1 FROM t_834037ce m JOIN t_783c8d98 j ON j.c_5ffa4fb6 = m.c_cce95318 JOIN t_f3158869 e ON e.c_14f317c6 = j.c_39596059
                        WHERE m.c_5dca1736 = NEW.c_c86c542f AND m.c_2c9e6762 = NEW.c_29746bf6 AND m.c_0a7ccc44 IS NULL AND e.c_4e4c6448 = 5) THEN
            RAISE EXCEPTION 'a reversal flag records an active match whose ledger line was reversed'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_47e96467 <> OLD.c_47e96467 OR NEW.c_c86c542f <> OLD.c_c86c542f OR NEW.c_29746bf6 <> OLD.c_29746bf6 OR NEW.c_4a1fbc07 <> OLD.c_4a1fbc07 OR NEW.c_236a4e92 <> OLD.c_236a4e92 THEN
        RAISE EXCEPTION 'the identity of a reversal flag never changes'; END IF;
    IF NOT (OLD.c_f50f98af = 1 AND NEW.c_f50f98af = 2) THEN RAISE EXCEPTION 'a reversal flag is acknowledged once and never changes afterwards'; END IF;
    IF EXISTS (SELECT 1 FROM t_834037ce m JOIN t_06d25a7a x ON x.c_d3974da8 = m.c_c6b278d4 WHERE m.c_5dca1736 = OLD.c_c86c542f AND x.c_6364521a = NEW.c_6b8d57dd) THEN
        RAISE EXCEPTION 'the closer of a reconciliation session cannot acknowledge a reversal flag of it (an independent reviewer is required)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_96b15047() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reversal flags are never deleted';
END;
$$;
CREATE TRIGGER r_fdec99be BEFORE INSERT OR UPDATE ON t_bd613dea FOR EACH ROW EXECUTE FUNCTION f_4478c33b();
CREATE TRIGGER r_344c378a BEFORE DELETE ON t_bd613dea FOR EACH ROW EXECUTE FUNCTION f_96b15047();
CREATE TRIGGER r_53a9eb9d BEFORE TRUNCATE ON t_bd613dea FOR EACH STATEMENT EXECUTE FUNCTION f_96b15047();
```

## B.8 Binding activation conditions (the owner sees them BEFORE authorizing; PostgreSQL cannot prove them)
1. Every user id written to `ReviewedBy`, `MatchedBy`, `DecidedBy`, `ImportedBy`, `ClosedBy` and the acknowledger of a flag MUST be bound by the activation slice to the AUTHENTICATED principal of the request and to the permission that allows the action (reviewer and closer permissions are different permissions). The migration guarantees that the review and the close are separate, ordered steps by different ids; it cannot guarantee that an id belongs to a real, authorized person.
2. The activation slice MUST hash the exact bytes it parses (`CanonicalCsvParser.ParseBytes` returns that hash) and pass it as the import file hash; the file bytes themselves must be retained as source evidence by the evidence store of that slice (this migration keeps the hash, the format, the parser version and the original record text of every line, not the file).
3. The statement number is passed to `ImportAsync` only when it comes from the source (`statement_no` column of the canonical CSV or the corresponding field of a later adapter), otherwise null.
4. A reviewed session is frozen (no match, no void): a review cannot be withdrawn in this migration. If the reviewer finds a problem the session can only be closed and the correction is made in the next session; a rejection or re-open path would be a new, separately authorized migration (owner question).
5. The scan that records reversal flags must run at review and at close (it does in the service) and may also be scheduled; it only reports.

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
* Service (not registered, no endpoint): create, add version, deactivate/reactivate, seal, get, list, and the sealed version of a document (what a reprint uses); audit events 2720 to 2723.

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
* Head of this document's commit base: `c9fd8aa3`. PostgreSQL on the isolated 5433 cluster, scratch numbers 0067 to 0069 for the three files (byte-identical body): the three classes together **27/27 passed** after review round 1 (8 + 14 + 5; first round 24/24); 0074 was then REDESIGNED (revisions 2 and 3, Package B): the final run of revision 5 covers 78 tests (8 + 40 + 5 + 25 pure parser tests) (`scripts/test-pg/run-oneshot.sh --force-shared --build --filter ...`; a SUBSET run, exit 4 by design, never a verification of the full suite).
* Unit project `Hasm.Infrastructure.Tests` with the scratch numbering: 3541 passed, **3 failed, all expected pin fallout** (see T.2). The pure-domain B6 tests (8) are inside the 3541. Review round 1 (record `docs/review-records/B6-drafts-local-review.md` on `origin/docs/review-b6`): M-1 (void under REPEATABLE READ), M-2 (key encoding), M-3 (owner question B-Q1 plus reporting), M-4 (counts), M-5 (three mutation survivors), L-1 to L-5 are addressed; the three mutation tests were run by the author as removal mutants (see T.1b).

## T.1b Removal mutations run by the author (scratch numbering, each mutant must be KILLED by a test)
See the result line appended by the author below.

## T.2 Pinned tests and registry that need reconciliation at merge (NOT edited on this branch, deliberately)
The committed files are 0073 to 0075 with a gap after 0066 (loader contiguity), so this branch cannot be a green company migration set; editing pins here would only create conflicts with the other queued migration branches. At merge time, in merge order:
1. `CompanySchemaTests.System_and_company_migration_sets_are_separate`: the expected company version list gains the three final numbers.
2. `ConfigurationSchemaContractTests.Company_migrations_create_only_the_approved_tables_until_financial_probes_exist`: the approved table list gains 10 tables (`RecurringRun`, `BankStatementImport`, `BankStatementLine`, `BankLineReview`, `BankReconciliationSession`, `BankMatch`, `BankMatchFlag`, `PrintTemplate`, `PrintTemplateVersion`, `PrintTemplateSeal`).
3. `TrackingLedgerSchemaDerivationTests.The_runtime_catalog_grants_the_gate_select_only_and_exactly_the_planned_column_limited_updates`: the expected number of column-limited update entries goes from 3 to 8 (five new entries: run, session, match, match flag, print template).
4. The PostgreSQL pinned journal counts (`66L` in 12 places of `BranchTests`, `ChartTests`, `CompanyConfigurationTests`, `CompanyProvisioningTests`, `CompanyRuntimeIsolationTests`, `CompanyRuntimeTests`, `FiscalTests`, `WarehouseTests`) rise by 3 plus whatever merges before.
5. `.github/workflows/backend.yml`: registry lines for the three classes (8, 40, 5 and the new pure class 25; +78 in the header total, by script) under standing authorization DP-02 after independent review, and three generator `--check` steps (workflow edit: owner instruction required).

## T.3 Open owner questions (not answered, nothing invented; affected parts stay unimplemented or fail closed)
* **B-Q1 and B-Q2 are ANSWERED by the owner policy of 2026-12-11** (no silent discard, identifier then sequence or balance evidence, manual review with durable audit, one open session per bank account, no silent mutation of closed reconciliations), and the separation-of-duties and reversal questions by the owner's approval of D-572 (independent held-line decision, independent flag acknowledgement, an unacknowledged flag blocks closing the next session, report-only scan) and the 3.20(c) policy (formats, tolerance zero, no write-off, independent reviewer at closure). Still open for the owner or later slices: the permission codes that make a user an AUTHORIZED reviewer or acknowledger (activation slice); XLSX library choice and MT940 and CAMT.053 adapters (need reliable specifications and fixtures); the adjustment document workflow (mapped accounts, independent approval); how reliable statement number, sequence and running balance are per bank format (bases 5 and 6 are only as reliable as that data).
* 3.20(c): decided by the owner policy of 2026-12-11 (see Package B, revision 3): canonical CSV implemented as a pure parser, XLSX/MT940/CAMT.053 not implemented, tolerance zero, no write-off, independent reviewer at closure; adjustment documents are NOT in this migration.
* 3.21: the template model and its permissions; conditional auto approval and posting (AR-34); alerts; catch-up bound.
* 3.22(a): the inter-branch clearing account mapping per company and its approver (AR-35) stays an owner question; nothing for it is in these packages.
* 3.26: body structure, rendering engine, designer: UI track (Codex); whether a seal is written at approval or at first print.

## T.4 Limitations and NOT VERIFIED
* No independent review has been performed (this branch is local drafting; the Class B gate needs an independent full-diff review before the owner is asked).
* Not measured under load; no mutation testing of the new tests; no frontend, Tauri or hosted-CI evidence; no full PostgreSQL suite.
* The services have no authorization layer, no endpoint and no dependency-injection registration by design (activation is a later, separately reviewed slice that also needs permission codes and system-database role grants).
* Audit event types of this batch: recurring run 2700 to 2703, bank reconciliation 2710 to 2719 and 2730 (session review) and print templates 2720 to 2723, moved out of the sales block 2500-2599 (PHASE-3.16 Q-S12) and the cheque codes 2600-2602 (review M-3). The block 27xx is unused in the code of this branch and in the `.cs` sources of every `origin` branch scanned on 2026-12-11; the register in `docs/INTEGRATION-STATUS.md` must allocate it at merge time. Persisted codes are never renumbered after activation.

Result (author, scratch numbers 0067 to 0069, `run-isolated.sh`): with the baseline all 27 tests pass; with FOUR removal mutants applied at once (0073 retry attempt + 1 check, 0075 version contiguity check, 0075 seal body-hash check, 0074 READ COMMITTED refusal on the void path and on session close) exactly four tests fail, one per mutant: `PostgreSQL_refuses_a_forged_row...` (retry), `Versions_are_immutable_contiguous...` (contiguity, valid hash with a gap), `A_document_is_sealed_once...` (forged seal hash), `A_match_cannot_be_voided_or_a_session_closed_from_a_stale_snapshot...` (REPEATABLE READ and SERIALIZABLE). The reviewer's other mutants (document uniqueness, ledger over-match, posted, closed-session void, direction) were killed in the review run.
