-- Migration 0068: sales foundation (Phase 3.16 slice S1). Forward-only and ADDITIVE: ONE new table with its guard; no existing object is dropped, replaced or modified, no existing row is read or modified, nothing is seeded.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0068-sales-foundation.cjs (logical dictionary: CompanySchema.SalesFoundation.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.16.md section 4 and slice S1): the SALES-SPECIFIC data of a sales commercial document (quotation, sales_order, delivery_note, sales_invoice, sales_return), as a side table, so the merged 3.13 tables and
-- guards stay untouched. The header carries a reference text, the customer's own document reference and the sales representative reference. It carries NO price, discount, tax, total or cost (the client sends none; prices come from the
-- existing server-side quote path and are sealed by the commercial document), NO journal, stock, receivable, cash or commission effect, and nothing in the application activates a sales document type or grants the permission codes
-- (production registers no sales type before its activation; no preset holds the codes), so the table stays empty in production.
-- Invariants enforced by PostgreSQL:
--   * a header is written only for a DRAFT document of a sales type; it is never removed; its revision rises by exactly one per change; once the document leaves the draft status the header can no longer be changed (the
--     representative is therefore sealed with the document, Q-S6 default: reference only, no change after approval);
--   * the party of the document is an ACTIVE party holding an ACTIVE Customer role (read under a share lock, so a concurrent deactivation waits);
--   * a representative reference names an ACTIVE sales representative (share-locked while the header is written);
--   * the texts are trimmed and have fixed lengths; no TRUNCATE. The runtime role holds SELECT, INSERT and UPDATE (grants are outside the migration, see CompanyRuntimePrivileges), never DELETE or TRUNCATE.

CREATE TABLE t_2fa18ce8 (
    c_18dbb701 uuid NOT NULL,
    c_7fbafd32 varchar(200) NULL,
    c_aa32a299 varchar(64) NULL,
    c_9e8d3c2d uuid NULL,
    c_8aa75b88 bigint NOT NULL,
    c_a8d286be uuid NOT NULL,
    c_9abdf18e timestamptz NOT NULL,
    c_94c86e10 uuid NOT NULL,
    c_80154c10 timestamptz NOT NULL,
    CONSTRAINT k_b52acf4d PRIMARY KEY (c_18dbb701),
    CONSTRAINT k_9a3dfd69 FOREIGN KEY (c_18dbb701) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_12239163 FOREIGN KEY (c_9e8d3c2d) REFERENCES t_14747344 (c_6e1e379c),
    CONSTRAINT k_fb760b5b CHECK (c_8aa75b88 >= 1
        AND (c_7fbafd32 IS NULL OR (char_length(c_7fbafd32) BETWEEN 1 AND 200 AND c_7fbafd32 = btrim(c_7fbafd32)))
        AND (c_aa32a299 IS NULL OR (char_length(c_aa32a299) BETWEEN 1 AND 64 AND c_aa32a299 = btrim(c_aa32a299))))
);
CREATE INDEX k_0741084b ON t_2fa18ce8 (c_9e8d3c2d) WHERE c_9e8d3c2d IS NOT NULL;

-- the header: written only for a DRAFT document of a sales type, never removed, one revision step per change. The document row is share-locked FIRST (the order of a link, a short close and a document edit: the document row
-- first), so a concurrent submission or cancellation waits for this transaction and the header is then frozen with the document.
CREATE FUNCTION f_f02ffd0e() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dtype varchar; dparty uuid; ok boolean;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'UPDATE') THEN RAISE EXCEPTION 'sales header records are never removed'; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_18dbb701 FOR SHARE;
    SELECT d.c_8cb62046, d.c_56e38e95, d.c_b2463fae INTO dstatus, dtype, dparty FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_18dbb701;
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a sales header is written only while its document is a draft'; END IF;
    IF dtype NOT IN ('quotation', 'sales_order', 'delivery_note', 'sales_invoice', 'sales_return') THEN RAISE EXCEPTION 'a sales header belongs to a document of a sales type'; END IF;
    IF TG_OP = 'UPDATE' THEN
        IF NEW.c_18dbb701 IS DISTINCT FROM OLD.c_18dbb701 OR NEW.c_a8d286be IS DISTINCT FROM OLD.c_a8d286be
           OR NEW.c_9abdf18e IS DISTINCT FROM OLD.c_9abdf18e THEN RAISE EXCEPTION 'the identity of a sales header never changes'; END IF;
        IF NEW.c_8aa75b88 <> OLD.c_8aa75b88 + 1 THEN RAISE EXCEPTION 'a sales header changes by one revision step'; END IF;
    ELSIF NEW.c_8aa75b88 <> 1 THEN RAISE EXCEPTION 'a sales header starts at revision 1';
    END IF;
    SELECT true INTO ok FROM t_8edce6b0 p JOIN t_167d29f0 r ON r.c_bb325288 = p.c_3f494703
        WHERE p.c_3f494703 = dparty AND p.c_85cb3b72 AND r.c_18acc766 = 1 AND r.c_0c57ccff FOR SHARE OF p, r;
    IF ok IS NOT TRUE THEN RAISE EXCEPTION 'a sales document belongs to an active customer'; END IF;
    IF NEW.c_9e8d3c2d IS NOT NULL THEN
        SELECT true INTO ok FROM t_14747344 s WHERE s.c_6e1e379c = NEW.c_9e8d3c2d AND s.c_bf647cbe FOR SHARE;
        IF ok IS NOT TRUE THEN RAISE EXCEPTION 'a sales header names an active sales representative'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_c0769f23 BEFORE INSERT OR UPDATE OR DELETE ON t_2fa18ce8 FOR EACH ROW EXECUTE FUNCTION f_f02ffd0e();
CREATE TRIGGER r_f0e9d135 BEFORE TRUNCATE ON t_2fa18ce8 FOR EACH STATEMENT EXECUTE FUNCTION f_f02ffd0e();
REVOKE ALL ON TABLE t_2fa18ce8 FROM PUBLIC;
