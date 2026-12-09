-- Migration 0064: cash voucher APPROVAL, official number, journal entry link and voiding (Phase 3.14 slice S2b; decisions D-157, D-211, D-212, D-213, D-214, D-259, D-522), INERT behind the D-214 review gate.
-- Forward-only and ADDITIVE: three new tables with their guards, new guard functions and triggers on the journal entry table, the journal line table and the cash account master. NO existing function, trigger, constraint,
-- table, column or row is replaced, dropped or modified (the guards of migrations 0040 and 0041 stay byte-identical, so the status machine of a voucher is still draft, submitted, cancelled: approval is recorded in its OWN
-- append-only table and is DERIVED, the voucher row never moves); nothing is seeded or backfilled.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0064-cash-voucher-approval.cjs (logical dictionary: CompanySchema.CashVoucherApproval.cs). Do not edit by hand: re-run the generator.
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

CREATE TABLE t_18c8e73b (
    c_fb74e5a3 smallint NOT NULL,   -- 1 independent accounting review, 2 independent security review
    c_35371048 varchar(200) NOT NULL,   -- where the recorded review is kept (for example a review record path); never a secret
    c_651a5a70 varchar(200) NOT NULL,
    c_59abd630 timestamptz NOT NULL,
    CONSTRAINT k_d87cfc33 PRIMARY KEY (c_fb74e5a3),
    CONSTRAINT k_aff2cd63 CHECK (c_fb74e5a3 IN (1, 2)
        AND c_35371048 = btrim(c_35371048) AND char_length(c_35371048) >= 1
        AND c_651a5a70 = btrim(c_651a5a70) AND char_length(c_651a5a70) >= 1)
);
CREATE FUNCTION f_b7e954cf() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash posting reviews are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the cash posting reviews are append-only'; END IF;
    NEW.c_59abd630 := clock_timestamp();
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_c20f91b2 BEFORE INSERT OR UPDATE OR DELETE ON t_18c8e73b FOR EACH ROW EXECUTE FUNCTION f_b7e954cf();
CREATE TRIGGER r_7cb19496 BEFORE TRUNCATE ON t_18c8e73b FOR EACH STATEMENT EXECUTE FUNCTION f_b7e954cf();
REVOKE ALL ON TABLE t_18c8e73b FROM PUBLIC;

-- the gate: open only when BOTH reviews are recorded
CREATE FUNCTION f_87dee441() RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    RETURN (SELECT count(*) FROM t_18c8e73b r WHERE r.c_fb74e5a3 IN (1, 2)) = 2;
END;
$$;

CREATE TABLE t_e989281f (
    c_ffa8fc07 uuid NOT NULL,
    c_3305da87 bigint NOT NULL,   -- the revision the approver saw and approved
    c_1f29c201 uuid NOT NULL,
    c_2028b1fc timestamptz NOT NULL,
    c_0619d7a9 varchar(64) NOT NULL,
    c_f43db721 uuid NOT NULL,
    c_87a9a8d6 uuid NOT NULL,
    c_5e88ab59 numeric(20,4) NOT NULL,
    CONSTRAINT k_04525a50 PRIMARY KEY (c_ffa8fc07),
    CONSTRAINT k_ea0402e4 FOREIGN KEY (c_ffa8fc07) REFERENCES t_05fb4037 (c_9d4a288c),
    CONSTRAINT k_45624898 FOREIGN KEY (c_f43db721) REFERENCES t_4b5bb222 (c_cae1c56a),
    CONSTRAINT k_5b8391d4 FOREIGN KEY (c_87a9a8d6) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_a164cc5c CHECK (c_3305da87 > 0 AND c_5e88ab59 > 0 AND c_0619d7a9 = btrim(c_0619d7a9) AND char_length(c_0619d7a9) >= 1)
);
CREATE UNIQUE INDEX k_d656ecb3 ON t_e989281f (c_87a9a8d6);
CREATE UNIQUE INDEX k_6f4fd977 ON t_e989281f (c_0619d7a9);

