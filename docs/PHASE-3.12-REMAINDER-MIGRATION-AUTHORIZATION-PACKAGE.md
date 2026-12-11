# Phase 3.12 remainder: Class B migration authorization package (company migration 0072 PROVISIONAL, attachment scan state, quarantine release, stored quota limits)

Revision 4 (REDESIGN under the owner's security direction of 2026-12-11; supersedes revisions 1 to 3 and EVERY earlier hash, including SQL sha256 a4049dd0...058d and body hash f9aa6d1b..., which are VOID; all hashes below were computed with `sha256sum` from the files of this revision). Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.12-remainder-local` (based on `origin/main` `fc8d3c85`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database other than the disposable 5433 cluster until the owner authorizes this exact diff. Independent review of revision 4: **NOT YET OBTAINED** (a separate reviewer will be assigned; the earlier approval of revision 3, record `BRANCH-3.12-remainder-0072-review.md`, does NOT cover this SQL).

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0072, PROVISIONAL** (lead's assignment, unchanged). `origin/main` ends at `0066`; 0067 to 0071 are other branches, so the loader (which refuses gaps) cannot load this branch standalone. The generator accepts `HASM_MIGRATION_NUMBER` for a scratch run; the name seed does not contain the number |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql` (183 lines, 13526 bytes) |
| sha256 of the SQL file | `b88769f3ac68db5f639b5cc5f29c2a6cd568791330eab611452d449d6e8727a4` |
| sha256 of the BODY (from line 2 on; independent of the number in the header line) | `719bd41f22f4401ebb9446af219bd4765f89b423bb1442292ff762410c15d263` |
| Generator (`--write` / `--check`, `--check` passes) | `tools/schema/company-0072-attachment-scan-quota.cjs`, sha256 `b76c251a99a269fd7305f4db5d40ab7f198ffef8119b7be5b6400aa3d46f6039` |
| Name dictionary (generated, UNCHANGED: no table, column, function, trigger or constraint name was added or removed) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AttachmentScanQuota.cs`, sha256 `2d0d35990414464f15ec914ce7d8097e29cf124e7b43c855db8c3fe7c73457d5` |
| The diff is | purely ADDITIVE: the whole SQL file is new (reproduced byte-identically in section 6); no existing table, column, trigger, function, constraint or row is created, altered or read except a FOREIGN KEY from the new scan table to the existing attachment table |

Hashes must be verified by the reader with `sha256sum` of the file and of the block in section 6 (extract the fenced block without its fence lines).

Other changes on the branch (not migration): `CompanyRuntimePrivileges.cs` (three grant rows), `CompanySchema.cs` (dictionary concat), the older generator `company-0024-attachments.cjs` (one skip line), `AttachmentService.OpenAsync` (download gate), `AttachmentService.Guard.cs` / `AttachmentGuard.cs` (quarantined bytes counted in the quota, hold only while it fits, `QuarantinedBytes` in the usage view), the unit-test table list, tests (`AttachmentScanQuotaSchemaTests`, `AttachmentQuotaScanTests`, `QuarantineIsolationTests`), and `docs/PHASE-3.12-QUOTA-SCAN.md`.

## 2. What it does (impact), owner security direction
Owner direction: confirmed infected files are NEVER released into normal use; unavailable or unscanned files need a SUCCESSFUL re-scan and independent approval (maker-checker) before release; download and normal access to quarantined content are blocked; audit history is preserved; retained quarantined bytes count toward the storage quota; isolated backup and retention handling is designed.
* `AttachmentQuotaLimit`: append-only, contiguous version history of the per-company quota (unchanged from revision 3).
* `AttachmentScan`: one row per enrolled attachment. States 1 pending, 2 clean, 3 infected, 4 scan unavailable, 5 release requested, 6 released. **State 3 (confirmed infected) is FINAL**: the guard trigger refuses every update of a row in state 2, 3 or 6, there is no request or approval path from 3, and the CHECK constraints allow state 5 or 6 only with the unavailable origin (`QuarantineState = 4`), a scanner name, a scan time and NO signature, so even with the trigger disabled no "released infected" row can exist. Allowed transitions: 1 to 2, 3, 4; 4 to 3 (a re-scan found a signature), 4 (re-scan unavailable again, recorded), 5 (a SUCCESSFUL re-scan plus the release request by one user); 5 to 6 (approval) or back to 4 (rejection). 4 to 1 and 4 to 2 no longer exist: a re-scan result alone can never make an unavailable file clean. Every re-scan result (4 to 3, 4, 5) must be STRICTLY NEWER than the recorded unavailable result, so each release request carries a fresh successful re-scan, and after a rejection a new request needs a newer one. Release (5 to 6) needs a written reason, the recorded request and scan result unchanged, and a releaser DIFFERENT from the requester (CHECK). Insert only as pending or clean; infected and unavailable are reached only by a transition. DELETE and TRUNCATE refused.
* `AttachmentScanEvent`: append-only history written by a trigger in the same transaction; an event can only record the current scan row (M4); a rejected request keeps requester, time and reason in the event. Unchanged from revision 3.
* `FnIsBlocked(attachment)`: true for a scan row in state 1, 3, 4 or 5; false when there is no row (not enrolled, served as before, never claimed scanned). Unchanged.
* Code behaviour (inert until a row exists): `OpenAsync` refuses a blocked attachment with `attachment_quarantined`; quarantined bytes (files refused at upload, in `_quarantine/`, no database change) are counted in usage, the pre-check, the in-transaction check and the level audit, and a hold is retained only while it fits under the company quota lock (otherwise `held=no_quota` and the bytes are discarded).
* INERT: nothing writes the three tables (no service, endpoint or permission code; a permission code is a system-database change, owner-only), so all stay empty.
* Runtime privileges (least privilege, unchanged): quota limit SELECT, INSERT; scan SELECT, INSERT, UPDATE; scan event SELECT, INSERT; no DELETE or TRUNCATE; `REVOKE ALL FROM PUBLIC`.
* Rollback / forward-only: the loader refuses DROP. Company isolation: per-company physical database. PURGE stays disabled (D-109); no purge table or grant.
* Like 0044, 0045, 0049, 0066: trigger functions are not SECURITY DEFINER and set no search_path; safe only because the runtime role holds no CREATE or TEMP privilege.

## 2a. Changes against revision 3 (what the reviewer must re-check)
1. Header comment of the SQL (policy wording) and the `CkResult` constraint (states 5 and 6: origin 4 only, scanner name required, signature null).
2. Guard trigger `AttachmentScan.FnGuard`: final states `(2, 3, 6)`; transitions list; "newer re-scan" rule; removed the old "requesting a release keeps the recorded scan result" rule (a request now CARRIES the new result). Everything else (immutability, revision fence, quarantine state fixed for 5 and 6, release approves exactly the recorded request, rejection keeps the result) is unchanged.
3. Event guard, event recorder, `FnIsBlocked`, quota limit table: byte-identical to revision 3.
4. Open finding of the revision 3 review, Low L10 (stale "NOT RUN: independent review" row): addressed by the status line above and section 4. No other review finding was open (Medium M1 to M4 closed, Low L1 to L9 closed or accepted).
5. Owner questions 2 and 6 are ANSWERED by the direction; new question 7 (first scan clean needs no approval: interpretation) is recorded in `docs/PHASE-3.12-QUOTA-SCAN.md`.

## 2b. Service rules binding for the later writer slice (not enforceable by PostgreSQL)
Requester, releaser, scanner name, `CreatedBy`, `UpdatedBy` and timestamps are caller-supplied values. The service MUST take the actor from the authenticated session, require a distinct privileged identity for the approver, take times from the server clock, and take the scanner name and re-scan result only from a scan the service itself performs in the same `CompanyAuditedTransaction` as the transition and the business audit event (1608 series). A NEW upload must be enrolled (pending) in the same transaction as the attachment insert (or "no row" must be treated as pending after activation); otherwise "no row = served" is fail-open for new uploads.

## 2c. Backup and retention of quarantined content (design in `docs/PHASE-3.12-QUOTA-SCAN.md`)
Enforceable and tested: the normal backup set is row-driven and accepts only `<32 hex>.att` names, so `_quarantine/` is never in it, never restored, never verified or re-wrapped (`QuarantineIsolationTests`); the scan table is part of the database dump, so a restore brings the same blocked state back and cannot launder a quarantined file. NOT built, needs the owner's retention decision D-109: an isolated encrypted quarantine vault set with its own retention and a maker-checker disposal workflow (new migration, new authorization). Nothing here deletes bytes or scan rows.

## 3. Open owner questions (nothing invented)
Q1 who may raise a limit and whether a second approver is needed; Q3 pending blocks and re-scan of legacy attachments; Q4 purge and vault retention (D-109); Q5 retention of scan rows; Q7 whether a first clean result of a pending file needs no approval (implemented: none). Q2 and Q6 are answered by the 2026-12-11 direction.

## 4. Evidence (executed vs NOT executed), isolated PostgreSQL via `scripts/test-pg/run-isolated.sh "$PWD" --build --filter ...`
| Check | Result |
|---|---|
| every `tools/schema/*.cjs --check` | PASS (all) |
| PostgreSQL `AttachmentScanQuotaSchemaTests` (8 tests) and `AttachmentQuotaScanTests` / `AttachmentQuotaScanApiTests` (15 tests, including the new quarantined-bytes test), run on a body-identical scratch copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`, the 0072 file moved aside; only number and file name differ) because of the numbering gap | **PASS 23/23** at the final SQL |
| Mutation check | in the scratch SQL: confirmed infected made non-final (state 3 removed from the final list) and the "newer re-scan" check neutralised: 2 of 8 schema tests FAILED (killed); restored |
| First run of this revision | 20 of 23 failed on a misplaced parenthesis in the new CHECK (SQL syntax error at load); fixed in the generator, re-run green: the hashes above are of the FIXED SQL |
| Unit `QuarantineIsolationTests` (new, 5 cases) | PASS 5/5 |
| **NOT RUN** | the independent review of revision 4; the count-pinned CompanyRuntime* tests and the unit tests at the real number 0072 (five fail until the gap is closed, as before); the full PostgreSQL, backend and frontend suites; hosted GitHub CI (no PR); a privilege test as the restricted runtime role; the backup and restore of a quarantined row end to end; service, endpoint and permission tests (not built) |
| Accounting invariants | none touched |

## 5. Registry delta (not applied, merge-time DP-02 bookkeeping)
`"AttachmentScanQuotaSchemaTests": 8`, `AttachmentQuotaScanTests` one more test than on `main` (11 where `main` registers 10), `QuarantineIsolationTests` is a unit class (not in the PostgreSQL registry). Header total recomputed by script at merge time. `.github/workflows/backend.yml` is not edited here.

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
--     FAIL CLOSED (owner security direction): an attachment that has a scan row is blocked (never served, FnIsBlocked = true) in states 1, 3, 4 and 5; only clean (2) or released (6) is not blocked. Clean, CONFIRMED INFECTED and
--     released are FINAL: a confirmed infected file (3) is NEVER released into normal use by any path (no request, no approval, no re-scan; it stays blocked and its row and history are kept). A file whose scan was UNAVAILABLE (4)
--     leaves quarantine only by a SUCCESSFUL re-scan (a newer result with a scanner name and no signature) recorded together with a release request (4 -> 5 by one user), and then an INDEPENDENT approval (5 -> 6 by a DIFFERENT
--     user, with the written reason); a rejected request returns to 4 and a new request needs a NEWER successful re-scan. A re-scan that finds a signature is final infected (4 -> 3); a re-scan that is again unavailable is
--     recorded (4 -> 4, newer). The row is never deleted; every change advances the revision by one; identity and creation data are immutable.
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
        OR (c_9e3980d7 IN (5, 6) AND c_0882dddd = 4 AND c_f3f8616d IS NOT NULL
            AND c_4da4d1a6 IS NOT NULL AND c_97a5924c IS NULL)),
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
    IF OLD.c_9e3980d7 IN (2, 3, 6) THEN RAISE EXCEPTION 'a clean, confirmed infected or released attachment scan row never changes again (a confirmed infected file is never released)'; END IF;
    -- allowed transitions (anything else fails closed): 1 -> 2, 3, 4; 4 -> 3 (re-scan infected), 4 (re-scan unavailable again), 5 (successful re-scan plus release request); 5 -> 6 (independent approval) or 4 (rejected)
    IF NOT ((OLD.c_9e3980d7 = 1 AND NEW.c_9e3980d7 IN (2, 3, 4))
         OR (OLD.c_9e3980d7 = 4 AND NEW.c_9e3980d7 IN (3, 4, 5))
         OR (OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 IN (4, 6))) THEN
        RAISE EXCEPTION 'this attachment scan state transition is not allowed';
    END IF;
    -- every re-scan of an unavailable result (to 3, 4 or 5) must be a NEWER result; a release request therefore always carries a fresh successful re-scan
    IF OLD.c_9e3980d7 = 4 AND NEW.c_f3f8616d <= OLD.c_f3f8616d THEN
        RAISE EXCEPTION 'a re-scan of an unavailable result must be newer than the recorded result';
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
