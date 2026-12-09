#!/usr/bin/env node
// Deterministic generator for company migration 0064 (Phase 3.14 slice S2b: cash voucher approval, official number, journal entry link and voiding, INERT behind the D-214 review gate; decisions D-157, D-212, D-213, D-214, D-259, D-522;
// number 0064, allocated in docs/INTEGRATION-STATUS.md; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CashVoucherApproval.Number}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.cash-voucher-approval.v1:" + token)
// (same rules as tools/schema/company-0062-tracking-ack.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the committed generated
// dictionaries, never re-derived.
// Usage:  node tools/schema/company-0064-cash-voucher-approval.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0064";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_cash_voucher_approval.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.CashVoucherApproval.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.CashBank.cs"), ...parseDictionary("CompanySchema.CashVouchers.cs"), ...parseDictionary("CompanySchema.LedgerJournal.cs"), ...parseDictionary("CompanySchema.Fiscal.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template): like the 0044 to 0063 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE
// and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). No dynamic SQL is used. This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: cash voucher APPROVAL, official number, journal entry link and voiding (Phase 3.14 slice S2b; decisions D-157, D-211, D-212, D-213, D-214, D-259, D-522), INERT behind the D-214 review gate.
-- Forward-only and ADDITIVE: three new tables with their guards, new guard functions and triggers on the journal entry table, the journal line table and the cash account master. NO existing function, trigger, constraint,
-- table, column or row is replaced, dropped or modified (the guards of migrations 0040 and 0041 stay byte-identical, so the status machine of a voucher is still draft, submitted, cancelled: approval is recorded in its OWN
-- append-only table and is DERIVED, the voucher row never moves); nothing is seeded or backfilled.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-${MIGRATION}-cash-voucher-approval.cjs (logical dictionary: CompanySchema.CashVoucherApproval.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.14.md sections 5a, 6 and 8): the approval of a SUBMITTED cash voucher by an independent approver, bound to the exact revision, the official number allocated at that moment, and the ONE journal entry the
-- voucher ever owns (source key cashvoucher:<voucher id>), created in the same transaction. The privileged voiding action ("reverse") is recorded in its own append-only row. The accounting state is DERIVED from these rows and
-- the journal entry status; nothing stores it.
--
-- THE D-214 GATE (fail closed, enforced by PostgreSQL for EVERY writer): no approval row can be written until BOTH an independent accounting review and an independent security review are recorded in the review table. The runtime
-- role holds SELECT ONLY on the review table (the gate function reads it with invoker rights; it can never write, change or remove a row: the rows are written on the owner connection by an offline administrative command); a company has NO review rows until the operator records them, so posting is DISABLED everywhere.
--
-- Invariants enforced by PostgreSQL:
--   * a review row (kind 1 accounting, kind 2 security) is written once and never changed; its time is assigned by the guard;
--   * an approval is written only when the gate is open, for a SUBMITTED voucher whose current revision is the approved one, by a user who is neither the creator, the last editor nor the submitter, with account and counter
--     account rules re-checked, and for a journal entry that is a DRAFT carrying the key cashvoucher:<id>, the voucher's branch and date, and exactly the lines of the voucher (the cash line on the account's ledger account on the
--     side its kind implies, one counter line per voucher line on the opposite side); an approval row is never changed or removed, one per voucher, one per entry, one per official number;
--   * once approved a voucher row cannot change at all (no cancellation, no edit): its status stays submitted and the approval row is what makes it final;
--   * a void row (kind 1: the pending draft entry was cancelled with the voucher; kind 2: the posted entry was reversed) is written once per approved voucher, with a reason, and keeps the approval and the number;
--     its coherence with the journal is checked when the transaction commits;
--   * the journal entry of a voucher can be neither cancelled nor edited except through the void row, its lines are never changed, a reversal of it exists only through a kind 2 void row and is never cancelled, and no entry
--     under the key cashvoucher:<id> exists without its approval row when the transaction commits (so a voucher has AT MOST ONE entry over its whole life);
--   * (D-259) a cash or bank account is not deactivated while its ledger account has a non-zero posted balance or any pending journal line. The existing rule of migration 0040 (no deactivation while a voucher is not cancelled) stays.

