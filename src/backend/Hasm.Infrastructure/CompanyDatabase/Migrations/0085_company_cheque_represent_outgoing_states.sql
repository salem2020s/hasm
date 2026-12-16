-- Migration 0085: cheque forward fix B (Phase 3.19; Q-CASH-005 re-presentation of a returned incoming cheque, Q-CASH-006 outgoing Returned and Stopped). Forward-only. THREE new tables, new guard functions and triggers, and the CREATE OR REPLACE of EXACTLY THREE
-- functions of company 0071 (the allowlist entries of MigrationSafety/ApprovedFunctionReplacements.cs, each bound to the checksum of this file): the rule function f_de1c4b3e, the cheque row guard f_35a92cd5 and the commit-time consistency function f_a2f1151a.
-- NO constraint, index, column or trigger of 0071 is removed or changed (the migration guard has no allow path for that): the register state CHECK (0..5), the log CHECK (from 0..4, to 1..5) and the log unique index (cheque, from state) are left as they are, so
--   * outgoing Returned reuses the existing state 4 (outgoing 0 to 4, bank refused; a reason is mandatory, enforced by an ADDITIVE trigger on the 0071 log);
--   * Stopped (outgoing reversal before presentation) is the existing state 5 Cancelled PLUS a mandatory, append-only stop mark with a reason, written in the transaction of the cancellation (owner question U1: a separate numeric state would need an allow path for removing a constraint);
--   * a re-presented cheque (incoming 4 to 0) leaves Portfolio again, which the 0071 log cannot record (unique cheque + from state): from the first re-presentation on, EVERY transition of that cheque is recorded in the new cycle transition log (sequence number, cycle number), and the 0071 log is frozen for it by an additive trigger.
-- DEFAULT OFF, FAIL CLOSED: a transition into Portfolio is accepted only while the NEWEST row of the per-company re-presentation setting says enabled; the setting table starts EMPTY (empty means disabled), an ENABLED version needs a legal validation reference (RP-04), an approver other than
-- the recorder AND a cap of 1 to 100 re-presentations (no 'unlimited': the cycle number is bounded at 101 by the log CHECK, so an uncapped cheque could be stranded; owner question O4 fixes the value), and the guard stamps the setting version it relied on. Nothing is seeded and nothing writes these tables in production (INERT).
-- RACE (accepted, documented): the setting is read at READ COMMITTED after the cheque row lock; a disabling version committed while a re-presentation is in flight does not stop that one transaction, which stamps the older (enabled) version it relied on (auditable). Disabling is prospective.
-- NOTHING POSTS: no journal entry, no stock effect, no receivable, payable or bank movement is written or read by anything here; "reversing the return entries per policy" is NOT implemented (posting is closed, D-214, D-618; owner question U4).
-- Runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT on the three new tables; never UPDATE, DELETE or TRUNCATE).
-- A cheque identity change (a separate, later migration; it is NOT company 0083, which is the migration stage persistence, and it has no number yet) is NOT touched: no identity column, the unique index of 0071 and the immutable-column list are copied word for word into the replaced row guard. If such a migration replaces that guard first, this file must be regenerated on top of its body (DESIGN section 5).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0085-cheque-represent-outgoing-states.cjs (logical dictionary: CompanySchema.ChequeRepresentOutgoing.cs). Do not edit by hand: re-run the generator.

