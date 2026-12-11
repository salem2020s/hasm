-- Migration 0067: receipt valuation record (Phase 3.15 slice S5, design docs/PHASE-3.15-S5-RECEIPT-VALUATION-DESIGN.md, D-205, D-313 Q-P4 a1 b1 c1). Forward-only and ADDITIVE: ONE new table, its guard and check functions and their
-- triggers (on the new table: the insert guard, the append-only triggers and a deferred commit check; and FOUR deferred commit-check triggers and ONE immediate link-side trigger on EXISTING tables: the commercial document, the physical event, the physical event line, the stock posting line and the document link; new
-- triggers only, no existing function, trigger, constraint, column or row is replaced or modified); nothing is seeded; runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT, INSERT).
-- INERT: nothing registers or approves a goods receipt in production (no goods_receipt type is registered, nobody holds the valuation permission), so the table stays empty and the guards fire for no production row.
-- WHAT IT IS: per line of an approved goods receipt WITH A STOCK EFFECT (a separate-mode receipt always, a direct-mode receipt once it has a physical event), the base-currency amount handed to stock posting, with its provenance (D-205, D-313 Q-P4
-- a1 b1 c1). PostgreSQL re-derives the amount from the SEALED sources (purchase order line net and quantity of company migration 0046, the receipt line, the Fulfils link rows, earlier valuation rows of the same order line) and refuses anything else;
-- the amount must equal the stock posting line the physical event of the receipt points to. The money decimals sealed in the order line (pricing policy) must equal the minor units of the base currency, else the valuation is refused (P-3).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0067-receipt-valuation.cjs (logical dictionary: CompanySchema.ReceiptValuation.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_ec36e9b9 (
    c_76b9ae7a uuid NOT NULL,
    c_03f8658a integer NOT NULL,
    c_ae38e6fc numeric(28,6) NOT NULL,
    c_da274e2c smallint NOT NULL,
    c_424ba470 uuid NULL,
    c_faad49f3 integer NULL,
    c_7eb59ecc numeric(28,6) NULL,
    c_9074a8ea numeric(28,10) NULL,
    c_786f13c8 numeric(28,10) NULL,
    c_32d5d6cb numeric(28,6) NULL,
    c_3aac9b62 boolean NULL,
    c_88c0b825 smallint NOT NULL,
    c_b1af27c6 integer NOT NULL,
    c_68640ff5 text NULL,
    c_d30245f3 uuid NOT NULL,
    c_d0f9be13 integer NOT NULL,
    c_e0342a68 uuid NOT NULL,
    c_d7cfe585 timestamptz NOT NULL,
    c_e0768da8 bigint NOT NULL,
    c_570d0ee2 char(64) NOT NULL,
    CONSTRAINT k_d5e00102 PRIMARY KEY (c_76b9ae7a, c_03f8658a),
    CONSTRAINT k_c21f473b FOREIGN KEY (c_76b9ae7a) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_dc7e3b45 FOREIGN KEY (c_d30245f3, c_d0f9be13) REFERENCES t_7eb4c679 (c_ecf9865c, c_8c33b614),
    CONSTRAINT k_660d63fb UNIQUE (c_d30245f3, c_d0f9be13),
    CONSTRAINT k_e9006baf CHECK (
        c_da274e2c IN (1, 2) AND c_03f8658a >= 1 AND c_88c0b825 BETWEEN 0 AND 6 AND c_b1af27c6 >= 0
        AND c_e0768da8 > 0 AND c_570d0ee2 ~ '^[0-9a-f]{64}$'
        AND ((c_da274e2c = 1 AND c_ae38e6fc >= 0
              AND c_424ba470 IS NOT NULL AND c_faad49f3 IS NOT NULL AND c_7eb59ecc IS NOT NULL AND c_9074a8ea > 0 AND c_786f13c8 > 0
              AND c_32d5d6cb IS NOT NULL AND c_3aac9b62 IS NOT NULL AND c_b1af27c6 = 0 AND c_68640ff5 IS NULL)
          OR (c_da274e2c = 2 AND c_ae38e6fc > 0
              AND c_424ba470 IS NULL AND c_faad49f3 IS NULL AND c_7eb59ecc IS NULL AND c_9074a8ea IS NULL AND c_786f13c8 IS NULL
              AND c_32d5d6cb IS NULL AND c_3aac9b62 IS NULL AND c_b1af27c6 >= 1 AND c_68640ff5 IS NOT NULL))
    )
);
CREATE INDEX k_6b6a9d36 ON t_ec36e9b9 (c_424ba470, c_faad49f3) WHERE c_424ba470 IS NOT NULL;

-- the content hash: ONE definition used by the insert guard and by the commit check (the row type is the argument, so NEW and a stored row hash identically)
CREATE FUNCTION f_6d655503(v t_ec36e9b9) RETURNS char(64) LANGUAGE sql IMMUTABLE AS $$
    SELECT encode(sha256(convert_to(
        v.c_76b9ae7a::text || '|' || v.c_03f8658a::text || '|' || v.c_ae38e6fc::text || '|' || v.c_da274e2c::text
        || '|' || coalesce(v.c_424ba470::text, '-') || '|' || coalesce(v.c_faad49f3::text, '-') || '|' || coalesce(v.c_7eb59ecc::text, '-')
        || '|' || coalesce(v.c_9074a8ea::text, '-') || '|' || coalesce(v.c_786f13c8::text, '-') || '|' || coalesce(v.c_32d5d6cb::text, '-')
        || '|' || coalesce(v.c_3aac9b62::text, '-') || '|' || v.c_88c0b825::text || '|' || v.c_b1af27c6::text || '|' || coalesce(v.c_68640ff5, '-')
        || '|' || v.c_d30245f3::text || '|' || v.c_d0f9be13::text || '|' || v.c_e0342a68::text
        || '|' || (extract(epoch FROM v.c_d7cfe585))::text, 'UTF8')), 'hex')::char(64)
$$;

-- INSERT guard. LOCK ORDER (the order of a document link, migration 0030, which the approval already ran in THIS transaction before the stock posting): the receipt document is share-locked, then the order line and the receipt
-- line are locked FOR NO KEY UPDATE in id order, BEFORE any sum is read. Every receipt against one order line therefore serializes on that line before it reaches the stock position locks of the posting, so two receipts can
-- never both compute a residual, and no cycle with the posting exists (the posting takes position locks after these line locks, in every path).
CREATE FUNCTION f_edc51194() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dtype text; dstatus smallint; dmode smallint; dcur char(3); dapprover uuid; dapproved timestamptz; dcreated uuid; dedited uuid; dsubmitted uuid;
    base_cur char(3); minor smallint;
    rl_id uuid; rl_qty numeric; rl_item uuid; rl_unit uuid; po_item uuid; po_unit uuid; po_money_dec int; po_snap_net numeric;
    nlinks int; link_qty numeric; po_line_id uuid; po_doc uuid; po_type text; po_line_no int; po_net numeric; po_qty numeric; valued_qty numeric; prior numeric; residual boolean; expected numeric;
    n_ev int; ev_id uuid; ev_stock uuid; ev_line int; ev_qty numeric; posting uuid; pl_amount numeric; pl_item uuid; pl_qty numeric;
    att_count int; att_evidence text;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'receipt valuation rows are append-only'; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_76b9ae7a FOR SHARE;
    SELECT d.c_56e38e95, d.c_8cb62046, d.c_523bf0a9, d.c_496bb3d6, d.c_2f938a9f, d.c_1fd181aa,
           d.c_6258e1f8, d.c_087f9d00, d.c_abe96b9c
      INTO dtype, dstatus, dmode, dcur, dapprover, dapproved, dcreated, dedited, dsubmitted
      FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_76b9ae7a;
    IF NOT FOUND OR dtype <> 'goods_receipt' OR dstatus <> 3 THEN RAISE EXCEPTION 'a receipt valuation belongs to an approved goods receipt'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a receipt valuation is written at READ COMMITTED (the lock and sum reads below depend on it)'; END IF;
    IF NEW.c_e0768da8 <> txid_current() THEN RAISE EXCEPTION 'a receipt valuation is written in the transaction that records it'; END IF;
    -- a1: the valuation approver IS the receipt's own approver, recorded at the same instant, never its creator, last editor or submitter (D-206)
    IF NEW.c_e0342a68 IS DISTINCT FROM dapprover OR NEW.c_d7cfe585 IS DISTINCT FROM dapproved THEN RAISE EXCEPTION 'the valuation approver and time are those of the receipt approval'; END IF;
    IF dapprover IN (dcreated, dedited, dsubmitted) THEN RAISE EXCEPTION 'the valuation approver must be independent of the creator, last editor and submitter'; END IF;
    -- the currency: the document is in the company base currency (a foreign-currency or different-rate receipt is ambiguous, refused); the minor unit is the base currency's own
    SELECT btrim(cc.c_6da45b20::text) INTO base_cur FROM t_f5bc326a cc WHERE cc.c_5cdc1bc7;
    IF base_cur IS NULL OR btrim(dcur::text) <> base_cur THEN RAISE EXCEPTION 'a receipt valuation needs a receipt in the base currency'; END IF;
    SELECT k.c_b037f3d5 INTO minor FROM t_451e91be k WHERE k.c_b6064cf1 = base_cur;
    IF minor IS NULL OR NEW.c_88c0b825 <> minor THEN RAISE EXCEPTION 'the minor unit is that of the base currency'; END IF;
    SELECT l.c_57d9a479, l.c_30743cc1, l.c_48ec30ff, l.c_fec3491f INTO rl_id, rl_qty, rl_item, rl_unit
      FROM t_33fca2e4 l WHERE l.c_84431fb3 = NEW.c_76b9ae7a AND l.c_25794504 = NEW.c_03f8658a;
    IF rl_id IS NULL THEN RAISE EXCEPTION 'the valuation names a line of its receipt'; END IF;
    SELECT count(*), min(k.c_e817adff::text)::uuid, min(k.c_b7e71c2d) INTO nlinks, po_line_id, link_qty
      FROM t_9551bdbe k WHERE k.c_8702ed66 = rl_id AND k.c_9c158568 = 1;
    IF NEW.c_da274e2c = 1 THEN
        IF nlinks <> 1 OR link_qty <> rl_qty THEN RAISE EXCEPTION 'a purchase-order valuation needs exactly one Fulfils link covering the whole receipt line'; END IF;
        PERFORM 1 FROM t_33fca2e4 l WHERE l.c_57d9a479 IN (po_line_id, rl_id) ORDER BY l.c_57d9a479 FOR NO KEY UPDATE;
        SELECT l.c_84431fb3, l.c_25794504, l.c_48ec30ff, l.c_fec3491f INTO po_doc, po_line_no, po_item, po_unit FROM t_33fca2e4 l WHERE l.c_57d9a479 = po_line_id;
        -- the order line and the receipt line are the same ITEM in the same UNIT (checked here, independent of the role-gated link guard of 0045 and of the service): a different item or unit would value the receipt from another item's net or by a wrong proportion
        IF po_item IS DISTINCT FROM rl_item OR po_unit IS DISTINCT FROM rl_unit THEN RAISE EXCEPTION 'the order line and the receipt line must have the same item and unit'; END IF;
        SELECT d.c_56e38e95 INTO po_type FROM t_04d17dc0 d WHERE d.c_cceb8d4c = po_doc;
        IF po_type IS DISTINCT FROM 'purchase_order' THEN RAISE EXCEPTION 'the source of a valuation is a purchase order'; END IF;
        -- the SEALED order line (company migration 0046): its net after line discount and its quantity; a line without a sealed row is ambiguous and refused
        SELECT p.c_3f234c31, p.c_c1dc66b7 INTO po_net, po_qty
          FROM t_43a0bb9b p WHERE p.c_015544c7 = po_doc AND p.c_a198a0d5 = po_line_no;
        IF po_net IS NULL THEN RAISE EXCEPTION 'the order line has no sealed amount'; END IF;
        -- P-3 (money decimals): the sealed LineNet was rounded to the PRICING money decimals of the company, sealed in the snapshot (hash verified when the order was submitted); the valuation rounds to the minor units of the BASE CURRENCY.
        -- Whenever the two differ the valuation is ambiguous and REFUSED (fail closed; an invalid snapshot raises on the cast). The snapshot LineNet must also equal the stored LineNet.
        SELECT (p.c_467621e4::jsonb ->> 'MoneyDecimals')::int, (p.c_467621e4::jsonb ->> 'LineNet')::numeric INTO po_money_dec, po_snap_net
          FROM t_43a0bb9b p WHERE p.c_015544c7 = po_doc AND p.c_a198a0d5 = po_line_no;
        IF po_money_dec IS DISTINCT FROM minor::int OR po_snap_net IS DISTINCT FROM po_net THEN RAISE EXCEPTION 'the pricing money decimals of the order line differ from the minor units of the base currency'; END IF;
        -- the residual is decided from the quantity ALREADY VALUED (earlier valuation rows of this order line, whatever receipt or line they belong to), never from links: a link of a sibling line of the same receipt has no valuation row yet
        SELECT coalesce(sum(v.c_786f13c8), 0) INTO valued_qty FROM t_ec36e9b9 v WHERE v.c_424ba470 = po_doc AND v.c_faad49f3 = po_line_no;
        IF valued_qty + rl_qty > po_qty THEN RAISE EXCEPTION 'the valued quantity of an order line never exceeds its ordered quantity'; END IF;
        -- the split of the last lines depends on the insertion order, so the order is fixed: the lines of one receipt that draw on the same order line are valued in ascending line number
        IF EXISTS (SELECT 1 FROM t_ec36e9b9 v WHERE v.c_76b9ae7a = NEW.c_76b9ae7a AND v.c_424ba470 = po_doc AND v.c_faad49f3 = po_line_no AND v.c_03f8658a > NEW.c_03f8658a) THEN
            RAISE EXCEPTION 'the valuation rows of one receipt for one order line are written in ascending line order'; END IF;
        SELECT coalesce(sum(v.c_ae38e6fc), 0) INTO prior FROM t_ec36e9b9 v WHERE v.c_424ba470 = po_doc AND v.c_faad49f3 = po_line_no;
        residual := (valued_qty + rl_qty = po_qty);                          -- this line completes the order line (a short-closed line is never completed: its valued quantity plus the closed quantity equal the line)
        expected := CASE WHEN residual THEN round(po_net, minor) - prior ELSE round(po_net * rl_qty / po_qty, minor) END;   -- round(numeric, n): half away from zero (C# MidpointRounding.AwayFromZero)
        IF expected < 0 THEN RAISE EXCEPTION 'the valuation of the completing receipt would be negative'; END IF;
        IF NEW.c_424ba470 IS DISTINCT FROM po_doc OR NEW.c_faad49f3 IS DISTINCT FROM po_line_no OR NEW.c_7eb59ecc IS DISTINCT FROM po_net OR NEW.c_9074a8ea IS DISTINCT FROM po_qty
           OR NEW.c_786f13c8 IS DISTINCT FROM rl_qty OR NEW.c_32d5d6cb IS DISTINCT FROM prior OR NEW.c_3aac9b62 IS DISTINCT FROM residual
           OR NEW.c_ae38e6fc IS DISTINCT FROM expected THEN RAISE EXCEPTION 'the valuation does not equal the derivation from the sealed order line'; END IF;
    ELSE
        IF EXISTS (SELECT 1 FROM t_9551bdbe k WHERE k.c_8702ed66 = rl_id) THEN RAISE EXCEPTION 'a verified-information valuation is for a receipt line without any order link'; END IF;
        SELECT count(*), string_agg(a.c_65bde0b1::text || ':' || a.c_5b654f92, ';' ORDER BY a.c_65bde0b1) INTO att_count, att_evidence
          FROM t_f3dfaa38 a WHERE a.c_9b5672bf = 'commercial_document' AND a.c_88621505 = NEW.c_76b9ae7a AND a.c_24b87a8d = 1;
        IF att_count < 1 OR NEW.c_b1af27c6 <> att_count OR NEW.c_68640ff5 IS DISTINCT FROM att_evidence THEN RAISE EXCEPTION 'a verified-information valuation seals at least one active source attachment'; END IF;
    END IF;
    -- the stock posting line: derived from the physical event of the receipt line (event line ordinal = posting line number), never taken from the caller; EXACTLY ONE event line may cover the receipt line (any kind or mode)
    SELECT count(*) INTO n_ev FROM t_061f78a4 el JOIN t_bc40bf96 e ON e.c_534cee87 = el.c_08c41cf1
     WHERE e.c_031d67ef = NEW.c_76b9ae7a AND el.c_ba8e4cdf = rl_id;
    IF n_ev <> 1 THEN RAISE EXCEPTION 'exactly one physical event line must cover the receipt line'; END IF;
    SELECT e.c_534cee87, e.c_88eac513, el.c_98e17048, el.c_4edc86fb INTO ev_id, ev_stock, ev_line, ev_qty
      FROM t_bc40bf96 e JOIN t_061f78a4 el ON el.c_08c41cf1 = e.c_534cee87
     WHERE e.c_031d67ef = NEW.c_76b9ae7a AND el.c_ba8e4cdf = rl_id;
    IF ev_stock IS NULL THEN RAISE EXCEPTION 'the receipt event has no stock document'; END IF;
    SELECT p.c_fc71418e INTO posting FROM t_4d4b251f p WHERE p.c_eb889fd0 = ev_stock;
    SELECT pl.c_ea5e66bd, pl.c_7a455438, pl.c_b691de84 INTO pl_amount, pl_item, pl_qty
      FROM t_7eb4c679 pl WHERE pl.c_ecf9865c = posting AND pl.c_8c33b614 = ev_line;
    IF posting IS NULL OR pl_amount IS NULL THEN RAISE EXCEPTION 'the stock posting of the receipt line does not exist yet'; END IF;
    IF NEW.c_d30245f3 <> posting OR NEW.c_d0f9be13 <> ev_line OR pl_item <> rl_item OR pl_qty <> ev_qty OR NEW.c_ae38e6fc <> pl_amount THEN
        RAISE EXCEPTION 'the valuation must equal the stock posting line of the receipt (reference, item, quantity and amount)'; END IF;
    IF NEW.c_570d0ee2 <> f_6d655503(NEW) THEN RAISE EXCEPTION 'the content hash does not match the row'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_e744e262 BEFORE INSERT ON t_ec36e9b9 FOR EACH ROW EXECUTE FUNCTION f_edc51194();

CREATE FUNCTION f_893ddc6c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'receipt valuation rows are append-only';
END;
$$;
CREATE TRIGGER r_e8f900c2 BEFORE UPDATE OR DELETE ON t_ec36e9b9 FOR EACH ROW EXECUTE FUNCTION f_893ddc6c();
CREATE TRIGGER r_b4008085 BEFORE TRUNCATE ON t_ec36e9b9 FOR EACH STATEMENT EXECUTE FUNCTION f_893ddc6c();

-- THE COMMIT CHECK (fail closed when a counterpart does not exist): an APPROVED goods receipt WITH A STOCK EFFECT (a separate-mode receipt always, a direct-mode receipt once it has a physical event) has exactly one valuation row per line, whose stored hash matches, and each amount equals its stock posting line.
-- Fired DEFERRED from FIVE sides (the valuation insert, the receipt document reaching approved in separate mode, a physical event insert, a physical event line insert, and a stock posting line insert whose stock document is a receipt's event), so no single missing or reordered write on these paths can bypass it.
-- SET CONSTRAINTS ALL IMMEDIATE only makes the check run earlier, where a missing counterpart refuses (fail closed). Posting lines and valuation rows are append-only, so a checked pair cannot change afterwards.
CREATE FUNCTION f_824b046c(doc uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    dtype text; dstatus smallint; dmode smallint; nlines int; nrows int; r record; pl_amount numeric; ev_stock uuid; posting uuid; has_event boolean; n_ev int;
BEGIN
    SELECT d.c_56e38e95, d.c_8cb62046, d.c_523bf0a9 INTO dtype, dstatus, dmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = doc;
    IF NOT FOUND OR dtype <> 'goods_receipt' THEN RETURN; END IF;
    SELECT count(*) INTO nrows FROM t_ec36e9b9 v WHERE v.c_76b9ae7a = doc;
    IF dstatus <> 3 THEN
        IF nrows > 0 THEN RAISE EXCEPTION 'valuation rows exist for a goods receipt that is not approved'; END IF;
        RETURN;
    END IF;
    SELECT EXISTS (SELECT 1 FROM t_bc40bf96 e WHERE e.c_031d67ef = doc) INTO has_event;
    -- a SEPARATE-mode receipt is always checked (it creates its stock effect at approval); a direct-mode receipt only once it has a physical event (a skeleton receipt without stock effect is outside)
    IF dmode <> 2 AND NOT has_event AND nrows = 0 THEN RETURN; END IF;
    SELECT count(*) INTO nlines FROM t_33fca2e4 l WHERE l.c_84431fb3 = doc;
    IF nlines = 0 OR nrows <> nlines THEN RAISE EXCEPTION 'every line of a goods receipt with a stock effect needs exactly one valuation row'; END IF;
    FOR r IN SELECT v.*, l.c_57d9a479 AS line_id FROM t_ec36e9b9 v JOIN t_33fca2e4 l ON l.c_84431fb3 = v.c_76b9ae7a AND l.c_25794504 = v.c_03f8658a WHERE v.c_76b9ae7a = doc LOOP
        IF r.c_570d0ee2 <> (SELECT f_6d655503(h) FROM t_ec36e9b9 h WHERE h.c_76b9ae7a = r.c_76b9ae7a AND h.c_03f8658a = r.c_03f8658a) THEN
            RAISE EXCEPTION 'a valuation row does not match its content hash'; END IF;
        SELECT count(*) INTO n_ev FROM t_061f78a4 el JOIN t_bc40bf96 e ON e.c_534cee87 = el.c_08c41cf1
         WHERE e.c_031d67ef = doc AND el.c_ba8e4cdf = r.line_id;
        IF n_ev <> 1 THEN RAISE EXCEPTION 'exactly one physical event line must cover each receipt line'; END IF;
        SELECT e.c_88eac513 INTO ev_stock FROM t_bc40bf96 e JOIN t_061f78a4 el ON el.c_08c41cf1 = e.c_534cee87
         WHERE e.c_031d67ef = doc AND el.c_ba8e4cdf = r.line_id AND el.c_98e17048 = r.c_d0f9be13;
        SELECT p.c_fc71418e INTO posting FROM t_4d4b251f p WHERE p.c_eb889fd0 = ev_stock;
        SELECT pl.c_ea5e66bd INTO pl_amount FROM t_7eb4c679 pl WHERE pl.c_ecf9865c = posting AND pl.c_8c33b614 = r.c_d0f9be13;
        IF posting IS NULL OR posting <> r.c_d30245f3 OR pl_amount IS NULL OR pl_amount <> r.c_ae38e6fc THEN RAISE EXCEPTION 'a valuation amount differs from its stock posting line (or the posting is missing)'; END IF;
    END LOOP;
END;
$$;

CREATE FUNCTION f_efc323b1() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_824b046c(NEW.c_76b9ae7a);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_0b211500 AFTER INSERT ON t_ec36e9b9 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_efc323b1();

CREATE FUNCTION f_dfcecc46() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_824b046c(NEW.c_cceb8d4c);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_cb4b8e69 AFTER INSERT OR UPDATE ON t_04d17dc0 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.c_56e38e95 = 'goods_receipt' AND NEW.c_523bf0a9 = 2) EXECUTE FUNCTION f_dfcecc46();

CREATE FUNCTION f_1254c9af() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    d uuid;
BEGIN
    FOR d IN SELECT DISTINCT e.c_031d67ef FROM t_bc40bf96 e JOIN t_4d4b251f p ON p.c_eb889fd0 = e.c_88eac513
                WHERE p.c_fc71418e = NEW.c_ecf9865c LOOP
        PERFORM f_824b046c(d);
    END LOOP;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_fec5ca55 AFTER INSERT ON t_7eb4c679 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_1254c9af();

-- the physical event side: a new event (or event line) for a goods receipt re-runs the check, so a second event pointing a valued line at another posting cannot commit
CREATE FUNCTION f_44b347a6() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_824b046c(NEW.c_031d67ef);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_b07299bb AFTER INSERT ON t_bc40bf96 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_44b347a6();

CREATE FUNCTION f_a13a5e44() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_824b046c((SELECT e.c_031d67ef FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_08c41cf1));
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_af74dd2e AFTER INSERT ON t_061f78a4 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_a13a5e44();

-- the LINK side: a Fulfils link INTO a receipt line that already has a valuation row must be the one the row records (basis 1: from the recorded order line) and is refused for a basis 2 row (verified information is only for a line without any order link). Without this, a link written
-- after the valuation would count the line as received against the order line while its quantity is not valued on the order, and the order line could never reach its residual. Immediate, new trigger on the existing link table (no existing object is changed).
CREATE FUNCTION f_fbdaf97f() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    rdoc uuid; rno int; vbasis smallint; vpo uuid; vpono int;
BEGIN
    IF NEW.c_9c158568 <> 1 THEN RETURN NULL; END IF;
    SELECT l.c_84431fb3, l.c_25794504 INTO rdoc, rno FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_8702ed66;
    SELECT v.c_da274e2c, v.c_424ba470, v.c_faad49f3 INTO vbasis, vpo, vpono FROM t_ec36e9b9 v WHERE v.c_76b9ae7a = rdoc AND v.c_03f8658a = rno;
    IF NOT FOUND THEN RETURN NULL; END IF;
    IF vbasis = 2 THEN RAISE EXCEPTION 'a valued receipt line on verified information takes no order link'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_33fca2e4 p WHERE p.c_57d9a479 = NEW.c_e817adff AND p.c_84431fb3 = vpo AND p.c_25794504 = vpono) THEN
        RAISE EXCEPTION 'a valued receipt line takes no further link than the order line its valuation records'; END IF;
    RETURN NULL;
END;
$$;
CREATE TRIGGER r_803c8bd6 AFTER INSERT ON t_9551bdbe FOR EACH ROW EXECUTE FUNCTION f_fbdaf97f();
