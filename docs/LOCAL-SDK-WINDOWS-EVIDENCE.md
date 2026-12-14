# Local SDK: Windows/WSL2 execution evidence (owner-reported)

Everything below was **executed by the owner on the owner machine** (Windows, WSL2 distro Ubuntu-24.04) and **reported to the Cloud lead in the conversation**. It is recorded here as owner-reported evidence: the Cloud environment cannot run Windows, so none of it was independently reproduced or verified by an agent. `local_workers_enabled` stays **false**; nothing here activates workers.

## Prerequisites (owner-verified, 2026-12-13)
Ubuntu-24.04, PostgreSQL 16, .NET SDK 10.0.116, Node.js 24.24.0, Python 3.12.3, WSL2 user namespaces and Windows interop available; the preflight initially failed only `line_endings` (28 scripts CRLF through `core.autocrlf`); fixed permanently by PR #777 (`.gitattributes` LF policy), after which all preflight checks PASS.

## Runs
| Date | Repository commit | Release | Step | Result (owner-reported) | Follow-up |
|---|---|---|---|---|---|
| 2026-12-13 | older main | dd8eb06359ae88f2 | Install | FAIL `PropertyNotFoundStrict` on `Count` | Fixed by the PowerShell return-contract fixes merged in #770; not reproduced on later releases |
| 2026-12-13 | d17bdfe1 | 943b4532a3ad92f8 | Install (non-elevated) | FAIL `Set-Acl ... AclObject` `PrivilegeNotHeldException` (SeSecurityPrivilege) on `C:\HASM\AgentSDK\adapters` | Fixed by PR #778 (DACL-only write) |
| 2026-12-13 | d17bdfe1 | 943b4532a3ad92f8 | Install (elevated) | PASS | - |
| 2026-12-13 | d17bdfe1 | 943b4532a3ad92f8 | `Test-HasmLocalSdkWindows.ps1` | 17 PASS, 1 FAIL, 2 NOT_VERIFIED. PASS: adapter hashes, owner-only ACL, mutex acquire/contention/release/reacquire, resource sampler, WSL2 containment, seccomp restrictions, negative controls, unprivileged `dotnet` in the namespace. FAIL: `mutex_abandoned_recovery_reported` (`abandoned=false`) | Diagnosis: the self-check's earlier adapter processes had exited, so killing the holder closed the last handle and destroyed the named mutex object (a Windows mutex is reported abandoned only while another handle keeps it alive). Fix in progress (branch `claude/ls-mutex-abandon-fix`): independent non-owning handle in the self-check, assertion unchanged, plus a separate no-surviving-handle check and a non-authoritative `stale_holder_info` hint. NOT_VERIFIED: optional separate-distro hardening, PostgreSQL smoke |
| 2026-12-13 | 17ce6244 | 8c610d19e0fdde44 | Install | PASS; all installation preflight checks PASS incl. CRLF; no `Set-Acl`/SeSecurityPrivilege error; existing broker, PostgreSQL boundary and resource configuration preserved; workers disabled | - |
| 2026-12-13 | d17bdfe1 | 943b4532a3ad92f8 | `Validate-HasmLocalSdk.ps1` | A duplicate WSL validation ran because the first PowerShell invocation was cancelled while its WSL process continued | Launcher hardening in progress (single-instance lock, cancellation propagation, live progress, ext4 placement): branch `claude/ls-launcher-hardening` |
Host resources at sampling: CPU 33 percent, available RAM 16.42 GiB, free disk 788.3 GiB.

## Still NOT VERIFIED
`Validate-HasmLocalSdk.ps1` full pass on Windows, the mutex abandoned-recovery check after the fix, optional separate-distro hardening, real PostgreSQL smoke and one representative shard through the boundary (LS-001), NuGet prefetch, the real Claude Agent SDK tool allow-list/hook behaviour, Windows PowerShell 5.1 execution of the bundle import script, and activation (owner decision).
