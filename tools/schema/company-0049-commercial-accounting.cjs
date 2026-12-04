#!/usr/bin/env node
// Deterministic generator for the company migration of "commercial accounting mapping and recognition policies" (Phase 3.13 S4a, design docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md, owner decisions D-322; number 0049, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CommercialAccountingDraft.Id}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.commercial-accounting.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0012 and 0005) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0049-commercial-accounting.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0049";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_commercial_accounting.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.CommercialAccounting.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.cs"), ...parseDictionary("CompanySchema.Inventory.cs"), ...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.CommercialApproval.cs"), ...parseDictionary("CompanySchema.ExecutionIntegrity.cs"), ...parseDictionary("CompanySchema.DocumentLink.cs"), ...parseDictionary("CompanySchema.Accounts.cs"), ...parseDictionary("CompanySchema.InventoryAccounting.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 and 0045 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
// The commercial accounting mapping is stored per DOCUMENT TYPE (one row per type in a line table, keyed with its draft or version). The two line tables have the SAME columns and the SAME CHECK, produced by one function so they cannot drift.
const LINE_COLS = ["DocType", "RevenueTrigger", "TaxTrigger", "DiscountPresentation", "RevenueAccountId", "ReceivableAccountId", "UnbilledReceivableAccountId", "DiscountAccountId", "TaxOutputAccountId", "CogsAccountId"];
const ACCOUNT_COLS = ["RevenueAccountId", "ReceivableAccountId", "UnbilledReceivableAccountId", "DiscountAccountId", "TaxOutputAccountId", "CogsAccountId"];
function lineTable(E, parentCol, parentTable, parentPk) {
  const c = (n) => `{{${E}.${n}}}`;
  return `CREATE TABLE {{${E}}} (
    ${c(parentCol)} uuid NOT NULL,
    ${c("DocType")} varchar(40) NOT NULL,
    ${c("RevenueTrigger")} smallint NOT NULL,
    ${c("TaxTrigger")} smallint NOT NULL,
    ${c("DiscountPresentation")} smallint NOT NULL,
    ${c("RevenueAccountId")} uuid NOT NULL,
    ${c("ReceivableAccountId")} uuid NOT NULL,
    ${c("UnbilledReceivableAccountId")} uuid NULL,
    ${c("DiscountAccountId")} uuid NULL,
    ${c("TaxOutputAccountId")} uuid NULL,
    ${c("CogsAccountId")} uuid NULL,
    CONSTRAINT ${c("Pk")} PRIMARY KEY (${c(parentCol)}, ${c("DocType")}),
    CONSTRAINT ${c("Fk" + parentCol.replace("Id", ""))} FOREIGN KEY (${c(parentCol)}) REFERENCES {{${parentTable}}} ({{${parentTable}.${parentPk}}}),
${ACCOUNT_COLS.map((a) => `    CONSTRAINT ${c("Fk" + a.replace("AccountId", ""))} FOREIGN KEY (${c(a)}) REFERENCES [[Account.Table]] ([[Account.Id]]),`).join("\n")}
    CONSTRAINT ${c("CkValues")} CHECK (
        ${c("DocType")} ~ '^[A-Za-z0-9_.-]+$'
        AND ${c("RevenueTrigger")} IN (1, 2) AND ${c("TaxTrigger")} IN (0, 1, 2) AND ${c("DiscountPresentation")} IN (1, 2)
        AND ((${c("RevenueTrigger")} = 2) = (${c("UnbilledReceivableAccountId")} IS NOT NULL))
        AND ((${c("DiscountPresentation")} = 1) = (${c("DiscountAccountId")} IS NOT NULL))
        AND ((${c("TaxTrigger")} > 0) = (${c("TaxOutputAccountId")} IS NOT NULL))
        AND ${c("RevenueAccountId")} <> ${c("ReceivableAccountId")}
        AND ${c("UnbilledReceivableAccountId")} IS DISTINCT FROM ${c("ReceivableAccountId")}
        AND ${c("UnbilledReceivableAccountId")} IS DISTINCT FROM ${c("RevenueAccountId")}
        AND ${c("DiscountAccountId")} IS DISTINCT FROM ${c("RevenueAccountId")}
        AND ${c("DiscountAccountId")} IS DISTINCT FROM ${c("ReceivableAccountId")}
        AND ${c("CogsAccountId")} IS DISTINCT FROM ${c("RevenueAccountId")}
    )
);
`;
}
const cols = (E, alias) => LINE_COLS.map((n) => `${alias}.{{${E}.${n}}}`).join(", ");

