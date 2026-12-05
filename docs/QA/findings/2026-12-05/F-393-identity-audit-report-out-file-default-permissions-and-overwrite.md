# F-393: `identity-audit-report --out` writes logins and administrator identities with default permissions and overwrites silently

- **Finding ID:** F-393
- **Title:** `identity-audit-report --out <file>` uses `File.WriteAllTextAsync` (no owner-only permissions, overwrites an existing file, relative path allowed), unlike the other Admin file outputs
- **Severity:** Low
- **Classification:** Improvement opportunity
- **Area:** (a) Hasm.Admin secrets/output handling
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Admin/Program.cs:102` (argument check accepts any path after `--out`), `:515`
- `src/backend/Hasm.Infrastructure/Identity/IdentityAuditReport.cs:126`, `:147-148` (report content)
- Contrast: `Program.cs:1105` and `:1194` (`AuditFilePermissions.CreateOwnerOnlyFile`, which also refuses to overwrite)

## Evidence
```csharp
// Program.cs:515
if (args.Length == 3 && !result.Refused) await File.WriteAllTextAsync(args[2], text);
```
The text contains `UserId|Login|Disposition|Tag|Detail|...|digest` per user and a list of identity administrators with logins (`IdentityAuditReport.cs:126,148`). Every other file the tool creates (retention plan JSON, key exports, recovery kit) goes through `AuditFilePermissions.CreateOwnerOnlyFile`, and the plan writer reports that "an existing file is never overwritten" (`Program.cs:1226`, catch of `IOException` in `RetentionCommandAsync`).

## Impact
Low: no password or hash is written, but the file lists every login and which accounts are administrators, and it is created with the process umask/inherited ACL (on Windows typically readable by `Users`), which is exactly the reconnaissance data an attacker wants. A mistyped path also silently overwrites an existing file (for example another report that the owner decision OD-3 binds a later `identity-tag` to).

## Recommended action
Use `AuditFilePermissions.CreateOwnerOnlyFile` (fails if the file exists) and require `Path.IsPathFullyQualified(args[2])` in the argument check like the other commands.

## Owner approval required
No (routine, reversible tool hardening).

## Confidence
High.

## Proposed verification tests
- Unit/integration: `--out` onto an existing file exits non-zero and leaves it unchanged; created file has owner-only mode (POSIX) / restricted ACL (Windows); relative path is a usage error.

## Duplicate check
Searched docs for `identity-audit-report`, `--out` hardening; none. Not in F-100..F-240.
