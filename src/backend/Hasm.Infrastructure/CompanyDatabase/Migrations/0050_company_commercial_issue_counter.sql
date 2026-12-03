-- Migration 0050: the commercial issue counter account KC of the inventory accounting configuration (Phase 3.13 S4d3-5c, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions D-336 OQ-1 and D-354).
-- Forward-only and ADDITIVE: ONE added nullable column with its foreign key on the inventory accounting version table, TWO new functions and TWO new DEFERRED constraint triggers (version row and group child row). No existing function, trigger,
-- constraint, table or row is replaced, read or modified; nothing is seeded and no existing version is backfilled. NO application path reads the column yet (slice S4d3-5d reads it, behind its own composition flag).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0050-commercial-issue-counter.cjs (logical dictionary: CompanySchema.CommercialIssueCounter.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: a version of the inventory accounting configuration may name a SEPARATE commercial issue counter account KC, the account a commercial issue (a delivery or a direct-mode invoice) is debited to once the
-- COGS clearing of slice S4d3-5 is active, so that the cost of issued, not yet recognised goods can be held apart from the stock issue counter account K. A version that names none (null: every version saved before
-- this migration, and every version saved while the feature is dormant) is NOT judged by anything new.
--
-- THE K-CLASS GUARD (a DEFERRED constraint trigger, judged at COMMIT, only for a row whose KC is set): the group inventory accounts of a version are written in CHILD rows AFTER the version row, so the guard runs at commit,
-- when the whole version exists. For a version whose KC is set:
--   * KC is an active, postable (non-group) ASSET-class account that is not a foreign-currency-only account (the same account suitability the service applies to the other asset accounts of this configuration);
--   * KC DIFFERS from the receipt counter account, from the issue counter account K and from every other account configured on the version row (the default inventory account, the adjustment counter account, the
--     obligation account O and the variance account V), and from EVERY group inventory account of the version's child rows.
-- The mapped COGS account C is judged elsewhere (at mapping time, slice S4d3-5k). The referenced KC account row is locked FOR SHARE so that it cannot be deactivated or reclassified between the check and the commit.
-- The refusals are stable codes (the exception messages) that the later service maps: kc_account_not_postable, kc_account_not_asset, kc_account_currency_not_base, kc_equals_issue_counter,
-- kc_equals_receipt_counter, kc_equals_configured_account, kc_equals_inventory_account. Versions stay append-only and immutable (the 0015 guard is untouched).

ALTER TABLE t_a78f5224 ADD COLUMN c_1d561106 uuid NULL;
ALTER TABLE t_a78f5224 ADD CONSTRAINT k_657372cc FOREIGN KEY (c_1d561106) REFERENCES t_11d107a9 (c_29a86598);

CREATE FUNCTION f_b266320a() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    acct record;
    base_code text;
BEGIN
    IF NEW.c_1d561106 IS NULL THEN RETURN NULL; END IF;
    SELECT a.c_0caeac6a AS cls, a.c_57d34c8a AS is_group, a.c_9761052f AS is_active, a.c_dfab26fd AS policy, btrim(a.c_76c4ece0) AS code
      INTO acct FROM t_11d107a9 a WHERE a.c_29a86598 = NEW.c_1d561106 FOR SHARE;
    IF NOT FOUND OR acct.is_group OR NOT acct.is_active THEN RAISE EXCEPTION 'kc_account_not_postable'; END IF;
    IF acct.cls <> 1 THEN RAISE EXCEPTION 'kc_account_not_asset'; END IF;
    IF acct.policy = 3 THEN
        SELECT btrim(c.c_6da45b20) INTO base_code FROM t_f5bc326a c WHERE c.c_5cdc1bc7;
        IF acct.code IS DISTINCT FROM base_code THEN RAISE EXCEPTION 'kc_account_currency_not_base'; END IF;
    END IF;
    IF NEW.c_1d561106 = NEW.c_1661ba21 THEN RAISE EXCEPTION 'kc_equals_issue_counter'; END IF;
    IF NEW.c_1d561106 = NEW.c_0edb6645 THEN RAISE EXCEPTION 'kc_equals_receipt_counter'; END IF;
    IF NEW.c_1d561106 = NEW.c_924e88aa OR NEW.c_1d561106 = NEW.c_76c92b02
       OR NEW.c_1d561106 = NEW.c_17133030 OR NEW.c_1d561106 = NEW.c_3dcd9eb2 THEN
        RAISE EXCEPTION 'kc_equals_configured_account';
    END IF;
    IF EXISTS (SELECT 1 FROM t_af40caae g WHERE g.c_8b2f8137 = NEW.c_3bffe448 AND g.c_f406a771 = NEW.c_1d561106) THEN
        RAISE EXCEPTION 'kc_equals_inventory_account';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_d7910816 AFTER INSERT ON t_a78f5224 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.c_1d561106 IS NOT NULL) EXECUTE FUNCTION f_b266320a();

-- The SAME rule from the CHILD side: the child table blocks UPDATE and DELETE but allows INSERT, so a group row equal to KC could be added to an already committed version, or after an early SET CONSTRAINTS ALL IMMEDIATE of the
-- version check. A DEFERRED constraint trigger AFTER INSERT on the child table refuses, at commit, a group inventory account equal to the KC of ITS version (when set); refusal code kc_equals_inventory_account.
CREATE FUNCTION f_49451e8f() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM t_a78f5224 v WHERE v.c_3bffe448 = NEW.c_8b2f8137 AND v.c_1d561106 = NEW.c_f406a771) THEN
        RAISE EXCEPTION 'kc_equals_inventory_account';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_77d6fdb1 AFTER INSERT ON t_af40caae DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_49451e8f();
