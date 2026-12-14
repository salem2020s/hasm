# Runbook: independent approvals of privileged identity and access changes (Phase 4.1 S8, operator text)

Status 2026-12-12. Describes EXISTING behaviour only (framework of Phase 4.1 S4, access changes of audit 5.2 SA-01/SA-03, D-574, emergency flag D-575). Nothing here is new software. Not yet wired, and so NOT covered by this runbook: `encryption.key.retire`, `restore.execute` (waits for Phase 4.3 slice 7 and the CUTOVER-ACT owner decision), `mfa.recovery`, `emergency.*`, `dr.keys.change`, `update.apply` (their slices). A request for such an operation is refused `operation_not_wired`.

## 1. What needs an approval

A change is performed by an EXECUTOR (a company administrator working through the API or the offline tool) and must be authorised by an Approved request filed and approved by TWO DIFFERENT identity administrators:

| Change | Needs approval when |
|---|---|
| Offline grants (`Hasm.Admin grant-company-admin`, `grant-fiscal-approver`, `grant-journal-approver`, `grant-import-approver`, `grant-cash-account-manager`, `grant-cash-account-sensitive-viewer`) | always (the very first Company Administrator of a company is the one-time initial provisioning, D-536) |
| API role creation, role permission replacement, membership, role assignment | the change is privileged (`PrivilegedAccess`, D-096): a role created with a privileged permission; a replacement that ADDS a privileged permission; assignment of a privileged role; a membership that revives a still-unrevoked privileged assignment. Ordinary changes and narrowing are direct |
| API MFA-policy change | a downgrade (weaker kind, or a covered role removed). A raise is direct |

## 2. Prerequisites

* Two identity administrators, each active, with an enrolled authenticator (TOTP) and different people. Neither may be the emergency account (D-105, D-575: refused `emergency_account_refused`, also when only the stored flag says so). A single-administrator installation first needs the second administrator (`bootstrap-second-admin`).
* The key ring is configured (`Hasm__Encryption__KeyDirectory`, `Hasm__Encryption__ActiveKeyId`, `Hasm__Audit__*`); otherwise the tool exits 3 and changes nothing.
* After an update, `Hasm.Admin grant-system-runtime` must have been run, otherwise the API cannot consume approvals and refuses privileged changes (fail closed).

## 3. Filing a request (administrator A)

The operator names the identity administrator and supplies that person's current TOTP code in `HASM_OPERATOR_MFA_CODE` or at the hidden prompt, never as an argument.

* Offline role grant: `Hasm.Admin approval-request <login> <company-id> --role <company-admin|fiscal-approver|journal-approver|import-approver|cash-account-manager|cash-account-sensitive-viewer> --operator <admin-A-login>`
* API access change: `Hasm.Admin approval-request-access <role-create|role-permissions|membership|role-assignment|mfa-policy-downgrade> <company-id> --executor <login> [kind options] --operator <admin-A-login>` (options per kind: `docs/security/SA-01-03-APPROVED-ACCESS-CHANGES.md`, `AccessApprovalRequestSpec`).

The tool prints the request id. The request is signed, audited, bound to the exact change (company, executor, target, role or permission-set hash, scope, or for the MFA policy the starting revision and the new policy), and expires after 72 hours.

## 4. Approving (administrator B, a DIFFERENT person)

An approver never approves blind (audit 5.2 review H-1):

1. `Hasm.Admin approval-show <request-id>` prints the request: company, requester and executor logins, kind, role names, target user login, scope, every privileged permission bound by the request, MFA policy before and after, expiry and the payload SHA-256. It is read-only, needs no second factor and never changes state. A row that fails the integrity check is marked and the command exits 1.
2. Compare the CONTENT (people, company, role, permissions, MFA roles), not only the hash: a hash or a ready-made `--confirm-hash` command from the requester proves nothing. Compare what is shown with what the requester told you out of band. If anything differs (a different user, role, company or permission), do not approve; ask the requester to cancel and file again.
3. `Hasm.Admin approval-approve <request-id> --operator <admin-B-login>` prints the same view, then asks you to re-type the payload hash (the full SHA-256 or its first 16 or more hex characters). Non-interactively pass `--confirm-hash <hash>`; without it, and without a terminal, the tool exits with Usage and changes nothing. A missing or wrong hash is refused before your authenticator code is requested. Then enter B's own TOTP code.
4. Refusals (nothing is changed): `approval_not_found`; `approval_integrity_failed` (the stored row fails its MAC check; do not act on it, escalate); `approval_not_pending` (already decided); `confirmation_hash_mismatch` (the typed hash differs from the shown payload hash); `confirmed_hash_mismatch` (the stored hash changed between showing and approving; start again from step 1); the requester (`self_approval`), the grant target (`approver_is_target`), a person who is not an eligible administrator (`approver_not_eligible`), a stale second factor (`mfa_not_fresh`), a request expired or from before a restore (`not_pending`, `expired`, `epoch_mismatch`). Approving is a decision once; a rejected or cancelled request is closed for good. The executor named in the request, not B, then performs the change through the API.