CREATE TABLE {{CashPostingReview}} (
    {{CashPostingReview.Kind}} smallint NOT NULL,   -- 1 independent accounting review, 2 independent security review
    {{CashPostingReview.Reference}} varchar(200) NOT NULL,   -- where the recorded review is kept (for example a review record path); never a secret
    {{CashPostingReview.RecordedBy}} varchar(200) NOT NULL,
    {{CashPostingReview.RecordedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{CashPostingReview.Pk}} PRIMARY KEY ({{CashPostingReview.Kind}}),
    CONSTRAINT {{CashPostingReview.CkValues}} CHECK ({{CashPostingReview.Kind}} IN (1, 2)
        AND {{CashPostingReview.Reference}} = btrim({{CashPostingReview.Reference}}) AND char_length({{CashPostingReview.Reference}}) >= 1
        AND {{CashPostingReview.RecordedBy}} = btrim({{CashPostingReview.RecordedBy}}) AND char_length({{CashPostingReview.RecordedBy}}) >= 1)
);
CREATE FUNCTION {{CashPostingReview.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash posting reviews are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the cash posting reviews are append-only'; END IF;
    NEW.{{CashPostingReview.RecordedAtUtc}} := clock_timestamp();
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashPostingReview.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashPostingReview}} FOR EACH ROW EXECUTE FUNCTION {{CashPostingReview.FnGuard}}();
CREATE TRIGGER {{CashPostingReview.TrTruncate}} BEFORE TRUNCATE ON {{CashPostingReview}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashPostingReview.FnGuard}}();
REVOKE ALL ON TABLE {{CashPostingReview}} FROM PUBLIC;

-- the gate: open only when BOTH reviews are recorded
CREATE FUNCTION {{CashPostingReview.FnOpen}}() RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    RETURN (SELECT count(*) FROM {{CashPostingReview}} r WHERE r.{{CashPostingReview.Kind}} IN (1, 2)) = 2;
END;
$$;

