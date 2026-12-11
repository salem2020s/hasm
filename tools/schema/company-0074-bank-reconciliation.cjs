#!/usr/bin/env node
// Deterministic generator for the company migration of the "bank reconciliation" tables (Phase 3.20 slice (a): statement imports and lines with duplicate protection, reconciliation sessions, matches with the amount invariants;
// pure suggestions: BankReconciliation/StatementMatcher.cs; docs/PHASE-3.20-3.22-B6-NOTES.md).
// NOT AUTHORIZED, BRANCH ONLY: the migration exists ONLY on feature/b6-drafts-local (Class B, ODP-01 B; docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md). Number 0074 is PROVISIONAL (the loader refuses gaps, so this branch does
// NOT load as a standalone company migration set; the final number is allocated by merge order in docs/INTEGRATION-STATUS.md). HASM_MIGRATION_NUMBER=00NN overrides the file number for a scratch run.
// Usage:  node tools/schema/company-0074-bank-reconciliation.cjs --write | --check
const { run } = require("./lib-b6-generator.cjs");
const I = "{{BankStatementImport}}", L = "{{BankStatementLine}}", S = "{{BankReconciliationSession}}", M = "{{BankMatch}}";
const i = (n) => `{{BankStatementImport.${n}}}`, l = (n) => `{{BankStatementLine.${n}}}`, s = (n) => `{{BankReconciliationSession.${n}}}`, m = (n) => `{{BankMatch.${n}}}`;
const CA = "[[CashAccount.Table]]", JL = "[[JournalLine.Table]]", JE = "[[JournalEntry.Table]]";
// NOTE: like the 0044, 0045, 0049, 0066, 0067 and 0069 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template.
run({
  defaultNumber: "0074", slug: "bank_reconciliation", csName: "BankReconciliation", mapName: "BankReconciliationMap", seed: "hasm.company.bank-reconciliation.v1:",
  title: "bank reconciliation (Phase 3.20 slice a)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: bank reconciliation (Phase 3.20 slice a). Forward-only and ADDITIVE: FOUR new tables, their guard functions and triggers; no existing object is replaced or modified; nothing is seeded; runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE only on the close columns of a session and the void columns of a match; never DELETE or TRUNCATE).
-- INERT: nothing imports a statement, opens a session or writes a match in production, and NOTHING POSTS: a match is a link between a statement line and an existing POSTED ledger line of the bank account's bound general-ledger
-- account; differences, fees and adjustments are NOT written off here (separate approved documents are an open owner question, ARQ; tolerances and bank file formats are open as well, so none is encoded).
-- WHAT IT IS: (1) statement imports of ONE bank account, unique by file hash (the same file is never imported twice); (2) their lines, append-only, each with an occurrence index and a duplicate key that PostgreSQL RECOMPUTES
-- (sha256 of date, amount, currency, reference, external id and occurrence) and that is unique per bank account (an overlapping re-import creates no duplicate line); a line is in the currency of the bank account; (3) reconciliation sessions
-- (open, then closed, forever); (4) matches: statement line to ledger line with a positive matched amount. PostgreSQL judges every match under a per-bank-account row lock (the cash account row, FOR NO KEY UPDATE; READ COMMITTED only): the session is open and belongs to the bank
-- account, the ledger line is POSTED, on the account the bank account is bound to, in the statement currency and of the same direction as the statement line, the sum of the ACTIVE matches of a statement line never exceeds its amount and
-- the sum of the ACTIVE matches of a ledger line never exceeds its own amount (a line is used once and only up to its remaining amount, partial and one-to-many matches are therefore exact and visible). A match is never deleted: it is voided
-- (who, when) while its session is open, which frees its amount.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0074-bank-reconciliation.cjs (logical dictionary: CompanySchema.BankReconciliation.cs). Do not edit by hand: re-run the generator.

CREATE TABLE ${I} (
    ${i("Id")} uuid NOT NULL,
    ${i("BankAccountId")} uuid NOT NULL,
    ${i("FileSha256")} char(64) NOT NULL,
    ${i("LineCount")} integer NOT NULL,
    ${i("ImportedBy")} uuid NOT NULL,
    ${i("ImportedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${i("Pk")} PRIMARY KEY (${i("Id")}),
    CONSTRAINT ${i("FkAccount")} FOREIGN KEY (${i("BankAccountId")}) REFERENCES ${CA} ([[CashAccount.Id]]),
    CONSTRAINT ${i("UqFile")} UNIQUE (${i("BankAccountId")}, ${i("FileSha256")}),
    CONSTRAINT ${i("UqAccountId")} UNIQUE (${i("Id")}, ${i("BankAccountId")}),
    CONSTRAINT ${i("CkValues")} CHECK (${i("FileSha256")} ~ '^[0-9a-f]{64}$' AND ${i("LineCount")} > 0)
);
CREATE FUNCTION ${i("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${i("BankAccountId")} AND a.[[CashAccount.Kind]] = 2) THEN
        RAISE EXCEPTION 'a statement belongs to a bank account (not a cash box)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${i("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank statement imports are append-only';
END;
$$;
CREATE TRIGGER ${i("TrRow")} BEFORE INSERT ON ${I} FOR EACH ROW EXECUTE FUNCTION ${i("FnGuard")}();
CREATE TRIGGER ${i("TrUpdate")} BEFORE UPDATE ON ${I} FOR EACH ROW EXECUTE FUNCTION ${i("FnRefuse")}();
CREATE TRIGGER ${i("TrDelete")} BEFORE DELETE ON ${I} FOR EACH ROW EXECUTE FUNCTION ${i("FnRefuse")}();
CREATE TRIGGER ${i("TrTruncate")} BEFORE TRUNCATE ON ${I} FOR EACH STATEMENT EXECUTE FUNCTION ${i("FnRefuse")}();

CREATE TABLE ${L} (
    ${l("Id")} uuid NOT NULL,
    ${l("ImportId")} uuid NOT NULL,
    ${l("BankAccountId")} uuid NOT NULL,
    ${l("LineNo")} integer NOT NULL,
    ${l("ValueDate")} date NOT NULL,
    ${l("Amount")} numeric(20,4) NOT NULL,
    ${l("Currency")} char(3) NOT NULL,
    ${l("Reference")} text NULL,
    ${l("ExternalId")} text NULL,
    ${l("Occurrence")} integer NOT NULL,
    ${l("DedupKey")} char(64) NOT NULL,
    CONSTRAINT ${l("Pk")} PRIMARY KEY (${l("Id")}),
    CONSTRAINT ${l("FkImport")} FOREIGN KEY (${l("ImportId")}, ${l("BankAccountId")}) REFERENCES ${I} (${i("Id")}, ${i("BankAccountId")}),
    CONSTRAINT ${l("UqLineNo")} UNIQUE (${l("ImportId")}, ${l("LineNo")}),
    CONSTRAINT ${l("UqDedup")} UNIQUE (${l("BankAccountId")}, ${l("DedupKey")}),
    CONSTRAINT ${l("UqAccountId")} UNIQUE (${l("Id")}, ${l("BankAccountId")}),
    CONSTRAINT ${l("CkValues")} CHECK (${l("LineNo")} > 0 AND ${l("Amount")} <> 0 AND ${l("Occurrence")} >= 1 AND ${l("Currency")} ~ '^[A-Z]{3}$' AND ${l("DedupKey")} ~ '^[0-9a-f]{64}$'
        AND (${l("Reference")} IS NULL OR (${l("Reference")} = btrim(${l("Reference")}) AND char_length(${l("Reference")}) BETWEEN 1 AND 200))
        AND (${l("ExternalId")} IS NULL OR (${l("ExternalId")} = btrim(${l("ExternalId")}) AND char_length(${l("ExternalId")}) BETWEEN 1 AND 200)))
);
CREATE FUNCTION ${l("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur text;
    expected text;
    parts text[];
BEGIN
    SELECT btrim(a.[[CashAccount.Currency]]) INTO cur FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${l("BankAccountId")};
    IF cur IS DISTINCT FROM btrim(NEW.${l("Currency")}) THEN RAISE EXCEPTION 'a statement line is in the currency of its bank account'; END IF;
    -- unambiguous encoding (permanent): every field is written as <byte length>:<value>, so no value can shift into a neighbouring field
    parts := ARRAY[to_char(NEW.${l("ValueDate")}, 'YYYY-MM-DD'), to_char(NEW.${l("Amount")}, 'FM9999999999999990.0000'), btrim(NEW.${l("Currency")}), coalesce(NEW.${l("Reference")}, ''), coalesce(NEW.${l("ExternalId")}, ''), NEW.${l("Occurrence")}::text];
    expected := encode(sha256(convert_to((SELECT string_agg(octet_length(convert_to(f, 'UTF8'))::text || ':' || f, '' ORDER BY ord) FROM unnest(parts) WITH ORDINALITY AS u(f, ord)), 'UTF8')), 'hex');
    IF NEW.${l("DedupKey")} <> expected THEN RAISE EXCEPTION 'the duplicate key of a statement line is derived by the database and does not match'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${l("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank statement lines are append-only';
END;
$$;
CREATE TRIGGER ${l("TrRow")} BEFORE INSERT ON ${L} FOR EACH ROW EXECUTE FUNCTION ${l("FnGuard")}();
CREATE TRIGGER ${l("TrUpdate")} BEFORE UPDATE ON ${L} FOR EACH ROW EXECUTE FUNCTION ${l("FnRefuse")}();
CREATE TRIGGER ${l("TrDelete")} BEFORE DELETE ON ${L} FOR EACH ROW EXECUTE FUNCTION ${l("FnRefuse")}();
CREATE TRIGGER ${l("TrTruncate")} BEFORE TRUNCATE ON ${L} FOR EACH STATEMENT EXECUTE FUNCTION ${l("FnRefuse")}();

CREATE TABLE ${S} (
    ${s("Id")} uuid NOT NULL,
    ${s("BankAccountId")} uuid NOT NULL,
    ${s("Status")} smallint NOT NULL,
    ${s("OpenedBy")} uuid NOT NULL,
    ${s("OpenedAtUtc")} timestamptz NOT NULL,
    ${s("ClosedBy")} uuid NULL,
    ${s("ClosedAtUtc")} timestamptz NULL,
    ${s("Revision")} bigint NOT NULL,
    CONSTRAINT ${s("Pk")} PRIMARY KEY (${s("Id")}),
    CONSTRAINT ${s("FkAccount")} FOREIGN KEY (${s("BankAccountId")}) REFERENCES ${CA} ([[CashAccount.Id]]),
    CONSTRAINT ${s("UqAccountId")} UNIQUE (${s("Id")}, ${s("BankAccountId")}),
    CONSTRAINT ${s("CkValues")} CHECK (${s("Revision")} >= 1 AND ${s("Status")} IN (1, 2) AND ((${s("Status")} = 2) = (${s("ClosedBy")} IS NOT NULL AND ${s("ClosedAtUtc")} IS NOT NULL))
        AND ((${s("ClosedBy")} IS NULL) = (${s("ClosedAtUtc")} IS NULL)))
);
CREATE INDEX ${s("IxAccount")} ON ${S} (${s("BankAccountId")}, ${s("Status")});
CREATE FUNCTION ${s("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${s("Status")} <> 1 OR NEW.${s("Revision")} <> 1 THEN RAISE EXCEPTION 'a reconciliation session starts open at revision 1'; END IF;
        IF NOT EXISTS (SELECT 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${s("BankAccountId")} AND a.[[CashAccount.Kind]] = 2) THEN
            RAISE EXCEPTION 'a reconciliation session belongs to a bank account (not a cash box)'; END IF;
        RETURN NEW;
    END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reconciliation sessions are closed under READ COMMITTED only'; END IF;
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = OLD.${s("BankAccountId")} FOR NO KEY UPDATE;   -- the same row lock as a match insert: a close and a concurrent match are serialised
    IF NEW.${s("Id")} <> OLD.${s("Id")} OR NEW.${s("BankAccountId")} <> OLD.${s("BankAccountId")} OR NEW.${s("OpenedBy")} <> OLD.${s("OpenedBy")} OR NEW.${s("OpenedAtUtc")} <> OLD.${s("OpenedAtUtc")} THEN
        RAISE EXCEPTION 'the identity of a reconciliation session never changes'; END IF;
    IF NOT (OLD.${s("Status")} = 1 AND NEW.${s("Status")} = 2 AND NEW.${s("Revision")} = OLD.${s("Revision")} + 1) THEN
        RAISE EXCEPTION 'a reconciliation session is only closed (once, revision +1); a closed session never changes'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${s("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reconciliation sessions are never deleted';
END;
$$;
CREATE TRIGGER ${s("TrRow")} BEFORE INSERT OR UPDATE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnGuard")}();
CREATE TRIGGER ${s("TrDelete")} BEFORE DELETE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnRefuse")}();
CREATE TRIGGER ${s("TrTruncate")} BEFORE TRUNCATE ON ${S} FOR EACH STATEMENT EXECUTE FUNCTION ${s("FnRefuse")}();

CREATE TABLE ${M} (
    ${m("Id")} uuid NOT NULL,
    ${m("SessionId")} uuid NOT NULL,
    ${m("BankAccountId")} uuid NOT NULL,
    ${m("StatementLineId")} uuid NOT NULL,
    ${m("JournalLineId")} uuid NOT NULL,
    ${m("MatchedAmount")} numeric(20,4) NOT NULL,
    ${m("MatchedBy")} uuid NOT NULL,
    ${m("MatchedAtUtc")} timestamptz NOT NULL,
    ${m("VoidedBy")} uuid NULL,
    ${m("VoidedAtUtc")} timestamptz NULL,
    CONSTRAINT ${m("Pk")} PRIMARY KEY (${m("Id")}),
    CONSTRAINT ${m("FkSession")} FOREIGN KEY (${m("SessionId")}, ${m("BankAccountId")}) REFERENCES ${S} (${s("Id")}, ${s("BankAccountId")}),
    CONSTRAINT ${m("FkStatementLine")} FOREIGN KEY (${m("StatementLineId")}, ${m("BankAccountId")}) REFERENCES ${L} (${l("Id")}, ${l("BankAccountId")}),
    CONSTRAINT ${m("FkJournalLine")} FOREIGN KEY (${m("JournalLineId")}) REFERENCES ${JL} ([[JournalLine.Id]]),
    CONSTRAINT ${m("CkValues")} CHECK (${m("MatchedAmount")} > 0 AND ((${m("VoidedBy")} IS NULL) = (${m("VoidedAtUtc")} IS NULL)))
);
-- the invariant sums read ACTIVE matches by statement line and by ledger line: partial indexes on exactly those rows
CREATE INDEX ${m("IxStatementLine")} ON ${M} (${m("StatementLineId")}) WHERE ${m("VoidedAtUtc")} IS NULL;
CREATE INDEX ${m("IxJournalLine")} ON ${M} (${m("JournalLineId")}) WHERE ${m("VoidedAtUtc")} IS NULL;
CREATE INDEX ${m("IxSession")} ON ${M} (${m("SessionId")});
CREATE FUNCTION ${m("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    sline numeric;
    scur text;
    jacct uuid;
    jcur text;
    jsigned numeric;
    jstatus smallint;
    bound uuid;
    used numeric;
BEGIN
    IF TG_OP = 'UPDATE' THEN
        -- ONLY the void marker may be set, once, in an open session; like an insert, READ COMMITTED only (a stale snapshot must not see a closed session as open)
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
        IF NEW.${m("Id")} <> OLD.${m("Id")} OR NEW.${m("SessionId")} <> OLD.${m("SessionId")} OR NEW.${m("BankAccountId")} <> OLD.${m("BankAccountId")} OR NEW.${m("StatementLineId")} <> OLD.${m("StatementLineId")}
           OR NEW.${m("JournalLineId")} <> OLD.${m("JournalLineId")} OR NEW.${m("MatchedAmount")} <> OLD.${m("MatchedAmount")} OR NEW.${m("MatchedBy")} <> OLD.${m("MatchedBy")} OR NEW.${m("MatchedAtUtc")} <> OLD.${m("MatchedAtUtc")} THEN
            RAISE EXCEPTION 'a bank match never changes except by being voided'; END IF;
        IF OLD.${m("VoidedAtUtc")} IS NOT NULL OR NEW.${m("VoidedAtUtc")} IS NULL THEN RAISE EXCEPTION 'a bank match is voided once and stays voided'; END IF;
        PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = OLD.${m("BankAccountId")} FOR NO KEY UPDATE;
        IF (SELECT x.${s("Status")} FROM ${S} x WHERE x.${s("Id")} = OLD.${m("SessionId")}) <> 1 THEN RAISE EXCEPTION 'a match of a closed reconciliation session cannot be voided'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.${m("VoidedAtUtc")} IS NOT NULL THEN RAISE EXCEPTION 'a bank match is created active'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${m("BankAccountId")} FOR NO KEY UPDATE;
    SELECT x.${s("Status")} INTO st FROM ${S} x WHERE x.${s("Id")} = NEW.${m("SessionId")} AND x.${s("BankAccountId")} = NEW.${m("BankAccountId")};
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a match belongs to an open reconciliation session of the bank account'; END IF;
    SELECT x.${l("Amount")}, btrim(x.${l("Currency")}) INTO sline, scur FROM ${L} x WHERE x.${l("Id")} = NEW.${m("StatementLineId")} AND x.${l("BankAccountId")} = NEW.${m("BankAccountId")};
    IF sline IS NULL THEN RAISE EXCEPTION 'the statement line belongs to the bank account of the session'; END IF;
    SELECT a.[[CashAccount.AccountId]] INTO bound FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${m("BankAccountId")};
    SELECT j.[[JournalLine.Account]], btrim(j.[[JournalLine.Cur]]), j.[[JournalLine.Debit]] - j.[[JournalLine.Credit]], e.[[JournalEntry.Status]] INTO jacct, jcur, jsigned, jstatus
      FROM ${JL} j JOIN ${JE} e ON e.[[JournalEntry.Id]] = j.[[JournalLine.Entry]] WHERE j.[[JournalLine.Id]] = NEW.${m("JournalLineId")};
    IF jstatus IS NULL THEN RAISE EXCEPTION 'the ledger line does not exist'; END IF;
    IF jstatus <> 4 THEN RAISE EXCEPTION 'only a POSTED ledger line can be matched'; END IF;
    IF jacct <> bound THEN RAISE EXCEPTION 'the ledger line is not on the general-ledger account of the bank account'; END IF;
    IF jcur <> scur THEN RAISE EXCEPTION 'the ledger line and the statement line are in different currencies'; END IF;
    IF jsigned = 0 OR sign(jsigned) <> sign(sline) THEN RAISE EXCEPTION 'the ledger line and the statement line are in opposite directions'; END IF;
    SELECT coalesce(sum(x.${m("MatchedAmount")}), 0) INTO used FROM ${M} x WHERE x.${m("StatementLineId")} = NEW.${m("StatementLineId")} AND x.${m("VoidedAtUtc")} IS NULL;
    IF used + NEW.${m("MatchedAmount")} > abs(sline) THEN RAISE EXCEPTION 'the matches of a statement line would exceed its amount'; END IF;
    SELECT coalesce(sum(x.${m("MatchedAmount")}), 0) INTO used FROM ${M} x WHERE x.${m("JournalLineId")} = NEW.${m("JournalLineId")} AND x.${m("VoidedAtUtc")} IS NULL;
    IF used + NEW.${m("MatchedAmount")} > abs(jsigned) THEN RAISE EXCEPTION 'the matches of a ledger line would exceed its amount'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${m("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank matches are never deleted';
END;
$$;
CREATE TRIGGER ${m("TrRow")} BEFORE INSERT OR UPDATE ON ${M} FOR EACH ROW EXECUTE FUNCTION ${m("FnGuard")}();
CREATE TRIGGER ${m("TrDelete")} BEFORE DELETE ON ${M} FOR EACH ROW EXECUTE FUNCTION ${m("FnRefuse")}();
CREATE TRIGGER ${m("TrTruncate")} BEFORE TRUNCATE ON ${M} FOR EACH STATEMENT EXECUTE FUNCTION ${m("FnRefuse")}();
`,
});
