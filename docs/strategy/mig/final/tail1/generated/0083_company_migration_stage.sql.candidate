-- Migration 0083: migration stage persistence (Phase 3.27 slice M4b). Forward-only and ADDITIVE: FOUR new tables, their guard functions, indexes and triggers; no existing object is replaced or modified; nothing is seeded;
-- runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT on all four, plus column-level UPDATE on the stage and on the decision columns of a profile request; never DELETE or TRUNCATE).
-- INERT: nothing writes these tables in production, and NOTHING POSTS: the guard refuses every transition into Applied and Accepted (applying a stage needs a later, separately authorized migration that replaces BOTH the event guard function and the stage guard function).
-- WHAT IT IS: (1) the STAGE of an opening migration (state Draft, Prepared, Approved, Applied, Accepted, Rejected, Cancelled; a revision fence; the duty profile frozen at creation; the cutover date and company timezone; the plan hash and
-- the evidence digest frozen at Prepare and immutable until Withdraw clears them; the actor of each duty), (2) its append-only TRANSITION LOG, written in the same transaction as every change of the stage, (3) per-company duty profile REQUESTS
-- (decided once, by a user other than the requester) and (4) the append-only duty profile VERSIONS (the profile in force is the newest version; without a version the application uses the stricter four-person profile).
-- PostgreSQL mirrors the pure state machine as far as it is decidable from stored facts: the allowed edges, the revision fence, the duty separation of the frozen profile, the binding of plan hash and evidence digest, the immutability after
-- Prepare and the refusal of a profile change while a stage is in Draft, Prepared, Approved or Applied. It does NOT know the permissions of a user (system database), whether a fresh reconciliation passed, backups, recovery rehearsal or the
-- state of the cutover period: those stay with the application and are never inferred here. The evidence digest and the plan hash are stored as given (lower-case SHA-256 hex) and never recomputed by the database.
-- A profile version is either approved through a request decided by another user (origin 1: the approved request is linked) or recorded as the system default (origin 2: no request, allowed only as the first version of the company);
-- which of them provisioning uses is application behaviour, not part of this migration. Origin 2 is REFUSED by the version guard in this migration (profile_bootstrap_not_enabled): enabling a system default version is a later,
-- separately authorized replacement of that guard function. Stage creation and profile version insertion are serialised by one fixed advisory transaction lock (key = first 8 bytes of SHA-256 of the text hasm.company.migration-stage.lock.v1) and refuse every transaction that is not READ COMMITTED (the snapshot of a REPEATABLE READ or SERIALIZABLE transaction predates the wait for that lock).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0083-migration-stage.cjs (logical dictionary: CompanySchema.MigrationStage.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_9505570f (
    c_9698fc1e uuid NOT NULL,
    c_43a63cc4 smallint NOT NULL,
    c_978b0867 smallint NOT NULL,
    c_601ee3d8 bigint NOT NULL,
    c_c5563229 smallint NOT NULL,
    c_09f764ec date NOT NULL,
    c_0a89f37a text NOT NULL,
    c_7b085575 char(64) NULL,
    c_9c34c901 char(64) NULL,
    c_75548c79 uuid NOT NULL,
    c_58129092 uuid NULL,
    c_ff065d8e uuid NULL,
    c_9a699c13 uuid NULL,
    c_6a5a1c9e char(64) NULL,
    c_09930343 boolean NULL,
    c_962bf25e boolean NULL,
    c_1c134d55 boolean NULL,
    c_49bde24e boolean NULL,
    c_4a0f45a5 timestamptz NOT NULL,
    c_76b7cb24 timestamptz NOT NULL,
    CONSTRAINT k_c247dce2 PRIMARY KEY (c_9698fc1e),
    CONSTRAINT k_ce63f315 CHECK (c_43a63cc4 IN (1) AND c_978b0867 BETWEEN 1 AND 7 AND c_601ee3d8 >= 1 AND c_c5563229 IN (1, 2)
        AND c_0a89f37a = btrim(c_0a89f37a) AND char_length(c_0a89f37a) BETWEEN 1 AND 100
        AND (c_7b085575 IS NULL OR c_7b085575 ~ '^[0-9a-f]{64}$') AND (c_9c34c901 IS NULL OR c_9c34c901 ~ '^[0-9a-f]{64}$') AND (c_6a5a1c9e IS NULL OR c_6a5a1c9e ~ '^[0-9a-f]{64}$')
        AND c_75548c79 <> '00000000-0000-0000-0000-000000000000'::uuid AND (c_58129092 IS NULL OR c_58129092 <> '00000000-0000-0000-0000-000000000000'::uuid) AND (c_ff065d8e IS NULL OR c_ff065d8e <> '00000000-0000-0000-0000-000000000000'::uuid) AND (c_9a699c13 IS NULL OR c_9a699c13 <> '00000000-0000-0000-0000-000000000000'::uuid)),
    -- the plan hash and the evidence digest exist together; Draft has neither and no approver; Prepared to Accepted have both; Rejected has no approver; Approved, Applied and Accepted have the approver
    CONSTRAINT k_86cb58fc CHECK ((c_7b085575 IS NULL) = (c_9c34c901 IS NULL)
        AND (c_978b0867 <> 1 OR (c_7b085575 IS NULL AND c_58129092 IS NULL))
        AND (c_978b0867 NOT IN (2, 3, 4, 5) OR c_7b085575 IS NOT NULL)
        AND (c_978b0867 NOT IN (2, 6) OR c_58129092 IS NULL)
        AND (c_978b0867 NOT IN (3, 4, 5) OR c_58129092 IS NOT NULL)
        AND ((c_978b0867 IN (4, 5)) = (c_ff065d8e IS NOT NULL))
        AND ((c_978b0867 = 5) = (c_9a699c13 IS NOT NULL))
        AND ((c_978b0867 IN (4, 5)) = (c_6a5a1c9e IS NOT NULL))
        AND ((c_978b0867 IN (4, 5)) = (c_09930343 IS NOT NULL AND c_962bf25e IS NOT NULL AND c_1c134d55 IS NOT NULL))
        AND ((c_978b0867 = 5) = (c_49bde24e IS NOT NULL))
        AND (c_6a5a1c9e IS NULL OR c_6a5a1c9e = c_9c34c901)),
    -- duty separation of the frozen profile (design 4.1): never coinciding in either profile: preparer-approver, approver-applier, applier-accepter, preparer-accepter; FourPerson also preparer-applier and approver-accepter
    CONSTRAINT k_91792df8 CHECK ((c_75548c79 IS NULL OR c_58129092 IS NULL OR c_75548c79 <> c_58129092) AND (c_58129092 IS NULL OR c_ff065d8e IS NULL OR c_58129092 <> c_ff065d8e) AND (c_ff065d8e IS NULL OR c_9a699c13 IS NULL OR c_ff065d8e <> c_9a699c13) AND (c_75548c79 IS NULL OR c_9a699c13 IS NULL OR c_75548c79 <> c_9a699c13)
        AND (c_c5563229 <> 1 OR ((c_75548c79 IS NULL OR c_ff065d8e IS NULL OR c_75548c79 <> c_ff065d8e) AND (c_58129092 IS NULL OR c_9a699c13 IS NULL OR c_58129092 <> c_9a699c13))))
);
-- the re-run guard of the design (opening_already_applied): at most one applied or accepted stage per kind
CREATE UNIQUE INDEX k_74b04635 ON t_9505570f (c_43a63cc4) WHERE c_978b0867 IN (4, 5);
CREATE INDEX k_f555cfe3 ON t_9505570f (c_978b0867);

CREATE TABLE t_1ce9af43 (
    c_7a63c892 uuid NOT NULL,
    c_fc16f70a uuid NOT NULL,
    c_cd127156 bigint NOT NULL,
    c_c11aaad4 smallint NOT NULL,
    c_3657e85d smallint NOT NULL,
    c_e1d7f17b smallint NOT NULL,
    c_d3a712d5 uuid NOT NULL,
    c_5bc2be4f timestamptz NOT NULL,
    c_9d899fa4 char(64) NULL,
    c_4c6bfaef char(64) NULL,
    c_378ac6bc bigint NOT NULL,
    c_68bfc748 text NULL,
    CONSTRAINT k_41315be1 PRIMARY KEY (c_7a63c892),
    CONSTRAINT k_fb1bcfee FOREIGN KEY (c_fc16f70a) REFERENCES t_9505570f (c_9698fc1e),
    CONSTRAINT k_dfe6ad1a UNIQUE (c_fc16f70a, c_cd127156),
    CONSTRAINT k_9d1b6942 CHECK (c_cd127156 >= 2 AND c_c11aaad4 BETWEEN 1 AND 8 AND c_3657e85d BETWEEN 1 AND 7 AND c_e1d7f17b BETWEEN 1 AND 7 AND c_d3a712d5 <> '00000000-0000-0000-0000-000000000000'::uuid
        AND (c_9d899fa4 IS NULL OR c_9d899fa4 ~ '^[0-9a-f]{64}$') AND (c_4c6bfaef IS NULL OR c_4c6bfaef ~ '^[0-9a-f]{64}$')
        AND (c_68bfc748 IS NULL OR (c_68bfc748 = btrim(c_68bfc748) AND char_length(c_68bfc748) BETWEEN 1 AND 500)))
);
CREATE INDEX k_615341cd ON t_1ce9af43 (c_fc16f70a);

CREATE TABLE t_ef246d7f (
    c_ffe4914b uuid NOT NULL,
    c_7eb2f469 smallint NOT NULL,
    c_23143b19 smallint NOT NULL,
    c_e164f629 uuid NOT NULL,
    c_e4a7049d timestamptz NOT NULL,
    c_d0131e0e text NOT NULL,
    c_995060fc smallint NOT NULL,
    c_1edcf8af uuid NULL,
    c_64a87312 timestamptz NULL,
    c_f75eaf32 text NULL,
    c_44635975 integer NULL,
    CONSTRAINT k_cb18c69c PRIMARY KEY (c_ffe4914b),
    CONSTRAINT k_4eddf77f CHECK (c_7eb2f469 IN (1, 2) AND c_23143b19 IN (1, 2) AND c_7eb2f469 <> c_23143b19 AND c_995060fc BETWEEN 1 AND 4
        AND c_e164f629 <> '00000000-0000-0000-0000-000000000000'::uuid AND (c_1edcf8af IS NULL OR c_1edcf8af <> '00000000-0000-0000-0000-000000000000'::uuid)
        AND c_d0131e0e = btrim(c_d0131e0e) AND char_length(c_d0131e0e) BETWEEN 1 AND 500
        AND (c_f75eaf32 IS NULL OR (c_f75eaf32 = btrim(c_f75eaf32) AND char_length(c_f75eaf32) BETWEEN 1 AND 500))
        AND (c_44635975 IS NULL OR c_44635975 >= 0)),
    -- pending: no decision; approved: a user other than the requester and the eligible user count seen; rejected: another user; withdrawn: the requester
    CONSTRAINT k_51a5cbd2 CHECK ((c_995060fc = 1) = (c_1edcf8af IS NULL AND c_64a87312 IS NULL AND c_f75eaf32 IS NULL AND c_44635975 IS NULL)
        AND (c_995060fc <> 2 OR (c_1edcf8af <> c_e164f629 AND c_44635975 IS NOT NULL))
        AND (c_995060fc <> 3 OR c_1edcf8af <> c_e164f629)
        AND (c_995060fc <> 4 OR c_1edcf8af = c_e164f629))
);
-- at most one pending request per company
CREATE UNIQUE INDEX k_3331eea1 ON t_ef246d7f (c_995060fc) WHERE c_995060fc = 1;

CREATE TABLE t_0633e63b (
    c_31f613f4 bigint NOT NULL,
    c_bb28c6f4 smallint NOT NULL,
    c_e797e2c4 smallint NOT NULL,
    c_4ebbc6b3 uuid NULL,
    c_1e89bdce uuid NULL,
    c_08ec6347 uuid NULL,
    c_2826afcc uuid NOT NULL,
    c_0ec222f8 timestamptz NOT NULL,
    CONSTRAINT k_b9e95758 PRIMARY KEY (c_31f613f4),
    CONSTRAINT k_1a75db4a FOREIGN KEY (c_4ebbc6b3) REFERENCES t_ef246d7f (c_ffe4914b),
    CONSTRAINT k_2c327230 UNIQUE (c_4ebbc6b3),
    -- origin 1 = approved through a request (the approved request is linked, both actors copied from it); origin 2 = the system default (no request, no requester or approver, only as the first version)
    CONSTRAINT k_2d71c4be CHECK (c_31f613f4 >= 1 AND c_bb28c6f4 IN (1, 2) AND c_e797e2c4 IN (1, 2) AND c_2826afcc <> '00000000-0000-0000-0000-000000000000'::uuid
        AND ((c_e797e2c4 = 1 AND c_4ebbc6b3 IS NOT NULL AND c_1e89bdce IS NOT NULL AND c_08ec6347 IS NOT NULL AND c_1e89bdce <> c_08ec6347)
          OR (c_e797e2c4 = 2 AND c_4ebbc6b3 IS NULL AND c_1e89bdce IS NULL AND c_08ec6347 IS NULL AND c_31f613f4 = 1)))
);

-- ---- guards. The profile in force is the profile of the newest version, or 1 (FourPerson) when none exists.
-- Profile version: contiguous numbers (the primary key refuses a concurrent duplicate), no change while a stage is in Draft, Prepared, Approved or Applied, and for origin 1 the linked request must be approved, for the requested
-- profile, decided by another user and made against the profile still in force (the actors are copied from the request, whatever the caller supplies).
CREATE FUNCTION f_62804eda() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_seq bigint;
    inforce smallint;
    req t_ef246d7f%ROWTYPE;
BEGIN
    IF NEW.c_e797e2c4 = 2 THEN RAISE EXCEPTION 'profile_bootstrap_not_enabled: a system default duty profile version needs the owner answer to Q-MIG-009 and a later authorized function replacement'; END IF;
    PERFORM pg_advisory_xact_lock(-9005555585014814909);
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'profile_lock_needs_read_committed: the duty profile and the migration stage are changed under READ COMMITTED only (a snapshot taken before the wait for the lock would be stale)'; END IF;
    SELECT x.c_31f613f4, x.c_bb28c6f4 INTO last_seq, inforce FROM t_0633e63b x ORDER BY x.c_31f613f4 DESC LIMIT 1;
    IF NEW.c_31f613f4 <> coalesce(last_seq, 0) + 1 THEN RAISE EXCEPTION 'duty profile versions are numbered contiguously from 1'; END IF;
    inforce := coalesce(inforce, 1);
    IF EXISTS (SELECT 1 FROM t_9505570f y WHERE y.c_978b0867 IN (1, 2, 3, 4)) THEN RAISE EXCEPTION 'profile_change_during_migration: the duty profile is not changed while a migration stage is open'; END IF;
    IF NEW.c_e797e2c4 = 1 THEN
        SELECT * INTO req FROM t_ef246d7f q WHERE q.c_ffe4914b = NEW.c_4ebbc6b3;
        IF NOT FOUND OR req.c_995060fc <> 2 THEN RAISE EXCEPTION 'a duty profile version needs an approved request'; END IF;
        IF req.c_7eb2f469 <> NEW.c_bb28c6f4 OR req.c_23143b19 <> inforce THEN RAISE EXCEPTION 'the request does not match the profile or the profile in force'; END IF;
        NEW.c_1e89bdce := req.c_e164f629;
        NEW.c_08ec6347 := req.c_1edcf8af;
    END IF;
    NEW.c_0ec222f8 := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_cbdd345c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'duty profile versions are append-only';
END;
$$;
CREATE TRIGGER r_83ceb384 BEFORE INSERT ON t_0633e63b FOR EACH ROW EXECUTE FUNCTION f_62804eda();
CREATE TRIGGER r_e5a6e386 BEFORE UPDATE ON t_0633e63b FOR EACH ROW EXECUTE FUNCTION f_cbdd345c();
CREATE TRIGGER r_d675b8bd BEFORE DELETE ON t_0633e63b FOR EACH ROW EXECUTE FUNCTION f_cbdd345c();
CREATE TRIGGER r_33a3f2c9 BEFORE TRUNCATE ON t_0633e63b FOR EACH STATEMENT EXECUTE FUNCTION f_cbdd345c();

-- Profile request: starts pending against the profile in force; decided ONCE (approved only against an unchanged profile in force); nothing else ever changes; never deleted.
CREATE FUNCTION f_0b532bcb() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    inforce smallint;
BEGIN
    SELECT x.c_bb28c6f4 INTO inforce FROM t_0633e63b x ORDER BY x.c_31f613f4 DESC LIMIT 1;
    inforce := coalesce(inforce, 1);
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_995060fc <> 1 THEN RAISE EXCEPTION 'a duty profile request starts pending'; END IF;
        IF NEW.c_23143b19 <> inforce THEN RAISE EXCEPTION 'profile_unchanged or stale: the request must name the profile in force'; END IF;
        NEW.c_e4a7049d := now();
        RETURN NEW;
    END IF;
    IF OLD.c_995060fc <> 1 THEN RAISE EXCEPTION 'a decided duty profile request never changes'; END IF;
    IF NEW.c_ffe4914b <> OLD.c_ffe4914b OR NEW.c_7eb2f469 <> OLD.c_7eb2f469 OR NEW.c_23143b19 <> OLD.c_23143b19
       OR NEW.c_e164f629 <> OLD.c_e164f629 OR NEW.c_e4a7049d <> OLD.c_e4a7049d OR NEW.c_d0131e0e <> OLD.c_d0131e0e THEN
        RAISE EXCEPTION 'only the decision of a duty profile request changes'; END IF;
    IF NEW.c_995060fc = 2 AND OLD.c_23143b19 <> inforce THEN RAISE EXCEPTION 'the profile in force changed since the request'; END IF;
    NEW.c_64a87312 := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_3317e71f() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'duty profile requests are never deleted';
END;
$$;
CREATE TRIGGER r_17e27544 BEFORE INSERT OR UPDATE ON t_ef246d7f FOR EACH ROW EXECUTE FUNCTION f_0b532bcb();
CREATE TRIGGER r_35d2ce2e BEFORE DELETE ON t_ef246d7f FOR EACH ROW EXECUTE FUNCTION f_3317e71f();
CREATE TRIGGER r_da321786 BEFORE TRUNCATE ON t_ef246d7f FOR EACH STATEMENT EXECUTE FUNCTION f_3317e71f();

-- Transition log: judged against the stage row under its lock. THE APPLY GATE: every transition into Applied (4) or Accepted (5), and the actions Apply (4) and Accept (5), is refused here; activation replaces this function in a later migration.
-- Actions: 1 Prepare, 2 Approve, 3 Reject, 4 Apply, 5 Accept, 6 Cancel, 7 Edit, 8 Withdraw. Edges: Prepare 1 to 2; Approve 2 to 3; Reject 2 to 6; Cancel 1, 2 or 3 to 7; Edit 1 to 1; Withdraw 2 or 3 to 1.
CREATE FUNCTION f_a6a517f8() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st t_9505570f%ROWTYPE;
    inforce smallint;
BEGIN
    IF NEW.c_c11aaad4 IN (4, 5) OR NEW.c_e1d7f17b IN (4, 5) THEN RAISE EXCEPTION 'apply_not_authorized: applying or accepting a migration stage is not enabled'; END IF;
    SELECT * INTO st FROM t_9505570f x WHERE x.c_9698fc1e = NEW.c_fc16f70a FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the migration stage does not exist'; END IF;
    IF NEW.c_cd127156 <> st.c_601ee3d8 + 1 THEN RAISE EXCEPTION 'stale_revision: a stage change advances the revision by exactly one'; END IF;
    IF NEW.c_3657e85d <> st.c_978b0867 THEN RAISE EXCEPTION 'invalid_transition: the logged state is not the state of the stage'; END IF;
    SELECT x.c_bb28c6f4 INTO inforce FROM t_0633e63b x ORDER BY x.c_31f613f4 DESC LIMIT 1;
    IF coalesce(inforce, 1) <> st.c_c5563229 THEN RAISE EXCEPTION 'duty_profile_changed: the profile in force is not the profile of the stage'; END IF;
    IF NOT ((NEW.c_c11aaad4 = 1 AND NEW.c_3657e85d = 1 AND NEW.c_e1d7f17b = 2)
         OR (NEW.c_c11aaad4 = 2 AND NEW.c_3657e85d = 2 AND NEW.c_e1d7f17b = 3)
         OR (NEW.c_c11aaad4 = 3 AND NEW.c_3657e85d = 2 AND NEW.c_e1d7f17b = 6)
         OR (NEW.c_c11aaad4 = 6 AND NEW.c_3657e85d IN (1, 2, 3) AND NEW.c_e1d7f17b = 7)
         OR (NEW.c_c11aaad4 = 7 AND NEW.c_3657e85d = 1 AND NEW.c_e1d7f17b = 1)
         OR (NEW.c_c11aaad4 = 8 AND NEW.c_3657e85d IN (2, 3) AND NEW.c_e1d7f17b = 1)) THEN
        RAISE EXCEPTION 'invalid_transition'; END IF;
    -- actors: prepare, edit and withdraw belong to the preparer; cancel of a draft to the preparer, of a prepared or approved stage to the preparer or the approver; approve and reject never to the preparer
    IF NEW.c_c11aaad4 IN (1, 7, 8) AND NEW.c_d3a712d5 <> st.c_75548c79 THEN RAISE EXCEPTION 'not_stage_preparer'; END IF;
    IF NEW.c_c11aaad4 = 6 AND st.c_978b0867 = 1 AND NEW.c_d3a712d5 <> st.c_75548c79 THEN RAISE EXCEPTION 'not_stage_preparer'; END IF;
    IF NEW.c_c11aaad4 = 6 AND st.c_978b0867 <> 1 AND NEW.c_d3a712d5 <> st.c_75548c79 AND NEW.c_d3a712d5 IS DISTINCT FROM st.c_58129092 THEN RAISE EXCEPTION 'duty_separation_violation'; END IF;
    IF NEW.c_c11aaad4 IN (2, 3) AND NEW.c_d3a712d5 = st.c_75548c79 THEN RAISE EXCEPTION 'self_approval_forbidden'; END IF;
    -- plan hash and evidence digest: presented at prepare (frozen by the stage guard), compared at approve, taken from the stage otherwise
    IF NEW.c_c11aaad4 = 1 THEN
        IF NEW.c_9d899fa4 IS NULL THEN RAISE EXCEPTION 'plan_hash_missing'; END IF;
        IF NEW.c_4c6bfaef IS NULL THEN RAISE EXCEPTION 'evidence_digest_missing'; END IF;
    ELSIF NEW.c_c11aaad4 = 2 THEN
        IF NEW.c_9d899fa4 IS DISTINCT FROM st.c_7b085575 THEN RAISE EXCEPTION 'plan_changed_since_approval'; END IF;
        IF NEW.c_4c6bfaef IS DISTINCT FROM st.c_9c34c901 THEN RAISE EXCEPTION 'evidence_changed_since_approval'; END IF;
    ELSIF NEW.c_c11aaad4 = 7 THEN
        NEW.c_9d899fa4 := NULL; NEW.c_4c6bfaef := NULL;
    ELSE
        NEW.c_9d899fa4 := st.c_7b085575; NEW.c_4c6bfaef := st.c_9c34c901;
    END IF;
    NEW.c_378ac6bc := txid_current();
    NEW.c_5bc2be4f := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_644d422b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration stage events are append-only';
END;
$$;
-- A logged event must be followed, in the same transaction, by the stage change it describes (checked at commit: the stage has reached the revision of the event, which only the stage guard can do and only with this very event;
-- later changes of the same stage in the same transaction are allowed).
CREATE FUNCTION f_6031d7ef() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_9505570f x WHERE x.c_9698fc1e = NEW.c_fc16f70a AND x.c_601ee3d8 >= NEW.c_cd127156) THEN
        RAISE EXCEPTION 'a migration stage event needs its stage change in the same transaction'; END IF;
    RETURN NULL;
