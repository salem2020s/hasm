-- Migration 0041: cash transfers WITHOUT any financial posting (Phase 3.14 slice S3a; decisions D-156, D-211 Q7, D-214, D-269). Forward-only and ADDITIVE: two new tables with their guards and one new guard trigger on the cash account
-- master; no existing table, column, constraint or function is altered, nothing is seeded, and NOTHING here touches the ledger, the numbering or any balance.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0041-cash-transfers.cjs (logical dictionary: CompanySchema.CashTransfers.cs). Do not edit by hand: re-run the generator.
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

CREATE TABLE t_b5d6eb2f (
    c_37279218 uuid NOT NULL,
    c_e03a8ba6 uuid NOT NULL,
    c_e006f3df uuid NOT NULL,
    c_be588432 uuid NOT NULL,
    c_e7c01e44 varchar(3) NOT NULL,
    c_d8920f87 date NOT NULL,
    c_3af82b47 numeric(20,4) NOT NULL,
    c_22ec1fe6 varchar(100) NULL,
    c_4bf42fdd varchar(500) NULL,
    c_1fb99264 smallint NOT NULL,
    c_e88ca77e varchar(64) NOT NULL,
    c_0a133543 char(64) NOT NULL,
    c_58aa673f uuid NULL,
    c_398383f8 uuid NOT NULL,   -- the last EDITOR of the content (a status change does not change it); the independent-approver rule of the later slice compares against it
    c_3992bcd8 bigint NOT NULL DEFAULT 1,
    c_c452b36e uuid NOT NULL,
    c_12d96807 timestamptz NOT NULL,
    c_762391d8 timestamptz NOT NULL,
    CONSTRAINT k_b90909a0 PRIMARY KEY (c_37279218),
    CONSTRAINT k_3ca35307 FOREIGN KEY (c_e03a8ba6) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_6ac16766 FOREIGN KEY (c_e006f3df) REFERENCES t_1f78861e (c_a448c834),
    CONSTRAINT k_d196e2cd FOREIGN KEY (c_be588432) REFERENCES t_8ba6c27d (c_358158d2),
    -- the value ranges are deliberately wider than this slice uses (a constraint is never dropped): the guard function below, which a later migration replaces, admits only what the slice implements
    CONSTRAINT k_b5109dc7 CHECK (c_3992bcd8 > 0 AND c_e03a8ba6 <> c_e006f3df AND c_3af82b47 > 0 AND c_3af82b47 <= 999999999999999
        AND c_1fb99264 BETWEEN 1 AND 9 AND c_e7c01e44 ~ '^[A-Z]{3}$' AND c_0a133543 ~ '^[0-9a-f]{64}$' AND char_length(c_e88ca77e) BETWEEN 8 AND 64
        AND (c_22ec1fe6 IS NULL OR char_length(btrim(c_22ec1fe6)) >= 1) AND (c_4bf42fdd IS NULL OR char_length(btrim(c_4bf42fdd)) >= 1))
);
CREATE UNIQUE INDEX k_e05d2278 ON t_b5d6eb2f (c_c452b36e, c_e88ca77e);
CREATE INDEX k_3059ab60 ON t_b5d6eb2f (c_be588432, c_12d96807);
CREATE INDEX k_36f4bd72 ON t_b5d6eb2f (c_e03a8ba6, c_1fb99264);
CREATE INDEX k_e4cdc5dd ON t_b5d6eb2f (c_e006f3df, c_1fb99264);

