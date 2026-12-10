#!/usr/bin/env node
// Deterministic generator for company migration 0065 (Phase 3.14 slice S3b: cash transfer approval, official number, journal entry link and voiding, INERT behind the D-214 review gate; decisions D-157, D-212, D-213, D-214, D-259, D-522;
// number 0065, allocated in docs/INTEGRATION-STATUS.md; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CashTransferApproval.Number}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.cash-transfer-approval.v1:" + token)
// (same rules as tools/schema/company-0062-tracking-ack.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the committed generated
// dictionaries, never re-derived.
// Usage:  node tools/schema/company-0065-cash-transfer-approval.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0065";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_cash_transfer_approval.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.CashTransferApproval.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.CashBank.cs"), ...parseDictionary("CompanySchema.CashVouchers.cs"), ...parseDictionary("CompanySchema.CashTransfers.cs"), ...parseDictionary("CompanySchema.CashVoucherApproval.cs"), ...parseDictionary("CompanySchema.LedgerJournal.cs"), ...parseDictionary("CompanySchema.Fiscal.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template): like the 0044 to 0063 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE
// and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). No dynamic SQL is used. This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: cash transfer APPROVAL, official number, journal entry link and voiding (Phase 3.14 slice S3b; decisions D-157, D-211, D-212, D-213, D-214, D-259, D-522), INERT behind the D-214 review gate.
-- Forward-only and ADDITIVE: two new tables with their guards and new guard functions and triggers on the journal entry table and the journal line table. NO existing function, trigger, constraint, table, column or row is replaced,
-- dropped or modified (the guards of migrations 0041 and 0064 stay byte-identical, so the status machine of a transfer is still draft, submitted, cancelled: approval is recorded in its OWN append-only table and is DERIVED, the
-- transfer row never moves); nothing is seeded or backfilled. The D-214 review table and the gate function of migration 0064 are REUSED (one gate for all cash and bank posting); this migration creates no review table and no way to write one.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-${MIGRATION}-cash-transfer-approval.cjs (logical dictionary: CompanySchema.CashTransferApproval.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.14.md sections 5b and 6): the approval of a SUBMITTED cash transfer by an independent approver, bound to the exact revision, the official number allocated at that moment, and the ONE two-sided journal
-- entry the transfer ever owns (source key cashtransfer:<transfer id>: debit the target account's ledger account, credit the source account's), created in the same transaction. The privileged voiding action ("reverse") is recorded
-- in its own append-only row. The accounting state is DERIVED from these rows and the journal entry status; nothing stores it.
--
-- THE D-214 GATE (fail closed, enforced by PostgreSQL for EVERY writer): no approval row can be written until BOTH an independent accounting review and an independent security review are recorded in the review table of
-- migration 0064 (the runtime role holds SELECT ONLY there; no code path of any slice writes a row). A company has NO review rows until the operator records them, so posting is DISABLED everywhere.
--
-- Invariants enforced by PostgreSQL:
--   * an approval is written only when the gate is open, for a SUBMITTED transfer whose current revision is the approved one, by a user who is neither the creator, the last editor nor the submitter, with the account rules re-checked,
--     and for a journal entry that is a DRAFT carrying the key cashtransfer:<id>, the transfer's branch and date, a base total equal to the amount and EXACTLY two lines (a debit of the amount on the target account's ledger
--     account and a credit of the amount on the source account's); an approval row is never changed or removed, one per transfer, one per entry, one per official number;
--   * once approved a transfer row cannot change at all (no cancellation, no edit): its status stays submitted and the approval row is what makes it final;
--   * a void row (kind 1: the pending draft entry was cancelled with the transfer; kind 2: the posted entry was reversed) is written once per approved transfer, with a reason, and keeps the approval and the number;
--     its coherence with the journal is checked when the transaction commits;
--   * the journal entry of a transfer can be neither cancelled nor edited except through the void row, its lines are never changed, a reversal of it exists only through a kind 2 void row and is never cancelled, and no entry
--     under the key cashtransfer:<id> exists without its approval row when the transaction commits (so a transfer has AT MOST ONE entry over its whole life).

