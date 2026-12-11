-- Migration 0070: allocation records of vouchers and credit documents against open receivable or payable documents (Phase 3.17 slice R3, docs/PHASE-3.17.md section 5, Q-R2, owner decisions Q-R3-1 to 8 of 2026-12-11).
-- Forward-only and ADDITIVE: ONE new table with its insert guard and append-only triggers, plus ONE new trigger on the EXISTING cash voucher void table and ONE new trigger on the EXISTING commercial document table. No existing function, trigger,
-- constraint, column or row is replaced or modified; nothing is seeded or backfilled; runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT, INSERT).
-- NO POSTING, INERT: a record here creates NO journal entry, changes NO voucher or document, and moves NO cash. Nothing writes the table in production (no invoice, note or allocation service is registered or exposed, nobody holds a permission), so the table stays empty and the
-- two triggers on existing tables take no action for any existing row. Financial posting for cash and bank stays closed by D-214; allocation across currencies is refused until Phase 3.18.
-- WHAT IT IS: an append-only record of four kinds of row. Kind 1 REQUEST (a proposal by one user, with an idempotency key), kind 2 APPROVAL (a DIFFERENT user approves exactly that request; this row is the allocation), kind 3 UN-ALLOCATION REQUEST (names the approval, an amount up to
-- its remaining amount, a reason, an idempotency key), kind 4 UN-ALLOCATION APPROVAL (a user different from the requester approves exactly that request; it reduces the allocation by that amount, a partial un-allocation when the amount is below the remainder).
-- Nothing is ever updated or deleted: the allocated amount of an approval is its amount minus its approved un-allocations, and every state is DERIVED. Amounts are in the currency of both sides (same currency only, fail closed). A pending request reserves nothing (Q-R3-4).
-- PostgreSQL reads every fact from the sealed sources and refuses anything else it can check: an APPROVED, not voided cash voucher (approval row of migration 0064, total from the approval) or an APPROVED commercial document (sealed gross total) as the source; an APPROVED commercial document
-- as the target; the same party on both sides (a voucher without a party is refused); the same currency on both sides (a different currency is refused until Phase 3.18); in a non-base currency the sealed exchange rate of the source and of the target document must be EQUAL and a voucher (which carries no rate) is refused:
-- any other combination would produce an exchange difference, which is supported only after Phase 3.18 (fx_difference_not_supported; a temporary FAIL-CLOSED rule for an unsupported scenario, NOT a permanent equality requirement, IAS 21); base-currency documents are always allowed; the direction
-- column of a voucher allocation must match the voucher kind (receipt = 1, payment = 2; the direction of a DOCUMENT is asserted by the writing service); the NET allocated amount of the source never above its total and of the target never above its sealed gross total; an un-allocation never above the remaining amount of its allocation (the net never goes negative);
-- one document is never a source and a target at the same time while its net allocated amount is above zero.
-- WHAT IT DOES NOT KNOW: whether a commercial document is a receivable or a payable document (its type classification belongs to the 3.15/3.16 type registrations, not built): the direction is asserted by the writing service, which refuses every type that is not on its explicit allow-list.
-- Concurrency (decision D-559): the approval (kind 2) and the un-allocation approval (kind 4) take their locks in ONE fixed order (the voucher row, then the documents in id order, both FOR NO KEY UPDATE) BEFORE they read any sum, at READ COMMITTED only, so two writers of one voucher
-- or document serialize and the second sees the first. A voucher cannot be voided or reversed and a document cannot be cancelled, reopened, repriced or re-assigned while its net allocated amount is above zero (two new triggers; they take the same lock first); an un-allocation must come first.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0070-allocation-records.cjs (logical dictionary: CompanySchema.AllocationRecords.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_82af8567 (
    c_6442016e uuid NOT NULL,
    c_03d82457 smallint NOT NULL,
    c_06e456a8 smallint NOT NULL,
    c_847032d3 smallint NOT NULL,
    c_807d2e39 uuid NULL,
    c_5bd89989 uuid NULL,
    c_9cd7bc57 uuid NOT NULL,
    c_d0e3f598 uuid NOT NULL,
    c_f0c78f35 char(3) NOT NULL,
    c_c335d276 numeric(28,6) NOT NULL,
    c_928d6c73 uuid NULL,
    c_621978c4 uuid NULL,
    c_089e991d text NULL,
    c_33ec97d7 varchar(64) NULL,
    c_91523c59 char(64) NULL,
    c_8ef82c10 uuid NOT NULL,
    c_cea17a31 timestamptz NOT NULL,
    CONSTRAINT k_ef74615f PRIMARY KEY (c_6442016e),
    CONSTRAINT k_97e71a9a FOREIGN KEY (c_807d2e39) REFERENCES t_05fb4037 (c_9d4a288c),
    CONSTRAINT k_8398c16b FOREIGN KEY (c_5bd89989) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_95f07918 FOREIGN KEY (c_9cd7bc57) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_1c53c9e2 FOREIGN KEY (c_d0e3f598) REFERENCES t_8edce6b0 (c_3f494703),
    CONSTRAINT k_7c913e96 FOREIGN KEY (c_928d6c73) REFERENCES t_82af8567 (c_6442016e),
    CONSTRAINT k_cfd4f506 FOREIGN KEY (c_621978c4) REFERENCES t_82af8567 (c_6442016e),
    CONSTRAINT k_faf0e982 CHECK (
        c_03d82457 IN (1, 2, 3, 4) AND c_06e456a8 IN (1, 2) AND c_847032d3 IN (1, 2) AND c_c335d276 > 0 AND c_f0c78f35 ~ '^[A-Z]{3}$'
        AND ((c_847032d3 = 1 AND c_807d2e39 IS NOT NULL AND c_5bd89989 IS NULL)
          OR (c_847032d3 = 2 AND c_807d2e39 IS NULL AND c_5bd89989 IS NOT NULL AND c_5bd89989 <> c_9cd7bc57))
        AND ((c_03d82457 = 1 AND c_928d6c73 IS NULL AND c_621978c4 IS NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NOT NULL AND char_length(c_33ec97d7) BETWEEN 8 AND 64 AND c_91523c59 ~ '^[0-9a-f]{64}$')
          OR (c_03d82457 = 2 AND c_928d6c73 IS NOT NULL AND c_621978c4 IS NULL AND c_089e991d IS NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL)
          OR (c_03d82457 = 3 AND c_928d6c73 IS NULL AND c_621978c4 IS NOT NULL AND c_33ec97d7 IS NOT NULL AND char_length(c_33ec97d7) BETWEEN 8 AND 64 AND c_91523c59 ~ '^[0-9a-f]{64}$'
              AND c_089e991d = btrim(c_089e991d) AND char_length(c_089e991d) BETWEEN 1 AND 500)
          OR (c_03d82457 = 4 AND c_928d6c73 IS NOT NULL AND c_621978c4 IS NOT NULL AND c_33ec97d7 IS NULL AND c_91523c59 IS NULL
              AND c_089e991d = btrim(c_089e991d) AND char_length(c_089e991d) BETWEEN 1 AND 500))
    )
);
-- ONE answer per request (an approval answers a request, an un-allocation approval answers an un-allocation request)
CREATE UNIQUE INDEX k_9a084c61 ON t_82af8567 (c_928d6c73) WHERE c_928d6c73 IS NOT NULL;
-- a retry of a request (kind 1 or 3) by the same user with the same key finds the original (the service compares the payload hash)
CREATE UNIQUE INDEX k_d4e23e11 ON t_82af8567 (c_8ef82c10, c_33ec97d7) WHERE c_03d82457 IN (1, 3);
CREATE INDEX k_b8f7fb5c ON t_82af8567 (c_807d2e39) WHERE c_807d2e39 IS NOT NULL AND c_03d82457 IN (2, 4);
CREATE INDEX k_09edfa04 ON t_82af8567 (c_5bd89989) WHERE c_5bd89989 IS NOT NULL AND c_03d82457 IN (2, 4);
CREATE INDEX k_e338239b ON t_82af8567 (c_9cd7bc57) WHERE c_03d82457 IN (2, 4);
CREATE INDEX k_c23ec93c ON t_82af8567 (c_621978c4) WHERE c_621978c4 IS NOT NULL;
CREATE INDEX k_c1f67f9d ON t_82af8567 (c_d0e3f598, c_cea17a31);

-- INSERT guard. LOCK ORDER (one order for every writer, taken BEFORE any sum is read, and only by kinds 2 and 4): the voucher row, then the source and target documents in id order, all FOR NO KEY UPDATE.
-- A request (kinds 1 and 3) takes no lock and reserves nothing: it only has to be valid when written (an advisory early refusal); the approval repeats every check under the locks, so a stale request is refused, never accepted.
CREATE FUNCTION f_54e7bd11() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ref record; alloc record;
    s_total numeric; s_party uuid; s_ccy text; s_kind smallint; s_status smallint; s_used numeric;
    t_total numeric; t_party uuid; t_ccy text; t_status smallint; t_used numeric;
    remaining numeric; s_rate numeric; t_rate numeric; base_ccy text;
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: an allocation is written at READ COMMITTED (the lock and sum reads below depend on it)';
    END IF;
    NEW.c_cea17a31 := clock_timestamp();
    IF NEW.c_03d82457 IN (2, 4) THEN
        SELECT * INTO ref FROM t_82af8567 a WHERE a.c_6442016e = NEW.c_928d6c73;
        IF NOT FOUND OR ref.c_03d82457 <> NEW.c_03d82457 - 1 THEN RAISE EXCEPTION 'allocation_reference_invalid: a row answers exactly the request of the kind before it'; END IF;
        IF (ref.c_06e456a8, ref.c_847032d3, ref.c_807d2e39, ref.c_5bd89989, ref.c_9cd7bc57, ref.c_d0e3f598, ref.c_f0c78f35, ref.c_c335d276, ref.c_621978c4, ref.c_089e991d)
           IS DISTINCT FROM (NEW.c_06e456a8, NEW.c_847032d3, NEW.c_807d2e39, NEW.c_5bd89989, NEW.c_9cd7bc57, NEW.c_d0e3f598, NEW.c_f0c78f35, NEW.c_c335d276, NEW.c_621978c4, NEW.c_089e991d) THEN
            RAISE EXCEPTION 'allocation_reference_mismatch: an approval repeats the request exactly';
        END IF;
        IF NEW.c_8ef82c10 = ref.c_8ef82c10 THEN RAISE EXCEPTION 'allocation_approver_not_independent: the approver of a request is not the user who made it'; END IF;
    END IF;
    IF NEW.c_03d82457 IN (3, 4) THEN
        SELECT * INTO alloc FROM t_82af8567 a WHERE a.c_6442016e = NEW.c_621978c4;
        IF NOT FOUND OR alloc.c_03d82457 <> 2 THEN RAISE EXCEPTION 'allocation_reference_invalid: an un-allocation names an approved allocation'; END IF;
        IF (alloc.c_06e456a8, alloc.c_847032d3, alloc.c_807d2e39, alloc.c_5bd89989, alloc.c_9cd7bc57, alloc.c_d0e3f598, alloc.c_f0c78f35)
           IS DISTINCT FROM (NEW.c_06e456a8, NEW.c_847032d3, NEW.c_807d2e39, NEW.c_5bd89989, NEW.c_9cd7bc57, NEW.c_d0e3f598, NEW.c_f0c78f35) THEN
            RAISE EXCEPTION 'allocation_reference_mismatch: an un-allocation repeats the allocation it reduces';
        END IF;
    END IF;
    IF NEW.c_03d82457 IN (2, 4) THEN
        IF NEW.c_847032d3 = 1 THEN PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_807d2e39 FOR NO KEY UPDATE; END IF;
        PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_5bd89989, NEW.c_9cd7bc57) ORDER BY d.c_cceb8d4c FOR NO KEY UPDATE;
    END IF;
    IF NEW.c_03d82457 IN (3, 4) THEN
        -- the remaining amount of the allocation: its amount minus its approved un-allocations (read under the locks for kind 4); the net never goes negative
        SELECT alloc.c_c335d276 - coalesce(sum(u.c_c335d276), 0) INTO remaining FROM t_82af8567 u WHERE u.c_621978c4 = NEW.c_621978c4 AND u.c_03d82457 = 4;
        IF NEW.c_c335d276 > remaining THEN RAISE EXCEPTION 'allocation_unallocation_exceeds_remaining: more than the remaining amount of the allocation'; END IF;
        RETURN NEW;
    END IF;
    -- source
    IF NEW.c_847032d3 = 1 THEN
        SELECT v.c_9654ba02, v.c_29bf6274, v.c_341dcfaf, a.c_5e88ab59 INTO s_kind, s_party, s_ccy, s_total
          FROM t_05fb4037 v JOIN t_e989281f a ON a.c_ffa8fc07 = v.c_9d4a288c WHERE v.c_9d4a288c = NEW.c_807d2e39;
        IF NOT FOUND THEN RAISE EXCEPTION 'allocation_source_not_approved: the voucher is not approved'; END IF;
        IF EXISTS (SELECT 1 FROM t_c48bc2df x WHERE x.c_11aa2cdb = NEW.c_807d2e39) THEN RAISE EXCEPTION 'allocation_source_voided: the voucher is voided or reversed'; END IF;
        IF s_party IS NULL THEN RAISE EXCEPTION 'allocation_voucher_party_missing: a voucher without a party reference cannot be allocated'; END IF;
        IF NOT ((s_kind = 1 AND NEW.c_06e456a8 = 1) OR (s_kind = 2 AND NEW.c_06e456a8 = 2)) THEN RAISE EXCEPTION 'allocation_direction_mismatch: a receipt allocates against a receivable and a payment against a payable'; END IF;
        SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO s_used FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_807d2e39 AND a.c_03d82457 IN (2, 4);
    ELSE
        SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d, d.c_e05c15dc INTO s_status, s_party, s_ccy, s_total, s_rate
          FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_5bd89989;
        IF NOT FOUND OR s_status <> 3 OR s_total IS NULL THEN RAISE EXCEPTION 'allocation_source_not_approved: the source document is not approved'; END IF;
        IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_5bd89989 AND a.c_03d82457 IN (2, 4)) > 0 THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
        SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO s_used FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_5bd89989 AND a.c_03d82457 IN (2, 4);
    END IF;
    IF s_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF s_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the source is in another currency (not supported until Phase 3.18)'; END IF;
    IF NEW.c_c335d276 > s_total - s_used THEN RAISE EXCEPTION 'allocation_exceeds_open_amount: more than the open amount of the source'; END IF;
    -- target
    SELECT d.c_8cb62046, d.c_b2463fae, d.c_496bb3d6, d.c_f510980d, d.c_e05c15dc INTO t_status, t_party, t_ccy, t_total, t_rate
      FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_9cd7bc57;
    IF NOT FOUND OR t_status <> 3 OR t_total IS NULL THEN RAISE EXCEPTION 'allocation_target_not_approved: the target document is not approved'; END IF;
    IF t_party IS DISTINCT FROM NEW.c_d0e3f598 THEN RAISE EXCEPTION 'allocation_party_mismatch: source and target belong to different parties'; END IF;
    IF t_ccy::text <> NEW.c_f0c78f35::text THEN RAISE EXCEPTION 'allocation_currency_mismatch: the target is in another currency (not supported until Phase 3.18)'; END IF;
    -- exchange differences are supported only after Phase 3.18: in a non-base currency both sides must be documents with the SAME sealed rate (a voucher carries no rate: refused); the base currency is always allowed
    SELECT cc.c_6da45b20 INTO base_ccy FROM t_f5bc326a cc WHERE cc.c_5cdc1bc7;
    IF base_ccy IS NULL OR NEW.c_f0c78f35::text <> base_ccy::text THEN
        IF base_ccy IS NULL OR NEW.c_847032d3 = 1 OR s_rate IS NULL OR t_rate IS NULL OR s_rate <> t_rate THEN
            RAISE EXCEPTION 'fx_difference_not_supported: a genuine exchange difference would arise; supported only after Phase 3.18';
        END IF;
    END IF;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_5bd89989 = NEW.c_9cd7bc57 AND a.c_03d82457 IN (2, 4)) > 0 THEN RAISE EXCEPTION 'allocation_document_role_conflict: a document is not a source and a target at the same time'; END IF;
    SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) INTO t_used FROM t_82af8567 a WHERE a.c_9cd7bc57 = NEW.c_9cd7bc57 AND a.c_03d82457 IN (2, 4);
    IF NEW.c_c335d276 > t_total - t_used THEN RAISE EXCEPTION 'allocation_exceeds_open_amount: more than the open amount of the target'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a55951e2 BEFORE INSERT ON t_82af8567 FOR EACH ROW EXECUTE FUNCTION f_54e7bd11();