CREATE FUNCTION f_9d4d22da() RETURNS trigger LANGUAGE plpgsql AS $$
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
    IF NOT f_87dee441() THEN RAISE EXCEPTION 'cash_posting_gate_closed'; END IF;
    -- the share lock conflicts with a concurrent cancellation of the voucher: an approval never commits beside it
    SELECT d.c_8ced6547 AS status, d.c_95ebf428 AS revision, d.c_9654ba02 AS kind, d.c_02b9651f AS account, d.c_59c696ca AS branch, d.c_341dcfaf AS ccy,
           d.c_c8ad43f1 AS vdate, d.c_c5ed1cb8 AS created_by, d.c_11264714 AS updated_by, d.c_5bf7c985 AS submitted_by, d.c_9ff27adb AS lrev
      INTO v FROM t_05fb4037 d WHERE d.c_9d4a288c = NEW.c_ffa8fc07 FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_voucher_not_found'; END IF;
    IF v.status <> 2 THEN RAISE EXCEPTION 'cash_voucher_not_submitted'; END IF;
    IF v.revision <> NEW.c_3305da87 THEN RAISE EXCEPTION 'cash_voucher_revision_mismatch'; END IF;
    IF v.submitted_by IS NULL OR NEW.c_1f29c201 IN (v.created_by, v.updated_by, v.submitted_by) THEN RAISE EXCEPTION 'cash_voucher_approver_not_independent'; END IF;
    -- the account and counter account rules of a draft are checked again (an account can change after submission)
    PERFORM f_fc5224e6(v.account, v.branch, v.ccy);
    FOR l IN SELECT x.c_31170b6e AS account FROM t_731339c2 x WHERE x.c_7cea0fae = NEW.c_ffa8fc07 AND x.c_cc728a10 = v.lrev LOOP
        PERFORM f_cfd48c73(l.account);
    END LOOP;
    SELECT COALESCE(sum(x.c_f17f8942), 0), count(*) INTO v_total, v_lines FROM t_731339c2 x WHERE x.c_7cea0fae = NEW.c_ffa8fc07 AND x.c_cc728a10 = v.lrev;
    IF v_lines = 0 OR NEW.c_5e88ab59 <> v_total THEN RAISE EXCEPTION 'cash_voucher_entry_mismatch'; END IF;
    SELECT c.c_320d83b3 INTO gl FROM t_1f78861e c WHERE c.c_a448c834 = v.account;
    -- the journal entry: a draft ordinary entry with the voucher's key, branch and date and a base total equal to the voucher's
    SELECT e.c_4e4c6448 AS status, e.c_9882fcfa AS key, e.c_59a672dc AS branch, e.c_4cb99522 AS edate, e.c_225ac5cd AS base_total, e.c_960dbf25 AS etype
      INTO j FROM t_f3158869 e WHERE e.c_14f317c6 = NEW.c_87a9a8d6;
    IF NOT FOUND OR j.key IS DISTINCT FROM 'cashvoucher:' || NEW.c_ffa8fc07::text OR j.status <> 1 OR j.etype <> 1 OR j.branch IS DISTINCT FROM v.branch OR j.edate IS DISTINCT FROM v.vdate OR j.base_total <> v_total THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    -- the lines: the cash line (one, on the account's ledger account, the side its kind implies), then one line per voucher line on the opposite side; nothing else
    IF (SELECT count(*) FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_87a9a8d6) <> v_lines + 1 THEN RAISE EXCEPTION 'cash_voucher_entry_mismatch'; END IF;
    IF (SELECT count(*) FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_87a9a8d6 AND y.c_e6bfb072 = gl
          AND ((v.kind = 1 AND y.c_c560d388 = v_total AND y.c_03200b86 = 0) OR (v.kind = 2 AND y.c_03200b86 = v_total AND y.c_c560d388 = 0))) <> 1 THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    IF EXISTS (SELECT 1 FROM t_783c8d98 y WHERE y.c_39596059 = NEW.c_87a9a8d6 AND y.c_e6bfb072 <> gl
          AND ((v.kind = 1 AND y.c_c560d388 <> 0) OR (v.kind = 2 AND y.c_03200b86 <> 0))) THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    IF EXISTS (
        SELECT 1
          FROM (SELECT x.c_31170b6e AS account, sum(x.c_f17f8942) AS amount FROM t_731339c2 x
                 WHERE x.c_7cea0fae = NEW.c_ffa8fc07 AND x.c_cc728a10 = v.lrev GROUP BY x.c_31170b6e) q
          FULL JOIN (SELECT y.c_e6bfb072 AS account, sum(CASE WHEN v.kind = 1 THEN y.c_03200b86 ELSE y.c_c560d388 END) AS amount FROM t_783c8d98 y
                      WHERE y.c_39596059 = NEW.c_87a9a8d6 AND y.c_e6bfb072 <> gl GROUP BY y.c_e6bfb072) r ON r.account = q.account
         WHERE q.amount IS DISTINCT FROM r.amount) THEN
        RAISE EXCEPTION 'cash_voucher_entry_mismatch';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_c8681935 BEFORE INSERT OR UPDATE OR DELETE ON t_e989281f FOR EACH ROW EXECUTE FUNCTION f_9d4d22da();
CREATE TRIGGER r_5a173ff6 BEFORE TRUNCATE ON t_e989281f FOR EACH STATEMENT EXECUTE FUNCTION f_9d4d22da();
REVOKE ALL ON TABLE t_e989281f FROM PUBLIC;

-- an approved voucher is final: its row cannot change any more (it is never removed either: migration 0040), so it can neither be cancelled nor edited and the approval is never taken back
CREATE FUNCTION f_e2582e8b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM t_e989281f a WHERE a.c_ffa8fc07 = OLD.c_9d4a288c) THEN RAISE EXCEPTION 'cash_voucher_approved_is_final'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_d682f4dd BEFORE UPDATE ON t_05fb4037 FOR EACH ROW EXECUTE FUNCTION f_e2582e8b();

