# Phase 3.12 remainder: Class B migration authorization package (company migration 0072 PROVISIONAL, attachment scan state, quarantine release, stored quota limits)

Revision 6 (after the independent re-review of revision 5, record `3.12-0072-rev5-review.md` on `origin/docs/review-312-rev5`, request changes: M-1 and L-1 to L-7 addressed in section 2d; revision 5, after the independent review of revision 4, record `3.12-0072-rev4-review.md` on `origin/docs/review-312-rev4`, verdict request changes: H1, M1, M2, L1 to L8 addressed below; supersedes revisions 1 to 5 and EVERY earlier hash, including revision 5 SQL sha256 762f1797...0baa (void), revision 4 SQL sha256 b88769f3...27a4 and revision 3 a4049dd0...058d, which are VOID; all hashes below were computed with `sha256sum` from the files of this revision). Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.12-remainder-local` (based on `origin/main` `fc8d3c85`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database other than the disposable 5433 cluster until the owner authorizes this exact diff. Independent review of revision 6: **NOT YET OBTAINED** (a separate reviewer delta-reviews; no earlier approval covers this SQL).

## 1. Identity of the diff
| Item | Value |
|---|---|
| Number | **0072, PROVISIONAL** (lead's assignment, unchanged). `origin/main` ends at `0066`; 0067 to 0071 are other branches, so the loader (which refuses gaps) cannot load this branch standalone. The generator accepts `HASM_MIGRATION_NUMBER` for a scratch run; the name seed does not contain the number |
| Exact SQL file | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql` (207 lines, 15645 bytes) |
| sha256 of the SQL file | `9db805f3aa71e3bae057facbacdf6763a06fd9be52543e86bb62129da2330a8c` |
| sha256 of the BODY (from line 2 on; independent of the number in the header line) | `5c0d1ca5f1f2fa9eba087ae780f9555ffa45e67a39b37c67198ff9a55a228cc5` |
| Generator (`--write` / `--check`, `--check` passes) | `tools/schema/company-0072-attachment-scan-quota.cjs`, sha256 `b2a73f2c72db3ca8b54b3cf717bb2d7b81027315b24ac1aeac4714c076a2494d` |
| Name dictionary (generated; revision 5 added `AttachmentScan.ApprovalReason` and `AttachmentScanEvent.ApprovalReason`; revision 6 adds no name) | `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AttachmentScanQuota.cs`, sha256 `57e9ba1f806bd7144d181ebb70d440bc6c89161f652c8d41d93887473b9f4362` |
| The diff is | purely ADDITIVE: the whole SQL file is new (reproduced byte-identically in section 6); no existing table, column, trigger, function, constraint or row is created, altered or read except a FOREIGN KEY from the new scan table to the existing attachment table |

Hashes must be verified by the reader with `sha256sum` of the file and of the block in section 6 (extract the fenced block without its fence lines).

Other changes on the branch (not migration): `CompanyRuntimePrivileges.cs` (three grant rows), `CompanySchema.cs`, the older generator `company-0024-attachments.cjs` (one skip line), `AttachmentService.OpenAsync` (download gate), `AttachmentService.Guard.cs` / `AttachmentGuard.cs` (quarantined bytes in the quota, hold only while it fits, compensation of an unaudited hold, known-infected digest refusal, `ReenrolAfterRestoreAsync`, `QuarantinedBytes` in the usage view), the unit-test table list, tests (`AttachmentScanQuotaSchemaTests`, `AttachmentQuotaScanTests`, `QuarantineIsolationTests`), and `docs/PHASE-3.12-QUOTA-SCAN.md`.