CREATE TABLE {{CashVoucherApproval}} (
    {{CashVoucherApproval.VoucherId}} uuid NOT NULL,
    {{CashVoucherApproval.VoucherRevision}} bigint NOT NULL,   -- the revision the approver saw and approved
    {{CashVoucherApproval.ApprovedBy}} uuid NOT NULL,
    {{CashVoucherApproval.ApprovedAtUtc}} timestamptz NOT NULL,
    {{CashVoucherApproval.OfficialNumber}} varchar(64) NOT NULL,
    {{CashVoucherApproval.FiscalYearId}} uuid NOT NULL,
    {{CashVoucherApproval.JournalEntryId}} uuid NOT NULL,
    {{CashVoucherApproval.Total}} numeric(20,4) NOT NULL,
    CONSTRAINT {{CashVoucherApproval.Pk}} PRIMARY KEY ({{CashVoucherApproval.VoucherId}}),
    CONSTRAINT {{CashVoucherApproval.FkVoucher}} FOREIGN KEY ({{CashVoucherApproval.VoucherId}}) REFERENCES [[CashVoucher.Table]] ([[CashVoucher.Id]]),
    CONSTRAINT {{CashVoucherApproval.FkYear}} FOREIGN KEY ({{CashVoucherApproval.FiscalYearId}}) REFERENCES [[FiscalYear.Table]] ([[FiscalYear.Id]]),
    CONSTRAINT {{CashVoucherApproval.FkEntry}} FOREIGN KEY ({{CashVoucherApproval.JournalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{CashVoucherApproval.CkValues}} CHECK ({{CashVoucherApproval.VoucherRevision}} > 0 AND {{CashVoucherApproval.Total}} > 0 AND {{CashVoucherApproval.OfficialNumber}} = btrim({{CashVoucherApproval.OfficialNumber}}) AND char_length({{CashVoucherApproval.OfficialNumber}}) >= 1)
);
CREATE UNIQUE INDEX {{CashVoucherApproval.UqEntry}} ON {{CashVoucherApproval}} ({{CashVoucherApproval.JournalEntryId}});
CREATE UNIQUE INDEX {{CashVoucherApproval.UqNumber}} ON {{CashVoucherApproval}} ({{CashVoucherApproval.OfficialNumber}});

CREATE FUNCTION {{CashVoucherApproval.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v record;
    j record;
    l record;
    gl uuid;
    v_total numeric;
    v_lines integer;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash voucher approvals are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash voucher approvals are append-only'; END IF;
    IF NOT {{CashPostingReview.FnOpen}}() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;
    -- the share lock conflicts with a concurrent cancellation of the voucher: an approval never commits beside it
    SELECT d.[[CashVoucher.Status]] AS status, d.[[CashVoucher.Revision]] AS revision, d.[[CashVoucher.Kind]] AS kind, d.[[CashVoucher.CashAccountId]] AS account, d.[[CashVoucher.BranchId]] AS branch, d.[[CashVoucher.Currency]] AS ccy,
           d.[[CashVoucher.VoucherDate]] AS vdate, d.[[CashVoucher.CreatedBy]] AS created_by, d.[[CashVoucher.UpdatedBy]] AS updated_by, d.[[CashVoucher.SubmittedBy]] AS submitted_by, d.[[CashVoucher.LinesRevision]] AS lrev
      INTO v FROM [[CashVoucher.Table]] d WHERE d.[[CashVoucher.Id]] = NEW.{{CashVoucherApproval.VoucherId}} FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_voucher_not_found'; END IF;
    IF v.status <> 2 THEN RAISE EXCEPTION 'cash_voucher_not_submitted'; END IF;
    IF v.revision <> NEW.{{CashVoucherApproval.VoucherRevision}} THEN RAISE EXCEPTION 'cash_voucher_revision_mismatch'; END IF;
    IF v.submitted_by IS NULL OR NEW.{{CashVoucherApproval.ApprovedBy}} IN (v.created_by, v.updated_by, v.submitted_by) THEN RAISE EXCEPTION 'cash_voucher_approver_not_independent'; END IF;
    -- the account and counter account rules of a draft are checked again (an account can change after submission)
    PERFORM [[CashVoucher.FnAccount]](v.account, v.branch, v.ccy);
    FOR l IN SELECT x.[[CashVoucherLine.AccountId]] AS account FROM [[CashVoucherLine.Table]] x WHERE x.[[CashVoucherLine.VoucherId]] = NEW.{{CashVoucherApproval.VoucherId}} AND x.[[CashVoucherLine.Revision]] = v.lrev LOOP
        PERFORM [[CashVoucherLine.FnCounter]](l.account);
    END LOOP;
    SELECT COALESCE(sum(x.[[CashVoucherLine.Amount]]), 0), count(*) INTO v_total, v_lines FROM [[CashVoucherLine.Table]] x WHERE x.[[CashVoucherLine.VoucherId]] = NEW.{{CashVoucherApproval.VoucherId}} AND x.[[CashVoucherLine.Revision]] = v.lrev;
    IF v_lines = 0 OR NEW.{{CashVoucherApproval.Total}} <> v_total THEN RAISE EXCEPTION 'cash_voucher_entry_mismatch'; END IF;
    SELECT c.[[CashAccount.AccountId]] INTO gl FROM [[CashAccount.Table]] c WHERE c.[[CashAccount.Id]] = v.account;
    -- the journal entry: a draft ordinary entry with the voucher's key, branch and date and a base total equal to the voucher's
    SELECT e.[[JournalEntry.Status]] AS status, e.[[JournalEntry.SourceKey]] AS key, e.[[JournalEntry.Branch]] AS branch, e.[[JournalEntry.Date]] AS edate, e.[[JournalEntry.BaseTotal]] AS base_total, e.[[JournalEntry.Type]] AS etype
      INTO j FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = NEW.{{CashVoucherApproval.JournalEntryId}};
    IF NOT FOUND OR j.key IS DISTINCT FROM 'cashvoucher:' || NEW.{{CashVoucherApproval.VoucherId}}::text OR j.status <> 1 OR j.etype <> 1 OR j.branch IS DISTINCT FROM v.branch OR j.edate IS DISTINCT FROM v.vdate OR j.base_total <> v_total THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    -- the lines: the cash line (one, on the account's ledger account, the side its kind implies), then one line per voucher line on the opposite side; nothing else
    IF (SELECT count(*) FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashVoucherApproval.JournalEntryId}}) <> v_lines + 1 THEN RAISE EXCEPTION 'cash_voucher_entry_mismatch'; END IF;
    IF (SELECT count(*) FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashVoucherApproval.JournalEntryId}} AND y.[[JournalLine.Account]] = gl
          AND ((v.kind = 1 AND y.[[JournalLine.BaseDebit]] = v_total AND y.[[JournalLine.BaseCredit]] = 0) OR (v.kind = 2 AND y.[[JournalLine.BaseCredit]] = v_total AND y.[[JournalLine.BaseDebit]] = 0))) <> 1 THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    IF EXISTS (SELECT 1 FROM [[JournalLine.Table]] y WHERE y.[[JournalLine.Entry]] = NEW.{{CashVoucherApproval.JournalEntryId}} AND y.[[JournalLine.Account]] <> gl
          AND ((v.kind = 1 AND y.[[JournalLine.BaseDebit]] <> 0) OR (v.kind = 2 AND y.[[JournalLine.BaseCredit]] <> 0))) THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    IF EXISTS (
        SELECT 1
          FROM (SELECT x.[[CashVoucherLine.AccountId]] AS account, sum(x.[[CashVoucherLine.Amount]]) AS amount FROM [[CashVoucherLine.Table]] x
                 WHERE x.[[CashVoucherLine.VoucherId]] = NEW.{{CashVoucherApproval.VoucherId}} AND x.[[CashVoucherLine.Revision]] = v.lrev GROUP BY x.[[CashVoucherLine.AccountId]]) q
          FULL JOIN (SELECT y.[[JournalLine.Account]] AS account, sum(CASE WHEN v.kind = 1 THEN y.[[JournalLine.BaseCredit]] ELSE y.[[JournalLine.BaseDebit]] END) AS amount FROM [[JournalLine.Table]] y
                      WHERE y.[[JournalLine.Entry]] = NEW.{{CashVoucherApproval.JournalEntryId}} AND y.[[JournalLine.Account]] <> gl GROUP BY y.[[JournalLine.Account]]) r ON r.account = q.account
         WHERE q.amount IS DISTINCT FROM r.amount) THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherApproval.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashVoucherApproval}} FOR EACH ROW EXECUTE FUNCTION {{CashVoucherApproval.FnGuard}}();