CREATE TABLE t_0329b2be (
    c_7053a107 uuid NOT NULL,
    c_dd432a4c uuid NOT NULL,
    c_1e7228c8 smallint NOT NULL,
    c_33b1a198 smallint NULL,
    c_43a17163 smallint NOT NULL,
    c_8b2b6399 bigint NOT NULL,
    c_9abe12b6 uuid NOT NULL,
    c_98829ca0 varchar(500) NULL,
    c_bb204fb6 timestamptz NOT NULL,
    CONSTRAINT k_95b65b4d PRIMARY KEY (c_7053a107),
    CONSTRAINT k_4c408569 FOREIGN KEY (c_dd432a4c) REFERENCES t_b5d6eb2f (c_37279218),
    -- written as a flat list of comparisons (no BETWEEN): a BETWEEN at the HEAD of an AND chain is printed nested by PostgreSQL and flattened when a dump is restored, so the constraint text would differ after a restore
    CONSTRAINT k_8d39f9ac CHECK (c_8b2b6399 > 0 AND c_1e7228c8 >= 1 AND c_1e7228c8 <= 30 AND c_43a17163 >= 1 AND c_43a17163 <= 9
        AND (c_33b1a198 IS NULL OR (c_33b1a198 >= 1 AND c_33b1a198 <= 9)))
);
CREATE UNIQUE INDEX k_d1ff4ab0 ON t_0329b2be (c_dd432a4c, c_8b2b6399);

