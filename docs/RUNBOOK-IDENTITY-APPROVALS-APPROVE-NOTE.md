# Approver procedure for identity approvals (note for the S8 runbook)

The identity-approvals runbook `docs/RUNBOOK-IDENTITY-APPROVALS.md` is not on `main` yet (it is on `feature/4.1-s8-local`); when it merges, fold this section into it. Audit 5.2 review H-1 (2026-12-12).

An approver never approves blind:

1. `Hasm.Admin approval-show <request-id>` prints the request: company, requester and executor logins, kind, role names, target user login, scope, every privileged permission bound by the request, MFA policy before and after, expiry and the payload SHA-256. It is read-only and needs no second factor. Rows that fail the integrity check are marked and exit 1.
2. Compare the CONTENT (people, company, role, permissions, MFA roles), not only the hash: a hash or a ready-made `--confirm-hash` command from the requester proves nothing. Compare what is shown with what the requester told you out of band. If anything differs (a different user, role, company or permission), do not approve; ask the requester to cancel and file again.
3. `Hasm.Admin approval-approve <request-id> --operator <your-login>` prints the same view, then asks you to re-type the payload hash (the full SHA-256 or its first 16 or more hex characters). Non-interactively pass `--confirm-hash <hash>`. A missing or wrong hash refuses before your authenticator code is requested; nothing is changed.
4. The framework still refuses the requester, the target and a non-eligible person. The executor named in the request, not you, then performs the change through the API.

Details and limits: `docs/security/SA-01-03-APPROVED-ACCESS-CHANGES.md`.