CREATE TRIGGER {{CashVoucherApproval.TrTruncate}} BEFORE TRUNCATE ON {{CashVoucherApproval}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashVoucherApproval.FnGuard}}();
REVOKE ALL ON TABLE {{CashVoucherApproval}} FROM PUBLIC;

-- an approved voucher is final: its row cannot change any more (it is never removed either: migration 0040), so it can neither be cancelled nor edited and the approval is never taken back
CREATE FUNCTION {{CashVoucherApproval.FnFinal}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.VoucherId}} = OLD.[[CashVoucher.Id]]) THEN RAISE EXCEPTION 'cash_voucher_approved_is_final'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherApproval.TrFinal}} BEFORE UPDATE ON [[CashVoucher.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashVoucherApproval.FnFinal}}();

CREATE TABLE {{CashVoucherVoid}} (
    {{CashVoucherVoid.VoucherId}} uuid NOT NULL,
    {{CashVoucherVoid.Kind}} smallint NOT NULL,   -- 1 voided (the pending draft entry was cancelled), 2 reversed (the posted entry was reversed by a reversal entry)
    {{CashVoucherVoid.Reason}} varchar(500) NOT NULL,
    {{CashVoucherVoid.ActorId}} uuid NOT NULL,
    {{CashVoucherVoid.AtUtc}} timestamptz NOT NULL,
    {{CashVoucherVoid.ReversalEntryId}} uuid NULL,
    CONSTRAINT {{CashVoucherVoid.Pk}} PRIMARY KEY ({{CashVoucherVoid.VoucherId}}),
    CONSTRAINT {{CashVoucherVoid.FkApproval}} FOREIGN KEY ({{CashVoucherVoid.VoucherId}}) REFERENCES {{CashVoucherApproval}} ({{CashVoucherApproval.VoucherId}}),
    CONSTRAINT {{CashVoucherVoid.FkReversal}} FOREIGN KEY ({{CashVoucherVoid.ReversalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{CashVoucherVoid.CkValues}} CHECK ((({{CashVoucherVoid.Kind}} = 1 AND {{CashVoucherVoid.ReversalEntryId}} IS NULL) OR ({{CashVoucherVoid.Kind}} = 2 AND {{CashVoucherVoid.ReversalEntryId}} IS NOT NULL))
        AND {{CashVoucherVoid.Reason}} ~ '[^[:space:]]')
);
CREATE UNIQUE INDEX {{CashVoucherVoid.UqReversal}} ON {{CashVoucherVoid}} ({{CashVoucherVoid.ReversalEntryId}});

CREATE FUNCTION {{CashVoucherVoid.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
    s smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash voucher voids are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash voucher voids are append-only'; END IF;
    SELECT a.{{CashVoucherApproval.JournalEntryId}} INTO entry_id FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.VoucherId}} = NEW.{{CashVoucherVoid.VoucherId}};
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_voucher_not_approved'; END IF;
    -- the share lock conflicts with a concurrent posting or cancellation of the entry: the status read here is final for this transaction
    SELECT e.[[JournalEntry.Status]] INTO s FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id FOR SHARE;
    IF NEW.{{CashVoucherVoid.Kind}} = 1 AND s NOT IN (1, 2, 3) THEN RAISE EXCEPTION 'cash_voucher_entry_not_pending'; END IF;
    IF NEW.{{CashVoucherVoid.Kind}} = 2 AND s <> 4 THEN RAISE EXCEPTION 'cash_voucher_entry_not_posted'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherVoid.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashVoucherVoid}} FOR EACH ROW EXECUTE FUNCTION {{CashVoucherVoid.FnGuard}}();
