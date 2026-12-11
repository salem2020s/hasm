#!/usr/bin/env node
// Deterministic generator for the company migration of the "bank reconciliation" tables (Phase 3.20 slice (a): statement imports and lines classified by PostgreSQL with manual review of ambiguous lines, one open session per bank account, matches with the amount invariants, reversal flags;
// pure suggestions: BankReconciliation/StatementMatcher.cs; docs/PHASE-3.20-3.22-B6-NOTES.md).
// NOT AUTHORIZED, BRANCH ONLY: the migration exists ONLY on feature/b6-drafts-local (Class B, ODP-01 B; docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md). Number 0074 is PROVISIONAL (the loader refuses gaps, so this branch does
// NOT load as a standalone company migration set; the final number is allocated by merge order in docs/INTEGRATION-STATUS.md). HASM_MIGRATION_NUMBER=00NN overrides the file number for a scratch run.
// Usage:  node tools/schema/company-0074-bank-reconciliation.cjs --write | --check
const { run } = require("./lib-b6-generator.cjs");
const I = "{{BankStatementImport}}", L = "{{BankStatementLine}}", R = "{{BankLineReview}}", S = "{{BankReconciliationSession}}", M = "{{BankMatch}}", F = "{{BankMatchFlag}}";
const i = (n) => `{{BankStatementImport.${n}}}`, l = (n) => `{{BankStatementLine.${n}}}`, s = (n) => `{{BankReconciliationSession.${n}}}`, m = (n) => `{{BankMatch.${n}}}`, r = (n) => `{{BankLineReview.${n}}}`, f = (n) => `{{BankMatchFlag.${n}}}`;
const CA = "[[CashAccount.Table]]", JL = "[[JournalLine.Table]]", JE = "[[JournalEntry.Table]]";
// NOTE: like the 0044, 0045, 0049, 0066, 0067 and 0069 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template.
run({
  defaultNumber: "0074", slug: "bank_reconciliation", csName: "BankReconciliation", mapName: "BankReconciliationMap", seed: "hasm.company.bank-reconciliation.v1:",
  title: "bank reconciliation (Phase 3.20 slice a)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: bank reconciliation (Phase 3.20 slice a). Forward-only and ADDITIVE: SIX new tables, their guard functions, indexes and triggers, no existing object is replaced or modified, nothing is seeded, runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE only on the close columns of a session, the void columns of a match and the acknowledgement columns of a reversal flag, never DELETE or TRUNCATE).
-- INERT: nothing imports a statement, opens a session or writes a match in production, and NOTHING POSTS: a match is a link between a statement line and an existing POSTED ledger line of the bank account's bound general-ledger
-- account, differences, fees and adjustments are NOT written off here (separate approved documents are an open owner question, ARQ, tolerances and bank file formats are open as well, so none is encoded).
-- OWNER POLICY (2026-12-11), enforced by PostgreSQL as far as a database can: (0) the source of every import is recorded (format 1 CSV, 2 XLSX, 3 MT940, 4 CAMT.053, parser version, file hash) and the ORIGINAL RECORD TEXT of every line is mandatory, tolerance is ZERO (a match is an exact amount at currency precision,
-- nothing is ever written off or adjusted here). (1) NO statement line is ever discarded because its visible values match another line: every supplied line is stored. PostgreSQL itself classifies each new line (the caller cannot choose): ACCEPTED (1), recognised DUPLICATE (2, with the earlier line it repeats)
-- or HELD FOR REVIEW (3, with the line it resembles) from, in order of preference, the stable bank transaction identifier (same account), the statement number plus sequence of the line within it, and the running balance after the line (descriptions are compared trimmed, case-folded and whitespace-normalised,
-- a different balance proves another transaction only when the statement position also differs, contradicting evidence from ANY earlier line holds the line), a line whose visible values match an earlier line of ANOTHER import without decisive evidence is held for MANUAL REVIEW: it cannot be matched until a reviewer
-- records a durable, append-only decision (accept as a distinct transaction, or reject as a duplicate) with a note, by a user other than the importer. (2) ONE open reconciliation session per bank account (Release 1, a unique partial index). (3) A reconciliation is finished in TWO recorded steps: a REVIEW by a user id that is
-- not the opener and not a matcher or voider of the session, only when the session is close-ready (it then accepts no further match or void), and a CLOSE by a user id other than the reviewer who has not acknowledged a reversal flag of it, a closed session and its matches NEVER change. PostgreSQL proves that these are different ids
-- written in separate recorded steps in this order, it can NOT authenticate who a user id really is nor prove that the user holds a permission: the activation slice must bind each id to the authenticated principal and its permission (binding activation condition). (4) When a matched ledger line is later reversed (journal entry status 5), a durable flag records it
-- for acknowledgement (never an automatic void, never a silent edit, acknowledgement by a user other than the closer of the session), a session cannot be reviewed or closed while an active match rests on a reversed ledger line that has no flag, and no session of a bank account can be closed while the account holds an
-- unacknowledged reversal flag of an active match (opening a session is never blocked).
-- WHAT IT IS: (1) statement imports of ONE bank account, unique by file hash (the same file bytes are refused loudly, no line is lost), with an optional statement number, (2) their lines, append-only, in the currency of the bank account, with an
-- optional bank transaction identifier, statement sequence and running balance, (3) review decisions of held lines, (4) reconciliation sessions (open, then closed, forever), (5) matches: statement line to ledger line with a positive matched amount.
-- PostgreSQL judges every match under a per-bank-account row lock (the cash account row, FOR NO KEY UPDATE, READ COMMITTED only): the session is open and belongs to the bank account, the statement line is accepted (or a held line accepted by review), the ledger line is POSTED,
-- on the account the bank account is bound to, in the statement currency and of the same direction as the statement line, the sum of the ACTIVE matches of a statement line never exceeds its amount and the sum of the ACTIVE matches of a ledger line
-- never exceeds its own amount (partial and one-to-many matches are therefore exact and visible). A match is never deleted: it is voided (who, when) while its session is open, which frees its amount, (6) reversal flags.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0074-bank-reconciliation.cjs (logical dictionary: CompanySchema.BankReconciliation.cs). Do not edit by hand: re-run the generator.

CREATE TABLE ${I} (
    ${i("Id")} uuid NOT NULL,
    ${i("BankAccountId")} uuid NOT NULL,
    ${i("FileSha256")} char(64) NOT NULL,
    ${i("StatementNo")} text NULL,
    ${i("SourceFormat")} smallint NOT NULL,
    ${i("ParserVersion")} text NOT NULL,
    ${i("LineCount")} integer NOT NULL,
    ${i("ImportedBy")} uuid NOT NULL,
    ${i("ImportedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${i("Pk")} PRIMARY KEY (${i("Id")}),
    CONSTRAINT ${i("FkAccount")} FOREIGN KEY (${i("BankAccountId")}) REFERENCES ${CA} ([[CashAccount.Id]]),
    CONSTRAINT ${i("UqFile")} UNIQUE (${i("BankAccountId")}, ${i("FileSha256")}),
    CONSTRAINT ${i("UqAccountId")} UNIQUE (${i("Id")}, ${i("BankAccountId")}),
    CONSTRAINT ${i("CkValues")} CHECK (${i("FileSha256")} ~ '^[0-9a-f]{64}$' AND ${i("LineCount")} > 0 AND ${i("SourceFormat")} IN (1, 2, 3, 4) AND ${i("ParserVersion")} = btrim(${i("ParserVersion")}) AND char_length(${i("ParserVersion")}) BETWEEN 1 AND 30
        AND (${i("StatementNo")} IS NULL OR (${i("StatementNo")} = btrim(${i("StatementNo")}) AND char_length(${i("StatementNo")}) BETWEEN 1 AND 50)))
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

-- Disposition: 1 accepted, 2 recognised duplicate (RelatedLineId = the earlier line it repeats), 3 held for manual review (RelatedLineId = the line it resembles). Disposition and Basis are DERIVED BY POSTGRESQL (whatever the caller supplies is overwritten).
-- Basis: 1 new (no candidate), 2 distinct by bank identifier, 3 distinct by running balance AND statement position (both known, both differ), 4 duplicate by bank identifier, 5 duplicate by statement position, 6 duplicate by running balance,
--        7 review: bank identifier reused with other values, 8 review: same visible values and no decisive evidence, 9 review: position and balance evidence contradict (same position with another balance, or the same balance at another position of the same statement).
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
    ${l("Sequence")} integer NULL,
    ${l("RunningBalance")} numeric(20,4) NULL,
    ${l("RawRecord")} text NOT NULL,
    ${l("Disposition")} smallint NOT NULL,
    ${l("Basis")} smallint NOT NULL,
    ${l("RelatedLineId")} uuid NULL,
    CONSTRAINT ${l("Pk")} PRIMARY KEY (${l("Id")}),
    CONSTRAINT ${l("FkImport")} FOREIGN KEY (${l("ImportId")}, ${l("BankAccountId")}) REFERENCES ${I} (${i("Id")}, ${i("BankAccountId")}),
    CONSTRAINT ${l("UqLineNo")} UNIQUE (${l("ImportId")}, ${l("LineNo")}),
    CONSTRAINT ${l("UqAccountId")} UNIQUE (${l("Id")}, ${l("BankAccountId")}),
    CONSTRAINT ${l("FkRelated")} FOREIGN KEY (${l("RelatedLineId")}, ${l("BankAccountId")}) REFERENCES ${L} (${l("Id")}, ${l("BankAccountId")}),
    CONSTRAINT ${l("CkValues")} CHECK (${l("LineNo")} > 0 AND ${l("Amount")} <> 0 AND ${l("Currency")} ~ '^[A-Z]{3}$' AND (${l("Sequence")} IS NULL OR ${l("Sequence")} >= 1) AND char_length(${l("RawRecord")}) BETWEEN 1 AND 4000
        AND ((${l("Disposition")} = 1 AND ${l("Basis")} IN (1, 2, 3) AND ${l("RelatedLineId")} IS NULL)
          OR (${l("Disposition")} = 2 AND ${l("Basis")} IN (4, 5, 6) AND ${l("RelatedLineId")} IS NOT NULL)
          OR (${l("Disposition")} = 3 AND ${l("Basis")} IN (7, 8, 9) AND ${l("RelatedLineId")} IS NOT NULL))
        AND (${l("Reference")} IS NULL OR (${l("Reference")} = btrim(${l("Reference")}) AND char_length(${l("Reference")}) BETWEEN 1 AND 200))
        AND (${l("ExternalId")} IS NULL OR (${l("ExternalId")} = btrim(${l("ExternalId")}) AND char_length(${l("ExternalId")}) BETWEEN 1 AND 200)))
);
-- backstop of the identifier rule: one ACCEPTED line per bank transaction identifier and bank account (a held line is not accepted until a reviewer decides)
CREATE UNIQUE INDEX ${l("UqBankTxn")} ON ${L} (${l("BankAccountId")}, ${l("ExternalId")}) WHERE ${l("ExternalId")} IS NOT NULL AND ${l("Disposition")} = 1;
CREATE INDEX ${l("IxBankTxnAll")} ON ${L} (${l("BankAccountId")}, ${l("ExternalId")}) WHERE ${l("ExternalId")} IS NOT NULL;   -- the identifier lookup of the classification reads held and duplicate lines too
CREATE INDEX ${l("IxVisible")} ON ${L} (${l("BankAccountId")}, ${l("ValueDate")}, ${l("Amount")});
CREATE FUNCTION ${l("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v_cur text;
    v_stmt text;
    v_prior uuid;
    c record;
    v_ncand integer := 0;
    v_ref text;
    v_pos boolean;
    v_posdiff boolean;
    v_samestmt_diffseq boolean;
    v_known boolean;
    v_equal boolean;
    v_dup uuid;
    v_dup_basis smallint;
    v_conflict uuid;
    v_none uuid;
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank statement lines are classified under READ COMMITTED only'; END IF;   -- a stale snapshot would miss lines committed by a concurrent import
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${l("BankAccountId")} FOR NO KEY UPDATE;   -- imports of one bank account are serialised: the classification below sees every earlier line
    SELECT btrim(a.[[CashAccount.Currency]]) INTO v_cur FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${l("BankAccountId")};
    IF v_cur IS DISTINCT FROM btrim(NEW.${l("Currency")}) THEN RAISE EXCEPTION 'a statement line is in the currency of its bank account'; END IF;
    SELECT x.${i("StatementNo")} INTO v_stmt FROM ${I} x WHERE x.${i("Id")} = NEW.${l("ImportId")};
    NEW.${l("RelatedLineId")} := NULL;
    v_ref := CASE WHEN NEW.${l("Reference")} IS NULL THEN NULL ELSE lower(regexp_replace(btrim(NEW.${l("Reference")}), '[[:space:]]+', ' ', 'g')) END;   -- descriptions are compared trimmed, case-folded and whitespace-normalised
    -- 1. the stable bank transaction identifier decides first (equal identifier AND equal date, amount and currency: the same transaction; equal identifier with other values: an anomaly for a human)
    IF NEW.${l("ExternalId")} IS NOT NULL THEN
        SELECT x.${l("Id")} INTO v_prior FROM ${L} x JOIN ${I} i ON i.${i("Id")} = x.${l("ImportId")}
         WHERE x.${l("BankAccountId")} = NEW.${l("BankAccountId")} AND x.${l("ExternalId")} = NEW.${l("ExternalId")} AND x.${l("ValueDate")} = NEW.${l("ValueDate")} AND x.${l("Amount")} = NEW.${l("Amount")}
           AND btrim(x.${l("Currency")}) = btrim(NEW.${l("Currency")}) ORDER BY (x.${l("Disposition")} = 1) DESC, i.${i("ImportedAtUtc")}, x.${l("LineNo")}, x.${l("Id")} LIMIT 1;
        IF v_prior IS NOT NULL THEN NEW.${l("Disposition")} := 2; NEW.${l("Basis")} := 4; NEW.${l("RelatedLineId")} := v_prior; RETURN NEW; END IF;
        SELECT x.${l("Id")} INTO v_prior FROM ${L} x JOIN ${I} i ON i.${i("Id")} = x.${l("ImportId")}
         WHERE x.${l("BankAccountId")} = NEW.${l("BankAccountId")} AND x.${l("ExternalId")} = NEW.${l("ExternalId")} ORDER BY (x.${l("Disposition")} = 1) DESC, i.${i("ImportedAtUtc")}, x.${l("LineNo")}, x.${l("Id")} LIMIT 1;
        IF v_prior IS NOT NULL THEN NEW.${l("Disposition")} := 3; NEW.${l("Basis")} := 7; NEW.${l("RelatedLineId")} := v_prior; RETURN NEW; END IF;
    END IF;
    -- 2. lines of EARLIER imports with the same visible values (two identical lines inside ONE file are two rows of that file and are both accepted); two different identifiers are different transactions
    FOR c IN SELECT x.${l("Id")} AS id, x.${l("ExternalId")} AS ext, x.${l("Sequence")} AS seq, x.${l("RunningBalance")} AS bal, i.${i("StatementNo")} AS stmt
               FROM ${L} x JOIN ${I} i ON i.${i("Id")} = x.${l("ImportId")}
              WHERE x.${l("BankAccountId")} = NEW.${l("BankAccountId")} AND x.${l("ImportId")} <> NEW.${l("ImportId")} AND x.${l("Disposition")} IN (1, 3)
                AND x.${l("ValueDate")} = NEW.${l("ValueDate")} AND x.${l("Amount")} = NEW.${l("Amount")} AND btrim(x.${l("Currency")}) = btrim(NEW.${l("Currency")}) AND (CASE WHEN x.${l("Reference")} IS NULL THEN NULL ELSE lower(regexp_replace(btrim(x.${l("Reference")}), '[[:space:]]+', ' ', 'g')) END) IS NOT DISTINCT FROM v_ref
              ORDER BY i.${i("ImportedAtUtc")}, x.${l("LineNo")}, x.${l("Id")}
    LOOP
        IF NEW.${l("ExternalId")} IS NOT NULL AND c.ext IS NOT NULL THEN CONTINUE; END IF;
        v_ncand := v_ncand + 1;
        v_pos := v_stmt IS NOT NULL AND c.stmt IS NOT NULL AND v_stmt = c.stmt AND NEW.${l("Sequence")} IS NOT NULL AND c.seq IS NOT NULL AND NEW.${l("Sequence")} = c.seq;                    -- same statement number and sequence
        v_posdiff := v_stmt IS NOT NULL AND c.stmt IS NOT NULL AND NEW.${l("Sequence")} IS NOT NULL AND c.seq IS NOT NULL AND NOT v_pos;                                                         -- the position is known on both sides and differs
        v_samestmt_diffseq := v_posdiff AND v_stmt = c.stmt;
        v_known := NEW.${l("RunningBalance")} IS NOT NULL AND c.bal IS NOT NULL;
        v_equal := v_known AND NEW.${l("RunningBalance")} = c.bal;
        IF v_equal THEN
            IF v_samestmt_diffseq THEN
                IF v_conflict IS NULL THEN v_conflict := c.id; END IF;    -- the same balance at another position of the same statement: contradicting evidence, a human decides
            ELSIF v_dup IS NULL THEN v_dup := c.id; v_dup_basis := CASE WHEN v_pos THEN 5 ELSE 6 END; END IF;
        ELSIF v_pos THEN
            IF v_known THEN
                IF v_conflict IS NULL THEN v_conflict := c.id; END IF;    -- the same position with another balance: contradicting evidence
            ELSIF v_dup IS NULL THEN v_dup := c.id; v_dup_basis := 5; END IF;
        ELSIF v_known AND v_posdiff THEN
            NULL;   -- another balance AND another statement position: decisive evidence of a DIFFERENT transaction
        ELSIF v_none IS NULL THEN
            v_none := c.id;   -- anything else (no balance, or another balance without a comparable position) is not decisive
        END IF;
    END LOOP;
    IF v_conflict IS NOT NULL THEN NEW.${l("Disposition")} := 3; NEW.${l("Basis")} := 9; NEW.${l("RelatedLineId")} := v_conflict;   -- contradicting evidence from ANY earlier line takes precedence over a duplicate verdict from another
    ELSIF v_dup IS NOT NULL THEN NEW.${l("Disposition")} := 2; NEW.${l("Basis")} := v_dup_basis; NEW.${l("RelatedLineId")} := v_dup;
    ELSIF v_none IS NOT NULL THEN NEW.${l("Disposition")} := 3; NEW.${l("Basis")} := 8; NEW.${l("RelatedLineId")} := v_none;
    ELSE NEW.${l("Disposition")} := 1; NEW.${l("Basis")} := CASE WHEN v_ncand > 0 THEN 3 WHEN NEW.${l("ExternalId")} IS NOT NULL THEN 2 ELSE 1 END; END IF;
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

-- the durable, append-only decision of a human on a line held for review (Decision 1 = a distinct transaction: it may be matched; 2 = a duplicate: it never can); one decision per line, final
CREATE TABLE ${R} (
    ${r("Id")} uuid NOT NULL,
    ${r("BankAccountId")} uuid NOT NULL,
    ${r("StatementLineId")} uuid NOT NULL,
    ${r("Decision")} smallint NOT NULL,
    ${r("Note")} text NOT NULL,
    ${r("DecidedBy")} uuid NOT NULL,
    ${r("DecidedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${r("Pk")} PRIMARY KEY (${r("Id")}),
    CONSTRAINT ${r("FkLine")} FOREIGN KEY (${r("StatementLineId")}, ${r("BankAccountId")}) REFERENCES ${L} (${l("Id")}, ${l("BankAccountId")}),
    CONSTRAINT ${r("UqLine")} UNIQUE (${r("StatementLineId")}),
    CONSTRAINT ${r("CkValues")} CHECK (${r("Decision")} IN (1, 2) AND ${r("Note")} = btrim(${r("Note")}) AND char_length(${r("Note")}) BETWEEN 1 AND 500)
);
CREATE FUNCTION ${r("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM ${L} x WHERE x.${l("Id")} = NEW.${r("StatementLineId")} AND x.${l("BankAccountId")} = NEW.${r("BankAccountId")} AND x.${l("Disposition")} = 3) THEN
        RAISE EXCEPTION 'only a statement line held for review can be decided'; END IF;
    IF EXISTS (SELECT 1 FROM ${L} x JOIN ${I} i ON i.${i("Id")} = x.${l("ImportId")} WHERE x.${l("Id")} = NEW.${r("StatementLineId")} AND i.${i("ImportedBy")} = NEW.${r("DecidedBy")}) THEN
        RAISE EXCEPTION 'the importer of a statement line cannot decide it (an independent reviewer is required)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${r("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank line review decisions are append-only';
END;
$$;
CREATE TRIGGER ${r("TrRow")} BEFORE INSERT ON ${R} FOR EACH ROW EXECUTE FUNCTION ${r("FnGuard")}();
CREATE TRIGGER ${r("TrUpdate")} BEFORE UPDATE ON ${R} FOR EACH ROW EXECUTE FUNCTION ${r("FnRefuse")}();
CREATE TRIGGER ${r("TrDelete")} BEFORE DELETE ON ${R} FOR EACH ROW EXECUTE FUNCTION ${r("FnRefuse")}();
CREATE TRIGGER ${r("TrTruncate")} BEFORE TRUNCATE ON ${R} FOR EACH STATEMENT EXECUTE FUNCTION ${r("FnRefuse")}();

CREATE TABLE ${S} (
    ${s("Id")} uuid NOT NULL,
    ${s("BankAccountId")} uuid NOT NULL,
    ${s("Status")} smallint NOT NULL,
    ${s("OpenedBy")} uuid NOT NULL,
    ${s("OpenedAtUtc")} timestamptz NOT NULL,
    ${s("ClosedBy")} uuid NULL,
    ${s("ClosedAtUtc")} timestamptz NULL,
    ${s("ReviewedBy")} uuid NULL,
    ${s("ReviewedAtUtc")} timestamptz NULL,
    ${s("Revision")} bigint NOT NULL,
    CONSTRAINT ${s("Pk")} PRIMARY KEY (${s("Id")}),
    CONSTRAINT ${s("FkAccount")} FOREIGN KEY (${s("BankAccountId")}) REFERENCES ${CA} ([[CashAccount.Id]]),
    CONSTRAINT ${s("UqAccountId")} UNIQUE (${s("Id")}, ${s("BankAccountId")}),
    CONSTRAINT ${s("CkValues")} CHECK (${s("Revision")} >= 1 AND ${s("Status")} IN (1, 2) AND ((${s("Status")} = 2) = (${s("ClosedBy")} IS NOT NULL AND ${s("ClosedAtUtc")} IS NOT NULL))
        AND ((${s("ClosedBy")} IS NULL) = (${s("ClosedAtUtc")} IS NULL))
        AND (${s("Status")} <> 2 OR ${s("ReviewedBy")} IS NOT NULL) AND ((${s("ReviewedBy")} IS NULL) = (${s("ReviewedAtUtc")} IS NULL))
        AND (${s("ReviewedBy")} IS NULL OR (${s("ReviewedBy")} <> ${s("OpenedBy")} AND ${s("ReviewedBy")} IS DISTINCT FROM ${s("ClosedBy")})))
);
-- Release 1: ONE open reconciliation session per bank account
CREATE UNIQUE INDEX ${s("UqOpen")} ON ${S} (${s("BankAccountId")}) WHERE ${s("Status")} = 1;
CREATE FUNCTION ${s("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${s("Status")} <> 1 OR NEW.${s("Revision")} <> 1 OR NEW.${s("ReviewedBy")} IS NOT NULL THEN RAISE EXCEPTION 'a reconciliation session starts open, unreviewed, at revision 1'; END IF;
        IF NOT EXISTS (SELECT 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${s("BankAccountId")} AND a.[[CashAccount.Kind]] = 2) THEN
            RAISE EXCEPTION 'a reconciliation session belongs to a bank account (not a cash box)'; END IF;
        RETURN NEW;
    END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reconciliation sessions are closed under READ COMMITTED only'; END IF;
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = OLD.${s("BankAccountId")} FOR NO KEY UPDATE;   -- the same row lock as a match insert: a close and a concurrent match are serialised
    IF NEW.${s("Id")} <> OLD.${s("Id")} OR NEW.${s("BankAccountId")} <> OLD.${s("BankAccountId")} OR NEW.${s("OpenedBy")} <> OLD.${s("OpenedBy")} OR NEW.${s("OpenedAtUtc")} <> OLD.${s("OpenedAtUtc")} THEN
        RAISE EXCEPTION 'the identity of a reconciliation session never changes'; END IF;
    -- two steps, each its own recorded action: (1) REVIEW by another user while the session is open (status stays open), (2) CLOSE by a user other than the reviewer; a closed session never changes
    IF NOT (OLD.${s("Status")} = 1 AND NEW.${s("Status")} IN (1, 2) AND NEW.${s("Revision")} = OLD.${s("Revision")} + 1) THEN
        RAISE EXCEPTION 'a reconciliation session is reviewed once and then closed once (revision +1 each); a closed session never changes'; END IF;
    IF NEW.${s("Status")} = 1 THEN
        IF OLD.${s("ReviewedBy")} IS NOT NULL OR NEW.${s("ReviewedBy")} IS NULL THEN RAISE EXCEPTION 'a reconciliation session is reviewed once while it is open'; END IF;
        IF NEW.${s("ReviewedBy")} = OLD.${s("OpenedBy")} OR EXISTS (SELECT 1 FROM ${M} m WHERE m.${m("SessionId")} = OLD.${s("Id")} AND (m.${m("MatchedBy")} = NEW.${s("ReviewedBy")} OR m.${m("VoidedBy")} = NEW.${s("ReviewedBy")})) THEN
            RAISE EXCEPTION 'the independent reviewer of a session cannot be the user who opened it or matched or voided in it'; END IF;
    ELSE
        IF OLD.${s("ReviewedBy")} IS NULL THEN RAISE EXCEPTION 'a reconciliation session is closed only after its independent review'; END IF;
        IF NEW.${s("ReviewedBy")} IS DISTINCT FROM OLD.${s("ReviewedBy")} OR NEW.${s("ReviewedAtUtc")} IS DISTINCT FROM OLD.${s("ReviewedAtUtc")} THEN RAISE EXCEPTION 'the review of a session never changes'; END IF;
        IF NEW.${s("ClosedBy")} = OLD.${s("ReviewedBy")} THEN RAISE EXCEPTION 'a reconciliation session is closed by a user other than its independent reviewer'; END IF;
        IF EXISTS (SELECT 1 FROM ${F} f JOIN ${M} m ON m.${m("Id")} = f.${f("MatchId")} WHERE m.${m("SessionId")} = OLD.${s("Id")} AND f.${f("ReviewedBy")} = NEW.${s("ClosedBy")}) THEN
            RAISE EXCEPTION 'the closer of a session cannot have acknowledged a reversal flag of it'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM ${M} m JOIN ${JL} j ON j.[[JournalLine.Id]] = m.${m("JournalLineId")} JOIN ${JE} e ON e.[[JournalEntry.Id]] = j.[[JournalLine.Entry]]
                WHERE m.${m("SessionId")} = OLD.${s("Id")} AND m.${m("VoidedAtUtc")} IS NULL AND e.[[JournalEntry.Status]] <> 4
                  AND NOT EXISTS (SELECT 1 FROM ${F} f WHERE f.${f("MatchId")} = m.${m("Id")})) THEN
        RAISE EXCEPTION 'a session with an active match on a reversed ledger line that has no reversal flag yet cannot be closed (run the reversal scan)'; END IF;
    -- an unacknowledged reversal flag of ANY active match of the bank account does not block opening a session but blocks closing the next one (a voided match needs no acknowledgement)
    IF EXISTS (SELECT 1 FROM ${F} f JOIN ${M} m ON m.${m("Id")} = f.${f("MatchId")} WHERE f.${f("BankAccountId")} = OLD.${s("BankAccountId")} AND f.${f("Status")} = 1 AND m.${m("VoidedAtUtc")} IS NULL) THEN
        RAISE EXCEPTION 'a bank account with an unacknowledged reversal flag cannot close a reconciliation session'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${s("FnLock")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${s("BankAccountId")} FOR NO KEY UPDATE;   -- a concurrent open waits for the first and then meets the unique index with a clear refusal
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${s("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reconciliation sessions are never deleted';
END;
$$;
CREATE TRIGGER ${s("TrLock")} BEFORE INSERT ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnLock")}();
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
    CONSTRAINT ${m("UqAccountId")} UNIQUE (${m("Id")}, ${m("BankAccountId")}),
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
    sdisp smallint;
    rvw uuid;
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
        IF EXISTS (SELECT 1 FROM ${S} x WHERE x.${s("Id")} = OLD.${m("SessionId")} AND x.${s("ReviewedBy")} IS NOT NULL) THEN RAISE EXCEPTION 'a reviewed session accepts no change of its matches'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.${m("VoidedAtUtc")} IS NOT NULL THEN RAISE EXCEPTION 'a bank match is created active'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'bank matches are written under READ COMMITTED only'; END IF;
    PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${m("BankAccountId")} FOR NO KEY UPDATE;
    SELECT x.${s("Status")}, x.${s("ReviewedBy")} INTO st, rvw FROM ${S} x WHERE x.${s("Id")} = NEW.${m("SessionId")} AND x.${s("BankAccountId")} = NEW.${m("BankAccountId")};
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a match belongs to an open reconciliation session of the bank account'; END IF;
    IF rvw IS NOT NULL THEN RAISE EXCEPTION 'a reviewed session accepts no further matches'; END IF;
    SELECT x.${l("Amount")}, btrim(x.${l("Currency")}), x.${l("Disposition")} INTO sline, scur, sdisp FROM ${L} x WHERE x.${l("Id")} = NEW.${m("StatementLineId")} AND x.${l("BankAccountId")} = NEW.${m("BankAccountId")};
    IF sline IS NULL THEN RAISE EXCEPTION 'the statement line belongs to the bank account of the session'; END IF;
    IF sdisp = 2 THEN RAISE EXCEPTION 'a statement line recognised as a duplicate cannot be matched'; END IF;
    IF sdisp = 3 AND NOT EXISTS (SELECT 1 FROM ${R} rv WHERE rv.${r("StatementLineId")} = NEW.${m("StatementLineId")} AND rv.${r("Decision")} = 1) THEN
        RAISE EXCEPTION 'a statement line held for review cannot be matched until a reviewer accepts it as a distinct transaction'; END IF;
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

-- the durable record that an ACTIVE match (of a closed or an open session) now rests on a ledger line whose journal entry was reversed (status 5). The match itself and its closed session are NEVER changed; a human acknowledges the flag once, with a note.
CREATE TABLE ${F} (
    ${f("Id")} uuid NOT NULL,
    ${f("MatchId")} uuid NOT NULL,
    ${f("BankAccountId")} uuid NOT NULL,
    ${f("Status")} smallint NOT NULL,
    ${f("RecordedBy")} uuid NOT NULL,
    ${f("RecordedAtUtc")} timestamptz NOT NULL,
    ${f("ReviewedBy")} uuid NULL,
    ${f("ReviewedAtUtc")} timestamptz NULL,
    ${f("ReviewNote")} text NULL,
    CONSTRAINT ${f("Pk")} PRIMARY KEY (${f("Id")}),
    CONSTRAINT ${f("FkMatch")} FOREIGN KEY (${f("MatchId")}, ${f("BankAccountId")}) REFERENCES ${M} (${m("Id")}, ${m("BankAccountId")}),
    CONSTRAINT ${f("UqMatch")} UNIQUE (${f("MatchId")}),
    CONSTRAINT ${f("CkValues")} CHECK (${f("Status")} IN (1, 2) AND ((${f("Status")} = 2) = (${f("ReviewedBy")} IS NOT NULL AND ${f("ReviewedAtUtc")} IS NOT NULL AND ${f("ReviewNote")} IS NOT NULL))
        AND ((${f("ReviewedBy")} IS NULL) = (${f("ReviewedAtUtc")} IS NULL)) AND (${f("ReviewNote")} IS NULL OR (${f("ReviewNote")} = btrim(${f("ReviewNote")}) AND char_length(${f("ReviewNote")}) BETWEEN 1 AND 500)))
);
CREATE FUNCTION ${f("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${f("Status")} <> 1 THEN RAISE EXCEPTION 'a reversal flag starts open'; END IF;
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'reversal flags are written under READ COMMITTED only'; END IF;
        PERFORM 1 FROM ${CA} a WHERE a.[[CashAccount.Id]] = NEW.${f("BankAccountId")} FOR NO KEY UPDATE;
        IF NOT EXISTS (SELECT 1 FROM ${M} m JOIN ${JL} j ON j.[[JournalLine.Id]] = m.${m("JournalLineId")} JOIN ${JE} e ON e.[[JournalEntry.Id]] = j.[[JournalLine.Entry]]
                        WHERE m.${m("Id")} = NEW.${f("MatchId")} AND m.${m("BankAccountId")} = NEW.${f("BankAccountId")} AND m.${m("VoidedAtUtc")} IS NULL AND e.[[JournalEntry.Status]] = 5) THEN
            RAISE EXCEPTION 'a reversal flag records an active match whose ledger line was reversed'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.${f("Id")} <> OLD.${f("Id")} OR NEW.${f("MatchId")} <> OLD.${f("MatchId")} OR NEW.${f("BankAccountId")} <> OLD.${f("BankAccountId")} OR NEW.${f("RecordedBy")} <> OLD.${f("RecordedBy")} OR NEW.${f("RecordedAtUtc")} <> OLD.${f("RecordedAtUtc")} THEN
        RAISE EXCEPTION 'the identity of a reversal flag never changes'; END IF;
    IF NOT (OLD.${f("Status")} = 1 AND NEW.${f("Status")} = 2) THEN RAISE EXCEPTION 'a reversal flag is acknowledged once and never changes afterwards'; END IF;
    IF EXISTS (SELECT 1 FROM ${M} m JOIN ${S} x ON x.${s("Id")} = m.${m("SessionId")} WHERE m.${m("Id")} = OLD.${f("MatchId")} AND x.${s("ClosedBy")} = NEW.${f("ReviewedBy")}) THEN
        RAISE EXCEPTION 'the closer of a reconciliation session cannot acknowledge a reversal flag of it (an independent reviewer is required)'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${f("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'bank reversal flags are never deleted';
END;
$$;
CREATE TRIGGER ${f("TrRow")} BEFORE INSERT OR UPDATE ON ${F} FOR EACH ROW EXECUTE FUNCTION ${f("FnGuard")}();
CREATE TRIGGER ${f("TrDelete")} BEFORE DELETE ON ${F} FOR EACH ROW EXECUTE FUNCTION ${f("FnRefuse")}();
CREATE TRIGGER ${f("TrTruncate")} BEFORE TRUNCATE ON ${F} FOR EACH STATEMENT EXECUTE FUNCTION ${f("FnRefuse")}();
`,
});
