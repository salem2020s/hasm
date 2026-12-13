<#
.SYNOPSIS
  ONE validation command: checks the Windows side (adapter hashes against the release manifest, owner-only ACL, v06 backup present), then runs
  scripts/ops/local-sdk-validate.sh --profile windows-wsl-kit inside WSL as root (`wsl.exe --exec`) through the single-instance guard (run-guard.sh): from a root-owned ext4 checkout of the EXACT commit
  (-Commit, default HEAD of the Windows checkout), never from the Windows drive; a second install/validate refuses at once; Ctrl-C stops the WSL run and all its descendants; per-suite progress is shown live. Prints the machine-readable JSON summary and a table.
  Exit 0 only if every NON-activation gate passes (PASS); SKIPPED and NOT_VERIFIED never count as PASS. The summary is stored for the activation check. NOT VERIFIED on Windows from the Cloud environment.
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [string]$Source = '', [string]$Commit = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
if (-not $Source) { $Source = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path }
$commitSha = Get-SourceCommit $Source $Commit
$launcherLock = Enter-HasmLauncherLock $Target 'validate'   # Windows-side single instance (the WSL side has its own flock)
try {
$Distro = Resolve-Distro $Distro $Target
$win = [ordered]@{}
$bad = Assert-AdapterHashes $Distro $Target
$win['windows_adapter_hashes'] = if ($bad.Count -eq 0) { 'PASS' } else { "FAIL: $($bad -join ', ')" }
$acl = Test-OwnerOnlyAcl (Join-Path $Target 'adapters')
$win['windows_adapter_acl'] = if ($acl.Count -eq 0) { 'PASS' } else { "FAIL: writable by $($acl -join ', ')" }
$win['v06_backup_present'] = if (Get-ChildItem -LiteralPath $Target -Filter 'hasm_console_v06.py.bak-*' -ErrorAction SilentlyContinue) { 'PASS' } else { 'NOT_VERIFIED (no v06 backup found; run the installer)' }
$srcWsl = ConvertTo-WslPath $Distro $Source; $kitWsl = ConvertTo-WslPath $Distro $Target   # the Windows checkout is only the input of one git clone/fetch inside WSL
# the Windows-side checks are handed to the root-side driver, which stores them IN the summary (activation depends on them) at the fixed path and records its sha256 in the journal
$wg = @{ windows_adapter_hashes = $(if ($bad.Count -eq 0) { 'PASS' } else { 'FAIL' }); windows_adapter_acl = $(if ($acl.Count -eq 0) { 'PASS' } else { 'FAIL' }) }
$wgB64 = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes(($wg | ConvertTo-Json -Compress)))
# captured with separate stdout/stderr (no 2>&1 under 'Stop': audit F-03); the human table is on stderr, the JSON summary on stdout
$vargs = @('/usr/bin/env', 'bash', '@SRC@/scripts/ops/local-sdk-validate.sh', '--profile', 'windows-wsl-kit', '--kit-dir', $kitWsl, '--windows-gates', $wgB64)
$cap = Invoke-HasmGuarded $Distro 'validate' $srcWsl $commitSha $vargs '@SRC@/scripts/ops/local-sdk/tests/cleanup.js'   # live: START/PASS/FAIL lines per suite and a heartbeat every 30 s while it runs; the JSON line is printed below
if ($cap.ExitCode -eq 75) { Write-Host 'REFUSED: another HASM Local SDK install/validate is already running (see the REFUSED line above).'; exit 75 }
$json = (@($cap.Out) | Where-Object { $_ -match '^\{"schema":"hasm-local-sdk-validation/1"' } | Select-Object -Last 1)
if (-not $json) { Write-Host ('No validation summary was produced (wsl.exe exit code ' + $cap.ExitCode + ').'); exit 3 }
Write-Output $json
$s = $json | ConvertFrom-Json
Write-Host ''
foreach ($k in $win.Keys) { Write-Host ('{0,-34} {1}' -f $k, $win[$k]) }
foreach ($p in $s.gates.PSObject.Properties) { Write-Host ('{0,-34} {1}' -f $p.Name, $p.Value.status) }
foreach ($p in $s.activation_gates.PSObject.Properties) { Write-Host ('{0,-34} {1}' -f ('activation: ' + $p.Name), $(if ($p.Value.verified) { 'VERIFIED' } else { 'NOT_VERIFIED' })) }
Write-Host 'console v06 parity                 NOT_VERIFIED (v07 is a minimal copy of v06; see docs/LOCAL-SDK-CONSOLE-CHANGES.md)'
$grpHint = Get-WslGroupHint $Distro
if ($grpHint) { Write-Host $grpHint }
$winFail = @($win.Values | Where-Object { $_ -like 'FAIL*' }).Count
Write-Host ('OVERALL: ' + $s.overall + $(if ($winFail) { ' (Windows-side checks failed)' } else { '' }))
if ($s.overall -eq 'PASS' -and $winFail -eq 0) { exit 0 } else { exit 1 }
} finally { Exit-HasmLauncherLock $launcherLock }
