# Phase 3.12 remainder: Class B migration authorization package (company migration 0072 PROVISIONAL, attachment scan state, quarantine release, stored quota limits)

Revision 1. Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.12-remainder-local` (based on `origin/main` `fc8d3c85`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database other than the disposable 5433 cluster until the owner authorizes this exact diff. Independent (Opus) review: NOT YET OBTAINED.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0072, PROVISIONAL** (lead's assignment). `origin/main` ends at `0066`; 0067 (receipt valuation), 0068, 0069 (due date seal) to 0071 are other branches, so the loader (which refuses gaps) cannot load this branch standalone. The final number follows merge order (`docs/INTEGRATION-STATUS.md`). The generator accepts `HASM_MIGRATION_NUMBER` for a scratch run; the name seed does not contain the number, so renumbering changes only the file name and the header line |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql` (126 lines, 9363 bytes) |
| sha256 of the SQL file | `583eb230ee882bab6de7fcb6d35ec63c06ccc160d4228e18d0331f5708004119` |
| Generator (`--write` / `--check`, `--check` passes) | `tools/schema/company-0072-attachment-scan-quota.cjs`, sha256 `d83ff78a017fe75dd1b49d3b3ff0e7ff787df4f052c2fc02fa63f3c0e7ef5558` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AttachmentScanQuota.cs`, sha256 `3047216d1dbbd82df433edb5d30bdaf53d0ae7c65326b69f44cd6b6dd4e232be` |
| The diff is | purely ADDITIVE: the whole SQL file is new (reproduced in section 6); no existing table, column, trigger, function, constraint or row is created, altered or read except a FOREIGN KEY from the new scan table to the existing attachment table (no change to it) |

Other changes on the branch (not migration): `CompanyRuntimePrivileges.cs` (two grant rows), `CompanySchema.cs` (dictionary concat), the older generator `company-0024-attachments.cjs` (one skip line so it ignores this later file that references its names, same as 0031), `AttachmentService.OpenAsync` (download gate), the unit-test table list, the new PostgreSQL class `AttachmentScanQuotaSchemaTests`, and the questions in `docs/PHASE-3.12-QUOTA-SCAN.md`.

## 2. What it does (impact)
* `AttachmentQuotaLimit`: append-only version history of the per-company attachment quota (bytes > 0, warn 1..99, critical 2..100 and above warn, a non-empty reason, who, when). Versions must be contiguous (a trigger plus a unique index); UPDATE, DELETE and TRUNCATE are refused.
* `AttachmentScan`: one row per enrolled attachment (primary key and foreign key to the attachment). States 1 pending, 2 clean, 3 infected, 4 scan unavailable, 5 release requested, 6 released. Per-state CHECKs fix which result and release columns must be set or null. The guard trigger allows only: 1 to 2, 3, 4; 4 to 1, 2, 3, 5; 3 to 5; 5 to 6 or back to its recorded quarantine state; clean (2) and released (6) never change again; identity and creation data are immutable; revision advances by one; the scan result is kept through a release request, rejection and release; a release approves exactly the recorded request. A release needs a written reason and a releaser DIFFERENT from the requester (CHECK). Insert is allowed only as pending, clean (with scanner and time), infected (with signature) or unavailable; never as released. DELETE and TRUNCATE refused.
* `FnIsBlocked(attachment)`: true when a scan row exists in state 1, 3, 4 or 5 (fail closed); false when none (not enrolled: served as before, never claimed scanned).
* Behaviour change in code (inert until a row exists): `AttachmentService.OpenAsync` refuses a blocked attachment with `attachment_quarantined`. Existing attachments have no row and are unaffected. An attachment is bound to its record at creation and the binding is immutable (migration 0024), so a quarantined file cannot be attached elsewhere.
* INERT: nothing writes either table (no service, endpoint or permission code), so both stay empty. Limits and release are not yet reachable by any user; the "only an administrator may raise a limit" rule is a service and permission-layer rule that is NOT built here (a permission code is a system-database change, owner-only) and is listed as a question.
* Runtime privileges (least privilege, `CompanyRuntimePrivileges`): quota limit SELECT, INSERT; scan SELECT, INSERT, UPDATE; no DELETE or TRUNCATE; `REVOKE ALL FROM PUBLIC` in the migration. No role, CREATE or TEMP privilege is added.
* Rollback / forward-only: the loader refuses DROP; undoing it would need a new authorized migration. Before activation nothing depends on it.
* Company isolation: per-company physical database; no row-level security claimed. PURGE of removed attachments: not built, stays disabled (owner retention decision D-109 pending); no purge table or grant exists.
* Like 0044, 0045, 0049, 0066: trigger functions are not SECURITY DEFINER and set no search_path; safe only because the runtime role holds no CREATE or TEMP privilege.

## 3. Open owner questions (recorded in `docs/PHASE-3.12-QUOTA-SCAN.md`, nothing invented)
Who may raise a limit and whether a raise needs a second approver; whether an INFECTED file may be released at all (schema permits a two-person release; narrowing to unavailable-only is a one-line guard change before authorization); pending-blocks policy and re-scan of legacy attachments; purge/retention basis (D-109); retention of scan rows.

## 4. Evidence (executed vs NOT executed), isolated PostgreSQL 5433 via `scripts/test-pg/run-oneshot.sh --force-shared`
| Check | Result |
|---|---|
| every `tools/schema/*.cjs --check` (company and system) | PASS (all) |
| PostgreSQL `AttachmentScanQuotaSchemaTests` (new class, 5 tests), run on a body-identical scratch copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`, only the number and file name differ) because of the gap | **PASS 5/5**: limits append-only, contiguous and validated; scan insert states; transitions fail closed (clean and released final, infected never clean, pending not releasable); two-person release (requester cannot release, release bound to the recorded request, rejection returns to quarantine); the service refuses pending, infected, unavailable and release-requested attachments and serves unenrolled, clean and released ones |
| Mutation check | allowing infected to clean and dropping the two-person CHECK and the service gate: 3 of 5 tests FAILED (killed); restored, 5/5 pass |
| Affected existing classes (CompanyRuntime*, AttachmentTests, AttachmentQuotaScan*, AttachmentApi*, AttachmentRetention*), 85 tests, same scratch copy | 83 pass; 2 fail ONLY on migration-count pins (`CompanyRuntimeIsolationTests` expects 66 journal rows, `CompanyRuntimeResolutionTests` expects a contiguous set): expected, reconciled when the final number exists (same as the other branch-only migrations) |
| Unit tests (CompanyConfiguration, schema contract, retention schema derivation) | PASS 24/24 |
| **NOT RUN**: full PostgreSQL suite; the count-pinned tests with the final number; backend/frontend full suites; Tauri build (no frontend change); hosted GitHub CI (no PR, nothing pushed to a PR); the independent Opus review; the runtime-role privilege test against 0072 as a gap-free set (only the dictionary and the grant rows exist); service/endpoint/permission tests (not built) |
| Accounting invariants | none touched: no amount, balance, journal or stock effect |

## 5. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"AttachmentScanQuotaSchemaTests": 5` (executed: 5 discovered, 5 passed). The header total is to be recomputed BY SCRIPT at merge time. **Not edited here** (standing DP-02 bookkeeping, done at merge). Count-pinned tests to renumber at merge: `CompanyRuntimeTests` (applied list, journal rows), `CompanyRuntimeIsolationTests`, `CompanyProvisioning`, `CompanySchemaTests` and the other pins that S5 touched.

## 6. The exact SQL (the whole new file, `0072_company_attachment_scan_quota.sql`)
```sql
-- Migration 0072: attachment scan state, quarantine release workflow and stored quota limits (Phase 3.12 remainder, D-223, D-412, docs/PHASE-3.12-QUOTA-SCAN.md). Forward-only and ADDITIVE: TWO new tables, their guard
-- functions and triggers, and ONE new read function. The existing attachment table and every other existing object are NOT touched; no row is read, backfilled or seeded. Opaque physical names (D-029) generated by
-- tools/schema/company-0072-attachment-scan-quota.cjs (logical dictionary: CompanySchema.AttachmentScanQuota.cs). Do not edit by hand: re-run the generator.
-- INERT: nothing writes either table yet (no service, endpoint or permission is wired; the permission codes would need a system-database change, which is owner-only), so both stay empty and every attachment keeps today's behaviour
-- (an attachment without a scan row is NOT claimed to be scanned; it is served exactly as before). Runtime privileges are NOT granted here (CompanyRuntimePrivileges: limits SELECT, INSERT; scan SELECT, INSERT, UPDATE).
-- WHAT THEY ARE:
--   * quota limit versions: an APPEND-ONLY history of the company attachment quota (bytes, warn and critical percent, a reason, who, when); the latest version is the stored limit that, once a later slice wires it, overrides the
--     configuration default. A version is never changed or deleted, so every raise or cut stays visible. Who may write a version (an administrator) is decided by the permission layer of the service, not by this table.
--   * attachment scan state: ONE row per attachment that has been enrolled for scanning. States: 1 pending, 2 clean, 3 infected, 4 scan unavailable (both quarantined), 5 release requested, 6 released.
--     FAIL CLOSED: an attachment that has a scan row is blocked (never served, FnIsBlocked = true) in states 1, 3, 4 and 5; only clean (2) or released (6) is not blocked. Clean and released are final. An infected file is never
--     made clean by a later result: it can only leave quarantine through the two-person release (3 or 4 -> 5 requested by one user -> 6 released by a DIFFERENT user, with a written reason), and a request can be rejected back to
--     the quarantine state it came from. An unavailable scan (4) may be re-scanned (to 1, 2 or 3). The row is never deleted; every change advances the revision by one; identity and creation data are immutable.
-- state: 1 pending, 2 clean, 3 infected, 4 scan unavailable, 5 release requested, 6 released.

CREATE TABLE t_0b02f485 (
    c_0b0cfd7d uuid NOT NULL,
    c_3a4959aa integer NOT NULL,
    c_5319001d bigint NOT NULL,
    c_d8cd55c3 smallint NOT NULL,
    c_d874ea9b smallint NOT NULL,
    c_b7a05969 varchar(500) NOT NULL,
    c_0558d300 uuid NOT NULL,
    c_fd7283a3 timestamptz NOT NULL,
    CONSTRAINT k_8bd9b1f1 PRIMARY KEY (c_0b0cfd7d),
    CONSTRAINT k_b10f0080 CHECK (c_3a4959aa > 0 AND c_5319001d > 0 AND c_d8cd55c3 BETWEEN 1 AND 99
        AND c_d874ea9b BETWEEN 2 AND 100 AND c_d874ea9b > c_d8cd55c3 AND char_length(btrim(c_b7a05969)) >= 1)
);
CREATE UNIQUE INDEX k_fd1ad30f ON t_0b02f485 (c_3a4959aa);

CREATE FUNCTION f_94195057() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_3a4959aa <> (SELECT coalesce(max(v.c_3a4959aa), 0) + 1 FROM t_0b02f485 v) THEN RAISE EXCEPTION 'a quota limit version must be the next version'; END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'quota limit versions are append-only: never changed, deleted or truncated';
END;
$$;
CREATE TRIGGER r_de3abf3e BEFORE INSERT OR UPDATE OR DELETE ON t_0b02f485 FOR EACH ROW EXECUTE FUNCTION f_94195057();
CREATE TRIGGER r_33f9b0d8 BEFORE TRUNCATE ON t_0b02f485 FOR EACH STATEMENT EXECUTE FUNCTION f_94195057();
REVOKE ALL ON TABLE t_0b02f485 FROM PUBLIC;

CREATE TABLE t_30d48178 (
    c_b181c788 uuid NOT NULL,
    c_9e3980d7 smallint NOT NULL,
    c_0882dddd smallint NULL,
    c_4da4d1a6 varchar(40) NULL,
    c_f3f8616d timestamptz NULL,
    c_97a5924c varchar(200) NULL,
    c_e618ba58 uuid NULL,
    c_798301db timestamptz NULL,
    c_792e8300 varchar(500) NULL,
    c_99058b8b uuid NULL,
    c_3749c2b6 timestamptz NULL,
    c_06d88c1c bigint NOT NULL DEFAULT 1,
    c_e0a5dbd8 uuid NOT NULL,
    c_60af2619 timestamptz NOT NULL,
    c_242ce136 timestamptz NOT NULL,
    CONSTRAINT k_a0470927 PRIMARY KEY (c_b181c788),
    CONSTRAINT k_ce05e727 FOREIGN KEY (c_b181c788) REFERENCES t_f3dfaa38 (c_65bde0b1),
    CONSTRAINT k_d59bb24d CHECK (c_06d88c1c > 0 AND c_9e3980d7 BETWEEN 1 AND 6
        AND (c_97a5924c IS NULL OR char_length(btrim(c_97a5924c)) >= 1)
        AND (c_4da4d1a6 IS NULL OR char_length(btrim(c_4da4d1a6)) >= 1)),
    -- the scan result columns per state
    CONSTRAINT k_2501ed25 CHECK (
        (c_9e3980d7 = 1 AND c_f3f8616d IS NULL AND c_4da4d1a6 IS NULL AND c_97a5924c IS NULL AND c_0882dddd IS NULL)
        OR (c_9e3980d7 = 2 AND c_f3f8616d IS NOT NULL AND c_4da4d1a6 IS NOT NULL AND c_97a5924c IS NULL AND c_0882dddd IS NULL)
        OR (c_9e3980d7 = 3 AND c_f3f8616d IS NOT NULL AND c_4da4d1a6 IS NOT NULL AND c_97a5924c IS NOT NULL AND c_0882dddd = 3)
        OR (c_9e3980d7 = 4 AND c_f3f8616d IS NOT NULL AND c_97a5924c IS NULL AND c_0882dddd = 4)
        OR (c_9e3980d7 IN (5, 6) AND c_0882dddd IN (3, 4) AND c_f3f8616d IS NOT NULL
            AND ((c_0882dddd = 3) = (c_97a5924c IS NOT NULL)))),
    -- the release workflow columns per state: request set from 5 on, release set only in 6, by a user OTHER than the requester
    CONSTRAINT k_e181ab84 CHECK (
        (c_9e3980d7 < 5 AND c_e618ba58 IS NULL AND c_798301db IS NULL AND c_792e8300 IS NULL
            AND c_99058b8b IS NULL AND c_3749c2b6 IS NULL)
        OR (c_9e3980d7 = 5 AND c_e618ba58 IS NOT NULL AND c_798301db IS NOT NULL AND char_length(btrim(coalesce(c_792e8300, ''))) >= 1
            AND c_99058b8b IS NULL AND c_3749c2b6 IS NULL)
        OR (c_9e3980d7 = 6 AND c_e618ba58 IS NOT NULL AND c_798301db IS NOT NULL AND char_length(btrim(coalesce(c_792e8300, ''))) >= 1
            AND c_99058b8b IS NOT NULL AND c_3749c2b6 IS NOT NULL AND c_99058b8b <> c_e618ba58))
);

CREATE FUNCTION f_e4eb513b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_06d88c1c <> 1 OR NEW.c_9e3980d7 NOT IN (1, 2, 3, 4) THEN RAISE EXCEPTION 'an attachment scan row is created at revision 1 as pending, clean, infected or scan unavailable'; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'attachment scan rows are never removed from the database'; END IF;
    IF NEW.c_b181c788 IS DISTINCT FROM OLD.c_b181c788 OR NEW.c_e0a5dbd8 IS DISTINCT FROM OLD.c_e0a5dbd8
       OR NEW.c_60af2619 IS DISTINCT FROM OLD.c_60af2619 THEN
        RAISE EXCEPTION 'the attachment and creation data of a scan row are immutable';
    END IF;
    IF NEW.c_06d88c1c <> OLD.c_06d88c1c + 1 THEN RAISE EXCEPTION 'revision must advance by one'; END IF;
    IF OLD.c_9e3980d7 IN (2, 6) THEN RAISE EXCEPTION 'a clean or released attachment scan row never changes again'; END IF;
    -- allowed transitions (anything else fails closed): 1 -> 2, 3, 4; 4 -> 1, 2, 3, 5; 3 -> 5; 5 -> 6 or back to its quarantine state
    IF NOT ((OLD.c_9e3980d7 = 1 AND NEW.c_9e3980d7 IN (2, 3, 4))
         OR (OLD.c_9e3980d7 = 4 AND NEW.c_9e3980d7 IN (1, 2, 3, 5))
         OR (OLD.c_9e3980d7 = 3 AND NEW.c_9e3980d7 = 5)
         OR (OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 IN (6, OLD.c_0882dddd))) THEN
        RAISE EXCEPTION 'this attachment scan state transition is not allowed';
    END IF;
    IF NEW.c_9e3980d7 IN (5, 6) AND NEW.c_0882dddd IS DISTINCT FROM COALESCE(OLD.c_0882dddd, NEW.c_0882dddd) THEN
        RAISE EXCEPTION 'the quarantine state recorded for a release cannot change';
    END IF;
    IF OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 = 6 AND (NEW.c_e618ba58 IS DISTINCT FROM OLD.c_e618ba58
       OR NEW.c_798301db IS DISTINCT FROM OLD.c_798301db OR NEW.c_792e8300 IS DISTINCT FROM OLD.c_792e8300
       OR NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d OR NEW.c_97a5924c IS DISTINCT FROM OLD.c_97a5924c) THEN
        RAISE EXCEPTION 'a release approves exactly the recorded request and scan result';
    END IF;
    IF OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 <> 6 AND (NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d OR NEW.c_97a5924c IS DISTINCT FROM OLD.c_97a5924c) THEN
        RAISE EXCEPTION 'rejecting a release request keeps the recorded scan result';
    END IF;
    IF OLD.c_9e3980d7 IN (3, 4) AND NEW.c_9e3980d7 = 5 AND (NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d OR NEW.c_97a5924c IS DISTINCT FROM OLD.c_97a5924c) THEN
        RAISE EXCEPTION 'requesting a release keeps the recorded scan result';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_0cabca2f BEFORE INSERT OR UPDATE OR DELETE ON t_30d48178 FOR EACH ROW EXECUTE FUNCTION f_e4eb513b();
CREATE TRIGGER r_7b962762 BEFORE TRUNCATE ON t_30d48178 FOR EACH STATEMENT EXECUTE FUNCTION f_e4eb513b();
REVOKE ALL ON TABLE t_30d48178 FROM PUBLIC;

-- true when the attachment has a scan row that is not clean and not released (fail closed); false when it has no scan row (it was never enrolled: not claimed scanned, served as before)
CREATE FUNCTION f_4486fa9d(p_attachment uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (SELECT 1 FROM t_30d48178 s WHERE s.c_b181c788 = p_attachment AND s.c_9e3980d7 IN (1, 3, 4, 5));
$$;
```
