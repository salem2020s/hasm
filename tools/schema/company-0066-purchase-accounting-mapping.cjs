#!/usr/bin/env node
// Deterministic generator for the company migration of the "purchase accounting mapping" (Phase 3.15 slice S4a, design docs/PHASE-3.15-S4A-PLAN.md, owner decision D-313 Q-P1 A; number 0066, allocated by merge order in
// docs/INTEGRATION-STATUS.md; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{PurchaseAccountingDraft.Id}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.purchase-accounting-mapping.v1:" + token)
// (same rules as tools/schema/company-0049-commercial-accounting.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the
// committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0066-purchase-accounting-mapping.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0066";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_purchase_accounting_mapping.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.PurchaseAccounting.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map();
for (const f of fs.readdirSync(path.join(infra, "CompanyDatabase")).filter((n) => /^CompanySchema.*\.cs$/.test(n) && path.join(infra, "CompanyDatabase", n) !== outCs))
  for (const [k, v] of parseDictionary(f)) EXISTING.set(k, v);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044, 0045 and 0049 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE
// and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
// The purchase accounting mapping is ONE row of company-wide accounts (GRNI, purchase return clearing, charge clearing) plus TAX DECLARATION rows (one per tax definition) in a draft and in an approved version.
const HDR_ACCOUNTS = ["GrniAccountId", "ReturnClearingAccountId", "ChargeClearingAccountId"];
const TAX_COLS = ["TaxId", "Recoverability", "InputTaxAccountId"];

function taxTable(E, parentCol, parentTable, parentPk) {
  const c = (n) => `{{${E}.${n}}}`;
  return `CREATE TABLE {{${E}}} (
    ${c(parentCol)} uuid NOT NULL,
    ${c("TaxId")} uuid NOT NULL,
    ${c("Recoverability")} smallint NOT NULL,
    ${c("InputTaxAccountId")} uuid NULL,
    CONSTRAINT ${c("Pk")} PRIMARY KEY (${c(parentCol)}, ${c("TaxId")}),
    CONSTRAINT ${c("Fk" + parentCol.replace("Id", ""))} FOREIGN KEY (${c(parentCol)}) REFERENCES {{${parentTable}}} ({{${parentTable}.${parentPk}}}),
    CONSTRAINT ${c("FkTax")} FOREIGN KEY (${c("TaxId")}) REFERENCES [[TaxDefinition.Table]] ([[TaxDefinition.Id]]),
    CONSTRAINT ${c("FkInputTaxAccount")} FOREIGN KEY (${c("InputTaxAccountId")}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT ${c("CkValues")} CHECK (
        ${c("Recoverability")} IN (1, 2)
        AND ((${c("Recoverability")} = 1) = (${c("InputTaxAccountId")} IS NOT NULL))
    )
);
`;
}
const taxCols = (E, alias) => TAX_COLS.map((n) => `${alias}.{{${E}.${n}}}`).join(", ");

function headerCols(E, indent) {
  const c = (n) => `{{${E}.${n}}}`;
  return `${indent}${c("GrniAccountId")} uuid NOT NULL,
${indent}${c("ReturnClearingAccountId")} uuid NULL,
${indent}${c("ChargeClearingAccountId")} uuid NULL,`;
}
function headerFks(E) {
  const c = (n) => `{{${E}.${n}}}`;
  return HDR_ACCOUNTS.map((a) => `    CONSTRAINT ${c("Fk" + a.replace("AccountId", ""))} FOREIGN KEY (${c(a)}) REFERENCES [[Account.Table]] ([[Account.Id]]),`).join("\n");
}
function headerCheck(E) {
  const c = (n) => `{{${E}.${n}}}`;
  return `AND (${c("ReturnClearingAccountId")} IS NULL OR ${c("ReturnClearingAccountId")} <> ${c("GrniAccountId")})
        AND (${c("ChargeClearingAccountId")} IS NULL OR ${c("ChargeClearingAccountId")} <> ${c("GrniAccountId")})
        AND (${c("ReturnClearingAccountId")} IS NULL OR ${c("ChargeClearingAccountId")} IS NULL OR ${c("ReturnClearingAccountId")} <> ${c("ChargeClearingAccountId")})`;
}