CREATE TABLE t_c48bc2df (
    c_11aa2cdb uuid NOT NULL,
    c_1fd891d1 smallint NOT NULL,   -- 1 voided (the pending draft entry was cancelled), 2 reversed (the posted entry was reversed by a reversal entry)
    c_0ce35891 varchar(500) NOT NULL,
    c_1e7d677e uuid NOT NULL,
    c_a1a6c346 timestamptz NOT NULL,
    c_92758ed0 uuid NULL,
    CONSTRAINT k_23795fb8 PRIMARY KEY (c_11aa2cdb),
    CONSTRAINT k_599ae9b4 FOREIGN KEY (c_11aa2cdb) REFERENCES t_e989281f (c_ffa8fc07),
    CONSTRAINT k_a350795e FOREIGN KEY (c_92758ed0) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_5b50a604 CHECK (((c_1fd891d1 = 1 AND c_92758ed0 IS NULL) OR (c_1fd891d1 = 2 AND c_92758ed0 IS NOT NULL))
        AND c_0ce35891 ~ '[^[:space:]]')
);
CREATE UNIQUE INDEX k_2c0a27dc ON t_c48bc2df (c_92758ed0);

CREATE FUNCTION f_1694be8c() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
    s smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the cash voucher voids are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'cash voucher voids are append-only'; END IF;
    SELECT a.c_87a9a8d6 INTO entry_id FROM t_e989281f a WHERE a.c_ffa8fc07 = NEW.c_11aa2cdb;
    IF NOT FOUND THEN RAISE EXCEPTION 'cash_voucher_not_approved'; END IF;
    -- the share lock conflicts with a concurrent posting or cancellation of the entry: the status read here is final for this transaction
    SELECT e.c_4e4c6448 INTO s FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id FOR SHARE;
    IF NEW.c_1fd891d1 = 1 AND s NOT IN (1, 2, 3) THEN RAISE EXCEPTION 'cash_voucher_entry_not_pending'; END IF;
    IF NEW.c_1fd891d1 = 2 AND s <> 4 THEN RAISE EXCEPTION 'cash_voucher_entry_not_posted'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_2f81cb90 BEFORE INSERT OR UPDATE OR DELETE ON t_c48bc2df FOR EACH ROW EXECUTE FUNCTION f_1694be8c();
