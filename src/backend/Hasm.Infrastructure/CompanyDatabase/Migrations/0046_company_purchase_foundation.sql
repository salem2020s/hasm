-- Migration 0046: purchase foundation (Phase 3.15 slice S1). Forward-only and ADDITIVE: TWO new tables and ONE new guard on the commercial document table; no existing object is dropped or replaced, no existing row
-- is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0046-purchase-foundation.cjs (logical dictionary: CompanySchema.PurchaseFoundation.cs).
-- Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.15.md section 4 and slice S1): the PURCHASE-SPECIFIC data of a purchase commercial document, as side tables, so the merged 3.13 tables and guards stay untouched. The header carries the supplier's own
-- document number and date and a reference text; a line carries the ENTERED unit price, discount percent, expected date and the server-sealed purchase price snapshot (source 'entered'). It carries NO journal, stock,
-- GRNI, payable or cash effect and nothing in the application activates a purchase document type (production registers none; nobody holds the permission codes), so the tables stay empty in production.
-- Invariants enforced by PostgreSQL:
--   * a header is written only for a DRAFT document of a purchase type (purchase_order, goods_receipt, supplier_invoice, purchase_return); it is never removed; its revision rises by exactly one per change; after the
--     document leaves the draft status the header and its lines can no longer be changed or removed;
--   * the supplier document number is stored with its comparison key (upper case); for a supplier_invoice the key is unique per supplier among the NON-CANCELLED invoices (Q-P6, the duplicate-invoice guard), serialized by a
--     row lock on the supplier party (FOR NO KEY UPDATE; the service holds only KEY SHARE, so concurrent saves do not deadlock), and a change of the supplier of a draft invoice re-checks it; both checks read after a lock, so they refuse any isolation level other than READ COMMITTED (as 0039 and 0044);
--   * a line is written only for a line of the same document that exists with the same item, unit and quantity, in the document's currency and priced for the document's supplier; a line is never updated (the draft replaces the set: DELETE then INSERT, draft only);
--     the price, discount, net and hash have fixed ranges and the snapshot version and source are the only ones this slice defines;
--   * no TRUNCATE on either table. The runtime role holds SELECT, INSERT and UPDATE on the header and SELECT, INSERT and DELETE on the lines (grants are outside the migration, see CompanyRuntimePrivileges), never TRUNCATE.

CREATE TABLE t_d4be0ffa (
    c_eca6bff5 uuid NOT NULL,
    c_793900b5 varchar(64) NULL,
    c_4bbfa095 varchar(64) NULL,
    c_2d2fa66b date NULL,
    c_f8f44c0e varchar(200) NULL,
    c_6394ee2a bigint NOT NULL,
    c_70c2c30e uuid NOT NULL,
    c_e2dd59b0 timestamptz NOT NULL,
    c_3bd33321 uuid NOT NULL,
    c_9189ca4b timestamptz NOT NULL,
    CONSTRAINT k_fa4d4b4a PRIMARY KEY (c_eca6bff5),
    CONSTRAINT k_bab77e38 FOREIGN KEY (c_eca6bff5) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_ac9455e9 CHECK (c_6394ee2a >= 1
        AND (c_793900b5 IS NULL) = (c_4bbfa095 IS NULL)
        AND (c_793900b5 IS NULL OR (char_length(c_793900b5) BETWEEN 1 AND 64
            AND c_793900b5 = btrim(c_793900b5)
            AND c_4bbfa095 = upper(c_793900b5)))
        AND (c_f8f44c0e IS NULL OR (char_length(c_f8f44c0e) BETWEEN 1 AND 200 AND c_f8f44c0e = btrim(c_f8f44c0e))))
);
CREATE INDEX k_801ea910 ON t_d4be0ffa (c_4bbfa095) WHERE c_4bbfa095 IS NOT NULL;

