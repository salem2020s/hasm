#!/usr/bin/env node
// Deterministic generator for the company migration "migration evidence retention" (Phase 3.27 slice M8: immutable evidence items that reference sensitive, envelope-encrypted attachments of a migration stage, and the legal-hold flag of
// a stage's evidence; design: docs/strategy/mig/final/company-tail/retention-design/DESIGN.md; decisions D-082, D-085, D-090, D-578, D-668).
// STATUS (this comment is outside the SQL template): CANDIDATE INPUT, not authorized, not reviewed, never run against PostgreSQL. Number 0084 is PROVISIONAL (final number by merge order, docs/INTEGRATION-STATUS.md); a renumber voids every hash.
// To use it, copy it as tools/schema/company-0084-migration-evidence.cjs (protected path, owner authorization required) and run: node tools/schema/company-0084-migration-evidence.cjs --write | --check
// PREREQUISITE: migration 0083 (migration stage persistence) is installed, so that CompanySchema.MigrationStage.cs exists and the [[MigrationStage.*]] names resolve (the generator refuses an unknown existing name).
// NOTE: like the 0044, 0045, 0049, 0066, 0067, 0069, 0074 and 0083 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise).
const { run } = require("./lib-b6-generator.cjs");
const I = "{{MigrationEvidenceItem}}", H = "{{MigrationEvidenceHold}}";
const i = (n) => `{{MigrationEvidenceItem.${n}}}`, h = (n) => `{{MigrationEvidenceHold.${n}}}`;
const S = "[[MigrationStage.Table]]", st = (n) => `[[MigrationStage.${n}]]`;
const A = "[[Attachment.Table]]", a = (n) => `[[Attachment.${n}]]`;
const Z = "'00000000-0000-0000-0000-000000000000'::uuid";
const hex = (c) => `${c} ~ '^[0-9a-f]{64}$'`;
run({
  defaultNumber: "0084", slug: "migration_evidence", csName: "MigrationEvidence", mapName: "MigrationEvidenceMap", seed: "hasm.company.migration-evidence.v1:",
  title: "migration evidence retention (Phase 3.27 slice M8)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: migration evidence retention (Phase 3.27 slice M8). Forward-only and ADDITIVE: TWO new tables, their guard functions, indexes and triggers, and ONE new BEFORE UPDATE trigger on the existing attachment table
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

CREATE TABLE ${I} (
    ${i("Id")} uuid NOT NULL,
    ${i("StageId")} uuid NOT NULL,
    ${i("Role")} smallint NOT NULL,
    ${i("TemplateCode")} text NULL,
    ${i("AttachmentId")} uuid NOT NULL,
    ${i("ContentSha256")} char(64) NOT NULL,
    ${i("SizeBytes")} bigint NOT NULL,
    ${i("PlanHash")} char(64) NOT NULL,
    ${i("EvidenceDigest")} char(64) NOT NULL,
    ${i("RecordedBy")} uuid NOT NULL,
    ${i("RecordedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${i("Pk")} PRIMARY KEY (${i("Id")}),
    CONSTRAINT ${i("FkStage")} FOREIGN KEY (${i("StageId")}) REFERENCES ${S} (${st("Id")}),
    CONSTRAINT ${i("FkAttachment")} FOREIGN KEY (${i("AttachmentId")}) REFERENCES ${A} (${a("Id")}),
    CONSTRAINT ${i("UqAttachment")} UNIQUE (${i("AttachmentId")}),
    -- role 1 = original source file (needs the template code of the plan), role 2 = a reconciliation report (no template code); the role set is closed: a merged CHECK is permanent
    CONSTRAINT ${i("CkValues")} CHECK (${i("Role")} IN (1, 2) AND ${i("SizeBytes")} > 0 AND ${i("RecordedBy")} <> ${Z}
        AND ${hex(i("ContentSha256"))} AND ${hex(i("PlanHash"))} AND ${hex(i("EvidenceDigest"))}
        AND ((${i("Role")} = 1) = (${i("TemplateCode")} IS NOT NULL))
        AND (${i("TemplateCode")} IS NULL OR ${i("TemplateCode")} ~ '^[a-z][a-z0-9_]{1,39}$'))
);
-- uniqueness is only one item per attachment (UqAttachment); no rule about how many originals or reports a stage may have is invented here
CREATE INDEX ${i("IxStage")} ON ${I} (${i("StageId")});

CREATE TABLE ${H} (
    ${h("Id")} uuid NOT NULL,
    ${h("StageId")} uuid NOT NULL,
    ${h("Seq")} bigint NOT NULL,
    ${h("Action")} smallint NOT NULL,
    ${h("Actor")} uuid NOT NULL,
    ${h("Reason")} text NOT NULL,
    ${h("AtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${h("Pk")} PRIMARY KEY (${h("Id")}),
    CONSTRAINT ${h("FkStage")} FOREIGN KEY (${h("StageId")}) REFERENCES ${S} (${st("Id")}),
    CONSTRAINT ${h("UqSeq")} UNIQUE (${h("StageId")}, ${h("Seq")}),
    -- action 1 = place the hold, 2 = release it
    CONSTRAINT ${h("CkValues")} CHECK (${h("Seq")} >= 1 AND ${h("Action")} IN (1, 2) AND ${h("Actor")} <> ${Z}
        AND ${h("Reason")} = btrim(${h("Reason")}) AND char_length(${h("Reason")}) BETWEEN 1 AND 500)
);

-- ---- guards.
-- Evidence item: append-only; the stage row is locked (FOR NO KEY UPDATE, the lock of the 0083 event guard; the attachment is not locked: its removal is impossible for this kind, see the trigger below) and must be in state 2 to 5 (these states hold a plan hash and evidence digest); the attachment must be active, sensitive
-- (encrypted) and of kind migration_evidence with this stage as its subject. The hash, size, plan hash and evidence digest are COPIED (whatever the caller supplies is replaced), so an item can never contradict its attachment or its stage.
-- Under REPEATABLE READ or SERIALIZABLE a concurrent change of the stage row makes PostgreSQL raise a serialization failure instead of acting on a stale row; the attachment side needs no lock (see the trigger below).
CREATE FUNCTION ${i("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    stg ${S}%ROWTYPE;
    att ${A}%ROWTYPE;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'migration evidence items are append-only'; END IF;
    SELECT * INTO stg FROM ${S} x WHERE x.${st("Id")} = NEW.${i("StageId")} FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'evidence_stage_unknown: the migration stage does not exist'; END IF;
    IF stg.${st("State")} NOT IN (2, 3, 4, 5) THEN RAISE EXCEPTION 'evidence_stage_state: evidence is recorded only for a stage in state Prepared, Approved, Applied or Accepted'; END IF;
    SELECT * INTO att FROM ${A} y WHERE y.${a("Id")} = NEW.${i("AttachmentId")};
    IF NOT FOUND OR att.${a("SubjectKind")} <> 'migration_evidence' OR att.${a("SubjectId")} <> NEW.${i("StageId")} THEN
        RAISE EXCEPTION 'evidence_attachment_mismatch: the attachment is not migration evidence of this stage'; END IF;
    IF att.${a("State")} <> 1 THEN RAISE EXCEPTION 'evidence_attachment_removed: a removed attachment cannot be evidence'; END IF;
    IF att.${a("Sensitivity")} <> 2 THEN RAISE EXCEPTION 'evidence_attachment_not_encrypted: migration evidence is stored only as a sensitive (encrypted) attachment'; END IF;
    NEW.${i("ContentSha256")} := att.${a("Sha256")};
    NEW.${i("SizeBytes")} := att.${a("SizeBytes")};
    NEW.${i("PlanHash")} := stg.${st("PlanHash")};
    NEW.${i("EvidenceDigest")} := stg.${st("EvidenceDigest")};
    NEW.${i("RecordedAtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${i("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration evidence is append-only and is never deleted or truncated (there is no purge path)';
END;
$$;
CREATE TRIGGER ${i("TrRow")} BEFORE INSERT OR UPDATE ON ${I} FOR EACH ROW EXECUTE FUNCTION ${i("FnGuard")}();
CREATE TRIGGER ${i("TrDelete")} BEFORE DELETE ON ${I} FOR EACH ROW EXECUTE FUNCTION ${i("FnRefuse")}();
CREATE TRIGGER ${i("TrTruncate")} BEFORE TRUNCATE ON ${I} FOR EACH STATEMENT EXECUTE FUNCTION ${i("FnRefuse")}();

-- An attachment of kind migration_evidence never leaves the active state (a removed attachment is the only kind the retention purge of company 0031 can consider); re-wrapping its key id stays allowed (key rotation).
-- The rule depends ONLY on the row being updated (its kind is immutable under the 0024 guard, and the item guard accepts only that kind), never on another table or a snapshot, so it holds at every isolation level and under any concurrency.
-- Consequence: an evidence-kind upload that was never referenced by an item is not removable either (preservation default).
CREATE FUNCTION ${i("FnAttachmentGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'evidence_attachment_not_removable: an attachment of kind migration_evidence is retained and never removed';
END;
$$;
CREATE TRIGGER ${i("TrAttachmentRemoval")} BEFORE UPDATE ON ${A} FOR EACH ROW WHEN (OLD.${a("State")} IS DISTINCT FROM NEW.${a("State")} AND OLD.${a("SubjectKind")} = 'migration_evidence') EXECUTE FUNCTION ${i("FnAttachmentGuard")}();

-- Legal hold flag: append-only events per stage; the sequence is assigned here (1, 2, ... without gaps, under the stage row lock; every isolation level but READ COMMITTED is refused, the 0083 style, because a lock-only wait gives no serialization failure); a hold is placed only when none is active and released only while one is active, by a user other than
-- the one who placed it. The current flag of a stage is "the newest event is a place".
CREATE FUNCTION ${h("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_seq bigint;
    last_action smallint;
    last_actor uuid;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'legal hold events are append-only'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'hold_lock_needs_read_committed: legal hold events are recorded under READ COMMITTED only (a snapshot taken before the wait for the stage lock would be stale)'; END IF;
    PERFORM 1 FROM ${S} x WHERE x.${st("Id")} = NEW.${h("StageId")} FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'hold_stage_unknown: the migration stage does not exist'; END IF;
    SELECT y.${h("Seq")}, y.${h("Action")}, y.${h("Actor")} INTO last_seq, last_action, last_actor FROM ${H} y WHERE y.${h("StageId")} = NEW.${h("StageId")} ORDER BY y.${h("Seq")} DESC LIMIT 1;
    IF NEW.${h("Action")} = 1 AND last_action = 1 THEN RAISE EXCEPTION 'legal_hold_already_placed: the evidence of this stage is already under legal hold'; END IF;
    IF NEW.${h("Action")} = 2 AND last_action IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'legal_hold_not_placed: the evidence of this stage is not under legal hold'; END IF;
    IF NEW.${h("Action")} = 2 AND NEW.${h("Actor")} = last_actor THEN RAISE EXCEPTION 'legal_hold_release_needs_another_user: a hold is released by a user other than the one who placed it'; END IF;
    NEW.${h("Seq")} := coalesce(last_seq, 0) + 1;
    NEW.${h("AtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${h("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'legal hold events are append-only and are never deleted or truncated';
END;
$$;
CREATE TRIGGER ${h("TrRow")} BEFORE INSERT OR UPDATE ON ${H} FOR EACH ROW EXECUTE FUNCTION ${h("FnGuard")}();
CREATE TRIGGER ${h("TrDelete")} BEFORE DELETE ON ${H} FOR EACH ROW EXECUTE FUNCTION ${h("FnRefuse")}();
CREATE TRIGGER ${h("TrTruncate")} BEFORE TRUNCATE ON ${H} FOR EACH STATEMENT EXECUTE FUNCTION ${h("FnRefuse")}();
`,
});
