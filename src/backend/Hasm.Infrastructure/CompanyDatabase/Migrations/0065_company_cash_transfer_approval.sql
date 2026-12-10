-- Migration 0065: cash transfer APPROVAL, official number, journal entry link and voiding (Phase 3.14 slice S3b; decisions D-157, D-211, D-212, D-213, D-214, D-259, D-522), INERT behind the D-214 review gate.
-- Forward-only and ADDITIVE: two new tables with their guards and new guard functions and triggers on the journal entry table and the journal line table. NO existing function, trigger, constraint, table, column or row is replaced,
-- dropped or modified (the guards of migrations 0041 and 0064 stay byte-identical, so the status machine of a transfer is still draft, submitted, cancelled: approval is recorded in its OWN append-only table and is DERIVED, the
-- transfer row never moves); nothing is seeded or backfilled. The D-214 review table and the gate function of migration 0064 are REUSED (one gate for all cash and bank posting); this migration creates no review table and no way to write one.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0065-cash-transfer-approval.cjs (logical dictionary: CompanySchema.CashTransferApproval.cs). Do not edit by hand: re-run the generator.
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

CREATE TABLE t_89128cf3 (
    c_4d85de3e uuid NOT NULL,
    c_d32ec5fb bigint NOT NULL,   -- the revision the approver saw and approved
    c_4e995b96 uuid NOT NULL,
    c_27a747dc timestamptz NOT NULL,
    c_ae427168 varchar(64) NOT NULL,
    c_ea950fce uuid NOT NULL,
    c_aa6c5523 uuid NOT NULL,
    c_0775dfe2 numeric(20,4) NOT NULL,
    CONSTRAINT k_4c9a5636 PRIMARY KEY (c_4d85de3e),
    CONSTRAINT k_9af50ebc FOREIGN KEY (c_4d85de3e) REFERENCES t_b5d6eb2f (c_37279218),
    CONSTRAINT k_6af770b8 FOREIGN KEY (c_ea950fce) REFERENCES t_4b5bb222 (c_cae1c56a),
    CONSTRAINT k_77c87db4 FOREIGN KEY (c_aa6c5523) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_bc6be204 CHECK (c_d32ec5fb > 0 AND c_0775dfe2 > 0 AND c_ae427168 = btrim(c_ae427168) AND char_length(c_ae427168) >= 1)
);
CREATE UNIQUE INDEX k_6ea77687 ON t_89128cf3 (c_aa6c5523);
CREATE UNIQUE INDEX k_04a70cf5 ON t_89128cf3 (c_ae427168);

