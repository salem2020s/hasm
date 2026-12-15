# Key retirement and restore.execute approvals: operations runbook (DRAFT, T-IDN-004, D-656; STATUS PARTIAL: gates built and tested, not wired into any command)

Status: DRAFT. Nothing here is activated. Both operations are fail closed today: `ApprovalOperationPolicy.Wired` is false for `encryption.key.retire` and `restore.execute`, and `RestoreSafeguards.CutoverAvailable` is false. No key can be retired and no restore cutover can run. This runbook describes the intended procedure once the activation steps below are separately authorised.

## What exists now (code, inert)
- `KeyRetirementApprovalGate`: refuses unless (1) the operation is wired, (2) a freshly generated retirement report over exactly the given backup roots is complete, scope-attested and lists the key as present and retirable, (3) an Approved request for this key and these roots is claimed (single use).
- `RestoreExecuteApprovalGate`: refuses `restore_cutover_unavailable` while the cutover gate is closed, `operation_not_wired` while the operation is unwired, otherwise claims the Approved request against the payload the caller rebuilds from its own facts.
- Independence (approver is not requester or executor, MFA freshness), expiry, restore-epoch expiry, replay (`already_executed`) and payload-hash binding are enforced by `ApprovalService.ClaimAsync`, not re-implemented. The claim and its audit event (1346) commit in one system transaction. Audit details carry ids, the operation code and causes only.
- No key-retirement command exists; `restore-cutover-*` commands stay closed (audit 2027).

## Intended procedure: key retirement
1. Run `encryption-key-retirement-report <roots...> --all-backup-copies-listed` (the operator attests the scope; software cannot verify it).
2. Administrator A files an `encryption.key.retire` request bound to the key id and the roots digest. Administrator B (independent, MFA fresh) approves. Lifetime 72 h, no cooling-off (current defaults, OPEN, see below).
3. The retiring command regenerates the report under a lock that excludes uploads and rewraps, calls the gate, and only then retires. The approval is consumed even if retirement then fails; a retry needs a new request (decision pending, see below).

## Intended procedure: restore.execute
Per PHASE-4.3 slice 7 (D-144): request (typed acknowledgement), independent approval, execute. The approval is claimed at the start of execution and stays consumed if the cutover reverses; a retry needs a new request.

## Not decided or not built (honest list)
- Activation of either operation: wiring flag, `CutoverAvailable`, and the CUTOVER-ACT owner instruction with recorded drill. Not done; not part of this task.
- Retention of a consumed approval after a failed key retirement: retry rule for key retirement is not decided (restore is decided: single use).
- Cooling-off and lifetime for both operations are unconfirmed defaults.
- No refusal audit event code is allocated for gate refusals before a claim (key not retirable, report mismatch); only the framework's own events exist. Needs a code allocation.
- `restore.execute` store (`restore_cutover` row with one cutover per approval) and S5-S7 stores are not built; claim and cutover state are not yet one transaction (slice 7b).
- Q-BKP-002 (destination retire/attest/confirm_independence operations) needs schema or authorization rows and an allocated number: see the migration-request note in D-656; no migration here.
- New permission codes: none added. Gap: no dedicated permission codes for requesting or approving these operations exist; the named-administrator login (D-099) is the only gate today.
- The claim and the cutover state are not one transaction yet (D-144 target, slice 7b): today the gate only consumes the approval.
- The report must be at most 15 minutes old when the gate is called (`KeyRetirementApprovalGate.MaxReportAge`, engineering default).
- PostgreSQL-backed tests of the claim path with these payloads were not run in this task.