END;
$$;
CREATE TRIGGER r_55fa60ae BEFORE INSERT ON t_1ce9af43 FOR EACH ROW EXECUTE FUNCTION f_a6a517f8();
CREATE TRIGGER r_ef1e9d15 BEFORE UPDATE ON t_1ce9af43 FOR EACH ROW EXECUTE FUNCTION f_644d422b();
CREATE TRIGGER r_8324c81d BEFORE DELETE ON t_1ce9af43 FOR EACH ROW EXECUTE FUNCTION f_644d422b();
CREATE TRIGGER r_1833b67e BEFORE TRUNCATE ON t_1ce9af43 FOR EACH STATEMENT EXECUTE FUNCTION f_644d422b();
CREATE CONSTRAINT TRIGGER r_ac09eb21 AFTER INSERT ON t_1ce9af43 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_6031d7ef();

-- Stage: INSERT is a Draft at revision 1 with the profile in force; UPDATE only together with the logged event of this transaction (written first), by exactly one revision, along the logged action; Id, Kind, Profile, PreparedBy and the
-- creation time never change; a stage in Applied, Accepted, Rejected or Cancelled never changes again; the cutover date and the timezone change only by Edit; the plan hash, the evidence digest and the approver are set only by Prepare and
-- Approve and cleared only by Withdraw. The actors are taken from the event (whatever the caller supplies is checked, not trusted).
CREATE FUNCTION f_519e2ebd() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    inforce smallint;
    ev t_1ce9af43%ROWTYPE;
