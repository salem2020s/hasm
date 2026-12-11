# Phase 3.16 S1: Class B migration authorization package (company migration 0068 DRAFT, sales document header)

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.16-sales-local` (based on `origin/main`; the CURRENT `feature/3.15-s5-local` head `f310483e` (0067 revision 2) and `origin/main` `5cb22548` are merged in, each as its own merge commit, because company migrations are contiguous and 0067 is held by that branch). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database other than the disposable 5433 cluster until the owner authorizes this exact diff. No PR is open. Nothing is activated: no sales type is registered in production, nobody holds `company.sales.*`, no endpoint or composition mentions the service.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0068 (DRAFT)**. The next free company number on `origin/main` is 0067, but 0067 is taken by the 3.15 S5 branch (`feature/3.15-s5-local`, receipt valuation, also NOT AUTHORIZED); the loader refuses gaps, so this draft is numbered 0068 and its tests assume 0067 exists. Whichever exact diff the owner authorizes first takes 0067 and the other is renumbered: the generated names contain no number, so a renumber changes only the generator constant `MIGRATION`, the file name and the pinned test counts, and needs a number re-check, not a new logic review. The lead allocates the final number in `docs/INTEGRATION-STATUS.md` (not edited here). |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0068_company_sales_foundation.sql` (63 lines, 5521 bytes) |
| sha256 of the SQL file | `a45738af9b4c624a1b759b637790021b26fee3bc2021a93244e61b01ba6610bb` |
| Generator (single source, `--write` / `--check`; `--check` passes) | `tools/schema/company-0068-sales-foundation.cjs`, sha256 `77066a1b497cc2aeaca7487816d4fe4e15729ea79b9f02ede68996aba302bab1` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.SalesFoundation.cs`, sha256 `880cb860fc4fb273366a0403ce49a56f8a3815d7f264561be5938cf46308b93a` |
| The diff is | purely ADDITIVE: the whole file is new; no existing object is replaced, altered or dropped. (The generators of 0023 and 0028 gained one skip line each so that they do not scan the later file that references their names; the same pattern as 0067.) |

## 2. What it does (impact)
* ONE new table `SalesDocumentHeader` (1:1 side table of a sales commercial document: reference text, the customer's own document reference, an optional sales representative id, revision, creator/updater and times). It holds NO amount, price, discount, tax, total, cost or commission column (a unit test pins "no numeric/money type in the SQL"), and no journal, stock, receivable or cash effect exists.
* ONE guard function with a row trigger (INSERT, UPDATE, DELETE) and a TRUNCATE trigger; ONE index; `REVOKE ALL ... FROM PUBLIC`. No trigger on any existing table. Nothing is seeded. No grant in the migration (the runtime grant `SELECT, INSERT, UPDATE` is in `CompanyRuntimePrivileges`, applied by `grant-company-runtime`).
* Guard behaviour (PostgreSQL repeats every service rule): the commercial document row is share-locked first (the order of a link, short close and document edit); the header is written only while the document is a DRAFT of a sales type (`quotation`, `sales_order`, `delivery_note`, `sales_invoice`, `sales_return`, a list equal to the code list, unit-tested); the identity never changes; revision starts at 1 and rises by exactly one; DELETE and TRUNCATE are refused; the document's party must be an ACTIVE party holding an ACTIVE Customer role (read under FOR SHARE); a representative must be an ACTIVE sales representative (FOR SHARE) and has a foreign key; texts are trimmed with fixed lengths (CHECK).
* Rollback / forward-only: the loader refuses DROP, so the migration is **forward-only** (as 0044 to 0067). Before activation nothing depends on it and the table stays empty; the only reversal available is not applying it (the file is branch-only until authorized). Undoing it later would need a new, separately authorized migration.
* Company isolation: every company is its own PostgreSQL database; the table is created per company database and reads only that database. There is no row-level security in company databases (not part of this repository's model), so none is claimed. The runtime role gets SELECT, INSERT and UPDATE only (never DELETE or TRUNCATE; refused again by the trigger).
* Existing data: none is read, rewritten or locked at migration time (CREATE TABLE only). Locks at run time (after activation): share locks on the document, customer party/role and the representative row.

## 3. Evidence (executed vs NOT executed) on the final head, on the isolated PostgreSQL 5433 cluster (`scripts/test-pg/run-isolated.sh --build --filter ...`)
| Check | Result |
|---|---|
| `node tools/schema/company-0068-sales-foundation.cjs --check` and every other `tools/schema/*.cjs --check` (with 0067 revision 2 merged) | PASS (all) |
| Unit tests, `Hasm.Infrastructure.Tests` (whole project) | **PASS 3574/3574** |
| `Hasm.Api.Tests` `SalesProductionGateTests` (2), `PurchaseOrderProductionGateTests`, `ShortCloseProductionGateTests` | PASS 6/6 |
| PostgreSQL, ONE run on the final head of the Sales, Purchase, Commercial, DocumentLink, ShortClose, ReceiptValuation, CompanyRuntime, CompanyProvisioning, PlanExecutionCatalog, PhysicalNaming, CompanyConfiguration, Branch, Chart, Fiscal, Warehouse and ExecutionIntegrity filters (0067 revision 2 and `main` merged; pinned migration counts renumbered +1; the restore re-print list gained the new CHECK) | **PASS 473/473** (0 skipped; includes the real runtime-role probe) |
| Sales classes executed in that run | SalesFoundationLifecycleTests 3, SalesFoundationGuardTests 2, SalesFoundationAccessTests 1, SalesFoundationRuntimeRoleTests 1, SalesSkeletonLifecycleTests 7, SalesCreditLimitSeamTests 4, SalesGateTests 5 (= 23) |
| Mutation check of the three S2b gate clauses (review M-4): create-replay redaction, the sales clause of `MaySeeSourcesAsync`, the sales SOURCE gate of a link | each removal fails its own behavioural test (M4a, M4b, M4c): 3 failed / 2 passed when all three were removed, on the isolated cluster; clauses restored |
| Real runtime-role probe of the new table (review L-2): service insert and update under the role, no DELETE, TRUNCATE, DISABLE TRIGGER, DROP or guard replacement, a revision-less update refused by PostgreSQL | PASS (in the 473 run) |
| **NOT RUN** | the full PostgreSQL suite and the registry verification (`pg-trx-check`); the e2e-fullstack (Playwright) suite, whose spec `e2e-006-fail-closed.spec.ts` line 69 was edited by one expectation (400 to 403) and is NOT executed here; hosted GitHub CI (no PR); the Tauri/frontend builds; behaviour of the customer/representative locks beyond the 4-way first-save test |

## 4. Registry delta (not applied)
New PostgreSQL classes for the `EXPECTED` registry of `.github/workflows/backend.yml` (executed counts): `"SalesFoundationLifecycleTests": 3`, `"SalesFoundationGuardTests": 2`, `"SalesFoundationAccessTests": 1`, `"SalesFoundationRuntimeRoleTests": 1`, `"SalesSkeletonLifecycleTests": 7`, `"SalesCreditLimitSeamTests": 4`, `"SalesGateTests": 5` (**+23** in total; the earlier +18 counted SalesGateTests as 2 and had no runtime-role class, one seam test and three gate tests were added after the independent review). The registry header total must be recomputed BY SCRIPT at merge time against the then-current `main`. **Not edited here** (DP-02 bookkeeping after review); the workflow file is untouched. Also needed at merge time: a `--check` step for `company-0068` in `backend.yml` (a workflow edit under the CI-change rule: owner instruction required), and renumbering of the pinned counts if another migration lands first.

## 5. Questions (not decided here; see `docs/PHASE-3.16.md` section 5a)
Q-S11 (the sales gate IS built in the generic commercial services, S2b; what remains is the production registration of `quotation`/`sales_order` and their listing in `DocumentTypes.All`, the owner-gated activation step), Q-S12 (audit code block 2500-2599 needs its register entry), Q-S13 (built: customer check at submit and approval), Q-S14 (live versus sealed customer terms for the seam; P-TERMS). The credit-limit seam is now called once per document, at the decision that completes the approval plan (review L-1), and a two-stage policy test pins it.

## 6. The exact SQL (the whole new file, `0068_company_sales_foundation.sql`)
```sql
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
```
