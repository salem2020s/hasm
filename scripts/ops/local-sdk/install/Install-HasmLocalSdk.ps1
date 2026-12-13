<#
.SYNOPSIS
  ONE install command for the HASM Local SDK on a Windows + WSL machine (docs/LOCAL-SDK-INSTALL.md). Idempotent. NOT VERIFIED on Windows from the Cloud environment.
.DESCRIPTION
  1. Reads the owner's REAL hasm_resource_policy.json (snake_case keys; refused with a clear message when a required key is missing). The file is never modified; a copy goes to the backup folder.
  2. Backs up hasm_console_v06.py as hasm_console_v06.py.bak-<time> (never modified or deleted) and installs hasm_console_v07.py next to it (v06 keeps working side by side).
  3. Installs the two protocol adapters into <Target>\adapters with an owner-only ACL (a file that differs from what an earlier install wrote is never overwritten: <name>.new).
  4. Calls the WSL installer as root with `wsl.exe --exec` through the single-instance guard (run-guard.sh): the installer runs from a root-owned ext4 checkout of the EXACT commit (-Commit, default HEAD of the
     Windows checkout; uncommitted changes are not installed), never from the Windows drive; a second install/validate refuses at once; Ctrl-C stops the WSL run and its descendants.
     Root-owned hash-pinned release, broker and test accounts, configs with local_workers_enabled=false.
  Workers stay DISABLED. Activation is a separate command (Activate-HasmLocalSdk.ps1 -ConfirmActivation).
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [string]$Source = '', [string]$WorkerUser = '', [string]$Commit = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
if (-not $Source) { $Source = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path }
$adapterSrc = Join-Path $PSScriptRoot 'adapters'
$consoleSrc = Join-Path $PSScriptRoot '..\console\hasm_console_v07.py'
if (-not (Test-Path -LiteralPath (Join-Path $Source 'scripts\ops\local-sdk\lib.js'))) { throw "Source is not a HASM checkout with scripts\ops\local-sdk: $Source" }
if ($Target -notmatch '^[A-Za-z]:\\') { throw "Target must be a Windows drive path (for example C:\HASM\AgentSDK): $Target" }
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { throw 'wsl.exe not found: install WSL first.' }
$policy = Read-KitPolicy $Target
$commitSha = Get-SourceCommit $Source $Commit
$launcherLock = $null
try {
$launcherLock = Enter-HasmLauncherLock $Target 'install'   # Windows-side single instance (the WSL side has its own flock)
$Distro = Resolve-Distro $Distro $Target
$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$adapterDst = Join-Path $Target 'adapters'
$manifestPath = Join-Path $Target 'hasm-local-sdk-install.json'
$manifest = @{ files = @{} }
if (Test-Path -LiteralPath $manifestPath) {   # Windows PowerShell 5.1 compatible (no -AsHashtable)
  $raw = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
  if ((Get-PropNames $raw) -contains 'files') { foreach ($p in $raw.files.PSObject.Properties) { $manifest['files'][$p.Name] = $p.Value } }
}
$report = New-Object System.Collections.Generic.List[string]

if ($PSCmdlet.ShouldProcess($Target, 'install console, adapters and WSL side')) {
  $backupDir = Join-Path (Join-Path $Target 'backup') $stamp
  # v06 console: copied to a .bak-<time> file, never touched otherwise; v07 is installed beside it
  $v06 = Join-Path $Target 'hasm_console_v06.py'
  if (Test-Path -LiteralPath $v06) {
    $v06Sha = Get-Sha256 $v06; $sameBak = $null   # no new backup when the newest existing one is identical (audit F-19)
    $newest = @(Get-ChildItem -LiteralPath $Target -Filter 'hasm_console_v06.py.bak-*' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending) | Select-Object -First 1
    if ($newest -and (Get-Sha256 $newest.FullName) -eq $v06Sha) { $sameBak = $newest.Name }
    if ($sameBak) { $report.Add("hasm_console_v06.py is already backed up as $sameBak (unchanged; no new backup)") }
    else { Copy-Item -LiteralPath $v06 -Destination "$v06.bak-$stamp"; $report.Add("backed up hasm_console_v06.py as hasm_console_v06.py.bak-$stamp (v06 itself is untouched)") }
  }
  $v07 = Join-Path $Target 'hasm_console_v07.py'
  if (-not (Test-Path -LiteralPath $v07)) { Copy-Item -LiteralPath $consoleSrc -Destination $v07; $report.Add('installed hasm_console_v07.py') }
  elseif ((Get-Sha256 $v07) -ne (Get-Sha256 $consoleSrc)) { Copy-Item -LiteralPath $v07 -Destination "$v07.bak-$stamp"; Copy-Item -LiteralPath $consoleSrc -Destination $v07 -Force; $report.Add("updated hasm_console_v07.py (previous copy: hasm_console_v07.py.bak-$stamp)") }
  else { $report.Add('unchanged hasm_console_v07.py') }

  # WSL side first (creates the release and its adapter manifest), as root, `--exec` argv array, through the guard: lock, ext4 checkout of the exact commit, cancellation. The Windows checkout is only the input of one git clone/fetch.
  $srcWsl = ConvertTo-WslPath $Distro $Source; $kitWsl = ConvertTo-WslPath $Distro $Target
  $iargs = @('/usr/bin/env', 'bash', '@SRC@/scripts/ops/local-sdk/install/install-wsl.sh', '--source', '@SRC@', '--kit-dir', $kitWsl)
  if ($WorkerUser) { $iargs += @('--worker-user', $WorkerUser) }
  $cap = Invoke-HasmGuarded $Distro 'install' $srcWsl $commitSha $iargs   # progress of the long WSL install step is shown as it happens
  if ($cap.ExitCode -eq 75) { throw 'another HASM Local SDK install/validate is already running (see the REFUSED line above).' }
  if ($cap.ExitCode -ne 0) { throw "install-wsl.sh failed with exit code $($cap.ExitCode)" }

  # Windows copies of the adapters: only if they match the release manifest; owner-only ACL (the broker never executes these copies)
  New-Item -ItemType Directory -Force -Path $adapterDst | Out-Null
  Set-OwnerOnlyAcl $adapterDst
  $m = Get-AdapterManifest $Distro
  foreach ($f in Get-ChildItem -LiteralPath $adapterSrc -Filter '*.ps1' -File) {
    $want = $m.files.PSObject.Properties[$f.Name]
    if ($null -eq $want -or (Get-Sha256 $f.FullName) -ne $want.Value) { throw "adapter $($f.Name) does not match the release manifest; refusing to install it" }
    $dst = Join-Path $adapterDst $f.Name; $newHash = $want.Value
    if (-not (Test-Path -LiteralPath $dst)) { Copy-Item -LiteralPath $f.FullName -Destination $dst; $manifest['files'][$f.Name] = $newHash; $report.Add("installed $($f.Name)"); continue }
    $cur = Get-Sha256 $dst
    if ($cur -eq $newHash) { $manifest['files'][$f.Name] = $newHash; $report.Add("unchanged $($f.Name)"); continue }
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
    Copy-Item -LiteralPath $dst -Destination (Join-Path $backupDir $f.Name)                       # backup before any change
    $installedBefore = $manifest['files'][$f.Name]
    if ($installedBefore -and $installedBefore -eq $cur) { Copy-Item -LiteralPath $f.FullName -Destination $dst -Force; $manifest['files'][$f.Name] = $newHash; $report.Add("updated $($f.Name) (backup in $backupDir)") }
    else { Copy-Item -LiteralPath $f.FullName -Destination "$dst.new" -Force; $report.Add("KEPT owner-modified $($f.Name); new version written as $($f.Name).new (backup in $backupDir)") }
  }
  [System.IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding($false)))   # UTF-8 WITHOUT BOM (5.1 Set-Content -Encoding UTF8 writes one)
  $bad = Test-OwnerOnlyAcl $adapterDst
  if ($bad.Count -gt 0) { throw "the adapters folder is writable by: $($bad -join ', ')" }
}
} finally { Exit-HasmLauncherLock $launcherLock }
$report | ForEach-Object { Write-Host "windows: $_" }
Write-Host 'Done. Workers stay DISABLED (local_workers_enabled=false).'
if (-not $WhatIfPreference) { $grpHint = Get-WslGroupHint $Distro; if ($grpHint) { Write-Host $grpHint } }   # new hasm-sdk membership needs a WSL restart (audit F-08)
Write-Host 'Next commands (one each):'
Write-Host '  validate  : powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Validate-HasmLocalSdk.ps1'
Write-Host '  activate  : powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Activate-HasmLocalSdk.ps1 -ConfirmActivation'
Write-Host '  start     : powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Start-HasmLocalSdk.ps1'
Write-Host '  status / pause / resume / shutdown / deactivate : Status-, Pause-, Resume-, Shutdown-, Deactivate-HasmLocalSdk.ps1 (same folder)'
Write-Host "Rollback: restore from $Target\backup\<time> (adapters), $Target\hasm_console_v06.py.bak-<time> and /var/backups/hasm-sdk (WSL); see docs/LOCAL-SDK-INSTALL.md. Nothing is deleted by default."
