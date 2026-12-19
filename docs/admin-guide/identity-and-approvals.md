# Identity administrators, role grants and independent approvals (administrator guide, DRAFT)

Arabic version: [identity-and-approvals.ar.md](identity-and-approvals.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every command, option, exit code and message below was read in `src/backend/Hasm.Admin/Program.cs` (cited as `Program.cs:<line>`). Nothing here was run against a real server. **NOT VERIFIED:** the whole flow on a real installation with real authenticator apps. Full synopses are in [cli-reference.md](cli-reference.md) and are not repeated. No human review of the Arabic text is claimed. No secret, code, key or real person appears in this guide; every login and id below is a placeholder.

## 1. Principles stated by the source
- The password of the first administrator is never accepted on the command line: use `HASM_BOOTSTRAP_ADMIN_PASSWORD` or the hidden prompt (twice). If input is redirected and the variable is empty the command stops with exit 2 (`Program.cs:600-617`).
- A second factor code is never an argument: `HASM_OPERATOR_MFA_CODE` (named-administrator commands), `HASM_BOOTSTRAP_OPERATOR_MFA_CODE` (second administrator), or a hidden prompt; with redirected input and no variable the command stops with exit 2 (`Program.cs:679-685`, `:737-742`, `:766-771`).
- These commands need the encryption key ring (`Hasm__Encryption__KeyDirectory` and `Hasm__Encryption__ActiveKeyId`); without it they stop with "Nothing was changed." and exit 3 (`Program.cs:629`, `:677`, `:733`).
- A request is created and approved by two DIFFERENT MFA-verified identity administrators; the framework refuses the requester, the target and a non-eligible person (`Program.cs:25`, `:30`).
- Every refusal prints "nothing was changed"; the emergency, second-administrator and DR commands also audit the refusal.

## 2. The first and the second identity administrator
1. **First administrator:** `Hasm.Admin bootstrap-admin <login> [display name]`. Needs the encryption key ring and creates the administrator with an integrity tag. Exit 0 and `Initial identity administrator created (id ...)`; exit 5 if an identity administrator already exists; exit 2 for a weak password (the minimum length is printed) (`Program.cs:600-647`).
2. **Second administrator (offline, ONCE per installation):** `Hasm.Admin bootstrap-second-admin <target-login> --operator <first-administrator-login>`. Only while exactly one identity administrator exists. The first administrator proves their second factor in `HASM_BOOTSTRAP_OPERATOR_MFA_CODE` or the hidden prompt. The new administrator gets a one-time enrolment code, shown only then (valid for the period the tool prints) and must enrol an authenticator before approving anything. Exit 9 when the one-time bootstrap is already consumed, an event exists, or there is not exactly one administrator; other refusals exit 1 and are audited (`Program.cs:26`, `:763-792`).

## 3. Independent approvals for privileged role grants
1. **File the request** as a named administrator: `Hasm.Admin approval-request <login> <company-id> --role <key> --operator <administrator-login>` with `--role` one of `company-admin`, `fiscal-approver`, `journal-approver`, `import-approver`, `cash-account-manager`, `cash-account-sensitive-viewer` (`Program.cs:144`, `:233`). It prints `Approval request <id> filed (role grant <key>)` and what to do next (`Program.cs:718-727`). Exit 1 if no user has that login; exit 9 if the framework refuses.
2. **Review it:** `Hasm.Admin approval-show <request-id>` is READ-ONLY, needs no second factor, prints the request with its payload hash; exit 0, or 1 when the request is not found or fails its integrity check (`Program.cs:29`, `:654-664`).
3. **Approve it** as a DIFFERENT administrator: `Hasm.Admin approval-approve <request-id> --operator <administrator-login> [--confirm-hash <hash or prefix of at least 16 hex characters>]`. The tool shows the request first and requires the payload hash to be re-typed (or `--confirm-hash`; without it and with redirected input the command stops with exit 2). A mismatch is refused (`confirmation_hash_mismatch`, exit 9); a request that is not pending is refused (`approval_not_pending`, exit 9). On success: `Approval request <id> approved; run the grant command with --approval <id>.` (`Program.cs:30`, `:654-678`, `:728-731`).
4. **Execute the grant** with the id (section 4).

## 4. Offline grants and revocations of company roles
- `grant-company-admin <login> <company-id>` WITHOUT `--approval` is the initial provisioning of a company: allowed once, only for a company with no Company Administrator history and no consumed permanent marker. Afterwards it refuses with exit 9 and only `--approval <request-id>` works. A company that does not exist or is not Ready is exit 1 (`Program.cs:24`, `:793-834`).
- `grant-fiscal-approver`, `grant-journal-approver`, `grant-import-approver`, `grant-cash-account-manager`, `grant-cash-account-sensitive-viewer` need `--approval <request-id>`; without it the command refuses with exit 9 (`Program.cs:25`, `:968`). The approval is consumed in the grant's own transaction. A user already holding the role: "nothing changed", exit 0 and the approval is not consumed.
- `grant-commercial-document-closer <login> <company-id>` is NOT privileged and needs no approval (`Program.cs:41`, `:967`).
- Revocations: `revoke-fiscal-approver`, `revoke-journal-approver`, `revoke-import-approver`, `revoke-cash-account-manager`, `revoke-cash-account-sensitive-viewer`, `revoke-commercial-document-closer` take an OPTIONAL `--approval <id>`, needed only when the revocation removes the user's coverage by the company MFA policy; then the command prints which request kind to file (`approval-request-access mfa-coverage-offline-removal <company-id> --user <login> --role <role-id> --operator <administrator-login>`) and exits 9 (`Program.cs:1016-1018`, `:177`).
- The user must already be an active member of the company: membership is never created by these commands (exit 1, `Program.cs:1019-1021`).

## 5. Approval of privileged access changes made through the API
`Hasm.Admin approval-request-access <kind> <company-id> --executor <login> [kind options] --operator <administrator-login>` files a request for a privileged access change; kinds: `role-create`, `role-permissions`, `membership`, `role-assignment`, `mfa-policy-downgrade`, `mfa-coverage-removal`, `mfa-coverage-membership-removal`, `mfa-coverage-offline-removal`, `user-reactivation`. `user-reactivation` takes the USER login instead of a company id and `--companies <id,id,...>`; `mfa-coverage-offline-removal` takes `--user` and `--role` and NO `--executor`. After a DIFFERENT administrator approves it (section 3), the named executor performs exactly that change through the API with `approvalRequestId`; for the offline kind you run the matching `revoke-*-approver` command with `--approval` (`Program.cs:28`, `:696-717`). The kind options are parsed by `AccessApprovalRequestSpec`, whose exact option names are NOT DESCRIBED here.

## 6. Emergency account and DR commands
- **Request:** `emergency-approval-request create <login> --operator <administrator-login>` or `emergency-approval-request rotate --operator <administrator-login>`; a DIFFERENT administrator approves it with `approval-approve` (`Program.cs:32`, `:854-887`).
- **Create:** `emergency-create <login> (--approval <request-id> | --token <file>)` creates THE one emergency account: Disabled, never an administrator. The generated password goes to STDOUT ("CUSTODIAN A") and the authenticator secret to STDERR ("CUSTODIAN B") so the two custodians receive them on separate channels; both are shown once, never stored in plaintext (`Program.cs:33`, `:938-944`).
- **Rotate:** `emergency-rotate (--approval <request-id> | --token <file>)` re-seals the credentials of the Disabled account; required after use and after any system restore (`Program.cs:36`).
- **Deactivate:** `emergency-deactivate [--expired]` disables the account, revokes every session and rotates the credentials (new material printed once). `--expired` acts only when the window ended, otherwise "No emergency window is due; nothing was changed." (`Program.cs:35`, `:926-929`).
- **Gated, always refused today:** `emergency-activate --minutes <1-120> --reason <text> --token <file>`, `mfa-dr-reset <login> --token <file>` and `grant-first-approver <login> <company-id> --token <file>` need a DR custodian-quorum token. They REFUSE (`dr_verifier_unavailable`; exit 1; audited) until the owner-gated persistent stores exist. The documentation of what they would do is NOT a claim that they work (`Program.cs:34`, `:37`, `:31`, `:835-853`, `:911`).
- A token file is read bounded and never printed; a missing or oversize file is refused with exit 1 (`Program.cs:897-900`, `:842`).

## 7. Identity integrity commands
- `identity-audit-report [--out <file> [--overwrite]]` and `identity-verify` are READ-ONLY ([audit-and-retention.md](audit-and-retention.md) section 6).
- `identity-tag --report-hash <64-hex> --dispositions <absolute file> --operator <login>` tags only users listed in the reviewed report; the dispositions file holds `user-id accept reason`, one per line (usage text, `Program.cs:233`). A bare `identity-tag` is refused with the instruction to run `identity-audit-report`, review it, then tag; administrators and emergency rows are not tagged; exit 0 on success, 1 on refusal (`Program.cs:541-548`, `:1087-1093`).
- `identity-retag --operator <login>` re-signs user rows from a previously accepted key to the active key; the tool tells you to set the `IdentityPreviousKeyIds` setting of the encryption section first if none is configured; exit 0 only when COMPLETED, otherwise 1 (`Program.cs:1079-1086`).

## 8. Step-to-source checklist
| # | Step | Command | Source |
|---|---|---|---|
| 1 | First administrator | `bootstrap-admin <login> [display name]` | `Program.cs:141`, `:600-647` |
| 2 | Second administrator | `bootstrap-second-admin <target-login> --operator <login>` | `Program.cs:142`, `:763-792` |
| 3 | File role-grant request | `approval-request <login> <company-id> --role <key> --operator <login>` | `Program.cs:144-145`, `:718-727` |
| 4 | File access-change request | `approval-request-access <kind> ...` | `Program.cs:146`, `:696-717` |
| 5 | Show request | `approval-show <request-id>` | `Program.cs:149`, `:654-664` |
| 6 | Approve request | `approval-approve <request-id> --operator <login> [--confirm-hash <h>]` | `Program.cs:148`, `:654-678`, `:728-731` |
| 7 | Company admin (initial or approved) | `grant-company-admin <login> <company-id> [--approval <id>]` | `Program.cs:163-165`, `:793-834` |
| 8 | Privileged role grants | `grant-fiscal-approver` etc. with `--approval <id>` | `Program.cs:163-165`, `:950-1026` |
| 9 | Non-privileged closer | `grant-commercial-document-closer <login> <company-id>` | `Program.cs:175-178`, `:967` |
| 10 | Revoke roles | `revoke-*-approver ... [--approval <id>]` | `Program.cs:175-178`, `:1002-1018` |
| 11 | Emergency request, create, rotate, deactivate | `emergency-approval-request`, `emergency-create`, `emergency-rotate`, `emergency-deactivate` | `Program.cs:167-172`, `:854-949` |
| 12 | DR-gated (refuse today) | `emergency-activate`, `mfa-dr-reset`, `grant-first-approver` | `Program.cs:170`, `:173-174`, `:835-853`, `:907-912` |
| 13 | Identity integrity | `identity-audit-report`, `identity-tag`, `identity-verify`, `identity-retag` | `Program.cs:150-153`, `:541-548`, `:1060-1115` |

## 9. Differences found and not claimed
- `cli-reference.md` lists exit codes `1, 2` for `identity-tag`; the source also returns 0 on success (`Program.cs:1093`). `cli-reference.md` omits `--operator` from its `identity-tag` synopsis; the usage text and the parser require it (`Program.cs:150`, `:233`). Recorded as a request to Cloud.
- Not claimed: that any approval flow works with real authenticators on a real server; the licensing or installer identity steps (excluded); the exact kind-option names of `approval-request-access`.
