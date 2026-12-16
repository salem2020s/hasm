#!/usr/bin/env node
// Deterministic generator for the company migration "cheque forward fix B" (Phase 3.19; Q-CASH-005 re-presentation after return, Q-CASH-006 outgoing Returned and Stopped).
// Design: docs/strategy/mig/final/company-tail/cheque-b-design/DESIGN.md. Companion stub: ../0084-cheque-represent-outgoing-states.DRAFT-NOT-READY.md (old number 0084).
// STATUS (this comment is outside the SQL template): CANDIDATE INPUT, not authorized, not reviewed, never run against PostgreSQL. Number 0085 is PROVISIONAL (final number by merge order, docs/INTEGRATION-STATUS.md).
// To use it, copy it as tools/schema/company-0085-cheque-represent-outgoing-states.cjs (protected path, owner authorization required) and run: node tools/schema/company-0085-cheque-represent-outgoing-states.cjs --write | --check
// NOTE: like the 0044, 0045, 0049, 0066, 0067, 0069, 0071 and 0074 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise).
const { run } = require("./lib-b6-generator.cjs");
const S = "{{ChequeRepresentSetting}}", Y = "{{ChequeCycleTransition}}", M = "{{ChequeStopMark}}";
const s = (n) => `{{ChequeRepresentSetting.${n}}}`, y = (n) => `{{ChequeCycleTransition.${n}}}`, m = (n) => `{{ChequeStopMark.${n}}}`;
const C = (n) => `[[Cheque.${n}]]`, T = (n) => `[[ChequeTransition.${n}]]`, R = (n) => `[[ChequeRule.${n}]]`;
const CHEQUE = C("Table"), OLDLOG = T("Table"), RULE = R("FnCanTransition");
const txt = (c, max) => `char_length(btrim(${c})) BETWEEN 1 AND ${max} AND ${c} !~ '[[:cntrl:]]' AND ${c} = btrim(${c})`;
run({
  defaultNumber: "0085", slug: "cheque_represent_outgoing_states", csName: "ChequeRepresentOutgoing", mapName: "ChequeRepresentOutgoingMap", seed: "hasm.company.cheque-represent-outgoing.v1:",
  title: "cheque re-presentation and outgoing Returned/Stopped (Phase 3.19 forward fix B)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: cheque forward fix B (Phase 3.19; Q-CASH-005 re-presentation of a returned incoming cheque, Q-CASH-006 outgoing Returned and Stopped). Forward-only. THREE new tables, new guard functions and triggers, and the CREATE OR REPLACE of EXACTLY THREE
-- functions of company 0071 (the allowlist entries of MigrationSafety/ApprovedFunctionReplacements.cs, each bound to the checksum of this file): the rule function ${R("FnCanTransition")}, the cheque row guard ${C("FnGuard")} and the commit-time consistency function ${R("FnCheckConsistent")}.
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
CREATE OR REPLACE FUNCTION ${R("FnCanTransition")}(dir smallint, from_state smallint, to_state smallint) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE dir
        WHEN 1 THEN (from_state = 0 AND to_state IN (1, 5)) OR (from_state = 1 AND to_state IN (2, 3, 4)) OR (from_state = 2 AND to_state IN (3, 4)) OR (from_state = 4 AND to_state = 0)
        WHEN 2 THEN from_state = 0 AND to_state IN (3, 4, 5)
        ELSE false END
$$;

-- RE-PRESENTATION SETTING (versioned, append-only, contiguous from 1; the newest version is in force; no row means disabled).
CREATE TABLE ${S} (
    ${s("Version")} bigint NOT NULL,
    ${s("Enabled")} boolean NOT NULL,
    ${s("LegalValidationReference")} varchar(500) NULL,
    ${s("MaxRepresentCount")} smallint NULL,
    ${s("RecordedBy")} uuid NOT NULL,
    ${s("ApprovedBy")} uuid NULL,
    ${s("IdempotencyKey")} varchar(64) NOT NULL,
    ${s("PayloadHash")} char(64) NOT NULL,
    ${s("CreatedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${s("Pk")} PRIMARY KEY (${s("Version")}),
    CONSTRAINT ${s("CkValues")} CHECK (${s("Version")} >= 1 AND char_length(${s("IdempotencyKey")}) BETWEEN 8 AND 64 AND ${s("PayloadHash")} ~ '^[0-9a-f]{64}$'
        AND (${s("LegalValidationReference")} IS NULL OR (${txt(s("LegalValidationReference"), 500)}))
        AND (${s("MaxRepresentCount")} IS NULL OR ${s("MaxRepresentCount")} BETWEEN 1 AND 100)
        AND (NOT ${s("Enabled")} OR (${s("LegalValidationReference")} IS NOT NULL AND ${s("ApprovedBy")} IS NOT NULL AND ${s("ApprovedBy")} <> ${s("RecordedBy")} AND ${s("MaxRepresentCount")} IS NOT NULL))),
    CONSTRAINT ${s("CkActors")} CHECK (${s("RecordedBy")} <> '00000000-0000-0000-0000-000000000000'::uuid AND (${s("ApprovedBy")} IS NULL OR ${s("ApprovedBy")} <> '00000000-0000-0000-0000-000000000000'::uuid))
);
CREATE UNIQUE INDEX ${s("UqIdempotency")} ON ${S} (${s("RecordedBy")}, ${s("IdempotencyKey")});

CREATE FUNCTION ${s("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    last_version bigint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque re-presentation setting versions are append-only'; END IF;
    SELECT COALESCE(max(v.${s("Version")}), 0) INTO last_version FROM ${S} v;
    IF NEW.${s("Version")} <> last_version + 1 THEN RAISE EXCEPTION 'cheque re-presentation setting versions are contiguous'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER ${s("TrRow")} BEFORE INSERT OR UPDATE OR DELETE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnGuard")}();
CREATE TRIGGER ${s("TrTruncate")} BEFORE TRUNCATE ON ${S} FOR EACH STATEMENT EXECUTE FUNCTION ${s("FnGuard")}();
REVOKE ALL ON TABLE ${S} FROM PUBLIC;

-- CYCLE TRANSITION LOG (append-only): every transition of a cheque from its first re-presentation on (the row leaving Returned for Portfolio is the first). seq_no is the gapless per-cheque order; cycle_no is 1 plus the number of EARLIER re-presentations
-- (the row 4 to 0 of cycle k is the last row of cycle k); a state is left at most once per cycle. A re-presentation row needs a reason and records the setting version the guard relied on.
CREATE TABLE ${Y} (
    ${y("Id")} uuid NOT NULL,
    ${y("ChequeId")} uuid NOT NULL,
    ${y("SeqNo")} bigint NOT NULL,
    ${y("CycleNo")} smallint NOT NULL,
    ${y("FromState")} smallint NOT NULL,
    ${y("ToState")} smallint NOT NULL,
    ${y("IdempotencyKey")} varchar(64) NOT NULL,
    ${y("PayloadHash")} char(64) NOT NULL,
    ${y("ActorId")} uuid NOT NULL,
    ${y("OccurredAtUtc")} timestamptz NOT NULL,
    ${y("Reason")} varchar(500) NULL,
    ${y("SettingVersion")} bigint NULL,
    ${y("TxId")} bigint NOT NULL,
    CONSTRAINT ${y("Pk")} PRIMARY KEY (${y("Id")}),
    CONSTRAINT ${y("FkCheque")} FOREIGN KEY (${y("ChequeId")}) REFERENCES ${CHEQUE} (${C("Id")}),
    CONSTRAINT ${y("FkSetting")} FOREIGN KEY (${y("SettingVersion")}) REFERENCES ${S} (${s("Version")}),
    CONSTRAINT ${y("CkValues")} CHECK (${y("SeqNo")} >= 1 AND ${y("CycleNo")} BETWEEN 1 AND 101 AND ${y("FromState")} BETWEEN 0 AND 4 AND ${y("ToState")} BETWEEN 0 AND 5 AND ${y("FromState")} <> ${y("ToState")}
        AND ((${y("FromState")} = 4 AND ${y("ToState")} = 0) OR (${y("FromState")} BETWEEN 0 AND 2 AND ${y("ToState")} BETWEEN 1 AND 5))
        AND char_length(${y("IdempotencyKey")}) BETWEEN 8 AND 64 AND ${y("PayloadHash")} ~ '^[0-9a-f]{64}$'
        AND (${y("Reason")} IS NULL OR (${txt(y("Reason"), 500)}))
        AND ((${y("ToState")} = 0 AND ${y("Reason")} IS NOT NULL AND ${y("SettingVersion")} IS NOT NULL) OR (${y("ToState")} <> 0 AND ${y("SettingVersion")} IS NULL))),
    CONSTRAINT ${y("UqSeq")} UNIQUE (${y("ChequeId")}, ${y("SeqNo")}),
    CONSTRAINT ${y("UqCycleFrom")} UNIQUE (${y("ChequeId")}, ${y("CycleNo")}, ${y("FromState")}),
    CONSTRAINT ${y("UqIdempotency")} UNIQUE (${y("ChequeId")}, ${y("IdempotencyKey")})
);
CREATE INDEX ${y("IxCheque")} ON ${Y} (${y("ChequeId")});

CREATE FUNCTION ${y("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint; cur smallint; cnt bigint; reps bigint; ver bigint; en boolean; maxrep smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque cycle transition records are append-only'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cheque transitions are written at READ COMMITTED only'; END IF;
    SELECT c.${C("Direction")}, c.${C("State")} INTO dir, cur FROM ${CHEQUE} c WHERE c.${C("Id")} = NEW.${y("ChequeId")} FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the cheque does not exist'; END IF;
    IF cur <> NEW.${y("FromState")} THEN RAISE EXCEPTION 'the transition does not leave the current state of the cheque'; END IF;
    IF NOT ${RULE}(dir, NEW.${y("FromState")}, NEW.${y("ToState")}) THEN RAISE EXCEPTION 'illegal cheque state transition'; END IF;
    IF EXISTS (SELECT 1 FROM ${OLDLOG} o WHERE o.${T("ChequeId")} = NEW.${y("ChequeId")} AND o.${T("IdempotencyKey")} = NEW.${y("IdempotencyKey")}) THEN RAISE EXCEPTION 'the idempotency key was already used by a transition of this cheque in the original log'; END IF;
    SELECT count(*), count(*) FILTER (WHERE t.${y("ToState")} = 0) INTO cnt, reps FROM ${Y} t WHERE t.${y("ChequeId")} = NEW.${y("ChequeId")};
    IF NEW.${y("SeqNo")} <> cnt + 1 THEN RAISE EXCEPTION 'cheque cycle transition numbers are gapless'; END IF;
    IF NEW.${y("CycleNo")} <> reps + 1 THEN RAISE EXCEPTION 'the cycle number is one plus the number of earlier re-presentations'; END IF;
    IF NEW.${y("ToState")} = 0 THEN
        SELECT v.${s("Version")}, v.${s("Enabled")}, v.${s("MaxRepresentCount")} INTO ver, en, maxrep FROM ${S} v ORDER BY v.${s("Version")} DESC LIMIT 1;
        IF NOT FOUND OR NOT en THEN RAISE EXCEPTION 're-presentation of returned cheques is not enabled for this company'; END IF;
        IF maxrep IS NULL OR reps + 1 > maxrep THEN RAISE EXCEPTION 'the maximum number of re-presentations of a cheque is reached'; END IF;
        NEW.${y("SettingVersion")} := ver;
    ELSE
        IF reps = 0 THEN RAISE EXCEPTION 'a first-cycle transition is recorded in the original cheque transition log'; END IF;
    END IF;
    NEW.${y("TxId")} := txid_current();
    RETURN NEW;
END;
$$;
CREATE TRIGGER ${y("TrRow")} BEFORE INSERT OR UPDATE OR DELETE ON ${Y} FOR EACH ROW EXECUTE FUNCTION ${y("FnGuard")}();
CREATE TRIGGER ${y("TrTruncate")} BEFORE TRUNCATE ON ${Y} FOR EACH STATEMENT EXECUTE FUNCTION ${y("FnGuard")}();
REVOKE ALL ON TABLE ${Y} FROM PUBLIC;

-- ADDITIVE trigger on the 0071 log (no function of 0071 is replaced for this): after the first re-presentation the 0071 log takes no more rows for that cheque (its unique index would let some slip through; they would escape the cycle numbering), and an
-- OUTGOING Returned (0 to 4) needs a reason (the note). The cheque row is locked first, like every guard of the register.
CREATE FUNCTION ${y("FnOldLogFreeze")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint;
BEGIN
    SELECT c.${C("Direction")} INTO dir FROM ${CHEQUE} c WHERE c.${C("Id")} = NEW.${T("ChequeId")} FOR UPDATE;
    IF NOT FOUND THEN RETURN NEW; END IF;
    IF EXISTS (SELECT 1 FROM ${Y} t WHERE t.${y("ChequeId")} = NEW.${T("ChequeId")}) THEN RAISE EXCEPTION 'after a re-presentation every transition is recorded in the cheque cycle transition log'; END IF;
    IF dir = 2 AND NEW.${T("ToState")} = 4 AND NEW.${T("Note")} IS NULL THEN RAISE EXCEPTION 'an outgoing returned transition needs a reason'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER ${y("TrOldLogFreeze")} BEFORE INSERT ON ${OLDLOG} FOR EACH ROW EXECUTE FUNCTION ${y("FnOldLogFreeze")}();

-- CHEQUE row guard (replaces 0071, the same body word for word except the last check): a state change needs a transition record of THIS transaction in the 0071 log OR the NEWEST row of the cycle log (it must be the newest, review N-H1: in a transaction that spans several cycles any earlier row with the same
-- from and to would otherwise license a register change that has no row of its own; each transition is therefore the row first and the register change immediately after it).
CREATE OR REPLACE FUNCTION ${C("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${C("State")} <> 0 OR NEW.${C("Revision")} <> 1 THEN RAISE EXCEPTION 'a new cheque starts in the portfolio state at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'cheque register rows are never removed'; END IF;
    IF NEW.${C("Id")} IS DISTINCT FROM OLD.${C("Id")} OR NEW.${C("Direction")} IS DISTINCT FROM OLD.${C("Direction")} OR NEW.${C("BranchId")} IS DISTINCT FROM OLD.${C("BranchId")}
       OR NEW.${C("BankName")} IS DISTINCT FROM OLD.${C("BankName")} OR NEW.${C("ChequeNumber")} IS DISTINCT FROM OLD.${C("ChequeNumber")} OR NEW.${C("PartyId")} IS DISTINCT FROM OLD.${C("PartyId")}
       OR NEW.${C("CurrencyCode")} IS DISTINCT FROM OLD.${C("CurrencyCode")} OR NEW.${C("Amount")} IS DISTINCT FROM OLD.${C("Amount")} OR NEW.${C("IssueDate")} IS DISTINCT FROM OLD.${C("IssueDate")}
       OR NEW.${C("DueDate")} IS DISTINCT FROM OLD.${C("DueDate")} OR NEW.${C("IdempotencyKey")} IS DISTINCT FROM OLD.${C("IdempotencyKey")} OR NEW.${C("PayloadHash")} IS DISTINCT FROM OLD.${C("PayloadHash")}
       OR NEW.${C("CreatedBy")} IS DISTINCT FROM OLD.${C("CreatedBy")} OR NEW.${C("CreatedAtUtc")} IS DISTINCT FROM OLD.${C("CreatedAtUtc")} THEN
        RAISE EXCEPTION 'only the state of a registered cheque changes';
    END IF;
    IF NEW.${C("Revision")} <> OLD.${C("Revision")} + 1 THEN RAISE EXCEPTION 'a cheque state change advances the revision by exactly one'; END IF;
    IF NOT ${RULE}(OLD.${C("Direction")}, OLD.${C("State")}, NEW.${C("State")}) THEN RAISE EXCEPTION 'illegal cheque state transition'; END IF;
    IF NOT (EXISTS (SELECT 1 FROM ${OLDLOG} t WHERE t.${T("ChequeId")} = OLD.${C("Id")} AND t.${T("FromState")} = OLD.${C("State")} AND t.${T("ToState")} = NEW.${C("State")} AND t.${T("TxId")} = txid_current())
         OR EXISTS (SELECT 1 FROM ${Y} t WHERE t.${y("ChequeId")} = OLD.${C("Id")} AND t.${y("FromState")} = OLD.${C("State")} AND t.${y("ToState")} = NEW.${C("State")} AND t.${y("TxId")} = txid_current()
               AND t.${y("SeqNo")} = (SELECT max(u.${y("SeqNo")}) FROM ${Y} u WHERE u.${y("ChequeId")} = OLD.${C("Id")}))) THEN
        RAISE EXCEPTION 'a cheque state changes only together with its transition record';
    END IF;
    RETURN NEW;
END;
$$;

-- COMMIT-TIME CONSISTENCY (replaces 0071; the first-cycle branch is the old body unchanged): the revision equals the number of rows of BOTH logs plus one; without cycle rows the state is the target of the newest 0071 row (or Portfolio without any row);
-- with cycle rows the first cycle ended in Returned, the cycle sequence has no gap, it is a CONTINUOUS CHAIN (the first row leaves Returned, every row leaves the state the previous row entered; review N-H1) and the state is the target of the newest cycle row.
CREATE OR REPLACE FUNCTION ${R("FnCheckConsistent")}(cid uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    cur smallint; rev bigint; n bigint; k bigint; newest smallint; lastold smallint; maxseq bigint;
BEGIN
    SELECT c.${C("State")}, c.${C("Revision")} INTO cur, rev FROM ${CHEQUE} c WHERE c.${C("Id")} = cid;
    IF NOT FOUND THEN RAISE EXCEPTION 'a cheque transition names no cheque'; END IF;
    SELECT count(*) INTO n FROM ${OLDLOG} t WHERE t.${T("ChequeId")} = cid;
    SELECT count(*), COALESCE(max(t.${y("SeqNo")}), 0) INTO k, maxseq FROM ${Y} t WHERE t.${y("ChequeId")} = cid;
    IF rev <> n + k + 1 THEN RAISE EXCEPTION 'the cheque revision does not match its transition log'; END IF;
    IF k = 0 THEN
        IF n = 0 THEN
            IF cur <> 0 THEN RAISE EXCEPTION 'a cheque without a transition record is in the portfolio state'; END IF;
        ELSE
            SELECT t.${T("ToState")} INTO newest FROM ${OLDLOG} t WHERE t.${T("ChequeId")} = cid ORDER BY t.${T("FromState")} DESC LIMIT 1;
            IF cur <> newest THEN RAISE EXCEPTION 'the cheque state does not match its newest transition record'; END IF;
        END IF;
    ELSE
        SELECT t.${T("ToState")} INTO lastold FROM ${OLDLOG} t WHERE t.${T("ChequeId")} = cid ORDER BY t.${T("FromState")} DESC LIMIT 1;
        IF lastold IS DISTINCT FROM 4 THEN RAISE EXCEPTION 'a re-presented cheque did not leave its first cycle in the returned state'; END IF;
        IF maxseq <> k THEN RAISE EXCEPTION 'the cheque cycle transition log has a gap'; END IF;
        IF NOT EXISTS (SELECT 1 FROM ${Y} t WHERE t.${y("ChequeId")} = cid AND t.${y("SeqNo")} = 1 AND t.${y("FromState")} = 4) THEN RAISE EXCEPTION 'the cheque cycle transition log does not start at the returned state'; END IF;
        IF EXISTS (SELECT 1 FROM ${Y} t JOIN ${Y} p ON p.${y("ChequeId")} = t.${y("ChequeId")} AND p.${y("SeqNo")} = t.${y("SeqNo")} - 1 WHERE t.${y("ChequeId")} = cid AND t.${y("FromState")} <> p.${y("ToState")}) THEN RAISE EXCEPTION 'the cheque cycle transition log is not a continuous chain'; END IF;
        SELECT t.${y("ToState")} INTO newest FROM ${Y} t WHERE t.${y("ChequeId")} = cid ORDER BY t.${y("SeqNo")} DESC LIMIT 1;
        IF cur <> newest THEN RAISE EXCEPTION 'the cheque state does not match its newest transition record'; END IF;
    END IF;
END;
$$;
CREATE FUNCTION ${y("FnCommit")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM ${R("FnCheckConsistent")}(NEW.${y("ChequeId")});
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER ${y("TrCommit")} AFTER INSERT ON ${Y} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ${y("FnCommit")}();

-- STOP MARK (append-only, one per cheque): the annotation that makes an OUTGOING cancellation a Stopped one (reversal before presentation). The state stays 5; the mark needs a reason and the cancellation (0 to 5) in the SAME transaction.
-- No legal condition of a stop payment is encoded (owner question U5).
CREATE TABLE ${M} (
    ${m("ChequeId")} uuid NOT NULL,
    ${m("Reason")} varchar(500) NOT NULL,
    ${m("ActorId")} uuid NOT NULL,
    ${m("OccurredAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${m("Pk")} PRIMARY KEY (${m("ChequeId")}),
    CONSTRAINT ${m("FkCheque")} FOREIGN KEY (${m("ChequeId")}) REFERENCES ${CHEQUE} (${C("Id")}),
    CONSTRAINT ${m("CkValues")} CHECK (${txt(m("Reason"), 500)})
);
CREATE FUNCTION ${m("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dir smallint; cur smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cheque stop marks are append-only'; END IF;
    SELECT c.${C("Direction")}, c.${C("State")} INTO dir, cur FROM ${CHEQUE} c WHERE c.${C("Id")} = NEW.${m("ChequeId")} FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'the cheque does not exist'; END IF;
    IF dir <> 2 OR cur <> 5 THEN RAISE EXCEPTION 'a stop mark belongs to a cancelled outgoing cheque'; END IF;
    IF NOT EXISTS (SELECT 1 FROM ${OLDLOG} t WHERE t.${T("ChequeId")} = NEW.${m("ChequeId")} AND t.${T("FromState")} = 0 AND t.${T("ToState")} = 5 AND t.${T("TxId")} = txid_current()) THEN
        RAISE EXCEPTION 'a stop mark is written in the transaction of the cancellation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER ${m("TrRow")} BEFORE INSERT OR UPDATE OR DELETE ON ${M} FOR EACH ROW EXECUTE FUNCTION ${m("FnGuard")}();
CREATE TRIGGER ${m("TrTruncate")} BEFORE TRUNCATE ON ${M} FOR EACH STATEMENT EXECUTE FUNCTION ${m("FnGuard")}();
-- a stop mark kept after a rollback to a savepoint of the cancellation would leave a mark on a cheque that is not cancelled: checked at COMMIT
CREATE FUNCTION ${m("FnCommit")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM ${CHEQUE} c WHERE c.${C("Id")} = NEW.${m("ChequeId")} AND c.${C("State")} = 5 AND c.${C("Direction")} = 2) THEN RAISE EXCEPTION 'a stop mark belongs to a cancelled outgoing cheque'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER ${m("TrCommit")} AFTER INSERT ON ${M} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ${m("FnCommit")}();
REVOKE ALL ON TABLE ${M} FROM PUBLIC;
`
});
