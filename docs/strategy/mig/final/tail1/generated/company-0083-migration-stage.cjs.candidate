#!/usr/bin/env node
// Deterministic generator for the company migration of the "migration stage persistence" (Phase 3.27 slice M4b: the stage of an opening migration, its append-only transition log, the per-company duty profile
// requests and the append-only duty profile versions; design: docs/strategy/mig/final/company-tail/stage-persistence-design/DESIGN.md; decisions D-578, D-642).
// STATUS (this comment is outside the SQL template): CANDIDATE INPUT, not authorized, not reviewed, never run against PostgreSQL. Number 0083 is PROVISIONAL (final number by merge order, docs/INTEGRATION-STATUS.md).
// To use it, copy it as tools/schema/company-0083-migration-stage.cjs (protected path, owner authorization required) and run: node tools/schema/company-0083-migration-stage.cjs --write | --check
// NOTE: like the 0044, 0045, 0049, 0066, 0067, 0069 and 0074 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise).
const { run } = require("./lib-b6-generator.cjs");
const S = "{{MigrationStage}}", E = "{{MigrationStageEvent}}", R = "{{MigrationDutyProfileRequest}}", V = "{{MigrationDutyProfileVersion}}";
const s = (n) => `{{MigrationStage.${n}}}`, e = (n) => `{{MigrationStageEvent.${n}}}`, r = (n) => `{{MigrationDutyProfileRequest.${n}}}`, v = (n) => `{{MigrationDutyProfileVersion.${n}}}`;
const LOCK = "-9005555585014814909";   // pg_advisory_xact_lock key = first 8 bytes (big endian, signed) of SHA-256("hasm.company.migration-stage.lock.v1"); serialises stage creation and profile version insertion
const Z = "'00000000-0000-0000-0000-000000000000'::uuid";
const ne = (a, b) => `(${a} IS NULL OR ${b} IS NULL OR ${a} <> ${b})`;
const hex = (c) => `(${c} IS NULL OR ${c} ~ '^[0-9a-f]{64}$')`;
run({
  referencedBy: [/_company_migration_evidence\.sql$|CompanySchema\.MigrationEvidence\.cs$/],   // a later migration (Phase 3.27 M8, 0084) that REFERENCES the names of this one
  defaultNumber: "0083", slug: "migration_stage", csName: "MigrationStage", mapName: "MigrationStageMap", seed: "hasm.company.migration-stage.v1:",
  title: "migration stage persistence (Phase 3.27 slice M4b)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: migration stage persistence (Phase 3.27 slice M4b). Forward-only and ADDITIVE: FOUR new tables, their guard functions, indexes and triggers; no existing object is replaced or modified; nothing is seeded;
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

CREATE TABLE ${S} (
    ${s("Id")} uuid NOT NULL,
    ${s("Kind")} smallint NOT NULL,
    ${s("State")} smallint NOT NULL,
    ${s("Revision")} bigint NOT NULL,
    ${s("Profile")} smallint NOT NULL,
    ${s("CutoverDate")} date NOT NULL,
    ${s("TimezoneId")} text NOT NULL,
    ${s("PlanHash")} char(64) NULL,
    ${s("EvidenceDigest")} char(64) NULL,
    ${s("PreparedBy")} uuid NOT NULL,
    ${s("ApprovedBy")} uuid NULL,
    ${s("AppliedBy")} uuid NULL,
    ${s("AcceptedBy")} uuid NULL,
    ${s("ApplyEvidenceDigest")} char(64) NULL,
    ${s("BackupVerified")} boolean NULL,
    ${s("RecoveryRehearsed")} boolean NULL,
    ${s("CutoverPeriodOpenAtApply")} boolean NULL,
    ${s("PostApplyReconciliationPassed")} boolean NULL,
    ${s("CreatedAtUtc")} timestamptz NOT NULL,
    ${s("UpdatedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${s("Pk")} PRIMARY KEY (${s("Id")}),
    CONSTRAINT ${s("CkValues")} CHECK (${s("Kind")} IN (1) AND ${s("State")} BETWEEN 1 AND 7 AND ${s("Revision")} >= 1 AND ${s("Profile")} IN (1, 2)
        AND ${s("TimezoneId")} = btrim(${s("TimezoneId")}) AND char_length(${s("TimezoneId")}) BETWEEN 1 AND 100
        AND ${hex(s("PlanHash"))} AND ${hex(s("EvidenceDigest"))} AND ${hex(s("ApplyEvidenceDigest"))}
        AND ${s("PreparedBy")} <> ${Z} AND (${s("ApprovedBy")} IS NULL OR ${s("ApprovedBy")} <> ${Z}) AND (${s("AppliedBy")} IS NULL OR ${s("AppliedBy")} <> ${Z}) AND (${s("AcceptedBy")} IS NULL OR ${s("AcceptedBy")} <> ${Z})),
    -- the plan hash and the evidence digest exist together; Draft has neither and no approver; Prepared to Accepted have both; Rejected has no approver; Approved, Applied and Accepted have the approver
    CONSTRAINT ${s("CkShape")} CHECK ((${s("PlanHash")} IS NULL) = (${s("EvidenceDigest")} IS NULL)
        AND (${s("State")} <> 1 OR (${s("PlanHash")} IS NULL AND ${s("ApprovedBy")} IS NULL))
        AND (${s("State")} NOT IN (2, 3, 4, 5) OR ${s("PlanHash")} IS NOT NULL)
        AND (${s("State")} NOT IN (2, 6) OR ${s("ApprovedBy")} IS NULL)
        AND (${s("State")} NOT IN (3, 4, 5) OR ${s("ApprovedBy")} IS NOT NULL)
        AND ((${s("State")} IN (4, 5)) = (${s("AppliedBy")} IS NOT NULL))
        AND ((${s("State")} = 5) = (${s("AcceptedBy")} IS NOT NULL))
        AND ((${s("State")} IN (4, 5)) = (${s("ApplyEvidenceDigest")} IS NOT NULL))
        AND ((${s("State")} IN (4, 5)) = (${s("BackupVerified")} IS NOT NULL AND ${s("RecoveryRehearsed")} IS NOT NULL AND ${s("CutoverPeriodOpenAtApply")} IS NOT NULL))
        AND ((${s("State")} = 5) = (${s("PostApplyReconciliationPassed")} IS NOT NULL))
        AND (${s("ApplyEvidenceDigest")} IS NULL OR ${s("ApplyEvidenceDigest")} = ${s("EvidenceDigest")})),
    -- duty separation of the frozen profile (design 4.1): never coinciding in either profile: preparer-approver, approver-applier, applier-accepter, preparer-accepter; FourPerson also preparer-applier and approver-accepter
    CONSTRAINT ${s("CkDuties")} CHECK (${ne(s("PreparedBy"), s("ApprovedBy"))} AND ${ne(s("ApprovedBy"), s("AppliedBy"))} AND ${ne(s("AppliedBy"), s("AcceptedBy"))} AND ${ne(s("PreparedBy"), s("AcceptedBy"))}
        AND (${s("Profile")} <> 1 OR (${ne(s("PreparedBy"), s("AppliedBy"))} AND ${ne(s("ApprovedBy"), s("AcceptedBy"))})))
);
-- the re-run guard of the design (opening_already_applied): at most one applied or accepted stage per kind
CREATE UNIQUE INDEX ${s("UqApplied")} ON ${S} (${s("Kind")}) WHERE ${s("State")} IN (4, 5);
CREATE INDEX ${s("IxState")} ON ${S} (${s("State")});

CREATE TABLE ${E} (
    ${e("Id")} uuid NOT NULL,
    ${e("StageId")} uuid NOT NULL,
    ${e("Revision")} bigint NOT NULL,
    ${e("Action")} smallint NOT NULL,
    ${e("FromState")} smallint NOT NULL,
    ${e("ToState")} smallint NOT NULL,
    ${e("Actor")} uuid NOT NULL,
    ${e("AtUtc")} timestamptz NOT NULL,
    ${e("PlanHash")} char(64) NULL,
    ${e("EvidenceDigest")} char(64) NULL,
    ${e("TxId")} bigint NOT NULL,
    ${e("Note")} text NULL,
    CONSTRAINT ${e("Pk")} PRIMARY KEY (${e("Id")}),
    CONSTRAINT ${e("FkStage")} FOREIGN KEY (${e("StageId")}) REFERENCES ${S} (${s("Id")}),
    CONSTRAINT ${e("UqRevision")} UNIQUE (${e("StageId")}, ${e("Revision")}),
    CONSTRAINT ${e("CkValues")} CHECK (${e("Revision")} >= 2 AND ${e("Action")} BETWEEN 1 AND 8 AND ${e("FromState")} BETWEEN 1 AND 7 AND ${e("ToState")} BETWEEN 1 AND 7 AND ${e("Actor")} <> ${Z}
        AND ${hex(e("PlanHash"))} AND ${hex(e("EvidenceDigest"))}
        AND (${e("Note")} IS NULL OR (${e("Note")} = btrim(${e("Note")}) AND char_length(${e("Note")}) BETWEEN 1 AND 500)))
);
CREATE INDEX ${e("IxStage")} ON ${E} (${e("StageId")});

CREATE TABLE ${R} (
    ${r("Id")} uuid NOT NULL,
    ${r("RequestedProfile")} smallint NOT NULL,
    ${r("CurrentProfileAtRequest")} smallint NOT NULL,
    ${r("RequestedBy")} uuid NOT NULL,
    ${r("RequestedAtUtc")} timestamptz NOT NULL,
    ${r("Reason")} text NOT NULL,
    ${r("Status")} smallint NOT NULL,
    ${r("DecidedBy")} uuid NULL,
    ${r("DecidedAtUtc")} timestamptz NULL,
    ${r("DecisionNote")} text NULL,
    ${r("EligibleUsersAtDecision")} integer NULL,
    CONSTRAINT ${r("Pk")} PRIMARY KEY (${r("Id")}),
    CONSTRAINT ${r("CkValues")} CHECK (${r("RequestedProfile")} IN (1, 2) AND ${r("CurrentProfileAtRequest")} IN (1, 2) AND ${r("RequestedProfile")} <> ${r("CurrentProfileAtRequest")} AND ${r("Status")} BETWEEN 1 AND 4
        AND ${r("RequestedBy")} <> ${Z} AND (${r("DecidedBy")} IS NULL OR ${r("DecidedBy")} <> ${Z})
        AND ${r("Reason")} = btrim(${r("Reason")}) AND char_length(${r("Reason")}) BETWEEN 1 AND 500
        AND (${r("DecisionNote")} IS NULL OR (${r("DecisionNote")} = btrim(${r("DecisionNote")}) AND char_length(${r("DecisionNote")}) BETWEEN 1 AND 500))
        AND (${r("EligibleUsersAtDecision")} IS NULL OR ${r("EligibleUsersAtDecision")} >= 0)),
    -- pending: no decision; approved: a user other than the requester and the eligible user count seen; rejected: another user; withdrawn: the requester
    CONSTRAINT ${r("CkDecision")} CHECK ((${r("Status")} = 1) = (${r("DecidedBy")} IS NULL AND ${r("DecidedAtUtc")} IS NULL AND ${r("DecisionNote")} IS NULL AND ${r("EligibleUsersAtDecision")} IS NULL)
        AND (${r("Status")} <> 2 OR (${r("DecidedBy")} <> ${r("RequestedBy")} AND ${r("EligibleUsersAtDecision")} IS NOT NULL))
        AND (${r("Status")} <> 3 OR ${r("DecidedBy")} <> ${r("RequestedBy")})
        AND (${r("Status")} <> 4 OR ${r("DecidedBy")} = ${r("RequestedBy")}))
);
-- at most one pending request per company
CREATE UNIQUE INDEX ${r("UqPending")} ON ${R} (${r("Status")}) WHERE ${r("Status")} = 1;

CREATE TABLE ${V} (
    ${v("SeqNo")} bigint NOT NULL,
    ${v("Profile")} smallint NOT NULL,
    ${v("Origin")} smallint NOT NULL,
    ${v("RequestId")} uuid NULL,
    ${v("RequestedBy")} uuid NULL,
    ${v("DecidedBy")} uuid NULL,
    ${v("RecordedBy")} uuid NOT NULL,
    ${v("EffectiveAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${v("Pk")} PRIMARY KEY (${v("SeqNo")}),
    CONSTRAINT ${v("FkRequest")} FOREIGN KEY (${v("RequestId")}) REFERENCES ${R} (${r("Id")}),
    CONSTRAINT ${v("UqRequest")} UNIQUE (${v("RequestId")}),
    -- origin 1 = approved through a request (the approved request is linked, both actors copied from it); origin 2 = the system default (no request, no requester or approver, only as the first version)
    CONSTRAINT ${v("CkValues")} CHECK (${v("SeqNo")} >= 1 AND ${v("Profile")} IN (1, 2) AND ${v("Origin")} IN (1, 2) AND ${v("RecordedBy")} <> ${Z}
        AND ((${v("Origin")} = 1 AND ${v("RequestId")} IS NOT NULL AND ${v("RequestedBy")} IS NOT NULL AND ${v("DecidedBy")} IS NOT NULL AND ${v("RequestedBy")} <> ${v("DecidedBy")})
          OR (${v("Origin")} = 2 AND ${v("RequestId")} IS NULL AND ${v("RequestedBy")} IS NULL AND ${v("DecidedBy")} IS NULL AND ${v("SeqNo")} = 1)))
);

-- ---- guards. The profile in force is the profile of the newest version, or 1 (FourPerson) when none exists.
-- Profile version: contiguous numbers (the primary key refuses a concurrent duplicate), no change while a stage is in Draft, Prepared, Approved or Applied, and for origin 1 the linked request must be approved, for the requested
-- profile, decided by another user and made against the profile still in force (the actors are copied from the request, whatever the caller supplies).
CREATE FUNCTION ${v("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_seq bigint;
    inforce smallint;
    req ${R}%ROWTYPE;
BEGIN
    IF NEW.${v("Origin")} = 2 THEN RAISE EXCEPTION 'profile_bootstrap_not_enabled: a system default duty profile version needs the owner answer to Q-MIG-009 and a later authorized function replacement'; END IF;
    PERFORM pg_advisory_xact_lock(${LOCK});
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'profile_lock_needs_read_committed: the duty profile and the migration stage are changed under READ COMMITTED only (a snapshot taken before the wait for the lock would be stale)'; END IF;
    SELECT x.${v("SeqNo")}, x.${v("Profile")} INTO last_seq, inforce FROM ${V} x ORDER BY x.${v("SeqNo")} DESC LIMIT 1;
    IF NEW.${v("SeqNo")} <> coalesce(last_seq, 0) + 1 THEN RAISE EXCEPTION 'duty profile versions are numbered contiguously from 1'; END IF;
    inforce := coalesce(inforce, 1);
    IF EXISTS (SELECT 1 FROM ${S} y WHERE y.${s("State")} IN (1, 2, 3, 4)) THEN RAISE EXCEPTION 'profile_change_during_migration: the duty profile is not changed while a migration stage is open'; END IF;
    IF NEW.${v("Origin")} = 1 THEN
        SELECT * INTO req FROM ${R} q WHERE q.${r("Id")} = NEW.${v("RequestId")};
        IF NOT FOUND OR req.${r("Status")} <> 2 THEN RAISE EXCEPTION 'a duty profile version needs an approved request'; END IF;
        IF req.${r("RequestedProfile")} <> NEW.${v("Profile")} OR req.${r("CurrentProfileAtRequest")} <> inforce THEN RAISE EXCEPTION 'the request does not match the profile or the profile in force'; END IF;
        NEW.${v("RequestedBy")} := req.${r("RequestedBy")};
        NEW.${v("DecidedBy")} := req.${r("DecidedBy")};
    END IF;
    NEW.${v("EffectiveAtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${v("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'duty profile versions are append-only';
END;
$$;
CREATE TRIGGER ${v("TrRow")} BEFORE INSERT ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnGuard")}();
CREATE TRIGGER ${v("TrUpdate")} BEFORE UPDATE ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnRefuse")}();
CREATE TRIGGER ${v("TrDelete")} BEFORE DELETE ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnRefuse")}();
CREATE TRIGGER ${v("TrTruncate")} BEFORE TRUNCATE ON ${V} FOR EACH STATEMENT EXECUTE FUNCTION ${v("FnRefuse")}();

-- Profile request: starts pending against the profile in force; decided ONCE (approved only against an unchanged profile in force); nothing else ever changes; never deleted.
CREATE FUNCTION ${r("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    inforce smallint;
BEGIN
    SELECT x.${v("Profile")} INTO inforce FROM ${V} x ORDER BY x.${v("SeqNo")} DESC LIMIT 1;
    inforce := coalesce(inforce, 1);
    IF TG_OP = 'INSERT' THEN
        IF NEW.${r("Status")} <> 1 THEN RAISE EXCEPTION 'a duty profile request starts pending'; END IF;
        IF NEW.${r("CurrentProfileAtRequest")} <> inforce THEN RAISE EXCEPTION 'profile_unchanged or stale: the request must name the profile in force'; END IF;
        NEW.${r("RequestedAtUtc")} := now();
        RETURN NEW;
    END IF;
    IF OLD.${r("Status")} <> 1 THEN RAISE EXCEPTION 'a decided duty profile request never changes'; END IF;
    IF NEW.${r("Id")} <> OLD.${r("Id")} OR NEW.${r("RequestedProfile")} <> OLD.${r("RequestedProfile")} OR NEW.${r("CurrentProfileAtRequest")} <> OLD.${r("CurrentProfileAtRequest")}
       OR NEW.${r("RequestedBy")} <> OLD.${r("RequestedBy")} OR NEW.${r("RequestedAtUtc")} <> OLD.${r("RequestedAtUtc")} OR NEW.${r("Reason")} <> OLD.${r("Reason")} THEN
        RAISE EXCEPTION 'only the decision of a duty profile request changes'; END IF;
    IF NEW.${r("Status")} = 2 AND OLD.${r("CurrentProfileAtRequest")} <> inforce THEN RAISE EXCEPTION 'the profile in force changed since the request'; END IF;
    NEW.${r("DecidedAtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${r("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'duty profile requests are never deleted';
END;
$$;
CREATE TRIGGER ${r("TrRow")} BEFORE INSERT OR UPDATE ON ${R} FOR EACH ROW EXECUTE FUNCTION ${r("FnGuard")}();
CREATE TRIGGER ${r("TrDelete")} BEFORE DELETE ON ${R} FOR EACH ROW EXECUTE FUNCTION ${r("FnRefuse")}();
CREATE TRIGGER ${r("TrTruncate")} BEFORE TRUNCATE ON ${R} FOR EACH STATEMENT EXECUTE FUNCTION ${r("FnRefuse")}();

-- Transition log: judged against the stage row under its lock. THE APPLY GATE: every transition into Applied (4) or Accepted (5), and the actions Apply (4) and Accept (5), is refused here; activation replaces this function in a later migration.
-- Actions: 1 Prepare, 2 Approve, 3 Reject, 4 Apply, 5 Accept, 6 Cancel, 7 Edit, 8 Withdraw. Edges: Prepare 1 to 2; Approve 2 to 3; Reject 2 to 6; Cancel 1, 2 or 3 to 7; Edit 1 to 1; Withdraw 2 or 3 to 1.
CREATE FUNCTION ${e("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st ${S}%ROWTYPE;
    inforce smallint;
BEGIN
    IF NEW.${e("Action")} IN (4, 5) OR NEW.${e("ToState")} IN (4, 5) THEN RAISE EXCEPTION 'apply_not_authorized: applying or accepting a migration stage is not enabled'; END IF;
    SELECT * INTO st FROM ${S} x WHERE x.${s("Id")} = NEW.${e("StageId")} FOR NO KEY UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the migration stage does not exist'; END IF;
    IF NEW.${e("Revision")} <> st.${s("Revision")} + 1 THEN RAISE EXCEPTION 'stale_revision: a stage change advances the revision by exactly one'; END IF;
    IF NEW.${e("FromState")} <> st.${s("State")} THEN RAISE EXCEPTION 'invalid_transition: the logged state is not the state of the stage'; END IF;
    SELECT x.${v("Profile")} INTO inforce FROM ${V} x ORDER BY x.${v("SeqNo")} DESC LIMIT 1;
    IF coalesce(inforce, 1) <> st.${s("Profile")} THEN RAISE EXCEPTION 'duty_profile_changed: the profile in force is not the profile of the stage'; END IF;
    IF NOT ((NEW.${e("Action")} = 1 AND NEW.${e("FromState")} = 1 AND NEW.${e("ToState")} = 2)
         OR (NEW.${e("Action")} = 2 AND NEW.${e("FromState")} = 2 AND NEW.${e("ToState")} = 3)
         OR (NEW.${e("Action")} = 3 AND NEW.${e("FromState")} = 2 AND NEW.${e("ToState")} = 6)
         OR (NEW.${e("Action")} = 6 AND NEW.${e("FromState")} IN (1, 2, 3) AND NEW.${e("ToState")} = 7)
         OR (NEW.${e("Action")} = 7 AND NEW.${e("FromState")} = 1 AND NEW.${e("ToState")} = 1)
         OR (NEW.${e("Action")} = 8 AND NEW.${e("FromState")} IN (2, 3) AND NEW.${e("ToState")} = 1)) THEN
        RAISE EXCEPTION 'invalid_transition'; END IF;
    -- actors: prepare, edit and withdraw belong to the preparer; cancel of a draft to the preparer, of a prepared or approved stage to the preparer or the approver; approve and reject never to the preparer
    IF NEW.${e("Action")} IN (1, 7, 8) AND NEW.${e("Actor")} <> st.${s("PreparedBy")} THEN RAISE EXCEPTION 'not_stage_preparer'; END IF;
    IF NEW.${e("Action")} = 6 AND st.${s("State")} = 1 AND NEW.${e("Actor")} <> st.${s("PreparedBy")} THEN RAISE EXCEPTION 'not_stage_preparer'; END IF;
    IF NEW.${e("Action")} = 6 AND st.${s("State")} <> 1 AND NEW.${e("Actor")} <> st.${s("PreparedBy")} AND NEW.${e("Actor")} IS DISTINCT FROM st.${s("ApprovedBy")} THEN RAISE EXCEPTION 'duty_separation_violation'; END IF;
    IF NEW.${e("Action")} IN (2, 3) AND NEW.${e("Actor")} = st.${s("PreparedBy")} THEN RAISE EXCEPTION 'self_approval_forbidden'; END IF;
    -- plan hash and evidence digest: presented at prepare (frozen by the stage guard), compared at approve, taken from the stage otherwise
    IF NEW.${e("Action")} = 1 THEN
        IF NEW.${e("PlanHash")} IS NULL THEN RAISE EXCEPTION 'plan_hash_missing'; END IF;
        IF NEW.${e("EvidenceDigest")} IS NULL THEN RAISE EXCEPTION 'evidence_digest_missing'; END IF;
    ELSIF NEW.${e("Action")} = 2 THEN
        IF NEW.${e("PlanHash")} IS DISTINCT FROM st.${s("PlanHash")} THEN RAISE EXCEPTION 'plan_changed_since_approval'; END IF;
        IF NEW.${e("EvidenceDigest")} IS DISTINCT FROM st.${s("EvidenceDigest")} THEN RAISE EXCEPTION 'evidence_changed_since_approval'; END IF;
    ELSIF NEW.${e("Action")} = 7 THEN
        NEW.${e("PlanHash")} := NULL; NEW.${e("EvidenceDigest")} := NULL;
    ELSE
        NEW.${e("PlanHash")} := st.${s("PlanHash")}; NEW.${e("EvidenceDigest")} := st.${s("EvidenceDigest")};
    END IF;
    NEW.${e("TxId")} := txid_current();
    NEW.${e("AtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${e("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration stage events are append-only';
END;
$$;
-- A logged event must be followed, in the same transaction, by the stage change it describes (checked at commit: the stage has reached the revision of the event, which only the stage guard can do and only with this very event;
-- later changes of the same stage in the same transaction are allowed).
CREATE FUNCTION ${e("FnCommit")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM ${S} x WHERE x.${s("Id")} = NEW.${e("StageId")} AND x.${s("Revision")} >= NEW.${e("Revision")}) THEN
        RAISE EXCEPTION 'a migration stage event needs its stage change in the same transaction'; END IF;
    RETURN NULL;
END;
$$;
CREATE TRIGGER ${e("TrRow")} BEFORE INSERT ON ${E} FOR EACH ROW EXECUTE FUNCTION ${e("FnGuard")}();
CREATE TRIGGER ${e("TrUpdate")} BEFORE UPDATE ON ${E} FOR EACH ROW EXECUTE FUNCTION ${e("FnRefuse")}();
CREATE TRIGGER ${e("TrDelete")} BEFORE DELETE ON ${E} FOR EACH ROW EXECUTE FUNCTION ${e("FnRefuse")}();
CREATE TRIGGER ${e("TrTruncate")} BEFORE TRUNCATE ON ${E} FOR EACH STATEMENT EXECUTE FUNCTION ${e("FnRefuse")}();
CREATE CONSTRAINT TRIGGER ${e("TrCommit")} AFTER INSERT ON ${E} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ${e("FnCommit")}();

-- Stage: INSERT is a Draft at revision 1 with the profile in force; UPDATE only together with the logged event of this transaction (written first), by exactly one revision, along the logged action; Id, Kind, Profile, PreparedBy and the
-- creation time never change; a stage in Applied, Accepted, Rejected or Cancelled never changes again; the cutover date and the timezone change only by Edit; the plan hash, the evidence digest and the approver are set only by Prepare and
-- Approve and cleared only by Withdraw. The actors are taken from the event (whatever the caller supplies is checked, not trusted).
CREATE FUNCTION ${s("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    inforce smallint;
    ev ${E}%ROWTYPE;
BEGIN
    SELECT x.${v("Profile")} INTO inforce FROM ${V} x ORDER BY x.${v("SeqNo")} DESC LIMIT 1;
    inforce := coalesce(inforce, 1);
    IF TG_OP = 'INSERT' THEN
        IF NEW.${s("Revision")} <> 1 OR NEW.${s("State")} <> 1 THEN RAISE EXCEPTION 'a migration stage starts as a draft at revision 1'; END IF;
        PERFORM pg_advisory_xact_lock(${LOCK});
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'profile_lock_needs_read_committed: the duty profile and the migration stage are changed under READ COMMITTED only (a snapshot taken before the wait for the lock would be stale)'; END IF;
        SELECT x.${v("Profile")} INTO inforce FROM ${V} x ORDER BY x.${v("SeqNo")} DESC LIMIT 1;
        inforce := coalesce(inforce, 1);
        IF NEW.${s("Profile")} <> inforce THEN RAISE EXCEPTION 'the stage profile is the duty profile in force of the company'; END IF;
        NEW.${s("CreatedAtUtc")} := now(); NEW.${s("UpdatedAtUtc")} := now();
        RETURN NEW;
    END IF;
    IF NEW.${s("Id")} <> OLD.${s("Id")} OR NEW.${s("Kind")} <> OLD.${s("Kind")} OR NEW.${s("Profile")} <> OLD.${s("Profile")} OR NEW.${s("PreparedBy")} <> OLD.${s("PreparedBy")} OR NEW.${s("CreatedAtUtc")} <> OLD.${s("CreatedAtUtc")} THEN
        RAISE EXCEPTION 'the identity, kind, profile and preparer of a migration stage never change'; END IF;
    IF OLD.${s("State")} >= 4 THEN RAISE EXCEPTION 'opening_data_immutable: a stage in this state never changes'; END IF;
    IF NEW.${s("Revision")} <> OLD.${s("Revision")} + 1 THEN RAISE EXCEPTION 'stale_revision: a stage change advances the revision by exactly one'; END IF;
    SELECT * INTO ev FROM ${E} x WHERE x.${e("StageId")} = NEW.${s("Id")} AND x.${e("Revision")} = NEW.${s("Revision")} AND x.${e("TxId")} = txid_current();
    IF NOT FOUND THEN RAISE EXCEPTION 'a stage change needs its logged event in the same transaction'; END IF;
    IF ev.${e("FromState")} <> OLD.${s("State")} OR ev.${e("ToState")} <> NEW.${s("State")} THEN RAISE EXCEPTION 'the logged event does not describe this stage change'; END IF;
    IF ev.${e("Action")} <> 7 AND (NEW.${s("CutoverDate")} <> OLD.${s("CutoverDate")} OR NEW.${s("TimezoneId")} <> OLD.${s("TimezoneId")}) THEN
        RAISE EXCEPTION 'the cutover date and timezone change only while editing a draft'; END IF;
    IF ev.${e("Action")} = 1 THEN
        IF NEW.${s("PlanHash")} IS DISTINCT FROM ev.${e("PlanHash")} OR NEW.${s("EvidenceDigest")} IS DISTINCT FROM ev.${e("EvidenceDigest")} OR NEW.${s("ApprovedBy")} IS NOT NULL THEN
            RAISE EXCEPTION 'prepare freezes the presented plan hash and evidence digest'; END IF;
    ELSIF ev.${e("Action")} = 2 THEN
        IF NEW.${s("ApprovedBy")} IS DISTINCT FROM ev.${e("Actor")} OR NEW.${s("PlanHash")} IS DISTINCT FROM OLD.${s("PlanHash")} OR NEW.${s("EvidenceDigest")} IS DISTINCT FROM OLD.${s("EvidenceDigest")} THEN
            RAISE EXCEPTION 'approve records the approver and changes neither the plan hash nor the evidence digest'; END IF;
    ELSIF ev.${e("Action")} = 8 THEN
        IF NEW.${s("PlanHash")} IS NOT NULL OR NEW.${s("EvidenceDigest")} IS NOT NULL OR NEW.${s("ApprovedBy")} IS NOT NULL THEN RAISE EXCEPTION 'withdraw clears the plan hash, the evidence digest and the approver'; END IF;
    ELSE
        IF NEW.${s("PlanHash")} IS DISTINCT FROM OLD.${s("PlanHash")} OR NEW.${s("EvidenceDigest")} IS DISTINCT FROM OLD.${s("EvidenceDigest")} OR NEW.${s("ApprovedBy")} IS DISTINCT FROM OLD.${s("ApprovedBy")} THEN
            RAISE EXCEPTION 'this change does not touch the plan hash, the evidence digest or the approver'; END IF;
    END IF;
    IF NEW.${s("AppliedBy")} IS DISTINCT FROM OLD.${s("AppliedBy")} OR NEW.${s("AcceptedBy")} IS DISTINCT FROM OLD.${s("AcceptedBy")} OR NEW.${s("ApplyEvidenceDigest")} IS DISTINCT FROM OLD.${s("ApplyEvidenceDigest")} THEN
        RAISE EXCEPTION 'applying a migration stage is not enabled'; END IF;
    NEW.${s("UpdatedAtUtc")} := now();
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${s("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'migration stages are never deleted (cancel instead)';
END;
$$;
CREATE TRIGGER ${s("TrRow")} BEFORE INSERT OR UPDATE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnGuard")}();
CREATE TRIGGER ${s("TrDelete")} BEFORE DELETE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnRefuse")}();
CREATE TRIGGER ${s("TrTruncate")} BEFORE TRUNCATE ON ${S} FOR EACH STATEMENT EXECUTE FUNCTION ${s("FnRefuse")}();
`,
});
