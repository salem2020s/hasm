# Phase 4.2 L4a: app-side licence state, enforcement contract and Trial counter logic (inert)

Status 2026-12-11. Branch `feature/4.2-l4a-local` from `origin/feature/4.2-integrated` @ `211af1c3`. Design: `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` (D-566, D-569) sections 3, 4.3, 7. **INERT**: nothing is registered, constructed or called by any host, endpoint or existing service (pinned by wiring and reflection scans); no endpoint; no migration loaded; **activation stays blocked under D-569**. No Azure, no production key, no network.

## 1. Layout (`src/backend/Hasm.Infrastructure/Licensing/State/`, namespace `Hasm.Infrastructure.Licensing.State`)
| File | Content |
|---|---|
| `LicenceStateModel.cs` | `TrustedBuild` (product, edition, deployment, major, majorGaDate: signed release metadata, never input), `AppEditionCatalogue` (app-side mirror of `EditionCatalogue`, Release 1 = `standard`; convergence pinned by `tests/licensing/.../L4aDraftSchemaTests`), `LicenceStateKind`, `GatedFeatures` (SRS 15 Trial deny list), `LicenceLimits`, `UsageSnapshot`, `LicenceSnapshot`, `PersistedLicenceState` (monotone `RaiseHighWater`/`Advance`), ports `ILicenceStateStore` and `IInstallationBinding`, `SubscriptionTermDefaults` (30/60/30/30) |
| `LicenceStateService.cs` | `LicenceStateDerivation` (pure state/capability/limits), `LicenceStateService` (holds the verified state; import; 60 s cache) |
| `LicenceEnforcement.cs` | `LicensedOperation` (closed set), `LicenceEnforcementPolicy` (pure), `ILicenceEnforcementGate` + `LicenceEnforcementGate` (test-only seam) |
| `TrialCounter.cs` | `TrialCountingRules` (D-215 classification), `TrialChain` (tamper evidence), `TrialEffectiveCount`, `TrialCounterModel` (in-memory mirror of the draft SQL statement sequence) |

Draft SQL (NOT authorized, never loaded): `docs/drafts/0049_system_licence_state.sql.draft`, `docs/drafts/0076_company_trial_counter.sql.draft`; package `docs/PHASE-4.2-L4A-MIGRATION-AUTHORIZATION-PACKAGE.md`.

## 2. Rules as implemented
* **Verified state.** The service stores the file, never a verdict: every evaluation (at most every 60 s, design 3.3) re-runs the L1 `EntitlementEvaluator` with the expectation built ONLY from `TrustedBuild` (product, deployment), `AppEditionCatalogue.ExpectedEdition(TrustedBuild)` (an uncatalogued build edition expects `""` and every file is refused `license_expectation_invalid`), the installation binding (id, key thumbprint), the stored activation id, the stored highest serial (anti-downgrade) and the stored t_eff high-water. Then design 4.3 step 3: `IInstallationBinding.ProvesPossessionOf(entitlement.installationKey)`; failure = Trial `license_wrong_installation`.
* **Capability.** `LicenceStateDerivation.Derive`: Trial basis -> `TrialActive` / `TrialLimitReached` (counter >= 100 or inconsistent evidence) / `UnlicensedOverLimit` (any usage above a D-036 limit: read-only, nothing hidden). Perpetual -> Full only when the evaluator says Full AND the build rule says entitled, otherwise `PerpetualVersionNotEntitled` read-only (never Trial). Subscription -> re-derived from `SubscriptionStateMachine.CapabilityOf(state)` AND the evaluator's capability; any disagreement is read-only. Inconsistent combinations (basis vs. payload model, missing state) are Trial. Perpetual: no expiry, no network, clock-independent (tested 20 years forward and 5 years back).
* **Limits.** Trial: 1 company, 2 enabled users, 1 branch, 1 warehouse, 100 counted transactions, no gated feature (designers, multi_currency, cheques, company_aggregation). Licensed: companies = signed `maxCompanies`; named seats limit enabled users; concurrent seats do not limit users (sessions are L4b); branches/warehouses/counter not limited by the licence.
* **Persistence (monotone).** High-water only rises (also on every evaluation, S-1); highest serial only rises; the activation id never changes once set (release/transfer is a later authorized flow); the same serial with different bytes is refused (`license_downgraded`). Refused imports never change stored state. Store or binding failures fail closed (Trial, read-only when over Trial limits) and are not cached. `VerifiedToken` is never set in this slice (HSTS2 verification is not implemented).
* **Read-only contract.** `LicenceEnforcementPolicy.Decide(state, usage, request)`: always allowed in every state: sign-in, read, report, export, backup, verified restore of own backup, draft save, licence screens (3.3 [M]). In a read-only state every other class is refused `license_read_only`: postings (corrections included), approvals, master-data writes (Q-4 recommendation), business-data writes, settings, new companies/users/branches/warehouses. Unknown operation values and inconsistent snapshots are refused. The seam (`LicenceEnforcementGate`) never throws: on failure it allows only the always-allowed classes.
* **Trial counting (D-215, R-2..R-4).** Counts: a business transaction at its first posting through ANY channel (UI, API, import, recurring run, system channel); opening data unless ALL of: opening-data adapter, opening-balance document type, dated on the company opening date, no counted transaction yet, first batch of its entity type; a "correction" that names no target, names itself or a malformed target; an unknown nature. Does not count: system-generated entries, master-data imports, cancellations (no refund), genuine corrections that name the corrected event. Corrections are allowed at the limit and never lower the count.
* **Counter.** Key = (kind, source id); a commercial chain uses its root id (delivery + invoice = 1). Statement mirror: (1) raise n to the external floor, (2) existence check then insert (NOT `ON CONFLICT DO NOTHING`, see 4), (3) `n = n + 1 WHERE n < limit`, no row -> the whole posting rolls back. Licensed installations keep counting with no limit. Effective count = max(company n, recount, system high-water, local state file).

