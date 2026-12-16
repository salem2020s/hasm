-- Migration 0084: migration evidence retention (Phase 3.27 slice M8). Forward-only and ADDITIVE: TWO new tables, their guard functions, indexes and triggers, and ONE new BEFORE UPDATE trigger on the existing attachment table
-- (additive, like the guards of 0034, 0055 and 0058; no existing function is replaced, no existing table is altered). Nothing is seeded. Runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT on both tables,
-- no UPDATE of any column, never DELETE or TRUNCATE). INERT: nothing writes these tables in production until the wiring slice.
-- WHAT IT IS: (1) the immutable EVIDENCE ITEMS of a migration stage: each item names one ENCRYPTED, retained attachment (the bytes stay in the attachment store, application-level AES-256-GCM envelope under the versioned master key; this migration
-- stores NO bytes, NO ciphertext and NO key material) either as an ORIGINAL source file (role 1, which carries the template code of the plan) or as the canonical RECONCILIATION REPORT (role 2); the database enforces NO uniqueness per template code, plan hash or evidence digest, any number of items may be recorded; each item carries, together with the plain-text
-- SHA-256 and size (copied from the attachment by the guard), the plan hash and the evidence digest of the stage at the time (copied from the stage by the guard); (2) the append-only LEGAL HOLD FLAG of the evidence of a stage: place and
-- release events, the current flag is the newest event; a hold is released by a user other than the one who placed it, with a written reason (the convention of the legal holds of company 0031).
-- RETENTION: NO retention period is encoded anywhere (periods are an owner decision per jurisdiction, D-082 and design line 198) and NO purge path exists: there is no DELETE or TRUNCATE (PostgreSQL refuses both), no removal state, no expiry column;
-- an attachment of kind migration_evidence can never be removed (the new trigger on the attachment table refuses the removal state, depending only on the row itself and so at every isolation level), so the removal-based purge of company 0031 never applies to it. A future, separately authorized
-- migration would have to add any purge, and must consult the hold flag. The hold flag is read by the retention service (RetentionService, reader ReadEvidenceHoldCodeAsync): while the newest event of ANY stage of a company is a place, every backup of that company is kept (the hold code attachment_hold); it blocks nothing else.
-- Invariants enforced by PostgreSQL: evidence items and hold events are append-only; an item is accepted only for a stage IN STATE Prepared, Approved, Applied or Accepted (2 to 5; a Rejected or Cancelled stage accepts none, although it keeps its hash and digest) and only for an ACTIVE, SENSITIVE
-- (encrypted) attachment of kind migration_evidence whose subject is that stage; the stage row is locked while the item is checked. Role 2 items are additional evidence: any number of reports may be recorded; the EvidenceDigest copied
-- onto an item is the digest OF THE STAGE (design 5.4), while the bytes of the file itself are bound by ContentSha256.
-- The database does NOT know whether the stored bytes decrypt (key availability is the application and the key backup, D-061/D-085), nor the content of the report; hashes are stored as given by the attachment row and never recomputed.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0084-migration-evidence.cjs (logical dictionary: CompanySchema.MigrationEvidence.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_b604542a (
    c_486f098e uuid NOT NULL,
    c_9f285a3e uuid NOT NULL,
    c_34362273 smallint NOT NULL,
    c_babd9683 text NULL,
    c_5130b725 uuid NOT NULL,
    c_651a40fb char(64) NOT NULL,
    c_45343b77 bigint NOT NULL,
    c_5a177a14 char(64) NOT NULL,
    c_20241e70 char(64) NOT NULL,
    c_f7c1a147 uuid NOT NULL,
    c_639ce355 timestamptz NOT NULL,
    CONSTRAINT k_76fd4e8c PRIMARY KEY (c_486f098e),
    CONSTRAINT k_7823181c FOREIGN KEY (c_9f285a3e) REFERENCES t_9505570f (c_9698fc1e),
    CONSTRAINT k_3748d8e4 FOREIGN KEY (c_5130b725) REFERENCES t_f3dfaa38 (c_65bde0b1),
    CONSTRAINT k_ef4380c8 UNIQUE (c_5130b725),
    -- role 1 = original source file (needs the template code of the plan), role 2 = a reconciliation report (no template code); the role set is closed: a merged CHECK is permanent
    CONSTRAINT k_38c0e7d9 CHECK (c_34362273 IN (1, 2) AND c_45343b77 > 0 AND c_f7c1a147 <> '00000000-0000-0000-0000-000000000000'::uuid
        AND c_651a40fb ~ '^[0-9a-f]{64}$' AND c_5a177a14 ~ '^[0-9a-f]{64}$' AND c_20241e70 ~ '^[0-9a-f]{64}$'
        AND ((c_34362273 = 1) = (c_babd9683 IS NOT NULL))
        AND (c_babd9683 IS NULL OR c_babd9683 ~ '^[a-z][a-z0-9_]{1,39}$'))
);
-- uniqueness is only one item per attachment (UqAttachment); no rule about how many originals or reports a stage may have is invented here
CREATE INDEX k_13a6e712 ON t_b604542a (c_9f285a3e);

CREATE TABLE t_fcff1145 (
    c_323bd526 uuid NOT NULL,
    c_0bed300d uuid NOT NULL,
    c_80775819 bigint NOT NULL,
    c_64a6fc6f smallint NOT NULL,
    c_e5eafce5 uuid NOT NULL,
    c_f4c6eed2 text NOT NULL,
    c_0b2fc4b7 timestamptz NOT NULL,
    CONSTRAINT k_c19b9d1d PRIMARY KEY (c_323bd526),
    CONSTRAINT k_53944a35 FOREIGN KEY (c_0bed300d) REFERENCES t_9505570f (c_9698fc1e),
    CONSTRAINT k_41ce715a UNIQUE (c_0bed300d, c_80775819),
    -- action 1 = place the hold, 2 = release it
    CONSTRAINT k_5169a65d CHECK (c_80775819 >= 1 AND c_64a6fc6f IN (1, 2) AND c_e5eafce5 <> '00000000-0000-0000-0000-000000000000'::uuid
        AND c_f4c6eed2 = btrim(c_f4c6eed2) AND char_length(c_f4c6eed2) BETWEEN 1 AND 500)
);

-- ---- guards.
-- Evidence item: append-only; the stage row is locked (FOR NO KEY UPDATE, the lock of the 0083 event guard; the attachment is not locked: its removal is impossible for this kind, see the trigger below) and must be in state 2 to 5 (these states hold a plan hash and evidence digest); the attachment must be active, sensitive
-- (encrypted) and of kind migration_evidence with this stage as its subject. The hash, size, plan hash and evidence digest are COPIED (whatever the caller supplies is replaced), so an item can never contradict its attachment or its stage.
-- Under REPEATABLE READ or SERIALIZABLE a concurrent change of the stage row makes PostgreSQL raise a serialization failure instead of acting on a stale row; the attachment side needs no lock (see the trigger below).
CREATE FUNCTION f_56f16588() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    stg t_9505570f%ROWTYPE;
    att t_f3dfaa38%ROWTYPE;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'migration evidence items are append-only'; END IF;
    SELECT * INTO stg FROM t_9505570f x WHERE x.c_9698fc1e = NEW.c_9f285a3e FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'evidence_stage_unknown: the migration stage does not exist'; END IF;
    IF stg.c_978b0867 NOT IN (2, 3, 4, 5) THEN RAISE EXCEPTION 'evidence_stage_state: evidence is recorded only for a stage in state Prepared, Approved, Applied or Accepted'; END IF;
    SELECT * INTO att FROM t_f3dfaa38 y WHERE y.c_65bde0b1 = NEW.c_5130b725;
    IF NOT FOUND OR att.c_9b5672bf <> 'migration_evidence' OR att.c_88621505 <> NEW.c_9f285a3e THEN
        RAISE EXCEPTION 'evidence_attachment_mismatch: the attachment is not migration evidence of this stage'; END IF;
    IF att.c_24b87a8d <> 1 THEN RAISE EXCEPTION 'evidence_attachment_removed: a removed attachment cannot be evidence'; END IF;
    IF att.c_91e3f5ff <> 2 THEN RAISE EXCEPTION 'evidence_attachment_not_encrypted: migration evidence is stored only as a sensitive (encrypted) attachment'; END IF;
    NEW.c_651a40fb := att.c_5b654f92;
    NEW.c_45343b77 := att.c_8eae406a;
    NEW.c_5a177a14 := stg.c_7b085575;
    NEW.c_20241e70 := stg.c_9c34c901;
    NEW.c_639ce355 := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_443e0916() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration evidence is append-only and is never deleted or truncated (there is no purge path)';
END;
$$;
CREATE TRIGGER r_9fbb34ca BEFORE INSERT OR UPDATE ON t_b604542a FOR EACH ROW EXECUTE FUNCTION f_56f16588();
CREATE TRIGGER r_1192a9fc BEFORE DELETE ON t_b604542a FOR EACH ROW EXECUTE FUNCTION f_443e0916();
CREATE TRIGGER r_38a8c65a BEFORE TRUNCATE ON t_b604542a FOR EACH STATEMENT EXECUTE FUNCTION f_443e0916();

-- An attachment of kind migration_evidence never leaves the active state (a removed attachment is the only kind the retention purge of company 0031 can consider); re-wrapping its key id stays allowed (key rotation).
-- The rule depends ONLY on the row being updated (its kind is immutable under the 0024 guard, and the item guard accepts only that kind), never on another table or a snapshot, so it holds at every isolation level and under any concurrency.
-- Consequence: an evidence-kind upload that was never referenced by an item is not removable either (preservation default).
CREATE FUNCTION f_024d8607() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'evidence_attachment_not_removable: an attachment of kind migration_evidence is retained and never removed';
END;
$$;
CREATE TRIGGER r_bd5e8169 BEFORE UPDATE ON t_f3dfaa38 FOR EACH ROW WHEN (OLD.c_24b87a8d IS DISTINCT FROM NEW.c_24b87a8d AND OLD.c_9b5672bf = 'migration_evidence') EXECUTE FUNCTION f_024d8607();

-- Legal hold flag: append-only events per stage; the sequence is assigned here (1, 2, ... without gaps, under the stage row lock; every isolation level but READ COMMITTED is refused, the 0083 style, because a lock-only wait gives no serialization failure); a hold is placed only when none is active and released only while one is active, by a user other than
-- the one who placed it. The current flag of a stage is "the newest event is a place".
CREATE FUNCTION f_425efbb2() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_seq bigint;
    last_action smallint;
    last_actor uuid;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'legal hold events are append-only'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'hold_lock_needs_read_committed: legal hold events are recorded under READ COMMITTED only (a snapshot taken before the wait for the stage lock would be stale)'; END IF;
    PERFORM 1 FROM t_9505570f x WHERE x.c_9698fc1e = NEW.c_0bed300d FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'hold_stage_unknown: the migration stage does not exist'; END IF;
    SELECT y.c_80775819, y.c_64a6fc6f, y.c_e5eafce5 INTO last_seq, last_action, last_actor FROM t_fcff1145 y WHERE y.c_0bed300d = NEW.c_0bed300d ORDER BY y.c_80775819 DESC LIMIT 1;
    IF NEW.c_64a6fc6f = 1 AND last_action = 1 THEN RAISE EXCEPTION 'legal_hold_already_placed: the evidence of this stage is already under legal hold'; END IF;
    IF NEW.c_64a6fc6f = 2 AND last_action IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'legal_hold_not_placed: the evidence of this stage is not under legal hold'; END IF;
    IF NEW.c_64a6fc6f = 2 AND NEW.c_e5eafce5 = last_actor THEN RAISE EXCEPTION 'legal_hold_release_needs_another_user: a hold is released by a user other than the one who placed it'; END IF;
    NEW.c_80775819 := coalesce(last_seq, 0) + 1;
    NEW.c_0b2fc4b7 := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_6dd54b01() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'legal hold events are append-only and are never deleted or truncated';
END;
$$;
CREATE TRIGGER r_009fb6e2 BEFORE INSERT OR UPDATE ON t_fcff1145 FOR EACH ROW EXECUTE FUNCTION f_425efbb2();
CREATE TRIGGER r_8be0fe0e BEFORE DELETE ON t_fcff1145 FOR EACH ROW EXECUTE FUNCTION f_6dd54b01();
CREATE TRIGGER r_564efbb0 BEFORE TRUNCATE ON t_fcff1145 FOR EACH STATEMENT EXECUTE FUNCTION f_6dd54b01();