Details and limits: `docs/security/SA-01-03-APPROVED-ACCESS-CHANGES.md`.

## 5. Consuming it (the executor)

* Offline grant: `Hasm.Admin grant-<role> <login> <company-id> --approval <request-id>`.
* API: send the same change with `approvalRequestId` in the body (`POST /api/v1/access/roles`, `PUT /api/v1/access/roles/{id}/permissions`, `POST /api/v1/access/members`, `POST /api/v1/access/assignments`, `PUT /api/v1/access/mfa-policy`). The shipped clients cannot send the field yet (known limitation, see the SA-01-03 note): use the API directly until the UI item lands.

Consumption happens INSIDE the change's own transaction: single use, so a replay is refused `already_executed`; two concurrent executions produce exactly one change; if the change itself fails (for example `role_name_taken`, a stale MFA-policy revision) everything is rolled back and the approval stays usable until it expires. The executor may not be the approver (`executor_is_approver`) or the target (`executor_is_target`); an approver who holds a role may not approve its widening (`approver_is_beneficiary`).

## 6. Failure modes

| Seen | Meaning | Action |
|---|---|---|
| `approval_required` (API, 403) / exit 9 (tool) | No `approvalRequestId` / `--approval` was supplied for a privileged change. Nothing was changed | File and approve (sections 3 and 4), then repeat with the id |
| `approval_unavailable` | The server has no approval framework configured or reachable. FAIL CLOSED: every privileged change is refused | Fix the configuration (section 2) and `grant-system-runtime`; never work around it |
| `approval_not_found`, `not_approved`, `expired`, `already_executed` | Wrong id, still pending or rejected, older than 72 h, or already used | File a new request; a used or expired one is never revived |
| `payload_mismatch` | The change is not exactly the approved one (another target, role, company, executor, permission set, or a policy revision that has moved on) | Re-file for the exact change. The original stays Approved and unconsumed |
| `approval_integrity_failed`, `approval_key_unavailable`, `approver_no_longer_eligible` | The stored row or its signing key does not verify, or the approver lost eligibility before execution | Treat as a security event: audit-verify, check the key ring, never edit the row; re-file |
| `epoch_mismatch` | The request predates a restore: every Pending and Approved request is expired by a restore | Re-file after the restore |
| exit 3 | Key ring or settings unusable; nothing changed | Section 2 |

A refused attempt writes no `executed` event and leaves the target data unchanged; the audit stream carries ids and codes only, no secret.

## 7. Emergency flag (D-575)

The emergency account can neither file, approve nor be consumed as an approver. The flag is covered by the user-row MAC; a flag set or cleared outside the keyed writer is detected at login, session lookup and MFA, and the approval framework refuses a VERIFIED emergency account whatever the session claims. Do not clear or set the flag by SQL; the keyed S6 commands do not ship yet.

## 8. Keys and rotation

The approval MAC is a domain of the audit key ring and keeps verifying after a rotation while the old key file stays; a removed key makes older requests fail closed (`approval_key_unavailable`). Rotate by adding a key and switching the active id; never delete an old key while requests, backups or records name it. Procedure: `docs/RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md`. After a restore the restore procedure must record the restore epoch (`ApprovalService.RecordRestoreEpochAsync`, `docs/PHASE-4.1-S4-PLAN.md`); wiring it to `restore.execute` is Phase 4.3 slice 7.

## 9. Regression coverage

`AccessChangeApprovalTests`, `AccessApprovalRegressionTests`, `ApprovalFrameworkTests`, `ApprovalAdminToolTests`, `AccessChangeApprovalsTests`, `ApprovalFrameworkUnitTests`, `EmergencyFlagIntegrityTests` (PostgreSQL ones run only on the isolated 5433 cluster).

## 10. The emergency account (Phase 4.1 S6b; D-080 (4), D-575)