## 2. What it does (impact), owner security direction
Owner direction: confirmed infected files are NEVER released into normal use; unavailable or unscanned files need a SUCCESSFUL re-scan and independent approval (maker-checker) before release; download and normal access to quarantined content are blocked; audit history is preserved; retained quarantined bytes count toward the storage quota; isolated backup and retention handling is designed.
* `AttachmentQuotaLimit`: append-only, contiguous version history of the per-company quota (unchanged).
* `AttachmentScan`: one row per enrolled attachment. States 1 pending, 2 clean, 3 infected, 4 scan unavailable, 5 release requested, 6 released. **State 3 (confirmed infected) is FINAL**: the guard trigger refuses every update of a row in state 3, and there is no request or approval path from 3. Allowed transitions: 1 to 2, 3, 4; **2 to 3 and 6 to 3** (a LATER scan finds a signature; revision 5, review H1: the release columns are cleared, the earlier events keep who requested and released); 4 to 3, 4 (unavailable again, recorded), 5 (a SUCCESSFUL re-scan plus the release request); 5 to 6 (approval) or back to 4 (rejection). 4 to 1 and 4 to 2 do not exist. Every later scan result (from 2, 4 or 6) must carry a STRICTLY NEWER scan time. CHECK constraints: states 5 and 6 only with the unavailable origin (`QuarantineState = 4`), a scanner name, a scan time and no signature; state 3 needs scanner, time and signature; the three scan and release times must be FINITE (L4: no `infinity` wedge); an approval (state 6) needs the approver's own written reason `ApprovalReason` (L3) and a releaser different from the requester. Guard: on 4 to 5 the named requester must be the acting user (`UpdatedBy`), on 5 to 6 the named releaser must be the acting user (L1); the scanner name cannot change on approval or rejection (L2); a release approves exactly the recorded request and scan result; rejection keeps the result. Insert only as pending or clean. DELETE and TRUNCATE refused.
* `AttachmentScanEvent`: append-only history written by a trigger in the same transaction; an event can only record the current scan row (now including the approval reason). A rejected request keeps requester, time and reason in the event.
* `FnIsBlocked(attachment)`: true for state 1, 3, 4 or 5; false when there is no row (not enrolled, served as before, never claimed scanned). Unchanged.
* Code behaviour (inert until a row exists): `OpenAsync` refuses a blocked attachment with `attachment_quarantined` (so a clean or released file later found infected is refused again); quarantined bytes (files refused at upload, in `_quarantine/`) are counted in usage, the pre-check, the in-transaction check and the level audit; a hold is retained only while it fits under the company quota lock, is removed again if its audit transaction does not commit, and a disk error is audited as `held=no_storage` (L5); an upload whose digest equals an attachment confirmed infected is refused even with the scanner off (L7).
* INERT: nothing writes the three tables from a user path (no service, endpoint or permission code; a permission code is a system-database change, owner-only); `ReenrolAfterRestoreAsync` is the only writer and has no caller until the restore cutover exists.
* Runtime privileges (least privilege, unchanged): quota limit SELECT, INSERT; scan SELECT, INSERT, UPDATE; scan event SELECT, INSERT; no DELETE or TRUNCATE; `REVOKE ALL FROM PUBLIC`.
* Rollback / forward-only: the loader refuses DROP. Company isolation: per-company physical database. PURGE stays disabled (D-109).
* Like 0044, 0045, 0049, 0066: trigger functions are not SECURITY DEFINER and set no search_path; safe only because the runtime role holds no CREATE or TEMP privilege.
* Precise limit of the CHECK claim (L8): per row, no row can be infected and released at once. A role that can disable triggers (the owner or a superuser, never the runtime role) could still rewrite rows; the guarantees are against the runtime role.

