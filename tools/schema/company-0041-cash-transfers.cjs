#!/usr/bin/env node
// Deterministic generator for company migration 0041 (Phase 3.14 slice S3a: cash transfers WITHOUT any financial posting - header and the append-only event history).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CashTransfer.Amount}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.<MIGRATION>.cash-transfers.v1:" + token)
// (same rules as tools/schema/company-0035-cash-bank.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0041-cash-transfers.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0041";   // the company migration number (by merge order: main holds 0001-0040)
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_cash_transfers.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.CashTransfers.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Accounts.cs"), ...parseDictionary("CompanySchema.Branches.cs"), ...parseDictionary("CompanySchema.Configuration.cs"), ...parseDictionary("CompanySchema.CashBank.cs"),
  ...parseDictionary("CompanySchema.Parties.cs"), ...parseDictionary("CompanySchema.PartyRoles.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

const TEMPLATE = `-- Migration ${MIGRATION}: cash transfers WITHOUT any financial posting (Phase 3.14 slice S3a; decisions D-156, D-211 Q7, D-214, D-269). Forward-only and ADDITIVE: two new tables with their guards and one new guard trigger on the cash account
-- master; no existing table, column, constraint or function is altered, nothing is seeded, and NOTHING here touches the ledger, the numbering or any balance.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-${MIGRATION}-cash-transfers.cjs (logical dictionary: CompanySchema.CashTransfers.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.14.md sections 4, 6 and 7; D-211 Q7): a transfer of ONE positive amount from one cash or bank account to ANOTHER, both in the SAME branch and in the base currency (Q7: anything else is refused, there is
-- no inter-branch or foreign-currency transfer). D-214 keeps financial posting for cash and bank CLOSED: this slice has no approval, no official number, no journal entry, no link to one and no reversal. A transfer here is a
-- draft, a submitted draft or a cancelled one; the columns and the status values of the later slice (S3b) are added by its own migration.
-- Invariants enforced by PostgreSQL:
--   * transfers and events are never removed; the identity of a transfer (both accounts, branch, currency, creator, idempotency key, payload hash) never changes; every change advances the revision by one;
--   * the status guard allows ONLY draft -> draft (an edit), draft -> submitted and draft/submitted -> cancelled. Approval, rejection, every later state AND submitted -> draft (a withdrawal) are NOT in this guard: a direct
--     statement attempting them is refused. A cancelled transfer is final; a status change edits nothing; a submitted or cancelled transfer is not edited;
--   * a transfer is created, and submitted, only between two DIFFERENT ACTIVE cash or bank accounts that are in the transfer's branch and in the base currency (Q2, Q7);
--   * the events are append-only, one per revision, each carrying the CURRENT revision and status of its transfer and STARTING at the status the previous event ended at, a cancellation event carries a non-blank reason, and
--     every revision of a transfer has its event when its transaction commits;
--   * (cash account master, D-211 Q1 and the plan's section 4) the branch and the bound general-ledger account of a cash or bank account are FROZEN once any transfer refers to it (as source or target), and it is not
--     deactivated while one of its transfers is not cancelled (in this slice every transfer that is not cancelled is open). The guard decides on what it READS of the transfer table, which is race-free only at READ COMMITTED
--     (the read follows the row lock): a change of a cash account at any other isolation level is refused.

CREATE TABLE {{CashTransfer}} (
    {{CashTransfer.Id}} uuid NOT NULL,
    {{CashTransfer.FromAccountId}} uuid NOT NULL,
    {{CashTransfer.ToAccountId}} uuid NOT NULL,
    {{CashTransfer.BranchId}} uuid NOT NULL,
    {{CashTransfer.Currency}} varchar(3) NOT NULL,
    {{CashTransfer.TransferDate}} date NOT NULL,
    {{CashTransfer.Amount}} numeric(20,4) NOT NULL,
    {{CashTransfer.Reference}} varchar(100) NULL,
    {{CashTransfer.Note}} varchar(500) NULL,
    {{CashTransfer.Status}} smallint NOT NULL,
    {{CashTransfer.IdempotencyKey}} varchar(64) NOT NULL,
    {{CashTransfer.PayloadHash}} char(64) NOT NULL,
    {{CashTransfer.SubmittedBy}} uuid NULL,
    {{CashTransfer.UpdatedBy}} uuid NOT NULL,   -- the last EDITOR of the content (a status change does not change it); the independent-approver rule of the later slice compares against it
    {{CashTransfer.Revision}} bigint NOT NULL DEFAULT 1,
    {{CashTransfer.CreatedBy}} uuid NOT NULL,
    {{CashTransfer.CreatedAtUtc}} timestamptz NOT NULL,
    {{CashTransfer.UpdatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{CashTransfer.Pk}} PRIMARY KEY ({{CashTransfer.Id}}),
    CONSTRAINT {{CashTransfer.FkFromAccount}} FOREIGN KEY ({{CashTransfer.FromAccountId}}) REFERENCES [[CashAccount.Table]] ([[CashAccount.Id]]),
    CONSTRAINT {{CashTransfer.FkToAccount}} FOREIGN KEY ({{CashTransfer.ToAccountId}}) REFERENCES [[CashAccount.Table]] ([[CashAccount.Id]]),
    CONSTRAINT {{CashTransfer.FkBranch}} FOREIGN KEY ({{CashTransfer.BranchId}}) REFERENCES [[Branch.Table]] ([[Branch.Id]]),
    -- the value ranges are deliberately wider than this slice uses (a constraint is never dropped): the guard function below, which a later migration replaces, admits only what the slice implements
    CONSTRAINT {{CashTransfer.CkValues}} CHECK ({{CashTransfer.Revision}} > 0 AND {{CashTransfer.FromAccountId}} <> {{CashTransfer.ToAccountId}} AND {{CashTransfer.Amount}} > 0 AND {{CashTransfer.Amount}} <= 999999999999999
        AND {{CashTransfer.Status}} BETWEEN 1 AND 9 AND {{CashTransfer.Currency}} ~ '^[A-Z]{3}$' AND {{CashTransfer.PayloadHash}} ~ '^[0-9a-f]{64}$' AND char_length({{CashTransfer.IdempotencyKey}}) BETWEEN 8 AND 64
        AND ({{CashTransfer.Reference}} IS NULL OR char_length(btrim({{CashTransfer.Reference}})) >= 1) AND ({{CashTransfer.Note}} IS NULL OR char_length(btrim({{CashTransfer.Note}})) >= 1))
);
CREATE UNIQUE INDEX {{CashTransfer.UqIdempotency}} ON {{CashTransfer}} ({{CashTransfer.CreatedBy}}, {{CashTransfer.IdempotencyKey}});
CREATE INDEX {{CashTransfer.IxBranch}} ON {{CashTransfer}} ({{CashTransfer.BranchId}}, {{CashTransfer.CreatedAtUtc}});
CREATE INDEX {{CashTransfer.IxFromAccount}} ON {{CashTransfer}} ({{CashTransfer.FromAccountId}}, {{CashTransfer.Status}});
CREATE INDEX {{CashTransfer.IxToAccount}} ON {{CashTransfer}} ({{CashTransfer.ToAccountId}}, {{CashTransfer.Status}});

CREATE TABLE {{CashTransferEvent}} (
    {{CashTransferEvent.Id}} uuid NOT NULL,
    {{CashTransferEvent.TransferId}} uuid NOT NULL,
    {{CashTransferEvent.Kind}} smallint NOT NULL,
    {{CashTransferEvent.FromStatus}} smallint NULL,
    {{CashTransferEvent.ToStatus}} smallint NOT NULL,
    {{CashTransferEvent.Revision}} bigint NOT NULL,
    {{CashTransferEvent.ActorUserId}} uuid NOT NULL,
    {{CashTransferEvent.Reason}} varchar(500) NULL,
    {{CashTransferEvent.AtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{CashTransferEvent.Pk}} PRIMARY KEY ({{CashTransferEvent.Id}}),
    CONSTRAINT {{CashTransferEvent.FkTransfer}} FOREIGN KEY ({{CashTransferEvent.TransferId}}) REFERENCES {{CashTransfer}} ({{CashTransfer.Id}}),
    -- written as a flat list of comparisons (no BETWEEN): a BETWEEN at the HEAD of an AND chain is printed nested by PostgreSQL and flattened when a dump is restored, so the constraint text would differ after a restore
    CONSTRAINT {{CashTransferEvent.CkValues}} CHECK ({{CashTransferEvent.Revision}} > 0 AND {{CashTransferEvent.Kind}} >= 1 AND {{CashTransferEvent.Kind}} <= 30 AND {{CashTransferEvent.ToStatus}} >= 1 AND {{CashTransferEvent.ToStatus}} <= 9
        AND ({{CashTransferEvent.FromStatus}} IS NULL OR ({{CashTransferEvent.FromStatus}} >= 1 AND {{CashTransferEvent.FromStatus}} <= 9)))
);
CREATE UNIQUE INDEX {{CashTransferEvent.UqRevision}} ON {{CashTransferEvent}} ({{CashTransferEvent.TransferId}}, {{CashTransferEvent.Revision}});

-- the account rule of a transfer (D-211 Q7, decided: same branch AND same base currency only, anything else is refused): BOTH accounts exist, are ACTIVE, are in the transfer's branch and are in the base currency. The share
-- locks (taken in id order) conflict with every change of an account row, so a transfer is never written beside a deactivation or a re-binding of either account (the account's own guard below then sees the committed transfer).
CREATE FUNCTION {{CashTransfer.FnAccounts}}(p_from uuid, p_to uuid, p_branch uuid, p_currency varchar) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    a record;
    v_base varchar(3);
    v_seen integer := 0;
BEGIN
    SELECT cc.[[CompanyCurrency.Code]] INTO v_base FROM [[CompanyCurrency.Table]] cc WHERE cc.[[CompanyCurrency.IsBase]] AND cc.[[CompanyCurrency.Enabled]] LIMIT 1;
    IF v_base IS NULL THEN RAISE EXCEPTION 'cash_base_currency_not_selected'; END IF;
    IF p_from = p_to THEN RAISE EXCEPTION 'cash_transfer_same_account'; END IF;
    FOR a IN SELECT x.[[CashAccount.Id]] AS id, x.[[CashAccount.IsActive]] AS is_active, x.[[CashAccount.BranchId]] AS branch, x.[[CashAccount.Currency]] AS ccy FROM [[CashAccount.Table]] x
             WHERE x.[[CashAccount.Id]] IN (p_from, p_to) ORDER BY x.[[CashAccount.Id]] FOR SHARE LOOP
        v_seen := v_seen + 1;
        IF NOT a.is_active THEN RAISE EXCEPTION 'cash_transfer_account_inactive'; END IF;
        IF a.branch IS DISTINCT FROM p_branch THEN RAISE EXCEPTION 'cash_transfer_branch_mismatch'; END IF;
        IF a.ccy IS DISTINCT FROM v_base OR p_currency IS DISTINCT FROM v_base THEN RAISE EXCEPTION 'cash_transfer_currency_not_base'; END IF;
    END LOOP;
    IF v_seen <> 2 THEN RAISE EXCEPTION 'cash_transfer_account_not_found'; END IF;
END;
$$;

CREATE FUNCTION {{CashTransfer.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.{{CashTransfer.Status}} <> 1 THEN RAISE EXCEPTION 'a cash transfer is created as a draft'; END IF;
        IF NEW.{{CashTransfer.Revision}} <> 1 THEN RAISE EXCEPTION 'a cash transfer is created at revision 1'; END IF;
        IF NEW.{{CashTransfer.SubmittedBy}} IS NOT NULL THEN RAISE EXCEPTION 'a draft has no submitter'; END IF;
        IF NEW.{{CashTransfer.UpdatedBy}} IS DISTINCT FROM NEW.{{CashTransfer.CreatedBy}} THEN RAISE EXCEPTION 'the creator is the first editor of a cash transfer'; END IF;
        PERFORM {{CashTransfer.FnAccounts}}(NEW.{{CashTransfer.FromAccountId}}, NEW.{{CashTransfer.ToAccountId}}, NEW.{{CashTransfer.BranchId}}, NEW.{{CashTransfer.Currency}});
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'cash transfers are never removed'; END IF;
    IF NEW.{{CashTransfer.Id}} IS DISTINCT FROM OLD.{{CashTransfer.Id}} OR NEW.{{CashTransfer.FromAccountId}} IS DISTINCT FROM OLD.{{CashTransfer.FromAccountId}} OR NEW.{{CashTransfer.ToAccountId}} IS DISTINCT FROM OLD.{{CashTransfer.ToAccountId}}
       OR NEW.{{CashTransfer.BranchId}} IS DISTINCT FROM OLD.{{CashTransfer.BranchId}} OR NEW.{{CashTransfer.Currency}} IS DISTINCT FROM OLD.{{CashTransfer.Currency}} OR NEW.{{CashTransfer.CreatedBy}} IS DISTINCT FROM OLD.{{CashTransfer.CreatedBy}}
       OR NEW.{{CashTransfer.CreatedAtUtc}} IS DISTINCT FROM OLD.{{CashTransfer.CreatedAtUtc}} OR NEW.{{CashTransfer.IdempotencyKey}} IS DISTINCT FROM OLD.{{CashTransfer.IdempotencyKey}}
       OR NEW.{{CashTransfer.PayloadHash}} IS DISTINCT FROM OLD.{{CashTransfer.PayloadHash}} THEN
        RAISE EXCEPTION 'the identity of a cash transfer is immutable';
    END IF;
    IF NEW.{{CashTransfer.Revision}} <> OLD.{{CashTransfer.Revision}} + 1 THEN RAISE EXCEPTION 'revision must advance by one'; END IF;
    IF NOT ((OLD.{{CashTransfer.Status}} = 1 AND NEW.{{CashTransfer.Status}} IN (1, 2, 5)) OR (OLD.{{CashTransfer.Status}} = 2 AND NEW.{{CashTransfer.Status}} = 5)) THEN
        RAISE EXCEPTION 'illegal cash transfer status transition';
    END IF;
    IF NEW.{{CashTransfer.Status}} <> OLD.{{CashTransfer.Status}} THEN
        IF NEW.{{CashTransfer.TransferDate}} IS DISTINCT FROM OLD.{{CashTransfer.TransferDate}} OR NEW.{{CashTransfer.Amount}} IS DISTINCT FROM OLD.{{CashTransfer.Amount}} OR NEW.{{CashTransfer.Reference}} IS DISTINCT FROM OLD.{{CashTransfer.Reference}}
           OR NEW.{{CashTransfer.Note}} IS DISTINCT FROM OLD.{{CashTransfer.Note}} OR NEW.{{CashTransfer.UpdatedBy}} IS DISTINCT FROM OLD.{{CashTransfer.UpdatedBy}} THEN
            RAISE EXCEPTION 'a status change does not edit the cash transfer';
        END IF;
    END IF;
    IF NEW.{{CashTransfer.Status}} = 2 AND NEW.{{CashTransfer.SubmittedBy}} IS NULL THEN RAISE EXCEPTION 'a submitted cash transfer names its submitter'; END IF;
    IF NEW.{{CashTransfer.Status}} = 1 AND NEW.{{CashTransfer.SubmittedBy}} IS NOT NULL THEN RAISE EXCEPTION 'a draft has no submitter'; END IF;
    IF NEW.{{CashTransfer.Status}} = 5 AND NEW.{{CashTransfer.SubmittedBy}} IS DISTINCT FROM OLD.{{CashTransfer.SubmittedBy}} THEN RAISE EXCEPTION 'cancellation keeps the submitter record'; END IF;
    IF NEW.{{CashTransfer.Status}} IN (1, 2) THEN
        -- an edit and a submission re-check everything a draft was checked for: either account may have been deactivated since (a cancellation checks nothing)
        PERFORM {{CashTransfer.FnAccounts}}(NEW.{{CashTransfer.FromAccountId}}, NEW.{{CashTransfer.ToAccountId}}, NEW.{{CashTransfer.BranchId}}, NEW.{{CashTransfer.Currency}});
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransfer.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashTransfer}} FOR EACH ROW EXECUTE FUNCTION {{CashTransfer.FnGuard}}();
CREATE TRIGGER {{CashTransfer.TrTruncate}} BEFORE TRUNCATE ON {{CashTransfer}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashTransfer.FnGuard}}();

-- every revision of a transfer has its history event when the transaction commits (the event is written after the change, so the check is deferred)
CREATE FUNCTION {{CashTransfer.FnHistory}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM {{CashTransferEvent}} e WHERE e.{{CashTransferEvent.TransferId}} = NEW.{{CashTransfer.Id}} AND e.{{CashTransferEvent.Revision}} = NEW.{{CashTransfer.Revision}}) THEN
        RAISE EXCEPTION 'every revision of a cash transfer has its history event';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CashTransfer.TrHistory}} AFTER INSERT OR UPDATE ON {{CashTransfer}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CashTransfer.FnHistory}}();
REVOKE ALL ON TABLE {{CashTransfer}} FROM PUBLIC;

CREATE FUNCTION {{CashTransferEvent.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer events are append-only'; END IF;
    -- the events of this slice: 1 created, 2 updated, 3 submitted, 5 cancelled, each with the statuses it connects (kind 4 is not used: there is no withdrawal)
    IF NOT ((NEW.{{CashTransferEvent.Kind}} = 1 AND NEW.{{CashTransferEvent.FromStatus}} IS NULL AND NEW.{{CashTransferEvent.ToStatus}} = 1)
         OR (NEW.{{CashTransferEvent.Kind}} = 2 AND NEW.{{CashTransferEvent.FromStatus}} = 1 AND NEW.{{CashTransferEvent.ToStatus}} = 1)
         OR (NEW.{{CashTransferEvent.Kind}} = 3 AND NEW.{{CashTransferEvent.FromStatus}} = 1 AND NEW.{{CashTransferEvent.ToStatus}} = 2)
         OR (NEW.{{CashTransferEvent.Kind}} = 5 AND NEW.{{CashTransferEvent.FromStatus}} IN (1, 2) AND NEW.{{CashTransferEvent.ToStatus}} = 5)) THEN
        RAISE EXCEPTION 'unknown cash transfer event';
    END IF;
    IF (NEW.{{CashTransferEvent.Kind}} = 1) <> (NEW.{{CashTransferEvent.Revision}} = 1) THEN RAISE EXCEPTION 'the first event of a cash transfer is its creation'; END IF;
    -- an event describes what ALREADY happened to its transfer in this transaction: its revision and resulting status must be the transfer's current ones (no forged or future event)
    IF NOT EXISTS (SELECT 1 FROM {{CashTransfer}} d WHERE d.{{CashTransfer.Id}} = NEW.{{CashTransferEvent.TransferId}} AND d.{{CashTransfer.Revision}} = NEW.{{CashTransferEvent.Revision}} AND d.{{CashTransfer.Status}} = NEW.{{CashTransferEvent.ToStatus}}) THEN
        RAISE EXCEPTION 'a cash transfer event must carry the current revision and status of its transfer';
    END IF;
    -- ... and it starts where the previous event ended (events are append-only and one per revision, so that row is fixed)
    IF NEW.{{CashTransferEvent.Revision}} > 1 AND NOT EXISTS (SELECT 1 FROM {{CashTransferEvent}} p WHERE p.{{CashTransferEvent.TransferId}} = NEW.{{CashTransferEvent.TransferId}} AND p.{{CashTransferEvent.Revision}} = NEW.{{CashTransferEvent.Revision}} - 1
        AND p.{{CashTransferEvent.ToStatus}} = NEW.{{CashTransferEvent.FromStatus}}) THEN
        RAISE EXCEPTION 'a cash transfer event starts at the status its transfer had before the change';
    END IF;
    -- a cancellation carries its reason (not null, not empty, not only white space)
    IF NEW.{{CashTransferEvent.Kind}} = 5 AND (NEW.{{CashTransferEvent.Reason}} IS NULL OR NEW.{{CashTransferEvent.Reason}} !~ '[^[:space:]]') THEN RAISE EXCEPTION 'a cancellation event carries its reason'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferEvent.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CashTransferEvent}} FOR EACH ROW EXECUTE FUNCTION {{CashTransferEvent.FnGuard}}();
CREATE TRIGGER {{CashTransferEvent.TrTruncate}} BEFORE TRUNCATE ON {{CashTransferEvent}} FOR EACH STATEMENT EXECUTE FUNCTION {{CashTransferEvent.FnGuard}}();
REVOKE ALL ON TABLE {{CashTransferEvent}} FROM PUBLIC;

-- the cash account master, now that a transfer can refer to it (docs/PHASE-3.14.md section 4; the twin of the guard of migration 0040 for vouchers): the branch and the bound ledger account are frozen once ANY transfer refers to the
-- account as source or target, and the account is not deactivated while one of its transfers is open (in this slice: not cancelled). A transfer takes a share lock on both accounts, and the row is already locked when this BEFORE
-- trigger runs, so at READ COMMITTED neither rule can be raced. At REPEATABLE READ or SERIALIZABLE the reads would use the snapshot of the transaction, which can predate a committed transfer: refused first.
CREATE FUNCTION {{CashTransferAccountGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cash accounts are changed at READ COMMITTED only'; END IF;
    IF (NEW.[[CashAccount.BranchId]] IS DISTINCT FROM OLD.[[CashAccount.BranchId]] OR NEW.[[CashAccount.AccountId]] IS DISTINCT FROM OLD.[[CashAccount.AccountId]])
       AND EXISTS (SELECT 1 FROM {{CashTransfer}} t WHERE t.{{CashTransfer.FromAccountId}} = OLD.[[CashAccount.Id]] OR t.{{CashTransfer.ToAccountId}} = OLD.[[CashAccount.Id]]) THEN
        RAISE EXCEPTION 'cash_account_binding_frozen';
    END IF;
    IF OLD.[[CashAccount.IsActive]] AND NOT NEW.[[CashAccount.IsActive]]
       AND EXISTS (SELECT 1 FROM {{CashTransfer}} t WHERE (t.{{CashTransfer.FromAccountId}} = OLD.[[CashAccount.Id]] OR t.{{CashTransfer.ToAccountId}} = OLD.[[CashAccount.Id]]) AND t.{{CashTransfer.Status}} <> 5) THEN
        RAISE EXCEPTION 'cash_account_has_open_documents';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CashTransferAccountGuard.TrRow}} BEFORE UPDATE ON [[CashAccount.Table]] FOR EACH ROW EXECUTE FUNCTION {{CashTransferAccountGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company." + MIGRATION + ".cash-transfers.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_cash_(voucher|transfer)_approval\.sql$|CompanySchema\.Cash(Voucher|Transfer)Approval\.cs$/.test(p)) continue;   // later migrations (Phase 3.14 S2b, S3b) reference these names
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-" + MIGRATION + "-cash-transfers.cjs for company migration " + MIGRATION + " (Phase 3.14 slice S3a, cash transfers without posting). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// CashTransfer and CashTransferEvent name the tables with their columns, constraints, indexes, functions and triggers; CashTransferAccountGuard names the function and the trigger this migration adds to the cash account master.\n" + "public static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> CashTransferMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated cash-transfer schema differs from the committed files"); process.exit(1); }
  console.log("cash-transfer schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
