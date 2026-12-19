# Requests for the lead / owner (T-IDN-002, T-IDN-003)

Nothing here is applied. Each item names what is blocked and what stays fail-closed meanwhile.

## R-1 DR persistent stores (owner-gated system migration; blocks registering `DrTokenVerifier`)
`UnavailableDrTokenVerifier` stays the only verifier: `EmergencyAccountService`, `DrResetService` and `FirstGrantService` all construct it in their only public constructor.
Needed (from docs/PHASE-4.1.md S7 design note): `dr_installation(installation_id)`, `dr_key(key_id, spki, custodian_ref, registered_at, retired_at)` (changed only by a `dr.keys.change` token signed by the old threshold), `dr_used_nonce(nonce PK, expires_at, consumed_at, operation, signer_key_ids)` (insert-on-conflict-do-nothing, never purged or purged after expiry + 24 h + skew, monotonic high-water mark), `restore_epoch` link. Then `PersistentDrKeyRegistry`, `PersistentDrNonceStore` and ONE reviewed composition point; the wiring-scan test must be updated in that PR by name. Until then emergency-activate, mfa-dr-reset and the token form of emergency-create/rotate refuse `dr_verifier_unavailable` (audited).
Also needed with R-1: the installation id generation at install, the key-registration command with signed custody statements, and the Windows run of the verifier tests (L-8 of the S7 review).

## R-2 Session revocation reasons (system migration; Opus review)
`session.revoked_reason` has CHECK BETWEEN 0 AND 2 (system 0003). The plan names `EmergencyEnded` (M5) and `MfaRecovery`. Source uses `Administrative` for both and records the cause in the audit event. A forward migration widening the CHECK (proposed number: the S5 session-revoke row, system 0051) is needed for the exact reasons.

## R-3 Emergency window and session flag (system migration; blocks time-limited ENFORCEMENT at login)
There is no column for the activation window end or the session emergency flag. Source: the window end is written to the (MAC-chained) audit event; `emergency-deactivate --expired` closes an ended window; a session of the emergency account is identified by its user row (flag verified through `UserRow.TrustedEmergency`). NOT enforced at login or in session lifetime. Proposal: `emergency_active_until timestamptz NULL` on the user table covered by the user tag (extend `UserRow` input, same append-only-when-set trick as D-575), a login/session check, and `sessions.is_emergency` copied at issue. Until activation is possible at all (R-1) the account cannot be opened, so Not reachable today: the only way to Active is the Q-only activation (fail-closed, R-1); the user-state API and `IdentityStore.SetStateAsync` now refuse any change of a flagged row (`EmergencyAccountProtected`, audited 1358).

## R-4 API enforcement of the allow-list (CORRECTED)
`EmergencyAccessPolicy` is a pinned ceiling, NOT an enforced limit: no endpoint maps these codes. An Active emergency account that signs in reaches every authenticated-only route (change-password, MFA step-up, `/api/v1/companies`, `/api/v1/session/company`) and no company or admin route (no membership, no role, no administrator flag). Mapping each logical code to an endpoint policy and rejecting every other route for an emergency session needs a lead/owner decision on the exact endpoints (Opus security review). Until then the account must stay unopenable (R-1).

## R-5 Emergency-account guards in the access layer (DONE in source, review H-1)
`ActiveMemberExistsSql`, `GrantCoreAsync` and the offline delegation lookup exclude any row carrying the flag (raw column, so a tampered flag is refused too); `IdentityStore.SetStateAsync` returns `EmergencyAccountProtected` for any change of a flagged row and audits it (1358). Membership and assignment refusals are neutral (`user_not_found`/`member_not_found`) and NOT separately audited (tracker: audit them in slice S6c, owner/lead to assign). PostgreSQL facts compiled, NOT RUN.

## R-6 PostgreSQL tests
Class `EmergencyAccountDatabaseTests` (ONE class, it also holds the DR reset facts): exactly 12 `[PostgresFact]` facts, compiled, NOT RUN: `scripts/test-pg/cloud-validate.sh` accepts only origin/main commits (or the lead's --trusted-ref). The lead runs them class-exact after review and adds the expected-count registry line (DP-02 bookkeeping).

## R-7 Spec gaps of docs/PHASE-4.1.md sections 8 and 9 (tracker rows; review M-2)
* (a) Alert on EVERY emergency-account login attempt (success or failure) and the emergency flag on every audit event of the session: needs a hook in `AuthService` login (verified flag) and R-3; slice S6c, owner/lead to assign.
* (b) Automatic expiry: nothing schedules `ExpireDueAsync`; `emergency-deactivate --expired` is manual (host scheduler every minute in the interim); real enforcement is R-3 (window checked at login).
* (c) DONE in source: the nonce now reaches events 1354/1355/1357/1359 through `DrTokenVerdict.Nonce`. NOT done: counting and throttling failed DR attempts (needs a persistent counter: R-1 stores, slice S7c).
* L-3: the token for `emergency.create` is not bound to the login (no field in the format) and for `emergency.activate` not to minutes or reason; bounded by one account and the 120-minute cap. Binding needs a token format change, scheduled with R-1.
* L-6: `ExpireDueAsync` reads the Active window outside the lock; a race can only close a newly opened window early (fail-safe). Re-read under the lock in S6c.