## 2a. Review findings of revision 4 and their resolution
| Finding | Resolution in revision 5 |
|---|---|
| **H1** clean and released final, a later confirmed infection could not be recorded | 2 to 3 and 6 to 3 added (newer time, scanner name, signature), 3 stays final; tests: clean to infected, released to infected, served before and refused after, release event kept, infected final |
| **M1** "restore can never launder" is false for older sets | claim corrected (section 2c and the doc); `ReenrolAfterRestoreAsync` (pending enrolment of every row without scan evidence, audited, idempotent, tested) to be called by the restore cutover; residual stated |
| **M2** first clean scan and "unscanned" reading | NOT frozen silently: implemented interpretation stated as owner question Q7 (below); the SQL has no approval for the first clean scan of a pending file; if the owner decides otherwise the transition list changes before authorization |
| L1 | acting user must equal the named requester and releaser (tests) |
| L2 | scanner name immutable on approval and rejection (tests) |
| L3 | `ApprovalReason` column on the scan and event tables, required for state 6 (tests) |
| L4 | `isfinite()` on the three times (tests) |
| L5 | file removed when its audit transaction fails; I/O errors audited as `held=no_storage` (code) |
| L6 | quota denial of service documented (doc) |
| L7 | known-infected digest refusal (code and test); residual documented |
| L8 | claim narrowed (section 2) |

## 2d. Review findings of revision 5 and their resolution (revision 6)
| Finding | Resolution |
|---|---|
| **M-1** the "strictly newer" rule blocked an infection report after a clean time in the future | a move TO infected (3) is accepted with ANY scan time; every other result must be newer than the recorded one AND not later than `clock_timestamp()` + 5 minutes (guard, on insert and update), so a far-future clean can never hide a later infection (tests: far-future clean refused on update and insert; clean at +4 minutes then an older-timed infection recorded and blocked; infection with an older time than the clean) |
| L-1 whitespace | reasons (quota, request, approval), signature and scanner name must match `[^ \t\r\n\f\v\u00A0]` (tab, newline, no-break space refused; tests) |
| L-2 | `isfinite` also on `CreatedAtUtc`, `UpdatedAtUtc` and `SetAtUtc` (tests) |
| L-3 | `OpenAsync` re-checks the blocked state after reading the bytes; the remaining millisecond window is documented |
| L-4 | after an ambiguous commit the held file is deleted only when no audit event exists for the refusal (an uncertain check keeps the file) |
| L-5 | comment corrected (scan rows only) and the exact-bytes, defence-in-depth limit documented |
| L-6 | pending-forever behaviour with the scanner disabled after re-enrolment documented next to Q3 |
| L-7 | section 5 corrected |
| Informational: 5 to 3 is not a transition | accepted: an infection found while a request is pending needs the rejection (5 to 4) first; the file is blocked throughout |