CREATE TABLE t_43a0bb9b (
    c_015544c7 uuid NOT NULL,
    c_a198a0d5 integer NOT NULL,
    c_52a75d1b uuid NOT NULL,
    c_b3ec6baf uuid NOT NULL,
    c_0163bd13 uuid NOT NULL,
    c_c1dc66b7 numeric(28,10) NOT NULL,
    c_f32a5bc4 char(3) NOT NULL,
    c_cedebf66 numeric(28,6) NOT NULL,
    c_44f6f02b numeric(7,4) NOT NULL,
    c_71e0934a date NULL,
    c_4dd99ca5 numeric(28,6) NOT NULL,
    c_3f234c31 numeric(28,6) NOT NULL,
    c_03390fbc smallint NOT NULL,
    c_eb6c4353 varchar(200) NOT NULL,
    c_15cffe58 varchar(40) NOT NULL,
    c_467621e4 text NOT NULL,
    c_7dec2372 varchar(64) NOT NULL,
    c_8eb38652 uuid NOT NULL,
    c_08974687 timestamptz NOT NULL,
    CONSTRAINT k_b87cdd9d PRIMARY KEY (c_015544c7, c_a198a0d5),
    CONSTRAINT k_9b860909 FOREIGN KEY (c_015544c7) REFERENCES t_d4be0ffa (c_eca6bff5),
    CONSTRAINT k_0cffb3bf CHECK (c_a198a0d5 BETWEEN 1 AND 5000
        AND c_c1dc66b7 > 0 AND c_c1dc66b7 < 1000000000
        AND c_cedebf66 BETWEEN 0 AND 1000000000000 AND c_44f6f02b BETWEEN 0 AND 100
        AND c_4dd99ca5 BETWEEN 0 AND 1000000000000 AND c_4dd99ca5 <= c_cedebf66
        AND c_3f234c31 >= 0
        AND c_03390fbc = 1
        AND c_15cffe58 = 'purchase-pricing-snapshot-v1'
        AND c_7dec2372 ~ '^[0-9a-f]{64}$'
        AND char_length(c_eb6c4353) BETWEEN 1 AND 200 AND c_eb6c4353 = btrim(c_eb6c4353))
);

-- the header: written only for a DRAFT document of a purchase type, never removed, one revision step per change. The document row is share-locked FIRST (the order of a link, a short close and a document edit: the document
-- row first), so a concurrent submission or cancellation waits for this transaction and the header is then frozen with the document.
CREATE FUNCTION f_2bac0501() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dtype varchar; dparty uuid;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'UPDATE') THEN RAISE EXCEPTION 'purchase header records are never removed'; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_eca6bff5 FOR SHARE;
    SELECT d.c_8cb62046, d.c_56e38e95, d.c_b2463fae INTO dstatus, dtype, dparty FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_eca6bff5;
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a purchase header is written only while its document is a draft'; END IF;
    IF dtype NOT IN ('purchase_order', 'goods_receipt', 'supplier_invoice', 'purchase_return') THEN RAISE EXCEPTION 'a purchase header belongs to a document of a purchase type'; END IF;
    IF TG_OP = 'UPDATE' THEN
        IF NEW.c_eca6bff5 IS DISTINCT FROM OLD.c_eca6bff5 OR NEW.c_70c2c30e IS DISTINCT FROM OLD.c_70c2c30e
           OR NEW.c_e2dd59b0 IS DISTINCT FROM OLD.c_e2dd59b0 THEN RAISE EXCEPTION 'the identity of a purchase header never changes'; END IF;
        IF NEW.c_6394ee2a <> OLD.c_6394ee2a + 1 THEN RAISE EXCEPTION 'a purchase header changes by one revision step'; END IF;
    ELSIF NEW.c_6394ee2a <> 1 THEN RAISE EXCEPTION 'a purchase header starts at revision 1';
    END IF;
    IF NEW.c_4bbfa095 IS NOT NULL AND dtype = 'supplier_invoice' THEN
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a supplier document number is written at READ COMMITTED only'; END IF;
        PERFORM 1 FROM t_8edce6b0 p WHERE p.c_3f494703 = dparty FOR NO KEY UPDATE;
        IF EXISTS (SELECT 1 FROM t_d4be0ffa h JOIN t_04d17dc0 d ON d.c_cceb8d4c = h.c_eca6bff5
                   WHERE d.c_b2463fae = dparty AND d.c_56e38e95 = 'supplier_invoice' AND d.c_8cb62046 <> 5
                     AND h.c_4bbfa095 = NEW.c_4bbfa095 AND h.c_eca6bff5 <> NEW.c_eca6bff5) THEN
            RAISE EXCEPTION 'this supplier already has a non-cancelled invoice with this document number' USING ERRCODE = 'unique_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_89c432f0 BEFORE INSERT OR UPDATE OR DELETE ON t_d4be0ffa FOR EACH ROW EXECUTE FUNCTION f_2bac0501();
