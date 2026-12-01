#!/usr/bin/env node
// Deterministic generator for the company migration of "company mode policy per business flow" (G7, design docs/PHASE-3.13-G7-DESIGN.md, D-314/D-317; number 0048, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CompanyFlowAnchor.Flow}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.flow-mode.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0012 and 0005) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0048-flow-mode.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0048";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_flow_mode.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.FlowMode.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.cs"), ...parseDictionary("CompanySchema.Inventory.cs"), ...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.CommercialApproval.cs"), ...parseDictionary("CompanySchema.ExecutionIntegrity.cs"), ...parseDictionary("CompanySchema.DocumentLink.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 and 0045 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: company mode policy per business flow (Phase 3.13 G7, design docs/PHASE-3.13-G7-DESIGN.md, decisions D-273, D-313, D-314, D-317). Forward-only and ADDITIVE: FOUR new tables, new guard functions and ONE new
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

CREATE TABLE {{CompanyFlowAnchor}} (
    {{CompanyFlowAnchor.Flow}} varchar(40) NOT NULL,
    {{CompanyFlowAnchor.CreatedAtUtc}} timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT {{CompanyFlowAnchor.Pk}} PRIMARY KEY ({{CompanyFlowAnchor.Flow}}),
    CONSTRAINT {{CompanyFlowAnchor.CkFlow}} CHECK ({{CompanyFlowAnchor.Flow}} IN ('sales_outbound', 'purchase_inbound'))
);
INSERT INTO {{CompanyFlowAnchor}} ({{CompanyFlowAnchor.Flow}}) VALUES ('sales_outbound'), ('purchase_inbound');