-- RULE FUNCTION (replaces 0071, structural graph only, the SQL twin of C# ChequeStateMachine with re-presentation allowed): 0071 plus incoming 4 to 0 and outgoing 0 to 4. Whether 4 to 0 is ALLOWED is not decidable in an IMMUTABLE function: the setting is read by the cycle log guard below.
CREATE OR REPLACE FUNCTION f_de1c4b3e(dir smallint, from_state smallint, to_state smallint) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE dir
        WHEN 1 THEN (from_state = 0 AND to_state IN (1, 5)) OR (from_state = 1 AND to_state IN (2, 3, 4)) OR (from_state = 2 AND to_state IN (3, 4)) OR (from_state = 4 AND to_state = 0)
        WHEN 2 THEN from_state = 0 AND to_state IN (3, 4, 5)
        ELSE false END
$$;

-- RE-PRESENTATION SETTING (versioned, append-only, contiguous from 1; the newest version is in force; no row means disabled).
CREATE TABLE t_286be629 (
    c_50291aa6 bigint NOT NULL,
    c_ca25aad1 boolean NOT NULL,
    c_c6cf68f5 varchar(500) NULL,
    c_72e7c753 smallint NULL,
    c_97907845 uuid NOT NULL,
    c_8add759a uuid NULL,
    c_2fcbbeca varchar(64) NOT NULL,
    c_12bda5e7 char(64) NOT NULL,
    c_5bdac0b8 timestamptz NOT NULL,
    CONSTRAINT k_7571d337 PRIMARY KEY (c_50291aa6),
    CONSTRAINT k_b3b52e8f CHECK (c_50291aa6 >= 1 AND char_length(c_2fcbbeca) BETWEEN 8 AND 64 AND c_12bda5e7 ~ '^[0-9a-f]{64}$'
        AND (c_c6cf68f5 IS NULL OR (char_length(btrim(c_c6cf68f5)) BETWEEN 1 AND 500 AND c_c6cf68f5 !~ '[[:cntrl:]]' AND c_c6cf68f5 = btrim(c_c6cf68f5)))
        AND (c_72e7c753 IS NULL OR c_72e7c753 BETWEEN 1 AND 100)
        AND (NOT c_ca25aad1 OR (c_c6cf68f5 IS NOT NULL AND c_8add759a IS NOT NULL AND c_8add759a <> c_97907845 AND c_72e7c753 IS NOT NULL))),
    CONSTRAINT k_7523fb2f CHECK (c_97907845 <> '00000000-0000-0000-0000-000000000000'::uuid AND (c_8add759a IS NULL OR c_8add759a <> '00000000-0000-0000-0000-000000000000'::uuid))
);
CREATE UNIQUE INDEX k_168d437a ON t_286be629 (c_97907845, c_2fcbbeca);

CREATE FUNCTION f_d2584b24() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_version bigint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque re-presentation setting versions are append-only'; END IF;
    SELECT COALESCE(max(v.c_50291aa6), 0) INTO last_version FROM t_286be629 v;
    IF NEW.c_50291aa6 <> last_version + 1 THEN RAISE EXCEPTION 'cheque re-presentation setting versions are contiguous'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_1fb7753f BEFORE INSERT OR UPDATE OR DELETE ON t_286be629 FOR EACH ROW EXECUTE FUNCTION f_d2584b24();
CREATE TRIGGER r_e162deaf BEFORE TRUNCATE ON t_286be629 FOR EACH STATEMENT EXECUTE FUNCTION f_d2584b24();
REVOKE ALL ON TABLE t_286be629 FROM PUBLIC;

-- CYCLE TRANSITION LOG (append-only): every transition of a cheque from its first re-presentation on (the row leaving Returned for Portfolio is the first). seq_no is the gapless per-cheque order; cycle_no is 1 plus the number of EARLIER re-presentations
-- (the row 4 to 0 of cycle k is the last row of cycle k); a state is left at most once per cycle. A re-presentation row needs a reason and records the setting version the guard relied on.
CREATE TABLE t_3306153c (
    c_0458d2f9 uuid NOT NULL,
    c_da4e4d7d uuid NOT NULL,
    c_64c66169 bigint NOT NULL,
    c_d56d43f5 smallint NOT NULL,
    c_6f380635 smallint NOT NULL,
    c_ba1dc865 smallint NOT NULL,
    c_799aa355 varchar(64) NOT NULL,
    c_ae26b473 char(64) NOT NULL,
    c_e7c1c6f2 uuid NOT NULL,
    c_44560777 timestamptz NOT NULL,
    c_5c89f698 varchar(500) NULL,
    c_12b59252 bigint NULL,
    c_269dce2c bigint NOT NULL,
    CONSTRAINT k_4b9653a5 PRIMARY KEY (c_0458d2f9),
    CONSTRAINT k_6f84bc27 FOREIGN KEY (c_da4e4d7d) REFERENCES t_8fa91771 (c_292e2f1b),
    CONSTRAINT k_1a7b2bdf FOREIGN KEY (c_12b59252) REFERENCES t_286be629 (c_50291aa6),
    CONSTRAINT k_085240f3 CHECK (c_64c66169 >= 1 AND c_d56d43f5 BETWEEN 1 AND 101 AND c_6f380635 BETWEEN 0 AND 4 AND c_ba1dc865 BETWEEN 0 AND 5 AND c_6f380635 <> c_ba1dc865
        AND ((c_6f380635 = 4 AND c_ba1dc865 = 0) OR (c_6f380635 BETWEEN 0 AND 2 AND c_ba1dc865 BETWEEN 1 AND 5))
        AND char_length(c_799aa355) BETWEEN 8 AND 64 AND c_ae26b473 ~ '^[0-9a-f]{64}$'
        AND (c_5c89f698 IS NULL OR (char_length(btrim(c_5c89f698)) BETWEEN 1 AND 500 AND c_5c89f698 !~ '[[:cntrl:]]' AND c_5c89f698 = btrim(c_5c89f698)))
        AND ((c_ba1dc865 = 0 AND c_5c89f698 IS NOT NULL AND c_12b59252 IS NOT NULL) OR (c_ba1dc865 <> 0 AND c_12b59252 IS NULL))),
    CONSTRAINT k_70b78c23 UNIQUE (c_da4e4d7d, c_64c66169),
    CONSTRAINT k_78a1fb31 UNIQUE (c_da4e4d7d, c_d56d43f5, c_6f380635),
    CONSTRAINT k_a2129610 UNIQUE (c_da4e4d7d, c_799aa355)
);
CREATE INDEX k_7c473306 ON t_3306153c (c_da4e4d7d);

CREATE FUNCTION f_1f597df0() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint; cur smallint; cnt bigint; reps bigint; ver bigint; en boolean; maxrep smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque cycle transition records are append-only'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cheque transitions are written at READ COMMITTED only'; END IF;
    SELECT c.c_32d7db02, c.c_54a66c5d INTO dir, cur FROM t_8fa91771 c WHERE c.c_292e2f1b = NEW.c_da4e4d7d FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the cheque does not exist'; END IF;
    IF cur <> NEW.c_6f380635 THEN RAISE EXCEPTION 'the transition does not leave the current state of the cheque'; END IF;
    IF NOT f_de1c4b3e(dir, NEW.c_6f380635, NEW.c_ba1dc865) THEN RAISE EXCEPTION 'illegal cheque state transition'; END IF;
    IF EXISTS (SELECT 1 FROM t_97a73d15 o WHERE o.c_b899aa0c = NEW.c_da4e4d7d AND o.c_d74ce89d = NEW.c_799aa355) THEN RAISE EXCEPTION 'the idempotency key was already used by a transition of this cheque in the original log'; END IF;
    SELECT count(*), count(*) FILTER (WHERE t.c_ba1dc865 = 0) INTO cnt, reps FROM t_3306153c t WHERE t.c_da4e4d7d = NEW.c_da4e4d7d;
    IF NEW.c_64c66169 <> cnt + 1 THEN RAISE EXCEPTION 'cheque cycle transition numbers are gapless'; END IF;
    IF NEW.c_d56d43f5 <> reps + 1 THEN RAISE EXCEPTION 'the cycle number is one plus the number of earlier re-presentations'; END IF;
    IF NEW.c_ba1dc865 = 0 THEN
        SELECT v.c_50291aa6, v.c_ca25aad1, v.c_72e7c753 INTO ver, en, maxrep FROM t_286be629 v ORDER BY v.c_50291aa6 DESC LIMIT 1;
        IF NOT FOUND OR NOT en THEN RAISE EXCEPTION 're-presentation of returned cheques is not enabled for this company'; END IF;
        IF maxrep IS NULL OR reps + 1 > maxrep THEN RAISE EXCEPTION 'the maximum number of re-presentations of a cheque is reached'; END IF;
        NEW.c_12b59252 := ver;
    ELSE
        IF reps = 0 THEN RAISE EXCEPTION 'a first-cycle transition is recorded in the original cheque transition log'; END IF;
    END IF;
    NEW.c_269dce2c := txid_current();
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_18778a50 BEFORE INSERT OR UPDATE OR DELETE ON t_3306153c FOR EACH ROW EXECUTE FUNCTION f_1f597df0();
CREATE TRIGGER r_d29615df BEFORE TRUNCATE ON t_3306153c FOR EACH STATEMENT EXECUTE FUNCTION f_1f597df0();
REVOKE ALL ON TABLE t_3306153c FROM PUBLIC;

-- ADDITIVE trigger on the 0071 log (no function of 0071 is replaced for this): after the first re-presentation the 0071 log takes no more rows for that cheque (its unique index would let some slip through; they would escape the cycle numbering), and an
-- OUTGOING Returned (0 to 4) needs a reason (the note). The cheque row is locked first, like every guard of the register.
CREATE FUNCTION f_43824b64() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint;
BEGIN
    SELECT c.c_32d7db02 INTO dir FROM t_8fa91771 c WHERE c.c_292e2f1b = NEW.c_b899aa0c FOR UPDATE;
    IF NOT FOUND THEN RETURN NEW; END IF;
    IF EXISTS (SELECT 1 FROM t_3306153c t WHERE t.c_da4e4d7d = NEW.c_b899aa0c) THEN RAISE EXCEPTION 'after a re-presentation every transition is recorded in the cheque cycle transition log'; END IF;
    IF dir = 2 AND NEW.c_83ec307d = 4 AND NEW.c_7a3cd79d IS NULL THEN RAISE EXCEPTION 'an outgoing returned transition needs a reason'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_917a3109 BEFORE INSERT ON t_97a73d15 FOR EACH ROW EXECUTE FUNCTION f_43824b64();

-- CHEQUE row guard (replaces 0071, the same body word for word except the last check): a state change needs a transition record of THIS transaction in the 0071 log OR the NEWEST row of the cycle log (it must be the newest, review N-H1: in a transaction that spans several cycles any earlier row with the same
-- from and to would otherwise license a register change that has no row of its own; each transition is therefore the row first and the register change immediately after it).
CREATE OR REPLACE FUNCTION f_35a92cd5() RETURNS trigger LANGUAGE plpgsql AS $$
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
    IF NOT (EXISTS (SELECT 1 FROM t_97a73d15 t WHERE t.c_b899aa0c = OLD.c_292e2f1b AND t.c_63e99253 = OLD.c_54a66c5d AND t.c_83ec307d = NEW.c_54a66c5d AND t.c_e5b0ee14 = txid_current())
         OR EXISTS (SELECT 1 FROM t_3306153c t WHERE t.c_da4e4d7d = OLD.c_292e2f1b AND t.c_6f380635 = OLD.c_54a66c5d AND t.c_ba1dc865 = NEW.c_54a66c5d AND t.c_269dce2c = txid_current()
               AND t.c_64c66169 = (SELECT max(u.c_64c66169) FROM t_3306153c u WHERE u.c_da4e4d7d = OLD.c_292e2f1b))) THEN
        RAISE EXCEPTION 'a cheque state changes only together with its transition record';
    END IF;
    RETURN NEW;
END;
$$;

-- COMMIT-TIME CONSISTENCY (replaces 0071; the first-cycle branch is the old body unchanged): the revision equals the number of rows of BOTH logs plus one; without cycle rows the state is the target of the newest 0071 row (or Portfolio without any row);
-- with cycle rows the first cycle ended in Returned, the cycle sequence has no gap, it is a CONTINUOUS CHAIN (the first row leaves Returned, every row leaves the state the previous row entered; review N-H1) and the state is the target of the newest cycle row.
CREATE OR REPLACE FUNCTION f_a2f1151a(cid uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    cur smallint; rev bigint; n bigint; k bigint; newest smallint; lastold smallint; maxseq bigint;
BEGIN
    SELECT c.c_54a66c5d, c.c_2a4b1592 INTO cur, rev FROM t_8fa91771 c WHERE c.c_292e2f1b = cid;
    IF NOT FOUND THEN RAISE EXCEPTION 'a cheque transition names no cheque'; END IF;
    SELECT count(*) INTO n FROM t_97a73d15 t WHERE t.c_b899aa0c = cid;
    SELECT count(*), COALESCE(max(t.c_64c66169), 0) INTO k, maxseq FROM t_3306153c t WHERE t.c_da4e4d7d = cid;
    IF rev <> n + k + 1 THEN RAISE EXCEPTION 'the cheque revision does not match its transition log'; END IF;
    IF k = 0 THEN
        IF n = 0 THEN
            IF cur <> 0 THEN RAISE EXCEPTION 'a cheque without a transition record is in the portfolio state'; END IF;
        ELSE
            SELECT t.c_83ec307d INTO newest FROM t_97a73d15 t WHERE t.c_b899aa0c = cid ORDER BY t.c_63e99253 DESC LIMIT 1;
            IF cur <> newest THEN RAISE EXCEPTION 'the cheque state does not match its newest transition record'; END IF;
        END IF;
    ELSE
        SELECT t.c_83ec307d INTO lastold FROM t_97a73d15 t WHERE t.c_b899aa0c = cid ORDER BY t.c_63e99253 DESC LIMIT 1;
        IF lastold IS DISTINCT FROM 4 THEN RAISE EXCEPTION 'a re-presented cheque did not leave its first cycle in the returned state'; END IF;
        IF maxseq <> k THEN RAISE EXCEPTION 'the cheque cycle transition log has a gap'; END IF;
        IF NOT EXISTS (SELECT 1 FROM t_3306153c t WHERE t.c_da4e4d7d = cid AND t.c_64c66169 = 1 AND t.c_6f380635 = 4) THEN RAISE EXCEPTION 'the cheque cycle transition log does not start at the returned state'; END IF;
        IF EXISTS (SELECT 1 FROM t_3306153c t JOIN t_3306153c p ON p.c_da4e4d7d = t.c_da4e4d7d AND p.c_64c66169 = t.c_64c66169 - 1 WHERE t.c_da4e4d7d = cid AND t.c_6f380635 <> p.c_ba1dc865) THEN RAISE EXCEPTION 'the cheque cycle transition log is not a continuous chain'; END IF;
        SELECT t.c_ba1dc865 INTO newest FROM t_3306153c t WHERE t.c_da4e4d7d = cid ORDER BY t.c_64c66169 DESC LIMIT 1;
        IF cur <> newest THEN RAISE EXCEPTION 'the cheque state does not match its newest transition record'; END IF;
    END IF;
END;
$$;
CREATE FUNCTION f_a74ab808() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_a2f1151a(NEW.c_da4e4d7d);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_6eafc9a6 AFTER INSERT ON t_3306153c DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_a74ab808();

-- STOP MARK (append-only, one per cheque): the annotation that makes an OUTGOING cancellation a Stopped one (reversal before presentation). The state stays 5; the mark needs a reason and the cancellation (0 to 5) in the SAME transaction.
-- No legal condition of a stop payment is encoded (owner question U5).
CREATE TABLE t_a49f6089 (
    c_9272761b uuid NOT NULL,
    c_3fafd68b varchar(500) NOT NULL,
    c_985c336d uuid NOT NULL,
    c_dacf61b8 timestamptz NOT NULL,
    CONSTRAINT k_c1b5a500 PRIMARY KEY (c_9272761b),
    CONSTRAINT k_faa008c7 FOREIGN KEY (c_9272761b) REFERENCES t_8fa91771 (c_292e2f1b),
    CONSTRAINT k_7d852246 CHECK (char_length(btrim(c_3fafd68b)) BETWEEN 1 AND 500 AND c_3fafd68b !~ '[[:cntrl:]]' AND c_3fafd68b = btrim(c_3fafd68b))
);
CREATE FUNCTION f_035d678b() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint; cur smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque stop marks are append-only'; END IF;
    SELECT c.c_32d7db02, c.c_54a66c5d INTO dir, cur FROM t_8fa91771 c WHERE c.c_292e2f1b = NEW.c_9272761b FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the cheque does not exist'; END IF;
    IF dir <> 2 OR cur <> 5 THEN RAISE EXCEPTION 'a stop mark belongs to a cancelled outgoing cheque'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_97a73d15 t WHERE t.c_b899aa0c = NEW.c_9272761b AND t.c_63e99253 = 0 AND t.c_83ec307d = 5 AND t.c_e5b0ee14 = txid_current()) THEN
        RAISE EXCEPTION 'a stop mark is written in the transaction of the cancellation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_8b8414af BEFORE INSERT OR UPDATE OR DELETE ON t_a49f6089 FOR EACH ROW EXECUTE FUNCTION f_035d678b();
CREATE TRIGGER r_716a385b BEFORE TRUNCATE ON t_a49f6089 FOR EACH STATEMENT EXECUTE FUNCTION f_035d678b();
-- a stop mark kept after a rollback to a savepoint of the cancellation would leave a mark on a cheque that is not cancelled: checked at COMMIT
CREATE FUNCTION f_e1c8c8a0() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_8fa91771 c WHERE c.c_292e2f1b = NEW.c_9272761b AND c.c_54a66c5d = 5 AND c.c_32d7db02 = 2) THEN RAISE EXCEPTION 'a stop mark belongs to a cancelled outgoing cheque'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_5f4706a0 AFTER INSERT ON t_a49f6089 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_e1c8c8a0();
REVOKE ALL ON TABLE t_a49f6089 FROM PUBLIC;