CREATE TRIGGER {{CashVoucherVoid.TrTruncate}} BEFORE TRUNCATE ON {{CashVoucherVoid}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashVoucherVoid.FnGuard}}();
REVOKE ALL ON TABLE {{CashVoucherVoid}} FROM PUBLIC;

-- when the transaction commits a void row is coherent with the journal: kind 1 has its entry cancelled, kind 2 names a reversal entry of that entry that is not cancelled
CREATE FUNCTION {{CashVoucherVoid.FnCoherent}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
BEGIN
    SELECT a.{{CashVoucherApproval.JournalEntryId}} INTO entry_id FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.VoucherId}} = NEW.{{CashVoucherVoid.VoucherId}};
    IF NEW.{{CashVoucherVoid.Kind}} = 1 AND NOT EXISTS (SELECT 1 FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id AND e.[[JournalEntry.Status]] = 6) THEN RAISE EXCEPTION 'cash_voucher_void_incoherent'; END IF;
    IF NEW.{{CashVoucherVoid.Kind}} = 2 AND NOT EXISTS (SELECT 1 FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = NEW.{{CashVoucherVoid.ReversalEntryId}} AND e.[[JournalEntry.Type]] = 2
          AND e.[[JournalEntry.Reverses]] = entry_id AND e.[[JournalEntry.Status]] <> 6) THEN RAISE EXCEPTION 'cash_voucher_void_incoherent'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CashVoucherVoid.TrCoherent}} AFTER INSERT ON {{CashVoucherVoid}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CashVoucherVoid.FnCoherent}}();