CREATE FUNCTION {{CompanyFlowAnchor.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'flow anchors are immutable: one row per flow, no change, removal, emptying or later insert';
END;
$$;
CREATE TRIGGER {{CompanyFlowAnchor.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CompanyFlowAnchor}} FOR EACH ROW EXECUTE FUNCTION {{CompanyFlowAnchor.FnGuard}}();
CREATE TRIGGER {{CompanyFlowAnchor.TrTruncate}} BEFORE TRUNCATE ON {{CompanyFlowAnchor}} FOR EACH STATEMENT EXECUTE FUNCTION {{CompanyFlowAnchor.FnGuard}}();
REVOKE ALL ON TABLE {{CompanyFlowAnchor}} FROM PUBLIC;

-- the flow of a document type: written only when a type is activated (a later, reviewed slice); until a row exists for a type, G7 does not judge its documents
CREATE TABLE {{CommercialTypeFlow}} (
    {{CommercialTypeFlow.DocType}} varchar(40) NOT NULL,
    {{CommercialTypeFlow.Flow}} varchar(40) NOT NULL,
    {{CommercialTypeFlow.CreatedAtUtc}} timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT {{CommercialTypeFlow.Pk}} PRIMARY KEY ({{CommercialTypeFlow.DocType}}),
    CONSTRAINT {{CommercialTypeFlow.FkFlow}} FOREIGN KEY ({{CommercialTypeFlow.Flow}}) REFERENCES {{CompanyFlowAnchor}} ({{CompanyFlowAnchor.Flow}})
);
CREATE FUNCTION {{CommercialTypeFlow.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'type flows are append-only'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialTypeFlow.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CommercialTypeFlow}} FOR EACH ROW EXECUTE FUNCTION {{CommercialTypeFlow.FnGuard}}();
CREATE TRIGGER {{CommercialTypeFlow.TrTruncate}} BEFORE TRUNCATE ON {{CommercialTypeFlow}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialTypeFlow.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialTypeFlow}} FROM PUBLIC;

-- the DRAFT of a policy version (mutable only while a draft); Status 1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled
CREATE TABLE {{CompanyFlowModePolicyDraft}} (
    {{CompanyFlowModePolicyDraft.Id}} uuid NOT NULL,
    {{CompanyFlowModePolicyDraft.Flow}} varchar(40) NOT NULL,
    {{CompanyFlowModePolicyDraft.AllowDirect}} boolean NOT NULL,
    {{CompanyFlowModePolicyDraft.AllowSeparate}} boolean NOT NULL,
    {{CompanyFlowModePolicyDraft.Reason}} text NOT NULL,
    {{CompanyFlowModePolicyDraft.AcknowledgementText}} text NULL,
    {{CompanyFlowModePolicyDraft.Status}} smallint NOT NULL,
    {{CompanyFlowModePolicyDraft.Revision}} bigint NOT NULL,
    {{CompanyFlowModePolicyDraft.CreatedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicyDraft.CreatedAtUtc}} timestamptz NOT NULL,
    {{CompanyFlowModePolicyDraft.LastEditedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicyDraft.UpdatedAtUtc}} timestamptz NOT NULL,
    {{CompanyFlowModePolicyDraft.SubmittedBy}} uuid NULL,
    {{CompanyFlowModePolicyDraft.SubmittedAtUtc}} timestamptz NULL,
    {{CompanyFlowModePolicyDraft.DecidedBy}} uuid NULL,
    {{CompanyFlowModePolicyDraft.DecidedAtUtc}} timestamptz NULL,
    {{CompanyFlowModePolicyDraft.DecisionReason}} text NULL,
    CONSTRAINT {{CompanyFlowModePolicyDraft.Pk}} PRIMARY KEY ({{CompanyFlowModePolicyDraft.Id}}),
    CONSTRAINT {{CompanyFlowModePolicyDraft.FkFlow}} FOREIGN KEY ({{CompanyFlowModePolicyDraft.Flow}}) REFERENCES {{CompanyFlowAnchor}} ({{CompanyFlowAnchor.Flow}}),
    CONSTRAINT {{CompanyFlowModePolicyDraft.CkValues}} CHECK (
        {{CompanyFlowModePolicyDraft.Status}} IN (1, 2, 3, 4, 5) AND {{CompanyFlowModePolicyDraft.Revision}} >= 1
        AND ({{CompanyFlowModePolicyDraft.AllowDirect}} OR {{CompanyFlowModePolicyDraft.AllowSeparate}})
        AND char_length(btrim({{CompanyFlowModePolicyDraft.Reason}})) BETWEEN 1 AND 500
        AND ({{CompanyFlowModePolicyDraft.AcknowledgementText}} IS NULL OR ({{CompanyFlowModePolicyDraft.AllowDirect}} AND {{CompanyFlowModePolicyDraft.AllowSeparate}}
             AND char_length(btrim({{CompanyFlowModePolicyDraft.AcknowledgementText}})) BETWEEN 1 AND 1000))
        AND ({{CompanyFlowModePolicyDraft.Status}} IN (1, 5) OR NOT ({{CompanyFlowModePolicyDraft.AllowDirect}} AND {{CompanyFlowModePolicyDraft.AllowSeparate}}) OR {{CompanyFlowModePolicyDraft.AcknowledgementText}} IS NOT NULL)
        AND ({{CompanyFlowModePolicyDraft.Status}} NOT IN (2, 3, 4) OR ({{CompanyFlowModePolicyDraft.SubmittedBy}} IS NOT NULL AND {{CompanyFlowModePolicyDraft.SubmittedAtUtc}} IS NOT NULL))
        AND ({{CompanyFlowModePolicyDraft.Status}} NOT IN (3, 4) OR ({{CompanyFlowModePolicyDraft.DecidedBy}} IS NOT NULL AND {{CompanyFlowModePolicyDraft.DecidedAtUtc}} IS NOT NULL))
        AND ({{CompanyFlowModePolicyDraft.Status}} <> 4 OR ({{CompanyFlowModePolicyDraft.DecisionReason}} IS NOT NULL AND char_length(btrim({{CompanyFlowModePolicyDraft.DecisionReason}})) BETWEEN 1 AND 500))
    )
);
CREATE INDEX {{CompanyFlowModePolicyDraft.IxFlow}} ON {{CompanyFlowModePolicyDraft}} ({{CompanyFlowModePolicyDraft.Flow}}, {{CompanyFlowModePolicyDraft.Status}});

CREATE FUNCTION {{CompanyFlowModePolicyDraft.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'policy drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a policy draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.{{CompanyFlowModePolicyDraft.Status}} <> 1 OR NEW.{{CompanyFlowModePolicyDraft.Revision}} <> 1 THEN RAISE EXCEPTION 'a new policy draft is a draft at revision 1'; END IF;
        IF NEW.{{CompanyFlowModePolicyDraft.LastEditedBy}} <> NEW.{{CompanyFlowModePolicyDraft.CreatedBy}} THEN RAISE EXCEPTION 'a new policy draft is last edited by its creator'; END IF;
        IF NEW.{{CompanyFlowModePolicyDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.DecidedBy}} IS NOT NULL
           OR NEW.{{CompanyFlowModePolicyDraft.DecidedAtUtc}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.DecisionReason}} IS NOT NULL THEN
            RAISE EXCEPTION 'a new policy draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Id}} <> OLD.{{CompanyFlowModePolicyDraft.Id}} OR NEW.{{CompanyFlowModePolicyDraft.Flow}} <> OLD.{{CompanyFlowModePolicyDraft.Flow}}
       OR NEW.{{CompanyFlowModePolicyDraft.CreatedBy}} <> OLD.{{CompanyFlowModePolicyDraft.CreatedBy}} OR NEW.{{CompanyFlowModePolicyDraft.CreatedAtUtc}} <> OLD.{{CompanyFlowModePolicyDraft.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'the flow and the creation stamp of a policy draft never change';
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Revision}} <> OLD.{{CompanyFlowModePolicyDraft.Revision}} + 1 THEN RAISE EXCEPTION 'the revision of a policy draft rises by exactly one'; END IF;
    IF NOT (OLD.{{CompanyFlowModePolicyDraft.Status}} = 1 AND NEW.{{CompanyFlowModePolicyDraft.Status}} IN (1, 2, 5)
         OR OLD.{{CompanyFlowModePolicyDraft.Status}} = 2 AND NEW.{{CompanyFlowModePolicyDraft.Status}} IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a policy draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.{{CompanyFlowModePolicyDraft.Status}} <> 1 AND (NEW.{{CompanyFlowModePolicyDraft.SubmittedBy}} IS DISTINCT FROM OLD.{{CompanyFlowModePolicyDraft.SubmittedBy}}
       OR NEW.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}} IS DISTINCT FROM OLD.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}}) THEN
        RAISE EXCEPTION 'the submitter of a policy draft never changes after the submit';
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Status}} IN (1, 2) AND (NEW.{{CompanyFlowModePolicyDraft.DecidedBy}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.DecidedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a policy draft that is not decided has no decision';
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Status}} = 5 AND (NEW.{{CompanyFlowModePolicyDraft.DecidedBy}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.DecidedAtUtc}} IS NOT NULL
       OR NEW.{{CompanyFlowModePolicyDraft.DecisionReason}} IS NOT NULL OR (OLD.{{CompanyFlowModePolicyDraft.Status}} = 1 AND (NEW.{{CompanyFlowModePolicyDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}} IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled policy draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Status}} = 1 AND (NEW.{{CompanyFlowModePolicyDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a policy draft that was never submitted has no submitter';
    END IF;
    IF OLD.{{CompanyFlowModePolicyDraft.Status}} <> 1 AND (NEW.{{CompanyFlowModePolicyDraft.AllowDirect}} <> OLD.{{CompanyFlowModePolicyDraft.AllowDirect}}
       OR NEW.{{CompanyFlowModePolicyDraft.AllowSeparate}} <> OLD.{{CompanyFlowModePolicyDraft.AllowSeparate}} OR NEW.{{CompanyFlowModePolicyDraft.Reason}} <> OLD.{{CompanyFlowModePolicyDraft.Reason}}
       OR NEW.{{CompanyFlowModePolicyDraft.AcknowledgementText}} IS DISTINCT FROM OLD.{{CompanyFlowModePolicyDraft.AcknowledgementText}} OR NEW.{{CompanyFlowModePolicyDraft.LastEditedBy}} <> OLD.{{CompanyFlowModePolicyDraft.LastEditedBy}}) THEN
        RAISE EXCEPTION 'only a draft policy is edited';
    END IF;
    IF NEW.{{CompanyFlowModePolicyDraft.Status}} = 3 AND NEW.{{CompanyFlowModePolicyDraft.DecidedBy}} IN (NEW.{{CompanyFlowModePolicyDraft.CreatedBy}}, NEW.{{CompanyFlowModePolicyDraft.LastEditedBy}}, NEW.{{CompanyFlowModePolicyDraft.SubmittedBy}}) THEN
        RAISE EXCEPTION 'the approver of a policy differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CompanyFlowModePolicyDraft.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CompanyFlowModePolicyDraft}} FOR EACH ROW EXECUTE FUNCTION {{CompanyFlowModePolicyDraft.FnGuard}}();
CREATE TRIGGER {{CompanyFlowModePolicyDraft.TrTruncate}} BEFORE TRUNCATE ON {{CompanyFlowModePolicyDraft}} FOR EACH STATEMENT EXECUTE FUNCTION {{CompanyFlowModePolicyDraft.FnGuard}}();
REVOKE ALL ON TABLE {{CompanyFlowModePolicyDraft}} FROM PUBLIC;

-- the APPROVED policy versions: append-only; the effective version of a flow is its highest version
CREATE TABLE {{CompanyFlowModePolicy}} (
    {{CompanyFlowModePolicy.Id}} uuid NOT NULL,
    {{CompanyFlowModePolicy.Flow}} varchar(40) NOT NULL,
    {{CompanyFlowModePolicy.Version}} integer NOT NULL,
    {{CompanyFlowModePolicy.AllowDirect}} boolean NOT NULL,
    {{CompanyFlowModePolicy.AllowSeparate}} boolean NOT NULL,
    {{CompanyFlowModePolicy.Reason}} text NOT NULL,
    {{CompanyFlowModePolicy.AcknowledgementText}} text NULL,
    {{CompanyFlowModePolicy.CreatedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicy.LastEditedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicy.SubmittedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicy.SubmittedAtUtc}} timestamptz NOT NULL,
    {{CompanyFlowModePolicy.ApprovedBy}} uuid NOT NULL,
    {{CompanyFlowModePolicy.ApprovedAtUtc}} timestamptz NOT NULL,
    {{CompanyFlowModePolicy.DraftId}} uuid NOT NULL,
    {{CompanyFlowModePolicy.ContentHash}} char(64) NOT NULL,
    {{CompanyFlowModePolicy.AuditEventId}} uuid NOT NULL,
    CONSTRAINT {{CompanyFlowModePolicy.Pk}} PRIMARY KEY ({{CompanyFlowModePolicy.Id}}),
    CONSTRAINT {{CompanyFlowModePolicy.FkFlow}} FOREIGN KEY ({{CompanyFlowModePolicy.Flow}}) REFERENCES {{CompanyFlowAnchor}} ({{CompanyFlowAnchor.Flow}}),
    CONSTRAINT {{CompanyFlowModePolicy.FkDraft}} FOREIGN KEY ({{CompanyFlowModePolicy.DraftId}}) REFERENCES {{CompanyFlowModePolicyDraft}} ({{CompanyFlowModePolicyDraft.Id}}),
    CONSTRAINT {{CompanyFlowModePolicy.UqVersion}} UNIQUE ({{CompanyFlowModePolicy.Flow}}, {{CompanyFlowModePolicy.Version}}),
    CONSTRAINT {{CompanyFlowModePolicy.UqDraft}} UNIQUE ({{CompanyFlowModePolicy.DraftId}}),
    CONSTRAINT {{CompanyFlowModePolicy.CkValues}} CHECK (
        {{CompanyFlowModePolicy.Version}} >= 1 AND ({{CompanyFlowModePolicy.AllowDirect}} OR {{CompanyFlowModePolicy.AllowSeparate}})
        AND char_length(btrim({{CompanyFlowModePolicy.Reason}})) BETWEEN 1 AND 500
        AND ((({{CompanyFlowModePolicy.AllowDirect}} AND {{CompanyFlowModePolicy.AllowSeparate}}) AND {{CompanyFlowModePolicy.AcknowledgementText}} IS NOT NULL
              AND char_length(btrim({{CompanyFlowModePolicy.AcknowledgementText}})) BETWEEN 1 AND 1000)
             OR (NOT ({{CompanyFlowModePolicy.AllowDirect}} AND {{CompanyFlowModePolicy.AllowSeparate}}) AND {{CompanyFlowModePolicy.AcknowledgementText}} IS NULL))
        AND {{CompanyFlowModePolicy.ApprovedBy}} NOT IN ({{CompanyFlowModePolicy.CreatedBy}}, {{CompanyFlowModePolicy.LastEditedBy}}, {{CompanyFlowModePolicy.SubmittedBy}})
        AND {{CompanyFlowModePolicy.ContentHash}} ~ '^[0-9a-f]{64}$'
    )
);

-- append-only
CREATE FUNCTION {{CompanyFlowModePolicy.FnAppendOnly}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved flow mode policies are append-only';
END;
$$;
CREATE TRIGGER {{CompanyFlowModePolicy.TrAppendOnly}} BEFORE UPDATE OR DELETE ON {{CompanyFlowModePolicy}} FOR EACH ROW EXECUTE FUNCTION {{CompanyFlowModePolicy.FnAppendOnly}}();
CREATE TRIGGER {{CompanyFlowModePolicy.TrTruncate}} BEFORE TRUNCATE ON {{CompanyFlowModePolicy}} FOR EACH STATEMENT EXECUTE FUNCTION {{CompanyFlowModePolicy.FnAppendOnly}}();

-- G7a: the marker, contiguity, content hash, the approved draft, the audit event and the change rule. It requests NO lock: the marker proves that the application took the anchor FOR UPDATE first.
CREATE FUNCTION {{CompanyFlowModePolicy.FnG7a}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
    prev_direct boolean;
    prev_separate boolean;
    removed_direct boolean := false;
    removed_separate boolean := false;
BEGIN
    IF COALESCE(current_setting('hasm.g7_anchor_locked.' || NEW.{{CompanyFlowModePolicy.Flow}}, true) = 'update', false) IS NOT TRUE THEN
        RAISE EXCEPTION 'flow_anchor_not_locked';
    END IF;
    SELECT p.{{CompanyFlowModePolicy.Version}}, p.{{CompanyFlowModePolicy.AllowDirect}}, p.{{CompanyFlowModePolicy.AllowSeparate}} INTO prev_version, prev_direct, prev_separate
      FROM {{CompanyFlowModePolicy}} p WHERE p.{{CompanyFlowModePolicy.Flow}} = NEW.{{CompanyFlowModePolicy.Flow}} ORDER BY p.{{CompanyFlowModePolicy.Version}} DESC LIMIT 1;
    IF NEW.{{CompanyFlowModePolicy.Version}} <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'policy versions of a flow are contiguous'; END IF;
    IF NEW.{{CompanyFlowModePolicy.ContentHash}} <> encode(sha256(convert_to(
         NEW.{{CompanyFlowModePolicy.Flow}} || '|' || NEW.{{CompanyFlowModePolicy.Version}}::text || '|' || NEW.{{CompanyFlowModePolicy.AllowDirect}}::int::text || '|' || NEW.{{CompanyFlowModePolicy.AllowSeparate}}::int::text
         || '|' || octet_length(convert_to(NEW.{{CompanyFlowModePolicy.Reason}}, 'UTF8'))::text || ':' || NEW.{{CompanyFlowModePolicy.Reason}}
         || '|' || COALESCE(octet_length(convert_to(NEW.{{CompanyFlowModePolicy.AcknowledgementText}}, 'UTF8'))::text || ':' || NEW.{{CompanyFlowModePolicy.AcknowledgementText}}, '-'), 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a policy is the hash of its content';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM {{CompanyFlowModePolicyDraft}} d WHERE d.{{CompanyFlowModePolicyDraft.Id}} = NEW.{{CompanyFlowModePolicy.DraftId}} AND d.{{CompanyFlowModePolicyDraft.Status}} = 3
                   AND d.{{CompanyFlowModePolicyDraft.Flow}} = NEW.{{CompanyFlowModePolicy.Flow}} AND d.{{CompanyFlowModePolicyDraft.AllowDirect}} = NEW.{{CompanyFlowModePolicy.AllowDirect}}
                   AND d.{{CompanyFlowModePolicyDraft.AllowSeparate}} = NEW.{{CompanyFlowModePolicy.AllowSeparate}} AND d.{{CompanyFlowModePolicyDraft.Reason}} = NEW.{{CompanyFlowModePolicy.Reason}}
                   AND d.{{CompanyFlowModePolicyDraft.AcknowledgementText}} IS NOT DISTINCT FROM NEW.{{CompanyFlowModePolicy.AcknowledgementText}}
                   AND d.{{CompanyFlowModePolicyDraft.CreatedBy}} = NEW.{{CompanyFlowModePolicy.CreatedBy}} AND d.{{CompanyFlowModePolicyDraft.LastEditedBy}} = NEW.{{CompanyFlowModePolicy.LastEditedBy}}
                   AND d.{{CompanyFlowModePolicyDraft.SubmittedBy}} = NEW.{{CompanyFlowModePolicy.SubmittedBy}} AND d.{{CompanyFlowModePolicyDraft.SubmittedAtUtc}} = NEW.{{CompanyFlowModePolicy.SubmittedAtUtc}}
                   AND d.{{CompanyFlowModePolicyDraft.DecidedBy}} = NEW.{{CompanyFlowModePolicy.ApprovedBy}} AND d.{{CompanyFlowModePolicyDraft.DecidedAtUtc}} = NEW.{{CompanyFlowModePolicy.ApprovedAtUtc}}) THEN
        RAISE EXCEPTION 'a policy is the content of its approved draft';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM [[BusinessAudit.Table]] a WHERE a.[[BusinessAudit.EventId]] = NEW.{{CompanyFlowModePolicy.AuditEventId}} AND a.[[BusinessAudit.EventType]] = 2303
                   AND a.[[BusinessAudit.SubjectId]] = NEW.{{CompanyFlowModePolicy.Id}}) THEN
        RAISE EXCEPTION 'a policy names its approval audit event';
    END IF;
    IF prev_version IS NOT NULL THEN
        removed_direct := prev_direct AND NOT NEW.{{CompanyFlowModePolicy.AllowDirect}};
        removed_separate := prev_separate AND NOT NEW.{{CompanyFlowModePolicy.AllowSeparate}};
    END IF;
    IF removed_direct OR removed_separate THEN
        IF EXISTS (SELECT 1 FROM [[CommercialDocument.Table]] d JOIN {{CommercialTypeFlow}} f ON f.{{CommercialTypeFlow.DocType}} = d.[[CommercialDocument.DocType]]
                   WHERE f.{{CommercialTypeFlow.Flow}} = NEW.{{CompanyFlowModePolicy.Flow}} AND d.[[CommercialDocumentRole.PhysicalRole]] IN (1, 2, 3) AND d.[[CommercialDocument.Status]] IN (1, 2, 4)
                     AND (d.[[CommercialDocumentRole.PhysicalRole]] = 3 OR (removed_direct AND d.[[CommercialDocument.Mode]] = 1) OR (removed_separate AND d.[[CommercialDocument.Mode]] = 2)))
           OR (removed_separate AND EXISTS (SELECT 1 FROM [[CommercialDocument.Table]] d JOIN {{CommercialTypeFlow}} f ON f.{{CommercialTypeFlow.DocType}} = d.[[CommercialDocument.DocType]]
                   JOIN [[CommercialDocumentLine.Table]] l ON l.[[CommercialDocumentLine.DocumentId]] = d.[[CommercialDocument.Id]]
                   JOIN [[Item.Table]] i ON i.[[Item.Id]] = l.[[CommercialDocumentLine.ItemId]] AND i.[[Item.ItemType]] = 1
                   WHERE f.{{CommercialTypeFlow.Flow}} = NEW.{{CompanyFlowModePolicy.Flow}} AND d.[[CommercialDocumentRole.PhysicalRole]] = 2 AND d.[[CommercialDocument.Status]] = 3
                     AND l.[[CommercialDocumentLine.Quantity]] - COALESCE((SELECT sum(k.[[DocumentLink.Quantity]]) FROM [[DocumentLink.Table]] k WHERE k.[[DocumentLink.FromLineId]] = l.[[CommercialDocumentLine.Id]]
                                                                           AND k.[[DocumentLink.Kind]] IN (2, 3)), 0) > 0)) THEN
            RAISE EXCEPTION 'a mode is removed only when no open document of the flow needs it';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CompanyFlowModePolicy.TrG7a}} BEFORE INSERT ON {{CompanyFlowModePolicy}} FOR EACH ROW EXECUTE FUNCTION {{CompanyFlowModePolicy.FnG7a}}();
REVOKE ALL ON TABLE {{CompanyFlowModePolicy}} FROM PUBLIC;

-- G7b: at COMMIT of the transition of a commercial document to approved (DEFERRED, like G5). Dormant for every document whose type has no flow row. It reads the marker FIRST and the policy only afterwards.
CREATE FUNCTION {{CompanyFlowModePolicy.FnG7b}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    type_flow varchar(40);
    allow_direct boolean;
    allow_separate boolean;
BEGIN
    IF NEW.[[CommercialDocumentRole.PhysicalRole]] NOT IN (1, 2) THEN RETURN NULL; END IF;
    SELECT t.{{CommercialTypeFlow.Flow}} INTO type_flow FROM {{CommercialTypeFlow}} t WHERE t.{{CommercialTypeFlow.DocType}} = NEW.[[CommercialDocument.DocType]];
    IF type_flow IS NULL THEN RETURN NULL; END IF;
    IF COALESCE(current_setting('hasm.g7_anchor_locked.' || type_flow, true) IN ('share', 'update'), false) IS NOT TRUE THEN
        RAISE EXCEPTION 'flow_anchor_not_locked';
    END IF;
    SELECT p.{{CompanyFlowModePolicy.AllowDirect}}, p.{{CompanyFlowModePolicy.AllowSeparate}} INTO allow_direct, allow_separate
      FROM {{CompanyFlowModePolicy}} p WHERE p.{{CompanyFlowModePolicy.Flow}} = type_flow ORDER BY p.{{CompanyFlowModePolicy.Version}} DESC LIMIT 1;
    IF NOT FOUND THEN RAISE EXCEPTION 'flow_mode_policy_missing'; END IF;
    IF (NEW.[[CommercialDocument.Mode]] = 1 AND NOT allow_direct) OR (NEW.[[CommercialDocument.Mode]] = 2 AND NOT allow_separate) THEN
        RAISE EXCEPTION 'mode_not_allowed_by_company_policy';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CompanyFlowModePolicy.TrG7b}} AFTER UPDATE ON [[CommercialDocument.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.[[CommercialDocument.Status]] IS DISTINCT FROM 3 AND NEW.[[CommercialDocument.Status]] = 3) EXECUTE FUNCTION {{CompanyFlowModePolicy.FnG7b}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.flow-mode.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (!/\.(sql|cs)$/.test(e.name)) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase")); scan(path.join(infra, "SystemDatabase"));
  return names;
}

function generate() {
  const body = TEMPLATE.replace(/\[\[([A-Za-z0-9.]+)\]\]/g, (_, k) => ext(k));
  const tokens = [...new Set([...body.matchAll(/\{\{([A-Za-z0-9.]+)\}\}/g)].map((m) => m[1]))];
  const taken = existingNames();
  const byToken = new Map(), seen = new Map();
  for (const t of tokens) {
    const name = physical(t);
    if (taken.has(name)) throw new Error(`collision with an existing name: ${t} -> ${name}`);
    if (seen.has(name)) throw new Error(`collision inside the migration: ${t} and ${seen.get(name)} -> ${name}`);
    seen.set(name, t); byToken.set(t, name);
  }
  const sql = body.replace(/\{\{([A-Za-z0-9.]+)\}\}/g, (_, t) => byToken.get(t));
  const entities = [...new Set(tokens.map((t) => t.split(".")[0]))];
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0048-flow-mode.cjs for the company migration of company mode policy per business flow (G7, D-314/D-317). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// Each entity names a new table together with its columns, constraints, indexes, functions and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> FlowModeMap { get; } = new Dictionary<string, string>\n    {\n";
  for (const t of tokens) cs += `        ["${t}"] = ${t.includes(".") ? t : t + ".Table"},\n`;
  cs += "    };\n}\n";
  return { sql, cs };
}

const { sql, cs } = generate();
const mode = process.argv[2];
if (mode === "--write") { fs.writeFileSync(outSql, sql); fs.writeFileSync(outCs, cs); console.log("written"); }
else if (mode === "--check") {
  const norm = (s) => s.replace(/\r\n/g, "\n");
  const ok = fs.existsSync(outSql) && fs.existsSync(outCs) && norm(fs.readFileSync(outSql, "utf8")) === sql && norm(fs.readFileSync(outCs, "utf8")) === cs;
  if (!ok) { console.error("generated flow-mode schema differs from the committed files"); process.exit(1); }
  console.log("flow-mode schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
