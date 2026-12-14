-- Migration 0075: print template data model (Phase 3.26 slice a). Forward-only and ADDITIVE: THREE new tables, their guard functions and triggers; no existing object is replaced or modified; nothing is seeded (NO preset template,
-- NO preset code); runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE of the names, the active flag and the revision of a template; never DELETE or TRUNCATE).
-- INERT: no rendering engine and no designer exist, nothing prints from these tables, no document references them yet; they stay empty. The layout body is an opaque JSON object whose structure is defined by the later rendering slice.
-- WHAT IT IS: a template (per document type and paper size A4 = 1, A5 = 2, thermal = 3) with IMMUTABLE contiguously numbered versions (a change is a new version; PostgreSQL derives the number and recomputes the sha256 of the body)
-- and a SEAL per document: the version used when a document was approved or printed, written once and never changed, so a historic document reproduces its original template (acceptance criterion of 3.26).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0075-print-templates.cjs (logical dictionary: CompanySchema.PrintTemplates.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_f5fe0380 (
    c_88ece6ff uuid NOT NULL,
    c_aa774c74 text NOT NULL,
    c_2031be40 text NOT NULL,
    c_b04e6916 smallint NOT NULL,
    c_e14df453 text NULL,
    c_5c449b44 text NULL,
    c_37549580 boolean NOT NULL,
    c_81a45338 bigint NOT NULL,
    c_b4a71837 uuid NOT NULL,
    c_b3bffa1d timestamptz NOT NULL,
    c_28e97be1 timestamptz NOT NULL,
    CONSTRAINT k_db086d2c PRIMARY KEY (c_88ece6ff),
    CONSTRAINT k_55a12ac0 UNIQUE (c_aa774c74),
    CONSTRAINT k_e6dac06c CHECK (c_81a45338 >= 1 AND c_b04e6916 IN (1, 2, 3) AND c_aa774c74 ~ '^[A-Z0-9][A-Z0-9._-]{0,29}$' AND c_2031be40 ~ '^[a-z][a-z0-9_]{0,63}$'
        AND (c_e14df453 IS NOT NULL OR c_5c449b44 IS NOT NULL)
        AND (c_e14df453 IS NULL OR (c_e14df453 = btrim(c_e14df453) AND char_length(c_e14df453) BETWEEN 1 AND 120))
        AND (c_5c449b44 IS NULL OR (c_5c449b44 = btrim(c_5c449b44) AND char_length(c_5c449b44) BETWEEN 1 AND 120)))
);
CREATE INDEX k_1d4c987a ON t_f5fe0380 (c_2031be40);
CREATE FUNCTION f_34f11799() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_81a45338 <> 1 THEN RAISE EXCEPTION 'a print template starts at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_88ece6ff <> OLD.c_88ece6ff OR NEW.c_aa774c74 <> OLD.c_aa774c74 OR NEW.c_2031be40 <> OLD.c_2031be40 OR NEW.c_b04e6916 <> OLD.c_b04e6916
       OR NEW.c_b4a71837 <> OLD.c_b4a71837 OR NEW.c_b3bffa1d <> OLD.c_b3bffa1d THEN
        RAISE EXCEPTION 'the code, document type and paper size of a print template never change (a different layout is a new template)'; END IF;
    IF NEW.c_81a45338 <> OLD.c_81a45338 + 1 THEN RAISE EXCEPTION 'the revision of a print template advances by one'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_316f8246() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print templates are never deleted (deactivate instead)';
END;
$$;
CREATE TRIGGER r_ad302c22 BEFORE INSERT OR UPDATE ON t_f5fe0380 FOR EACH ROW EXECUTE FUNCTION f_34f11799();
CREATE TRIGGER r_85b5a892 BEFORE DELETE ON t_f5fe0380 FOR EACH ROW EXECUTE FUNCTION f_316f8246();
CREATE TRIGGER r_3fcfba50 BEFORE TRUNCATE ON t_f5fe0380 FOR EACH STATEMENT EXECUTE FUNCTION f_316f8246();

CREATE TABLE t_78662cda (
    c_88131840 uuid NOT NULL,
    c_4bf68e6e integer NOT NULL,
    c_7d9fdbcb text NOT NULL,
    c_d2d69a3e char(64) NOT NULL,
    c_cf9ee7c3 uuid NOT NULL,
    c_a23656e6 timestamptz NOT NULL,
    CONSTRAINT k_bbdf3c6d PRIMARY KEY (c_88131840, c_4bf68e6e),
    CONSTRAINT k_d4cc9582 FOREIGN KEY (c_88131840) REFERENCES t_f5fe0380 (c_88ece6ff),
    CONSTRAINT k_99a040ab CHECK (c_4bf68e6e >= 1 AND c_d2d69a3e ~ '^[0-9a-f]{64}$' AND char_length(c_7d9fdbcb) BETWEEN 2 AND 1048576)
);
CREATE FUNCTION f_b5c0a22d() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    active boolean;
    last_version integer;
BEGIN
    -- the template row is the lock that serialises concurrent new versions of ONE template
    SELECT x.c_37549580 INTO active FROM t_f5fe0380 x WHERE x.c_88ece6ff = NEW.c_88131840 FOR NO KEY UPDATE;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'a version is added to an active print template only'; END IF;
    SELECT coalesce(max(y.c_4bf68e6e), 0) INTO last_version FROM t_78662cda y WHERE y.c_88131840 = NEW.c_88131840;
    IF NEW.c_4bf68e6e <> last_version + 1 THEN RAISE EXCEPTION 'print template versions are numbered contiguously from 1'; END IF;
    IF jsonb_typeof(NEW.c_7d9fdbcb::jsonb) <> 'object' THEN RAISE EXCEPTION 'the body of a print template version is a JSON object'; END IF;
    IF NEW.c_d2d69a3e <> encode(sha256(convert_to(NEW.c_7d9fdbcb, 'UTF8')), 'hex') THEN RAISE EXCEPTION 'the body hash of a print template version is derived by the database and does not match'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_acd8ad7c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print template versions are immutable';
END;
$$;
CREATE TRIGGER r_54c3d18b BEFORE INSERT ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_b5c0a22d();
CREATE TRIGGER r_e3e07166 BEFORE UPDATE ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_acd8ad7c();
CREATE TRIGGER r_d0b3cbfc BEFORE DELETE ON t_78662cda FOR EACH ROW EXECUTE FUNCTION f_acd8ad7c();
CREATE TRIGGER r_7db26f2c BEFORE TRUNCATE ON t_78662cda FOR EACH STATEMENT EXECUTE FUNCTION f_acd8ad7c();

CREATE TABLE t_daa494ff (
    c_263c67df text NOT NULL,
    c_21fab8cf uuid NOT NULL,
    c_b3d97270 uuid NOT NULL,
    c_8e4a8f51 integer NOT NULL,
    c_20ec2caf char(64) NOT NULL,
    c_4e7f2010 uuid NOT NULL,
    c_fbe58429 timestamptz NOT NULL,
    CONSTRAINT k_98f852e9 PRIMARY KEY (c_263c67df, c_21fab8cf),
    CONSTRAINT k_d6a3ea86 FOREIGN KEY (c_b3d97270, c_8e4a8f51) REFERENCES t_78662cda (c_88131840, c_4bf68e6e),
    CONSTRAINT k_7a555540 CHECK (c_263c67df ~ '^[a-z][a-z0-9_]{0,63}$' AND c_20ec2caf ~ '^[0-9a-f]{64}$')
);
CREATE FUNCTION f_9bb2dd46() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dtype text;
    active boolean;
    sha text;
BEGIN
    SELECT x.c_2031be40, x.c_37549580 INTO dtype, active FROM t_f5fe0380 x WHERE x.c_88ece6ff = NEW.c_b3d97270;
    IF dtype IS DISTINCT FROM NEW.c_263c67df THEN RAISE EXCEPTION 'the template is not a template of this document type'; END IF;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'an inactive print template cannot be sealed onto a document'; END IF;
    SELECT y.c_d2d69a3e INTO sha FROM t_78662cda y WHERE y.c_88131840 = NEW.c_b3d97270 AND y.c_4bf68e6e = NEW.c_8e4a8f51;
    IF sha IS DISTINCT FROM NEW.c_20ec2caf THEN RAISE EXCEPTION 'the sealed body hash differs from the version'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION f_df522baa() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'the print template seal of a document is written once and never changes';
END;
$$;
CREATE TRIGGER r_63009eb5 BEFORE INSERT ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_9bb2dd46();
CREATE TRIGGER r_18599031 BEFORE UPDATE ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_df522baa();
CREATE TRIGGER r_e0cdc0d7 BEFORE DELETE ON t_daa494ff FOR EACH ROW EXECUTE FUNCTION f_df522baa();
CREATE TRIGGER r_87251aff BEFORE TRUNCATE ON t_daa494ff FOR EACH STATEMENT EXECUTE FUNCTION f_df522baa();
