<#
.SYNOPSIS
  ONE install command for the HASM Local SDK on a Windows + WSL machine (docs/LOCAL-SDK-INSTALL.md). Idempotent. NOT VERIFIED on Windows from the Cloud environment.
.DESCRIPTION
  1. Backs up the target directory content it may change (<Target>\backup\<UTC time>).
  2. Copies the two protocol adapters into <Target>\adapters. A file that differs from what this installer wrote earlier (owner-tuned) is NEVER overwritten: the new
     version is written as <name>.new. The owner's existing kit files (mutex helper, sampler, config) are only READ.
  3. Calls the WSL installer (install-wsl.sh) as root inside the distro: root-owned hash-pinned copies, unprivileged test user, config with local_workers_enabled=false.
  It never grants root to workers and never edits CLAUDE.md, .github or tools/verify.
.PARAMETER Target   Kit directory (default C:\HASM\AgentSDK).
.PARAMETER Distro   WSL distribution (default: the default distribution).
.PARAMETER Source   Repository checkout that contains scripts\ops\local-sdk (default: three levels above this script).
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
  [string]$Target = 'C:\HASM\AgentSDK',
  [string]$Distro = '',
  [string]$Source = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Sha256([string]$Path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant() }

if (-not $Source) { $Source = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path }
$adapterSrc = Join-Path $PSScriptRoot 'adapters'
if (-not (Test-Path -LiteralPath (Join-Path $Source 'scripts\ops\local-sdk\lib.js'))) { throw "Source is not a HASM checkout with scripts\ops\local-sdk: $Source" }
if ($Target -notmatch '^[A-Za-z]:\\') { throw "Target must be a Windows drive path (for example C:\HASM\AgentSDK): $Target" }
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { throw 'wsl.exe not found: install WSL first.' }

$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$adapterDst = Join-Path $Target 'adapters'
$manifestPath = Join-Path $Target 'hasm-local-sdk-install.json'
$manifest = @{ files = @{} }
if (Test-Path -LiteralPath $manifestPath) {   # Windows PowerShell 5.1 compatible (no -AsHashtable)
  $raw = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
  if ($raw.PSObject.Properties.Name -contains 'files') { foreach ($p in $raw.files.PSObject.Properties) { $manifest['files'][$p.Name] = $p.Value } }
}
$report = New-Object System.Collections.Generic.List[string]

if ($PSCmdlet.ShouldProcess($Target, 'install adapters and WSL side')) {
  New-Item -ItemType Directory -Force -Path $adapterDst | Out-Null
  $backupDir = Join-Path (Join-Path $Target 'backup') $stamp
  foreach ($f in Get-ChildItem -LiteralPath $adapterSrc -File) {
    $dst = Join-Path $adapterDst $f.Name
    $newHash = Get-Sha256 $f.FullName
    if (-not (Test-Path -LiteralPath $dst)) { Copy-Item -LiteralPath $f.FullName -Destination $dst; $manifest['files'][$f.Name] = $newHash; $report.Add("installed $($f.Name)"); continue }
    $cur = Get-Sha256 $dst
    if ($cur -eq $newHash) { $manifest['files'][$f.Name] = $newHash; $report.Add("unchanged $($f.Name)"); continue }
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
    Copy-Item -LiteralPath $dst -Destination (Join-Path $backupDir $f.Name)                       # backup before any change
    $installedBefore = $manifest['files'][$f.Name]
    if ($installedBefore -and $installedBefore -eq $cur) { Copy-Item -LiteralPath $f.FullName -Destination $dst -Force; $manifest['files'][$f.Name] = $newHash; $report.Add("updated $($f.Name) (backup in $backupDir)") }
    else { Copy-Item -LiteralPath $f.FullName -Destination "$dst.new" -Force; $report.Add("KEPT owner-modified $($f.Name); new version written as $($f.Name).new (backup in $backupDir)") }
  }
  $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

  # WSL side, as root inside the distribution (the installer itself refuses anything but root).
  $wslArgs = @(); if ($Distro) { $wslArgs += @('-d', $Distro) }
  $srcWsl = (& wsl.exe @wslArgs -- wslpath -a ($Source -replace '\\', '/')).Trim()
  $kitWsl = (& wsl.exe @wslArgs -- wslpath -a ($Target -replace '\\', '/')).Trim()
  if ($LASTEXITCODE -ne 0 -or -not $srcWsl -or -not $kitWsl) { throw 'wslpath failed' }
  $installer = "$srcWsl/scripts/ops/local-sdk/install/install-wsl.sh"
  & wsl.exe @wslArgs -u root -- bash $installer --source $srcWsl --kit-dir $kitWsl
  if ($LASTEXITCODE -ne 0) { throw "install-wsl.sh failed with exit code $LASTEXITCODE" }
}
$report | ForEach-Object { Write-Host "windows: $_" }
Write-Host 'Done. Workers stay DISABLED (local_workers_enabled=false). Next: .\Validate-HasmLocalSdk.ps1'
Write-Host "Rollback: restore from $Target\backup\<time> (adapters) and /var/backups/hasm-sdk (WSL); see docs/LOCAL-SDK-INSTALL.md. Nothing is deleted by default."
