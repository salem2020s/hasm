# LW-M18 M-C drills: key rotation and attachment purge enablement (procedure, tests, open questions)

Status: DRAFT procedure written by Claude Local from code. It is NOT a validated runbook: nothing here was executed against a real installation, no key was rotated, and nothing authorizes activation of purge. Facts cite code or documents; where they are silent the text says NOT DETERMINABLE FROM CODE. Linux and Windows file-permission behaviour of the real service is NOT VERIFIED (tests ran on WSL only).

## 1. Key-rotation drill (T-ACC-010, Local part)

Tool: `Hasm.Admin` key rotation check (`src/backend/Hasm.Infrastructure/Diagnostics/KeyRotationCheck.cs`; command reference in `docs/admin-guide/cli-reference.md`). It is a READ-ONLY dry run: it lists key ids, ages in whole days, role (active or retained) and a fixed status per file, and never prints key material, paths or exception text.

Exit codes (`KeyRotationCheck.cs:17`): 0 nothing to do; 8 advisories (rotation due or a finding to review); 3 configuration missing or invalid (fail closed); 1 failure.

Drill sequence (what the automated test `Lw18/KeyRotationDrillTests` models; the real service must be stopped or quiesced per the operator's own change procedure, which is NOT DETERMINABLE FROM CODE):
1. Run the dry run. Expect exit 8 with `rotation_due` when the active key is 365 days old or more (`DefaultMaxActiveAgeDays`, an advisory default, not a policy).
2. Rotation ADDS a new key file with a new valid id; old key files are never deleted (`KeyRotationCheck.cs:80`). Configure the new id as active and list the old id as previous.
3. Run the dry run again. Expect exit 0: new key `role=active`, old key `role=retained`, both `status=ok`.
4. Failure cases to rehearse: previous key file removed (exit 8, `previous_key_file_missing`: records written under that key can no longer be verified, so restore the file from backup); active key file removed or unusable (exit 3, fail closed: the service would refuse it); key file readable by other users (active: exit 3, retained: exit 8).
5. Evidence to keep: the dry-run output only (ids and ages; safe to store).

What the drill does NOT cover (NOT VERIFIED, Cloud/owner): re-encryption of existing data under a new master key, backup of key files, the service restart behaviour, Windows ACLs, and who is authorised to rotate.

## 2. Attachment purge enablement (R2) - what must be true before it can be switched on

Current state (code facts):
- `RetentionBasis.OwnerConfirmed` is `false` (`Attachments/AttachmentRetentionModel.cs:101`): every otherwise eligible item answers `retention_basis_pending`.
- `RetentionBoundaries` classifies the two registered kinds (`local_party`, `inventory_item`) as `Unknown` (`AttachmentRetentionModel.cs:83-87`): with D-221 every item answers `legal_basis_unknown` and no eligibility date is given.
- No purge or execute operation exists on `AttachmentRetentionService` or `AttachmentRetentionManagementService` (R1 only previews). The permission `company.attachmentretention.execute` exists in the catalog (see lw-m15 CLOUD-REQUESTS C-3) but no route uses it.

Tests that pin this (`Lw18/PurgeEnablementTests`): switch is false; every classified kind is Unknown; a due item is `legal_basis_unknown` even when the basis is confirmed; with a known boundary the only remaining gate is the owner confirmation (the item turns `eligible` only when `BasisConfirmed` is true); holds, busy company and missing key still block a fully confirmed item; indefinite rules and items removed before any policy are never eligible; no retention service method name contains purge, delete or execute.

Enablement checklist (owner and Cloud own every step; Local enables nothing):
1. D-221 recorded (policy-based, later of the removal date and the related record's legal boundary, unknown basis preserves). Done as a decision; the code reading of the boundary per record kind is open.
2. A recorded decision per record kind that sets its boundary (`NoneApplies`, or a resolver giving `KnownAt`); today none is set. Question for the owner: which kinds have a statutory boundary and where is its date stored? NOT DETERMINABLE FROM CODE (parties and items carry no document date or fiscal year link, model comment line 78-80).
3. D-109/D-600 basis answer (Q-SEC-003, Q-SEC-009) before `RetentionBasis.OwnerConfirmed` changes: a reviewed code change, never a configuration.
4. R2 execution is then built per `docs/PHASE-R-attachment-retention.md` section 5 item 4 (plan, approval, execute with company lock, per-item idempotent purge records).
5. Activation of migration 0072 (named in the assignment) is an owner/Cloud item; its content is not reviewed here.

## 3. Retention-basis question analysis (recommendation only; the decision is the owner's or the specialist's)
- Evidence: D-109 (removal date only) is superseded by D-221 per `docs/PHASE-R-attachment-retention.md` line 136, but the model still carries the D-109 switch and also the D-221 boundary; both gates must open.
- Recommendation: keep both fail closed; ask the owner (a) for the record kinds that will carry attachments in Release 1 and their legal retention source, (b) whether sensitive attachments follow a different period, (c) who may approve a purge plan. Until answered, preserve indefinitely.
