# Phase 3.12 remainder: Class B migration authorization package (company migration 0072 PROVISIONAL, attachment scan state, quarantine release, stored quota limits)

Revision 3 (delta review of `4da6e418`: M4, L7 to L9 addressed; ALL hashes below were recomputed with `sha256sum` from the files of this revision and replace every earlier hash, including any hash quoted in a status message). Revision 2 (after the independent Opus review of `5f490206`, record `BRANCH-3.12-remainder-0072-review.md` on `origin/docs/review-312`: M1 to M3 and L1 to L6 addressed; the SQL and its hashes CHANGED, so the owner presentation uses ONLY the hashes of this revision). Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.12-remainder-local` (based on `origin/main` `fc8d3c85`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database other than the disposable 5433 cluster until the owner authorizes this exact diff. Independent (Opus) review: NOT YET OBTAINED.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0072, PROVISIONAL** (lead's assignment). `origin/main` ends at `0066`; 0067 (receipt valuation), 0068, 0069 (due date seal) to 0071 are other branches, so the loader (which refuses gaps) cannot load this branch standalone. The final number follows merge order (`docs/INTEGRATION-STATUS.md`). The generator accepts `HASM_MIGRATION_NUMBER` for a scratch run; the name seed does not contain the number, so renumbering changes only the file name and the header line |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql` (181 lines, 12982 bytes) |
| sha256 of the SQL file | `a4049dd0d1eeb4749fa000975c6f12d4c8cb143b3ffc53fc2e8bd30633f0058d` |
| sha256 of the BODY (from line 2 on; independent of the number in the header line, so it survives renumbering) | `f9aa6d1b1cc796b259ef7f34df76fe65b91003d6f1d9575184f6cb56443c9c6d` |
| Generator (`--write` / `--check`, `--check` passes) | `tools/schema/company-0072-attachment-scan-quota.cjs`, sha256 `71ec3c38116b20d5b829c6ec11c798514aa453c0760245167bbab59753510842` |
| Name dictionary (generated) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AttachmentScanQuota.cs`, sha256 `2d0d35990414464f15ec914ce7d8097e29cf124e7b43c855db8c3fe7c73457d5` |
| The diff is | purely ADDITIVE: the whole SQL file is new (reproduced in section 6); no existing table, column, trigger, function, constraint or row is created, altered or read except a FOREIGN KEY from the new scan table to the existing attachment table (no change to it) |

Other changes on the branch (not migration): `CompanyRuntimePrivileges.cs` (three grant rows), `CompanySchema.cs` (dictionary concat), the older generator `company-0024-attachments.cjs` (one skip line so it ignores this later file that references its names, same as 0031), `AttachmentService.OpenAsync` (download gate), the unit-test table list, the new PostgreSQL class `AttachmentScanQuotaSchemaTests`, and the questions in `docs/PHASE-3.12-QUOTA-SCAN.md`.

## 2. What it does (impact)
* `AttachmentQuotaLimit`: append-only version history of the per-company attachment quota (bytes > 0, warn 1..99, critical 2..100 and above warn, a non-empty reason, who, when). Versions must be contiguous (a trigger plus a unique index); UPDATE, DELETE and TRUNCATE are refused.
* `AttachmentScan`: one row per enrolled attachment (primary key and foreign key to the attachment). States 1 pending, 2 clean, 3 infected, 4 scan unavailable, 5 release requested, 6 released. Per-state CHECKs fix which result and release columns must be set or null. The guard trigger allows only: 1 to 2, 3, 4; 4 to 1, 2, 3, 5; 3 to 5; 5 to 6 or back to its recorded quarantine state; clean (2) and released (6) never change again; identity and creation data are immutable; revision advances by one; the scan result is kept through a release request, rejection and release; a release approves exactly the recorded request. A release needs a written reason and a releaser DIFFERENT from the requester (CHECK). Insert is allowed only as pending or clean (with scanner and time); infected and unavailable are reached only by a transition (revision 2, M1). DELETE and TRUNCATE refused.
* `AttachmentScanEvent`: append-only history written by a trigger of the scan row in the same transaction (section 2a, M2).
* `FnIsBlocked(attachment)`: true when a scan row exists in state 1, 3, 4 or 5 (fail closed); false when none (not enrolled: served as before, never claimed scanned).
* Behaviour change in code (inert until a row exists): `AttachmentService.OpenAsync` refuses a blocked attachment with `attachment_quarantined`. Existing attachments have no row and are unaffected. An attachment is bound to its record at creation and the binding is immutable (migration 0024), so a quarantined file cannot be attached elsewhere.
* INERT: nothing writes any of the three tables (no service, endpoint or permission code), so all stay empty. Limits and release are not yet reachable by any user; the "only an administrator may raise a limit" rule is a service and permission-layer rule that is NOT built here (a permission code is a system-database change, owner-only) and is listed as a question.
* Runtime privileges (least privilege, `CompanyRuntimePrivileges`): quota limit SELECT, INSERT; scan SELECT, INSERT, UPDATE; scan event SELECT, INSERT; no DELETE or TRUNCATE; `REVOKE ALL FROM PUBLIC` in the migration. No role, CREATE or TEMP privilege is added.
* Rollback / forward-only: the loader refuses DROP; undoing it would need a new authorized migration. Before activation nothing depends on it.
* Company isolation: per-company physical database; no row-level security claimed. PURGE of removed attachments: not built, stays disabled (owner retention decision D-109 pending); no purge table or grant exists.
* Like 0044, 0045, 0049, 0066: trigger functions are not SECURITY DEFINER and set no search_path; safe only because the runtime role holds no CREATE or TEMP privilege.

## 2a. Review fixes of revision 2
* **M1 (D-412 reconciliation, stated model):** an attachment ROW exists only for a file that passed the upload scan or was stored while scanning was off. A file quarantined at upload (infected, unavailable) stays "never attached", in the file-system `_quarantine/` directory, OUTSIDE this workflow (it is not an attachment row, so it is not in quota usage, `ListAsync`, `VerifyAsync`, re-wrap or backup, exactly as merged in D-412). The scan table therefore covers the RE-SCAN of existing attachment rows only: a scan row can be INSERTED only as pending or clean (infected, unavailable and released inserts are refused by the guard, test) and reaches infected or unavailable only by a transition. CONSEQUENCES once a later slice writes it: an attachment row whose re-scan is infected or unavailable stays a normal row, so it still counts in quota usage, is listed by `ListAsync` (metadata only; the bytes are refused by the gate), and is still decrypted by `VerifyAsync`, re-wrapped and backed up (the stored bytes are unchanged and must stay recoverable; the gate blocks serving only). Whether a re-scan-quarantined row should instead stop counting in quota or be hidden from lists is OWNER QUESTION Q-6 (below); today it does neither. Existing files in `_quarantine/` have no release workflow here (still an administrator file-system action, D-412).
* **M2 (history, atomic):** new append-only table `AttachmentScanEvent` (primary key attachment and revision). A trigger on the scan row writes one event for every insert and every transition IN THE SAME TRANSACTION (the service cannot skip it); a rejected release keeps the rejected requester, time and reason in the event (the current row clears them). Actor and time per step are recorded (`UpdatedBy`, `UpdatedAtUtc` on the scan row). Tests: six events for a release with a rejection; rejected request preserved; the event table is UPDATE, DELETE and TRUNCATE-proof. Binding SERVICE RULE for the writer slice: the scan transition and the business audit event (1608-series) are written in the same `CompanyAuditedTransaction`; the PostgreSQL history above is the database-level guarantee.
* **M3, L1 (tests, mutations kill them):** immutability of attachment id and creation data, the revision fence (skip and no-advance) and the quota version unique index (with the guard trigger disabled) now have negative tests. Mutation run: removing the revision check, the immutability check and the unique index together makes 2 of 7 tests fail (killed); restored 7/7.
* **L2:** the body hash (line 2 on) is recorded above; a renumbering changes only the header line and the file hash, so the owner may rely on the body hash plus the header number.
* **L3:** see section 4: unit tests ran on the 0067 scratch copy; at the real number 0072 five unit tests fail until the merge-time pin updates (the gap).
* **L4 (strength of the two-person rule):** requester, releaser, `SetBy`, `CreatedBy` and `UpdatedBy` are caller-supplied uuids and timestamps are caller-supplied and not monotonic. The two-person control is only as strong as the future service, which MUST take the actor from the authenticated session, require a distinct privileged identity for the releaser, and take times from the server clock. PostgreSQL enforces only "different value, written reason, exact recorded request".
* **L5 (enrolment rule):** a NEW upload must be enrolled (pending) in the SAME transaction as the attachment insert (or the service must treat "no row" as pending for files created after activation); otherwise "no row = served" is fail-open for new uploads. The `FnIsBlocked` check in `OpenAsync` runs on a second connection; harmless today (clean and released are final; the only race is no row to enrolled).
* **L6:** merge-time items for the owner or merge step, not done on this branch: the registry line (`"AttachmentScanQuotaSchemaTests": 8`, section 5) and the registry edit in `.github/workflows/backend.yml` is routine DP-02 bookkeeping (that file is NOT on the protected list); wiring the `company-0072-attachment-scan-quota.cjs --check` step into a workflow IS a workflow edit and needs the owner's CI-change instruction.

* **M4 (event forgery, delta review):** the event guard no longer accepts any INSERT: an event is accepted only when it equals the CURRENT scan row (same attachment, revision, state, scan result, release data, actor and time). A forged event (for example a fake clean) or one pre-inserted at the next revision is therefore refused and can no longer wedge the real transition with a duplicate key. The runtime role keeps INSERT on the event table (the trigger runs as the caller; a SECURITY DEFINER writer was not chosen because it needs a pinned search_path and schema-qualified names, unlike every other guard of this repository); this is safe because the only insertable event is the copy of a row that the guarded scan table already holds. Test `A_forged_or_pre_inserted_scan_event_is_refused_...`.
* **L8:** the scan TRUNCATE trigger is again asserted (catalog check of a TRUNCATE-type trigger on the scan, event and limit tables), independent of the foreign key.
* **L9:** `UpdatedBy` (and the event actor copied from it) is caller-supplied like `CreatedBy`; the writer slice MUST set it from the authenticated session.
* **Comment-only edit after the last test run:** the SQL header comment wording ("any of the three tables") was corrected after the PostgreSQL runs above; only comment text changed (generator `--check` passes, every other generator passes).

## 3. Open owner questions (recorded in `docs/PHASE-3.12-QUOTA-SCAN.md`, nothing invented)
Who may raise a limit and whether a raise needs a second approver; whether an INFECTED file may be released at all (schema permits a two-person release; narrowing to unavailable-only is a one-line guard change before authorization); pending-blocks policy and re-scan of legacy attachments; purge/retention basis (D-109); retention of scan rows; **Q-6**: should an attachment row whose re-scan is infected or unavailable stop counting in quota usage and be hidden from `ListAsync`, and may its stored bytes still be re-wrapped, verified and backed up (today: yes, unchanged).

## 4. Evidence (executed vs NOT executed), isolated PostgreSQL 5433 via `scripts/test-pg/run-oneshot.sh --force-shared`
| Check | Result |
|---|---|
| every `tools/schema/*.cjs --check` (company and system) | PASS (all) |
| PostgreSQL `AttachmentScanQuotaSchemaTests` (new class, 8 tests), run on a body-identical scratch copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`, only the number and file name differ) because of the gap | **PASS 8/8**: limits append-only, contiguous and validated; scan insert states; transitions fail closed (clean and released final, infected never clean, pending not releasable); two-person release (requester cannot release, release bound to the recorded request, rejection returns to quarantine); the service refuses pending, infected, unavailable and release-requested attachments and serves unenrolled, clean and released ones |
| Mutation checks | (1) allowing infected to clean, dropping the two-person CHECK and the service gate: 3 of 5 then-existing tests FAILED; (2) removing the revision check, the immutability check and the quota unique index: 2 tests FAILED; (3) revision 3: making the event guard accept any insert and removing the scan TRUNCATE trigger: 2 tests FAILED (forged event test, trigger catalog assertion); each restored, then the class passes 8/8 and the whole `Attachment` filter 64/64 (scratch 0067 copy, `run-isolated.sh --build`) |
| Affected existing classes (CompanyRuntime*, AttachmentTests, AttachmentQuotaScan*, AttachmentApi*, AttachmentRetention*), (first run, 85 tests; revision 2 reran the whole Attachment filter, 63 tests, all pass) | first run 83 pass; 2 fail ONLY on migration-count pins (`CompanyRuntimeIsolationTests` expects 66 journal rows, `CompanyRuntimeResolutionTests` expects a contiguous set): expected, reconciled when the final number exists (same as the other branch-only migrations) |
| Unit tests (CompanyConfiguration, schema contract, retention, schema derivation), ON THE 0067 SCRATCH COPY | PASS 223/223; **at the real number 0072 five of them fail** ("Migration versions must be unique and contiguous", the gap) until the merge-time pin updates |
| **NOT RUN**: full PostgreSQL suite; the count-pinned tests with the final number; backend/frontend full suites; Tauri build (no frontend change); hosted GitHub CI (no PR, nothing pushed to a PR); the independent Opus review; the runtime-role privilege test against 0072 as a gap-free set (only the dictionary and the grant rows exist); service/endpoint/permission tests (not built) |
| Accounting invariants | none touched: no amount, balance, journal or stock effect |

## 5. Registry delta (not applied)
New PostgreSQL class for the `EXPECTED` registry of `.github/workflows/backend.yml`: `"AttachmentScanQuotaSchemaTests": 8` (executed: 8 discovered, 8 passed). The header total is to be recomputed BY SCRIPT at merge time. **Not edited here** (standing DP-02 bookkeeping, done at merge). Count-pinned tests to renumber at merge: `CompanyRuntimeTests` (applied list, journal rows), `CompanyRuntimeIsolationTests`, `CompanyProvisioning`, `CompanySchemaTests` and the other pins that S5 touched.

## 6. The exact SQL (the whole new file, `0072_company_attachment_scan_quota.sql`)
```sql
-- Migration 0072: attachment scan state, quarantine release workflow and stored quota limits (Phase 3.12 remainder, D-223, D-412, docs/PHASE-3.12-QUOTA-SCAN.md). Forward-only and ADDITIVE: THREE new tables, their guard
-- functions and triggers, and ONE new read function. The existing attachment table and every other existing object are NOT touched; no row is read, backfilled or seeded. Opaque physical names (D-029) generated by
-- tools/schema/company-0072-attachment-scan-quota.cjs (logical dictionary: CompanySchema.AttachmentScanQuota.cs). Do not edit by hand: re-run the generator.
-- MODEL (D-412 reconciled): an attachment row exists only for a file that PASSED the upload scan or was stored while scanning was off; a file quarantined at upload (infected, unavailable) is never an attachment row and stays in the
-- file-system quarantine directory, outside this workflow. This table covers RE-SCAN of existing attachment rows: a scan row can be INSERTED only as pending or clean, and become infected or unavailable only by a transition.
-- INERT: nothing writes any of the three tables yet (no service, endpoint or permission is wired; the permission codes would need a system-database change, which is owner-only), so all stay empty and every attachment keeps today's behaviour
-- (an attachment without a scan row is NOT claimed to be scanned; it is served exactly as before). Runtime privileges are NOT granted here (CompanyRuntimePrivileges: limits SELECT, INSERT; scan SELECT, INSERT, UPDATE; scan event SELECT, INSERT).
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
    c_362b6d71 uuid NOT NULL,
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
        IF NEW.c_06d88c1c <> 1 OR NEW.c_9e3980d7 NOT IN (1, 2) THEN RAISE EXCEPTION 'an attachment scan row is created at revision 1 as pending or clean; an infected or unavailable result is reached only by a transition (D-412: a file quarantined at upload is never an attachment row)'; END IF;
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

CREATE TABLE t_ce4bd2b7 (
    c_7465226a uuid NOT NULL,
    c_96212fb4 bigint NOT NULL,
    c_7c518586 smallint NULL,
    c_7438b71b smallint NOT NULL,
    c_937ee82f varchar(40) NULL,
    c_2f2ba228 timestamptz NULL,
    c_53eeb04a varchar(200) NULL,
    c_62e14f3b uuid NULL,
    c_dd81c7be timestamptz NULL,
    c_fb6d5790 varchar(500) NULL,
    c_b372de9c uuid NULL,
    c_3bf1d242 timestamptz NULL,
    c_8200fb86 uuid NOT NULL,
    c_1d230c24 timestamptz NOT NULL,
    CONSTRAINT k_aed71026 PRIMARY KEY (c_7465226a, c_96212fb4),
    CONSTRAINT k_9ed40d58 FOREIGN KEY (c_7465226a) REFERENCES t_30d48178 (c_b181c788)
);
CREATE FUNCTION f_55f8a81d() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        -- an event may only RECORD the current scan row (same attachment, revision, state, scan result, release data, actor and time): a forged event, or one for another revision, is refused, so the history cannot be pre-empted or invented
        IF NOT EXISTS (SELECT 1 FROM t_30d48178 s WHERE s.c_b181c788 = NEW.c_7465226a AND s.c_06d88c1c = NEW.c_96212fb4
               AND s.c_9e3980d7 = NEW.c_7438b71b AND s.c_4da4d1a6 IS NOT DISTINCT FROM NEW.c_937ee82f
               AND s.c_f3f8616d IS NOT DISTINCT FROM NEW.c_2f2ba228 AND s.c_97a5924c IS NOT DISTINCT FROM NEW.c_53eeb04a
               AND s.c_99058b8b IS NOT DISTINCT FROM NEW.c_b372de9c AND s.c_3749c2b6 IS NOT DISTINCT FROM NEW.c_3bf1d242
               AND s.c_362b6d71 = NEW.c_8200fb86 AND s.c_242ce136 = NEW.c_1d230c24) THEN
            RAISE EXCEPTION 'an attachment scan event must record the current scan row';
        END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'attachment scan events are append-only: never changed, deleted or truncated';
END;
$$;
CREATE TRIGGER r_41da5477 BEFORE INSERT OR UPDATE OR DELETE ON t_ce4bd2b7 FOR EACH ROW EXECUTE FUNCTION f_55f8a81d();
CREATE TRIGGER r_4bef48e0 BEFORE TRUNCATE ON t_ce4bd2b7 FOR EACH STATEMENT EXECUTE FUNCTION f_55f8a81d();
REVOKE ALL ON TABLE t_ce4bd2b7 FROM PUBLIC;

-- every insert and transition of a scan row writes its event IN THE SAME TRANSACTION (the history cannot be skipped or erased by the service); on a rejected release the event keeps the rejected request (requester, time, reason)
CREATE FUNCTION f_d27c9f5a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO t_ce4bd2b7 VALUES (NEW.c_b181c788, NEW.c_06d88c1c, CASE WHEN TG_OP = 'UPDATE' THEN OLD.c_9e3980d7 END, NEW.c_9e3980d7,
        NEW.c_4da4d1a6, NEW.c_f3f8616d, NEW.c_97a5924c,
        CASE WHEN TG_OP = 'UPDATE' THEN COALESCE(NEW.c_e618ba58, OLD.c_e618ba58) END,
        CASE WHEN TG_OP = 'UPDATE' THEN COALESCE(NEW.c_798301db, OLD.c_798301db) END,
        CASE WHEN TG_OP = 'UPDATE' THEN COALESCE(NEW.c_792e8300, OLD.c_792e8300) END,
        NEW.c_99058b8b, NEW.c_3749c2b6, NEW.c_362b6d71, NEW.c_242ce136);
    RETURN NULL;
END;
$$;
CREATE TRIGGER r_c9eddad2 AFTER INSERT OR UPDATE ON t_30d48178 FOR EACH ROW EXECUTE FUNCTION f_d27c9f5a();

-- true when the attachment has a scan row that is not clean and not released (fail closed); false when it has no scan row (it was never enrolled: not claimed scanned, served as before)
CREATE FUNCTION f_4486fa9d(p_attachment uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (SELECT 1 FROM t_30d48178 s WHERE s.c_b181c788 = p_attachment AND s.c_9e3980d7 IN (1, 3, 4, 5));
$$;
```