CREATE TABLE {{CashTransferApproval}} (
    {{CashTransferApproval.TransferId}} uuid NOT NULL,
    {{CashTransferApproval.TransferRevision}} bigint NOT NULL,   -- the revision the approver saw and approved
    {{CashTransferApproval.ApprovedBy}} uuid NOT NULL,
    {{CashTransferApproval.ApprovedAtUtc}} timestamptz NOT NULL,
    {{CashTransferApproval.OfficialNumber}} varchar(64) NOT NULL,
    {{CashTransferApproval.FiscalYearId}} uuid NOT NULL,
    {{CashTransferApproval.JournalEntryId}} uuid NOT NULL,
    {{CashTransferApproval.Amount}} numeric(20,4) NOT NULL,
    CONSTRAINT {{CashTransferApproval.Pk}} PRIMARY KEY ({{CashTransferApproval.TransferId}}),
    CONSTRAINT {{CashTransferApproval.FkTransfer}} FOREIGN KEY ({{CashTransferApproval.TransferId}}) REFERENCES [[CashTransfer.Table]] ([[CashTransfer.Id]]),
    CONSTRAINT {{CashTransferApproval.FkYear}} FOREIGN KEY ({{CashTransferApproval.FiscalYearId}}) REFERENCES [[FiscalYear.Table]] ([[FiscalYear.Id]]),
    CONSTRAINT {{CashTransferApproval.FkEntry}} FOREIGN KEY ({{CashTransferApproval.JournalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{CashTransferApproval.CkValues}} CHECK ({{CashTransferApproval.TransferRevision}} > 0 AND {{CashTransferApproval.Amount}} > 0 AND {{CashTransferApproval.OfficialNumber}} = btrim({{CashTransferApproval.OfficialNumber}}) AND char_length({{CashTransferApproval.OfficialNumber}}) >= 1)
);
CREATE UNIQUE INDEX {{CashTransferApproval.UqEntry}} ON {{CashTransferApproval}} ({{CashTransferApproval.JournalEntryId}});
CREATE UNIQUE INDEX {{CashTransferApproval.UqNumber}} ON {{CashTransferApproval}} ({{CashTransferApproval.OfficialNumber}});

CREATE FUNCTION {{CashTransferApproval.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    t record;
    j record;
    gl_from uuid;
    gl_to uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash transfer approvals are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer approvals are append-only'; END IF;
    IF NOT [[CashPostingReview.FnOpen]]() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;
    -- the share lock conflicts with a concurrent cancellation of the transfer: an approval never commits beside it
    SELECT d.[[CashTransfer.Status]] AS status, d.[[CashTransfer.Revision]] AS revision, d.[[CashTransfer.FromAccountId]] AS from_account, d.[[CashTransfer.ToAccountId]] AS to_account, d.[[CashTransfer.BranchId]] AS branch,
           d.[[CashTransfer.Currency]] AS ccy, d.[[CashTransfer.TransferDate]] AS tdate, d.[[CashTransfer.Amount]] AS amount, d.[[CashTransfer.CreatedBy]] AS created_by, d.[[CashTransfer.UpdatedBy]] AS updated_by,
           d.[[CashTransfer.SubmittedBy]] AS submitted_by
      INTO t FROM [[CashTransfer.Table]] d WHERE d.[[CashTransfer.Id]] = NEW.{{CashTransferApproval.TransferId}} FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_transfer_not_found'; END IF;
    IF t.status <> 2 THEN RAISE EXCEPTION 'cash_transfer_not_submitted'; END IF;
    IF t.revision <> NEW.{{CashTransferApproval.TransferRevision}} THEN RAISE EXCEPTION 'cash_transfer_revision_mismatch'; END IF;
    IF t.submitted_by IS NULL OR NEW.{{CashTransferApproval.ApprovedBy}} IN (t.created_by, t.updated_by, t.submitted_by) THEN RAISE EXCEPTION 'cash_transfer_approver_not_independent'; END IF;
    IF NEW.{{CashTransferApproval.Amount}} <> t.amount THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    -- the account rules of a draft are checked again (an account can change after submission)
    PERFORM [[CashTransfer.FnAccounts]](t.from_account, t.to_account, t.branch, t.ccy);
    SELECT c.[[CashAccount.AccountId]] INTO gl_from FROM [[CashAccount.Table]] c WHERE c.[[CashAccount.Id]] = t.from_account;
    SELECT c.[[CashAccount.AccountId]] INTO gl_to FROM [[CashAccount.Table]] c WHERE c.[[CashAccount.Id]] = t.to_account;
    IF gl_from IS NULL OR gl_to IS NULL OR gl_from = gl_to THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    -- the journal entry: a draft ordinary entry with the transfer's key, branch and date and a base total equal to the amount
    SELECT e.[[JournalEntry.Status]] AS status, e.[[JournalEntry.SourceKey]] AS key, e.[[JournalEntry.Branch]] AS branch, e.[[JournalEntry.Date]] AS edate, e.[[JournalEntry.BaseTotal]] AS base_total, e.[[JournalEntry.Type]] AS etype
      INTO j FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = NEW.{{CashTransferApproval.JournalEntryId}};
    IF NOT FOUND OR j.key IS DISTINCT FROM 'cashtransfer:' || NEW.{{CashTransferApproval.TransferId}}::text OR j.status <> 1 OR j.etype <> 1 OR j.branch IS DISTINCT FROM t.branch OR j.edate IS DISTINCT FROM t.tdate OR j.base_total <> t.amount THEN
        RAISE EXCEPTION 'cash_transfer_entry_mismatch';
    END IF;
    -- the lines: EXACTLY two, the debit of the amount on the target account's ledger account and the credit of the amount on the source account's; nothing else
    IF (SELECT count(*) FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashTransferApproval.JournalEntryId}}) <> 2 THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    IF (SELECT count(*) FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashTransferApproval.JournalEntryId}} AND y.[[JournalLine.Account]] = gl_to AND y.[[JournalLine.BaseDebit]] = t.amount AND y.[[JournalLine.BaseCredit]] = 0) <> 1
       OR (SELECT count(*) FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashTransferApproval.JournalEntryId}} AND y.[[JournalLine.Account]] = gl_from AND y.[[JournalLine.BaseCredit]] = t.amount AND y.[[JournalLine.BaseDebit]] = 0) <> 1 THEN
        RAISE EXCEPTION 'cash_transfer_entry_mismatch';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferApproval.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashTransferApproval}} FOR EACH ROW EXECUTE FUNCTION {{CashTransferApproval.FnGuard}}();
