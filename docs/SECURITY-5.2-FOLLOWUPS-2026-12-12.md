# Audit 5.2 independent review: follow-ups M-1, M-2, M-3, L-1 to L-3 (2026-12-12)

Source: `docs/review-records/5.2-security-review-2026-12-12.md` (branch `docs/review-5.2-security`). H-1 is fixed in this branch (`approval-show`, hash-confirmed `approval-approve`). The items below TIGHTEN access policy; M-1 to M-3 change who may do what, so they are NOT implemented here and need an owner decision (D-048: they are not routine). Until decided, behaviour is unchanged and the residual risk is as stated in the review.

## M-1 Widening approval does not bind the holder set (TOCTOU between approval and execution)
Gap: the role-permissions payload binds role id and new set, not who holds the role. A role approved for widening while it has no holders can be assigned (directly, ordinary role) to others before the approved widening executes; they then hold a privileged permission no approval named.
Options: (A) bind a hash of the unrevoked assignment set of the role in the payload and refuse execution when it changed (strongest; a payload kind change, so a re-filing is needed when holders change); (B) at execution refuse when any assignment was created after the request was filed (cheaper, no payload change, same effect for the attack); (C) accept and document.
RECOMMENDATION: B now (service-only change, no migration, no payload change), A later if holder-set display in `approval-show` is wanted. Owner decision needed because legitimate widening of a role that gains a holder during the approval window now requires a re-filing.

## M-2 User reactivation revives privileged company assignments without approval
Gap: disabling keeps assignments; re-activating a non-identity-administrator user restores them with no approval (only identity-administrator reactivation is routed).
Options: (A) route reactivation through an approval when the user would regain a privileged effective grant in any company (bound to user and company set); (B) revoke assignments on disable (data-destructive, breaks the "disable is reversible" product behaviour); (C) accept and document.
RECOMMENDATION: A. Same approval kind family as the membership revival of D-574. Owner decision needed (changes who may re-enable a user).

## M-3 MFA "roles" policy downgrade by role substitution
Gap: the roles policy covers role ids, so a covered user can be moved to an equivalent uncovered role (new role with the same permissions) without the downgrade approval. Privileged roles stay MFA-mandatory (D-096); only ordinary-role users are affected.
Options: (A) coverage by permission set (a role whose permissions are equal to or a subset of a covered role inherits coverage); (B) treat an assignment revocation or role change that leaves a covered user uncovered as a downgrade (approval); (C) record the limitation.
RECOMMENDATION: A for new roles is the most robust but changes MFA semantics for existing companies; B is narrower. Recommend C now with an explicit owner acceptance, B as the follow-up slice. Owner decision needed.

## L-1 Company-stream access events do not name the consumed request id
Options: add `approval: <request id>` to the event details (no schema change). RECOMMENDATION: implement (pure traceability, no policy change, routine); to be done with the next access-service change to avoid touching the audit detail format twice.

## L-2 Requester not re-checked at claim
Options: re-check requester eligibility at claim (refuse a requester who is disabled or lost the identity-administrator flag), or document why not. RECOMMENDATION: re-check (consistent with the approver re-check; a stricter refusal, so owner-visible: an approved request of a since-demoted requester stops executing). Low; bundle with L-1.

## L-3 Alias accounts (one person, two accounts)
Executor != approver is checked per account. Identity-administrator accounts cannot be created through the API. RECOMMENDATION: record as a residual limitation in `docs/security/SA-01-03-APPROVED-ACCESS-CHANGES.md` (organisational control: one person, one account) and accept; no technical fix is available without an identity-proofing concept.
