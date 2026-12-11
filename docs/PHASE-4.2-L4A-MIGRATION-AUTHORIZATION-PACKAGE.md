# Phase 4.2 L4a: DRAFT system and company migrations for the licence state and the Trial counter (authorization package)

Status: **DRAFT FOR REVIEW. NOT AUTHORIZED. NOT FOR MERGE. NOT FOR APPLICATION TO ANY NON-TEST DATABASE.** Branch `feature/4.2-l4a-local` (base `origin/feature/4.2-integrated` @ `211af1c3`). The files live under `docs/drafts/` with a `.draft` suffix: no migration loader reads them; they are applied only to throwaway databases of the disposable 5433 test cluster by `tests/licensing/Hasm.Licensing.Service.Tests/L4aDraftSchemaTests.cs`. Activation stays blocked under D-569. D-214 is not touched.

## 1. Does the owner authorization apply? (stated, not assumed)
* Yes. Both are HASM migrations (one system, one company): CLAUDE.md database safety and `docs/INTEGRATION-STATUS.md` (allocation, contiguous numbering) apply; architecture slices L4b (system tables, Class B [P]) and L4c (company Trial counter, Class B [P]) need the owner's exact-SQL authorization (PHASE-4.2 Q3). Nothing here is that authorization.
* **This is a design-stage package, not the final authorization request.** The repository requires opaque D-029 physical names produced by the schema generator (`tools/schema/*.cjs`, logical dictionary in `SystemSchema`/`CompanySchema`); these drafts use LOGICAL names so the design can be reviewed. The final file is generated before authorization, which changes its bytes: the owner authorizes THAT file and ITS hash, never the hashes below.
* **Numbers are provisional.** System `0049` follows the authorized-but-unmerged 0046..0048; company `0076` follows 0067..0075, of which 0072 and 0074 are NOT authorized (the loader refuses gaps, so 0076 cannot integrate before them). Final numbers follow the owner's authorization order and are allocated in `docs/INTEGRATION-STATUS.md` at that time.

## 2. Identity of the drafts (sha256sum output, computed from the committed files)
| File | Lines | Bytes | sha256 |
|---|---|---|---|
| `docs/drafts/0049_system_licence_state.sql.draft` | @L49 | @B49 | `@H49` |
| `docs/drafts/0076_company_trial_counter.sql.draft` | @L76 | @B76 | `@H76` |

Both diffs are purely additive (new tables, functions, triggers); nothing existing is dropped, altered, disabled or seeded.

## 3. What they do (impact)
* **System `licence_state`** (single row): verified entitlement file (re-verified on every read; the row itself grants nothing), activation id, highest accepted serial, t_eff high-water, latest verified status token (only the future HSTS2 verifier may write it). Guards: serial and high-water never decrease (high-water never back to NULL), activation id never changes once set, the same serial never carries different bytes, no DELETE/TRUNCATE; shape CHECK (file and activation id together, `HLIC2.` envelope grammar, size caps).
* **System `trial_high_water`** (per company lineage): monotone n, lineage immutable, no DELETE/TRUNCATE. Raised after each counted commit and at startup (SRS 17: no cross-database atomicity; it only raises a floor).
* **Company `trial_counter`** (single row: lineage id, n, events, head hash) and **`trial_counted_event`** (append-only; UNIQUE(kind, source_id); seq, counted_at, prev_hash and hash always computed by the BEFORE INSERT trigger under the counter row lock; SHA-256 chain identical to `TrialChain.Hash`, proven byte-for-byte on PostgreSQL). Guards: n never decreases, lineage immutable, events/head move only with an appended event, no UPDATE/DELETE/TRUNCATE of events; a DEFERRED constraint trigger checks at commit that n >= events, events = number of rows and head = last hash.
* Counting statement sequence (comment at the end of the company draft): raise n to the external floor, existence check, insert, `n = n + 1 WHERE n < limit` (no row: the whole posting rolls back). `INSERT ... ON CONFLICT DO NOTHING` is deliberately NOT used (BEFORE INSERT triggers fire before the conflict check; a test proves the unsafe form fails at commit).
* No grants in the files (granted by reviewed loader code like the existing migrations, a wiring-slice task). No seed: the counter row is created by company provisioning (wiring slice).
* Forward-only: the loader refuses DROP; undoing needs a new authorized migration. Nothing in production reads or writes these tables in this slice.

## 4. Evidence (executed; see section 6 for exact commands and results)
@EVIDENCE

## 5. Residuals (stated)
A database superuser can disable triggers and rewrite rows; the chain detects a partial edit but not a consistent rewrite of the whole chain and counter; the system high-water and the protected local state file (L2) are independent floors, defeated only if all are rewritten (design 8.1). `licence_state` edits can only remove or downgrade rights because the file is re-verified with the embedded keys on every read. Detail: `docs/PHASE-4.2-L4A-NOTES.md` section 4.

## 6. Open before an authorization request
* Generate the opaque-name versions with the schema generator and the logical dictionaries; recompute hashes from those files (sha256sum).
* Add grants to the loader code (runtime role: INSERT/UPDATE on the listed columns only, no DELETE).
* Wiring slices L4b/L4c (call sites in design 7.6, provisioning of the counter row and lineage id, startup reconciliation) and their PostgreSQL integration tests in the HASM suite (registry lines under DP-02).
* Independent Opus security/accounting review of this design (requested by the lead).