CREATE FUNCTION f_5722cb79() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'allocation records are append-only';
END;
$$;
CREATE TRIGGER r_e2064554 BEFORE UPDATE OR DELETE ON t_82af8567 FOR EACH ROW EXECUTE FUNCTION f_5722cb79();
CREATE TRIGGER r_a2dfa712 BEFORE TRUNCATE ON t_82af8567 FOR EACH STATEMENT EXECUTE FUNCTION f_5722cb79();

-- a voucher with a net allocated amount above zero is never voided or reversed (the void row of migration 0064 is written by the privileged reverse action). The voucher row is locked first, exactly like the allocation, so the two serialize:
-- whichever comes second sees the other's committed state.
CREATE FUNCTION f_4a4942ce() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: a voucher is voided or reversed at READ COMMITTED (the lock and the allocation read below depend on it)';
    END IF;
    PERFORM 1 FROM t_05fb4037 v WHERE v.c_9d4a288c = NEW.c_11aa2cdb FOR NO KEY UPDATE;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE a.c_807d2e39 = NEW.c_11aa2cdb AND a.c_03d82457 IN (2, 4)) > 0 THEN
        RAISE EXCEPTION 'allocation_voucher_has_active_allocations: un-allocate before voiding or reversing the voucher';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_3c05eb57 BEFORE INSERT ON t_c48bc2df FOR EACH ROW EXECUTE FUNCTION f_4a4942ce();