-- the journal entry of a voucher (and the reversal entry of such an entry) is changed only through the voucher: no edit of its header, no cancellation without the kind 1 void row, a reversal entry is never cancelled
CREATE FUNCTION {{CashVoucherEntryGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    owned boolean;
BEGIN
    IF OLD.[[JournalEntry.SourceKey]] IS NOT NULL AND left(OLD.[[JournalEntry.SourceKey]], 12) = 'cashvoucher:' THEN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
        IF NEW.[[JournalEntry.SourceKey]] IS DISTINCT FROM OLD.[[JournalEntry.SourceKey]] OR NEW.[[JournalEntry.Source]] IS DISTINCT FROM OLD.[[JournalEntry.Source]] OR NEW.[[JournalEntry.Date]] IS DISTINCT FROM OLD.[[JournalEntry.Date]]
           OR NEW.[[JournalEntry.Branch]] IS DISTINCT FROM OLD.[[JournalEntry.Branch]] OR NEW.[[JournalEntry.BaseTotal]] IS DISTINCT FROM OLD.[[JournalEntry.BaseTotal]] OR NEW.[[JournalEntry.Desc]] IS DISTINCT FROM OLD.[[JournalEntry.Desc]]
           OR NEW.[[JournalEntry.Type]] IS DISTINCT FROM OLD.[[JournalEntry.Type]] THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
        IF NEW.[[JournalEntry.Status]] = 6 AND OLD.[[JournalEntry.Status]] <> 6
           AND NOT EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a JOIN {{CashVoucherVoid}} d ON d.{{CashVoucherVoid.VoucherId}} = a.{{CashVoucherApproval.VoucherId}} WHERE a.{{CashVoucherApproval.JournalEntryId}} = OLD.[[JournalEntry.Id]] AND d.{{CashVoucherVoid.Kind}} = 1) THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
        RETURN NEW;
    END IF;
    IF OLD.[[JournalEntry.Type]] = 2 AND OLD.[[JournalEntry.Reverses]] IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.JournalEntryId}} = OLD.[[JournalEntry.Reverses]]) INTO owned;
        IF owned THEN
            IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
            IF NEW.[[JournalEntry.Status]] = 6 OR NEW.[[JournalEntry.Date]] IS DISTINCT FROM OLD.[[JournalEntry.Date]] OR NEW.[[JournalEntry.Reverses]] IS DISTINCT FROM OLD.[[JournalEntry.Reverses]]
               OR NEW.[[JournalEntry.BaseTotal]] IS DISTINCT FROM OLD.[[JournalEntry.BaseTotal]] OR NEW.[[JournalEntry.Desc]] IS DISTINCT FROM OLD.[[JournalEntry.Desc]] THEN
                RAISE EXCEPTION 'cash_voucher_entry_protected';
            END IF;
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;   -- a BEFORE DELETE trigger that returns NULL silently cancels the delete (and would hide the refusal of the older guard)
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherEntryGuard.TrRow}} BEFORE UPDATE OR DELETE ON [[JournalEntry.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashVoucherEntryGuard.FnGuard}}();

-- when the transaction commits: an entry under a voucher key has its approval row (so one entry per voucher, ever), and a reversal entry of a voucher's entry has its kind 2 void row
CREATE FUNCTION {{CashVoucherEntryGuard.FnOwned}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.[[JournalEntry.SourceKey]] IS NOT NULL AND left(NEW.[[JournalEntry.SourceKey]], 12) = 'cashvoucher:' THEN
        IF NOT EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.JournalEntryId}} = NEW.[[JournalEntry.Id]] AND 'cashvoucher:' || a.{{CashVoucherApproval.VoucherId}}::text = NEW.[[JournalEntry.SourceKey]]) THEN
            RAISE EXCEPTION 'cash_voucher_entry_without_approval';
        END IF;
    ELSIF NEW.[[JournalEntry.Type]] = 2 AND NEW.[[JournalEntry.Reverses]] IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.JournalEntryId}} = NEW.[[JournalEntry.Reverses]])
           AND NOT EXISTS (SELECT 1 FROM {{CashVoucherVoid}} d WHERE d.{{CashVoucherVoid.ReversalEntryId}} = NEW.[[JournalEntry.Id]] AND d.{{CashVoucherVoid.Kind}} = 2) THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CashVoucherEntryGuard.TrOwned}} AFTER INSERT ON [[JournalEntry.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CashVoucherEntryGuard.FnOwned}}();

