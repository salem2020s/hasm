# F-200: `-ServiceAccount` of the Windows setup script grants Modify on every work directory (incl. TLS key, credentials, audit/encryption keys) yet cannot make the keys readable

- **Finding ID:** F-200
- **Title:** Setup `-ServiceAccount` option: over-broad Modify grant on key/credential/TLS directories, and the key files it is meant to serve carry a creator-only protected DACL
- **Severity:** Medium
- **Classification:** Suspected issue (static reading; not executed on Windows)
- **Area:** 6 (Windows install / ACLs / service account)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:**
  - `scripts/windows-preview/setup-test-environment.ps1:59-60` (parameter help), `:103-113` (`Protect-Directory`), `:187-188` (applied to `$WorkDir` and every entry of `$dirs`)
  - `src/backend/Hasm.Infrastructure/Audit/AuditKeys.cs:199-217` (`CreateOwnerOnlyFile` / `RestrictToCurrentUserWindows`), used for audit keys, encryption keys (`Security/FileEncryption.cs:170`) and company credentials (`CompanyDatabase/CompanyCredentials.cs:62`)

## Evidence
Parameter help promises a narrow grant:
```
# Optional Windows account the API service runs as when it is not the account running this script ...
# It receives Modify on the audit/key/attachment directories; nothing else but the current user, SYSTEM and Administrators ever has access.
```
(`setup-test-environment.ps1:59`)

but the grant is added inside the generic helper and applied to all directories:
```
if ($ServiceAccount) { $grants += "${ServiceAccount}:(OI)(CI)M" }          # :109
Protect-Directory $WorkDir
foreach ($d in $dirs.Values) { Protect-Directory $d }                       # :187-188
```
`$dirs` = credentials, audit-keys, audit-checkpoints, enc-keys, attachments, imports, **tls** (server private key and certificate), **secrets**. So the service account gets Modify (write, delete, replace) on the TLS key directory, the per-company database credential directory, and the audit and encryption key directories, although the API only needs to *read* those (key and credential files are created by `Hasm.Admin`; only the checkpoint, attachment and import directories are written by the API).

Contradicting the same option's purpose, files created later by `Hasm.Admin` (audit-keygen, encryption-keygen, grant-company-runtime) are written with a protected, creator-only DACL:
```
security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);   // drop inherited grants
foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier))) security.RemoveAccessRule(rule);
security.AddAccessRule(new FileSystemAccessRule(me.User!, FileSystemRights.FullControl, AccessControlType.Allow));
```
(`AuditKeys.cs:212-215`). The directory-level Modify grant is not inherited by these files, so a different service account cannot read them (directory Modify does allow it to delete or replace them). No test (`test-setup-helpers.ps1`, smoke and rehearsal workflows) passes `-ServiceAccount`, and `docs/WINDOWS-UPGRADE-PREVIEW.md:127` only says to "add the service account the same way".

## Impact
- If used, the API would run as a different account that cannot read its own keys/credentials (startup failure, or an operator "fixes" it by widening ACLs by hand).
- The grant that does exist is broader than documented: a compromised API process could replace the TLS key/certificate, per-company credential files and audit/encryption key files (delete + recreate in the directory), weakening the audit tamper-evidence and key isolation the QA-01 hardening aims at.
- The documented least-privilege statement is not true for the code.

## Recommended action
Grant the service account Read/Execute on key, credential, TLS and secrets directories and Modify only on checkpoint/attachment/import directories; add a post-keygen step that grants the service account read on the created key/credential files (or create them with an ACL that includes the configured service account); add a Windows test that runs setup with `-ServiceAccount` and checks the resulting ACLs and API start.

## Owner approval required
No for the script/ACL change (routine technical, test tooling); yes if it alters protected CI/verification files.

## Confidence
Medium (code read; Windows ACL behaviour inferred from .NET semantics, not executed).

## Proposed verification tests
- Pester/PowerShell test in `test-setup-helpers.ps1` style asserting `Protect-Directory` output per directory role.
- Windows CI step: run setup with `-ServiceAccount <local test user>`, start the API as that user, assert health and `audit-readiness`, then assert the account cannot write `tls\`, `enc-keys\`, `audit-keys\`.

## Duplicate check
Searched docs/OWNER-DECISION-PACKAGE-2026-12-05.md, INTEGRATION-STATUS.md, DECISIONS.md, ROADMAP.md, RESTART-HANDOFF.md and docs/WINDOWS*.md for `ServiceAccount` / "service account": no limitation recorded for this option. No existing finding in docs/QA/findings/2026-12-05/.
