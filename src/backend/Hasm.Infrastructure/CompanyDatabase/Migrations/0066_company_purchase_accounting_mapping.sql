-- Migration 0066: purchase accounting mapping (Phase 3.15 slice S4a, design docs/PHASE-3.15-S4A-PLAN.md, owner decision D-313 Q-P1 A, D-202 pattern, D-258 LQ-9 and LQ-12). Forward-only and ADDITIVE: FOUR new tables, one
-- rule function and their guard functions; no existing function, table or row is replaced, read for any journal or modified, nothing is seeded and NOTHING POSTS: no application path reads these tables for any journal, stock
-- movement or document approval yet (the purchase posting slices S4 to S8 will, after their own review and the activation conditions of docs/PHASE-3.15.md section 6).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0066-purchase-accounting-mapping.cjs (logical dictionary: CompanySchema.PurchaseAccounting.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: ONE company-wide, versioned, independently approved mapping with
--   * the GRNI account (goods received not invoiced; required), the purchase RETURN CLEARING account and the CHARGE CLEARING account (both optional: absent means the feature that needs it stays refused, fail closed);
--   * TAX DECLARATION rows, one per tax definition: the company's explicit recoverability declaration, 1 fully recoverable (the input tax account is required) or 2 zero-rated or exempt (no account); a non-recoverable or
--     partly recoverable declaration is NOT in the closed set (D-258 LQ-12, plan section 6: refused until a recoverability model is reviewed).
-- A mapping is drafted, edited only while a draft, submitted, then approved or rejected (or cancelled) by someone who is not its creator, last editor or submitter (D-206). Approval appends an immutable, contiguously numbered
-- version with its tax rows, a content hash recomputed by PostgreSQL and the id of its approval audit event. There is NO seed, NO default and NO per-document override; the effective version is the highest one.
-- Account rules judged by PostgreSQL when a version is written (function below): every account exists, is postable (not a group) and active, is not limited to a foreign currency, is NOT an inventory account of any inventory
-- accounting version, NOT bound to a cash or bank account and NOT the control account of a party role; the clearing accounts are pairwise different and an input tax account differs from all three. The account TYPE is the company's
-- choice (landed-cost contract section 9, LQ-9 OPEN): it is not judged here (owner question Q1 of the plan).

-- the account rules in ONE place: returns the stable refusal code, or NULL when the account may be used
CREATE FUNCTION f_f05b684e(acct uuid) RETURNS text LANGUAGE plpgsql STABLE AS $$
DECLARE
    is_group boolean;
    is_active boolean;
    policy smallint;
    cur text;
    base_cur text;
BEGIN
    SELECT x.c_57d34c8a, x.c_9761052f, x.c_dfab26fd, btrim(x.c_76c4ece0::text) INTO is_group, is_active, policy, cur FROM t_11d107a9 x WHERE x.c_29a86598 = acct;
    IF NOT FOUND THEN RETURN 'account_not_found'; END IF;
    IF is_group THEN RETURN 'account_not_postable'; END IF;
    IF NOT is_active THEN RETURN 'account_inactive'; END IF;
    IF policy = 3 THEN
        SELECT btrim(c.c_6da45b20::text) INTO base_cur FROM t_f5bc326a c WHERE c.c_5cdc1bc7;
        IF cur IS DISTINCT FROM base_cur THEN RETURN 'account_currency_not_base'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM t_a78f5224 v WHERE v.c_924e88aa = acct)
       OR EXISTS (SELECT 1 FROM t_af40caae g WHERE g.c_f406a771 = acct) THEN RETURN 'account_is_inventory'; END IF;
    IF EXISTS (SELECT 1 FROM t_1f78861e k WHERE k.c_320d83b3 = acct) THEN RETURN 'account_is_cash_bank'; END IF;
    IF EXISTS (SELECT 1 FROM t_167d29f0 p WHERE p.c_47108498 = acct) THEN RETURN 'account_is_party_control'; END IF;
    RETURN NULL;
END;
$$;