CREATE TRIGGER r_f6b42490 BEFORE TRUNCATE ON t_d4be0ffa FOR EACH STATEMENT EXECUTE FUNCTION f_2bac0501();
REVOKE ALL ON TABLE t_d4be0ffa FROM PUBLIC;

-- the line rows: never updated; inserted or removed only while the document is a draft; an inserted row names a line of its own document that exists with the same item, unit and quantity, in the document's currency and for the supplier of the document
CREATE FUNCTION f_684d3a3a() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    docid uuid; dstatus smallint; dcur varchar; dparty uuid; litem uuid; lunit uuid; lqty numeric;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'DELETE') THEN RAISE EXCEPTION 'purchase line records are replaced as a set while the document is a draft, never updated or truncated'; END IF;
    docid := CASE WHEN TG_OP = 'INSERT' THEN NEW.c_015544c7 ELSE OLD.c_015544c7 END;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = docid FOR SHARE;
    SELECT d.c_8cb62046, d.c_496bb3d6, d.c_b2463fae INTO dstatus, dcur, dparty FROM t_04d17dc0 d WHERE d.c_cceb8d4c = docid;
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'purchase lines are written or removed only while their document is a draft'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    SELECT l.c_48ec30ff, l.c_fec3491f, l.c_30743cc1 INTO litem, lunit, lqty FROM t_33fca2e4 l
        WHERE l.c_84431fb3 = docid AND l.c_25794504 = NEW.c_a198a0d5;
    IF NOT FOUND THEN RAISE EXCEPTION 'a purchase line names a line of its document'; END IF;
    IF litem IS DISTINCT FROM NEW.c_52a75d1b OR lunit IS DISTINCT FROM NEW.c_b3ec6baf OR lqty IS DISTINCT FROM NEW.c_c1dc66b7 THEN
        RAISE EXCEPTION 'a purchase line carries the item, unit and quantity of its document line';
    END IF;
    IF btrim(dcur) IS DISTINCT FROM btrim(NEW.c_f32a5bc4) THEN RAISE EXCEPTION 'a purchase line is in the currency of its document'; END IF;
    IF dparty IS DISTINCT FROM NEW.c_0163bd13 THEN RAISE EXCEPTION 'a purchase line is priced for the supplier of its document'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_e85e2619 BEFORE INSERT OR UPDATE OR DELETE ON t_43a0bb9b FOR EACH ROW EXECUTE FUNCTION f_684d3a3a();
CREATE TRIGGER r_6c993634 BEFORE TRUNCATE ON t_43a0bb9b FOR EACH STATEMENT EXECUTE FUNCTION f_684d3a3a();
REVOKE ALL ON TABLE t_43a0bb9b FROM PUBLIC;

-- the supplier of a draft supplier_invoice that already has a document number cannot move to a supplier that holds the same number on another non-cancelled invoice (same lock and the same check as the header guard)
CREATE FUNCTION f_ef894574() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    hkey varchar;
BEGIN
    IF NEW.c_b2463fae IS DISTINCT FROM OLD.c_b2463fae AND NEW.c_56e38e95 = 'supplier_invoice' THEN
        SELECT h.c_4bbfa095 INTO hkey FROM t_d4be0ffa h WHERE h.c_eca6bff5 = NEW.c_cceb8d4c;
        IF hkey IS NOT NULL THEN
            IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a supplier document number is written at READ COMMITTED only'; END IF;
            PERFORM 1 FROM t_8edce6b0 p WHERE p.c_3f494703 = NEW.c_b2463fae FOR NO KEY UPDATE;
            IF EXISTS (SELECT 1 FROM t_d4be0ffa h JOIN t_04d17dc0 d ON d.c_cceb8d4c = h.c_eca6bff5
                       WHERE d.c_b2463fae = NEW.c_b2463fae AND d.c_56e38e95 = 'supplier_invoice' AND d.c_8cb62046 <> 5
                         AND h.c_4bbfa095 = hkey AND h.c_eca6bff5 <> NEW.c_cceb8d4c) THEN
                RAISE EXCEPTION 'this supplier already has a non-cancelled invoice with this document number' USING ERRCODE = 'unique_violation';
            END IF;
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_170d5ef9 BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_ef894574();