const TEMPLATE = `-- Migration ${MIGRATION}: purchase accounting mapping (Phase 3.15 slice S4a, design docs/PHASE-3.15-S4A-PLAN.md, owner decision D-313 Q-P1 A, D-202 pattern, D-258 LQ-9 and LQ-12). Forward-only and ADDITIVE: FOUR new tables, one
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
CREATE FUNCTION {{PurchaseAccountingRule.FnAccount}}(acct uuid) RETURNS text LANGUAGE plpgsql STABLE AS $$
DECLARE
    is_group boolean;
    is_active boolean;
    policy smallint;
    cur text;
    base_cur text;
BEGIN
    SELECT x.[[Account.IsGroup]], x.[[Account.IsActive]], x.[[Account.CurrencyPolicy]], btrim(x.[[Account.CurrencyCode]]::text) INTO is_group, is_active, policy, cur FROM [[Account.Table]] x WHERE x.[[Account.Id]] = acct;
    IF NOT FOUND THEN RETURN 'account_not_found'; END IF;
    IF is_group THEN RETURN 'account_not_postable'; END IF;
    IF NOT is_active THEN RETURN 'account_inactive'; END IF;
    IF policy = 3 THEN
        SELECT btrim(c.[[CompanyCurrency.Code]]::text) INTO base_cur FROM [[CompanyCurrency.Table]] c WHERE c.[[CompanyCurrency.IsBase]];
        IF cur IS DISTINCT FROM base_cur THEN RETURN 'account_currency_not_base'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM [[InventoryAccountingVersion.Table]] v WHERE v.[[InventoryAccountingVersion.DefaultAccountId]] = acct)
       OR EXISTS (SELECT 1 FROM [[InventoryAccountingGroup.Table]] g WHERE g.[[InventoryAccountingGroup.AccountId]] = acct) THEN RETURN 'account_is_inventory'; END IF;
    IF EXISTS (SELECT 1 FROM [[CashAccount.Table]] k WHERE k.[[CashAccount.AccountId]] = acct) THEN RETURN 'account_is_cash_bank'; END IF;
    IF EXISTS (SELECT 1 FROM [[PartyRole.Table]] p WHERE p.[[PartyRole.ControlAccountId]] = acct) THEN RETURN 'account_is_party_control'; END IF;
    RETURN NULL;
END;
$$;

CREATE TABLE {{PurchaseAccountingDraft}} (
    {{PurchaseAccountingDraft.Id}} uuid NOT NULL,
    {{PurchaseAccountingDraft.Status}} smallint NOT NULL,
    {{PurchaseAccountingDraft.Revision}} bigint NOT NULL,
    {{PurchaseAccountingDraft.Note}} text NULL,
${headerCols("PurchaseAccountingDraft", "    ")}
    {{PurchaseAccountingDraft.CreatedBy}} uuid NOT NULL,
    {{PurchaseAccountingDraft.CreatedAtUtc}} timestamptz NOT NULL,
    {{PurchaseAccountingDraft.LastEditedBy}} uuid NOT NULL,
    {{PurchaseAccountingDraft.UpdatedAtUtc}} timestamptz NOT NULL,
    {{PurchaseAccountingDraft.SubmittedBy}} uuid NULL,
    {{PurchaseAccountingDraft.SubmittedAtUtc}} timestamptz NULL,
    {{PurchaseAccountingDraft.DecidedBy}} uuid NULL,
    {{PurchaseAccountingDraft.DecidedAtUtc}} timestamptz NULL,
    {{PurchaseAccountingDraft.DecisionReason}} text NULL,
    CONSTRAINT {{PurchaseAccountingDraft.Pk}} PRIMARY KEY ({{PurchaseAccountingDraft.Id}}),
${headerFks("PurchaseAccountingDraft")}
    CONSTRAINT {{PurchaseAccountingDraft.CkValues}} CHECK (
        {{PurchaseAccountingDraft.Status}} IN (1, 2, 3, 4, 5) AND {{PurchaseAccountingDraft.Revision}} >= 1
        AND ({{PurchaseAccountingDraft.Note}} IS NULL OR char_length(btrim({{PurchaseAccountingDraft.Note}})) BETWEEN 1 AND 500)
        AND ({{PurchaseAccountingDraft.Status}} NOT IN (2, 3, 4) OR ({{PurchaseAccountingDraft.SubmittedBy}} IS NOT NULL AND {{PurchaseAccountingDraft.SubmittedAtUtc}} IS NOT NULL))
        AND ({{PurchaseAccountingDraft.Status}} NOT IN (3, 4) OR ({{PurchaseAccountingDraft.DecidedBy}} IS NOT NULL AND {{PurchaseAccountingDraft.DecidedAtUtc}} IS NOT NULL))
        AND ({{PurchaseAccountingDraft.Status}} <> 4 OR ({{PurchaseAccountingDraft.DecisionReason}} IS NOT NULL AND char_length(btrim({{PurchaseAccountingDraft.DecisionReason}})) BETWEEN 1 AND 500))
        ${headerCheck("PurchaseAccountingDraft")}
    )
);
CREATE INDEX {{PurchaseAccountingDraft.IxStatus}} ON {{PurchaseAccountingDraft}} ({{PurchaseAccountingDraft.Status}});

CREATE FUNCTION {{PurchaseAccountingDraft.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'purchase mapping drafts are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a purchase mapping draft is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.{{PurchaseAccountingDraft.Status}} <> 1 OR NEW.{{PurchaseAccountingDraft.Revision}} <> 1 THEN RAISE EXCEPTION 'a new purchase mapping draft is a draft at revision 1'; END IF;
        IF NEW.{{PurchaseAccountingDraft.LastEditedBy}} <> NEW.{{PurchaseAccountingDraft.CreatedBy}} THEN RAISE EXCEPTION 'a new purchase mapping draft is last edited by its creator'; END IF;
        IF NEW.{{PurchaseAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.SubmittedAtUtc}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.DecidedBy}} IS NOT NULL
           OR NEW.{{PurchaseAccountingDraft.DecidedAtUtc}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.DecisionReason}} IS NOT NULL THEN
            RAISE EXCEPTION 'a new purchase mapping draft has no submitter and no decision';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Id}} <> OLD.{{PurchaseAccountingDraft.Id}} OR NEW.{{PurchaseAccountingDraft.CreatedBy}} <> OLD.{{PurchaseAccountingDraft.CreatedBy}}
       OR NEW.{{PurchaseAccountingDraft.CreatedAtUtc}} <> OLD.{{PurchaseAccountingDraft.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'the creation stamp of a purchase mapping draft never changes';
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Revision}} <> OLD.{{PurchaseAccountingDraft.Revision}} + 1 THEN RAISE EXCEPTION 'the revision of a purchase mapping draft rises by exactly one'; END IF;
    IF NOT (OLD.{{PurchaseAccountingDraft.Status}} = 1 AND NEW.{{PurchaseAccountingDraft.Status}} IN (1, 2, 5)
         OR OLD.{{PurchaseAccountingDraft.Status}} = 2 AND NEW.{{PurchaseAccountingDraft.Status}} IN (3, 4, 5)) THEN
        RAISE EXCEPTION 'a purchase mapping draft moves draft -> submitted -> approved or rejected, or is cancelled';
    END IF;
    IF OLD.{{PurchaseAccountingDraft.Status}} <> 1 AND (NEW.{{PurchaseAccountingDraft.SubmittedBy}} IS DISTINCT FROM OLD.{{PurchaseAccountingDraft.SubmittedBy}}
       OR NEW.{{PurchaseAccountingDraft.SubmittedAtUtc}} IS DISTINCT FROM OLD.{{PurchaseAccountingDraft.SubmittedAtUtc}}) THEN
        RAISE EXCEPTION 'the submitter of a purchase mapping draft never changes after the submit';
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Status}} IN (1, 2) AND (NEW.{{PurchaseAccountingDraft.DecidedBy}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.DecidedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a purchase mapping draft that is not decided has no decision';
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Status}} = 5 AND (NEW.{{PurchaseAccountingDraft.DecidedBy}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.DecidedAtUtc}} IS NOT NULL
       OR NEW.{{PurchaseAccountingDraft.DecisionReason}} IS NOT NULL OR (OLD.{{PurchaseAccountingDraft.Status}} = 1 AND (NEW.{{PurchaseAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.SubmittedAtUtc}} IS NOT NULL))) THEN
        RAISE EXCEPTION 'a cancelled purchase mapping draft carries no decision and no submitter it never had';
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Status}} = 1 AND (NEW.{{PurchaseAccountingDraft.SubmittedBy}} IS NOT NULL OR NEW.{{PurchaseAccountingDraft.SubmittedAtUtc}} IS NOT NULL) THEN
        RAISE EXCEPTION 'a purchase mapping draft that was never submitted has no submitter';
    END IF;
    IF OLD.{{PurchaseAccountingDraft.Status}} <> 1 AND (NEW.{{PurchaseAccountingDraft.Note}} IS DISTINCT FROM OLD.{{PurchaseAccountingDraft.Note}}
       OR NEW.{{PurchaseAccountingDraft.LastEditedBy}} <> OLD.{{PurchaseAccountingDraft.LastEditedBy}}
       OR NEW.{{PurchaseAccountingDraft.GrniAccountId}} <> OLD.{{PurchaseAccountingDraft.GrniAccountId}}
       OR NEW.{{PurchaseAccountingDraft.ReturnClearingAccountId}} IS DISTINCT FROM OLD.{{PurchaseAccountingDraft.ReturnClearingAccountId}}
       OR NEW.{{PurchaseAccountingDraft.ChargeClearingAccountId}} IS DISTINCT FROM OLD.{{PurchaseAccountingDraft.ChargeClearingAccountId}}) THEN
        RAISE EXCEPTION 'only a draft purchase mapping is edited';
    END IF;
    IF NEW.{{PurchaseAccountingDraft.Status}} = 3 AND NEW.{{PurchaseAccountingDraft.DecidedBy}} IN (NEW.{{PurchaseAccountingDraft.CreatedBy}}, NEW.{{PurchaseAccountingDraft.LastEditedBy}}, NEW.{{PurchaseAccountingDraft.SubmittedBy}}) THEN
        RAISE EXCEPTION 'the approver of a purchase mapping differs from its creator, last editor and submitter';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseAccountingDraft.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{PurchaseAccountingDraft}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingDraft.FnGuard}}();
CREATE TRIGGER {{PurchaseAccountingDraft.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseAccountingDraft}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseAccountingDraft.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseAccountingDraft}} FROM PUBLIC;

${taxTable("PurchaseAccountingDraftTax", "DraftId", "PurchaseAccountingDraft", "Id")}
-- the tax rows of a draft change only while the draft is a draft AND only in a transaction that also wrote the draft row (its revision and last editor), so the person who changed the rows is always the recorded last editor the approver must differ from
CREATE FUNCTION {{PurchaseAccountingDraftTax.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    did uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'purchase mapping draft tax rows are never emptied as a whole'; END IF;
    did := CASE WHEN TG_OP = 'DELETE' THEN OLD.{{PurchaseAccountingDraftTax.DraftId}} ELSE NEW.{{PurchaseAccountingDraftTax.DraftId}} END;
    SELECT d.{{PurchaseAccountingDraft.Status}} INTO st FROM {{PurchaseAccountingDraft}} d WHERE d.{{PurchaseAccountingDraft.Id}} = did;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tax rows of a purchase mapping draft change only while it is a draft'; END IF;
    -- the draft row (its revision and last editor) must have been inserted or updated in THIS transaction (xmin equals the current transaction id, the precedent of migrations 0022 and 0049; inside a savepoint the xmin is a subtransaction id, so such a write is refused, fail closed)
    IF NOT EXISTS (SELECT 1 FROM {{PurchaseAccountingDraft}} d WHERE d.{{PurchaseAccountingDraft.Id}} = did AND d.xmin::text = (txid_current() & 4294967295)::text) THEN
        RAISE EXCEPTION 'the tax rows of a purchase mapping draft change only in the transaction that wrote its revision and last editor';
    END IF;
    IF TG_OP = 'UPDATE' AND (NEW.{{PurchaseAccountingDraftTax.DraftId}} <> OLD.{{PurchaseAccountingDraftTax.DraftId}} OR NEW.{{PurchaseAccountingDraftTax.TaxId}} <> OLD.{{PurchaseAccountingDraftTax.TaxId}}) THEN
        RAISE EXCEPTION 'a purchase mapping tax row keeps its draft and its tax';
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END;
$$;
CREATE TRIGGER {{PurchaseAccountingDraftTax.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{PurchaseAccountingDraftTax}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingDraftTax.FnGuard}}();
CREATE TRIGGER {{PurchaseAccountingDraftTax.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseAccountingDraftTax}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseAccountingDraftTax.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseAccountingDraftTax}} FROM PUBLIC;

-- the APPROVED versions: append-only; the effective version of the company is its highest version. TxId ties the tax rows to the transaction that wrote the version.
CREATE TABLE {{PurchaseAccountingVersion}} (
    {{PurchaseAccountingVersion.Id}} uuid NOT NULL,
    {{PurchaseAccountingVersion.Version}} integer NOT NULL,
    {{PurchaseAccountingVersion.DraftId}} uuid NOT NULL,
    {{PurchaseAccountingVersion.Note}} text NULL,
${headerCols("PurchaseAccountingVersion", "    ")}
    {{PurchaseAccountingVersion.CreatedBy}} uuid NOT NULL,
    {{PurchaseAccountingVersion.LastEditedBy}} uuid NOT NULL,
    {{PurchaseAccountingVersion.SubmittedBy}} uuid NOT NULL,
    {{PurchaseAccountingVersion.SubmittedAtUtc}} timestamptz NOT NULL,
    {{PurchaseAccountingVersion.ApprovedBy}} uuid NOT NULL,
    {{PurchaseAccountingVersion.ApprovedAtUtc}} timestamptz NOT NULL,
    {{PurchaseAccountingVersion.TaxCount}} integer NOT NULL,
    {{PurchaseAccountingVersion.ContentHash}} char(64) NOT NULL,
    {{PurchaseAccountingVersion.AuditEventId}} uuid NOT NULL,
    {{PurchaseAccountingVersion.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{PurchaseAccountingVersion.Pk}} PRIMARY KEY ({{PurchaseAccountingVersion.Id}}),
    CONSTRAINT {{PurchaseAccountingVersion.FkDraft}} FOREIGN KEY ({{PurchaseAccountingVersion.DraftId}}) REFERENCES {{PurchaseAccountingDraft}} ({{PurchaseAccountingDraft.Id}}),
${headerFks("PurchaseAccountingVersion")}
    CONSTRAINT {{PurchaseAccountingVersion.UqVersion}} UNIQUE ({{PurchaseAccountingVersion.Version}}),
    CONSTRAINT {{PurchaseAccountingVersion.UqDraft}} UNIQUE ({{PurchaseAccountingVersion.DraftId}}),
    CONSTRAINT {{PurchaseAccountingVersion.CkValues}} CHECK (
        {{PurchaseAccountingVersion.Version}} >= 1 AND {{PurchaseAccountingVersion.TaxCount}} >= 0
        AND ({{PurchaseAccountingVersion.Note}} IS NULL OR char_length(btrim({{PurchaseAccountingVersion.Note}})) BETWEEN 1 AND 500)
        AND {{PurchaseAccountingVersion.ApprovedBy}} NOT IN ({{PurchaseAccountingVersion.CreatedBy}}, {{PurchaseAccountingVersion.LastEditedBy}}, {{PurchaseAccountingVersion.SubmittedBy}})
        AND {{PurchaseAccountingVersion.ContentHash}} ~ '^[0-9a-f]{64}$'
        ${headerCheck("PurchaseAccountingVersion")}
    )
);
CREATE FUNCTION {{PurchaseAccountingVersion.FnAppendOnly}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved purchase accounting mapping versions are append-only';
END;
$$;
CREATE TRIGGER {{PurchaseAccountingVersion.TrAppendOnly}} BEFORE UPDATE OR DELETE ON {{PurchaseAccountingVersion}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingVersion.FnAppendOnly}}();
CREATE TRIGGER {{PurchaseAccountingVersion.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseAccountingVersion}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseAccountingVersion.FnAppendOnly}}();

-- BEFORE INSERT: contiguity, the approved draft (content included), the account rules of the three header accounts, the approval audit event. The messages that are codes are mapped by the service.
CREATE FUNCTION {{PurchaseAccountingVersion.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    prev_version integer;
    code text;
    acct uuid;
BEGIN
    IF NEW.{{PurchaseAccountingVersion.TxId}} <> txid_current() THEN RAISE EXCEPTION 'a version carries the id of the transaction that writes it'; END IF;
    SELECT max(v.{{PurchaseAccountingVersion.Version}}) INTO prev_version FROM {{PurchaseAccountingVersion}} v;
    IF NEW.{{PurchaseAccountingVersion.Version}} <> COALESCE(prev_version, 0) + 1 THEN RAISE EXCEPTION 'version_conflict'; END IF;
    IF NOT EXISTS (SELECT 1 FROM {{PurchaseAccountingDraft}} d WHERE d.{{PurchaseAccountingDraft.Id}} = NEW.{{PurchaseAccountingVersion.DraftId}} AND d.{{PurchaseAccountingDraft.Status}} = 3
                   AND d.{{PurchaseAccountingDraft.Note}} IS NOT DISTINCT FROM NEW.{{PurchaseAccountingVersion.Note}}
                   AND d.{{PurchaseAccountingDraft.GrniAccountId}} = NEW.{{PurchaseAccountingVersion.GrniAccountId}}
                   AND d.{{PurchaseAccountingDraft.ReturnClearingAccountId}} IS NOT DISTINCT FROM NEW.{{PurchaseAccountingVersion.ReturnClearingAccountId}}
                   AND d.{{PurchaseAccountingDraft.ChargeClearingAccountId}} IS NOT DISTINCT FROM NEW.{{PurchaseAccountingVersion.ChargeClearingAccountId}}
                   AND d.{{PurchaseAccountingDraft.CreatedBy}} = NEW.{{PurchaseAccountingVersion.CreatedBy}} AND d.{{PurchaseAccountingDraft.LastEditedBy}} = NEW.{{PurchaseAccountingVersion.LastEditedBy}}
                   AND d.{{PurchaseAccountingDraft.SubmittedBy}} = NEW.{{PurchaseAccountingVersion.SubmittedBy}} AND d.{{PurchaseAccountingDraft.SubmittedAtUtc}} = NEW.{{PurchaseAccountingVersion.SubmittedAtUtc}}
                   AND d.{{PurchaseAccountingDraft.DecidedBy}} = NEW.{{PurchaseAccountingVersion.ApprovedBy}} AND d.{{PurchaseAccountingDraft.DecidedAtUtc}} = NEW.{{PurchaseAccountingVersion.ApprovedAtUtc}}) THEN
        RAISE EXCEPTION 'a version is the content of its approved draft';
    END IF;
    FOREACH acct IN ARRAY ARRAY[NEW.{{PurchaseAccountingVersion.GrniAccountId}}, NEW.{{PurchaseAccountingVersion.ReturnClearingAccountId}}, NEW.{{PurchaseAccountingVersion.ChargeClearingAccountId}}] LOOP
        IF acct IS NOT NULL THEN
            code := {{PurchaseAccountingRule.FnAccount}}(acct);
            IF code IS NOT NULL THEN RAISE EXCEPTION '%', code; END IF;
        END IF;
    END LOOP;
    IF NOT EXISTS (SELECT 1 FROM [[BusinessAudit.Table]] a WHERE a.[[BusinessAudit.EventId]] = NEW.{{PurchaseAccountingVersion.AuditEventId}} AND a.[[BusinessAudit.EventType]] = 2323
                   AND a.[[BusinessAudit.SubjectId]] = NEW.{{PurchaseAccountingVersion.Id}}) THEN
        RAISE EXCEPTION 'a version names its approval audit event';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseAccountingVersion.TrGuard}} BEFORE INSERT ON {{PurchaseAccountingVersion}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingVersion.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseAccountingVersion}} FROM PUBLIC;

${taxTable("PurchaseAccountingVersionTax", "VersionId", "PurchaseAccountingVersion", "Id")}
-- append-only
CREATE FUNCTION {{PurchaseAccountingVersionTax.FnAppendOnly}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'approved purchase accounting mapping tax rows are append-only';
END;
$$;
CREATE TRIGGER {{PurchaseAccountingVersionTax.TrAppendOnly}} BEFORE UPDATE OR DELETE ON {{PurchaseAccountingVersionTax}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingVersionTax.FnAppendOnly}}();
CREATE TRIGGER {{PurchaseAccountingVersionTax.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseAccountingVersionTax}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseAccountingVersionTax.FnAppendOnly}}();

-- BEFORE INSERT of a tax row: only in the transaction that wrote its version; the tax definition is active; the input tax account passes the account rules and differs from the three header accounts. The messages that are codes are mapped by the service.
CREATE FUNCTION {{PurchaseAccountingVersionTax.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    code text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM {{PurchaseAccountingVersion}} v WHERE v.{{PurchaseAccountingVersion.Id}} = NEW.{{PurchaseAccountingVersionTax.VersionId}} AND v.{{PurchaseAccountingVersion.TxId}} = txid_current()) THEN
        RAISE EXCEPTION 'version tax rows are written only in the transaction that wrote their version';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM [[TaxDefinition.Table]] t WHERE t.[[TaxDefinition.Id]] = NEW.{{PurchaseAccountingVersionTax.TaxId}} AND t.[[TaxDefinition.IsActive]]) THEN RAISE EXCEPTION 'tax_not_active'; END IF;
    -- the row must be a row of the approved draft of this version (same tax, recoverability and account) and the version must not hold its counted rows already: no row is ever added to a version that was approved without it
    IF NOT EXISTS (SELECT 1 FROM {{PurchaseAccountingVersion}} v JOIN {{PurchaseAccountingDraftTax}} d ON d.{{PurchaseAccountingDraftTax.DraftId}} = v.{{PurchaseAccountingVersion.DraftId}}
                   WHERE v.{{PurchaseAccountingVersion.Id}} = NEW.{{PurchaseAccountingVersionTax.VersionId}} AND d.{{PurchaseAccountingDraftTax.TaxId}} = NEW.{{PurchaseAccountingVersionTax.TaxId}}
                   AND d.{{PurchaseAccountingDraftTax.Recoverability}} = NEW.{{PurchaseAccountingVersionTax.Recoverability}} AND d.{{PurchaseAccountingDraftTax.InputTaxAccountId}} IS NOT DISTINCT FROM NEW.{{PurchaseAccountingVersionTax.InputTaxAccountId}}) THEN
        RAISE EXCEPTION 'a version tax row is a row of its approved draft';
    END IF;
    IF (SELECT count(*) FROM {{PurchaseAccountingVersionTax}} x WHERE x.{{PurchaseAccountingVersionTax.VersionId}} = NEW.{{PurchaseAccountingVersionTax.VersionId}})
       >= (SELECT v.{{PurchaseAccountingVersion.TaxCount}} FROM {{PurchaseAccountingVersion}} v WHERE v.{{PurchaseAccountingVersion.Id}} = NEW.{{PurchaseAccountingVersionTax.VersionId}}) THEN
        RAISE EXCEPTION 'a version holds exactly its counted tax rows';
    END IF;
    IF NEW.{{PurchaseAccountingVersionTax.InputTaxAccountId}} IS NOT NULL THEN
        code := {{PurchaseAccountingRule.FnAccount}}(NEW.{{PurchaseAccountingVersionTax.InputTaxAccountId}});
        IF code IS NOT NULL THEN RAISE EXCEPTION '%', code; END IF;
        IF EXISTS (SELECT 1 FROM {{PurchaseAccountingVersion}} v WHERE v.{{PurchaseAccountingVersion.Id}} = NEW.{{PurchaseAccountingVersionTax.VersionId}}
                   AND NEW.{{PurchaseAccountingVersionTax.InputTaxAccountId}} IN (v.{{PurchaseAccountingVersion.GrniAccountId}}, v.{{PurchaseAccountingVersion.ReturnClearingAccountId}}, v.{{PurchaseAccountingVersion.ChargeClearingAccountId}})) THEN
            RAISE EXCEPTION 'accounts_must_differ';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseAccountingVersionTax.TrGuard}} BEFORE INSERT ON {{PurchaseAccountingVersionTax}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingVersionTax.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseAccountingVersionTax}} FROM PUBLIC;

-- at COMMIT (DEFERRED): a version carries exactly its counted tax rows, they are exactly the tax rows of its approved draft, and the stored hash is the hash of the content
CREATE FUNCTION {{PurchaseAccountingVersion.FnCommit}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cnt integer;
    text_taxes text;
BEGIN
    SELECT count(*) INTO cnt FROM {{PurchaseAccountingVersionTax}} t WHERE t.{{PurchaseAccountingVersionTax.VersionId}} = NEW.{{PurchaseAccountingVersion.Id}};
    IF cnt <> NEW.{{PurchaseAccountingVersion.TaxCount}} THEN RAISE EXCEPTION 'a version carries exactly its counted tax rows'; END IF;
    IF EXISTS ((SELECT ${taxCols("PurchaseAccountingVersionTax", "l")} FROM {{PurchaseAccountingVersionTax}} l WHERE l.{{PurchaseAccountingVersionTax.VersionId}} = NEW.{{PurchaseAccountingVersion.Id}}
                EXCEPT SELECT ${taxCols("PurchaseAccountingDraftTax", "d")} FROM {{PurchaseAccountingDraftTax}} d WHERE d.{{PurchaseAccountingDraftTax.DraftId}} = NEW.{{PurchaseAccountingVersion.DraftId}})
               UNION ALL
               (SELECT ${taxCols("PurchaseAccountingDraftTax", "d")} FROM {{PurchaseAccountingDraftTax}} d WHERE d.{{PurchaseAccountingDraftTax.DraftId}} = NEW.{{PurchaseAccountingVersion.DraftId}}
                EXCEPT SELECT ${taxCols("PurchaseAccountingVersionTax", "l")} FROM {{PurchaseAccountingVersionTax}} l WHERE l.{{PurchaseAccountingVersionTax.VersionId}} = NEW.{{PurchaseAccountingVersion.Id}})) THEN
        RAISE EXCEPTION 'the tax rows of a version are the tax rows of its approved draft';
    END IF;
    SELECT COALESCE(string_agg(l.{{PurchaseAccountingVersionTax.TaxId}}::text || ',' || l.{{PurchaseAccountingVersionTax.Recoverability}}::text || ',' || COALESCE(l.{{PurchaseAccountingVersionTax.InputTaxAccountId}}::text, '-'),
                      ';' ORDER BY l.{{PurchaseAccountingVersionTax.TaxId}}::text COLLATE "C"), '') INTO text_taxes
      FROM {{PurchaseAccountingVersionTax}} l WHERE l.{{PurchaseAccountingVersionTax.VersionId}} = NEW.{{PurchaseAccountingVersion.Id}};
    IF NEW.{{PurchaseAccountingVersion.ContentHash}} <> encode(sha256(convert_to(
         NEW.{{PurchaseAccountingVersion.Version}}::text || '|' || COALESCE(octet_length(convert_to(NEW.{{PurchaseAccountingVersion.Note}}, 'UTF8'))::text || ':' || NEW.{{PurchaseAccountingVersion.Note}}, '-') || '|'
         || NEW.{{PurchaseAccountingVersion.GrniAccountId}}::text || ',' || COALESCE(NEW.{{PurchaseAccountingVersion.ReturnClearingAccountId}}::text, '-') || ',' || COALESCE(NEW.{{PurchaseAccountingVersion.ChargeClearingAccountId}}::text, '-')
         || '|' || text_taxes, 'UTF8')), 'hex') THEN
        RAISE EXCEPTION 'the content hash of a version is the hash of its content';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{PurchaseAccountingVersion.TrCommit}} AFTER INSERT ON {{PurchaseAccountingVersion}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{PurchaseAccountingVersion.FnCommit}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.purchase-accounting-mapping.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0066-purchase-accounting-mapping.cjs for the company migration of the purchase accounting mapping (Phase 3.15 S4a, D-313 Q-P1 A). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// Each entity names a new table (or the rule function) together with its columns, constraints, indexes, functions and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> PurchaseAccountingMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated purchase-accounting-mapping schema differs from the committed files"); process.exit(1); }
  console.log("purchase-accounting-mapping schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
