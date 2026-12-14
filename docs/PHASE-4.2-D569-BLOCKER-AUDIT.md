# D-569 licensing activation blocker: source-level audit (CP-7a, 2026-12-14)

Scope: pre-assignment audit of `src/backend/Hasm.Infrastructure/Licensing/*`, `src/licensing/*` and their tests at `origin/main` 8a7f5373, against D-569 (design correction: payload-hash allow-list; activation blocker until every High and Medium finding of the L1, L2, L3a reviews is resolved and an independent exact-head security re-review of the integrated licensing code is recorded). INERT: nothing here activates, issues or generates anything. Findings come from the review records (`docs/review-records/4.2-S1-licence-verifier-review.md`, `4.2-L3A-licensing-service-review.md`; on branches `docs/review-4.2-hsts2-2` and `docs/review-42-l4a`: `4.2-L1-HSTS2-L6-review(-2).md`, `4.2-L4A-security-review.md`) and were re-checked in source and tests.

## Result
No High or Medium finding is open in code. Every remaining item is a Low, an activation condition, or owner-reserved (migration SQL, protected CI, key custody, commercial answers). Implementing further code milestones would invent scope, so this package stops after the audit (as the assignment directs when most milestones are owner-reserved).

## Finding status
| Review | Finding | Status | Evidence (source / test) |
|---|---|---|---|
| L1 round 2 | HIGH forgeable (activationId, serial) allow-list | CLOSED (D-569) | payload SHA-256 allow-list, first import refused: `EntitlementVerifier.cs`; tests `EntitlementVerifierTests.Compromised_key_accepts_only_the_exact_allow_listed_payload_and_never_on_first_import` (line 114), `VectorTests.cs:58-62`, `CryptoAndCodeTests.cs:184`, service `KeyStore.cs:35` (`AllowListAsync`, from `entitlement_issue.payload_sha256`, `ActivationService.cs:240`) |
| S1 review M1-M5 | five Medium | CLOSED (integrated, D-569 point 3) | notes `PHASE-4.2-L1-NOTES.md` |
| L2 review M1-M7, L8-L14 | Medium and Low | CLOSED in code; Windows path NOT VERIFIED | `PHASE-4.2-L2-NOTES.md`; tracker row L2-WIN-VERIFY OPEN (needs a native Windows run) |
| L3a review (cb7e3d73) | Medium (divergent implementations etc.) | CLOSED by convergence slice (notes section 9, 10) | `PHASE-4.2-L3A-NOTES.md` |
| HSTS2 review 1 | M1 unbounded server time, M2 unknown status | CLOSED (D-580) | `StatusTokenVerifier.cs`, `StatusTokenTests` (40/40 per review 2) |
| HSTS2 review 2 | N1 token series creep (Low) | CLOSED as wording: D-580 item 2 states "bounds EACH token, NOT the series" | `docs/DECISIONS.md` D-580 |
| HSTS2 review 2 | N2 architecture 3 t_eff note (Low) | CLOSED: architecture line 42 states the +1 h bound | `PHASE-4.2-LICENSING-ARCHITECTURE.md:42`; the activation client slice must still map `status_token_not_yet_valid` to "check the system clock" (L6, not built) |
| HSTS2 review 2 | N3 unused `Statuses` array (Low) | CLOSED: no occurrence remains | grep over `Licensing/` |
| L4a review | M1, M2, M3, M5, L1-L3, L5, L7, L9, L10 | CLOSED (round 2 approve) | `PHASE-4.2-L4A-NOTES.md` sections 8, 9 |
| L4a review | M4 licensed over limit | DECIDED D-595 (option A); inert logic in `Gate/OverLimitSelection.cs`; wiring = L4b | NEEDS item 2 below |
| L4a review | L4 per-lineage floor | inert logic in `Gate/TrialFloorReconciler.cs`; activation condition | |
| L4a review | L6 correction genuineness | activation condition (L4c architecture test of call sites) | `CountedActionGate.cs` catalogue |
| L4a review | L8 | SRS wording of the restore clause is a recorded design reading (notes L10) | |

Local evidence of this audit: Release build of `Hasm.Infrastructure.Tests` 0 errors; licensing-related unit tests 248 passed, 0 failed (EntitlementVerifier, GoldenVector, LicenceState, StatusToken, CountedActionGate, TrialFloorReconciler, InstallationIdentity, enforcement, trial counter).

## Blocker table (what keeps D-569 open)
| # | Blocker | Owner-reserved / type | Next action |
|---|---|---|---|
| B1 | Independent exact-head security re-review of the integrated licensing code (L1, L2, L3a, HSTS2, L4a, L4b/L4c Gate) | review gate (Opus), not owner | lead schedules after this audit; L4b/L4c has NO independent review record yet ("independent review pending", `PHASE-4.2-L4B-NOTES.md`) |
| B2 | Review records are not on `main` (HSTS2 and L4a records sit on `docs/review-4.2-hsts2-2`, `docs/review-42-l4a`) | docs integration | fold the records into a docs PR so the re-review has them |
| B3 | Migrations: Trial counter (0049/0076 drafts), L4b registry/selection tables, local floor file (`docs/evidence/lw-m2/phase-4.2/MIGRATION-REQUEST-1.md`), licensing service schema 0001 | owner exact-SQL authorization (PHASE-4.2 Q3) | owner request documents already exist; opaque-name generated files and grants (runtime role must not own tables) still to be drafted by Cloud |
| B4 | Protected CI for the licensing service tests | protected change | `docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md` (prepared, not applied) |
| B5 | Key custody and hosting (OD-7), production key generation, customer issuance | owner | untouched |
| B6 | L3a tracked items: two-person approvers are caller-supplied strings (verified principals needed); service issues `serial` as int32 (`ActivationService.cs:229`, schema `serial integer`, a 64-bit change needs SQL) | design + schema | owner/Cloud with B3 |
| B7 | L4b/L4c wiring (counter call in every posting transaction, status endpoint, `Hasm.Api/Program.cs`), seat leases, activation flows (L6), offline proof `HACTREQ1` | out of this package's reserved files; activation blocked | later slices |
| B8 | NEEDS 2: behaviour of option A before any company selection exists (currently fail closed, none writable); free re-selection vs cooldown | owner/lead question | recorded once |
| B9 | L2-WIN-VERIFY native Windows verification of CNG/TPM/DACL/DPAPI; real Windows and PostgreSQL service tests | NOT VERIFIED here | target-platform validation (`docs/PRE-MERGE-TARGET-VALIDATION.md`) |

## Not done by this package
No code change, no migration, no SQL, no protected file, no PostgreSQL test and therefore no registry change. Licensing activation stays OFF and fail-closed.