-- an approved document with a net allocated amount above zero (as source or target) never leaves the approved state and never changes party, currency or sealed gross total (cancel, reopen or re-approval are refused). The trigger runs only when one of
-- these columns changes. A concurrent allocation holds the row lock first (FOR NO KEY UPDATE), so this statement waits for it and then sees the committed allocation.
CREATE FUNCTION f_80c55fdc() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF current_setting('transaction_isolation') <> 'read committed' THEN
        RAISE EXCEPTION 'allocation_isolation_refused: an approved document changes status, party, currency or total at READ COMMITTED (the allocation read below depends on it)';
    END IF;
    IF (SELECT coalesce(sum(CASE a.c_03d82457 WHEN 2 THEN a.c_c335d276 WHEN 4 THEN -a.c_c335d276 ELSE 0 END), 0) FROM t_82af8567 a WHERE (a.c_5bd89989 = OLD.c_cceb8d4c OR a.c_9cd7bc57 = OLD.c_cceb8d4c) AND a.c_03d82457 IN (2, 4)) > 0 THEN
        RAISE EXCEPTION 'allocation_document_has_active_allocations: un-allocate before cancelling, reopening or changing the document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_64a594ba BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW
    WHEN (OLD.c_8cb62046 = 3 AND (NEW.c_8cb62046 IS DISTINCT FROM OLD.c_8cb62046 OR NEW.c_b2463fae IS DISTINCT FROM OLD.c_b2463fae
        OR NEW.c_496bb3d6 IS DISTINCT FROM OLD.c_496bb3d6 OR NEW.c_f510980d IS DISTINCT FROM OLD.c_f510980d))
    EXECUTE FUNCTION f_80c55fdc();