CREATE TRIGGER r_e252a8d3 BEFORE TRUNCATE ON t_c48bc2df FOR EACH STATEMENT EXECUTE FUNCTION f_1694be8c();
REVOKE ALL ON TABLE t_c48bc2df FROM PUBLIC;

-- when the transaction commits a void row is coherent with the journal: kind 1 has its entry cancelled, kind 2 names a reversal entry of that entry that is not cancelled
CREATE FUNCTION f_16cc411d() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entry_id uuid;
BEGIN
    SELECT a.c_87a9a8d6 INTO entry_id FROM t_e989281f a WHERE a.c_ffa8fc07 = NEW.c_11aa2cdb;
    IF NEW.c_1fd891d1 = 1 AND NOT EXISTS (SELECT 1 FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id AND e.c_4e4c6448 = 6) THEN RAISE EXCEPTION 'cash_voucher_void_incoherent'; END IF;
    IF NEW.c_1fd891d1 = 2 AND NOT EXISTS (SELECT 1 FROM t_f3158869 e WHERE e.c_14f317c6 = NEW.c_92758ed0 AND e.c_960dbf25 = 2
          AND e.c_e11acf50 = entry_id AND e.c_4e4c6448 <> 6) THEN RAISE EXCEPTION 'cash_voucher_void_incoherent'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_56f9ed4c AFTER INSERT ON t_c48bc2df DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_16cc411d();

-- the journal entry of a voucher (and the reversal entry of such an entry) is changed only through the voucher: no edit of its header, no cancellation without the kind 1 void row, a reversal entry is never cancelled
CREATE FUNCTION f_d94ad3ab() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    owned boolean;
BEGIN
    IF OLD.c_9882fcfa IS NOT NULL AND left(OLD.c_9882fcfa, 12) = 'cashvoucher:' THEN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
        IF NEW.c_9882fcfa IS DISTINCT FROM OLD.c_9882fcfa OR NEW.c_41c437ea IS DISTINCT FROM OLD.c_41c437ea OR NEW.c_4cb99522 IS DISTINCT FROM OLD.c_4cb99522
           OR NEW.c_59a672dc IS DISTINCT FROM OLD.c_59a672dc OR NEW.c_225ac5cd IS DISTINCT FROM OLD.c_225ac5cd OR NEW.c_a05818cd IS DISTINCT FROM OLD.c_a05818cd
           OR NEW.c_960dbf25 IS DISTINCT FROM OLD.c_960dbf25 THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
        IF NEW.c_4e4c6448 = 6 AND OLD.c_4e4c6448 <> 6
           AND NOT EXISTS (SELECT 1 FROM t_e989281f a JOIN t_c48bc2df d ON d.c_11aa2cdb = a.c_ffa8fc07 WHERE a.c_87a9a8d6 = OLD.c_14f317c6 AND d.c_1fd891d1 = 1) THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
        RETURN NEW;
    END IF;
    IF OLD.c_960dbf25 = 2 AND OLD.c_e11acf50 IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM t_e989281f a WHERE a.c_87a9a8d6 = OLD.c_e11acf50) INTO owned;
        IF owned THEN
            IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
            IF NEW.c_4e4c6448 = 6 OR NEW.c_4cb99522 IS DISTINCT FROM OLD.c_4cb99522 OR NEW.c_e11acf50 IS DISTINCT FROM OLD.c_e11acf50
               OR NEW.c_225ac5cd IS DISTINCT FROM OLD.c_225ac5cd OR NEW.c_a05818cd IS DISTINCT FROM OLD.c_a05818cd THEN
                RAISE EXCEPTION 'cash_voucher_entry_protected';
            END IF;
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;   -- a BEFORE DELETE trigger that returns NULL silently cancels the delete (and would hide the refusal of the older guard)
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a01d39c0 BEFORE UPDATE OR DELETE ON t_f3158869 FOR EACH ROW EXECUTE FUNCTION f_d94ad3ab();

