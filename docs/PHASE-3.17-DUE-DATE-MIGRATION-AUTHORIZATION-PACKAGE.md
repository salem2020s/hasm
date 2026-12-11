# Phase 3.17 P-TERMS: Class B migration authorization package (company migration 0069, sealed due date)

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.17-pfx` (`origin/main` merged in). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes this exact diff. No PR is open. Nothing is activated: nothing writes the columns, no invoice type is registered, D-214 stays closed.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0069**, as assigned by the lead for this branch (0067 = receipt valuation on `feature/3.15-s5-local`, 0068 = the sales draft on `feature/3.16-sales-local`). `origin/main` ends at `0066_company_purchase_accounting_mapping.sql`. **The loader refuses gaps (`Migration versions must be unique and contiguous`), so this branch does NOT load a company migration set until 0067 and 0068 exist** (the existing migration-count and provisioning tests are NOT updated here and would fail on this branch alone). The final number follows merge order (`docs/INTEGRATION-STATUS.md`); the generated names contain no number, so a renumber changes only the file name, the generator constant `MIGRATION` and the one header comment line |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0069_company_due_date_seal.sql` (38 lines, 3223 bytes) |
| sha256 of the SQL file | `44105895739f072ad79adf8e4973b76852a6e92a695cabed5a09b50b4ceb0a36` |
| Generator (single source, `--write` / `--check`, `--check` passes) | `tools/schema/company-0069-due-date-seal.cjs`, sha256 `2fb87457bef370132f4cc4c65960e3654aa757d7487ccc7a1845bc0c913fbb15` (env `HASM_MIGRATION_NUMBER` overrides the number for a scratch run only) |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.DueDateSeal.cs`, sha256 `e4c7fad9c98dec8a37052564b18b6d622597187f792eca8684712872ad040242` (registered in `CompanySchema.cs` as `DueDateSealMap`) |
| The diff is | purely ADDITIVE: two new nullable columns, one new CHECK constraint, one new trigger function and one new trigger on the EXISTING commercial document table. No existing function (the document guard `f_bc72c55d` is NOT replaced, so no `ApprovedFunctionReplacements` entry), trigger, constraint, column or row is changed; no `DISABLE TRIGGER` (no `ApprovedTriggerSwitches` entry); no backfill, no default, no seed, no grant |

## 2. What it does (impact)
* `due_date date NULL` and `terms_days_sealed integer NULL` on the commercial document table. CHECK: both NULL or both set; days not negative; due date EQUALS document date plus days (docs/PHASE-3.17.md section 2 item 7: invoice date plus the party term days).
* Trigger (BEFORE INSERT OR UPDATE, per row), seal-once rule: a new document carries no seal; a document that is (or returns to) draft has the seal DROPPED by the trigger (the service `ToDraftAsync` drops approval, seal and snapshots when an approved document is withdrawn, reopened or materially edited, and does not know these columns; the next approval re-derives the seal from the then current date); a seal is accepted ONLY on the transition submitted to approved (2 to 3); once set it is never changed or removed while the document stays approved (or is cancelled).
* **Deviation from the sketch in `docs/PHASE-3.17.md` (reported, not silent):** the sketch said "seal-once, a trigger or the existing immutability guard must refuse a later change". Re-verified against current `main`: the approval-to-draft path (event 8, re-approval after a material edit, D-050) exists, so a strict never-clears rule would break it; hence the drop-on-draft clause. The due date = date + days CHECK is an addition to the sketch (derivation consistency, not a new accounting rule); the open question on which date is "the invoice date" is Q-PT-1 in `docs/PHASE-3.17.md`.
* The migration reads no party role: the days are copied by the approving service (a later slice, NOT built). INERT today: columns stay NULL for every existing and new document.
* Forward-only: the loader refuses DROP, so undoing it on a company database would need a new, separately authorized migration. Before activation nothing depends on it; the only reversal available is not applying it. Company isolation: each company is its own physical database; the objects are created per company database.
* Not claimed: no row-level security, no change to a posted document or journal, no party dimension on journal lines (Q-R1 option 1 is unchanged).

## 3. Evidence (executed vs NOT executed)
All PostgreSQL runs on the isolated 5433 cluster via `scripts/test-pg/run-oneshot.sh --force-shared`. Because of the gap (section 1), the PostgreSQL runs applied a body-identical copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`, only the header number and the file name differ), then the file was regenerated as 0069.
| Check | Result |
|---|---|
| `node tools/schema/company-0069-due-date-seal.cjs --check` and every other `tools/schema/*.cjs --check` (the older `company-0028` needed one skip line for the later file, as for 0066) | PASS (all) |
| PostgreSQL `DueDateSealTests` (new class, 4 tests, run as 0067) | **PASS 4/4**: seal written once through the REAL approval service (by a test-only trigger that simulates the approving step) and refused for a draft-with-effect (dropped), a submitted document, any change or removal while approved; return to draft (material edit through the real service) drops the seal, the number is kept, re-approval re-seals from the new date; the CHECK refuses wrong arithmetic, days without date, date without days, negative days (the whole approval rolls back, document stays submitted), zero days accepted; the open-item reader lists only approved documents of the named types, sealed date first, never writes |
| Unit `OpenItemAgeingTests` (new) with `FxSettlementGateTests` | PASS 28/28 (filtered run) |
| **NOT RUN** | the existing migration-count and provisioning classes (they pin 66 migrations and cannot load with the gap; they need `+1` each, plus 0067 and 0068, at merge time), the full PostgreSQL suite, the full unit project, hosted GitHub CI (no PR), the independent review of this migration, the approval-service wiring (nothing seals a due date), permissions/API for R1/R2 (no frontend, no endpoint) |