THE one emergency account is for disaster-recovery ACCESS only. It is never an approver, never an administrator, holds no role and has the fixed allow-list of `EmergencyAccessPolicy` as its CEILING (system status, audit verification and anchoring, running and verifying a backup, reading user state); the list is code and pinned by a test. HONEST LIMIT: no endpoint enforces the list yet (REQUESTS.md R-4). An Active emergency account that signs in can reach the ordinary authenticated-only routes (change password, MFA step-up, company list, session company) and its own user-scoped self-service routes (`/api/v1/me/preferences`, `/api/v1/me/notes`, `/api/v1/me/security-notices`, `/api/v1/me/inbox/companies`), and no company or administrative route: it can never be made a company member or hold a role or assignment (refused in the access layer), cannot approve or request, and its state cannot be changed through the user-state API (`emergency_account_protected`, audited as event 1358, shown to the caller as not found). All commands run on the host with the administrative tool; there is no API path.

**State today (NOT VERIFIED on a live installation; source and tests only).** `emergency-create`, `emergency-rotate` and `emergency-deactivate` work with the approval framework; `emergency-activate` and the token form of create and rotate REFUSE with `dr_verifier_unavailable` (audited) until the owner-gated persistent DR stores exist (docs/evidence/idn-002/REQUESTS.md R-1), so the account cannot be opened by any path: the only way to Active is the Q-only activation, and the user-state API and store refuse the account. The window end is recorded in the audit stream but not enforced at login (R-3), and no emergency-login alert exists yet (R-7).

1. **Create** (once per installation): `emergency-approval-request create <login> --operator <admin>` (MFA code from `HASM_OPERATOR_MFA_CODE` or the prompt), a DIFFERENT administrator runs `approval-show` then `approval-approve`, then `emergency-create <login> --approval <id>`. The tool prints the generated password to STDOUT (custodian A) and the authenticator secret to STDERR (custodian B): redirect the two streams to two separate sealed media, never to a log, ticket or screen share. Both are shown once and never stored in plaintext. A second account is refused (`emergency_exists`).
2. **Activate** (Q only): the custodians issue a DR token for `emergency.activate` bound to the account; `emergency-activate --minutes N --reason "..." --token <file>` (1 to 120 minutes, no extension, a further window is a further audited action). The account additionally needs custody material sealed in the CURRENT restore epoch: after ANY system restore it refuses `rotation_required` until step 4.
3. **Deactivate**: `emergency-deactivate` (operator on the host) or `emergency-deactivate --expired` (acts only on an ended window; NOTHING schedules it yet: until R-7 is built run it from the host scheduler every minute while a window may be open). The account returns to Disabled, EVERY session is revoked and the password and authenticator secret are rotated; the NEW material is printed exactly as in step 1 and must be sealed. Run it after every use.
4. **Rotate** (after use of the old material or after a restore): `emergency-approval-request rotate --operator <admin>`, approval by a different administrator, `emergency-rotate --approval <id>` (only while Disabled).
5. **Alerts and audit**: every create, activation, deactivation, rotation and refusal writes a system-stream event (1354 to 1358); create, activate, deactivate and rotate also write an administrator-audience security notice (codes 8, 6, 9, 10) AFTER the audit commit. If the tool prints `WARNING: the in-app alert could not be written`, the audit event IS committed; raise the alert manually and investigate the notice table.
6. **Drill** on a disposable database: create, rotate, deactivate; with a test verifier (never real custody keys) activate; verify with `audit-verify` and `identity-audit-report` (the emergency row must reconcile: the report reads events 1354 to 1356).

## 11. DR reset of one user's second factor (Phase 4.1 S7b; D-080 (5))

For when no second administrator exists. `mfa-dr-reset <login> --token <file>`: the token is a DR custodian-quorum token (operation `mfa.dr.reset`, bound to the installation and to that one user, at most 24 hours, signatures of at least two of the three registered ECDSA P-256 keys, low-S, nonce used once; format in docs/PHASE-4.1.md S7 design note). On success the user becomes `EnrolmentRequired`, every authenticator secret and session is revoked, and a one-time enrolment code is printed ONCE for the custodians to hand to the verified person; the tool grants no login and never disables MFA. The emergency account, a disabled user, an unverifiable row and a user with nothing to reset are refused. Every attempt is audited (1359 executed, 1360 refused) with signer key ids, the cause and the operator OS account, never the token or the code.

**State today:** the command REFUSES `dr_verifier_unavailable` (exit 1, audited): the persistent installation id, key registry and nonce store need an owner-authorized system migration (REQUESTS.md R-1), so no verifier is registered. Rehearsal and Windows verification of the verifier (S7 review L-8) are required before activation.
