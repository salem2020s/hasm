# Proposed revision of the 0055 draft (PROPOSAL TEXT ONLY; NOT authorized; the `.sql.draft` is untouched)

Source: `docs/strategy/mig/0055-DESIGN-RESOLUTION.md`, question 3 (revised after independent reviews H-1, H-2, M-3). Base draft: `0055_system_dr_stores.sql.draft`, sha256 `e8705d29a6fab6e5fe1c4274b011ecc13f38e80ec2b952dfb5dd403f82756f04`. ANY of the changes below alters the bytes, so that hash would NO LONGER apply; the revised file and its new hash are produced only when the owner asks for an authorization request. Names below are placeholders (`t_dr_hw`, `f_dr_hw`); real names come from the generator scheme (seed `hasm.system.dr-stores.v1:`), which also changes the hash. Syntax and behaviour NOT VERIFIED (no PostgreSQL run).

## Change 1: retention literal (nonce guard `f_390545f2`)

Delete allowed only when the high-water row shows the clock reached expiry + 25 h (replaces `OLD.c_c9148926 < now() - interval '24 hours'`):

    IF TG_OP = 'DELETE'
       AND (SELECT hw FROM t_dr_hw) >= OLD.c_c9148926 + interval '25 hours' THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'dr_nonce_append_only';

(`c_c9148926` is the nonce expiry, inferred from the draft; 25 h is strictly more conservative than the documented expiry + 24 h + skew and gives about one hour of tolerance between the application and database clocks.) The function is not SECURITY DEFINER, no dynamic SQL.

## Change 2: new single-row high-water table

    CREATE TABLE t_dr_hw (
        id smallint NOT NULL,
        hw timestamptz NOT NULL,
        CONSTRAINT k_dr_hw_pk PRIMARY KEY (id),
        CONSTRAINT k_dr_hw_one CHECK (id = 1)
    );
    -- guard: UPDATE only, never decreasing; no DELETE, no TRUNCATE; INSERT limited to one row by the primary key and check
    CREATE FUNCTION f_dr_hw() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF TG_OP = 'UPDATE' AND NEW.id = OLD.id AND NEW.hw >= OLD.hw THEN RETURN NEW; END IF;
        RAISE EXCEPTION 'dr_high_water_monotonic';
    END;
    $$;
    CREATE TRIGGER r_dr_hw BEFORE UPDATE OR DELETE ON t_dr_hw FOR EACH ROW EXECUTE FUNCTION f_dr_hw();
    CREATE TRIGGER r_dr_hw_t BEFORE TRUNCATE ON t_dr_hw FOR EACH STATEMENT EXECUTE FUNCTION f_dr_hw();

No row is seeded by the migration: the installation admin command inserts the single row (initial value the installation `created_at`) in the same transaction as the installation row. Runtime grants (INSERT/SELECT, UPDATE of `hw` only) are companion code (`SystemRuntimePrivileges`, security review).

## Change 3: header text (review L-7)

The header must say: signature algorithm decided by D-557; restore-epoch link decided as code (existing restore marker, mandatory on every restore); the high-water mark is decided as a DATABASE-ENFORCED single-row monotonic store (this file), skew is code (60 s); and replace "(PROPOSED number, lead allocates)" with the allocated number text once recorded in `docs/INTEGRATION-STATUS.md`. The old header sentence "NOT DECIDED HERE ... the monotonic high-water mark of purged nonces" must be removed (it is decided here). Also update "THREE new tables" to FOUR.

## Alternative variant (same hash consequence)

Never purge: remove the delete branch entirely (guard refuses every delete), no high-water table; the clock check then uses max(newest consumed, marker, installation created_at), which is sound only because no row is ever removed. Simpler, larger table over time (tiny: DR tokens are rare).

## Forward clock jump (M-3)

High-water after a consume cannot exceed that token's `expiresAt` (a custodian-signed window must contain `now`); a purge advances it only to a purged row's expiry + 25 h (data-derived). Worst case lock-out is bounded (about 49 h after the latest real consumption); no decrease path exists in the schema by design (any decrease would need a trigger switch and reopen replay). An emergency decrease command, if the owner wanted one, is a new owner-reserved security decision; nothing is proposed or authorized here.
