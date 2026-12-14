#!/usr/bin/env node
// Deterministic generator for the company migration of the "print template data model" (Phase 3.26 slice (a): templates, immutable numbered versions, per-document seal of the version used; NO rendering engine and NO designer UI,
// those belong to the UI track; docs/PHASE-3.20-3.22-B6-NOTES.md).
// NOT AUTHORIZED, BRANCH ONLY: the migration exists ONLY on feature/b6-drafts-local (Class B, ODP-01 B; docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md). Number 0075 is PROVISIONAL (the loader refuses gaps, so this branch does
// NOT load as a standalone company migration set; the final number is allocated by merge order in docs/INTEGRATION-STATUS.md). HASM_MIGRATION_NUMBER=00NN overrides the file number for a scratch run.
// Usage:  node tools/schema/company-0075-print-templates.cjs --write | --check
const { run } = require("./lib-b6-generator.cjs");
const T = "{{PrintTemplate}}", V = "{{PrintTemplateVersion}}", S = "{{PrintTemplateSeal}}";
const t = (n) => `{{PrintTemplate.${n}}}`, v = (n) => `{{PrintTemplateVersion.${n}}}`, s = (n) => `{{PrintTemplateSeal.${n}}}`;
// NOTE: like the 0044, 0045, 0049, 0066, 0067 and 0069 functions, the guard functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no TEMP
// privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template.
run({
  defaultNumber: "0075", slug: "print_templates", csName: "PrintTemplates", mapName: "PrintTemplatesMap", seed: "hasm.company.print-templates.v1:",
  title: "the print template data model (Phase 3.26 slice a)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: print template data model (Phase 3.26 slice a). Forward-only and ADDITIVE: THREE new tables, their guard functions and triggers; no existing object is replaced or modified; nothing is seeded (NO preset template,
-- NO preset code); runtime privileges are NOT granted here (CompanyRuntimePrivileges: SELECT and INSERT, plus column-level UPDATE of the names, the active flag and the revision of a template; never DELETE or TRUNCATE).
-- INERT: no rendering engine and no designer exist, nothing prints from these tables, no document references them yet; they stay empty. The layout body is an opaque JSON object whose structure is defined by the later rendering slice.
-- WHAT IT IS: a template (per document type and paper size A4 = 1, A5 = 2, thermal = 3) with IMMUTABLE contiguously numbered versions (a change is a new version; PostgreSQL derives the number and recomputes the sha256 of the body)
-- and a SEAL per document: the version used when a document was approved or printed, written once and never changed, so a historic document reproduces its original template (acceptance criterion of 3.26).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0075-print-templates.cjs (logical dictionary: CompanySchema.PrintTemplates.cs). Do not edit by hand: re-run the generator.

CREATE TABLE ${T} (
    ${t("Id")} uuid NOT NULL,
    ${t("Code")} text NOT NULL,
    ${t("DocumentType")} text NOT NULL,
    ${t("PaperSize")} smallint NOT NULL,
    ${t("NameAr")} text NULL,
    ${t("NameEn")} text NULL,
    ${t("IsActive")} boolean NOT NULL,
    ${t("Revision")} bigint NOT NULL,
    ${t("CreatedBy")} uuid NOT NULL,
    ${t("CreatedAtUtc")} timestamptz NOT NULL,
    ${t("UpdatedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${t("Pk")} PRIMARY KEY (${t("Id")}),
    CONSTRAINT ${t("UqCode")} UNIQUE (${t("Code")}),
    CONSTRAINT ${t("CkValues")} CHECK (${t("Revision")} >= 1 AND ${t("PaperSize")} IN (1, 2, 3) AND ${t("Code")} ~ '^[A-Z0-9][A-Z0-9._-]{0,29}$' AND ${t("DocumentType")} ~ '^[a-z][a-z0-9_]{0,63}$'
        AND (${t("NameAr")} IS NOT NULL OR ${t("NameEn")} IS NOT NULL)
        AND (${t("NameAr")} IS NULL OR (${t("NameAr")} = btrim(${t("NameAr")}) AND char_length(${t("NameAr")}) BETWEEN 1 AND 120))
        AND (${t("NameEn")} IS NULL OR (${t("NameEn")} = btrim(${t("NameEn")}) AND char_length(${t("NameEn")}) BETWEEN 1 AND 120)))
);
CREATE INDEX ${t("IxDocumentType")} ON ${T} (${t("DocumentType")});
CREATE FUNCTION ${t("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${t("Revision")} <> 1 THEN RAISE EXCEPTION 'a print template starts at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.${t("Id")} <> OLD.${t("Id")} OR NEW.${t("Code")} <> OLD.${t("Code")} OR NEW.${t("DocumentType")} <> OLD.${t("DocumentType")} OR NEW.${t("PaperSize")} <> OLD.${t("PaperSize")}
       OR NEW.${t("CreatedBy")} <> OLD.${t("CreatedBy")} OR NEW.${t("CreatedAtUtc")} <> OLD.${t("CreatedAtUtc")} THEN
        RAISE EXCEPTION 'the code, document type and paper size of a print template never change (a different layout is a new template)'; END IF;
    IF NEW.${t("Revision")} <> OLD.${t("Revision")} + 1 THEN RAISE EXCEPTION 'the revision of a print template advances by one'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${t("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print templates are never deleted (deactivate instead)';
END;
$$;
CREATE TRIGGER ${t("TrRow")} BEFORE INSERT OR UPDATE ON ${T} FOR EACH ROW EXECUTE FUNCTION ${t("FnGuard")}();
CREATE TRIGGER ${t("TrDelete")} BEFORE DELETE ON ${T} FOR EACH ROW EXECUTE FUNCTION ${t("FnRefuse")}();
CREATE TRIGGER ${t("TrTruncate")} BEFORE TRUNCATE ON ${T} FOR EACH STATEMENT EXECUTE FUNCTION ${t("FnRefuse")}();

CREATE TABLE ${V} (
    ${v("TemplateId")} uuid NOT NULL,
    ${v("Version")} integer NOT NULL,
    ${v("Body")} text NOT NULL,
    ${v("BodySha256")} char(64) NOT NULL,
    ${v("CreatedBy")} uuid NOT NULL,
    ${v("CreatedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${v("Pk")} PRIMARY KEY (${v("TemplateId")}, ${v("Version")}),
    CONSTRAINT ${v("FkTemplate")} FOREIGN KEY (${v("TemplateId")}) REFERENCES ${T} (${t("Id")}),
    CONSTRAINT ${v("CkValues")} CHECK (${v("Version")} >= 1 AND ${v("BodySha256")} ~ '^[0-9a-f]{64}$' AND char_length(${v("Body")}) BETWEEN 2 AND 1048576)
);
CREATE FUNCTION ${v("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    active boolean;
    last_version integer;
BEGIN
    -- the template row is the lock that serialises concurrent new versions of ONE template
    SELECT x.${t("IsActive")} INTO active FROM ${T} x WHERE x.${t("Id")} = NEW.${v("TemplateId")} FOR NO KEY UPDATE;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'a version is added to an active print template only'; END IF;
    SELECT coalesce(max(y.${v("Version")}), 0) INTO last_version FROM ${V} y WHERE y.${v("TemplateId")} = NEW.${v("TemplateId")};
    IF NEW.${v("Version")} <> last_version + 1 THEN RAISE EXCEPTION 'print template versions are numbered contiguously from 1'; END IF;
    IF jsonb_typeof(NEW.${v("Body")}::jsonb) <> 'object' THEN RAISE EXCEPTION 'the body of a print template version is a JSON object'; END IF;
    IF NEW.${v("BodySha256")} <> encode(sha256(convert_to(NEW.${v("Body")}, 'UTF8')), 'hex') THEN RAISE EXCEPTION 'the body hash of a print template version is derived by the database and does not match'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${v("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'print template versions are immutable';
END;
$$;
CREATE TRIGGER ${v("TrRow")} BEFORE INSERT ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnGuard")}();
CREATE TRIGGER ${v("TrUpdate")} BEFORE UPDATE ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnRefuse")}();
CREATE TRIGGER ${v("TrDelete")} BEFORE DELETE ON ${V} FOR EACH ROW EXECUTE FUNCTION ${v("FnRefuse")}();
CREATE TRIGGER ${v("TrTruncate")} BEFORE TRUNCATE ON ${V} FOR EACH STATEMENT EXECUTE FUNCTION ${v("FnRefuse")}();

CREATE TABLE ${S} (
    ${s("DocumentType")} text NOT NULL,
    ${s("DocumentId")} uuid NOT NULL,
    ${s("TemplateId")} uuid NOT NULL,
    ${s("Version")} integer NOT NULL,
    ${s("BodySha256")} char(64) NOT NULL,
    ${s("SealedBy")} uuid NOT NULL,
    ${s("SealedAtUtc")} timestamptz NOT NULL,
    CONSTRAINT ${s("Pk")} PRIMARY KEY (${s("DocumentType")}, ${s("DocumentId")}),
    CONSTRAINT ${s("FkVersion")} FOREIGN KEY (${s("TemplateId")}, ${s("Version")}) REFERENCES ${V} (${v("TemplateId")}, ${v("Version")}),
    CONSTRAINT ${s("CkValues")} CHECK (${s("DocumentType")} ~ '^[a-z][a-z0-9_]{0,63}$' AND ${s("BodySha256")} ~ '^[0-9a-f]{64}$')
);
CREATE FUNCTION ${s("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dtype text;
    active boolean;
    sha text;
BEGIN
    SELECT x.${t("DocumentType")}, x.${t("IsActive")} INTO dtype, active FROM ${T} x WHERE x.${t("Id")} = NEW.${s("TemplateId")};
    IF dtype IS DISTINCT FROM NEW.${s("DocumentType")} THEN RAISE EXCEPTION 'the template is not a template of this document type'; END IF;
    IF active IS NOT TRUE THEN RAISE EXCEPTION 'an inactive print template cannot be sealed onto a document'; END IF;
    SELECT y.${v("BodySha256")} INTO sha FROM ${V} y WHERE y.${v("TemplateId")} = NEW.${s("TemplateId")} AND y.${v("Version")} = NEW.${s("Version")};
    IF sha IS DISTINCT FROM NEW.${s("BodySha256")} THEN RAISE EXCEPTION 'the sealed body hash differs from the version'; END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION ${s("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'the print template seal of a document is written once and never changes';
END;
$$;
CREATE TRIGGER ${s("TrRow")} BEFORE INSERT ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnGuard")}();
CREATE TRIGGER ${s("TrUpdate")} BEFORE UPDATE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnRefuse")}();
CREATE TRIGGER ${s("TrDelete")} BEFORE DELETE ON ${S} FOR EACH ROW EXECUTE FUNCTION ${s("FnRefuse")}();
CREATE TRIGGER ${s("TrTruncate")} BEFORE TRUNCATE ON ${S} FOR EACH STATEMENT EXECUTE FUNCTION ${s("FnRefuse")}();
`,
});