CREATE FUNCTION f_a2858a91() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    t record;
    j record;
    gl_from uuid;
    gl_to uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash transfer approvals are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer approvals are append-only'; END IF;
    IF NOT f_87dee441() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;
    -- the share lock conflicts with a concurrent cancellation of the transfer: an approval never commits beside it
    SELECT d.c_1fb99264 AS status, d.c_3992bcd8 AS revision, d.c_e03a8ba6 AS from_account, d.c_e006f3df AS to_account, d.c_be588432 AS branch,
           d.c_e7c01e44 AS ccy, d.c_d8920f87 AS tdate, d.c_3af82b47 AS amount, d.c_c452b36e AS created_by, d.c_398383f8 AS updated_by,
           d.c_58aa673f AS submitted_by
      INTO t FROM t_b5d6eb2f d WHERE d.c_37279218 = NEW.c_4d85de3e FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_transfer_not_found'; END IF;
    IF t.status <> 2 THEN RAISE EXCEPTION 'cash_transfer_not_submitted'; END IF;
    IF t.revision <> NEW.c_d32ec5fb THEN RAISE EXCEPTION 'cash_transfer_revision_mismatch'; END IF;
    IF t.submitted_by IS NULL OR NEW.c_4e995b96 IN (t.created_by, t.updated_by, t.submitted_by) THEN RAISE EXCEPTION 'cash_transfer_approver_not_independent'; END IF;
    IF NEW.c_0775dfe2 <> t.amount THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    -- the account rules of a draft are checked again (an account can change after submission)
    PERFORM f_d2eac0a0(t.from_account, t.to_account, t.branch, t.ccy);
    SELECT c.c_320d83b3 INTO gl_from FROM t_1f78861e c WHERE c.c_a448c834 = t.from_account;
    SELECT c.c_320d83b3 INTO gl_to FROM t_1f78861e c WHERE c.c_a448c834 = t.to_account;
    IF gl_from IS NULL OR gl_to IS NULL OR gl_from = gl_to THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    -- the journal entry: a draft ordinary entry with the transfer's key, branch and date and a base total equal to the amount
    SELECT e.c_4e4c6448 AS status, e.c_9882fcfa AS key, e.c_59a672dc AS branch, e.c_4cb99522 AS edate, e.c_225ac5cd AS base_total, e.c_960dbf25 AS etype
      INTO j FROM t_f3158869 e WHERE e.c_14f317c6 = NEW.c_aa6c5523;
    IF NOT FOUND OR j.key IS DISTINCT FROM 'cashtransfer:' || NEW.c_4d85de3e::text OR j.status <> 1 OR j.etype <> 1 OR j.branch IS DISTINCT FROM t.branch OR j.edate IS DISTINCT FROM t.tdate OR j.base_total <> t.amount THEN
        RAISE EXCEPTION 'cash_transfer_entry_mismatch';
    END IF;
    -- the lines: EXACTLY two, the debit of the amount on the target account's ledger account and the credit of the amount on the source account's; nothing else
    IF (SELECT count(*) FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_aa6c5523) <> 2 THEN RAISE EXCEPTION 'cash_transfer_entry_mismatch'; END IF;
    IF (SELECT count(*) FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_aa6c5523 AND y.c_e6bfb072 = gl_to AND y.c_c560d388 = t.amount AND y.c_03200b86 = 0) <> 1
       OR (SELECT count(*) FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_aa6c5523 AND y.c_e6bfb072 = gl_from AND y.c_03200b86 = t.amount AND y.c_c560d388 = 0) <> 1 THEN
        RAISE EXCEPTION 'cash_transfer_entry_mismatch';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_4d942c4b BEFORE INSERT OR UPDATE OR DELETE ON t_89128cf3 FOR EACH ROW EXECUTE FUNCTION f_a2858a91();
CREATE TRIGGER r_c81b7d47 BEFORE TRUNCATE ON t_89128cf3 FOR EACH STATEMENT EXECUTE FUNCTION f_a2858a91();
REVOKE ALL ON TABLE t_89128cf3 FROM PUBLIC;

-- an approved transfer is final: its row cannot change any more (it is never removed either: migration 0041), so it can neither be cancelled nor edited and the approval is never taken back
CREATE FUNCTION f_b118f0c2() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM t_89128cf3 a WHERE a.c_4d85de3e = OLD.c_37279218) THEN RAISE EXCEPTION 'cash_transfer_approved_is_final'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_877a5ba8 BEFORE UPDATE ON t_b5d6eb2f FOR EACH ROW EXECUTE FUNCTION f_b118f0c2();

CREATE TABLE t_41825cda (
    c_2b7f3f1d uuid NOT NULL,
    c_7b5a4c82 smallint NOT NULL,   -- 1 voided (the pending draft entry was cancelled), 2 reversed (the posted entry was reversed by a reversal entry)
    c_0c9971ac varchar(500) NOT NULL,
    c_7da2d5c5 uuid NOT NULL,
    c_7ca68025 timestamptz NOT NULL,
    c_a7dfac14 uuid NULL,
    CONSTRAINT k_900a06b6 PRIMARY KEY (c_2b7f3f1d),
    CONSTRAINT k_2798e689 FOREIGN KEY (c_2b7f3f1d) REFERENCES t_89128cf3 (c_4d85de3e),
    CONSTRAINT k_67cdb1e0 FOREIGN KEY (c_a7dfac14) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_4a90e292 CHECK (((c_7b5a4c82 = 1 AND c_a7dfac14 IS NULL) OR (c_7b5a4c82 = 2 AND c_a7dfac14 IS NOT NULL))
        AND c_0c9971ac ~ '[^[:space:]]')
);
CREATE UNIQUE INDEX k_0de04c61 ON t_41825cda (c_a7dfac14);