## 3. Deviations from / precisions of the architecture text (for the reviewer and the architect)
* **7.6 floor arithmetic (correction).** The design's "effective count = max(...)" alone would let a restored old database (n = 40, high-water 90) post 60 more before its own n passes 90. Implemented: the floor is written INTO the company counter inside the counting transaction (`n = GREATEST(n, floor)`), so counting continues from 90. Tested (pure and on PostgreSQL).
* **7.6 counter statement (correction).** The design's `INSERT ... ON CONFLICT DO NOTHING` is unsafe with a BEFORE INSERT chain trigger (PostgreSQL fires BEFORE INSERT row triggers before the conflict check). Replaced by an existence check under the counter row lock taken by statement (1); the UNIQUE constraint stays as the backstop. A PostgreSQL test proves the unsafe form is refused at commit.
* **D-215 vs. the lead brief on reversals.** D-215: "a separate, user-originated posted reversal or adjustment counts if it is itself an independent business transaction". Implemented reading (Q-7, already listed for the owner): a correction/reversal that names an already posted event is not independent and never counts; an independent adjustment is its own kind (`stock_adjustment`) and counts; a "correction" with no target counts. No conflict as long as the owner confirms Q-7.
* **Draft save in read-only.** The brief says "no business-data writes"; design 3.3 [M] and SRS 19.6 rule 6 keep draft save allowed (drafts are never lost). Implemented as allowed; the reviewer should confirm.
* **Over-limit licensed installation.** A valid licence with usage above its own limits (for example a downgrade to fewer companies) only refuses new creations; it does not become read-only (the design is silent; read-only would hold data hostage).
* **Subscription defaults** 30/60/30/30 are catalogue defaults for the central plan; the product never substitutes them for signed values (S-6). Nothing consumes them yet (plan catalogue = L7).

