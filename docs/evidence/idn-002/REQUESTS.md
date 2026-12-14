# Requests for the lead / owner (T-IDN-002, T-IDN-003)

Nothing here is applied. Each item names what is blocked and what stays fail-closed meanwhile.

## R-1 DR persistent stores (owner-gated system migration; blocks registering `DrTokenVerifier`)
`UnavailableDrTokenVerifier` stays the only verifier: `EmergencyAccountService`, `DrResetService` and `FirstGrantService` all construct it in their only public constructor.
Needed (from docs/PHASE-4.1.md S7 design note): `dr_installation(installation_id)`, `dr_key(key_id, spki, custodian_ref, registered_at, retired_at)` (changed only by a `dr.keys.change` token signed by the old threshold), `dr_used_nonce(nonce PK, expires_at, consumed_at, operation, signer_key_ids)` (insert-on-conflict-do-nothing, never purged or purged after expiry + 24 h + skew, monotonic high-water mark), `restore_epoch` link. Then `PersistentDrKeyRegistry`, `PersistentDrNonceStore` and ONE reviewed composition point; the wiring-scan test must be updated in that PR by name. Until then emergency-activate, mfa-dr-reset and the token form of emergency-create/rotate refuse `dr_verifier_unavailable` (audited).
Also needed with R-1: the installation id generation at install, the key-registration command with signed custody statements, and the Windows run of the verifier tests (L-8 of the S7 review).

## R-2 Session revocation reasons (system migration; Opus review)
`session.revoked_reason` has CHECK BETWEEN 0 AND 2 (system 0003). The plan names `EmergencyEnded` (M5) and `MfaRecovery`. Source uses `Administrative` for both and records the cause in the audit event. A forward migration widening the CHECK (proposed number: the S5 session-revoke row, system 0051) is needed for the exact reasons.

## R-3 Emergency window and session flag (system migration; blocks time-limited ENFORCEMENT at login)
There is no column for the activation window end or the session emergency flag. Source: the window end is written to the (MAC-chained) audit event; `emergency-deactivate --expired` closes an ended window; a session of the emergency account is identified by its user row (flag verified through `UserRow.TrustedEmergency`). NOT enforced at login or in session lifetime. Proposal: `emergency_active_until timestamptz NULL` on the user table covered by the user tag (extend `UserRow` input, same append-only-when-set trick as D-575), a login/session check, and `sessions.is_emergency` copied at issue. Until activation is possible at all (R-1) the account cannot be opened, so this is not reachable today.

## R-4 API enforcement of the allow-list
`EmergencyAccessPolicy` is the ceiling, pinned by tests; no endpoint maps these permission codes yet, and the emergency account holds no role, membership or administrator flag, so it has no API reach. Mapping each logical code to an existing endpoint policy and rejecting any other route for an emergency session needs an owner/lead decision on the exact endpoints (Opus security review).

## R-5 Emergency-account guards in the access layer
`AccessService` role assignment/membership for the emergency user should refuse (never widen). Not changed here (ops module shared with other tracks); add in the next access-layer slice with a test.

## R-6 PostgreSQL tests
The PostgreSQL tests written for this branch (`EmergencyAccountDatabaseTests`, `DrResetDatabaseTests`) were compiled but NOT run: `scripts/test-pg/cloud-validate.sh` accepts only commits on a fetched origin/main (or the lead's --trusted-ref). The lead must run them with `--trusted-ref` after an independent review, class-exact, and add the expected-count registry lines (DP-02 bookkeeping).
