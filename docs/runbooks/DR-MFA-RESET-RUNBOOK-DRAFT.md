# DRAFT runbook: disaster-recovery reset of one user's second factor (`mfa-dr-reset`)

Status: DRAFT (T-IDN-003, Phase 4.1 S7b). NOT operational: the command refuses every token today (`dr_verifier_unavailable`). Custodian identities, key ceremony and storage are a deployment decision of the owner. Trust-on-first-use bootstrap is NOT activated (needs an independently reviewed bootstrap threat model and explicit owner acceptance). No SQL or migration is authorized by this document.

## 1. When to use
Only when the target user cannot use normal MFA recovery (no authenticator, no recovery codes, no eligible independent approver). Never for the emergency account. Every use is audited.

## 2. Preconditions (all must hold; otherwise the tool refuses and changes nothing)
1. Persistent S7 stores exist and are authorized: installation id, DR key registry, used-nonce store, restore epoch (migration REQUEST only: `docs/evidence/idn-002/REQUESTS.md` R-1; SQL not written, owner exact-hash authorization needed).
2. The composition gate (`DrVerifierComposition.GateEnabled`) has been switched on by a reviewed source change after an independent security review.
3. At least 2 of the registered custodians (ECDSA P-256, threshold 2 of 3) are available.

## 3. Procedure (target state)
1. Verify the requesting person out of band (identity check recorded by the operator).
2. Read the installation id and latest restore epoch from the registry (read-only).
3. Two custodians each sign the same canonical payload (`operation` = `mfa.dr.reset`, `targetKind` = `user`, the target user id, a fresh 16..64 byte random nonce, lifetime at most 24 hours, a reason of 1..500 characters) offline; the token is one line `HDR1.<payload>.<keyId>:<sig>.<keyId>:<sig>`.
4. On the server host run `Hasm.Admin mfa-dr-reset <login> --token <file>`; the token file is bounded and never printed.
5. The tool prints a one-time enrolment code once; hand it to the verified person out of band. All sessions of the user are revoked; the user must enrol a new authenticator.
6. Delete the token file. A used nonce can never be reused; a refused token does not burn its nonce.

## 4. Refusal codes
`dr_verifier_unavailable` (stores or gate absent), `dr_token_malformed`, `dr_token_threshold_not_met`, `dr_token_duplicate_signer`, `dr_token_unknown_key`, `dr_token_signature_invalid`, `dr_token_wrong_operation`, `dr_token_wrong_installation`, `dr_token_wrong_target`, `dr_token_wrong_restore_epoch`, `dr_token_before_restore_epoch`, `dr_token_not_yet_valid`, `dr_token_expired`, `dr_token_replayed`, `dr_token_operation_not_allowed`, `dr_token_window_invalid`, `dr_token_key_invalid`, `dr_token_verification_error`.

Note: registered keys have no per-key validity window; revoking a key means removing it through the approved `dr.keys.change`.

## 5. After a database restore
The restore epoch advances; tokens issued before it are refused. Custodians must issue new tokens.

## 6. Open items (owner / deployment)
Custodian names and key ceremony; key storage and rotation (`dr.keys.change` needs approval); registry file versus table; schema (migration request R-1).