## 4. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"DueDateSealTests": 4` (executed: 4 discovered, 4 passed at the 0067 copy). Header total to be recomputed BY SCRIPT at merge time. **Not edited here** (workflow untouched; DP-02 bookkeeping after independent review). Also needed at merge time: a `--check` step for `company-0069` in the generator-verification part of `backend.yml` (workflow edit: owner instruction required) and the pinned migration counts.

## 5. The exact SQL (the whole new file, `0069_company_due_date_seal.sql`)
```sql
-- Migration 0069: sealed due date of a commercial document (Phase 3.17 prerequisite P-TERMS, docs/PHASE-3.17.md, Q-R11). Forward-only and ADDITIVE: TWO new nullable columns and ONE new check constraint on the
-- EXISTING commercial document table, ONE new trigger function and ONE new trigger on it. No existing function, trigger, constraint, column or row is replaced or modified; no row is read, backfilled or seeded; no default is set.
-- INERT: nothing writes the columns (no invoice type is registered, no approval step seals a due date), so they stay NULL for every existing and every new document until a later authorized slice writes them.
-- WHAT IT IS: the contractual due date of a document and the payment terms in days it was derived from, sealed ONCE at the approval (submitted -> approved) and never changed afterwards. The due date must equal the document
-- date plus the sealed days (invoice date plus the party term days, docs/PHASE-3.17.md section 2 item 7); the days are copied from the party role by the approving service (this migration does not read the party role).
-- Both columns are NULL together or set together; a document of a type that has no terms keeps both NULL. Only an approved (or later cancelled) document carries a seal; a document returned to draft has it dropped by the trigger.
-- The seal rule is a SEPARATE trigger (the existing document guard function is NOT replaced, so no function-replacement approval is involved).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0069-due-date-seal.cjs (logical dictionary: CompanySchema.DueDateSeal.cs). Do not edit by hand: re-run the generator.

ALTER TABLE t_04d17dc0 ADD COLUMN c_cf09e9a3 date NULL;
ALTER TABLE t_04d17dc0 ADD COLUMN c_4a9d5d4e integer NULL;
ALTER TABLE t_04d17dc0 ADD CONSTRAINT k_edda0d9c CHECK ((c_cf09e9a3 IS NULL) = (c_4a9d5d4e IS NULL)
    AND (c_4a9d5d4e IS NULL OR (c_4a9d5d4e >= 0 AND c_cf09e9a3 = c_e55881ff + c_4a9d5d4e)));

CREATE FUNCTION f_45c5be80() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_cf09e9a3 IS NOT NULL THEN RAISE EXCEPTION 'a new commercial document carries no sealed due date'; END IF;
        RETURN NEW;
    END IF;
    -- a document returned to draft (withdrawal, reopening, re-approval after a material edit) loses its approval, seal and snapshots (CommercialDocumentService.ToDraftAsync): its due date is dropped with them and re-derived at the next approval
    IF NEW.c_8cb62046 = 1 THEN
        NEW.c_cf09e9a3 := NULL;
        NEW.c_4a9d5d4e := NULL;
        RETURN NEW;
    END IF;
    IF OLD.c_cf09e9a3 IS NOT NULL THEN
        IF NEW.c_cf09e9a3 IS DISTINCT FROM OLD.c_cf09e9a3 OR NEW.c_4a9d5d4e IS DISTINCT FROM OLD.c_4a9d5d4e THEN
            RAISE EXCEPTION 'the sealed due date of a commercial document never changes'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_cf09e9a3 IS NOT NULL AND NOT (OLD.c_8cb62046 = 2 AND NEW.c_8cb62046 = 3) THEN
        RAISE EXCEPTION 'the due date is sealed only by the approval of a submitted document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_be31f3f8 BEFORE INSERT OR UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_45c5be80();
```
