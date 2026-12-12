<#
.SYNOPSIS
  ONE self-check for the owner's Windows machine: proves what cannot be proven in the Cloud. Run it ONCE after installation (before activation):
    powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Test-HasmLocalSdkWindows.ps1
  1. adapter hashes (Windows copies against the release manifest) and the owner-only ACL;  2. production mutex through the real adapter: acquire, contention (busy), release, re-acquire,
  ABANDONED recovery (holder killed -> next owner sees abandoned=true), refusal of the Probe name;  3. sampler JSON (ranges);  4. WSL interop with --exec (no shell);
  5. privilege boundary smoke in WSL as root: trivial `dotnet --version` as the unprivileged uid inside the private namespace;  6. PostgreSQL: SKIPPED/NOT_VERIFIED here (the first
  real run is the LS-001 task). Prints one JSON line (schema hasm-local-sdk-windows-selfcheck/1) and a table; exit 0 only if every check passed. It never changes configuration.
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Id, [string]$Status, [string]$Detail = '') { $checks.Add([pscustomobject]@{ id = $Id; status = $Status; detail = $Detail }) }
function Start-AdapterProcess([string]$Script) {
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = 'powershell.exe'; $psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$Script`""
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
    $c = Start-AdapterProcess $mx; $r4 = Send-Req $c @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-c' }
    Add-Check 'mutex_reacquire_after_release' $(if ($r4 -and $r4.status -eq 'acquired') { 'PASS' } else { 'FAIL' }) ($r4 | ConvertTo-Json -Compress)
    $c.Kill(); $c.WaitForExit()                                   # holder dies while holding: the OS marks the mutex ABANDONED
    $d = Start-AdapterProcess $mx; $r5 = Send-Req $d @{ v = 1; op = 'acquire'; name = $name; timeout_ms = 5000; holder = 'selfcheck-d' }
    Add-Check 'mutex_abandoned_recovery_reported' $(if ($r5 -and $r5.status -eq 'acquired' -and $r5.abandoned -eq $true) { 'PASS' } else { 'FAIL' }) ($r5 | ConvertTo-Json -Compress)
    $r6 = Send-Req $d @{ v = 1; op = 'release' }
    $e = Start-AdapterProcess $mx; $r7 = Send-Req $e @{ v = 1; op = 'acquire'; name = 'Global\HASM-BuildLock-v1-Probe'; timeout_ms = 500; holder = 'x' }
    Add-Check 'mutex_probe_name_refused' $(if ($r7 -and $r7.status -eq 'error') { 'PASS' } else { 'FAIL' }) ($r7 | ConvertTo-Json -Compress)
    foreach ($p in @($a, $b, $c, $d, $e)) { if ($p -and -not $p.HasExited) { try { $p.Kill() } catch { } } }
    $sp = Start-AdapterProcess (Join-Path $Target 'adapters\hasm-sampler-adapter.ps1'); $s = Send-Req $sp @{ v = 1; op = 'sample' }
    $okS = $s -and $s.status -eq 'ok' -and $s.host.cpu_pct -ge 0 -and $s.host.cpu_pct -le 100 -and $s.host.ram_free_gib -ge 0 -and $s.host.disk_free_gib -ge 0
    Add-Check 'sampler_json_in_range' $(if ($okS) { 'PASS' } else { 'FAIL' }) ($s | ConvertTo-Json -Compress -Depth 4)
  } else { Add-Check 'mutex_and_sampler' 'SKIPPED' 'adapter hash mismatch: nothing was executed' }
  $uid = (Invoke-Wsl $Distro 'root' @('/usr/bin/id', '-u'))
  Add-Check 'wsl_interop_exec_no_shell' $(if ("$uid".Trim() -eq '0') { 'PASS' } else { 'FAIL' }) "$uid"
  $bs = (Invoke-SdkNode $Distro 'root' 'pg-boundary/selfcheck.js' @()) -join "`n"
  $bj = try { $bs | ConvertFrom-Json } catch { $null }
  Add-Check 'privilege_boundary_dotnet_version_as_unprivileged_uid_in_namespace' $(if ($bj -and $bj.ok) { 'PASS' } else { 'FAIL' }) ($(if ($bj) { ($bj.checks | Where-Object { -not $_.ok } | ForEach-Object { $_.id + ': ' + $_.detail }) -join '; ' } else { $bs }))
  $pg = (Invoke-Wsl $Distro 'root' @('/usr/bin/env', 'sh', '-c', 'ls /usr/lib/postgresql/*/bin/pg_ctl 2>/dev/null | head -1')) -join ''
  Add-Check 'postgresql_single_class_smoke' 'NOT_VERIFIED' $(if ($pg) { 'PostgreSQL is installed, but the first real run needs a reservation and pinned scripts: it is the task LS-001 (docs/local-sdk/examples)' } else { 'PostgreSQL not found in WSL; install it before LS-001' })
} catch { Add-Check 'selfcheck_error' 'FAIL' $_.Exception.Message }
$failed = @($checks | Where-Object { $_.status -eq 'FAIL' }).Count
$summary = [pscustomobject]@{ schema = 'hasm-local-sdk-windows-selfcheck/1'; ok = ($failed -eq 0); generated_at = (Get-Date).ToUniversalTime().ToString('o'); checks = $checks }
Write-Output ($summary | ConvertTo-Json -Compress -Depth 6)
$checks | ForEach-Object { Write-Host ('{0,-72} {1}' -f $_.id, $_.status) }
if ($failed -eq 0) { exit 0 } else { exit 1 }