-- the account rule of a transfer (D-211 Q7, decided: same branch AND same base currency only, anything else is refused): BOTH accounts exist, are ACTIVE, are in the transfer's branch and are in the base currency. The share
-- locks (taken in id order) conflict with every change of an account row, so a transfer is never written beside a deactivation or a re-binding of either account (the account's own guard below then sees the committed transfer).
CREATE FUNCTION f_d2eac0a0(p_from uuid, p_to uuid, p_branch uuid, p_currency varchar) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    a record;
    v_base varchar(3);
    v_seen integer := 0;
BEGIN
    SELECT cc.c_6da45b20 INTO v_base FROM t_f5bc326a cc WHERE cc.c_5cdc1bc7 AND cc.c_702730ab LIMIT 1;
    IF v_base IS NULL THEN RAISE EXCEPTION 'cash_base_currency_not_selected'; END IF;
    IF p_from = p_to THEN RAISE EXCEPTION 'cash_transfer_same_account'; END IF;
    FOR a IN SELECT x.c_a448c834 AS id, x.c_714dc13f AS is_active, x.c_5b26d90b AS branch, x.c_844ff4fc AS ccy FROM t_1f78861e x
             WHERE x.c_a448c834 IN (p_from, p_to) ORDER BY x.c_a448c834 FOR SHARE LOOP
        v_seen := v_seen + 1;
        IF NOT a.is_active THEN RAISE EXCEPTION 'cash_transfer_account_inactive'; END IF;
        IF a.branch IS DISTINCT FROM p_branch THEN RAISE EXCEPTION 'cash_transfer_branch_mismatch'; END IF;
        IF a.ccy IS DISTINCT FROM v_base OR p_currency IS DISTINCT FROM v_base THEN RAISE EXCEPTION 'cash_transfer_currency_not_base'; END IF;
    END LOOP;
    IF v_seen <> 2 THEN RAISE EXCEPTION 'cash_transfer_account_not_found'; END IF;
END;
$$;

CREATE FUNCTION f_b55cbae5() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_1fb99264 <> 1 THEN RAISE EXCEPTION 'a cash transfer is created as a draft'; END IF;
        IF NEW.c_3992bcd8 <> 1 THEN RAISE EXCEPTION 'a cash transfer is created at revision 1'; END IF;
        IF NEW.c_58aa673f IS NOT NULL THEN RAISE EXCEPTION 'a draft has no submitter'; END IF;
        IF NEW.c_398383f8 IS DISTINCT FROM NEW.c_c452b36e THEN RAISE EXCEPTION 'the creator is the first editor of a cash transfer'; END IF;
        PERFORM f_d2eac0a0(NEW.c_e03a8ba6, NEW.c_e006f3df, NEW.c_be588432, NEW.c_e7c01e44);
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'cash transfers are never removed'; END IF;
    IF NEW.c_37279218 IS DISTINCT FROM OLD.c_37279218 OR NEW.c_e03a8ba6 IS DISTINCT FROM OLD.c_e03a8ba6 OR NEW.c_e006f3df IS DISTINCT FROM OLD.c_e006f3df
       OR NEW.c_be588432 IS DISTINCT FROM OLD.c_be588432 OR NEW.c_e7c01e44 IS DISTINCT FROM OLD.c_e7c01e44 OR NEW.c_c452b36e IS DISTINCT FROM OLD.c_c452b36e
       OR NEW.c_12d96807 IS DISTINCT FROM OLD.c_12d96807 OR NEW.c_e88ca77e IS DISTINCT FROM OLD.c_e88ca77e
       OR NEW.c_0a133543 IS DISTINCT FROM OLD.c_0a133543 THEN
        RAISE EXCEPTION 'the identity of a cash transfer is immutable';
    END IF;
    IF NEW.c_3992bcd8 <> OLD.c_3992bcd8 + 1 THEN RAISE EXCEPTION 'revision must advance by one'; END IF;
    IF NOT ((OLD.c_1fb99264 = 1 AND NEW.c_1fb99264 IN (1, 2, 5)) OR (OLD.c_1fb99264 = 2 AND NEW.c_1fb99264 = 5)) THEN
        RAISE EXCEPTION 'illegal cash transfer status transition';
    END IF;
    IF NEW.c_1fb99264 <> OLD.c_1fb99264 THEN
        IF NEW.c_d8920f87 IS DISTINCT FROM OLD.c_d8920f87 OR NEW.c_3af82b47 IS DISTINCT FROM OLD.c_3af82b47 OR NEW.c_22ec1fe6 IS DISTINCT FROM OLD.c_22ec1fe6
           OR NEW.c_4bf42fdd IS DISTINCT FROM OLD.c_4bf42fdd OR NEW.c_398383f8 IS DISTINCT FROM OLD.c_398383f8 THEN
            RAISE EXCEPTION 'a status change does not edit the cash transfer';
        END IF;
    END IF;
    IF NEW.c_1fb99264 = 2 AND NEW.c_58aa673f IS NULL THEN RAISE EXCEPTION 'a submitted cash transfer names its submitter'; END IF;
    IF NEW.c_1fb99264 = 1 AND NEW.c_58aa673f IS NOT NULL THEN RAISE EXCEPTION 'a draft has no submitter'; END IF;
    IF NEW.c_1fb99264 = 5 AND NEW.c_58aa673f IS DISTINCT FROM OLD.c_58aa673f THEN RAISE EXCEPTION 'cancellation keeps the submitter record'; END IF;
    IF NEW.c_1fb99264 IN (1, 2) THEN
        -- an edit and a submission re-check everything a draft was checked for: either account may have been deactivated since (a cancellation checks nothing)
        PERFORM f_d2eac0a0(NEW.c_e03a8ba6, NEW.c_e006f3df, NEW.c_be588432, NEW.c_e7c01e44);
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_f064cb73 BEFORE INSERT OR UPDATE OR DELETE ON t_b5d6eb2f FOR EACH ROW EXECUTE FUNCTION f_b55cbae5();
CREATE TRIGGER r_7e7320a6 BEFORE TRUNCATE ON t_b5d6eb2f FOR EACH STATEMENT EXECUTE FUNCTION f_b55cbae5();

-- every revision of a transfer has its history event when the transaction commits (the event is written after the change, so the check is deferred)
CREATE FUNCTION f_fd91ea62() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM t_0329b2be e WHERE e.c_dd432a4c = NEW.c_37279218 AND e.c_8b2b6399 = NEW.c_3992bcd8) THEN
        RAISE EXCEPTION 'every revision of a cash transfer has its history event';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_c8b16619 AFTER INSERT OR UPDATE ON t_b5d6eb2f DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_fd91ea62();
REVOKE ALL ON TABLE t_b5d6eb2f FROM PUBLIC;

