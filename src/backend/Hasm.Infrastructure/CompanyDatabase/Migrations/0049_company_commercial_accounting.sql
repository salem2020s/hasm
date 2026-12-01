-- Migration 0049: commercial accounting mapping and recognition policies (Phase 3.13 S4a, design docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md, owner decisions D-322). Forward-only and ADDITIVE: FOUR new tables and their guard
-- functions; no existing function, table or row is replaced, read or modified, nothing is seeded and NOTHING POSTS: no application path reads these tables for any journal yet (the effect slices S4d to S4f do, after their own review).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0049-commercial-accounting.cjs (logical dictionary: CompanySchema.CommercialAccounting.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (owner decisions D-322): per company and per commercial document type ONE row of an explicit, versioned, independently approved mapping and policy set:
--   * REVENUE recognition trigger 1 invoice approval, 2 delivery approval (delivery-based needs an UNBILLED RECEIVABLE (accrued revenue) account; invoice-based must not name one);
--   * OUTPUT TAX recognition trigger, an INDEPENDENT dimension: 0 no tax recognition policy declared, 1 invoice approval, 2 delivery approval; a trigger above 0 needs the output tax account. The columns carry the design's closed set
--     for the later slices, but in S4a EVERY version that declares a tax recognition policy (trigger above 0) is REFUSED by the guard when a version line is written (tax_scenario_unsupported, fail closed): the supported tax scenario
--     matrix exists only after slice S4d0 (D-322), so only 'no tax recognition declared' (0) is accepted today;
--   * DISCOUNT presentation 1 gross revenue plus a contra-revenue discount account (the account is required), 2 net presentation (no discount account);
--   * COGS: a separate COGS account per type, optional (null: no COGS recognition configured); while the clearing mechanism for a COGS account different from the stock issue counter account does not exist (slice S4d3) the
--     account must EQUAL the issue counter account of the latest inventory accounting version (otherwise the guard refuses at approval, fail closed).
-- A mapping is drafted, edited only while a draft, submitted, then approved or rejected (or cancelled) by someone who is not its creator, last editor or submitter (D-206). Approval appends an immutable, contiguously numbered version
-- with its lines, a content hash recomputed by PostgreSQL and the id of its approval audit event. There is NO seed, NO default and NO per-document override; the effective version of a company is its highest version.
-- Account classes are judged by PostgreSQL when a version line is written: revenue and discount accounts are revenue accounts, receivable and unbilled receivable accounts are asset accounts, the tax account is a liability account, the
-- COGS account is an expense account; every account is a postable (non-group) active account.

CREATE TABLE t_12725958 (
    c_28e64b40 uuid NOT NULL,
    c_a6af93bc smallint NOT NULL,
    c_394107f5 bigint NOT NULL,
    c_586ecb25 text NULL,
    c_7979655b uuid NOT NULL,
    c_b9f089be timestamptz NOT NULL,
    c_68257a13 uuid NOT NULL,
    c_7610bf56 timestamptz NOT NULL,
    c_6d5227aa uuid NULL,
    c_61c423c8 timestamptz NULL,
    c_ce902a71 uuid NULL,
    c_52cccf49 timestamptz NULL,
    c_68e18188 text NULL,
    CONSTRAINT k_af1a9e5f PRIMARY KEY (c_28e64b40),
    CONSTRAINT k_5c938140 CHECK (
        c_a6af93bc IN (1, 2, 3, 4, 5) AND c_394107f5 >= 1
        AND (c_586ecb25 IS NULL OR char_length(btrim(c_586ecb25)) BETWEEN 1 AND 500)
        AND (c_a6af93bc NOT IN (2, 3, 4) OR (c_6d5227aa IS NOT NULL AND c_61c423c8 IS NOT NULL))
        AND (c_a6af93bc NOT IN (3, 4) OR (c_ce902a71 IS NOT NULL AND c_52cccf49 IS NOT NULL))
        AND (c_a6af93bc <> 4 OR (c_68e18188 IS NOT NULL AND char_length(btrim(c_68e18188)) BETWEEN 1 AND 500))
    )
);
CREATE INDEX k_6a029f54 ON t_12725958 (c_a6af93bc);

CREATE FUNCTION f_48e5e215() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'mapping drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a mapping draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_a6af93bc <> 1 OR NEW.c_394107f5 <> 1 THEN RAISE EXCEPTION 'a new mapping draft is a draft at revision 1'; END IF;
        IF NEW.c_68257a13 <> NEW.c_7979655b THEN RAISE EXCEPTION 'a new mapping draft is last edited by its creator'; END IF;
        IF NEW.c_6d5227aa IS NOT NULL OR NEW.c_61c423c8 IS NOT NULL OR NEW.c_ce902a71 IS NOT NULL
           OR NEW.c_52cccf49 IS NOT NULL OR NEW.c_68e18188 IS NOT NULL THEN
            RAISE EXCEPTION 'a new mapping draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_28e64b40 <> OLD.c_28e64b40 OR NEW.c_7979655b <> OLD.c_7979655b
       OR NEW.c_b9f089be <> OLD.c_b9f089be THEN
        RAISE EXCEPTION 'the creation stamp of a mapping draft never changes';
    END IF;
    IF NEW.c_394107f5 <> OLD.c_394107f5 + 1 THEN RAISE EXCEPTION 'the revision of a mapping draft rises by exactly one'; END IF;
    IF NOT (OLD.c_a6af93bc = 1 AND NEW.c_a6af93bc IN (1, 2, 5)
         OR OLD.c_a6af93bc = 2 AND NEW.c_a6af93bc IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a mapping draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.c_a6af93bc <> 1 AND (NEW.c_6d5227aa IS DISTINCT FROM OLD.c_6d5227aa
       OR NEW.c_61c423c8 IS DISTINCT FROM OLD.c_61c423c8) THEN
        RAISE EXCEPTION 'the submitter of a mapping draft never changes after the submit';
    END IF;
    IF NEW.c_a6af93bc IN (1, 2) AND (NEW.c_ce902a71 IS NOT NULL OR NEW.c_52cccf49 IS NOT NULL) THEN
        RAISE EXCEPTION 'a mapping draft that is not decided has no decision';
    END IF;
    IF NEW.c_a6af93bc = 5 AND (NEW.c_ce902a71 IS NOT NULL OR NEW.c_52cccf49 IS NOT NULL
       OR NEW.c_68e18188 IS NOT NULL OR (OLD.c_a6af93bc = 1 AND (NEW.c_6d5227aa IS NOT NULL OR NEW.c_61c423c8 IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled mapping draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.c_a6af93bc = 1 AND (NEW.c_6d5227aa IS NOT NULL OR NEW.c_61c423c8 IS NOT NULL) THEN
        RAISE EXCEPTION 'a mapping draft that was never submitted has no submitter';
    END IF;
    IF OLD.c_a6af93bc <> 1 AND (NEW.c_586ecb25 IS DISTINCT FROM OLD.c_586ecb25
       OR NEW.c_68257a13 <> OLD.c_68257a13) THEN
        RAISE EXCEPTION 'only a draft mapping is edited';
    END IF;
    IF OLD.c_a6af93bc = 1 AND NEW.c_a6af93bc = 2
       AND NOT EXISTS (SELECT 1 FROM t_20696dda l WHERE l.c_a0d17c54 = NEW.c_28e64b40) THEN
        RAISE EXCEPTION 'a submitted mapping has at least one line';
    END IF;
    IF NEW.c_a6af93bc = 3 AND NEW.c_ce902a71 IN (NEW.c_7979655b, NEW.c_68257a13, NEW.c_6d5227aa) THEN
        RAISE EXCEPTION 'the approver of a mapping differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_bd199624 BEFORE INSERT OR UPDATE OR DELETE ON t_12725958 FOR EACH ROW EXECUTE FUNCTION f_48e5e215();
CREATE TRIGGER r_f3efcf7a BEFORE TRUNCATE ON t_12725958 FOR EACH STATEMENT EXECUTE FUNCTION f_48e5e215();
REVOKE ALL ON TABLE t_12725958 FROM PUBLIC;

CREATE TABLE t_20696dda (
    c_a0d17c54 uuid NOT NULL,
    c_d2bfcf13 varchar(40) NOT NULL,
    c_c98a1b4c smallint NOT NULL,
    c_83740d8a smallint NOT NULL,
    c_b6d4b6b1 smallint NOT NULL,
    c_dc4dd9be uuid NOT NULL,
    c_cd2f23a1 uuid NOT NULL,
    c_43a9e02e uuid NULL,
    c_d71e6c3f uuid NULL,
    c_77475623 uuid NULL,
    c_4aeae4f9 uuid NULL,
    CONSTRAINT k_18b9a06e PRIMARY KEY (c_a0d17c54, c_d2bfcf13),
    CONSTRAINT k_4bfe7b52 FOREIGN KEY (c_a0d17c54) REFERENCES t_12725958 (c_28e64b40),
    CONSTRAINT k_99958bad FOREIGN KEY (c_dc4dd9be) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_ce3956de FOREIGN KEY (c_cd2f23a1) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_ba5e013e FOREIGN KEY (c_43a9e02e) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_cfa8c285 FOREIGN KEY (c_d71e6c3f) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_102bb19c FOREIGN KEY (c_77475623) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_e528c431 FOREIGN KEY (c_4aeae4f9) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_75a2c7c0 CHECK (
        c_d2bfcf13 ~ '^[A-Za-z0-9_.-]+$'
        AND c_c98a1b4c IN (1, 2) AND c_83740d8a IN (0, 1, 2) AND c_b6d4b6b1 IN (1, 2)
        AND ((c_c98a1b4c = 2) = (c_43a9e02e IS NOT NULL))
        AND ((c_b6d4b6b1 = 1) = (c_d71e6c3f IS NOT NULL))
        AND ((c_83740d8a > 0) = (c_77475623 IS NOT NULL))
        AND c_dc4dd9be <> c_cd2f23a1
        AND c_43a9e02e IS DISTINCT FROM c_cd2f23a1
        AND c_43a9e02e IS DISTINCT FROM c_dc4dd9be
        AND c_d71e6c3f IS DISTINCT FROM c_dc4dd9be
        AND c_d71e6c3f IS DISTINCT FROM c_cd2f23a1
        AND c_4aeae4f9 IS DISTINCT FROM c_dc4dd9be
    )
);

-- the lines of a draft change only while the draft is a draft AND only in a transaction that also wrote the draft row (its revision and last editor), so the person who changed the lines is always the recorded last editor the approver must differ from
CREATE FUNCTION f_19fecfb3() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    did uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'mapping draft lines are never emptied as a whole'; END IF;
    did := CASE WHEN TG_OP = 'DELETE' THEN OLD.c_a0d17c54 ELSE NEW.c_a0d17c54 END;
    SELECT d.c_a6af93bc INTO st FROM t_12725958 d WHERE d.c_28e64b40 = did;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the lines of a mapping draft change only while it is a draft'; END IF;
    -- the draft row (its revision and last editor) must have been inserted or updated in THIS transaction (xmin equals the current transaction id, the precedent of migration 0022; inside a savepoint the xmin is a subtransaction id, so such a write is refused, fail closed)
    IF NOT EXISTS (SELECT 1 FROM t_12725958 d WHERE d.c_28e64b40 = did AND d.xmin::text = (txid_current() & 4294967295)::text) THEN
        RAISE EXCEPTION 'the lines of a mapping draft change only in the transaction that wrote its revision and last editor';
    END IF;
    IF TG_OP = 'UPDATE' AND (NEW.c_a0d17c54 <> OLD.c_a0d17c54 OR NEW.c_d2bfcf13 <> OLD.c_d2bfcf13) THEN
        RAISE EXCEPTION 'a mapping line keeps its draft and its document type';
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END;
$$;
CREATE TRIGGER r_da9b05da BEFORE INSERT OR UPDATE OR DELETE ON t_20696dda FOR EACH ROW EXECUTE FUNCTION f_19fecfb3();
CREATE TRIGGER r_11acb1ae BEFORE TRUNCATE ON t_20696dda FOR EACH STATEMENT EXECUTE FUNCTION f_19fecfb3();
REVOKE ALL ON TABLE t_20696dda FROM PUBLIC;

-- the APPROVED versions: append-only; the effective version of the company is its highest version. TxId ties the lines to the transaction that wrote the version.
CREATE TABLE t_a783eb36 (
    c_e2afaeeb uuid NOT NULL,
    c_516ecbc4 integer NOT NULL,
    c_a1b6eecc uuid NOT NULL,
    c_ffd4a524 text NULL,
    c_1e8973ea uuid NOT NULL,
    c_9b2dbed7 uuid NOT NULL,
    c_bc3b1682 uuid NOT NULL,
    c_e7994690 timestamptz NOT NULL,
    c_b4fbaa8f uuid NOT NULL,
    c_0c570e5d timestamptz NOT NULL,
    c_f1412ed7 integer NOT NULL,
    c_98650f75 char(64) NOT NULL,
    c_a9fb877d uuid NOT NULL,
    c_f6dac9cc bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_8eb7f5d3 PRIMARY KEY (c_e2afaeeb),
    CONSTRAINT k_706c89a9 FOREIGN KEY (c_a1b6eecc) REFERENCES t_12725958 (c_28e64b40),
    CONSTRAINT k_8f4723d4 UNIQUE (c_516ecbc4),
    CONSTRAINT k_131faf52 UNIQUE (c_a1b6eecc),
    CONSTRAINT k_77af6a90 CHECK (
        c_516ecbc4 >= 1 AND c_f1412ed7 >= 1
        AND (c_ffd4a524 IS NULL OR char_length(btrim(c_ffd4a524)) BETWEEN 1 AND 500)
        AND c_b4fbaa8f NOT IN (c_1e8973ea, c_9b2dbed7, c_bc3b1682)
        AND c_98650f75 ~ '^[0-9a-f]{64}$'
    )
);
CREATE FUNCTION f_86c161ad() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved commercial accounting versions are append-only';
END;
$$;
CREATE TRIGGER r_2fbdf589 BEFORE UPDATE OR DELETE ON t_a783eb36 FOR EACH ROW EXECUTE FUNCTION f_86c161ad();
CREATE TRIGGER r_e40f266c BEFORE TRUNCATE ON t_a783eb36 FOR EACH STATEMENT EXECUTE FUNCTION f_86c161ad();

-- BEFORE INSERT: contiguity, the approved draft, the approval audit event
CREATE FUNCTION f_e8bb6571() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
BEGIN
    SELECT max(v.c_516ecbc4) INTO prev_version FROM t_a783eb36 v;
    IF NEW.c_516ecbc4 <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'version_conflict'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_12725958 d WHERE d.c_28e64b40 = NEW.c_a1b6eecc AND d.c_a6af93bc = 3
                   AND d.c_586ecb25 IS NOT DISTINCT FROM NEW.c_ffd4a524
                   AND d.c_7979655b = NEW.c_1e8973ea AND d.c_68257a13 = NEW.c_9b2dbed7
                   AND d.c_6d5227aa = NEW.c_bc3b1682 AND d.c_61c423c8 = NEW.c_e7994690
                   AND d.c_ce902a71 = NEW.c_b4fbaa8f AND d.c_52cccf49 = NEW.c_0c570e5d) THEN
        RAISE EXCEPTION 'a version is the content of its approved draft';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM t_2db8cf1f a WHERE a.c_ef116a9d = NEW.c_a9fb877d AND a.c_4c6c6496 = 2313
                   AND a.c_629e971c = NEW.c_e2afaeeb) THEN
        RAISE EXCEPTION 'a version names its approval audit event';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_1ce23f0a BEFORE INSERT ON t_a783eb36 FOR EACH ROW EXECUTE FUNCTION f_e8bb6571();
REVOKE ALL ON TABLE t_a783eb36 FROM PUBLIC;

CREATE TABLE t_514f78fb (
    c_75aacaea uuid NOT NULL,
    c_ccf5beef varchar(40) NOT NULL,
    c_d0f40b8d smallint NOT NULL,
    c_117c1a85 smallint NOT NULL,
    c_9bc9819f smallint NOT NULL,
    c_d40de1ce uuid NOT NULL,
    c_33bde680 uuid NOT NULL,
    c_7de17064 uuid NULL,
    c_5f32b461 uuid NULL,
    c_6f06caf4 uuid NULL,
    c_ccea190b uuid NULL,
    CONSTRAINT k_e8b33552 PRIMARY KEY (c_75aacaea, c_ccf5beef),
    CONSTRAINT k_3782a4a1 FOREIGN KEY (c_75aacaea) REFERENCES t_a783eb36 (c_e2afaeeb),
    CONSTRAINT k_f99445a9 FOREIGN KEY (c_d40de1ce) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_d285f3ff FOREIGN KEY (c_33bde680) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_7910f303 FOREIGN KEY (c_7de17064) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_fcfa862e FOREIGN KEY (c_5f32b461) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_bf2debe7 FOREIGN KEY (c_6f06caf4) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_76c9e9bb FOREIGN KEY (c_ccea190b) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_7332b2f3 CHECK (
        c_ccf5beef ~ '^[A-Za-z0-9_.-]+$'
        AND c_d0f40b8d IN (1, 2) AND c_117c1a85 IN (0, 1, 2) AND c_9bc9819f IN (1, 2)
        AND ((c_d0f40b8d = 2) = (c_7de17064 IS NOT NULL))
        AND ((c_9bc9819f = 1) = (c_5f32b461 IS NOT NULL))
        AND ((c_117c1a85 > 0) = (c_6f06caf4 IS NOT NULL))
        AND c_d40de1ce <> c_33bde680
        AND c_7de17064 IS DISTINCT FROM c_33bde680
        AND c_7de17064 IS DISTINCT FROM c_d40de1ce
        AND c_5f32b461 IS DISTINCT FROM c_d40de1ce
        AND c_5f32b461 IS DISTINCT FROM c_33bde680
        AND c_ccea190b IS DISTINCT FROM c_d40de1ce
    )
);

-- append-only
CREATE FUNCTION f_e9604d83() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved commercial accounting version lines are append-only';
END;
$$;
CREATE TRIGGER r_7e3c2fa4 BEFORE UPDATE OR DELETE ON t_514f78fb FOR EACH ROW EXECUTE FUNCTION f_e9604d83();
CREATE TRIGGER r_32e7a5af BEFORE TRUNCATE ON t_514f78fb FOR EACH STATEMENT EXECUTE FUNCTION f_e9604d83();

-- BEFORE INSERT of a line: only in the transaction that wrote its version; every tax recognition policy refused (S4a, fail closed); account classes; COGS equals the issue counter account (fail closed). The messages that are codes are mapped by the service.
CREATE FUNCTION f_8b49ace7() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    issue_counter uuid;
    bad boolean;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_a783eb36 v WHERE v.c_e2afaeeb = NEW.c_75aacaea AND v.c_f6dac9cc = txid_current()) THEN
        RAISE EXCEPTION 'version lines are written only in the transaction that wrote their version';
    END IF;
    IF NEW.c_117c1a85 > 0 THEN RAISE EXCEPTION 'tax_scenario_unsupported'; END IF;
    SELECT EXISTS (
        SELECT 1 FROM (VALUES (NEW.c_d40de1ce, 4), (NEW.c_33bde680, 1), (NEW.c_7de17064, 1),
                                   (NEW.c_5f32b461, 4), (NEW.c_6f06caf4, 2), (NEW.c_ccea190b, 5)) AS x (id, cls)
        LEFT JOIN t_11d107a9 a ON a.c_29a86598 = x.id
        WHERE x.id IS NOT NULL AND (a.c_29a86598 IS NULL OR a.c_57d34c8a OR NOT a.c_9761052f OR a.c_0caeac6a <> x.cls)) INTO bad;
    IF bad THEN RAISE EXCEPTION 'account_class_mismatch'; END IF;
    IF NEW.c_ccea190b IS NOT NULL THEN
        SELECT i.c_1661ba21 INTO issue_counter FROM t_a78f5224 i ORDER BY i.c_004ae1f7 DESC LIMIT 1;
        IF NOT FOUND THEN RAISE EXCEPTION 'cogs_issue_counter_unknown'; END IF;
        IF NEW.c_ccea190b IS DISTINCT FROM issue_counter THEN RAISE EXCEPTION 'cogs_clearing_not_supported'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_af89d123 BEFORE INSERT ON t_514f78fb FOR EACH ROW EXECUTE FUNCTION f_8b49ace7();
REVOKE ALL ON TABLE t_514f78fb FROM PUBLIC;

-- at COMMIT (DEFERRED): a version carries exactly its counted lines, they are exactly the lines of its approved draft, and the stored hash is the hash of the content
CREATE FUNCTION f_8ca25e2f() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cnt integer;
    text_lines text;
BEGIN
    SELECT count(*) INTO cnt FROM t_514f78fb l WHERE l.c_75aacaea = NEW.c_e2afaeeb;
    IF cnt < 1 OR cnt <> NEW.c_f1412ed7 THEN RAISE EXCEPTION 'a version carries exactly its counted lines, at least one'; END IF;
    IF EXISTS ((SELECT l.c_ccf5beef, l.c_d0f40b8d, l.c_117c1a85, l.c_9bc9819f, l.c_d40de1ce, l.c_33bde680, l.c_7de17064, l.c_5f32b461, l.c_6f06caf4, l.c_ccea190b FROM t_514f78fb l WHERE l.c_75aacaea = NEW.c_e2afaeeb
                EXCEPT SELECT d.c_d2bfcf13, d.c_c98a1b4c, d.c_83740d8a, d.c_b6d4b6b1, d.c_dc4dd9be, d.c_cd2f23a1, d.c_43a9e02e, d.c_d71e6c3f, d.c_77475623, d.c_4aeae4f9 FROM t_20696dda d WHERE d.c_a0d17c54 = NEW.c_a1b6eecc)
               UNION ALL
               (SELECT d.c_d2bfcf13, d.c_c98a1b4c, d.c_83740d8a, d.c_b6d4b6b1, d.c_dc4dd9be, d.c_cd2f23a1, d.c_43a9e02e, d.c_d71e6c3f, d.c_77475623, d.c_4aeae4f9 FROM t_20696dda d WHERE d.c_a0d17c54 = NEW.c_a1b6eecc
                EXCEPT SELECT l.c_ccf5beef, l.c_d0f40b8d, l.c_117c1a85, l.c_9bc9819f, l.c_d40de1ce, l.c_33bde680, l.c_7de17064, l.c_5f32b461, l.c_6f06caf4, l.c_ccea190b FROM t_514f78fb l WHERE l.c_75aacaea = NEW.c_e2afaeeb)) THEN
        RAISE EXCEPTION 'the lines of a version are the lines of its approved draft';
    END IF;
    SELECT string_agg(l.c_ccf5beef || ',' || l.c_d0f40b8d::text || ',' || l.c_117c1a85::text || ',' || l.c_9bc9819f::text
                      || ',' || l.c_d40de1ce::text || ',' || l.c_33bde680::text || ',' || COALESCE(l.c_7de17064::text, '-')
                      || ',' || COALESCE(l.c_5f32b461::text, '-') || ',' || COALESCE(l.c_6f06caf4::text, '-') || ',' || COALESCE(l.c_ccea190b::text, '-'),
                      ';' ORDER BY l.c_ccf5beef COLLATE "C") INTO text_lines
      FROM t_514f78fb l WHERE l.c_75aacaea = NEW.c_e2afaeeb;
    IF NEW.c_98650f75 <> encode(sha256(convert_to(
         NEW.c_516ecbc4::text || '|' || COALESCE(octet_length(convert_to(NEW.c_ffd4a524, 'UTF8'))::text || ':' || NEW.c_ffd4a524, '-') || '|' || text_lines, 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a version is the hash of its content';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_75d3003f AFTER INSERT ON t_a783eb36 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_8ca25e2f();