CREATE FUNCTION f_dcea2475() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
    s smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash transfer voids are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer voids are append-only'; END IF;
    SELECT a.c_aa6c5523 INTO entry_id FROM t_89128cf3 a WHERE a.c_4d85de3e = NEW.c_2b7f3f1d;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_transfer_not_approved'; END IF;
    -- the share lock conflicts with a concurrent posting or cancellation of the entry: the status read here is final for this transaction
    SELECT e.c_4e4c6448 INTO s FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id FOR SHARE;
    IF NEW.c_7b5a4c82 = 1 AND s NOT IN (1, 2, 3) THEN RAISE EXCEPTION 'cash_transfer_entry_not_pending'; END IF;
    IF NEW.c_7b5a4c82 = 2 AND s <> 4 THEN RAISE EXCEPTION 'cash_transfer_entry_not_posted'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_5912833e BEFORE INSERT OR UPDATE OR DELETE ON t_41825cda FOR EACH ROW EXECUTE FUNCTION f_dcea2475();
CREATE TRIGGER r_d4c57687 BEFORE TRUNCATE ON t_41825cda FOR EACH STATEMENT EXECUTE FUNCTION f_dcea2475();
REVOKE ALL ON TABLE t_41825cda FROM PUBLIC;

-- when the transaction commits a void row is coherent with the journal: kind 1 has its entry cancelled, kind 2 names a reversal entry of that entry that is not cancelled
CREATE FUNCTION f_77e85c44() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
BEGIN
    SELECT a.c_aa6c5523 INTO entry_id FROM t_89128cf3 a WHERE a.c_4d85de3e = NEW.c_2b7f3f1d;
    IF NEW.c_7b5a4c82 = 1 AND NOT EXISTS (SELECT 1 FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id AND e.c_4e4c6448 = 6) THEN RAISE EXCEPTION 'cash_transfer_void_incoherent'; END IF;
    IF NEW.c_7b5a4c82 = 2 AND NOT EXISTS (SELECT 1 FROM t_f3158869 e WHERE e.c_14f317c6 = NEW.c_a7dfac14 AND e.c_960dbf25 = 2
          AND e.c_e11acf50 = entry_id AND e.c_4e4c6448 <> 6) THEN RAISE EXCEPTION 'cash_transfer_void_incoherent'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_bb31604b AFTER INSERT ON t_41825cda DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_77e85c44();