## 4. Residual limitations (honest)
* Inert: no host constructs the service, no endpoint, no existing write path calls the gate; nothing is enforced in production by this slice. L4b/L4c wiring, the status endpoint (7.7) and the call sites (7.6) are later slices and need the migrations authorized.
* The draft SQL uses LOGICAL names; the authorized migration must be generated with opaque D-029 names (new bytes, new hash). Numbers 0049/0076 are provisional.
* Tamper evidence is unkeyed: a database superuser can disable triggers and rewrite the whole chain and counter consistently; the system-database high-water and the protected local state file (L2) bound that only if they are not rewritten too. A full machine wipe plus restore of an old company backup with a fresh Trial resets the floors (design 8.1). A DB superuser can also edit `licence_state` (the signed file is still re-verified, so this can only DOWNGRADE: remove the licence, lower the high-water, i.e. extend a subscription by clock rollback; the local state file is the second floor).
* `UsageSnapshot` is supplied by the caller; wrong usage numbers produce wrong limit decisions. The counter itself (database) is the atomic authority for the 100 limit; the policy check is only an early refusal.
* The installation binding's proof of possession is an interface; the L2 adapters are not wired to it. Windows adapters stay NOT VERIFIED (L2-WIN-VERIFY).
* HSTS2 status-token verification does not exist; subscriptions are evaluated from the entitlement's own timers only (no token -> checkAfter = issuedAt + verifyIntervalDays).
* Seat leases (7.2), feature call sites (7.4), deployment Server vs Standalone enforcement (7.3) are not in this slice.
* Single-process cache: the 60 s cache is per service instance; several backend processes on one database each re-verify independently (correct, slightly more work).

## 5. Tests (executed; see the authorization package for the PostgreSQL evidence)
`tests/unit/Hasm.Infrastructure.Tests/LicenceStateTests.cs` (pure: catalogue, derivation tables, service with in-memory store/fake binding/manual clock, monotone persistence, enforcement matrix, gate seam, classification, counter model incl. 400 parallel postings, floors, chain tamper cases, pinned chain encoding, wiring/reflection scans) and the existing licensing scans in `EntitlementVerifierTests` (folder allow-list extended to the `State` folder, nothing weakened). `tests/licensing/Hasm.Licensing.Service.Tests/L4aDraftSchemaTests.cs`: edition catalogue convergence (pure) and three PostgreSQL tests applying both drafts to a throwaway database of the disposable 5433 cluster.

## 6. Mutation results (own mutations; each applied alone to the working tree, `LicenceStateTests` rerun, then reverted; script output kept outside the repository)
| # | Mutation | Result (killing test) |
|---|---|---|
| M1 | perpetual Full ignores the build rule | KILLED (`Perpetual_capability_is_full_only_when_...`) |
| M2 | Trial over-limit already at 100 | KILLED (`Trial_limits_...`, `Trial_state_follows_...`) |
| M3 | read-only check removed from the policy | SURVIVED: EQUIVALENT (the consistency check also refuses every ReadOnly snapshot; M3b removes both) |
| M3b | read-only check removed AND read-only treated as consistent | KILLED (`Read_only_states_allow_...`) |
| M4 | master-data write always allowed | KILLED (`Read_only_states_allow_...`, `The_always_allowed_set_...`) |
| M5 | a self-targeting correction not counted | KILLED (`Classification_follows_d215_...`) |
| M6 | opening exclusion ignores an earlier counted transaction | KILLED (`Opening_data_is_excluded_only_when_...`) |
| M7 | external floor ignored | KILLED (`A_floor_from_a_restore_...`) |
| M8 | limit off by one (101 allowed) | KILLED (`Retries_corrections_...`, `Exactly_one_hundred_...`) |
| M9 | same serial with different bytes accepted | KILLED (`Refused_imports_never_change_stored_state`) |
| M10 | import skips proof of possession | KILLED (`A_copied_file_without_the_installation_key_...`) |
| M11 | edition taken from the build without the catalogue | KILLED (`An_uncatalogued_build_edition_...`) |
| M12 | cache trusts a backwards clock | KILLED (`The_cache_lasts_at_most_sixty_seconds_...`) |
| M13 | chain accepts n below the event count | KILLED (`The_chain_detects_...`) |
| M14 | gated feature allowed for Trial | KILLED (`Feature_gating_...`) |
| M15 | high-water can go back | KILLED (`Persisted_state_only_moves_forward`) |
| M16 | imported business transaction not counted | KILLED (`A_commercial_chain_counts_once_and_imports_count`, `Classification_...`) |
| M17 | store failure cached | KILLED (`Store_and_binding_failures_...`) |
| M18 | subscription capability trusted from the evaluator without the state | KILLED (`Subscription_capability_depends_only_on_the_state_...`) |