-- when the transaction commits: an entry under a voucher key has its approval row (so one entry per voucher, ever), and a reversal entry of a voucher's entry has its kind 2 void row
CREATE FUNCTION f_4b866f04() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_9882fcfa IS NOT NULL AND left(NEW.c_9882fcfa, 12) = 'cashvoucher:' THEN
        IF NOT EXISTS (SELECT 1 FROM t_e989281f a WHERE a.c_87a9a8d6 = NEW.c_14f317c6 AND 'cashvoucher:' || a.c_ffa8fc07::text = NEW.c_9882fcfa) THEN
            RAISE EXCEPTION 'cash_voucher_entry_without_approval';
        END IF;
    ELSIF NEW.c_960dbf25 = 2 AND NEW.c_e11acf50 IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM t_e989281f a WHERE a.c_87a9a8d6 = NEW.c_e11acf50)
           AND NOT EXISTS (SELECT 1 FROM t_c48bc2df d WHERE d.c_92758ed0 = NEW.c_14f317c6 AND d.c_1fd891d1 = 2) THEN
            RAISE EXCEPTION 'cash_voucher_entry_protected';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_90a9620c AFTER INSERT ON t_f3158869 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_4b866f04();

-- the lines of a voucher's entry are never changed, removed or ADDED once the approval row exists (an edit of a draft entry rewrites its lines: refused here as well as in the service). The same trigger couples EVERY journal
-- line insert to the cash account row bound to the line's ledger account with a SHARE lock (a no-op for every other account): the approval of a payment (row lock FOR UPDATE, D-213) and the deactivation of the account (D-259)
-- then wait for an uncommitted journal line on that account and decide on what it committed, and a journal line is never committed beside them unseen.
CREATE FUNCTION f_638c4a74() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    k varchar;
    entry_id uuid;
BEGIN
    IF TG_OP = 'INSERT' THEN
        entry_id := NEW.c_39596059;
        SELECT e.c_9882fcfa INTO k FROM t_f3158869 e WHERE e.c_14f317c6 = entry_id;
        IF k IS NOT NULL AND left(k, 12) = 'cashvoucher:' AND EXISTS (SELECT 1 FROM t_e989281f a WHERE a.c_87a9a8d6 = entry_id) THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
        PERFORM 1 FROM t_1f78861e c WHERE c.c_320d83b3 = NEW.c_e6bfb072 FOR SHARE;
        RETURN NEW;
    END IF;
    SELECT e.c_9882fcfa INTO k FROM t_f3158869 e WHERE e.c_14f317c6 = OLD.c_39596059;
    IF k IS NOT NULL AND left(k, 12) = 'cashvoucher:' THEN RAISE EXCEPTION 'cash_voucher_entry_protected'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_e3ef8563 BEFORE INSERT OR UPDATE OR DELETE ON t_783c8d98 FOR EACH ROW EXECUTE FUNCTION f_638c4a74();

-- (D-259, owner decision of 2026-11-22) before posting is activated, a cash or bank account is not deactivated while its ledger account has a non-zero posted balance or any pending (draft, pending approval or approved) journal line.
-- Like the guard of migration 0040 it decides on what it reads, which is race-free only at READ COMMITTED: any other isolation level is refused first.
CREATE FUNCTION f_4126836b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'cash accounts are changed at READ COMMITTED only'; END IF;
    IF OLD.c_714dc13f AND NOT NEW.c_714dc13f THEN
        IF EXISTS (SELECT 1 FROM t_783c8d98 y JOIN t_f3158869 e ON e.c_14f317c6 = y.c_39596059
                    WHERE y.c_e6bfb072 = OLD.c_320d83b3 AND e.c_4e4c6448 IN (1, 2, 3)) THEN
            RAISE EXCEPTION 'cash_account_has_pending_entries';
        END IF;
        IF (SELECT COALESCE(sum(y.c_c560d388 - y.c_03200b86), 0) FROM t_783c8d98 y JOIN t_f3158869 e ON e.c_14f317c6 = y.c_39596059
             WHERE y.c_e6bfb072 = OLD.c_320d83b3 AND e.c_4e4c6448 IN (4, 5)) <> 0 THEN
            RAISE EXCEPTION 'cash_account_nonzero_balance';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_e558c704 BEFORE UPDATE ON t_1f78861e FOR EACH ROW EXECUTE FUNCTION f_4126836b();