## 2b. Service rules binding for the later writer slice (not enforceable by PostgreSQL)
Timestamps and the scanner name are caller-supplied values. The service MUST take the actor from the authenticated session (the database only requires the named requester or releaser to equal the row's `UpdatedBy`), require a distinct privileged identity for the approver, take times from the server clock, and take the scanner name and re-scan result only from a scan the service itself performs in the same `CompanyAuditedTransaction` as the transition and the business audit event (1608 series). A NEW upload must be enrolled (pending) in the same transaction as the attachment insert (or "no row" must be treated as pending after activation); otherwise "no row = served" is fail-open for new uploads.

## 2c. Backup, restore and retention of quarantined content (design in `docs/PHASE-3.12-QUOTA-SCAN.md`)
Enforceable and tested: the normal backup set is row-driven and accepts only `<32 hex>.att` names, so `_quarantine/` is never in it (`QuarantineIsolationTests`). **Restore limit (corrected):** the scan table is in the database dump, so a set taken AFTER a blocking result restores the same blocked state; a set taken BEFORE it does not, so those files would be served again. Control: the restore cutover (blocked, not built) must call `ReenrolAfterRestoreAsync` before serving; rows that were clean or released in an older set stay served until re-scanned; digests of infected files unknown to the older set are lost. NOT built, needs D-109: an isolated encrypted quarantine vault set with its own retention and a maker-checker disposal workflow (new migration, new authorization). Nothing here deletes bytes or scan rows.

## 3. Open owner questions (nothing invented)
Q1 who may raise a limit, second approver; Q3 pending blocks and re-scan of legacy attachments; Q4 purge and vault retention (D-109); Q5 retention of scan rows; **Q7 interpretation of "unscanned"**: implemented: "release" means leaving quarantine or the unavailable state, the first clean scan of a pending upload is the normal scan and needs no approval, a file without a scan row is served as before; **Q8**: approver's own reason (`ApprovalReason`) is the reading of "approver with reason". Q2 and Q6 are answered by the 2026-12-11 direction.

## 4. Evidence (executed vs NOT executed), isolated PostgreSQL via `scripts/test-pg/run-isolated.sh "$PWD" --build --filter ...`
| Check | Result |
|---|---|
| every `tools/schema/*.cjs --check` | PASS (all) |
| PostgreSQL `AttachmentScanQuotaSchemaTests` (11 tests) and `AttachmentQuotaScanTests` / `AttachmentQuotaScanApiTests` (13 + 2 tests), on a body-identical scratch copy generated as `0067` (`HASM_MIGRATION_NUMBER=0067`, the 0072 file moved aside) because of the numbering gap | **PASS 26/26** at the final SQL |
| Mutation check (scratch SQL) | applied as one set: the infection exemption of the newer rule removed, both future bounds neutralised, the whitespace class reduced to a plain space (I did not confirm each of the four replacements matched individually, so no single mutation is claimed): 3 of 11 schema tests FAILED (killed; which test killed which mutation was not itemised); restored |
| First run of this revision | the first run of the final SQL passed 26/26 (no earlier failing run in this revision) |
| Unit `QuarantineIsolationTests` | PASS 5/5 (run for revision 4; not re-run for revisions 5 and 6) |
| **NOT RUN** | the independent review of revision 5; the count-pinned CompanyRuntime* tests and unit tests at the real number 0072; the full PostgreSQL, backend and frontend suites; hosted GitHub CI (no PR); a privilege test as the restricted runtime role; an end-to-end backup and restore of a quarantined row; service, endpoint and permission tests (not built) |
| Accounting invariants | none touched |

## 5. Registry delta (not applied, merge-time DP-02 bookkeeping)
`origin/main` registers `"AttachmentQuotaScanTests": 12` (and `AttachmentQuotaScanApiTests: 2`); this branch has 13 `[PostgresFact]` in `AttachmentQuotaScanTests` (one new test), so the entry becomes 13. New class `"AttachmentScanQuotaSchemaTests": 11`. `QuarantineIsolationTests` is a unit class. The header total is recomputed by script at merge time. `.github/workflows/backend.yml` is not edited here.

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
--     FAIL CLOSED (owner security direction): an attachment that has a scan row is blocked (never served, FnIsBlocked = true) in states 1, 3, 4 and 5; only clean (2) or released (6) is not blocked. A CONFIRMED INFECTED file (3)
--     is FINAL and is NEVER released into normal use by any path (no request, no approval, no re-scan; it stays blocked and its row and history are kept). A clean (2) or released (6) file is final EXCEPT that a LATER
--     scan that finds a signature moves it to infected at ANY recorded time (2 -> 3, 6 -> 3: the release columns are cleared, the earlier events keep who released it), so a later confirmed infection is never hidden. A file whose scan was
--     UNAVAILABLE (4) leaves quarantine only by a SUCCESSFUL re-scan (a newer result, not in the future, with a scanner name and no signature) recorded together with a release request (4 -> 5 by one user, who must be the acting user), and then an
--     INDEPENDENT approval (5 -> 6 by a DIFFERENT user, who must be the acting user, with the approver's own written reason); a rejected request returns to 4 and a new request needs a NEWER successful re-scan. A re-scan that
--     finds a signature is final infected (4 -> 3); a re-scan that is again unavailable is recorded (4 -> 4, newer). The row is never deleted; every change advances the revision by one; identity and creation data are immutable.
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
        AND c_d874ea9b BETWEEN 2 AND 100 AND c_d874ea9b > c_d8cd55c3 AND isfinite(c_fd7283a3) AND c_b7a05969 ~ '[^ \t\r\n\f\v\u00A0]')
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
    c_1a815204 varchar(500) NULL,
    c_06d88c1c bigint NOT NULL DEFAULT 1,
    c_e0a5dbd8 uuid NOT NULL,
    c_60af2619 timestamptz NOT NULL,
    c_362b6d71 uuid NOT NULL,
    c_242ce136 timestamptz NOT NULL,
    CONSTRAINT k_a0470927 PRIMARY KEY (c_b181c788),
    CONSTRAINT k_ce05e727 FOREIGN KEY (c_b181c788) REFERENCES t_f3dfaa38 (c_65bde0b1),
    CONSTRAINT k_d59bb24d CHECK (c_06d88c1c > 0 AND c_9e3980d7 BETWEEN 1 AND 6
        AND (c_97a5924c IS NULL OR c_97a5924c ~ '[^ \t\r\n\f\v\u00A0]')
        AND (c_4da4d1a6 IS NULL OR c_4da4d1a6 ~ '[^ \t\r\n\f\v\u00A0]')
        AND (c_f3f8616d IS NULL OR isfinite(c_f3f8616d))
        AND (c_798301db IS NULL OR isfinite(c_798301db))
        AND (c_3749c2b6 IS NULL OR isfinite(c_3749c2b6))
        AND isfinite(c_60af2619) AND isfinite(c_242ce136)),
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
            AND c_99058b8b IS NULL AND c_3749c2b6 IS NULL AND c_1a815204 IS NULL)
        OR (c_9e3980d7 = 5 AND c_e618ba58 IS NOT NULL AND c_798301db IS NOT NULL AND coalesce(c_792e8300, '') ~ '[^ \t\r\n\f\v\u00A0]'
            AND c_99058b8b IS NULL AND c_3749c2b6 IS NULL AND c_1a815204 IS NULL)
        OR (c_9e3980d7 = 6 AND c_e618ba58 IS NOT NULL AND c_798301db IS NOT NULL AND coalesce(c_792e8300, '') ~ '[^ \t\r\n\f\v\u00A0]'
            AND c_99058b8b IS NOT NULL AND c_3749c2b6 IS NOT NULL AND c_99058b8b <> c_e618ba58
            AND coalesce(c_1a815204, '') ~ '[^ \t\r\n\f\v\u00A0]'))
);