CREATE TRIGGER {{CashTransferApproval.TrTruncate}} BEFORE TRUNCATE ON {{CashTransferApproval}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashTransferApproval.FnGuard}}();
REVOKE ALL ON TABLE {{CashTransferApproval}} FROM PUBLIC;

-- an approved transfer is final: its row cannot change any more (it is never removed either: migration 0041), so it can neither be cancelled nor edited and the approval is never taken back
CREATE FUNCTION {{CashTransferApproval.FnFinal}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.TransferId}} = OLD.[[CashTransfer.Id]]) THEN RAISE EXCEPTION 'cash_transfer_approved_is_final'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferApproval.TrFinal}} BEFORE UPDATE ON [[CashTransfer.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashTransferApproval.FnFinal}}();

CREATE TABLE {{CashTransferVoid}} (
    {{CashTransferVoid.TransferId}} uuid NOT NULL,
    {{CashTransferVoid.Kind}} smallint NOT NULL,   -- 1 voided (the pending draft entry was cancelled), 2 reversed (the posted entry was reversed by a reversal entry)
    {{CashTransferVoid.Reason}} varchar(500) NOT NULL,
    {{CashTransferVoid.ActorId}} uuid NOT NULL,
    {{CashTransferVoid.AtUtc}} timestamptz NOT NULL,
    {{CashTransferVoid.ReversalEntryId}} uuid NULL,
    CONSTRAINT {{CashTransferVoid.Pk}} PRIMARY KEY ({{CashTransferVoid.TransferId}}),
    CONSTRAINT {{CashTransferVoid.FkApproval}} FOREIGN KEY ({{CashTransferVoid.TransferId}}) REFERENCES {{CashTransferApproval}} ({{CashTransferApproval.TransferId}}),
    CONSTRAINT {{CashTransferVoid.FkReversal}} FOREIGN KEY ({{CashTransferVoid.ReversalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{CashTransferVoid.CkValues}} CHECK ((({{CashTransferVoid.Kind}} = 1 AND {{CashTransferVoid.ReversalEntryId}} IS NULL) OR ({{CashTransferVoid.Kind}} = 2 AND {{CashTransferVoid.ReversalEntryId}} IS NOT NULL))
        AND {{CashTransferVoid.Reason}} ~ '[^[:space:]]')
);
CREATE UNIQUE INDEX {{CashTransferVoid.UqReversal}} ON {{CashTransferVoid}} ({{CashTransferVoid.ReversalEntryId}});

CREATE FUNCTION {{CashTransferVoid.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
    s smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash transfer voids are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer voids are append-only'; END IF;
    SELECT a.{{CashTransferApproval.JournalEntryId}} INTO entry_id FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.TransferId}} = NEW.{{CashTransferVoid.TransferId}};
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_transfer_not_approved'; END IF;
    -- the share lock conflicts with a concurrent posting or cancellation of the entry: the status read here is final for this transaction
    SELECT e.[[JournalEntry.Status]] INTO s FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id FOR SHARE;
    IF NEW.{{CashTransferVoid.Kind}} = 1 AND s NOT IN (1, 2, 3) THEN RAISE EXCEPTION 'cash_transfer_entry_not_pending'; END IF;
    IF NEW.{{CashTransferVoid.Kind}} = 2 AND s <> 4 THEN RAISE EXCEPTION 'cash_transfer_entry_not_posted'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferVoid.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashTransferVoid}} FOR EACH ROW EXECUTE FUNCTION {{CashTransferVoid.FnGuard}}();
