# Phase 3.19 slices b and c: Class B migration authorization package (company migration 0071 PROVISIONAL, cheque register and cheque policy)

ANSWERED (canonical): Q-CASH-004..007 ACCEPTED-CONDITIONAL (= Q-CHQ-1..5), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Revision 2 (after the independent Opus review of `123e6b34`, record `docs/review-records/BRANCH-3.19-register-review.md` on `origin/docs/review-319`: M-1 and L-1 to L-5 addressed; the SQL and its hash changed, so the owner presentation uses ONLY the hash in this revision).

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.19-register-local` (based on `origin/batch/inert-backend-1`, which holds the pure `ChequeStateMachine`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes this exact diff. No PR is open. Nothing is activated: no service is registered, no endpoint or permission exists, D-214 stays closed, nothing posts, no preset account code, the policy table starts empty (= disabled).

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0071, PROVISIONAL** (assigned by the lead; `origin/main` ends at `0066_company_purchase_accounting_mapping.sql`). **The loader refuses gaps, so this branch does NOT load a company migration set** until 0067 to 0070 exist; the pinned migration-count tests and provisioning classes are NOT updated here (they pin 66 and need `+1`, plus the other queued migrations, at merge time). The final number follows merge order (`docs/INTEGRATION-STATUS.md`); the generated names contain no number, so a renumber changes only the file name, the generator default and one header comment line (env `HASM_MIGRATION_NUMBER` overrides the number for a scratch run) |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0071_company_cheque_register.sql` (213 lines, 15433 bytes) |
| sha256 of the SQL file | `8a70d4ea6e5ae998b55fbefa4307888c6dac707451a3cf04e039d22788bae62d` |
| Generator (single source, `--write` / `--check`, `--check` passes) | `tools/schema/company-0071-cheque-register.cjs`, sha256 `530fbba13c781b182d00e19ea72452613ef63c013519b31decb0f912d31ec12e` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRegister.cs`, sha256 `c070710671af5f2a833d4d6e1c1ab6f0ec3155247989e313c0d61374b6922e51` (registered in `CompanySchema.cs` as `ChequeRegisterMap`) |
| The diff is | purely ADDITIVE: three new tables, one rule function, one consistency-check function, five trigger functions (three guards and two commit-time wrappers), eight triggers of which two are DEFERRABLE INITIALLY DEFERRED constraint triggers. No existing function, trigger, constraint, column or row is replaced or modified; no `DISABLE TRIGGER`, no backfill, no seed, no grant (the runtime grants are in `CompanyRuntimePrivileges`: `Cheque` SELECT, INSERT, UPDATE; `ChequeTransition` and `ChequePolicyVersion` SELECT, INSERT). It references existing names only through the committed dictionaries (branch, local party, company currency, account); no older generator needed a skip line (all `tools/schema/*.cjs --check` pass) |

## 2. What it does (impact)
* `cheque` register: direction (1 incoming, 2 outgoing), state 0 Portfolio, 1 Deposited, 2 UnderCollection, 3 Collected, 4 Returned, 5 Cancelled (state 6 Endorsed does not exist: CHECK `state BETWEEN 0 AND 5`, and the rule function refuses it; R-01/D-550 legal evidence is PENDING-EVIDENCE), branch, bank name, cheque number, optional party, currency (must be a company currency), amount `numeric(28,6) > 0`, issue and due date (`due >= issue`; a post-dated cheque is a due date, not a state), revision, idempotency key and payload hash, creator, times. Unique: (direction, bank, number) and (creator, idempotency key).
* `cheque_transition`: append-only log (from, to, key, payload hash, actor, time, note, transaction id stamped by PostgreSQL). Unique (cheque, from state): a state is left at most once, so no second deposit or collection; unique (cheque, key): a repeated bank notification or retried request cannot write a second row.
* Guards. The transition guard locks the cheque row FOR UPDATE first, requires the leaving state to equal the cheque's current state, applies the rule function `can_transition(direction, from, to)` (the SQL twin of the C# `ChequeStateMachine`, compared over every direction/from/to triple by a test) and stamps `txid_current()`; it requires READ COMMITTED. The cheque guard: a new row starts in Portfolio at revision 1; an update may change only the state, by exactly one revision, along the rule function, and only when a transition row of the SAME transaction exists (so the state never moves without its log row); DELETE and TRUNCATE are refused.
* `cheque_policy_version` (slice c, OD-13): append-only, versions contiguous from 1, effective = highest, **no row = disabled (fail closed)**. Optional account ids (receivable-cheques, under-collection, returned handling) validated by PostgreSQL to exist, be postable (not a group) and active, and pairwise different; **an enabled version must carry an evidence reference (CHECK)**; the service additionally REFUSES to enable (`ChequePolicyGate.ActivationAuthorized = false`) until the legal evidence exists. No account TYPE, currency or code is judged or preset. Two writers racing for the same next version are serialized by the primary key (the loader refuses every `pg_*` name, so no advisory lock is used).
* NOTHING POSTS: nothing here or in the services writes a journal entry, stock or bank row; a test measures the tables written by a registration (the register plus exactly what any audited mutation writes) and asserts nothing else moved.
* Forward-only: the loader refuses DROP, so undoing it would need a new, separately authorized migration. Before activation nothing depends on it. Company isolation: each company is its own database; a test shows another company cannot read or move a cheque and the same branch id does not resolve there. No row-level security is claimed.
* Not measured: index use under load (lookups are by primary key, unique indexes or the two secondary indexes); `txid_current()` and the `[[:cntrl:]]` classes are used as in existing migrations.

## 2b. Review fixes of revision 2
* **M-1 (log and register must agree both ways).** Two `DEFERRABLE INITIALLY DEFERRED` constraint triggers (one on the cheque table, one on the log) call one check at COMMIT: the revision equals the number of log rows plus one, and the cheque state equals the target of the newest log row (highest from state) or is Portfolio with no row. Reproduced FIRST: test `The_log_and_the_register_must_agree_at_commit...` (a log row inserted alone; a log row kept after `ROLLBACK TO SAVEPOINT` of the cheque update) FAILED against the previous SQL (mutation run: both constraint triggers removed, 13/14, exactly this test fails) and passes now; the cheque is not wedged afterwards (a real transition still works). No `pg_*` name is used.
* **L-1** the registration payload hash is length-prefixed (`n:text;` per field). **L-2** the transition hash includes the actor, so another actor reusing a key is refused (`idempotency_key_reused`), never a silent replay. **L-3** identical concurrent policy requests resolve to one version and replays. Tests: `Payload_hashes_are_unambiguous_and_name_the_actor`, `Identical_concurrent_policy_requests_are_one_version_and_replays`.
* **L-4 (requirement for slice e, recorded):** "the policy cannot be enabled" is enforced by the SERVICE (`ChequePolicyGate.ActivationAuthorized`) and PostgreSQL only requires an evidence text for an enabled version. The posting slice e MUST re-check `ChequePolicyGate` (not `Enabled` alone) and the evidence before it reads any policy account.
* **L-5 (allocation proposal for `docs/INTEGRATION-STATUS.md`, protected register not edited here):** "Company migration 0071 (PROVISIONAL, Phase 3.19 b and c cheque register and policy): branch `feature/3.19-register-local`, Class B, NOT AUTHORIZED, no PR; final number follows merge order; generator `tools/schema/company-0071-cheque-register.cjs`; names contain no number."

## 3. Evidence (executed vs NOT executed)
All PostgreSQL runs on the isolated 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared --build --filter`. Because of the gap (section 1), the PostgreSQL run applied a body-identical copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`; only the file name and the one header number differ), then the file was regenerated as 0071.
| Check | Result |
|---|---|
| `node tools/schema/company-0071-cheque-register.cjs --check` and every other `tools/schema/*.cjs --check` | PASS (all) |
| PostgreSQL `ChequeRegisterTests` (new class, 14 tests, run as 0067) | **PASS 14/14** (revision 2; 11/11 at `123e6b34`): registration with one audit event and a table-footprint proof (nothing posts); idempotent registration, validation matrix, duplicate identity, unknown branch/party/currency; incoming lifecycle, every terminal state refuses every target, audit count; outgoing cleared or cancelled only; endorsement refused from every state by the service and in SQL; SQL rule function equals the C# state machine over all direction/state pairs; raw SQL that bypasses the service is refused by the guards (no record, wrong revision, wrong target, immutable columns, delete, truncate, append-only log, unique key); idempotent transitions, revision fence (412), no double deposit or collection; 8 concurrent rival transitions of one cheque commit exactly one, 6 identical concurrent transitions and 6 identical concurrent registrations are one operation; company isolation; policy default disabled, activation refused, chart validation, replay and key reuse, versions, database CHECKs and guards |
| Unit `CompanyConfiguration`, `CompanySchema`, `RuntimePrivileges`, `SchemaContract`, `ChequeStateMachine` filters (run as 0067) | 39 passed, 2 failed as EXPECTED: `System_and_company_migration_sets_are_separate` (pins 66 migrations) and `Company_migrations_create_only_the_approved_tables_until_financial_probes_exist` (pins the approved table list: needs the three new table names). Both are merge-time pin updates, deliberately not edited on this gap branch |
| **NOT RUN** | the full PostgreSQL suite and every existing PostgreSQL class that pins 66 migrations (they cannot load with the gap); the full unit project; frontend, Playwright, Tauri (no frontend change); hosted GitHub CI (no PR, nothing pushed to a PR); the independent (Opus) review of this migration; any management wrapper, permission or endpoint (none exists); posting (slice e) |

## 4. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"ChequeRegisterTests": 14` (executed: 14 discovered, 14 passed at the 0067 copy; was 11 in revision 1). Header total to be recomputed BY SCRIPT at merge time. **Not edited here** (workflow untouched; DP-02 bookkeeping after independent review). Also needed at merge time: a `--check` step for `company-0071` in the generator-verification part of `backend.yml` (workflow edit: owner instruction required), the two pinned unit tests above, and the pinned migration counts of the PostgreSQL provisioning classes.

## 5. Questions for the owner (not decided here; see `docs/PHASE-3.19.md` section 5)
Q-CHQ-1 identity of a cheque; Q-CHQ-2 re-presentation after return; Q-CHQ-3 outgoing returned / stop payment; Q-CHQ-4 permission names and management wrapper; Q-CHQ-5 maker-checker approval of a policy version; R-01 legal evidence (endorsement, "receipt equals settlement").

## 6. The exact SQL (the whole new file, `0071_company_cheque_register.sql`)
```sql
-- Migration 0071: cheque register, its append-only transition log and the per-company cheque policy versions (Phase 3.19 slices b and c, docs/PHASE-3.19.md, OD-13 approved: per-company policy, no legislation rule hard-coded).
-- Forward-only and ADDITIVE: THREE new tables, rule and consistency functions, guard functions, their triggers and two deferred constraint triggers. No existing function, trigger, constraint, column or row is replaced or modified; nothing is seeded; runtime privileges are
-- NOT granted here (CompanyRuntimePrivileges). NOTHING POSTS: no journal entry, no stock effect, no receivable or bank movement is written or read by anything in this migration (slice e, D-214 closed, is a separate authorization).
-- INERT: no service is registered, no endpoint or permission exists, no preset account code is stored; the policy table starts EMPTY, and an empty policy means "disabled" (fail closed).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0071-cheque-register.cjs (logical dictionary: CompanySchema.ChequeRegister.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS:
--   * a cheque register row per cheque (direction 1 incoming / 2 outgoing; state 0 Portfolio, 1 Deposited, 2 UnderCollection, 3 Collected, 4 Returned, 5 Cancelled; state 6 Endorsed does not exist: R-01 legal evidence is PENDING, so
--     endorsement is refused by the rule function and by the state CHECK). Identity: direction + bank name + cheque number (a PROPOSAL, owner question Q-CHQ-1); amount, currency, issue and due date are immutable after registration
--     (a post-dated cheque is a due date later than the issue date, not a state);
--   * an APPEND-ONLY transition log (one row per state change, and at commit the log and the register must agree: from, to, actor, time, note, idempotency key and payload hash). A state is left at most ONCE (unique cheque + from state), so a cheque can be neither deposited nor collected
--     twice; a (cheque, idempotency key) pair is unique, so a repeated bank notification or retried request cannot write a second row;
--   * the cheque row's state moves ONLY together with a matching transition row of the SAME transaction (the cheque guard checks the transaction id the transition guard stamped) and only along the rule function below, which is the
--     SQL twin of the C# ChequeStateMachine (a test compares both over every direction/from/to triple);
--   * VERSIONED, APPEND-ONLY policy rows (OD-13): disabled by default; optional account ids for the receivable-cheques, under-collection and returned-handling mappings, each validated to exist, be postable (not a group) and active, and
--     pairwise different; an ENABLED version must carry a non-empty evidence reference (R-01/D-550: the legal evidence is PENDING-EVIDENCE, the service refuses to enable today). The effective policy is the highest version.

CREATE FUNCTION f_de1c4b3e(dir smallint, from_state smallint, to_state smallint) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE dir
        WHEN 1 THEN (from_state = 0 AND to_state IN (1, 5)) OR (from_state = 1 AND to_state IN (2, 3, 4)) OR (from_state = 2 AND to_state IN (3, 4))
        WHEN 2 THEN from_state = 0 AND to_state IN (3, 5)
        ELSE false END
$$;

CREATE TABLE t_8fa91771 (
    c_292e2f1b uuid NOT NULL,
    c_32d7db02 smallint NOT NULL,
    c_54a66c5d smallint NOT NULL,
    c_4f6c039c uuid NOT NULL,
    c_a35528ca varchar(200) NOT NULL,
    c_6a2ad908 varchar(64) NOT NULL,
    c_60ac223c uuid NULL,
    c_0512c1f7 char(3) NOT NULL,
    c_a9cc72be numeric(28,6) NOT NULL,
    c_09fe5624 date NOT NULL,
    c_74b750ce date NOT NULL,
    c_2a4b1592 bigint NOT NULL,
    c_042a1ebc varchar(64) NOT NULL,
    c_52570620 char(64) NOT NULL,
    c_1ee94bf6 uuid NOT NULL,
    c_8bd3a48b timestamptz NOT NULL,
    c_1405c8ff timestamptz NOT NULL,
    CONSTRAINT k_3d77c49b PRIMARY KEY (c_292e2f1b),
    CONSTRAINT k_162e5312 FOREIGN KEY (c_4f6c039c) REFERENCES t_8ba6c27d (c_358158d2),
    CONSTRAINT k_c2424a7d FOREIGN KEY (c_60ac223c) REFERENCES t_8edce6b0 (c_3f494703),
    CONSTRAINT k_93da4c62 FOREIGN KEY (c_0512c1f7) REFERENCES t_f5bc326a (c_6da45b20),
    CONSTRAINT k_842492e5 CHECK (
        c_32d7db02 IN (1, 2) AND c_54a66c5d BETWEEN 0 AND 5 AND c_2a4b1592 >= 1
        AND c_a9cc72be > 0 AND c_a9cc72be < 1000000000000000000 AND c_74b750ce >= c_09fe5624
        AND char_length(c_a35528ca) BETWEEN 1 AND 200 AND c_a35528ca !~ '[[:cntrl:]]' AND btrim(c_a35528ca) <> '' AND c_a35528ca = btrim(c_a35528ca)
        AND char_length(c_6a2ad908) BETWEEN 1 AND 64 AND c_6a2ad908 !~ '[[:cntrl:]]' AND btrim(c_6a2ad908) <> '' AND c_6a2ad908 = btrim(c_6a2ad908)
        AND char_length(c_042a1ebc) BETWEEN 8 AND 64 AND c_52570620 ~ '^[0-9a-f]{64}$'
    )
);
CREATE UNIQUE INDEX k_ba26b65f ON t_8fa91771 (c_32d7db02, c_a35528ca, c_6a2ad908);
CREATE UNIQUE INDEX k_a3259583 ON t_8fa91771 (c_1ee94bf6, c_042a1ebc);
CREATE INDEX k_8a3bdccc ON t_8fa91771 (c_4f6c039c);
CREATE INDEX k_97c68998 ON t_8fa91771 (c_54a66c5d, c_74b750ce);

CREATE TABLE t_97a73d15 (
    c_eca08079 uuid NOT NULL,
    c_b899aa0c uuid NOT NULL,
    c_63e99253 smallint NOT NULL,
    c_83ec307d smallint NOT NULL,
    c_d74ce89d varchar(64) NOT NULL,
    c_5230f4fd char(64) NOT NULL,
    c_62009df7 uuid NOT NULL,
    c_2af12b49 timestamptz NOT NULL,
    c_7a3cd79d varchar(500) NULL,
    c_e5b0ee14 bigint NOT NULL,
    CONSTRAINT k_7eb3fcc8 PRIMARY KEY (c_eca08079),
    CONSTRAINT k_e6993d21 FOREIGN KEY (c_b899aa0c) REFERENCES t_8fa91771 (c_292e2f1b),
    CONSTRAINT k_57a96766 CHECK (
        c_63e99253 BETWEEN 0 AND 4 AND c_83ec307d BETWEEN 1 AND 5 AND c_63e99253 <> c_83ec307d
        AND char_length(c_d74ce89d) BETWEEN 8 AND 64 AND c_5230f4fd ~ '^[0-9a-f]{64}$'
        AND (c_7a3cd79d IS NULL OR (char_length(btrim(c_7a3cd79d)) BETWEEN 1 AND 500 AND c_7a3cd79d !~ '[[:cntrl:]]'))
    )
);
-- a state is left at most once: no second deposit, no second collection, no second return
CREATE UNIQUE INDEX k_26b34b06 ON t_97a73d15 (c_b899aa0c, c_63e99253);
CREATE UNIQUE INDEX k_31744ea8 ON t_97a73d15 (c_b899aa0c, c_d74ce89d);

CREATE TABLE t_31d3fd6b (
    c_2097311e bigint NOT NULL,
    c_acf4c318 boolean NOT NULL,
    c_6a48899b varchar(500) NULL,
    c_0319e0aa uuid NULL,
    c_066a9dfe uuid NULL,
    c_4d00589d uuid NULL,
    c_fd0a4b48 varchar(500) NULL,
    c_205e3df5 varchar(64) NOT NULL,
    c_92e7e072 char(64) NOT NULL,
    c_4f48816e uuid NOT NULL,
    c_892be6b6 timestamptz NOT NULL,
    CONSTRAINT k_65ba7f7d PRIMARY KEY (c_2097311e),
    CONSTRAINT k_7f61cad7 FOREIGN KEY (c_0319e0aa) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_809c81c1 FOREIGN KEY (c_066a9dfe) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_ae377272 FOREIGN KEY (c_4d00589d) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_125587f3 CHECK (
        c_2097311e >= 1 AND char_length(c_205e3df5) BETWEEN 8 AND 64 AND c_92e7e072 ~ '^[0-9a-f]{64}$'
        AND (c_6a48899b IS NULL OR (char_length(btrim(c_6a48899b)) BETWEEN 1 AND 500 AND c_6a48899b !~ '[[:cntrl:]]'))
        AND (c_fd0a4b48 IS NULL OR (char_length(btrim(c_fd0a4b48)) BETWEEN 1 AND 500 AND c_fd0a4b48 !~ '[[:cntrl:]]'))
        AND (NOT c_acf4c318 OR c_6a48899b IS NOT NULL)
        AND (c_0319e0aa IS NULL OR c_066a9dfe IS NULL OR c_0319e0aa <> c_066a9dfe)
        AND (c_0319e0aa IS NULL OR c_4d00589d IS NULL OR c_0319e0aa <> c_4d00589d)
        AND (c_066a9dfe IS NULL OR c_4d00589d IS NULL OR c_066a9dfe <> c_4d00589d)
    )
);
CREATE UNIQUE INDEX k_513971e0 ON t_31d3fd6b (c_4f48816e, c_205e3df5);

-- CHEQUE guard. INSERT: a new cheque starts in Portfolio at revision 1. UPDATE: only the state may change, by exactly one revision, along the rule function, and only together with the transition row of this transaction
-- (the transition guard stamped its transaction id). Endorsed cannot be reached: the rule function and the state CHECK refuse it. DELETE and TRUNCATE are refused.
CREATE FUNCTION f_35a92cd5() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_54a66c5d <> 0 OR NEW.c_2a4b1592 <> 1 THEN RAISE EXCEPTION 'a new cheque starts in the portfolio state at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'cheque register rows are never removed'; END IF;
    IF NEW.c_292e2f1b IS DISTINCT FROM OLD.c_292e2f1b OR NEW.c_32d7db02 IS DISTINCT FROM OLD.c_32d7db02 OR NEW.c_4f6c039c IS DISTINCT FROM OLD.c_4f6c039c
       OR NEW.c_a35528ca IS DISTINCT FROM OLD.c_a35528ca OR NEW.c_6a2ad908 IS DISTINCT FROM OLD.c_6a2ad908 OR NEW.c_60ac223c IS DISTINCT FROM OLD.c_60ac223c
       OR NEW.c_0512c1f7 IS DISTINCT FROM OLD.c_0512c1f7 OR NEW.c_a9cc72be IS DISTINCT FROM OLD.c_a9cc72be OR NEW.c_09fe5624 IS DISTINCT FROM OLD.c_09fe5624
       OR NEW.c_74b750ce IS DISTINCT FROM OLD.c_74b750ce OR NEW.c_042a1ebc IS DISTINCT FROM OLD.c_042a1ebc OR NEW.c_52570620 IS DISTINCT FROM OLD.c_52570620
       OR NEW.c_1ee94bf6 IS DISTINCT FROM OLD.c_1ee94bf6 OR NEW.c_8bd3a48b IS DISTINCT FROM OLD.c_8bd3a48b THEN
        RAISE EXCEPTION 'only the state of a registered cheque changes';
    END IF;
    IF NEW.c_2a4b1592 <> OLD.c_2a4b1592 + 1 THEN RAISE EXCEPTION 'a cheque state change advances the revision by exactly one'; END IF;
    IF NOT f_de1c4b3e(OLD.c_32d7db02, OLD.c_54a66c5d, NEW.c_54a66c5d) THEN RAISE EXCEPTION 'illegal cheque state transition'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_97a73d15 t WHERE t.c_b899aa0c = OLD.c_292e2f1b AND t.c_63e99253 = OLD.c_54a66c5d AND t.c_83ec307d = NEW.c_54a66c5d AND t.c_e5b0ee14 = txid_current()) THEN
        RAISE EXCEPTION 'a cheque state changes only together with its transition record';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_883015dc BEFORE INSERT OR UPDATE OR DELETE ON t_8fa91771 FOR EACH ROW EXECUTE FUNCTION f_35a92cd5();
CREATE TRIGGER r_adb73b23 BEFORE TRUNCATE ON t_8fa91771 FOR EACH STATEMENT EXECUTE FUNCTION f_35a92cd5();
REVOKE ALL ON TABLE t_8fa91771 FROM PUBLIC;

-- TRANSITION guard (append-only). The cheque row is locked FOR UPDATE FIRST, so two concurrent transitions of one cheque serialize here and the second re-reads the new state (READ COMMITTED) and is refused. The state the row leaves
-- must be the cheque's current state and the rule function must allow it; the transaction id is stamped by PostgreSQL (nothing is trusted from the caller).
CREATE FUNCTION f_dec649ab() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint; cur smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque transition records are append-only'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cheque transitions are written at READ COMMITTED only'; END IF;
    SELECT c.c_32d7db02, c.c_54a66c5d INTO dir, cur FROM t_8fa91771 c WHERE c.c_292e2f1b = NEW.c_b899aa0c FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the cheque does not exist'; END IF;
    IF cur <> NEW.c_63e99253 THEN RAISE EXCEPTION 'the transition does not leave the current state of the cheque'; END IF;
    IF NOT f_de1c4b3e(dir, NEW.c_63e99253, NEW.c_83ec307d) THEN RAISE EXCEPTION 'illegal cheque state transition'; END IF;
    NEW.c_e5b0ee14 := txid_current();
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_4c6f3baa BEFORE INSERT OR UPDATE OR DELETE ON t_97a73d15 FOR EACH ROW EXECUTE FUNCTION f_dec649ab();
CREATE TRIGGER r_292a5194 BEFORE TRUNCATE ON t_97a73d15 FOR EACH STATEMENT EXECUTE FUNCTION f_dec649ab();
REVOKE ALL ON TABLE t_97a73d15 FROM PUBLIC;

-- POLICY guard (append-only, versions contiguous from 1). The two writers racing for the same next version are serialized by the primary key (the second fails, nothing is written); every named account must exist, be postable (not a group) and be active. No account TYPE, currency or
-- code is judged or preset: that is the company's choice (OD-13), and whether it is safe is a question of the posting slice e, not of this register.
CREATE FUNCTION f_5acf46d6() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    acct uuid; is_group boolean; is_active boolean; last_version bigint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque policy versions are append-only'; END IF;
    SELECT COALESCE(max(v.c_2097311e), 0) INTO last_version FROM t_31d3fd6b v;
    IF NEW.c_2097311e <> last_version + 1 THEN RAISE EXCEPTION 'cheque policy versions are contiguous'; END IF;
    FOREACH acct IN ARRAY ARRAY[NEW.c_0319e0aa, NEW.c_066a9dfe, NEW.c_4d00589d] LOOP
        CONTINUE WHEN acct IS NULL;
        SELECT x.c_57d34c8a, x.c_9761052f INTO is_group, is_active FROM t_11d107a9 x WHERE x.c_29a86598 = acct;
        IF NOT FOUND THEN RAISE EXCEPTION 'a cheque policy account does not exist'; END IF;
        IF is_group THEN RAISE EXCEPTION 'a cheque policy account must be postable (not a group)'; END IF;
        IF NOT is_active THEN RAISE EXCEPTION 'a cheque policy account must be active'; END IF;
    END LOOP;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_86106e3d BEFORE INSERT OR UPDATE OR DELETE ON t_31d3fd6b FOR EACH ROW EXECUTE FUNCTION f_5acf46d6();
CREATE TRIGGER r_af44a9bc BEFORE TRUNCATE ON t_31d3fd6b FOR EACH STATEMENT EXECUTE FUNCTION f_5acf46d6();
REVOKE ALL ON TABLE t_31d3fd6b FROM PUBLIC;
-- COMMIT-TIME CONSISTENCY (both directions of the invariant "the register and its log agree"). The row guards above stop a state change without a log row, but a log row alone, or a log row kept after a ROLLBACK TO SAVEPOINT of the
-- cheque update, would leave the log ahead of the register (and the unique cheque + from state index would wedge the cheque). Two DEFERRABLE INITIALLY DEFERRED constraint triggers (one per table) therefore check, at COMMIT, that
-- the number of log rows equals the cheque revision minus one and that the cheque state equals the target of its newest log row (the one with the highest from state: states only move forward) or is Portfolio with no log row.
CREATE FUNCTION f_a2f1151a(cid uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    cur smallint; rev bigint; n bigint; newest smallint;
BEGIN
    SELECT c.c_54a66c5d, c.c_2a4b1592 INTO cur, rev FROM t_8fa91771 c WHERE c.c_292e2f1b = cid;
    IF NOT FOUND THEN RAISE EXCEPTION 'a cheque transition names no cheque'; END IF;
    SELECT count(*) INTO n FROM t_97a73d15 t WHERE t.c_b899aa0c = cid;
    IF rev <> n + 1 THEN RAISE EXCEPTION 'the cheque revision does not match its transition log'; END IF;
    IF n = 0 THEN
        IF cur <> 0 THEN RAISE EXCEPTION 'a cheque without a transition record is in the portfolio state'; END IF;
    ELSE
        SELECT t.c_83ec307d INTO newest FROM t_97a73d15 t WHERE t.c_b899aa0c = cid ORDER BY t.c_63e99253 DESC LIMIT 1;
        IF cur <> newest THEN RAISE EXCEPTION 'the cheque state does not match its newest transition record'; END IF;
    END IF;
END;
$$;
CREATE FUNCTION f_1d322323() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_a2f1151a(NEW.c_292e2f1b);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_4f54ab6d AFTER INSERT OR UPDATE ON t_8fa91771 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_1d322323();
CREATE FUNCTION f_8d3a5d7d() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_a2f1151a(NEW.c_b899aa0c);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_095bcf09 AFTER INSERT ON t_97a73d15 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_8d3a5d7d();
```