const TEMPLATE = `-- Migration ${MIGRATION}: commercial accounting mapping and recognition policies (Phase 3.13 S4a, design docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md, owner decisions D-322). Forward-only and ADDITIVE: FOUR new tables and their guard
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

CREATE TABLE {{CommercialAccountingDraft}} (
    {{CommercialAccountingDraft.Id}} uuid NOT NULL,
    {{CommercialAccountingDraft.Status}} smallint NOT NULL,
    {{CommercialAccountingDraft.Revision}} bigint NOT NULL,
    {{CommercialAccountingDraft.Note}} text NULL,
    {{CommercialAccountingDraft.CreatedBy}} uuid NOT NULL,
    {{CommercialAccountingDraft.CreatedAtUtc}} timestamptz NOT NULL,
    {{CommercialAccountingDraft.LastEditedBy}} uuid NOT NULL,
    {{CommercialAccountingDraft.UpdatedAtUtc}} timestamptz NOT NULL,
    {{CommercialAccountingDraft.SubmittedBy}} uuid NULL,
    {{CommercialAccountingDraft.SubmittedAtUtc}} timestamptz NULL,
    {{CommercialAccountingDraft.DecidedBy}} uuid NULL,
    {{CommercialAccountingDraft.DecidedAtUtc}} timestamptz NULL,
    {{CommercialAccountingDraft.DecisionReason}} text NULL,
    CONSTRAINT {{CommercialAccountingDraft.Pk}} PRIMARY KEY ({{CommercialAccountingDraft.Id}}),
    CONSTRAINT {{CommercialAccountingDraft.CkValues}} CHECK (
        {{CommercialAccountingDraft.Status}} IN (1, 2, 3, 4, 5) AND {{CommercialAccountingDraft.Revision}} >= 1
        AND ({{CommercialAccountingDraft.Note}} IS NULL OR char_length(btrim({{CommercialAccountingDraft.Note}})) BETWEEN 1 AND 500)
        AND ({{CommercialAccountingDraft.Status}} NOT IN (2, 3, 4) OR ({{CommercialAccountingDraft.SubmittedBy}} IS NOT NULL AND {{CommercialAccountingDraft.SubmittedAtUtc}} IS NOT NULL))
        AND ({{CommercialAccountingDraft.Status}} NOT IN (3, 4) OR ({{CommercialAccountingDraft.DecidedBy}} IS NOT NULL AND {{CommercialAccountingDraft.DecidedAtUtc}} IS NOT NULL))
        AND ({{CommercialAccountingDraft.Status}} <> 4 OR ({{CommercialAccountingDraft.DecisionReason}} IS NOT NULL AND char_length(btrim({{CommercialAccountingDraft.DecisionReason}})) BETWEEN 1 AND 500))
    )
);
CREATE INDEX {{CommercialAccountingDraft.IxStatus}} ON {{CommercialAccountingDraft}} ({{CommercialAccountingDraft.Status}});

CREATE FUNCTION {{CommercialAccountingDraft.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'mapping drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a mapping draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.{{CommercialAccountingDraft.Status}} <> 1 OR NEW.{{CommercialAccountingDraft.Revision}} <> 1 THEN RAISE EXCEPTION 'a new mapping draft is a draft at revision 1'; END IF;
        IF NEW.{{CommercialAccountingDraft.LastEditedBy}} <> NEW.{{CommercialAccountingDraft.CreatedBy}} THEN RAISE EXCEPTION 'a new mapping draft is last edited by its creator'; END IF;
        IF NEW.{{CommercialAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.SubmittedAtUtc}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.DecidedBy}} IS NOT NULL
           OR NEW.{{CommercialAccountingDraft.DecidedAtUtc}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.DecisionReason}} IS NOT NULL THEN
            RAISE EXCEPTION 'a new mapping draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{CommercialAccountingDraft.Id}} <> OLD.{{CommercialAccountingDraft.Id}} OR NEW.{{CommercialAccountingDraft.CreatedBy}} <> OLD.{{CommercialAccountingDraft.CreatedBy}}
       OR NEW.{{CommercialAccountingDraft.CreatedAtUtc}} <> OLD.{{CommercialAccountingDraft.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'the creation stamp of a mapping draft never changes';
    END IF;
    IF NEW.{{CommercialAccountingDraft.Revision}} <> OLD.{{CommercialAccountingDraft.Revision}} + 1 THEN RAISE EXCEPTION 'the revision of a mapping draft rises by exactly one'; END IF;
    IF NOT (OLD.{{CommercialAccountingDraft.Status}} = 1 AND NEW.{{CommercialAccountingDraft.Status}} IN (1, 2, 5)
         OR OLD.{{CommercialAccountingDraft.Status}} = 2 AND NEW.{{CommercialAccountingDraft.Status}} IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a mapping draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.{{CommercialAccountingDraft.Status}} <> 1 AND (NEW.{{CommercialAccountingDraft.SubmittedBy}} IS DISTINCT FROM OLD.{{CommercialAccountingDraft.SubmittedBy}}
       OR NEW.{{CommercialAccountingDraft.SubmittedAtUtc}} IS DISTINCT FROM OLD.{{CommercialAccountingDraft.SubmittedAtUtc}}) THEN
        RAISE EXCEPTION 'the submitter of a mapping draft never changes after the submit';
    END IF;
    IF NEW.{{CommercialAccountingDraft.Status}} IN (1, 2) AND (NEW.{{CommercialAccountingDraft.DecidedBy}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.DecidedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a mapping draft that is not decided has no decision';
    END IF;
    IF NEW.{{CommercialAccountingDraft.Status}} = 5 AND (NEW.{{CommercialAccountingDraft.DecidedBy}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.DecidedAtUtc}} IS NOT NULL
       OR NEW.{{CommercialAccountingDraft.DecisionReason}} IS NOT NULL OR (OLD.{{CommercialAccountingDraft.Status}} = 1 AND (NEW.{{CommercialAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.SubmittedAtUtc}} IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled mapping draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.{{CommercialAccountingDraft.Status}} = 1 AND (NEW.{{CommercialAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{CommercialAccountingDraft.SubmittedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a mapping draft that was never submitted has no submitter';
    END IF;
    IF OLD.{{CommercialAccountingDraft.Status}} <> 1 AND (NEW.{{CommercialAccountingDraft.Note}} IS DISTINCT FROM OLD.{{CommercialAccountingDraft.Note}}
       OR NEW.{{CommercialAccountingDraft.LastEditedBy}} <> OLD.{{CommercialAccountingDraft.LastEditedBy}}) THEN
        RAISE EXCEPTION 'only a draft mapping is edited';
    END IF;
    IF OLD.{{CommercialAccountingDraft.Status}} = 1 AND NEW.{{CommercialAccountingDraft.Status}} = 2
       AND NOT EXISTS (SELECT 1 FROM {{CommercialAccountingDraftLine}} l WHERE l.{{CommercialAccountingDraftLine.DraftId}} = NEW.{{CommercialAccountingDraft.Id}}) THEN
        RAISE EXCEPTION 'a submitted mapping has at least one line';
    END IF;
    IF NEW.{{CommercialAccountingDraft.Status}} = 3 AND NEW.{{CommercialAccountingDraft.DecidedBy}} IN (NEW.{{CommercialAccountingDraft.CreatedBy}}, NEW.{{CommercialAccountingDraft.LastEditedBy}}, NEW.{{CommercialAccountingDraft.SubmittedBy}}) THEN
        RAISE EXCEPTION 'the approver of a mapping differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialAccountingDraft.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CommercialAccountingDraft}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingDraft.FnGuard}}();
CREATE TRIGGER {{CommercialAccountingDraft.TrTruncate}} BEFORE TRUNCATE ON {{CommercialAccountingDraft}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialAccountingDraft.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialAccountingDraft}} FROM PUBLIC;

${lineTable("CommercialAccountingDraftLine", "DraftId", "CommercialAccountingDraft", "Id")}
-- the lines of a draft change only while the draft is a draft AND only in a transaction that also wrote the draft row (its revision and last editor), so the person who changed the lines is always the recorded last editor the approver must differ from
CREATE FUNCTION {{CommercialAccountingDraftLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    did uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'mapping draft lines are never emptied as a whole'; END IF;
    did := CASE WHEN TG_OP = 'DELETE' THEN OLD.{{CommercialAccountingDraftLine.DraftId}} ELSE NEW.{{CommercialAccountingDraftLine.DraftId}} END;
    SELECT d.{{CommercialAccountingDraft.Status}} INTO st FROM {{CommercialAccountingDraft}} d WHERE d.{{CommercialAccountingDraft.Id}} = did;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the lines of a mapping draft change only while it is a draft'; END IF;
    -- the draft row (its revision and last editor) must have been inserted or updated in THIS transaction (xmin equals the current transaction id, the precedent of migration 0022; inside a savepoint the xmin is a subtransaction id, so such a write is refused, fail closed)
    IF NOT EXISTS (SELECT 1 FROM {{CommercialAccountingDraft}} d WHERE d.{{CommercialAccountingDraft.Id}} = did AND d.xmin::text = (txid_current() & 4294967295)::text) THEN
        RAISE EXCEPTION 'the lines of a mapping draft change only in the transaction that wrote its revision and last editor';
    END IF;
    IF TG_OP = 'UPDATE' AND (NEW.{{CommercialAccountingDraftLine.DraftId}} <> OLD.{{CommercialAccountingDraftLine.DraftId}} OR NEW.{{CommercialAccountingDraftLine.DocType}} <> OLD.{{CommercialAccountingDraftLine.DocType}}) THEN
        RAISE EXCEPTION 'a mapping line keeps its draft and its document type';
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END;
$$;
CREATE TRIGGER {{CommercialAccountingDraftLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CommercialAccountingDraftLine}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingDraftLine.FnGuard}}();
CREATE TRIGGER {{CommercialAccountingDraftLine.TrTruncate}} BEFORE TRUNCATE ON {{CommercialAccountingDraftLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialAccountingDraftLine.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialAccountingDraftLine}} FROM PUBLIC;

-- the APPROVED versions: append-only; the effective version of the company is its highest version. TxId ties the lines to the transaction that wrote the version.
CREATE TABLE {{CommercialAccountingVersion}} (
    {{CommercialAccountingVersion.Id}} uuid NOT NULL,
    {{CommercialAccountingVersion.Version}} integer NOT NULL,
    {{CommercialAccountingVersion.DraftId}} uuid NOT NULL,
    {{CommercialAccountingVersion.Note}} text NULL,
    {{CommercialAccountingVersion.CreatedBy}} uuid NOT NULL,
    {{CommercialAccountingVersion.LastEditedBy}} uuid NOT NULL,
    {{CommercialAccountingVersion.SubmittedBy}} uuid NOT NULL,
    {{CommercialAccountingVersion.SubmittedAtUtc}} timestamptz NOT NULL,
    {{CommercialAccountingVersion.ApprovedBy}} uuid NOT NULL,
    {{CommercialAccountingVersion.ApprovedAtUtc}} timestamptz NOT NULL,
    {{CommercialAccountingVersion.LineCount}} integer NOT NULL,
    {{CommercialAccountingVersion.ContentHash}} char(64) NOT NULL,
    {{CommercialAccountingVersion.AuditEventId}} uuid NOT NULL,
    {{CommercialAccountingVersion.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{CommercialAccountingVersion.Pk}} PRIMARY KEY ({{CommercialAccountingVersion.Id}}),
    CONSTRAINT {{CommercialAccountingVersion.FkDraft}} FOREIGN KEY ({{CommercialAccountingVersion.DraftId}}) REFERENCES {{CommercialAccountingDraft}} ({{CommercialAccountingDraft.Id}}),
    CONSTRAINT {{CommercialAccountingVersion.UqVersion}} UNIQUE ({{CommercialAccountingVersion.Version}}),
    CONSTRAINT {{CommercialAccountingVersion.UqDraft}} UNIQUE ({{CommercialAccountingVersion.DraftId}}),
    CONSTRAINT {{CommercialAccountingVersion.CkValues}} CHECK (
        {{CommercialAccountingVersion.Version}} >= 1 AND {{CommercialAccountingVersion.LineCount}} >= 1
        AND ({{CommercialAccountingVersion.Note}} IS NULL OR char_length(btrim({{CommercialAccountingVersion.Note}})) BETWEEN 1 AND 500)
        AND {{CommercialAccountingVersion.ApprovedBy}} NOT IN ({{CommercialAccountingVersion.CreatedBy}}, {{CommercialAccountingVersion.LastEditedBy}}, {{CommercialAccountingVersion.SubmittedBy}})
        AND {{CommercialAccountingVersion.ContentHash}} ~ '^[0-9a-f]{64}$'
    )
);
CREATE FUNCTION {{CommercialAccountingVersion.FnAppendOnly}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved commercial accounting versions are append-only';
END;
$$;
CREATE TRIGGER {{CommercialAccountingVersion.TrAppendOnly}} BEFORE UPDATE OR DELETE ON {{CommercialAccountingVersion}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingVersion.FnAppendOnly}}();
CREATE TRIGGER {{CommercialAccountingVersion.TrTruncate}} BEFORE TRUNCATE ON {{CommercialAccountingVersion}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialAccountingVersion.FnAppendOnly}}();

-- BEFORE INSERT: contiguity, the approved draft, the approval audit event
CREATE FUNCTION {{CommercialAccountingVersion.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
BEGIN
    SELECT max(v.{{CommercialAccountingVersion.Version}}) INTO prev_version FROM {{CommercialAccountingVersion}} v;
    IF NEW.{{CommercialAccountingVersion.Version}} <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'version_conflict'; END IF;
    IF NOT EXISTS (SELECT 1 FROM {{CommercialAccountingDraft}} d WHERE d.{{CommercialAccountingDraft.Id}} = NEW.{{CommercialAccountingVersion.DraftId}} AND d.{{CommercialAccountingDraft.Status}} = 3
                   AND d.{{CommercialAccountingDraft.Note}} IS NOT DISTINCT FROM NEW.{{CommercialAccountingVersion.Note}}
                   AND d.{{CommercialAccountingDraft.CreatedBy}} = NEW.{{CommercialAccountingVersion.CreatedBy}} AND d.{{CommercialAccountingDraft.LastEditedBy}} = NEW.{{CommercialAccountingVersion.LastEditedBy}}
                   AND d.{{CommercialAccountingDraft.SubmittedBy}} = NEW.{{CommercialAccountingVersion.SubmittedBy}} AND d.{{CommercialAccountingDraft.SubmittedAtUtc}} = NEW.{{CommercialAccountingVersion.SubmittedAtUtc}}
                   AND d.{{CommercialAccountingDraft.DecidedBy}} = NEW.{{CommercialAccountingVersion.ApprovedBy}} AND d.{{CommercialAccountingDraft.DecidedAtUtc}} = NEW.{{CommercialAccountingVersion.ApprovedAtUtc}}) THEN
        RAISE EXCEPTION 'a version is the content of its approved draft';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM [[BusinessAudit.Table]] a WHERE a.[[BusinessAudit.EventId]] = NEW.{{CommercialAccountingVersion.AuditEventId}} AND a.[[BusinessAudit.EventType]] = 2313
                   AND a.[[BusinessAudit.SubjectId]] = NEW.{{CommercialAccountingVersion.Id}}) THEN
        RAISE EXCEPTION 'a version names its approval audit event';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialAccountingVersion.TrGuard}} BEFORE INSERT ON {{CommercialAccountingVersion}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingVersion.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialAccountingVersion}} FROM PUBLIC;

${lineTable("CommercialAccountingVersionLine", "VersionId", "CommercialAccountingVersion", "Id")}
-- append-only
CREATE FUNCTION {{CommercialAccountingVersionLine.FnAppendOnly}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved commercial accounting version lines are append-only';
END;
$$;
CREATE TRIGGER {{CommercialAccountingVersionLine.TrAppendOnly}} BEFORE UPDATE OR DELETE ON {{CommercialAccountingVersionLine}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingVersionLine.FnAppendOnly}}();
CREATE TRIGGER {{CommercialAccountingVersionLine.TrTruncate}} BEFORE TRUNCATE ON {{CommercialAccountingVersionLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialAccountingVersionLine.FnAppendOnly}}();

-- BEFORE INSERT of a line: only in the transaction that wrote its version; every tax recognition policy refused (S4a, fail closed); account classes; COGS equals the issue counter account (fail closed). The messages that are codes are mapped by the service.
CREATE FUNCTION {{CommercialAccountingVersionLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    issue_counter uuid;
    bad boolean;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM {{CommercialAccountingVersion}} v WHERE v.{{CommercialAccountingVersion.Id}} = NEW.{{CommercialAccountingVersionLine.VersionId}} AND v.{{CommercialAccountingVersion.TxId}} = txid_current()) THEN
        RAISE EXCEPTION 'version lines are written only in the transaction that wrote their version';
    END IF;
    IF NEW.{{CommercialAccountingVersionLine.TaxTrigger}} > 0 THEN RAISE EXCEPTION 'tax_scenario_unsupported'; END IF;
    SELECT EXISTS (
        SELECT 1 FROM (VALUES (NEW.{{CommercialAccountingVersionLine.RevenueAccountId}}, 4), (NEW.{{CommercialAccountingVersionLine.ReceivableAccountId}}, 1), (NEW.{{CommercialAccountingVersionLine.UnbilledReceivableAccountId}}, 1),
                                   (NEW.{{CommercialAccountingVersionLine.DiscountAccountId}}, 4), (NEW.{{CommercialAccountingVersionLine.TaxOutputAccountId}}, 2), (NEW.{{CommercialAccountingVersionLine.CogsAccountId}}, 5)) AS x (id, cls)
        LEFT JOIN [[Account.Table]] a ON a.[[Account.Id]] = x.id
        WHERE x.id IS NOT NULL AND (a.[[Account.Id]] IS NULL OR a.[[Account.IsGroup]] OR NOT a.[[Account.IsActive]] OR a.[[Account.Type]] <> x.cls)) INTO bad;
    IF bad THEN RAISE EXCEPTION 'account_class_mismatch'; END IF;
    IF NEW.{{CommercialAccountingVersionLine.CogsAccountId}} IS NOT NULL THEN
        SELECT i.[[InventoryAccountingVersion.IssueCounterAccountId]] INTO issue_counter FROM [[InventoryAccountingVersion.Table]] i ORDER BY i.[[InventoryAccountingVersion.VersionNo]] DESC LIMIT 1;
        IF NOT FOUND THEN RAISE EXCEPTION 'cogs_issue_counter_unknown'; END IF;
        IF NEW.{{CommercialAccountingVersionLine.CogsAccountId}} IS DISTINCT FROM issue_counter THEN RAISE EXCEPTION 'cogs_clearing_not_supported'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialAccountingVersionLine.TrGuard}} BEFORE INSERT ON {{CommercialAccountingVersionLine}} FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingVersionLine.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialAccountingVersionLine}} FROM PUBLIC;

-- at COMMIT (DEFERRED): a version carries exactly its counted lines, they are exactly the lines of its approved draft, and the stored hash is the hash of the content
CREATE FUNCTION {{CommercialAccountingVersion.FnCommit}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cnt integer;
    text_lines text;
BEGIN
    SELECT count(*) INTO cnt FROM {{CommercialAccountingVersionLine}} l WHERE l.{{CommercialAccountingVersionLine.VersionId}} = NEW.{{CommercialAccountingVersion.Id}};
    IF cnt < 1 OR cnt <> NEW.{{CommercialAccountingVersion.LineCount}} THEN RAISE EXCEPTION 'a version carries exactly its counted lines, at least one'; END IF;
    IF EXISTS ((SELECT ${cols("CommercialAccountingVersionLine", "l")} FROM {{CommercialAccountingVersionLine}} l WHERE l.{{CommercialAccountingVersionLine.VersionId}} = NEW.{{CommercialAccountingVersion.Id}}
                EXCEPT SELECT ${cols("CommercialAccountingDraftLine", "d")} FROM {{CommercialAccountingDraftLine}} d WHERE d.{{CommercialAccountingDraftLine.DraftId}} = NEW.{{CommercialAccountingVersion.DraftId}})
               UNION ALL
               (SELECT ${cols("CommercialAccountingDraftLine", "d")} FROM {{CommercialAccountingDraftLine}} d WHERE d.{{CommercialAccountingDraftLine.DraftId}} = NEW.{{CommercialAccountingVersion.DraftId}}
                EXCEPT SELECT ${cols("CommercialAccountingVersionLine", "l")} FROM {{CommercialAccountingVersionLine}} l WHERE l.{{CommercialAccountingVersionLine.VersionId}} = NEW.{{CommercialAccountingVersion.Id}})) THEN
        RAISE EXCEPTION 'the lines of a version are the lines of its approved draft';
    END IF;
    SELECT string_agg(l.{{CommercialAccountingVersionLine.DocType}} || ',' || l.{{CommercialAccountingVersionLine.RevenueTrigger}}::text || ',' || l.{{CommercialAccountingVersionLine.TaxTrigger}}::text || ',' || l.{{CommercialAccountingVersionLine.DiscountPresentation}}::text
                      || ',' || l.{{CommercialAccountingVersionLine.RevenueAccountId}}::text || ',' || l.{{CommercialAccountingVersionLine.ReceivableAccountId}}::text || ',' || COALESCE(l.{{CommercialAccountingVersionLine.UnbilledReceivableAccountId}}::text, '-')
                      || ',' || COALESCE(l.{{CommercialAccountingVersionLine.DiscountAccountId}}::text, '-') || ',' || COALESCE(l.{{CommercialAccountingVersionLine.TaxOutputAccountId}}::text, '-') || ',' || COALESCE(l.{{CommercialAccountingVersionLine.CogsAccountId}}::text, '-'),
                      ';' ORDER BY l.{{CommercialAccountingVersionLine.DocType}} COLLATE "C") INTO text_lines
      FROM {{CommercialAccountingVersionLine}} l WHERE l.{{CommercialAccountingVersionLine.VersionId}} = NEW.{{CommercialAccountingVersion.Id}};
    IF NEW.{{CommercialAccountingVersion.ContentHash}} <> encode(sha256(convert_to(
         NEW.{{CommercialAccountingVersion.Version}}::text || '|' || COALESCE(octet_length(convert_to(NEW.{{CommercialAccountingVersion.Note}}, 'UTF8'))::text || ':' || NEW.{{CommercialAccountingVersion.Note}}, '-') || '|' || text_lines, 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a version is the hash of its content';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CommercialAccountingVersion.TrCommit}} AFTER INSERT ON {{CommercialAccountingVersion}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CommercialAccountingVersion.FnCommit}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.commercial-accounting.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_accounting_event_record\.sql$/.test(p)) continue;   // a later migration (0052, S4d3-5g): it REFERENCES the names of this one
      if (/\d{4}_company_revenue_recognition_record\.sql$/.test(p)) continue;   // a later migration (0053, S4d-6c): it REFERENCES the names of this one
      if (/\d{4}_company_issue_line_record\.sql$/.test(p)) continue;   // a later migration (0051, S4d3-5e): it REFERENCES the names of this one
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0049-commercial-accounting.cjs for the company migration of commercial accounting mapping and recognition policies (S4a, D-322). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// Each entity names a new table together with its columns, constraints, indexes, functions and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> CommercialAccountingMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated commercial-accounting schema differs from the committed files"); process.exit(1); }
  console.log("commercial-accounting schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
