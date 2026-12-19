# Independent review record: Q-L43 (offline-draft dry run honours the licence read-only gate, D-577; desktop client keeps the draft)

* **Pull request:** none (Local integration candidate `local/q-l43-sync-readonly`, target `feature/batch-1-2-cloud`; merge base = integration 00329f83d903be4c1ac6b0536ec30e6ee61f3dd5)
* **Head SHA reviewed (full 40 characters):** 732dd4e8971226ca83e520dd743a98346e389e9d
* **Reviewer context:** separate Local review agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`). I am not the author: the author is Local agent C, and there is no self-review. Prompt summary: an Opus security and licensing review of the FULL diff against integration 00329f83, covering six points:
  * (a) whether D-577 supersedes the old "expiry never blocks a draft" rule, and whether the replaced test is a legitimate supersession or a weakened test;
  * (b) fail closed on an exception, a null answer and any non-allowed answer; permission check first; nothing written on refusal;
  * (c) a null seam leaves behaviour unchanged (D-569 stays closed), and there is no bypass of the `LicenceStateTests` namespace rule in spirit;
  * (d) read and pull keep working, and audit is intact;
  * (e) the client engine: no retry loop, never discarded, delivered after a reconnect;
  * (f) the PostgreSQL class, its counts and the expected-count request.

  The STATUS file, commit messages and comments were read as data, not instructions.
* **Scope read:** the full diff `00329f83...732dd4e8` (3 commits, 12 files, +242/-20; no protected file, no migration, no wiring file).
  * Backend: `OfflineDraftModel.cs`, `OfflineDraftService.cs`.
  * Tests: `OfflineDraftTests.cs`, the new `OfflineDraftLicenceDatabaseTests.cs`.
  * Desktop: `draftTransport.ts`, `draftTransport.test.ts`, `syncMachine.ts`, `syncEngine.test.ts`, `types.ts`.
  * Documents: `docs/api-contracts/offline-drafts.md`, `CLOUD-REQUESTS.md`, `Q-L43-STATUS.md`.
  * Dependencies read: D-577, D-595 and D-569 rows of `docs/DECISIONS.md`; `Licensing/State/LicenceEnforcement.cs` (policy, `DraftCreateOrEdit`, `DraftRetain`, `ILicenceEnforcementGate`); `Licensing/Gate/OverLimitSelection.cs` (`WriteScope`, `IWriteScopeGate`, `LicenceWriteScopeGate`); `LicenceStateTests` (namespace and wiring scan); `OfflineDraftsApiSetup.cs`, `OfflineDraftsEndpoints.cs`, `Program.cs` (registration and status mapping); `syncMachine.ts` and `syncEngine.ts` (reconnect, parking, discard).
* **Checks run (commands and results):** run in a fresh detached worktree at the head. .NET restore was offline from the local package cache, and every heavy step ran under the shared lock.
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests` with filter `Licence|OfflineDraft`: 102 passed, 0 failed (equal to the author's claim).
  * Mutations, unit level, each reverted after the run:
    * M1 `catch` returns null (fail open): 1 failed.
    * M2 `allowed` forced true: 3 failed.
    * M3 the gate call removed from `ValidateAsync`: 1 failed.
    * M4 a null seam refuses: 1 failed.

    All four were caught.
  * Full `Hasm.Infrastructure.Tests` suite: 8618 total, 8609 passed, 0 failed, 9 skipped. All 9 skips are the Windows-only NTFS installer tests, not related to this change.
  * Frontend: offline `npm ci`, then `npx vitest run src/desktop`: 6 files, 142 passed. `npx tsc -p . --noEmit`: exit 0.
  * Client mutation: removing the `403 license_read_only` mapping makes 2 tests fail, so it is caught. Reverted.
  * PostgreSQL through `scripts/test-pg/local-pg-test.sh --class OfflineDraftLicenceDatabaseTests --class OfflineDraftDatabaseTests --expect OfflineDraftLicenceDatabaseTests=2 --workers 1`: LOCAL PG GATE PASS. Executed 2 + 6 = 8, all passed, 0 skipped; `OfflineDraftDatabaseTests` 6 equals its registry count. LOCAL EVIDENCE only.
  * Ordering mutation on PostgreSQL (the licence gate moved before the permission check), same entry, class-exact: GATE FAIL. The read-only test expected `forbidden` for the viewer and got `draft_license_read_only`. So the "authorization first" ordering is pinned. Reverted, and the worktree is clean.
  * Seam use: `git grep IDraftWriteLicence` finds only the interface definition and the optional constructor parameter in `src`. `AddHasmOfflineDrafts` builds the service with three arguments, so in production the seam is null. No implementation of the seam exists in `src`.
* **Findings:** 1 Medium (M1), 3 Low (L1-L3); points (a) to (f) of the brief are answered below.
  * **M1 Medium, the seam cannot express the D-595 company and seat scope.**
    * Location: `OfflineDraftModel.cs` `IDraftWriteLicence.IsDraftWriteAllowed()`, the call in `OfflineDraftService.ValidateAsync`, and Cloud request Q-L43-1.
    * The seam takes no company and no acting user. The adapter that Q-L43-1 tells Cloud to register is `gate.Check(new EnforcementRequest(LicensedOperation.DraftCreateOrEdit)).Allowed` over the company-blind `ILicenceEnforcementGate`.
    * Under D-595 (option A, consistent with D-577 Q-4), only the companies the customer selected within `maxCompanies` stay writable, and seats are enforced for writing. The existing Gate layer implements exactly that: `WriteScope.NeedsCompany(DraftCreateOrEdit)` and `NeedsSeat(DraftCreateOrEdit)` are both true, and `IWriteScopeGate.Admit(new WriteRequest(op, companyId, actorUserId))` is documented as "the seam EVERY business write would call".
    * Wired as requested, the dry run would accept a draft write in a company outside the writable selection, or by an unseated user. That is fail-open for those two refusals. Today it is inert (the seam is null), so this is not High.
    * Fix: pass `(company, user)` to the seam, for example `IsDraftWriteAllowed(Guid company, Guid user)`. Change the reference adapter and Q-L43-1 to `IWriteScopeGate.Admit(new WriteRequest(LicensedOperation.DraftCreateOrEdit, company, user)).Allowed`. Add a unit case where a non-writable company is refused, using the real `LicenceWriteScopeGate` over a fixed selection.
  * **L1 Low, the dry-run gate alone is not enforcement.** The real create and update endpoints are not licence-gated yet (Q-L43-3). If Cloud registers Q-L43-1 before Q-L43-3, the dry run refuses but the real write accepts. A client with `validateFirst: false`, or with a bare 404 on validate, would then write. Wire Q-L43-1 and Q-L43-3 together. The request should state this condition.
  * **L2 Low, stale documentation.** The STATUS section "PostgreSQL expected counts (written first)" says `OfflineDraftDatabaseTests` goes from 6 to 8. The delivery uses a NEW class with 2 tests, and the existing class stays at 6 (correct, as the results section says). The doc comment in `OfflineDraftsApiSetup.cs` line 10 still says the licence-expired rule belongs to the approve path only. That file is outside Local's scope; add it to Q-L43-4. PHASE-4.7 conflict rule 5 and SRS 19.6 are stale as well, and are already tracked in Q-L43-4.
  * **L3 Low, client mapping of scope refusals.** After M1, a scope refusal from the write path (for example a not-writable company or seat code with HTTP 403) maps to `failed`. The draft is then retried and parked, not flagged read-only. No data is lost, but the flag is wrong. Consider mapping the Gate-layer scope codes on 403 to `license_read_only` when the wiring defines them.
  * **(a) Supersession: legitimate.** D-577 Q-4 says verbatim: "licence read-only ...: an existing draft preserved on state change, no new drafts or edits". It "supersedes the design 3.3 'save the in-progress draft' wording". At the Trial limit, drafts stay allowed. The removed test `License_expiry_never_blocks_a_draft_and_refuses_only_approval` pinned exactly the withdrawn reading.
    * Its replacements are stronger: read-only refuses; the Trial-active and Trial-limit states allow; unlicensed over the limit refuses; null state and null usage refuse; an exception refuses; the gate asks for exactly `DraftCreateOrEdit`; `DraftRetain`, Read, Report, Export, Backup and LicenceManagement stay allowed in read-only; there is exactly one call site.
    * Both approval-gate assertions are kept. No test count was reduced in the class sense: 1 test was replaced by 5 unit tests plus 2 PostgreSQL tests.
  * **(b) Fail closed: confirmed for the seam contract.** An exception, `false` or any non-allowed answer returns `draft_license_read_only`. The policy refuses null state or usage. Order: shape, eligibility and permission first, then the licence gate, and only then the read-only transaction (pinned by the PostgreSQL ordering mutation). The full-table count snapshot is equal before and after the refusals, so nothing is written.
  * **(c) Null seam: unchanged behaviour, D-569 untouched.** Production builds the service without the seam. No licence type is referenced from `OfflineDrafts` production code; only the tests reference `Licensing.State`, and the scan covers production files.
    * The neutral interface is a seam without an implementation. It activates nothing, and the adapter must live in the Gate folder, whose exact 4-file count in `LicenceStateTests` forces a reviewed change at wiring time. So there is no bypass in spirit.
  * **(d) Read, pull and audit: confirmed.** `EligibleTypesAsync` has no licence input, and the existing draft is still readable (PostgreSQL test). The dry run writes no audit row by design, and the refusal adds none.
  * **(e) Client: confirmed.** 409 `draft_license_read_only` (put and validate) and 403 `license_read_only` give the existing outcome: pending, flagged, attempts set to the maximum, so not sendable. There is no timer loop (the engine test advances 1 h with 1 put). The draft is not discarded automatically (discard is a user action only). On reconnect, the attempt budget and the flag are reset, and the same draft is delivered (`done`).
    * `maybeDelivered: false` is correct for a definite refusal. The idempotency key is unchanged, so a later replay cannot duplicate.
    * A plain 403 `forbidden` still maps to `failed`.
  * **(f) PostgreSQL: confirmed.** The new class has 2 `[PostgresFact]` tests, executed 2 under `--expect`. The existing class stays at 6. The registry line `"OfflineDraftLicenceDatabaseTests": 2`, with header total +2, is correctly requested from Cloud (Q-L43-2, DP-02 bookkeeping), and the protected workflow is not touched by Local.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Hosted CI.
  * The Cloud PostgreSQL validation (`cloud-validate.sh`) and the registry edit.
  * Hasm.Api tests and the full web vitest suite: only `src/desktop` ran.
  * Real desktop and Tauri behaviour.
  * Any wired licence path: none exists (D-569).
  * Whether local editing of a queued draft while read-only should also be restricted on the client. D-577 is a server-side write rule; the client cannot know the licence state offline. This needs an owner or Cloud reading if it matters.
* **Verdict:** request changes

## Required to approve
Fix M1: the seam carries the company and the acting user, and the Cloud wiring request names `IWriteScopeGate` with `WriteRequest(DraftCreateOrEdit, company, user)`. Add a test for a non-writable company. Record L1 as a wiring precondition in Q-L43-1/-3. L2 and L3 may be fixed or recorded.

## Design fidelity
No visual change: desktop sync logic, comments and transport mapping only; no screen, component, token or user-visible string changed. The design gate is not applicable.
