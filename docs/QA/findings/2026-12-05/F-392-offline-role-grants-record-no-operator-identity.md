# F-392: Offline privileged role grants/revokes are audited with no operator identity, unlike the backup commands

- **Finding ID:** F-392
- **Title:** `grant-company-admin` and the `grant/revoke-*` preset commands write the access-audit event with a null actor and no operator, so the audit trail cannot say who ran a privileged grant
- **Severity:** Low
- **Classification:** Improvement opportunity (documented design, but an existing interim mechanism is not reused)
- **Area:** (a) Hasm.Admin privileged operation audit trail
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Access/AccessService.cs:838`, `:867`, `:891` (`WriteAuditAsync(conn, tx, null, ...)`, details "bootstrap" / "offline ... delegation" / "offline ... removal")
- `src/backend/Hasm.Admin/Program.cs:416-480`
- Contrast: `src/backend/Hasm.Infrastructure/Backup/BackupAudit.cs:10-23` (`Operator()` = `os:<account>`), used by every backup/retention command

## Evidence
```csharp
// AccessService.cs:867
if (inserted) await WriteAuditAsync(conn, tx, null, companyId, userId.Value, roleId, AccessEvent.RoleAssigned, $"scope: company; offline {label} delegation", ct);
```
The detail string carries the role label only. The backup commands, which share the same admin tool and the same "no named administrator login yet" situation (D-099), record `operator=os:<account>`:
```csharp
// BackupAudit.cs:18
public static string Operator() { ... return "os:" + (name...) }
```
`docs/DEVELOPMENT.md:245,265` document "audited with no actor user" as the design; `DEVELOPMENT.md:534` records that runtime provisioning has no audit at all. The inconsistency inside the audit detail is not recorded.

## Impact
Grants of `Company Administrator`, `Fiscal/Journal/Import Approver`, `Cash Account Manager` and `Cash Account Sensitive Viewer` (the last two privileged, able to read full bank account numbers) are the highest-privilege changes in the system, yet an investigation can only learn that "someone with the admin database account" did it. Worked example: three IT staff share the admin DB credential; a journal approver appears two days before a suspicious posting; the audit event shows role, target and time but no `os:` account, whereas a backup run of the same hour names its operator.

## Recommended action
Append `operator=` + `BackupAudit.Operator()` (already sanitized, bounded to 64 chars) to the detail of the offline grant/revoke events as an interim measure until the named administrator login (Phase 4.1/D-099) exists. No schema change.

## Owner approval required
No for adding the OS account to the detail string (routine, reversible); the named-login design stays with the owner roadmap.

## Confidence
High.

## Proposed verification tests
- Integration: after `GrantFiscalApproverOfflineAsync`, the latest access-stream event detail contains `operator=os:`; verify the chain still verifies (`audit-verify`).
- Unit: the operator value never contains characters outside `[A-Za-z0-9._-]`.

## Duplicate check
grep of DEVELOPMENT.md/DECISIONS.md for "no actor", "operator identity", "OS user": design acknowledged ("audited with no actor user") but no decision to omit the OS account; F-100/F-240 unrelated.