CREATE FUNCTION f_8388b465() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash transfer events are append-only'; END IF;
    -- the events of this slice: 1 created, 2 updated, 3 submitted, 5 cancelled, each with the statuses it connects (kind 4 is not used: there is no withdrawal)
    IF NOT ((NEW.c_1e7228c8 = 1 AND NEW.c_33b1a198 IS NULL AND NEW.c_43a17163 = 1)
         OR (NEW.c_1e7228c8 = 2 AND NEW.c_33b1a198 = 1 AND NEW.c_43a17163 = 1)
         OR (NEW.c_1e7228c8 = 3 AND NEW.c_33b1a198 = 1 AND NEW.c_43a17163 = 2)
         OR (NEW.c_1e7228c8 = 5 AND NEW.c_33b1a198 IN (1, 2) AND NEW.c_43a17163 = 5)) THEN
        RAISE EXCEPTION 'unknown cash transfer event';
    END IF;
    IF (NEW.c_1e7228c8 = 1) <> (NEW.c_8b2b6399 = 1) THEN RAISE EXCEPTION 'the first event of a cash transfer is its creation'; END IF;
    -- an event describes what ALREADY happened to its transfer in this transaction: its revision and resulting status must be the transfer's current ones (no forged or future event)
    IF NOT EXISTS (SELECT 1 FROM t_b5d6eb2f d WHERE d.c_37279218 = NEW.c_dd432a4c AND d.c_3992bcd8 = NEW.c_8b2b6399 AND d.c_1fb99264 = NEW.c_43a17163) THEN
        RAISE EXCEPTION 'a cash transfer event must carry the current revision and status of its transfer';
    END IF;
    -- ... and it starts where the previous event ended (events are append-only and one per revision, so that row is fixed)
    IF NEW.c_8b2b6399 > 1 AND NOT EXISTS (SELECT 1 FROM t_0329b2be p WHERE p.c_dd432a4c = NEW.c_dd432a4c AND p.c_8b2b6399 = NEW.c_8b2b6399 - 1
        AND p.c_43a17163 = NEW.c_33b1a198) THEN
        RAISE EXCEPTION 'a cash transfer event starts at the status its transfer had before the change';
    END IF;
    -- a cancellation carries its reason (not null, not empty, not only white space)
    IF NEW.c_1e7228c8 = 5 AND (NEW.c_98829ca0 IS NULL OR NEW.c_98829ca0 !~ '[^[:space:]]') THEN RAISE EXCEPTION 'a cancellation event carries its reason'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_5f7d5fda BEFORE INSERT OR UPDATE OR DELETE ON t_0329b2be FOR EACH ROW EXECUTE FUNCTION f_8388b465();
CREATE TRIGGER r_cea4224e BEFORE TRUNCATE ON t_0329b2be FOR EACH STATEMENT EXECUTE FUNCTION f_8388b465();
REVOKE ALL ON TABLE t_0329b2be FROM PUBLIC;

-- the cash account master, now that a transfer can refer to it (docs/PHASE-3.14.md section 4; the twin of the guard of migration 0040 for vouchers): the branch and the bound ledger account are frozen once ANY transfer refers to the
-- account as source or target, and the account is not deactivated while one of its transfers is open (in this slice: not cancelled). A transfer takes a share lock on both accounts, and the row is already locked when this BEFORE
-- trigger runs, so at READ COMMITTED neither rule can be raced. At REPEATABLE READ or SERIALIZABLE the reads would use the snapshot of the transaction, which can predate a committed transfer: refused first.
CREATE FUNCTION f_4dfd9cd4() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cash accounts are changed at READ COMMITTED only'; END IF;
    IF (NEW.c_5b26d90b IS DISTINCT FROM OLD.c_5b26d90b OR NEW.c_320d83b3 IS DISTINCT FROM OLD.c_320d83b3)
       AND EXISTS (SELECT 1 FROM t_b5d6eb2f t WHERE t.c_e03a8ba6 = OLD.c_a448c834 OR t.c_e006f3df = OLD.c_a448c834) THEN
        RAISE EXCEPTION 'cash_account_binding_frozen';
    END IF;
    IF OLD.c_714dc13f AND NOT NEW.c_714dc13f
       AND EXISTS (SELECT 1 FROM t_b5d6eb2f t WHERE (t.c_e03a8ba6 = OLD.c_a448c834 OR t.c_e006f3df = OLD.c_a448c834) AND t.c_1fb99264 <> 5) THEN
        RAISE EXCEPTION 'cash_account_has_open_documents';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_cc5df79e BEFORE UPDATE ON t_1f78861e FOR EACH ROW EXECUTE FUNCTION f_4dfd9cd4();
