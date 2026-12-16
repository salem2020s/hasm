# Phase 4.1 ownership state (branch `claude/phase-4.1-owner`, base `origin/feature/batch-1-2-cloud` 48e77c73e)

Resumable. Owner of the phase: this agent (Cloud, security). Never touches: any Migrations dir, PermissionCatalog/PrivilegedAccess/presets, protected files. No PostgreSQL run by the author (lead runs class-exact via `scripts/test-pg/cloud-validate.sh`).

## Item table
Classes: (a) executable now, (b) blocked on an owner decision, (c) needs migration/GRANT (not authorized), (d) Codex UI, (e) Local-reserved.

| id | item | class | status | commit |
|---|---|---|---|---|
| A1 | S-2c part 2: reviewed `identity-tag --report-hash --dispositions` (report-bound, per-user recorded acceptance, administrators/emergency/flagged never tagged, whole-run refusal) | a | DONE, unit tests + PG 6 facts written (not run) | see git log |
| A2 | S-4: `identity-verify` (read-only key usage / zero-reference evidence) and `identity-retag` (user rows, CAS, idempotent, observable completion) | a | DONE, PG 6 facts written (not run) | see git log |
| A3 | L-6 (T-IDN-002 review): `ExpireDueAsync` re-reads the activation window UNDER the lock (`DeactivateCoreAsync(onlyIfWindowEnded)`) | a | DONE (existing `EmergencyAccountDatabaseTests` cover open and ended window; race itself has no seam: NOT TESTED) | see git log |
| A4 | R-5 tracker: audit (event 1358) the neutral membership/assignment refusals for the emergency account | a | NOT DONE ON PURPOSE (Low): the refusal sits inside callers' transactions (`GrantCoreAsync` is also reached from offline paths that already hold company advisory locks and, later, audit-chain locks); writing the audit through a second connection risks a self-deadlock on the stream lock and committing the caller's transaction early breaks its rollback; neither can be validated without PostgreSQL, so the lead should schedule it with a PG run (design: record the refusal after the caller's rollback, in a fresh transaction, best effort, response byte-identical) | |
| B1 | S5b recovery workflow (`mfa.recovery` consumer, `MfaRecoveryService`, `mfa-recovery-*` commands, notices) | b | BLOCKED: `OWNER-2026-12-14-PENDING-S5-SESSION-REVOKE` (DP-12; `docs/owner-requests/4.1-S5-MFA-RECOVERY-REQUEST.md`: option A widen CHECK 0..3 + guard allow entry (migration + protected MigrationGuard), B reuse Administrative with recorded deviation, C hard-delete, D none) | |
| B2 | Mechanism for an untagged ADMINISTRATOR on an upgraded installation (owner default: password reset + MFA re-enrolment; no command can reset an untagged row) | b | QUESTION below (Q-1) | |
| B3 | Owner-only recovery of rows with an invalid tag (plan S-2c part 2 tail) | b | no approved policy; Q-2 | |
| B4 | R-4: API allow-list mapping for the emergency session (which endpoints each logical code maps to) | b | needs lead/owner decision on exact endpoints (REQUESTS.md R-4) | |
| B5 | AD/Kerberos | b | deferred beyond Release 1 (D-080 (7)); no slice | |
| B6 | Retirement of old identity keys wired to the zero-reference evidence (S8 `encryption.key.retire`) | b | depends on 4.3 slice 7 / CUTOVER-ACT (open) | |
| B7 | Production rollout/tagging of a real installation | b | OD-3 named security operator appointment per installation (owner); `CUTOVER-ACT` | |
| C1 | S-2b second-factor attempt log (MfaAttemptLog) | c | needs a system migration + grant | |
| C2 | S-3 authorization-row tags (role digest, assignment, company access, cost-centre) | c | needs a system migration (columns on role tables) | |
| C3 | S5 mark-read GRANT / notice endpoints (D-597, V-40), S5 runtime INSERT grants | c | exact GRANT separate, not authorized | |
| C4 | S7 persistent DR stores, installation id, key registry, nonce store, registering `DrTokenVerifier` (R-1); `mfa-dr-reset`/`emergency-activate` stay `dr_verifier_unavailable` | c | owner-gated system migration | |
| C5 | R-2 revocation reasons `MfaRecovery`/`EmergencyEnded`, R-3 emergency window column and session flag | c | system migration | |
| C6 | S4b HTTP approval endpoints and approval permission family (OQ-1) | c | PermissionCatalog/PrivilegedAccess untouchable | |
| D1 | Inbox UI for security notices, approval/recovery UI | d | Codex | |
| E1 | none of the 4.1 paths are in the Local reservation (security: Cloud only, ROADMAP-RECONCILIATION) | e | n/a | |

## Review round 1 (record on `origin/claude/p41-review-1`, reviewed head bbd43b73): all findings fixed, see REVIEW-REQUEST-2.md
H-1, M-1, M-2, M-3, L-1..L-7 fixed in source; new open questions: **Q-3** how the rollback bound (newest valid anchor) of users who did not change since a rotation is carried to the active key before the previous key is retired (needs an owner decision; possibly a migration); **Q-4** whether a dedicated audit code for re-tagging should be allocated (none was invented; code 1340 shared).

## Review round 2 (record on `origin/claude/p41-review-2`, reviewed head ac1c29b8): M-4, L-9, L-10, L-11 fixed, see REVIEW-REQUEST-3.md
**L-8 (recorded, NOT changed, outside this slice):** `UserIntegrity.ChangeAsync` re-tags a VALID row under the active key without reading the anchor bound, so a stale once-valid row written back and then touched by a keyed change is moved to the active key below its bound. It is a PREREQUISITE of Q-3: the Q-3 resolution must cover `ChangeAsync` (bound check under the lock, or refuse retirement while any row is below its bound) before any previous key is retired. Nothing in this slice retires a key. Abort and `summary_not_audited` paths of `identity-retag` still have no seam (not tested).

## Open questions (the exact asks; none re-asked elsewhere)
* Q-1 (B2): for an installation upgraded to identity integrity whose ONLY administrator row is untagged, which recovery is approved: (i) a new offline command that resets the password and sets `EnrolmentRequired` for an UNTAGGED administrator, tagging it in the same transaction under the named operator's MFA proof, or (ii) re-running `bootstrap-admin`-style creation of a new administrator and disabling the old row? The agent did not invent either.
* Q-2 (B3): disposition policy for a row whose tag does not verify (owner-only repair command vs. disable and recreate).
* S5 session-revoke reason: see the register row `OWNER-2026-12-14-PENDING-S5-SESSION-REVOKE` (unchanged).

## Phase completion criteria (ROADMAP 4.1: MFA enforced where configured; emergency account audited; mandatory tests PostgreSQL, security and web)
| criterion | met? |
|---|---|
| S0-S3b MFA (enrolment, login, step-up, policies) | MET (merged) |
| Identity integrity S-1, S-2a, S-2d, S-2c part 1 | MET (merged) |
| Identity integrity S-2c part 2 (reviewed tag) and S-4 (retag/verify) | MET IN SOURCE on this branch, NOT independently reviewed, PG facts NOT RUN |
| Identity integrity S-2b, S-3, S-5 matrix | NOT MET (migrations, class c) |
| S4 independent approval (offline) | MET (merged); HTTP S4b NOT MET (class c) |
| S5 recovery workflow | NOT MET (B1) |
| S6 emergency account: creation/rotation/deactivation | MET IN SOURCE (merged on the line); activation and enforcement NOT MET (C4, C5, B4) |
| S7 DR procedure | verifier inert only; NOT MET (C4) |
| S8 key retire / restore.execute wiring | NOT MET (B6) |
| AD/Kerberos | deferred beyond Release 1 |
The phase is NOT complete. Stated honestly: it cannot be completed by agent work without owner decisions and migrations.

## Proposed register edits (for the lead; shared registers not edited here)
* `docs/DECISIONS.md` (routine, D-048): reviewed tagging format (`<user id> accept <reason>`, 10..200 chars, administrators never tagged by the command); retag leaves anchors under previous keys (explanation in IDENTITY-INTEGRITY-PLAN section 17).
* PostgreSQL expected-count registry (DP-02 bookkeeping, `backend.yml`, protected file, lead only): `IdentityReviewedTaggingTests` 7, `IdentityRotationTests` 7 (compiled; NOT RUN; confirm by discovery).
* INTEGRATION-STATUS 4.1 row: S-2c part 2 and S-4 built (migration-free), Q-1/Q-2 recorded.

## Verification so far (real)
* `dotnet build` Hasm.Admin and Hasm.Database.IntegrationTests: 0 errors.
* `dotnet test` Hasm.Infrastructure.Tests, filter Identity|Emergency|UpdateOpenMarkerGuard|PrivilegeRouting|ApprovalFrameworkUnit: 188 passed, 0 failed (after review round 2; includes 3 CLI wiring tests) (includes the new `IdentityDispositionsTests`, the command-classification pin D1 and the existing refusal pins).
* NOT RUN: all PostgreSQL facts, Windows, full unit suite, `tools/verify`.

## Next concrete action
No class (a) item is left except A4 (deferred, see above). Lead: run `IdentityReviewedTaggingTests` (5) and `IdentityRotationTests` (3) class-exact, launch the independent Opus review of REVIEW-REQUEST-1.md; on resume fix findings, then A4 if a PG run is available.
