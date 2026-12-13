<#
.SYNOPSIS
  ONE self-check for the owner's Windows machine: proves what cannot be proven in the Cloud. Run it ONCE after installation (before activation):
    powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Test-HasmLocalSdkWindows.ps1
  1. adapter hashes (Windows copies against the release manifest) and the owner-only ACL;  2. production mutex through the real adapter: acquire, contention (busy), release, re-acquire,
  ABANDONED recovery (holder killed -> next owner sees abandoned=true), refusal of the Probe name;  3. sampler JSON (ranges);  4. WSL interop with --exec (no shell);
  5. privilege boundary smoke in WSL as root: trivial `dotnet --version` as the unprivileged uid inside the private namespace, WITH the WSL2 containment checks (as that uid: no /run/WSL, `ls /mnt/c`
  empty, no interop socket, cmd.exe/powershell.exe/wsl.exe not resolvable) and the NEGATIVE CONTROL (the same check without the mount hiding must FAIL on this machine);  6. PostgreSQL: SKIPPED/NOT_VERIFIED here (the first
  real run is the LS-001 task). Prints one JSON line (schema hasm-local-sdk-windows-selfcheck/1) and a table; exit 0 only if every check passed. It never changes configuration.
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Id, [string]$Status, [string]$Detail = '') { $checks.Add([pscustomobject]@{ id = $Id; status = $Status; detail = $Detail }) }
function Start-AdapterProcess([string]$Script, [string]$PsModulePathPrefix = '') {
  # exactly as the broker starts them: the (hash-verified) text as -EncodedCommand, -NoProfile, AllSigned
  $text = [System.IO.File]::ReadAllText($Script); $b64 = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($text))
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  if ($PsModulePathPrefix) { $psi.EnvironmentVariables['PSModulePath'] = $PsModulePathPrefix + ';' + $env:PSModulePath; $psi.UseShellExecute = $false }
  $psi.FileName = 'powershell.exe'; $psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy AllSigned -EncodedCommand $b64"
  $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
  return [System.Diagnostics.Process]::Start($psi)
}
function Send-Req($p, $obj) { $p.StandardInput.WriteLine(($obj | ConvertTo-Json -Compress)); $p.StandardInput.Flush(); $line = $p.StandardOutput.ReadLine(); if (-not $line) { return $null }; return ($line | ConvertFrom-Json) }
$name = 'Global\HASM-BuildLock-v1'
try {
  $bad = Assert-AdapterHashes $Distro $Target
  Add-Check 'adapter_hashes_match_release_manifest' $(if ($bad.Count -eq 0) { 'PASS' } else { 'FAIL' }) ($bad -join ',')
  $acl = Test-OwnerOnlyAcl (Join-Path $Target 'adapters')
  Add-Check 'adapters_folder_owner_only_acl' $(if ($acl.Count -eq 0) { 'PASS' } else { 'FAIL' }) ($acl -join ',')
  if ($bad.Count -eq 0) {
    $mx = Join-Path $Target 'adapters\hasm-mutex-adapter.ps1'
    $a = Start-AdapterProcess $mx; $b = $null
    $r = Send-Req $a @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-a' }
    Add-Check 'mutex_acquire' $(if ($r -and $r.status -eq 'acquired' -and -not $r.abandoned) { 'PASS' } else { 'FAIL' }) ($r | ConvertTo-Json -Compress)
    $b = Start-AdapterProcess $mx; $r2 = Send-Req $b @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 500; holder = 'selfcheck-b' }
    Add-Check 'mutex_contention_busy' $(if ($r2 -and $r2.status -eq 'busy') { 'PASS' } else { 'FAIL' }) ($r2 | ConvertTo-Json -Compress)
    $r3 = Send-Req $a @{ v = 1; op = 'release' }; Add-Check 'mutex_release' $(if ($r3 -and $r3.status -eq 'released') { 'PASS' } else { 'FAIL' }) ($r3 | ConvertTo-Json -Compress)
    # A Windows named mutex is reported ABANDONED only while at least one OTHER handle keeps the kernel object alive (otherwise the last handle closing destroys it and the next
    # creator gets a fresh mutex). This process therefore holds an independent NON-OWNING handle (no WaitOne: it never owns the mutex) across the holder crash and the next acquire.
    $keep = $null; $keepCreated = $false
    try {
      $keep = New-Object System.Threading.Mutex($false, $name, [ref]$keepCreated)
    $c = Start-AdapterProcess $mx; $r4 = Send-Req $c @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-c' }
    Add-Check 'mutex_reacquire_after_release' $(if ($r4 -and $r4.status -eq 'acquired') { 'PASS' } else { 'FAIL' }) ($r4 | ConvertTo-Json -Compress)
    $c.Kill(); $c.WaitForExit()                                   # holder dies while holding: the OS marks the mutex ABANDONED
    $d = Start-AdapterProcess $mx; $r5 = Send-Req $d @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-d' }
    Add-Check 'mutex_abandoned_recovery_reported' $(if ($r5 -and $r5.status -eq 'acquired' -and $r5.abandoned -eq $true) { 'PASS' } else { 'FAIL' }) ($r5 | ConvertTo-Json -Compress)
    $r6 = Send-Req $d @{ v = 1; op = 'release' }
    } finally { if ($keep) { try { $keep.Dispose() } catch { } } }
    # Production case: NO other handle survives (holder killed, last handle closed): the object is destroyed, the next acquirer must still get the lock (no stale lock, never busy).
    $h = Start-AdapterProcess $mx; $r10 = Send-Req $h @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-h' }
    $h.Kill(); $h.WaitForExit()
    $k = Start-AdapterProcess $mx; $r11 = Send-Req $k @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-k' }
    Add-Check 'mutex_crash_recovery_without_surviving_handle' $(if ($r10 -and $r10.status -eq 'acquired' -and $r11 -and $r11.status -eq 'acquired') { 'PASS' } else { 'FAIL' }) ('abandoned_reported=' + $(if ($r11) { [string]$r11.abandoned } else { '?' }) + ' (false is correct kernel semantics here); stale_holder_info=' + $(if ($r11) { [string]$r11.stale_holder_info } else { '?' }) + ' ' + ($r11 | ConvertTo-Json -Compress))
    $null = Send-Req $k @{ v = 1; op = 'release' }
    $e = Start-AdapterProcess $mx; $r7 = Send-Req $e @{ v = 1; op = 'acquire'; name = 'Global\HASM-BuildLock-v1-Probe'; timeout_ms = 500; holder = 'x' }
    Add-Check 'mutex_probe_name_refused' $(if ($r7 -and $r7.status -eq 'error') { 'PASS' } else { 'FAIL' }) ($r7 | ConvertTo-Json -Compress)
    # review NEW-M3: a module that shadows a cmdlet and is FIRST on the user's PSModulePath must not influence the adapter (it resets the module path and uses qualified names)
    $shadow = Join-Path ([System.IO.Path]::GetTempPath()) ('hasm-shadow-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory -Force -Path (Join-Path $shadow 'Shadow') | Out-Null
    Set-Content -LiteralPath (Join-Path $shadow 'Shadow\Shadow.psm1') -Value "function ConvertTo-Json { 'SHADOWED' }; function ConvertFrom-Json { throw 'SHADOWED' }; Export-ModuleMember -Function *"
    $f = Start-AdapterProcess $mx $shadow; $r8 = Send-Req $f @{ v = 1; op = 'probe'; name = $name }
    Add-Check 'adapter_ignores_shadowing_module_on_psmodulepath' $(if ($r8 -and ($r8.status -eq 'free' -or $r8.status -eq 'busy')) { 'PASS' } else { 'FAIL' }) ($r8 | ConvertTo-Json -Compress)
    try { [System.IO.Directory]::Delete($shadow, $true) } catch { }
    foreach ($p in @($a, $b, $c, $d, $e, $f, $h, $k)) { if ($p -and -not $p.HasExited) { try { $p.Kill() } catch { } } }
    $sp = Start-AdapterProcess (Join-Path $Target 'adapters\hasm-sampler-adapter.ps1'); $s = Send-Req $sp @{ v = 1; op = 'sample' }
    $okS = $s -and $s.status -eq 'ok' -and $s.host.cpu_pct -ge 0 -and $s.host.cpu_pct -le 100 -and $s.host.ram_free_gib -ge 0 -and $s.host.disk_free_gib -ge 0
    Add-Check 'sampler_json_in_range' $(if ($okS) { 'PASS' } else { 'FAIL' }) ($s | ConvertTo-Json -Compress -Depth 4)
  } else { Add-Check 'mutex_and_sampler' 'SKIPPED' 'adapter hash mismatch: nothing was executed' }
  $uid = (Invoke-Wsl $Distro 'root' @('/usr/bin/id', '-u'))
  Add-Check 'wsl_interop_exec_no_shell' $(if ("$uid".Trim() -eq '0') { 'PASS' } else { 'FAIL' }) "$uid"
  $bs = (Invoke-SdkNode $Distro 'root' 'pg-boundary/selfcheck.js' @()) -join "`n"
  $bj = try { $bs | ConvertFrom-Json } catch { $null }
  if ($bj) {
    foreach ($c in @(Get-PropOrDefault $bj 'checks' @())) { if ($c.id -in 'minimal_root_allow_list_self_check_passed', 'af_vsock_denied_by_seccomp', 'ptrace_mount_unshare_denied', 'windows_executable_paths_absent', 'no_inherited_descriptors_above_2', 'negative_control_check_fails_on_the_host_view', 'wsl_conf_hardening') { Add-Check ('wsl2_containment_' + $c.id) $(if ((Get-PropOrDefault $c 'status' '') -eq 'NOT_VERIFIED') { 'NOT_VERIFIED' } elseif (Get-PropOrDefault $c 'ok' $false) { 'PASS' } else { 'FAIL' }) ([string](Get-PropOrDefault $c 'detail' '')) } }
  }
  Add-Check 'privilege_boundary_dotnet_version_as_unprivileged_uid_in_namespace' $(if ($bj -and (Get-PropOrDefault $bj 'ok' $false)) { 'PASS' } else { 'FAIL' }) ($(if ($bj) { (@(Get-PropOrDefault $bj 'checks' @()) | Where-Object { -not (Get-PropOrDefault $_ 'ok' $false) } | ForEach-Object { (Get-PropOrDefault $_ 'id' '?') + ': ' + (Get-PropOrDefault $_ 'detail' '') }) -join '; ' } else { $bs }))
  $pg = (Invoke-Wsl $Distro 'root' @('/usr/bin/env', 'sh', '-c', 'ls /usr/lib/postgresql/*/bin/pg_ctl 2>/dev/null | head -1')) -join ''
  Add-Check 'postgresql_single_class_smoke' 'NOT_VERIFIED' $(if ($pg) { 'PostgreSQL is installed, but the first real run needs a reservation and pinned scripts: it is the task LS-001 (docs/local-sdk/examples)' } else { 'PostgreSQL not found in WSL; install it before LS-001' })
} catch { Add-Check 'selfcheck_error' 'FAIL' $_.Exception.Message }
$failed = @($checks | Where-Object { $_.status -eq 'FAIL' }).Count
$summary = [pscustomobject]@{ schema = 'hasm-local-sdk-windows-selfcheck/1'; ok = ($failed -eq 0); generated_at = (Get-Date).ToUniversalTime().ToString('o'); checks = $checks }
Write-Output ($summary | ConvertTo-Json -Compress -Depth 6)
$checks | ForEach-Object { Write-Host ('{0,-72} {1}' -f $_.id, $_.status) }
if ($failed -eq 0) { exit 0 } else { exit 1 }