CREATE TRIGGER {{CashTransferVoid.TrTruncate}} BEFORE TRUNCATE ON {{CashTransferVoid}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashTransferVoid.FnGuard}}();
REVOKE ALL ON TABLE {{CashTransferVoid}} FROM PUBLIC;

-- when the transaction commits a void row is coherent with the journal: kind 1 has its entry cancelled, kind 2 names a reversal entry of that entry that is not cancelled
CREATE FUNCTION {{CashTransferVoid.FnCoherent}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
BEGIN
    SELECT a.{{CashTransferApproval.JournalEntryId}} INTO entry_id FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.TransferId}} = NEW.{{CashTransferVoid.TransferId}};
    IF NEW.{{CashTransferVoid.Kind}} = 1 AND NOT EXISTS (SELECT 1 FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id AND e.[[JournalEntry.Status]] = 6) THEN RAISE EXCEPTION 'cash_transfer_void_incoherent'; END IF;
    IF NEW.{{CashTransferVoid.Kind}} = 2 AND NOT EXISTS (SELECT 1 FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = NEW.{{CashTransferVoid.ReversalEntryId}} AND e.[[JournalEntry.Type]] = 2
          AND e.[[JournalEntry.Reverses]] = entry_id AND e.[[JournalEntry.Status]] <> 6) THEN RAISE EXCEPTION 'cash_transfer_void_incoherent'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CashTransferVoid.TrCoherent}} AFTER INSERT ON {{CashTransferVoid}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CashTransferVoid.FnCoherent}}();

-- the journal entry of a transfer (and the reversal entry of such an entry) is changed only through the transfer: no edit of its header, no cancellation without the kind 1 void row, a reversal entry is never cancelled
CREATE FUNCTION {{CashTransferEntryGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    owned boolean;
BEGIN
    IF OLD.[[JournalEntry.SourceKey]] IS NOT NULL AND left(OLD.[[JournalEntry.SourceKey]], 13) = 'cashtransfer:' THEN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
        IF NEW.[[JournalEntry.SourceKey]] IS DISTINCT FROM OLD.[[JournalEntry.SourceKey]] OR NEW.[[JournalEntry.Source]] IS DISTINCT FROM OLD.[[JournalEntry.Source]] OR NEW.[[JournalEntry.Date]] IS DISTINCT FROM OLD.[[JournalEntry.Date]]
           OR NEW.[[JournalEntry.Branch]] IS DISTINCT FROM OLD.[[JournalEntry.Branch]] OR NEW.[[JournalEntry.BaseTotal]] IS DISTINCT FROM OLD.[[JournalEntry.BaseTotal]] OR NEW.[[JournalEntry.Desc]] IS DISTINCT FROM OLD.[[JournalEntry.Desc]]
           OR NEW.[[JournalEntry.Type]] IS DISTINCT FROM OLD.[[JournalEntry.Type]] THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
        IF NEW.[[JournalEntry.Status]] = 6 AND OLD.[[JournalEntry.Status]] <> 6
           AND NOT EXISTS (SELECT 1 FROM {{CashTransferApproval}} a JOIN {{CashTransferVoid}} d ON d.{{CashTransferVoid.TransferId}} = a.{{CashTransferApproval.TransferId}} WHERE a.{{CashTransferApproval.JournalEntryId}} = OLD.[[JournalEntry.Id]] AND d.{{CashTransferVoid.Kind}} = 1) THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
        RETURN NEW;
    END IF;
    IF OLD.[[JournalEntry.Type]] = 2 AND OLD.[[JournalEntry.Reverses]] IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.JournalEntryId}} = OLD.[[JournalEntry.Reverses]]) INTO owned;
        IF owned THEN
            IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
            IF NEW.[[JournalEntry.Status]] = 6 OR NEW.[[JournalEntry.Date]] IS DISTINCT FROM OLD.[[JournalEntry.Date]] OR NEW.[[JournalEntry.Reverses]] IS DISTINCT FROM OLD.[[JournalEntry.Reverses]]
               OR NEW.[[JournalEntry.BaseTotal]] IS DISTINCT FROM OLD.[[JournalEntry.BaseTotal]] OR NEW.[[JournalEntry.Desc]] IS DISTINCT FROM OLD.[[JournalEntry.Desc]] THEN
                RAISE EXCEPTION 'cash_transfer_entry_protected';
            END IF;
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;   -- a BEFORE DELETE trigger that returns NULL silently cancels the delete (and would hide the refusal of the older guard)
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferEntryGuard.TrRow}} BEFORE UPDATE OR DELETE ON [[JournalEntry.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashTransferEntryGuard.FnGuard}}();

