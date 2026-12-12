# API contract: approvalRequestId for privileged access changes (D9/D10 UI input)

Status: CONTRACT (Claude backend lane, confirmed against `src/backend/Hasm.Api/Access/AccessEndpoints.cs` and `AccessService.ConsumeApprovalAsync` on main d9f526ae; D-574, audit 5.2 SA-01/SA-03). The UI item belongs to the Codex track; do not implement before this document is on main.

- Endpoints accepting an optional `approvalRequestId` (GUID) in the JSON body: `PUT access/mfa-policy` (with `policy`, `roleIds`), role create, role permissions set, membership grant, role assign (`AssignRoleRequest`).
- The id refers to an APPROVED request of the independent-approval framework. It is filed and approved OFFLINE by two different identity administrators with `Hasm.Admin approval-request-access` / `approval-show` / `approval-approve` (the approver sees the request and confirms its payload hash with `--confirm-hash` or at the prompt); the UI never creates or approves one. The UI only takes the id as an input (GUID format check only; never a security decision in the client).
- Server rule: the id is consumed once, inside the change's own transaction, and must match the exact change payload. Missing or empty id on a privileged change: HTTP refusal `approval_required`; framework unavailable: `approval_unavailable` (fail closed). The id is ignored for changes that are not privileged. A failed change rolls the consumption back.
- UI: show an optional/conditional "Approval request id" field only in the dialogs of those changes; on `approval_required` or `approval_unavailable` show the existing localized refusal texts (`messages.errors.ts`) and keep the form state; never log the id; AR RTL and EN LTR; same on Web and Tauri.

# Cross-origin ETag (NC polling)

`Access-Control-Expose-Headers` is `Retry-After, ETag` for configured origins only (credentials and the exact-origin allow-list unchanged; foreign origins still receive no CORS headers). Clients keep the re-fetch fallback when the ETag is unreadable.
