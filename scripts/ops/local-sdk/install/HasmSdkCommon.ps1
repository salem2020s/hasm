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
function Invoke-Wsl([string]$Distro, [string]$User, [string[]]$Argv, [switch]$Live) {
  $a = @()
  if ($Distro) { $a += @('-d', $Distro) }
  if ($User) { $a += @('-u', $User) }
  $a += '--exec'; $a += $Argv
  # Captured through Invoke-NativeCapture (no 2>&1, no NativeCommandError under 'Stop'): stdout lines are returned, stderr lines are shown, $LASTEXITCODE is set.
  # -Live shows stdout and stderr lines as they arrive, in order (long install/validate steps); otherwise stderr lines are shown after the call.
  $r = Invoke-NativeCapture 'wsl.exe' $a -Live:$Live
  if (-not $Live) { foreach ($e in $r.Err) { Write-Host $e } }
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
# LEAST PRIVILEGE (owner report 2026-12-13): only the DACL is read and written. `Set-Acl -AclObject <new DirectorySecurity>` makes the .NET security object persist sections beyond the
# DACL, which needs SeSecurityPrivilege (PrivilegeNotHeldException for an ordinary, non-elevated administrator). Here the ACL is loaded with GetAccessControl(Access) (DACL section only: no
# owner, group or SACL is read) and written back with SetAccessControl, which persists only the modified DACL section. No privilege is requested and ACL enforcement is unchanged: inheritance
# is cut, every existing explicit rule is removed and exactly the three allowed principals get FullControl (Test-OwnerOnlyAcl verifies the result).
function Set-OwnerOnlyAcl([string]$Dir) {
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
  $item = Get-Item -LiteralPath $Dir -Force
  $acl = $item.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)
  $acl.SetAccessRuleProtection($true, $false)
  foreach ($existing in @($acl.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier]))) { [void]$acl.RemoveAccessRuleSpecific($existing) }
  $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit'
  foreach ($sid in @($me, (New-Object System.Security.Principal.SecurityIdentifier('S-1-5-18')), (New-Object System.Security.Principal.SecurityIdentifier('S-1-5-32-544')))) {
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($sid, 'FullControl', $inherit, 'None', 'Allow')))
  }
  $item.SetAccessControl($acl)
}
# RETURN CONTRACT (Set-StrictMode safe): Test-OwnerOnlyAcl and Assert-AdapterHashes ALWAYS return ONE string[] (the unary comma keeps PowerShell from unwrapping it: zero findings
# would become $null and one finding a bare string, and `.Count` on those throws PropertyNotFoundStrict). Callers assign the result directly and may use `.Count`; they must NOT wrap the
# call in @(...) or $(...) (that would nest the array), pipe it to ForEach-Object / Where-Object, or iterate it with `foreach (... in <helper>)` (the array is then ONE item). scripts/ops/local-sdk/tests/ps-return-contract.test.js enforces this statically.
# Pure core (testable without a real ACL): the principals of the allow-rules that can write and are not in $OkSids.
function Get-ForeignWriterNames($Access, [string[]]$OkSids) {
  $bad = New-Object System.Collections.Generic.List[string]
  foreach ($r in $Access) {
    $sid = $r.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value
    $writes = ($r.FileSystemRights -band ([System.Security.AccessControl.FileSystemRights]'WriteData,AppendData,Write,Modify,FullControl,Delete,ChangePermissions,TakeOwnership')) -ne 0
    if ($r.AccessControlType -eq 'Allow' -and $writes -and ($OkSids -notcontains $sid)) { $bad.Add([string]$r.IdentityReference.Value) }
  }
  return , ([string[]]$bad.ToArray())
}
function Test-OwnerOnlyAcl([string]$Dir) {
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  $ok = @($me, 'S-1-5-18', 'S-1-5-32-544')
  return , ([string[]](Get-ForeignWriterNames (Get-Acl -LiteralPath $Dir).Access $ok))
}
function Get-AdapterManifest([string]$Distro) {
  $raw = Invoke-Wsl $Distro 'root' @('/usr/bin/cat', '/opt/hasm-sdk/current/adapters.manifest.json')
  if ($LASTEXITCODE -ne 0) { throw 'cannot read the release adapter manifest (is the SDK installed?)' }
  $lines = [string[]]@($raw | ForEach-Object { [string]$_ })   # skip wsl.exe warning lines before the JSON object (audit F-09)
  $first = -1; for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].TrimStart().StartsWith('{')) { $first = $i; break } }
  if ($first -lt 0) { throw 'the release adapter manifest is not JSON (wsl.exe printed something unexpected)' }
  return (($lines | Select-Object -Skip $first) -join "`n") | ConvertFrom-Json
}
# Verifies the Windows copies of the adapters against the release manifest; mismatch = refuse (the broker itself never executes these copies, it re-verifies the release copy).
function Assert-AdapterHashes([string]$Distro, [string]$Target) {
  $m = Get-AdapterManifest $Distro; $dir = Join-Path $Target 'adapters'; $bad = New-Object System.Collections.Generic.List[string]
  foreach ($p in $m.files.PSObject.Properties) { $f = Join-Path $dir $p.Name; if (-not (Test-Path -LiteralPath $f) -or (Get-Sha256 $f) -ne $p.Value) { $bad.Add([string]$p.Name) } }
  return , ([string[]]$bad.ToArray())
}