-- when the transaction commits: an entry under a transfer key has its approval row (so one entry per transfer, ever), and a reversal entry of a transfer's entry has its kind 2 void row
CREATE FUNCTION {{CashTransferEntryGuard.FnOwned}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.[[JournalEntry.SourceKey]] IS NOT NULL AND left(NEW.[[JournalEntry.SourceKey]], 13) = 'cashtransfer:' THEN
        IF NOT EXISTS (SELECT 1 FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.JournalEntryId}} = NEW.[[JournalEntry.Id]] AND 'cashtransfer:' || a.{{CashTransferApproval.TransferId}}::text = NEW.[[JournalEntry.SourceKey]]) THEN
            RAISE EXCEPTION 'cash_transfer_entry_without_approval';
        END IF;
    ELSIF NEW.[[JournalEntry.Type]] = 2 AND NEW.[[JournalEntry.Reverses]] IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.JournalEntryId}} = NEW.[[JournalEntry.Reverses]])
           AND NOT EXISTS (SELECT 1 FROM {{CashTransferVoid}} d WHERE d.{{CashTransferVoid.ReversalEntryId}} = NEW.[[JournalEntry.Id]] AND d.{{CashTransferVoid.Kind}} = 2) THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CashTransferEntryGuard.TrOwned}} AFTER INSERT ON [[JournalEntry.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CashTransferEntryGuard.FnOwned}}();

-- the lines of a transfer's entry are never changed, removed or ADDED once the approval row exists (an edit of a draft entry rewrites its lines: refused here as well as in the service). The cash account row share lock that
-- every journal line insert takes (migration 0064) already couples a line on a cash account's ledger account to the D-213 funds check, so this migration adds no lock of its own.
CREATE FUNCTION {{CashTransferEntryGuard.FnLine}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    k varchar;
    entry_id uuid;
BEGIN
    IF TG_OP = 'INSERT' THEN
        entry_id := NEW.[[JournalLine.Entry]];
        SELECT e.[[JournalEntry.SourceKey]] INTO k FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id;
        IF k IS NOT NULL AND left(k, 13) = 'cashtransfer:' AND EXISTS (SELECT 1 FROM {{CashTransferApproval}} a WHERE a.{{CashTransferApproval.JournalEntryId}} = entry_id) THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
        RETURN NEW;
    END IF;
    SELECT e.[[JournalEntry.SourceKey]] INTO k FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = OLD.[[JournalLine.Entry]];
    IF k IS NOT NULL AND left(k, 13) = 'cashtransfer:' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferEntryGuard.TrLine}} BEFORE INSERT OR UPDATE OR DELETE ON [[JournalLine.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashTransferEntryGuard.FnLine}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.cash-transfer-approval.v1:" + token).digest("hex").slice(0, 8);

// Collision scan: every physical name used by an EARLIER migration (the numbered SQL files of both databases). Migrations of the same or a later number are NOT scanned.
function existingNames() {
  const names = new Set();
  const scan = (dir, company) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p, company); continue; }
      if (p === outSql || !/\.sql$/.test(e.name)) continue;
      const num = /^(\d{4})_/.exec(e.name);
      if (company && num && num[1] >= MIGRATION) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase"), true); scan(path.join(infra, "SystemDatabase"), false);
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-" + MIGRATION + "-cash-transfer-approval.cjs for company migration " + MIGRATION + " (Phase 3.14 slice S3b, cash transfer approval, inert behind D-214). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// CashTransferApproval and CashTransferVoid name the new tables with their columns, constraints, indexes, functions and triggers; CashTransferEntryGuard names the functions and triggers this migration adds to the journal entry and journal line tables.\n" + "public static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> CashTransferApprovalMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated cash-transfer-approval schema differs from the committed files"); process.exit(1); }
  console.log("cash-transfer-approval schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
