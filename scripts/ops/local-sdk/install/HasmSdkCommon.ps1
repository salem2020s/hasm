# Shared helpers of the Local SDK PowerShell entry points (dot-sourced). NOT VERIFIED on Windows from the Cloud environment (static checks only).
# Every WSL call uses `wsl.exe ... --exec <argv array>`: no shell ever parses a path or an argument (review L2).
Set-StrictMode -Version Latest
$script:SdkRoot = '/opt/hasm-sdk/current/scripts/ops/local-sdk'
$script:NodeArgv = @('/usr/bin/env', 'node')
. (Join-Path $PSScriptRoot 'HasmSdkNative.ps1')

function Get-Sha256([string]$Path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant() }

function Read-KitPolicy([string]$Target) {
  $f = Join-Path $Target 'hasm_resource_policy.json'
  if (-not (Test-Path -LiteralPath $f)) { throw "The owner policy file was not found: $f" }
  $p = Get-Content -Raw -LiteralPath $f | ConvertFrom-Json
  foreach ($k in 'wsl_distribution', 'windows_workspace', 'maximum_local_agents') { if (-not ((Get-PropNames $p) -ccontains $k)) { throw "hasm_resource_policy.json lacks the required key '$k' (snake_case, case-sensitive)" } }
  return $p
}
function Resolve-Distro([string]$Distro, [string]$Target) { if ($Distro) { return $Distro }; return [string](Read-KitPolicy $Target).wsl_distribution }

# wsl.exe -d <distro> -u <user> --exec <argv...>   (argument ARRAY, no shell)
function Invoke-Wsl([string]$Distro, [string]$User, [string[]]$Argv) {
  $a = @()
  if ($Distro) { $a += @('-d', $Distro) }
  if ($User) { $a += @('-u', $User) }
  $a += '--exec'; $a += $Argv
  # Captured through Invoke-NativeCapture (no 2>&1, no NativeCommandError under 'Stop'): stdout lines are returned, stderr lines are shown, $LASTEXITCODE is set.
  $r = Invoke-NativeCapture 'wsl.exe' $a
  foreach ($e in $r.Err) { Write-Host $e }
  return $r.Out
}
function Invoke-SdkNode([string]$Distro, [string]$User, [string]$Script, [string[]]$ScriptArgs) {
  Invoke-Wsl $Distro $User ($script:NodeArgv + @("$script:SdkRoot/$Script") + $ScriptArgs)
}
function ConvertTo-WslPath([string]$Distro, [string]$Path) {
  $a = @(); if ($Distro) { $a += @('-d', $Distro) }; $a += @('--exec', '/usr/bin/wslpath', '-a', ($Path -replace '\\', '/'))
  $c = Invoke-NativeCapture 'wsl.exe' $a
  # wsl.exe may print warnings (UTF-16, NULs removed by the helper) before the path: take the LAST line and require an absolute Linux path (audit F-09)
  $last = @($c.Out | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_ -ne '' }) | Select-Object -Last 1
  if ($c.ExitCode -ne 0 -or -not $last -or -not ([string]$last).StartsWith('/')) { throw "wslpath failed for $Path" }
  return [string]$last
}
# Restricts a folder to the current user, SYSTEM and Administrators (no inheritance); then verifies that no other principal can write (review H3).
function Set-OwnerOnlyAcl([string]$Dir) {
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
  $acl = New-Object System.Security.AccessControl.DirectorySecurity
  $acl.SetAccessRuleProtection($true, $false)
  $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit'
  foreach ($sid in @($me, (New-Object System.Security.Principal.SecurityIdentifier('S-1-5-18')), (New-Object System.Security.Principal.SecurityIdentifier('S-1-5-32-544')))) {
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($sid, 'FullControl', $inherit, 'None', 'Allow')))
  }
  Set-Acl -LiteralPath $Dir -AclObject $acl
}
function Test-OwnerOnlyAcl([string]$Dir) {
  $bad = @()
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  $ok = @($me, 'S-1-5-18', 'S-1-5-32-544')
  foreach ($r in (Get-Acl -LiteralPath $Dir).Access) {
    $sid = $r.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value
    $writes = ($r.FileSystemRights -band ([System.Security.AccessControl.FileSystemRights]'WriteData,AppendData,Write,Modify,FullControl,Delete,ChangePermissions,TakeOwnership')) -ne 0
    if ($r.AccessControlType -eq 'Allow' -and $writes -and ($ok -notcontains $sid)) { $bad += $r.IdentityReference.Value }
  }
  return $bad
}
function Get-AdapterManifest([string]$Distro) {
  $raw = Invoke-Wsl $Distro 'root' @('/usr/bin/cat', '/opt/hasm-sdk/current/adapters.manifest.json')
  if ($LASTEXITCODE -ne 0) { throw 'cannot read the release adapter manifest (is the SDK installed?)' }
  $lines = @($raw | ForEach-Object { [string]$_ })   # skip wsl.exe warning lines before the JSON object (audit F-09)
  $first = -1; for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].TrimStart().StartsWith('{')) { $first = $i; break } }
  if ($first -lt 0) { throw 'the release adapter manifest is not JSON (wsl.exe printed something unexpected)' }
  return (($lines | Select-Object -Skip $first) -join "`n") | ConvertFrom-Json
}
# Verifies the Windows copies of the adapters against the release manifest; mismatch = refuse (the broker itself never executes these copies, it re-verifies the release copy).
function Assert-AdapterHashes([string]$Distro, [string]$Target) {
  $m = Get-AdapterManifest $Distro; $dir = Join-Path $Target 'adapters'; $bad = @()
  foreach ($p in $m.files.PSObject.Properties) { $f = Join-Path $dir $p.Name; if (-not (Test-Path -LiteralPath $f) -or (Get-Sha256 $f) -ne $p.Value) { $bad += $p.Name } }
  return $bad
}
