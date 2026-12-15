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
        IF TG_OP = 'UPDATE' AND NEW.id = OLD.id AND NEW.hw >= OLD.hw
           AND NEW.hw <= GREATEST(OLD.hw, transaction_timestamp(),
                                  COALESCE((SELECT max(c_c9148926) FROM t_83041ff6), '-infinity'::timestamptz) + interval '25 hours') THEN
            RETURN NEW;
        END IF;
        RAISE EXCEPTION 'dr_high_water_monotonic';
    END;
    $$;
    CREATE TRIGGER r_dr_hw BEFORE UPDATE OR DELETE ON t_dr_hw FOR EACH ROW EXECUTE FUNCTION f_dr_hw();
    CREATE TRIGGER r_dr_hw_t BEFORE TRUNCATE ON t_dr_hw FOR EACH STATEMENT EXECUTE FUNCTION f_dr_hw();

No row is seeded by the migration: the installation admin command (owner account, admin time only) inserts the single row (initial value the installation `created_at`) in the same transaction as the installation row. Runtime grants are companion code (`SystemRuntimePrivileges`, security review): SELECT and UPDATE of `hw` only, NO INSERT on this table (review L-9); the guard above also bounds an UPDATE by the database clock and by stored nonce expiries (review M-4); the purge updates the mark BEFORE deleting so the guard still sees the rows. Honest residual: the database cannot know real time, so a subverted runtime role on a host with a jumped clock could set the mark to the jumped database clock (lock-out, never replay); see the resolution document, Q3.

## Change 4 (review M-5): nonce expiry upper bound

Extend the nonce guard (or add a BEFORE INSERT trigger on `t_83041ff6`) so that an INSERT is refused when the expiry is later than `now() + interval '24 hours 1 minute'` (24 h token maximum + 60 s skew):

    IF TG_OP = 'INSERT' AND NEW.c_c9148926 > now() + interval '24 hours 1 minute' THEN
        RAISE EXCEPTION 'dr_nonce_expiry_too_far';
    END IF;

This keeps the high-water cap term (max stored expiry + 25 h) bounded by the real clock plus about 49 h, so a runtime insert cannot lock DR out. Not SECURITY DEFINER, no dynamic SQL; syntax NOT VERIFIED; the bytes and hash change (as for all changes here).

## Change 3: header text (review L-7)

The header must say: signature algorithm decided by D-557; restore-epoch link decided as code (existing restore marker, mandatory on every restore); the high-water mark is decided as a DATABASE-ENFORCED single-row monotonic store (this file), skew is code (60 s); and replace "(PROPOSED number, lead allocates)" with the allocated number text once recorded in `docs/INTEGRATION-STATUS.md`. The old header sentence "NOT DECIDED HERE ... the monotonic high-water mark of purged nonces" must be removed (it is decided here). Also update "THREE new tables" to FOUR.

## Alternative variant (same hash consequence)

Never purge: remove the delete branch entirely (guard refuses every delete), no high-water table; the clock check then uses max(newest consumed, marker, installation created_at), which is sound only because no row is ever removed. Simpler, larger table over time (tiny: DR tokens are rare).

## Forward clock jump (M-3)

The database-enforced cap is the guard of Change 2 (not above max(old, transaction clock, max stored expiry + 25 h)); real-time bounds are code (a consume needs a signed window containing `now`). Worst case lock-out is bounded (about 49 h after the latest real consumption); no decrease path exists in the schema by design (any decrease would need a trigger switch and reopen replay). An emergency decrease command, if the owner wanted one, is a new owner-reserved security decision; nothing is proposed or authorized here.