-- the lines of a voucher's entry are never changed, removed or ADDED once the approval row exists (an edit of a draft entry rewrites its lines: refused here as well as in the service). The same trigger couples EVERY journal
-- line insert to the cash account row bound to the line's ledger account with a SHARE lock (a no-op for every other account): the approval of a payment (row lock FOR UPDATE, D-213) and the deactivation of the account (D-259)
-- then wait for an uncommitted journal line on that account and decide on what it committed, and a journal line is never committed beside them unseen.
CREATE FUNCTION {{CashVoucherEntryGuard.FnLine}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    k varchar;
    entry_id uuid;
BEGIN
    IF TG_OP = 'INSERT' THEN
        entry_id := NEW.[[JournalLine.Entry]];
        SELECT e.[[JournalEntry.SourceKey]] INTO k FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = entry_id;
        IF k IS NOT NULL AND left(k, 12) = 'cashvoucher:' AND EXISTS (SELECT 1 FROM {{CashVoucherApproval}} a WHERE a.{{CashVoucherApproval.JournalEntryId}} = entry_id) THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
        PERFORM 1 FROM [[CashAccount.Table]] c WHERE c.[[CashAccount.AccountId]] = NEW.[[JournalLine.Account]] FOR SHARE;
        RETURN NEW;
    END IF;
    SELECT e.[[JournalEntry.SourceKey]] INTO k FROM [[JournalEntry.Table]] e WHERE e.[[JournalEntry.Id]] = OLD.[[JournalLine.Entry]];
    IF k IS NOT NULL AND left(k, 12) = 'cashvoucher:' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherEntryGuard.TrLine}} BEFORE INSERT OR UPDATE OR DELETE ON [[JournalLine.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashVoucherEntryGuard.FnLine}}();

-- (D-259, owner decision of 2026-11-22) before posting is activated, a cash or bank account is not deactivated while its ledger account has a non-zero posted balance or any pending (draft, pending approval or approved) journal line.
-- Like the guard of migration 0040 it decides on what it reads, which is race-free only at READ COMMITTED: any other isolation level is refused first.
CREATE FUNCTION {{CashVoucherAccountBalanceGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cash accounts are changed at READ COMMITTED only'; END IF;
    IF OLD.[[CashAccount.IsActive]] AND NOT NEW.[[CashAccount.IsActive]] THEN
        IF EXISTS (SELECT 1 FROM [[JournalLine.Table]] y JOIN [[JournalEntry.Table]] e ON e.[[JournalEntry.Id]] = y.[[JournalLine.Entry]]
                    WHERE y.[[JournalLine.Account]] = OLD.[[CashAccount.AccountId]] AND e.[[JournalEntry.Status]] IN (1, 2, 3)) THEN
            RAISE EXCEPTION 'cash_account_has_pending_entries';
        END IF;
        IF (SELECT COALESCE(sum(y.[[JournalLine.BaseDebit]] - y.[[JournalLine.BaseCredit]]), 0) FROM [[JournalLine.Table]] y JOIN [[JournalEntry.Table]] e ON e.[[JournalEntry.Id]] = y.[[JournalLine.Entry]]
             WHERE y.[[JournalLine.Account]] = OLD.[[CashAccount.AccountId]] AND e.[[JournalEntry.Status]] IN (4, 5)) <> 0 THEN
            RAISE EXCEPTION 'cash_account_nonzero_balance';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashVoucherAccountBalanceGuard.TrRow}} BEFORE UPDATE ON [[CashAccount.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashVoucherAccountBalanceGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.cash-voucher-approval.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-" + MIGRATION + "-cash-voucher-approval.cjs for company migration " + MIGRATION + " (Phase 3.14 slice S2b, cash voucher approval, inert behind D-214). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// CashPostingReview, CashVoucherApproval and CashVoucherVoid name the new tables with their columns, constraints, indexes, functions and triggers; CashVoucherEntryGuard and CashVoucherAccountBalanceGuard name the functions and triggers this migration adds to the journal and the cash account master.\n" + "public static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> CashVoucherApprovalMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated cash-voucher-approval schema differs from the committed files"); process.exit(1); }
  console.log("cash-voucher-approval schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