BEGIN
    SELECT x.c_bb28c6f4 INTO inforce FROM t_0633e63b x ORDER BY x.c_31f613f4 DESC LIMIT 1;
    inforce := coalesce(inforce, 1);
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_601ee3d8 <> 1 OR NEW.c_978b0867 <> 1 THEN RAISE EXCEPTION 'a migration stage starts as a draft at revision 1'; END IF;
        PERFORM pg_advisory_xact_lock(-9005555585014814909);
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'profile_lock_needs_read_committed: the duty profile and the migration stage are changed under READ COMMITTED only (a snapshot taken before the wait for the lock would be stale)'; END IF;
        SELECT x.c_bb28c6f4 INTO inforce FROM t_0633e63b x ORDER BY x.c_31f613f4 DESC LIMIT 1;
        inforce := coalesce(inforce, 1);
        IF NEW.c_c5563229 <> inforce THEN RAISE EXCEPTION 'the stage profile is the duty profile in force of the company'; END IF;
        NEW.c_4a0f45a5 := now(); NEW.c_76b7cb24 := now();
        RETURN NEW;
    END IF;
    IF NEW.c_9698fc1e <> OLD.c_9698fc1e OR NEW.c_43a63cc4 <> OLD.c_43a63cc4 OR NEW.c_c5563229 <> OLD.c_c5563229 OR NEW.c_75548c79 <> OLD.c_75548c79 OR NEW.c_4a0f45a5 <> OLD.c_4a0f45a5 THEN
        RAISE EXCEPTION 'the identity, kind, profile and preparer of a migration stage never change'; END IF;
    IF OLD.c_978b0867 >= 4 THEN RAISE EXCEPTION 'opening_data_immutable: a stage in this state never changes'; END IF;
    IF NEW.c_601ee3d8 <> OLD.c_601ee3d8 + 1 THEN RAISE EXCEPTION 'stale_revision: a stage change advances the revision by exactly one'; END IF;
    SELECT * INTO ev FROM t_1ce9af43 x WHERE x.c_fc16f70a = NEW.c_9698fc1e AND x.c_cd127156 = NEW.c_601ee3d8 AND x.c_378ac6bc = txid_current();
    IF NOT FOUND THEN RAISE EXCEPTION 'a stage change needs its logged event in the same transaction'; END IF;
    IF ev.c_3657e85d <> OLD.c_978b0867 OR ev.c_e1d7f17b <> NEW.c_978b0867 THEN RAISE EXCEPTION 'the logged event does not describe this stage change'; END IF;
    IF ev.c_c11aaad4 <> 7 AND (NEW.c_09f764ec <> OLD.c_09f764ec OR NEW.c_0a89f37a <> OLD.c_0a89f37a) THEN
        RAISE EXCEPTION 'the cutover date and timezone change only while editing a draft'; END IF;
    IF ev.c_c11aaad4 = 1 THEN
        IF NEW.c_7b085575 IS DISTINCT FROM ev.c_9d899fa4 OR NEW.c_9c34c901 IS DISTINCT FROM ev.c_4c6bfaef OR NEW.c_58129092 IS NOT NULL THEN
            RAISE EXCEPTION 'prepare freezes the presented plan hash and evidence digest'; END IF;
    ELSIF ev.c_c11aaad4 = 2 THEN
        IF NEW.c_58129092 IS DISTINCT FROM ev.c_d3a712d5 OR NEW.c_7b085575 IS DISTINCT FROM OLD.c_7b085575 OR NEW.c_9c34c901 IS DISTINCT FROM OLD.c_9c34c901 THEN
            RAISE EXCEPTION 'approve records the approver and changes neither the plan hash nor the evidence digest'; END IF;
    ELSIF ev.c_c11aaad4 = 8 THEN
        IF NEW.c_7b085575 IS NOT NULL OR NEW.c_9c34c901 IS NOT NULL OR NEW.c_58129092 IS NOT NULL THEN RAISE EXCEPTION 'withdraw clears the plan hash, the evidence digest and the approver'; END IF;
    ELSE
        IF NEW.c_7b085575 IS DISTINCT FROM OLD.c_7b085575 OR NEW.c_9c34c901 IS DISTINCT FROM OLD.c_9c34c901 OR NEW.c_58129092 IS DISTINCT FROM OLD.c_58129092 THEN
            RAISE EXCEPTION 'this change does not touch the plan hash, the evidence digest or the approver'; END IF;
    END IF;
    IF NEW.c_ff065d8e IS DISTINCT FROM OLD.c_ff065d8e OR NEW.c_9a699c13 IS DISTINCT FROM OLD.c_9a699c13 OR NEW.c_6a5a1c9e IS DISTINCT FROM OLD.c_6a5a1c9e THEN
        RAISE EXCEPTION 'applying a migration stage is not enabled'; END IF;
    NEW.c_76b7cb24 := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_46fc141d() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration stages are never deleted (cancel instead)';
END;
$$;
CREATE TRIGGER r_18151be3 BEFORE INSERT OR UPDATE ON t_9505570f FOR EACH ROW EXECUTE FUNCTION f_519e2ebd();
CREATE TRIGGER r_0842b19e BEFORE DELETE ON t_9505570f FOR EACH ROW EXECUTE FUNCTION f_46fc141d();
CREATE TRIGGER r_3af704c7 BEFORE TRUNCATE ON t_9505570f FOR EACH STATEMENT EXECUTE FUNCTION f_46fc141d();
