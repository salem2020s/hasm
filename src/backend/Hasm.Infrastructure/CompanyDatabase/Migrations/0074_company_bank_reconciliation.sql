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