-- the journal entry of a transfer (and the reversal entry of such an entry) is changed only through the transfer: no edit of its header, no cancellation without the kind 1 void row, a reversal entry is never cancelled
CREATE FUNCTION f_ee979726() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    owned boolean;
BEGIN
    IF OLD.c_9882fcfa IS NOT NULL AND left(OLD.c_9882fcfa, 13) = 'cashtransfer:' THEN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
        IF NEW.c_9882fcfa IS DISTINCT FROM OLD.c_9882fcfa OR NEW.c_41c437ea IS DISTINCT FROM OLD.c_41c437ea OR NEW.c_4cb99522 IS DISTINCT FROM OLD.c_4cb99522
           OR NEW.c_59a672dc IS DISTINCT FROM OLD.c_59a672dc OR NEW.c_225ac5cd IS DISTINCT FROM OLD.c_225ac5cd OR NEW.c_a05818cd IS DISTINCT FROM OLD.c_a05818cd
           OR NEW.c_960dbf25 IS DISTINCT FROM OLD.c_960dbf25 THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
        IF NEW.c_4e4c6448 = 6 AND OLD.c_4e4c6448 <> 6
           AND NOT EXISTS (SELECT 1 FROM t_89128cf3 a JOIN t_41825cda d ON d.c_2b7f3f1d = a.c_4d85de3e WHERE a.c_aa6c5523 = OLD.c_14f317c6 AND d.c_7b5a4c82 = 1) THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
        RETURN NEW;
    END IF;
    IF OLD.c_960dbf25 = 2 AND OLD.c_e11acf50 IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM t_89128cf3 a WHERE a.c_aa6c5523 = OLD.c_e11acf50) INTO owned;
        IF owned THEN
            IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
            IF NEW.c_4e4c6448 = 6 OR NEW.c_4cb99522 IS DISTINCT FROM OLD.c_4cb99522 OR NEW.c_e11acf50 IS DISTINCT FROM OLD.c_e11acf50
               OR NEW.c_225ac5cd IS DISTINCT FROM OLD.c_225ac5cd OR NEW.c_a05818cd IS DISTINCT FROM OLD.c_a05818cd THEN
                RAISE EXCEPTION 'cash_transfer_entry_protected';
            END IF;
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;   -- a BEFORE DELETE trigger that returns NULL silently cancels the delete (and would hide the refusal of the older guard)
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_33322b7d BEFORE UPDATE OR DELETE ON t_f3158869 FOR EACH ROW EXECUTE FUNCTION f_ee979726();

-- when the transaction commits: an entry under a transfer key has its approval row (so one entry per transfer, ever), and a reversal entry of a transfer's entry has its kind 2 void row
CREATE FUNCTION f_204cda1e() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_9882fcfa IS NOT NULL AND left(NEW.c_9882fcfa, 13) = 'cashtransfer:' THEN
        IF NOT EXISTS (SELECT 1 FROM t_89128cf3 a WHERE a.c_aa6c5523 = NEW.c_14f317c6 AND 'cashtransfer:' || a.c_4d85de3e::text = NEW.c_9882fcfa) THEN
            RAISE EXCEPTION 'cash_transfer_entry_without_approval';
        END IF;
    ELSIF NEW.c_960dbf25 = 2 AND NEW.c_e11acf50 IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM t_89128cf3 a WHERE a.c_aa6c5523 = NEW.c_e11acf50)
           AND NOT EXISTS (SELECT 1 FROM t_41825cda d WHERE d.c_a7dfac14 = NEW.c_14f317c6 AND d.c_7b5a4c82 = 2) THEN
            RAISE EXCEPTION 'cash_transfer_entry_protected';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_9f6e8377 AFTER INSERT ON t_f3158869 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_204cda1e();

-- the lines of a transfer's entry are never changed, removed or ADDED once the approval row exists (an edit of a draft entry rewrites its lines: refused here as well as in the service). The cash account row share lock that
-- every journal line insert takes (migration 0064) already couples a line on a cash account's ledger account to the D-213 funds check, so this migration adds no lock of its own.
CREATE FUNCTION f_610f5fde() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    k varchar;
    entry_id uuid;
BEGIN
    IF TG_OP = 'INSERT' THEN
        entry_id := NEW.c_39596059;
        SELECT e.c_9882fcfa INTO k FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id;
        IF k IS NOT NULL AND left(k, 13) = 'cashtransfer:' AND EXISTS (SELECT 1 FROM t_89128cf3 a WHERE a.c_aa6c5523 = entry_id) THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
        RETURN NEW;
    END IF;
    SELECT e.c_9882fcfa INTO k FROM t_f3158869 e WHERE e.c_14f317c6 = OLD.c_39596059;
    IF k IS NOT NULL AND left(k, 13) = 'cashtransfer:' THEN RAISE EXCEPTION 'cash_transfer_entry_protected'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_cc768c94 BEFORE INSERT OR UPDATE OR DELETE ON t_783c8d98 FOR EACH ROW EXECUTE FUNCTION f_610f5fde();
