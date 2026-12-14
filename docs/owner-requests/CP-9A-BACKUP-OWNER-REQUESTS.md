# CP-9a backup/restore: owner and lead requests (no SQL here)

Status: REQUESTS ONLY. Nothing below is authorised by this document. Everything built in CP-9a is inert and fails closed (see `docs/PHASE-4.3.md`, "As built: CP-9a").

## R1. Migration request for the slice 7 cutover persistence (lead allocates the number; owner authorises the exact SQL)
Source: `docs/PHASE-4.3.md`, slice 7 "Persistence". One SYSTEM migration (additive; no company migration):
1. Table `restore_cutover` (append-only, guarded status transitions by trigger, nothing deleted): request id, company id, run id and signed manifest hash, prepared copy tag, acknowledgement hash, approval request id, step journal (step, intent/done, at), old and new heads, V_old, epochs, safety-backup run id, retained database tag and folder name, status in `Prepared|Approved|Switching|Completed|Reversed|Failed|RolledBack|Expired`; UNIQUE on the approval request id (M1).
2. The company registry state check gains `Restoring` (provisioning and migration services treat it as busy).
3. `backup_retention_pin` kind check gains kind 3 `lost_tail_evidence` (non-expiring).
Until authorised: `ICutoverOperations` has no implementation and `RestoreSafeguards.CutoverAvailable` stays `false`.

## R2. Phase 4.1 operations for the S8d-3 destination workflows
`backup.destination.retire`, `backup.destination.attest` and `backup.destination.confirm_independence` need entries in the closed `ApprovalOperation` enumeration and rows in the S4 authorization table (classified PRIVILEGED; no preset role grants them, D-096). If the authorization table needs a data row the work needs a migration number from the lead first (plan section 5.7). The eight commands exist and refuse (`destination_retirement_unavailable`, `attestation_unavailable`, `independence_confirmation_unavailable`).

## R3. Accounting review for the lost-tail table (Q7) and fiscal/numbering options (Q7, Q9)
`LostTail.KnownNonAccountingTypes` is deliberately EMPTY (every lost event refuses). Filling it needs the independent accounting review that classifies each business-audit event type. The "advance and void" numbering option and "re-apply live closures" fiscal option are NOT built.

## R4. Activation gates (unchanged, owner-reserved)
* 4.3-ACT (automatic backup deletion): additionally needs the real evidence readers of the protection check (listed under "NOT built" in the As-built block), the Windows Rule A, the external notification channel (Q5) and the activation PR.
* CUTOVER-ACT (live restore cutover): needs R1, the real `ICutoverOperations`, the file layer of the epochs and `audit-verify` epoch reporting, the S8 wiring of `restore.execute` with the named-administrator login, the recovery drill and the activation PR.
* REL-ACC is not touched.

## R5. Registry bookkeeping (protected file, DP-02)
The final commit of the branch raises `BackupRetentionTests` from 12 to 13 and the registry total by 1 in `.github/workflows/backend.yml`. The new fact is not executed by the author; the lead must validate discovery and execution (`scripts/test-pg/cloud-validate.sh --trusted-ref`) before this count is relied on.