CREATE FUNCTION f_e4eb513b() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_f3f8616d > clock_timestamp() + interval '5 minutes' THEN RAISE EXCEPTION 'a clean scan time cannot lie in the future'; END IF;
        IF NEW.c_06d88c1c <> 1 OR NEW.c_9e3980d7 NOT IN (1, 2) THEN RAISE EXCEPTION 'an attachment scan row is created at revision 1 as pending or clean; an infected or unavailable result is reached only by a transition (D-412: a file quarantined at upload is never an attachment row)'; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'attachment scan rows are never removed from the database'; END IF;
    IF NEW.c_b181c788 IS DISTINCT FROM OLD.c_b181c788 OR NEW.c_e0a5dbd8 IS DISTINCT FROM OLD.c_e0a5dbd8
       OR NEW.c_60af2619 IS DISTINCT FROM OLD.c_60af2619 THEN
        RAISE EXCEPTION 'the attachment and creation data of a scan row are immutable';
    END IF;
    IF NEW.c_06d88c1c <> OLD.c_06d88c1c + 1 THEN RAISE EXCEPTION 'revision must advance by one'; END IF;
    IF OLD.c_9e3980d7 = 3 THEN RAISE EXCEPTION 'a confirmed infected attachment scan row never changes again (a confirmed infected file is never released)'; END IF;
    -- allowed transitions (anything else fails closed): 1 -> 2, 3, 4; 2 -> 3 and 6 -> 3 (a LATER scan finds a signature); 4 -> 3 (re-scan infected), 4 (re-scan unavailable again), 5 (successful re-scan plus release request); 5 -> 6 (independent approval) or 4 (rejected)
    IF NOT ((OLD.c_9e3980d7 = 1 AND NEW.c_9e3980d7 IN (2, 3, 4))
         OR (OLD.c_9e3980d7 IN (2, 6) AND NEW.c_9e3980d7 = 3)
         OR (OLD.c_9e3980d7 = 4 AND NEW.c_9e3980d7 IN (3, 4, 5))
         OR (OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 IN (4, 6))) THEN
        RAISE EXCEPTION 'this attachment scan state transition is not allowed';
    END IF;
    -- every later scan result (from clean, unavailable or released) must be a NEWER result; a release request therefore always carries a fresh successful re-scan
    -- an INFECTION report (to 3) is always recordable whatever its time (recording an infection is the fail-closed direction); every other later result must be newer AND not in the future
    IF OLD.c_9e3980d7 IN (2, 4, 6) AND NEW.c_9e3980d7 <> 3 AND NEW.c_f3f8616d <= OLD.c_f3f8616d THEN
        RAISE EXCEPTION 'a later scan result must be newer than the recorded result';
    END IF;
    IF NEW.c_9e3980d7 <> 3 AND NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d AND NEW.c_f3f8616d > clock_timestamp() + interval '5 minutes' THEN
        RAISE EXCEPTION 'a clean or unavailable scan time cannot lie in the future';
    END IF;
    -- the person named on a request or an approval is the acting user recorded on the row
    IF OLD.c_9e3980d7 = 4 AND NEW.c_9e3980d7 = 5 AND NEW.c_e618ba58 IS DISTINCT FROM NEW.c_362b6d71 THEN
        RAISE EXCEPTION 'a release request is made by the acting user';
    END IF;
    IF OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 = 6 AND NEW.c_99058b8b IS DISTINCT FROM NEW.c_362b6d71 THEN
        RAISE EXCEPTION 'a release is approved by the acting user';
    END IF;
    IF NEW.c_9e3980d7 IN (5, 6) AND NEW.c_0882dddd IS DISTINCT FROM COALESCE(OLD.c_0882dddd, NEW.c_0882dddd) THEN
        RAISE EXCEPTION 'the quarantine state recorded for a release cannot change';
    END IF;
    IF OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 = 6 AND (NEW.c_e618ba58 IS DISTINCT FROM OLD.c_e618ba58
       OR NEW.c_798301db IS DISTINCT FROM OLD.c_798301db OR NEW.c_792e8300 IS DISTINCT FROM OLD.c_792e8300
       OR NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d OR NEW.c_97a5924c IS DISTINCT FROM OLD.c_97a5924c
       OR NEW.c_4da4d1a6 IS DISTINCT FROM OLD.c_4da4d1a6) THEN
        RAISE EXCEPTION 'a release approves exactly the recorded request and scan result';
    END IF;
    IF OLD.c_9e3980d7 = 5 AND NEW.c_9e3980d7 <> 6 AND (NEW.c_f3f8616d IS DISTINCT FROM OLD.c_f3f8616d OR NEW.c_97a5924c IS DISTINCT FROM OLD.c_97a5924c
       OR NEW.c_4da4d1a6 IS DISTINCT FROM OLD.c_4da4d1a6) THEN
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
    c_1dd4e996 varchar(500) NULL,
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
               AND s.c_1a815204 IS NOT DISTINCT FROM NEW.c_1dd4e996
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
        NEW.c_99058b8b, NEW.c_3749c2b6, NEW.c_1a815204, NEW.c_362b6d71, NEW.c_242ce136);
    RETURN NULL;
END;
$$;
CREATE TRIGGER r_c9eddad2 AFTER INSERT OR UPDATE ON t_30d48178 FOR EACH ROW EXECUTE FUNCTION f_d27c9f5a();

-- true when the attachment has a scan row that is not clean and not released (fail closed); false when it has no scan row (it was never enrolled: not claimed scanned, served as before)
CREATE FUNCTION f_4486fa9d(p_attachment uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (SELECT 1 FROM t_30d48178 s WHERE s.c_b181c788 = p_attachment AND s.c_9e3980d7 IN (1, 3, 4, 5));
$$;
```
