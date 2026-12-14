# D-569 licensing activation blocker: source-level audit (CP-7a, 2026-12-14)

Scope: pre-assignment audit of `src/backend/Hasm.Infrastructure/Licensing/*`, `src/licensing/*` and their tests at `origin/main` 8a7f5373, against D-569 (design correction: payload-hash allow-list; activation blocker until every High and Medium finding of the L1, L2, L3a reviews is resolved and an independent exact-head security re-review of the integrated licensing code is recorded). INERT: nothing here activates, issues or generates anything. Findings come from the review records (`docs/review-records/4.2-S1-licence-verifier-review.md`, `4.2-L3A-licensing-service-review.md`; on branches `docs/review-4.2-hsts2-2` and `docs/review-42-l4a`: `4.2-L1-HSTS2-L6-review(-2).md`, `4.2-L4A-security-review.md`) and were re-checked in source and tests.

## CORRECTION (2026-12-14, after the Opus exact-head re-review at main 8a7f5373, `docs/review-records/licensing-exact-head-review.md` on `origin/docs/review-licensing-eh`)
The first version of this audit claimed that no High or Medium finding was open in code. That was WRONG: the review found two Mediums, N1 (a stored parsed HSTS2 token was not re-verified, so a hand-edited licence-state row could turn an expired subscription back to Full) and N2 (D-595 option A was enforced only for counted postings, not for every write class), plus Lows L1 to L6. D-569 stays an activation blocker. Fixes on branch `claude/pkg-lic`:

| Finding | Status | Where |
|---|---|---|
| N1 Medium | FIXED in code (inert): the persisted state holds the exact signed string (`PersistedLicenceState.SignedStatusToken`), `LicenceStateService` re-verifies it on every evaluation and import (`StoredToken`, `EvaluateWithStoredToken`); a failing token is absent; regression tests `A_hand_edited_stored_token_cannot_turn_an_expired_subscription_back_to_full` (ReadOnly before and after the edit, genuine signed token still honoured) and the compromised-key case; L4A notes and the authorization package claims corrected. The persistence COLUMN needs the owner's exact-SQL authorization (owner request note in the package, no SQL written) | `State/LicenceStateModel.cs`, `State/LicenceStateService.cs` |
| N2 Medium | FIXED in code (inert, unwired): `WriteScope`, `WriteRequest`, `IWriteScopeGate`, `LicenceWriteScopeGate` apply company selection and seat to every write class; nothing selected stays fail closed (owner question B8 unchanged); counted gate reuses the same rule | `Gate/OverLimitSelection.cs`, `Gate/CountedActionGate.cs` |
| L1 Low (M7) | FIXED: null snapshot refuses every counted action | `LicenceCountedActionGateTests` |
| L2 Low (M15) | NOT CHANGED here: already implemented as F5 on the open branches `claude/ct4-batchd-lows` / `claude/batch-int-1` (same files `Gate/TrialFloorReconciler.cs`); editing them here would conflict; close with those PRs | |
| L3 Low | FIXED (seam design): `CountedActionDecision.TrialLimit` is taken from the snapshot the decision used; a state that turned read-only between the two reads is refused; the call site must pass `TrialLimit` to the counter and never its own limit (wiring condition) | `Gate/CountedActionGate.cs` |
| L4 Low | BACKLOG, activation condition: the compromised-key allow-list and reserved fingerprints are caller-supplied sets; the SIGNED allow-list (architecture 4.5) must be compiled into the trusted build or verified before use; no distribution mechanism exists (owner/key-custody dependent, OD-7) ADDED (T-LIC-001, D-636, inert, unwired): `Licensing/SignedAllowList.cs` verifies a SIGNED list. Wiring conditions: only the verified verdict feeds `EntitlementVerifier`; the highest accepted serial per compromised key id is persisted (needs SQL authorization) and passed as `minSerial`; distribution and key custody (OD-7) and an HSAL1 producer in `src/licensing` against the golden vector are still open; a duplicate-SPKI-across-ids key-set validation for both verifiers is a recommended follow-up (review L-4, pre-existing in `EntitlementVerifier`) | |
| L5 Low | BACKLOG (= B6): int32 serial, a 64-bit change needs SQL | |
| L6 Low | DOCUMENTED: a forward clock fault (local or issuer) raises the persisted high-water permanently; availability only; support procedure = re-issue with timers beyond the raised t_eff | |
| Two-person approvers | BACKLOG (= B6): approvers are caller-supplied strings until verified principals exist | |

## Result (original text, superseded by the correction above)
~~No High or Medium finding is open in code.~~ The remaining items below are Lows, activation conditions, or owner-reserved (migration SQL, protected CI, key custody, commercial answers).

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

Local evidence of this audit: Release build of `Hasm.Infrastructure.Tests` 0 errors; licensing-related unit tests 248 passed, 0 failed at the time of the ORIGINAL audit (before the code changes of this branch; current counts: see the closing section) (EntitlementVerifier, GoldenVector, LicenceState, StatusToken, CountedActionGate, TrialFloorReconciler, InstallationIdentity, enforcement, trial counter).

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
The ORIGINAL audit commit changed no code. This branch afterwards changed licensing code and tests (N1, N2, L1, L3, delta D3 to D5; all inert, unwired). No migration, no SQL, no protected file, no PostgreSQL test and therefore no registry change. Licensing activation stays OFF and fail-closed.

## Delta review follow-ups (D1 to D5, review record d6b1018a on `origin/docs/review-licensing-delta`)
* D1: residual stated in the L4A notes and the authorization package: "absent" is the entitlement-only state, not the most restrictive; an editor of the licence-state row can delete a genuine suspended/cancelled token or replay an older genuine good token, bounded by that token's own signed window. A once-seen restrictive token is kept only by the database guard of draft 0049 (needs the owner's SQL authorization); no code was added for it (it would need SQL).
* D2: the owner request note now reuses draft 0049's `status_token` / `status_token_issued_at` (no `status_token_signed`); the issued-at is derived by the store adapter from the signed server time.
* D3: the compromised-key token test signs the entitlement with key A and the token with key B (marked compromised later); mutation "compromised key accepted for tokens" fails it.
* D4: `LicenceWriteScopeGate` now takes ONE read `(snapshot, usage)` and decides policy, Trial limit and scope on it (test counts exactly one read); read-only is refused by the policy on that snapshot.
* D5: tests for CreateBranch, CreateWarehouse and CreateOrEnableUser. Wiring questions for the owner or the wiring slice: W-2 CreateBranch/CreateWarehouse are company-scoped (confirm). W-3 CreateOrEnableUser is company-scoped and fails with `license_scope_invalid` without a company id; a system-level user needs the call site to decide its scope. W-4 RestoreOwnBackup stays always allowed and unscoped (design reading, L10), so a non-selected company's own backup can be restored; confirm against D-595 at wiring.
* Test counts at closing (E3 of `docs/review-records/licensing-delta2-review.md`, recorded in the lows-cleanup): at the delta-2 head `f6cdd271` the reviewer measured the licensing filter (`StatusToken|CountedActionGate|LicenceState|Entitlement|Enforcement|GoldenVector|TrialFloor|InstallationIdentity|TrialCounter`) 284 passed, 0 failed, 0 skipped, and `Hasm.Infrastructure.Tests` as a whole 5431 passed, 0 failed, 0 skipped; on the batch-2 integration plus the lows-cleanup (this branch) the whole project is 5902 passed, 0 failed, 0 skipped (the E1 test now also counts the reads after an allowed scoped write).
