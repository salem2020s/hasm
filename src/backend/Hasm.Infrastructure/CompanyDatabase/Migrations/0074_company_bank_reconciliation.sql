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
