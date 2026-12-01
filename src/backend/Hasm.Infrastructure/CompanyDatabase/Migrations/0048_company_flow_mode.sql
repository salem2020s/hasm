-- Migration 0048: company mode policy per business flow (Phase 3.13 G7, design docs/PHASE-3.13-G7-DESIGN.md, decisions D-273, D-313, D-314, D-317). Forward-only and ADDITIVE: FOUR new tables, new guard functions and ONE new
-- deferred trigger on the commercial document table; no existing function is replaced, no existing row is read or modified, no policy is seeded and no document type is activated. Opaque physical names (D-029) generated
-- deterministically by tools/schema/company-0048-flow-mode.cjs (logical dictionary: CompanySchema.FlowMode.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: each company chooses its own mode (direct, separate, or both) per business flow (sales_outbound, purchase_inbound) at activation; there is NO default and NO seeded policy (D-313): a flow without an approved policy
-- row is not activated. Nothing in the application reads these tables for any production document type yet: a document is judged by the policy guard (G7b) only when its type has a row in the type-flow table, and that table is
-- EMPTY and has no runtime INSERT grant, so every existing document behaves exactly as before this migration (G7b returns at once for every other type).
-- Lock rule (design section 3): the policy approval and the approval of a flow-bearing document both take the ONE row of the flow in the anchor table through the application's single lock statement, which also sets the
-- transaction-local marker 'hasm.g7_anchor_locked.<flow>' ('update' or 'share') in the SAME statement. The guards below only READ the marker (equality comparison) and refuse with 'flow_anchor_not_locked' when it is not
-- the required value; they request no lock themselves, so the anchor is never requested after the audit advisory lock. The marker is a protocol check against a skipped or misplaced application lock, not a defence against a
-- holder of the runtime role who sets it by hand; the relational guards G0 to G6 of migration 0045 are independent of it.
-- Invariants enforced by PostgreSQL:
--   * the anchor has exactly one immutable row per flow of a closed list and carries no mode; the type-flow table is append-only (a document type belongs to one flow, fixed once);
--   * a draft is revision-fenced, edited only while a draft, moves only along draft -> submitted -> approved or rejected (or cancelled); the approver differs from the creator, the last editor and the submitter (D-206);
--   * an approved policy is append-only and tied to its approved draft; its version is the previous version plus one; its content hash is recomputed; its audit event exists; 'both modes' needs an acknowledgement text;
--   * G7a (BEFORE INSERT on the approved policy): marker 'update' required, contiguity, hash, draft equality, audit event, and the change rule: a mode may be REMOVED only when no open document of the flow needs it
--     (an open document is a draft, submitted or rejected stock-moving document of the mode removed, any open return, or an approved delivery or receipt with a quantity delivered and not yet invoiced);
--   * G7b (DEFERRED constraint trigger on the transition of a commercial document to approved): for a document of role 1 or 2 whose type has a flow: marker 'share' or 'update' required (checked BEFORE the policy is
--     read), an approved policy must exist (flow_mode_policy_missing) and must allow the document's mode (mode_not_allowed_by_company_policy). Role 0 and role 3 documents are not judged.

CREATE TABLE t_c9407ec9 (
    c_e91e406e varchar(40) NOT NULL,
    c_f21fea85 timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT k_b75921de PRIMARY KEY (c_e91e406e),
    CONSTRAINT k_912e7dc7 CHECK (c_e91e406e IN ('sales_outbound', 'purchase_inbound'))
);
INSERT INTO t_c9407ec9 (c_e91e406e) VALUES ('sales_outbound'), ('purchase_inbound');

CREATE FUNCTION f_190bcc0f() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'flow anchors are immutable: one row per flow, no change, removal, emptying or later insert';
END;
$$;
CREATE TRIGGER r_135a674f BEFORE INSERT OR UPDATE OR DELETE ON t_c9407ec9 FOR EACH ROW EXECUTE FUNCTION f_190bcc0f();
CREATE TRIGGER r_299d45c3 BEFORE TRUNCATE ON t_c9407ec9 FOR EACH STATEMENT EXECUTE FUNCTION f_190bcc0f();
REVOKE ALL ON TABLE t_c9407ec9 FROM PUBLIC;

-- the flow of a document type: written only when a type is activated (a later, reviewed slice); until a row exists for a type, G7 does not judge its documents
CREATE TABLE t_f84f545c (
    c_e14f3736 varchar(40) NOT NULL,
    c_24efd928 varchar(40) NOT NULL,
    c_6146d7f0 timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT k_fe0eef89 PRIMARY KEY (c_e14f3736),
    CONSTRAINT k_f8765a4d FOREIGN KEY (c_24efd928) REFERENCES t_c9407ec9 (c_e91e406e)
);
CREATE FUNCTION f_954f79e0() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'type flows are append-only'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_30b6bb81 BEFORE INSERT OR UPDATE OR DELETE ON t_f84f545c FOR EACH ROW EXECUTE FUNCTION f_954f79e0();
CREATE TRIGGER r_3e5fa1f2 BEFORE TRUNCATE ON t_f84f545c FOR EACH STATEMENT EXECUTE FUNCTION f_954f79e0();
REVOKE ALL ON TABLE t_f84f545c FROM PUBLIC;

-- the DRAFT of a policy version (mutable only while a draft); Status 1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled
CREATE TABLE t_4f4ef286 (
    c_5fe9a6fb uuid NOT NULL,
    c_c933197f varchar(40) NOT NULL,
    c_247bc77f boolean NOT NULL,
    c_892709ca boolean NOT NULL,
    c_c1663228 text NOT NULL,
    c_5bc90912 text NULL,
    c_ac640a6f smallint NOT NULL,
    c_e3bedf72 bigint NOT NULL,
    c_9fc35c8e uuid NOT NULL,
    c_39a34591 timestamptz NOT NULL,
    c_3d9117b2 uuid NOT NULL,
    c_6f1aed8a timestamptz NOT NULL,
    c_dde3e5e9 uuid NULL,
    c_e181503e timestamptz NULL,
    c_71b57e19 uuid NULL,
    c_3052081e timestamptz NULL,
    c_10e20419 text NULL,
    CONSTRAINT k_08ebc5b6 PRIMARY KEY (c_5fe9a6fb),
    CONSTRAINT k_6b4b7868 FOREIGN KEY (c_c933197f) REFERENCES t_c9407ec9 (c_e91e406e),
    CONSTRAINT k_d39f2042 CHECK (
        c_ac640a6f IN (1, 2, 3, 4, 5) AND c_e3bedf72 >= 1
        AND (c_247bc77f OR c_892709ca)
        AND char_length(btrim(c_c1663228)) BETWEEN 1 AND 500
        AND (c_5bc90912 IS NULL OR (c_247bc77f AND c_892709ca
             AND char_length(btrim(c_5bc90912)) BETWEEN 1 AND 1000))
        AND (c_ac640a6f IN (1, 5) OR NOT (c_247bc77f AND c_892709ca) OR c_5bc90912 IS NOT NULL)
        AND (c_ac640a6f NOT IN (2, 3, 4) OR (c_dde3e5e9 IS NOT NULL AND c_e181503e IS NOT NULL))
        AND (c_ac640a6f NOT IN (3, 4) OR (c_71b57e19 IS NOT NULL AND c_3052081e IS NOT NULL))
        AND (c_ac640a6f <> 4 OR (c_10e20419 IS NOT NULL AND char_length(btrim(c_10e20419)) BETWEEN 1 AND 500))
    )
);
CREATE INDEX k_8f1d3cb8 ON t_4f4ef286 (c_c933197f, c_ac640a6f);

CREATE FUNCTION f_f642500e() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'policy drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a policy draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_ac640a6f <> 1 OR NEW.c_e3bedf72 <> 1 THEN RAISE EXCEPTION 'a new policy draft is a draft at revision 1'; END IF;
        IF NEW.c_3d9117b2 <> NEW.c_9fc35c8e THEN RAISE EXCEPTION 'a new policy draft is last edited by its creator'; END IF;
        IF NEW.c_dde3e5e9 IS NOT NULL OR NEW.c_e181503e IS NOT NULL OR NEW.c_71b57e19 IS NOT NULL
           OR NEW.c_3052081e IS NOT NULL OR NEW.c_10e20419 IS NOT NULL THEN
            RAISE EXCEPTION 'a new policy draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_5fe9a6fb <> OLD.c_5fe9a6fb OR NEW.c_c933197f <> OLD.c_c933197f
       OR NEW.c_9fc35c8e <> OLD.c_9fc35c8e OR NEW.c_39a34591 <> OLD.c_39a34591 THEN
        RAISE EXCEPTION 'the flow and the creation stamp of a policy draft never change';
    END IF;
    IF NEW.c_e3bedf72 <> OLD.c_e3bedf72 + 1 THEN RAISE EXCEPTION 'the revision of a policy draft rises by exactly one'; END IF;
    IF NOT (OLD.c_ac640a6f = 1 AND NEW.c_ac640a6f IN (1, 2, 5)
         OR OLD.c_ac640a6f = 2 AND NEW.c_ac640a6f IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a policy draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.c_ac640a6f <> 1 AND (NEW.c_dde3e5e9 IS DISTINCT FROM OLD.c_dde3e5e9
       OR NEW.c_e181503e IS DISTINCT FROM OLD.c_e181503e) THEN
        RAISE EXCEPTION 'the submitter of a policy draft never changes after the submit';
    END IF;
    IF NEW.c_ac640a6f IN (1, 2) AND (NEW.c_71b57e19 IS NOT NULL OR NEW.c_3052081e IS NOT NULL) THEN
        RAISE EXCEPTION 'a policy draft that is not decided has no decision';
    END IF;
    IF NEW.c_ac640a6f = 5 AND (NEW.c_71b57e19 IS NOT NULL OR NEW.c_3052081e IS NOT NULL
       OR NEW.c_10e20419 IS NOT NULL OR (OLD.c_ac640a6f = 1 AND (NEW.c_dde3e5e9 IS NOT NULL OR NEW.c_e181503e IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled policy draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.c_ac640a6f = 1 AND (NEW.c_dde3e5e9 IS NOT NULL OR NEW.c_e181503e IS NOT NULL) THEN
        RAISE EXCEPTION 'a policy draft that was never submitted has no submitter';
    END IF;
    IF OLD.c_ac640a6f <> 1 AND (NEW.c_247bc77f <> OLD.c_247bc77f
       OR NEW.c_892709ca <> OLD.c_892709ca OR NEW.c_c1663228 <> OLD.c_c1663228
       OR NEW.c_5bc90912 IS DISTINCT FROM OLD.c_5bc90912 OR NEW.c_3d9117b2 <> OLD.c_3d9117b2) THEN
        RAISE EXCEPTION 'only a draft policy is edited';
    END IF;
    IF NEW.c_ac640a6f = 3 AND NEW.c_71b57e19 IN (NEW.c_9fc35c8e, NEW.c_3d9117b2, NEW.c_dde3e5e9) THEN
        RAISE EXCEPTION 'the approver of a policy differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_d9c775d1 BEFORE INSERT OR UPDATE OR DELETE ON t_4f4ef286 FOR EACH ROW EXECUTE FUNCTION f_f642500e();
CREATE TRIGGER r_87620942 BEFORE TRUNCATE ON t_4f4ef286 FOR EACH STATEMENT EXECUTE FUNCTION f_f642500e();
REVOKE ALL ON TABLE t_4f4ef286 FROM PUBLIC;

-- the APPROVED policy versions: append-only; the effective version of a flow is its highest version
CREATE TABLE t_4d4a0fef (
    c_f87a59d3 uuid NOT NULL,
    c_9ed41f5a varchar(40) NOT NULL,
    c_56d65086 integer NOT NULL,
    c_5566c7db boolean NOT NULL,
    c_7c5bf95c boolean NOT NULL,
    c_7bb7e4b2 text NOT NULL,
    c_d765c2c7 text NULL,
    c_a5c0c159 uuid NOT NULL,
    c_246368d9 uuid NOT NULL,
    c_9fa79eb0 uuid NOT NULL,
    c_bb9c6496 timestamptz NOT NULL,
    c_879f5122 uuid NOT NULL,
    c_e32457fa timestamptz NOT NULL,
    c_59f5bf0c uuid NOT NULL,
    c_2a08ad20 char(64) NOT NULL,
    c_5cf17449 uuid NOT NULL,
    CONSTRAINT k_4dfda187 PRIMARY KEY (c_f87a59d3),
    CONSTRAINT k_2e9d86cf FOREIGN KEY (c_9ed41f5a) REFERENCES t_c9407ec9 (c_e91e406e),
    CONSTRAINT k_c87ef076 FOREIGN KEY (c_59f5bf0c) REFERENCES t_4f4ef286 (c_5fe9a6fb),
    CONSTRAINT k_8c801a47 UNIQUE (c_9ed41f5a, c_56d65086),
    CONSTRAINT k_4ff8e18f UNIQUE (c_59f5bf0c),
    CONSTRAINT k_32224b90 CHECK (
        c_56d65086 >= 1 AND (c_5566c7db OR c_7c5bf95c)
        AND char_length(btrim(c_7bb7e4b2)) BETWEEN 1 AND 500
        AND (((c_5566c7db AND c_7c5bf95c) AND c_d765c2c7 IS NOT NULL
              AND char_length(btrim(c_d765c2c7)) BETWEEN 1 AND 1000)
             OR (NOT (c_5566c7db AND c_7c5bf95c) AND c_d765c2c7 IS NULL))
        AND c_879f5122 NOT IN (c_a5c0c159, c_246368d9, c_9fa79eb0)
        AND c_2a08ad20 ~ '^[0-9a-f]{64}$'
    )
);

-- append-only
CREATE FUNCTION f_fa934bf7() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved flow mode policies are append-only';
END;
$$;
CREATE TRIGGER r_ca4e1a00 BEFORE UPDATE OR DELETE ON t_4d4a0fef FOR EACH ROW EXECUTE FUNCTION f_fa934bf7();
CREATE TRIGGER r_fb9da50c BEFORE TRUNCATE ON t_4d4a0fef FOR EACH STATEMENT EXECUTE FUNCTION f_fa934bf7();

-- G7a: the marker, contiguity, content hash, the approved draft, the audit event and the change rule. It requests NO lock: the marker proves that the application took the anchor FOR UPDATE first.
CREATE FUNCTION f_804b8cf2() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
    prev_direct boolean;
    prev_separate boolean;
    removed_direct boolean := false;
    removed_separate boolean := false;
BEGIN
    IF COALESCE(current_setting('hasm.g7_anchor_locked.' || NEW.c_9ed41f5a, true) = 'update', false) IS NOT TRUE THEN
        RAISE EXCEPTION 'flow_anchor_not_locked';
    END IF;
    SELECT p.c_56d65086, p.c_5566c7db, p.c_7c5bf95c INTO prev_version, prev_direct, prev_separate
      FROM t_4d4a0fef p WHERE p.c_9ed41f5a = NEW.c_9ed41f5a ORDER BY p.c_56d65086 DESC LIMIT 1;
    IF NEW.c_56d65086 <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'policy versions of a flow are contiguous'; END IF;
    IF NEW.c_2a08ad20 <> encode(sha256(convert_to(
         NEW.c_9ed41f5a || '|' || NEW.c_56d65086::text || '|' || NEW.c_5566c7db::int::text || '|' || NEW.c_7c5bf95c::int::text
         || '|' || octet_length(convert_to(NEW.c_7bb7e4b2, 'UTF8'))::text || ':' || NEW.c_7bb7e4b2
         || '|' || COALESCE(octet_length(convert_to(NEW.c_d765c2c7, 'UTF8'))::text || ':' || NEW.c_d765c2c7, '-'), 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a policy is the hash of its content';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM t_4f4ef286 d WHERE d.c_5fe9a6fb = NEW.c_59f5bf0c AND d.c_ac640a6f = 3
                   AND d.c_c933197f = NEW.c_9ed41f5a AND d.c_247bc77f = NEW.c_5566c7db
                   AND d.c_892709ca = NEW.c_7c5bf95c AND d.c_c1663228 = NEW.c_7bb7e4b2
                   AND d.c_5bc90912 IS NOT DISTINCT FROM NEW.c_d765c2c7
                   AND d.c_9fc35c8e = NEW.c_a5c0c159 AND d.c_3d9117b2 = NEW.c_246368d9
                   AND d.c_dde3e5e9 = NEW.c_9fa79eb0 AND d.c_e181503e = NEW.c_bb9c6496
                   AND d.c_71b57e19 = NEW.c_879f5122 AND d.c_3052081e = NEW.c_e32457fa) THEN
        RAISE EXCEPTION 'a policy is the content of its approved draft';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM t_2db8cf1f a WHERE a.c_ef116a9d = NEW.c_5cf17449 AND a.c_4c6c6496 = 2303
                   AND a.c_629e971c = NEW.c_f87a59d3) THEN
        RAISE EXCEPTION 'a policy names its approval audit event';
    END IF;
    IF prev_version IS NOT NULL THEN
        removed_direct := prev_direct AND NOT NEW.c_5566c7db;
        removed_separate := prev_separate AND NOT NEW.c_7c5bf95c;
    END IF;
    IF removed_direct OR removed_separate THEN
        IF EXISTS (SELECT 1 FROM t_04d17dc0 d JOIN t_f84f545c f ON f.c_e14f3736 = d.c_56e38e95
                   WHERE f.c_24efd928 = NEW.c_9ed41f5a AND d.c_5ac883b2 IN (1, 2, 3) AND d.c_8cb62046 IN (1, 2, 4)
                     AND (d.c_5ac883b2 = 3 OR (removed_direct AND d.c_523bf0a9 = 1) OR (removed_separate AND d.c_523bf0a9 = 2)))
           OR (removed_separate AND EXISTS (SELECT 1 FROM t_04d17dc0 d JOIN t_f84f545c f ON f.c_e14f3736 = d.c_56e38e95
                   JOIN t_33fca2e4 l ON l.c_84431fb3 = d.c_cceb8d4c
                   JOIN t_2f2a7184 i ON i.c_be51f22e = l.c_48ec30ff AND i.c_74e6031c = 1
                   WHERE f.c_24efd928 = NEW.c_9ed41f5a AND d.c_5ac883b2 = 2 AND d.c_8cb62046 = 3
                     AND l.c_30743cc1 - COALESCE((SELECT sum(k.c_b7e71c2d) FROM t_9551bdbe k WHERE k.c_e817adff = l.c_57d9a479
                                                                           AND k.c_9c158568 IN (2, 3)), 0) > 0)) THEN
            RAISE EXCEPTION 'a mode is removed only when no open document of the flow needs it';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_507143d0 BEFORE INSERT ON t_4d4a0fef FOR EACH ROW EXECUTE FUNCTION f_804b8cf2();
REVOKE ALL ON TABLE t_4d4a0fef FROM PUBLIC;

-- G7b: at COMMIT of the transition of a commercial document to approved (DEFERRED, like G5). Dormant for every document whose type has no flow row. It reads the marker FIRST and the policy only afterwards.
CREATE FUNCTION f_69bdfe71() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    type_flow varchar(40);
    allow_direct boolean;
    allow_separate boolean;
BEGIN
    IF NEW.c_5ac883b2 NOT IN (1, 2) THEN RETURN NULL; END IF;
    SELECT t.c_24efd928 INTO type_flow FROM t_f84f545c t WHERE t.c_e14f3736 = NEW.c_56e38e95;
    IF type_flow IS NULL THEN RETURN NULL; END IF;
    IF COALESCE(current_setting('hasm.g7_anchor_locked.' || type_flow, true) IN ('share', 'update'), false) IS NOT TRUE THEN
        RAISE EXCEPTION 'flow_anchor_not_locked';
    END IF;
    SELECT p.c_5566c7db, p.c_7c5bf95c INTO allow_direct, allow_separate
      FROM t_4d4a0fef p WHERE p.c_9ed41f5a = type_flow ORDER BY p.c_56d65086 DESC LIMIT 1;
    IF NOT FOUND THEN RAISE EXCEPTION 'flow_mode_policy_missing'; END IF;
    IF (NEW.c_523bf0a9 = 1 AND NOT allow_direct) OR (NEW.c_523bf0a9 = 2 AND NOT allow_separate) THEN
        RAISE EXCEPTION 'mode_not_allowed_by_company_policy';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_346d2c60 AFTER UPDATE ON t_04d17dc0 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.c_8cb62046 IS DISTINCT FROM 3 AND NEW.c_8cb62046 = 3) EXECUTE FUNCTION f_69bdfe71();