CREATE TABLE t_b76acc8f (
    c_e0ac7f03 uuid NOT NULL,
    c_f29ecab1 smallint NOT NULL,
    c_35f8734e bigint NOT NULL,
    c_2d975855 text NULL,
    c_2b8fdad8 uuid NOT NULL,
    c_caffdeed uuid NULL,
    c_bc299cd4 uuid NULL,
    c_1baf9b6d uuid NOT NULL,
    c_bcaf0245 timestamptz NOT NULL,
    c_4f92a961 uuid NOT NULL,
    c_7708baa6 timestamptz NOT NULL,
    c_b043aaa8 uuid NULL,
    c_e192a4d9 timestamptz NULL,
    c_71b2eb75 uuid NULL,
    c_211eeffc timestamptz NULL,
    c_9430702b text NULL,
    CONSTRAINT k_59f3a85a PRIMARY KEY (c_e0ac7f03),
    CONSTRAINT k_18eaa2e5 FOREIGN KEY (c_2b8fdad8) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_10880d02 FOREIGN KEY (c_caffdeed) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_aa4df377 FOREIGN KEY (c_bc299cd4) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_75580b0b CHECK (
        c_f29ecab1 IN (1, 2, 3, 4, 5) AND c_35f8734e >= 1
        AND (c_2d975855 IS NULL OR char_length(btrim(c_2d975855)) BETWEEN 1 AND 500)
        AND (c_f29ecab1 NOT IN (2, 3, 4) OR (c_b043aaa8 IS NOT NULL AND c_e192a4d9 IS NOT NULL))
        AND (c_f29ecab1 NOT IN (3, 4) OR (c_71b2eb75 IS NOT NULL AND c_211eeffc IS NOT NULL))
        AND (c_f29ecab1 <> 4 OR (c_9430702b IS NOT NULL AND char_length(btrim(c_9430702b)) BETWEEN 1 AND 500))
        AND (c_caffdeed IS NULL OR c_caffdeed <> c_2b8fdad8)
        AND (c_bc299cd4 IS NULL OR c_bc299cd4 <> c_2b8fdad8)
        AND (c_caffdeed IS NULL OR c_bc299cd4 IS NULL OR c_caffdeed <> c_bc299cd4)
    )
);
CREATE INDEX k_0b08b330 ON t_b76acc8f (c_f29ecab1);

