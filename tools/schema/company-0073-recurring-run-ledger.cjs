#!/usr/bin/env node
// Deterministic generator for the company migration of the "recurring run ledger" (Phase 3.21 slice (a); pure cycle arithmetic: Recurring/RecurrenceSchedule.cs; docs/PHASE-3.20-3.22-B6-NOTES.md).
// NOT AUTHORIZED, BRANCH ONLY: the migration exists ONLY on feature/b6-drafts-local (Class B, ODP-01 B; docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md). Number 0073 is PROVISIONAL (the loader refuses gaps,
// so this branch does NOT load as a standalone company migration set; the final number is allocated by merge order in docs/INTEGRATION-STATUS.md). HASM_MIGRATION_NUMBER=00NN overrides the file number for a scratch run.
// Usage:  node tools/schema/company-0073-recurring-run-ledger.cjs --write | --check
const { run } = require("./lib-b6-generator.cjs");
const T = "{{RecurringRun}}";
const c = (n) => `{{RecurringRun.${n}}}`;
// NOTE: like the 0044, 0045, 0049, 0066, 0067 and 0069 functions, the guard function is NOT SECURITY DEFINER and sets no search_path; it names no relation (it reads only OLD and NEW), so no search_path exposure exists.
run({
  referencedBy: [/_company_recurring_template\.sql$|CompanySchema\.RecurringTemplate\.cs$/],   // a later migration (0079, recurring templates): it REFERENCES the names of this one
  defaultNumber: "0073", slug: "recurring_run_ledger", csName: "RecurringRun", mapName: "RecurringRunMap", seed: "hasm.company.recurring-run-ledger.v1:",
  title: "the recurring run ledger (Phase 3.21 slice a)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: recurring run ledger (Phase 3.21 slice a). Forward-only and ADDITIVE: ONE new table, its guard function and triggers; no existing object is replaced or modified; nothing is seeded; runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT, INSERT, UPDATE; never DELETE or TRUNCATE).
-- INERT: nothing registers a recurring template, nothing schedules or claims a cycle in production, and nothing creates a document from a cycle (no posting, no approval, auto approval stays an open owner question, AR-34): the table stays empty.
-- WHAT IT IS: one row per (template, cycle). The unique (template, cycle index) pair IS the idempotency key (Recurring/RecurrenceSchedule.IdempotencyKey): a second claim of the same cycle, from any number of concurrent
-- schedulers, finds the existing row and creates nothing. A run is Claimed (1), then Produced (2: the document it created, FINAL, and one cycle document can belong to one run only) or Failed (3: kept with its reason;
-- a retry moves it back to Claimed and counts the attempt; the history of a cycle is never deleted). template_id is an opaque uuid: the template model itself is a later slice (no FK until it exists).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0073-recurring-run-ledger.cjs (logical dictionary: CompanySchema.RecurringRun.cs). Do not edit by hand: re-run the generator.

CREATE TABLE ${T} (
    ${c("Id")} uuid NOT NULL,
    ${c("TemplateId")} uuid NOT NULL,
    ${c("CycleIndex")} integer NOT NULL,
    ${c("CycleDate")} date NOT NULL,
    ${c("Status")} smallint NOT NULL,
    ${c("DocumentType")} text NULL,
    ${c("DocumentId")} uuid NULL,
    ${c("FailureReason")} text NULL,
    ${c("Attempt")} integer NOT NULL,
    ${c("ClaimedBy")} uuid NOT NULL,
    ${c("ClaimedAtUtc")} timestamptz NOT NULL,
    ${c("CompletedAtUtc")} timestamptz NULL,
    ${c("Revision")} bigint NOT NULL,
    CONSTRAINT ${c("Pk")} PRIMARY KEY (${c("Id")}),
    CONSTRAINT ${c("UqCycle")} UNIQUE (${c("TemplateId")}, ${c("CycleIndex")}),
    CONSTRAINT ${c("CkValues")} CHECK (${c("CycleIndex")} >= 0 AND ${c("Attempt")} >= 1 AND ${c("Revision")} >= 1 AND ${c("Status")} IN (1, 2, 3)
        AND (${c("DocumentType")} IS NULL OR (${c("DocumentType")} = btrim(${c("DocumentType")}) AND char_length(${c("DocumentType")}) BETWEEN 1 AND 64))
        AND (${c("FailureReason")} IS NULL OR (${c("FailureReason")} = btrim(${c("FailureReason")}) AND char_length(${c("FailureReason")}) BETWEEN 1 AND 200))),
    CONSTRAINT ${c("CkState")} CHECK (
        (${c("Status")} = 1 AND ${c("DocumentType")} IS NULL AND ${c("DocumentId")} IS NULL AND ${c("FailureReason")} IS NULL AND ${c("CompletedAtUtc")} IS NULL)
        OR (${c("Status")} = 2 AND ${c("DocumentType")} IS NOT NULL AND ${c("DocumentId")} IS NOT NULL AND ${c("FailureReason")} IS NULL AND ${c("CompletedAtUtc")} IS NOT NULL)
        OR (${c("Status")} = 3 AND ${c("DocumentType")} IS NULL AND ${c("DocumentId")} IS NULL AND ${c("FailureReason")} IS NOT NULL AND ${c("CompletedAtUtc")} IS NOT NULL))
);
-- one cycle document belongs to ONE run: a document id can never be produced twice
CREATE UNIQUE INDEX ${c("UqDocument")} ON ${T} (${c("DocumentType")}, ${c("DocumentId")}) WHERE ${c("DocumentId")} IS NOT NULL;

CREATE FUNCTION ${c("FnGuard")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.${c("Status")} <> 1 OR NEW.${c("Attempt")} <> 1 OR NEW.${c("Revision")} <> 1 THEN
            RAISE EXCEPTION 'a recurring run is claimed first (status 1, attempt 1, revision 1)'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.${c("Id")} IS DISTINCT FROM OLD.${c("Id")} OR NEW.${c("TemplateId")} IS DISTINCT FROM OLD.${c("TemplateId")}
       OR NEW.${c("CycleIndex")} IS DISTINCT FROM OLD.${c("CycleIndex")} OR NEW.${c("CycleDate")} IS DISTINCT FROM OLD.${c("CycleDate")} THEN
        RAISE EXCEPTION 'the identity of a recurring run (template, cycle) never changes'; END IF;
    IF OLD.${c("Status")} = 2 THEN RAISE EXCEPTION 'a produced recurring run is final'; END IF;
    IF NEW.${c("Revision")} <> OLD.${c("Revision")} + 1 THEN RAISE EXCEPTION 'the revision of a recurring run advances by one'; END IF;
    IF OLD.${c("Status")} = 1 AND NEW.${c("Status")} IN (2, 3) THEN
        IF NEW.${c("Attempt")} <> OLD.${c("Attempt")} OR NEW.${c("ClaimedBy")} <> OLD.${c("ClaimedBy")} OR NEW.${c("ClaimedAtUtc")} <> OLD.${c("ClaimedAtUtc")} THEN
            RAISE EXCEPTION 'completing a recurring run does not change its claim'; END IF;
        RETURN NEW;
    END IF;
    IF OLD.${c("Status")} = 3 AND NEW.${c("Status")} = 1 THEN
        IF NEW.${c("Attempt")} <> OLD.${c("Attempt")} + 1 THEN RAISE EXCEPTION 'a retry counts one more attempt'; END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'this recurring run status change is not allowed';
END;
$$;
CREATE FUNCTION ${c("FnRefuse")}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'recurring run rows are never deleted';
END;
$$;
CREATE TRIGGER ${c("TrRow")} BEFORE INSERT OR UPDATE ON ${T} FOR EACH ROW EXECUTE FUNCTION ${c("FnGuard")}();
CREATE TRIGGER ${c("TrDelete")} BEFORE DELETE ON ${T} FOR EACH ROW EXECUTE FUNCTION ${c("FnRefuse")}();
CREATE TRIGGER ${c("TrTruncate")} BEFORE TRUNCATE ON ${T} FOR EACH STATEMENT EXECUTE FUNCTION ${c("FnRefuse")}();
`,
});