CREATE FUNCTION f_75ab9105() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'purchase mapping drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a purchase mapping draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_f29ecab1 <> 1 OR NEW.c_35f8734e <> 1 THEN RAISE EXCEPTION 'a new purchase mapping draft is a draft at revision 1'; END IF;
        IF NEW.c_4f92a961 <> NEW.c_1baf9b6d THEN RAISE EXCEPTION 'a new purchase mapping draft is last edited by its creator'; END IF;
        IF NEW.c_b043aaa8 IS NOT NULL OR NEW.c_e192a4d9 IS NOT NULL OR NEW.c_71b2eb75 IS NOT NULL
           OR NEW.c_211eeffc IS NOT NULL OR NEW.c_9430702b IS NOT NULL THEN
            RAISE EXCEPTION 'a new purchase mapping draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_e0ac7f03 <> OLD.c_e0ac7f03 OR NEW.c_1baf9b6d <> OLD.c_1baf9b6d
       OR NEW.c_bcaf0245 <> OLD.c_bcaf0245 THEN
        RAISE EXCEPTION 'the creation stamp of a purchase mapping draft never changes';
    END IF;
    IF NEW.c_35f8734e <> OLD.c_35f8734e + 1 THEN RAISE EXCEPTION 'the revision of a purchase mapping draft rises by exactly one'; END IF;
    IF NOT (OLD.c_f29ecab1 = 1 AND NEW.c_f29ecab1 IN (1, 2, 5)
         OR OLD.c_f29ecab1 = 2 AND NEW.c_f29ecab1 IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a purchase mapping draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.c_f29ecab1 <> 1 AND (NEW.c_b043aaa8 IS DISTINCT FROM OLD.c_b043aaa8
       OR NEW.c_e192a4d9 IS DISTINCT FROM OLD.c_e192a4d9) THEN
        RAISE EXCEPTION 'the submitter of a purchase mapping draft never changes after the submit';
    END IF;
    IF NEW.c_f29ecab1 IN (1, 2) AND (NEW.c_71b2eb75 IS NOT NULL OR NEW.c_211eeffc IS NOT NULL) THEN
        RAISE EXCEPTION 'a purchase mapping draft that is not decided has no decision';
    END IF;
    IF NEW.c_f29ecab1 = 5 AND (NEW.c_71b2eb75 IS NOT NULL OR NEW.c_211eeffc IS NOT NULL
       OR NEW.c_9430702b IS NOT NULL OR (OLD.c_f29ecab1 = 1 AND (NEW.c_b043aaa8 IS NOT NULL OR NEW.c_e192a4d9 IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled purchase mapping draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.c_f29ecab1 = 1 AND (NEW.c_b043aaa8 IS NOT NULL OR NEW.c_e192a4d9 IS NOT NULL) THEN
        RAISE EXCEPTION 'a purchase mapping draft that was never submitted has no submitter';
    END IF;
    IF OLD.c_f29ecab1 <> 1 AND (NEW.c_2d975855 IS DISTINCT FROM OLD.c_2d975855
       OR NEW.c_4f92a961 <> OLD.c_4f92a961
       OR NEW.c_2b8fdad8 <> OLD.c_2b8fdad8
       OR NEW.c_caffdeed IS DISTINCT FROM OLD.c_caffdeed
       OR NEW.c_bc299cd4 IS DISTINCT FROM OLD.c_bc299cd4) THEN
        RAISE EXCEPTION 'only a draft purchase mapping is edited';
    END IF;
    IF NEW.c_f29ecab1 = 3 AND NEW.c_71b2eb75 IN (NEW.c_1baf9b6d, NEW.c_4f92a961, NEW.c_b043aaa8) THEN
        RAISE EXCEPTION 'the approver of a purchase mapping differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_d8622809 BEFORE INSERT OR UPDATE OR DELETE ON t_b76acc8f FOR EACH ROW EXECUTE FUNCTION f_75ab9105();
CREATE TRIGGER r_1e81ff5f BEFORE TRUNCATE ON t_b76acc8f FOR EACH STATEMENT EXECUTE FUNCTION f_75ab9105();
REVOKE ALL ON TABLE t_b76acc8f FROM PUBLIC;

CREATE TABLE t_d803247b (
    c_6a2d8cfe uuid NOT NULL,
    c_b54db6ca uuid NOT NULL,
    c_a882c47f smallint NOT NULL,
    c_5e74b8b5 uuid NULL,
    CONSTRAINT k_265b6f48 PRIMARY KEY (c_6a2d8cfe, c_b54db6ca),
    CONSTRAINT k_137e91ea FOREIGN KEY (c_6a2d8cfe) REFERENCES t_b76acc8f (c_e0ac7f03),
    CONSTRAINT k_2edcba64 FOREIGN KEY (c_b54db6ca) REFERENCES t_e04d482b (c_0139c549),
    CONSTRAINT k_762c0a8c FOREIGN KEY (c_5e74b8b5) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_1c4d0494 CHECK (
        c_a882c47f IN (1, 2)
        AND ((c_a882c47f = 1) = (c_5e74b8b5 IS NOT NULL))
    )
);

-- the tax rows of a draft change only while the draft is a draft AND only in a transaction that also wrote the draft row (its revision and last editor), so the person who changed the rows is always the recorded last editor the approver must differ from
CREATE FUNCTION f_27b169b5() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    did uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'purchase mapping draft tax rows are never emptied as a whole'; END IF;
    did := CASE WHEN TG_OP = 'DELETE' THEN OLD.c_6a2d8cfe ELSE NEW.c_6a2d8cfe END;
    SELECT d.c_f29ecab1 INTO st FROM t_b76acc8f d WHERE d.c_e0ac7f03 = did;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tax rows of a purchase mapping draft change only while it is a draft'; END IF;
    -- the draft row (its revision and last editor) must have been inserted or updated in THIS transaction (xmin equals the current transaction id, the precedent of migrations 0022 and 0049; inside a savepoint the xmin is a subtransaction id, so such a write is refused, fail closed)
    IF NOT EXISTS (SELECT 1 FROM t_b76acc8f d WHERE d.c_e0ac7f03 = did AND d.xmin::text = (txid_current() & 4294967295)::text) THEN
        RAISE EXCEPTION 'the tax rows of a purchase mapping draft change only in the transaction that wrote its revision and last editor';
    END IF;
    IF TG_OP = 'UPDATE' AND (NEW.c_6a2d8cfe <> OLD.c_6a2d8cfe OR NEW.c_b54db6ca <> OLD.c_b54db6ca) THEN
        RAISE EXCEPTION 'a purchase mapping tax row keeps its draft and its tax';
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END;
$$;
CREATE TRIGGER r_9a907b6b BEFORE INSERT OR UPDATE OR DELETE ON t_d803247b FOR EACH ROW EXECUTE FUNCTION f_27b169b5();
CREATE TRIGGER r_de13aa70 BEFORE TRUNCATE ON t_d803247b FOR EACH STATEMENT EXECUTE FUNCTION f_27b169b5();
REVOKE ALL ON TABLE t_d803247b FROM PUBLIC;

-- the APPROVED versions: append-only; the effective version of the company is its highest version. TxId ties the tax rows to the transaction that wrote the version.
CREATE TABLE t_afe6d698 (
    c_1029c4ec uuid NOT NULL,
    c_3ed12f4b integer NOT NULL,
    c_60375fdb uuid NOT NULL,
    c_06736b5f text NULL,
    c_6330780d uuid NOT NULL,
    c_c41c1480 uuid NULL,
    c_54afeae3 uuid NULL,
    c_9c8b4a24 uuid NOT NULL,
    c_bb9a02a8 uuid NOT NULL,
    c_d416b644 uuid NOT NULL,
    c_d544f1bb timestamptz NOT NULL,
    c_7380bfee uuid NOT NULL,
    c_0d7f47a5 timestamptz NOT NULL,
    c_e7789cfa integer NOT NULL,
    c_dfddb343 char(64) NOT NULL,
    c_be4227d9 uuid NOT NULL,
    c_d0dc194e bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_6986abfd PRIMARY KEY (c_1029c4ec),
    CONSTRAINT k_c5c05813 FOREIGN KEY (c_60375fdb) REFERENCES t_b76acc8f (c_e0ac7f03),
    CONSTRAINT k_ad64a4d9 FOREIGN KEY (c_6330780d) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_954a8cf9 FOREIGN KEY (c_c41c1480) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_309e7a85 FOREIGN KEY (c_54afeae3) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_a0462009 UNIQUE (c_3ed12f4b),
    CONSTRAINT k_205be700 UNIQUE (c_60375fdb),
    CONSTRAINT k_33d2c1b8 CHECK (
        c_3ed12f4b >= 1 AND c_e7789cfa >= 0
        AND (c_06736b5f IS NULL OR char_length(btrim(c_06736b5f)) BETWEEN 1 AND 500)
        AND c_7380bfee NOT IN (c_9c8b4a24, c_bb9a02a8, c_d416b644)
        AND c_dfddb343 ~ '^[0-9a-f]{64}$'
        AND (c_c41c1480 IS NULL OR c_c41c1480 <> c_6330780d)
        AND (c_54afeae3 IS NULL OR c_54afeae3 <> c_6330780d)
        AND (c_c41c1480 IS NULL OR c_54afeae3 IS NULL OR c_c41c1480 <> c_54afeae3)
    )
);
CREATE FUNCTION f_90460db4() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved purchase accounting mapping versions are append-only';
END;
$$;
CREATE TRIGGER r_06e1fc57 BEFORE UPDATE OR DELETE ON t_afe6d698 FOR EACH ROW EXECUTE FUNCTION f_90460db4();
CREATE TRIGGER r_49938c0a BEFORE TRUNCATE ON t_afe6d698 FOR EACH STATEMENT EXECUTE FUNCTION f_90460db4();

-- BEFORE INSERT: contiguity, the approved draft (content included), the account rules of the three header accounts, the approval audit event. The messages that are codes are mapped by the service.
CREATE FUNCTION f_2602bb21() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
    code text;
    acct uuid;
BEGIN
    IF NEW.c_d0dc194e <> txid_current() THEN RAISE EXCEPTION 'a version carries the id of the transaction that writes it'; END IF;
    SELECT max(v.c_3ed12f4b) INTO prev_version FROM t_afe6d698 v;
    IF NEW.c_3ed12f4b <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'version_conflict'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_b76acc8f d WHERE d.c_e0ac7f03 = NEW.c_60375fdb AND d.c_f29ecab1 = 3
                   AND d.c_2d975855 IS NOT DISTINCT FROM NEW.c_06736b5f
                   AND d.c_2b8fdad8 = NEW.c_6330780d
                   AND d.c_caffdeed IS NOT DISTINCT FROM NEW.c_c41c1480
                   AND d.c_bc299cd4 IS NOT DISTINCT FROM NEW.c_54afeae3
                   AND d.c_1baf9b6d = NEW.c_9c8b4a24 AND d.c_4f92a961 = NEW.c_bb9a02a8
                   AND d.c_b043aaa8 = NEW.c_d416b644 AND d.c_e192a4d9 = NEW.c_d544f1bb
                   AND d.c_71b2eb75 = NEW.c_7380bfee AND d.c_211eeffc = NEW.c_0d7f47a5) THEN
        RAISE EXCEPTION 'a version is the content of its approved draft';
    END IF;
    FOREACH acct IN ARRAY ARRAY[NEW.c_6330780d, NEW.c_c41c1480, NEW.c_54afeae3] LOOP
        IF acct IS NOT NULL THEN
            code := f_f05b684e(acct);
            IF code IS NOT NULL THEN RAISE EXCEPTION '%', code; END IF;
        END IF;
    END LOOP;
    IF NOT EXISTS (SELECT 1 FROM t_2db8cf1f a WHERE a.c_ef116a9d = NEW.c_be4227d9 AND a.c_4c6c6496 = 2323
                   AND a.c_629e971c = NEW.c_1029c4ec) THEN
        RAISE EXCEPTION 'a version names its approval audit event';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_3bc64b4b BEFORE INSERT ON t_afe6d698 FOR EACH ROW EXECUTE FUNCTION f_2602bb21();
REVOKE ALL ON TABLE t_afe6d698 FROM PUBLIC;

CREATE TABLE t_d60d088a (
    c_3ee480e1 uuid NOT NULL,
    c_1731a1f6 uuid NOT NULL,
    c_9a65d7b2 smallint NOT NULL,
    c_8af1fe08 uuid NULL,
    CONSTRAINT k_6ce2c560 PRIMARY KEY (c_3ee480e1, c_1731a1f6),
    CONSTRAINT k_74c6a16f FOREIGN KEY (c_3ee480e1) REFERENCES t_afe6d698 (c_1029c4ec),
    CONSTRAINT k_6791fc52 FOREIGN KEY (c_1731a1f6) REFERENCES t_e04d482b (c_0139c549),
    CONSTRAINT k_5e2bc2a8 FOREIGN KEY (c_8af1fe08) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_7df5430c CHECK (
        c_9a65d7b2 IN (1, 2)
        AND ((c_9a65d7b2 = 1) = (c_8af1fe08 IS NOT NULL))
    )
);

-- append-only
CREATE FUNCTION f_2b244dd5() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved purchase accounting mapping tax rows are append-only';
END;
$$;
CREATE TRIGGER r_cc90d8b3 BEFORE UPDATE OR DELETE ON t_d60d088a FOR EACH ROW EXECUTE FUNCTION f_2b244dd5();
CREATE TRIGGER r_48043ddd BEFORE TRUNCATE ON t_d60d088a FOR EACH STATEMENT EXECUTE FUNCTION f_2b244dd5();

-- BEFORE INSERT of a tax row: only in the transaction that wrote its version; the tax definition is active; the input tax account passes the account rules and differs from the three header accounts. The messages that are codes are mapped by the service.
CREATE FUNCTION f_d7b9626c() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    code text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_afe6d698 v WHERE v.c_1029c4ec = NEW.c_3ee480e1 AND v.c_d0dc194e = txid_current()) THEN
        RAISE EXCEPTION 'version tax rows are written only in the transaction that wrote their version';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM t_e04d482b t WHERE t.c_0139c549 = NEW.c_1731a1f6 AND t.c_e902abc4) THEN RAISE EXCEPTION 'tax_not_active'; END IF;
    -- the row must be a row of the approved draft of this version (same tax, recoverability and account) and the version must not hold its counted rows already: no row is ever added to a version that was approved without it
    IF NOT EXISTS (SELECT 1 FROM t_afe6d698 v JOIN t_d803247b d ON d.c_6a2d8cfe = v.c_60375fdb
                   WHERE v.c_1029c4ec = NEW.c_3ee480e1 AND d.c_b54db6ca = NEW.c_1731a1f6
                   AND d.c_a882c47f = NEW.c_9a65d7b2 AND d.c_5e74b8b5 IS NOT DISTINCT FROM NEW.c_8af1fe08) THEN
        RAISE EXCEPTION 'a version tax row is a row of its approved draft';
    END IF;
    IF (SELECT count(*) FROM t_d60d088a x WHERE x.c_3ee480e1 = NEW.c_3ee480e1)
       >= (SELECT v.c_e7789cfa FROM t_afe6d698 v WHERE v.c_1029c4ec = NEW.c_3ee480e1) THEN
        RAISE EXCEPTION 'a version holds exactly its counted tax rows';
    END IF;
    IF NEW.c_8af1fe08 IS NOT NULL THEN
        code := f_f05b684e(NEW.c_8af1fe08);
        IF code IS NOT NULL THEN RAISE EXCEPTION '%', code; END IF;
        IF EXISTS (SELECT 1 FROM t_afe6d698 v WHERE v.c_1029c4ec = NEW.c_3ee480e1
                   AND NEW.c_8af1fe08 IN (v.c_6330780d, v.c_c41c1480, v.c_54afeae3)) THEN
            RAISE EXCEPTION 'accounts_must_differ';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_0bdf52f5 BEFORE INSERT ON t_d60d088a FOR EACH ROW EXECUTE FUNCTION f_d7b9626c();
REVOKE ALL ON TABLE t_d60d088a FROM PUBLIC;

-- at COMMIT (DEFERRED): a version carries exactly its counted tax rows, they are exactly the tax rows of its approved draft, and the stored hash is the hash of the content
CREATE FUNCTION f_055a47ad() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cnt integer;
    text_taxes text;
BEGIN
    SELECT count(*) INTO cnt FROM t_d60d088a t WHERE t.c_3ee480e1 = NEW.c_1029c4ec;
    IF cnt <> NEW.c_e7789cfa THEN RAISE EXCEPTION 'a version carries exactly its counted tax rows'; END IF;
    IF EXISTS ((SELECT l.c_1731a1f6, l.c_9a65d7b2, l.c_8af1fe08 FROM t_d60d088a l WHERE l.c_3ee480e1 = NEW.c_1029c4ec
                EXCEPT SELECT d.c_b54db6ca, d.c_a882c47f, d.c_5e74b8b5 FROM t_d803247b d WHERE d.c_6a2d8cfe = NEW.c_60375fdb)
               UNION ALL
               (SELECT d.c_b54db6ca, d.c_a882c47f, d.c_5e74b8b5 FROM t_d803247b d WHERE d.c_6a2d8cfe = NEW.c_60375fdb
                EXCEPT SELECT l.c_1731a1f6, l.c_9a65d7b2, l.c_8af1fe08 FROM t_d60d088a l WHERE l.c_3ee480e1 = NEW.c_1029c4ec)) THEN
        RAISE EXCEPTION 'the tax rows of a version are the tax rows of its approved draft';
    END IF;
    SELECT COALESCE(string_agg(l.c_1731a1f6::text || ',' || l.c_9a65d7b2::text || ',' || COALESCE(l.c_8af1fe08::text, '-'),
                      ';' ORDER BY l.c_1731a1f6::text COLLATE "C"), '') INTO text_taxes
      FROM t_d60d088a l WHERE l.c_3ee480e1 = NEW.c_1029c4ec;
    IF NEW.c_dfddb343 <> encode(sha256(convert_to(
         NEW.c_3ed12f4b::text || '|' || COALESCE(octet_length(convert_to(NEW.c_06736b5f, 'UTF8'))::text || ':' || NEW.c_06736b5f, '-') || '|'
         || NEW.c_6330780d::text || ',' || COALESCE(NEW.c_c41c1480::text, '-') || ',' || COALESCE(NEW.c_54afeae3::text, '-')
         || '|' || text_taxes, 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a version is the hash of its content';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_49b1b8ab AFTER INSERT ON t_afe6d698 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_055a47ad();
