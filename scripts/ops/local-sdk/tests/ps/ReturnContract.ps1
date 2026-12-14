# Regression test of the StrictMode return contract of HasmSdkCommon.ps1 (zero, one and several findings). Syntax limited to Windows PowerShell 5.1 and pwsh 7 (no ternary, no ?., no && / ||).
# usage: powershell|pwsh -NoProfile -File ReturnContract.ps1 -CommonPath <HasmSdkCommon.ps1>   Prints one line per check: "RESULT <id> PASS|FAIL|SKIPPED <detail>"; exit 1 if any FAIL.
param([Parameter(Mandatory = $true)][string]$CommonPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. $CommonPath
$script:failed = 0
function Report([string]$Id, [bool]$Ok, [string]$Detail) {
  $st = 'PASS'; if (-not $Ok) { $st = 'FAIL'; $script:failed = $script:failed + 1 }
  Write-Output ("RESULT $Id $st $Detail")
}
function Skip([string]$Id, [string]$Why) { Write-Output ("RESULT $Id SKIPPED $Why") }

# a fake ACL rule: a principal with a SID (Translate returns an object with .Value, like the real IdentityReference)
function New-Rule([string]$Name, [string]$Sid, [string]$Rights, [string]$Type) {
  $id = New-Object psobject -Property @{ Value = $Name; Sid = $Sid }
  $id | Add-Member -MemberType ScriptMethod -Name Translate -Value { param($t) New-Object psobject -Property @{ Value = $this.Sid } }
  return (New-Object psobject -Property @{ IdentityReference = $id; FileSystemRights = ([System.Security.AccessControl.FileSystemRights]$Rights); AccessControlType = $Type })
}
$ok = @('S-1-5-21-1-2-3-1000', 'S-1-5-18', 'S-1-5-32-544')
$me = New-Rule 'ME' 'S-1-5-21-1-2-3-1000' 'FullControl' 'Allow'
$sys = New-Rule 'SYSTEM' 'S-1-5-18' 'FullControl' 'Allow'
$ev = New-Rule 'Everyone' 'S-1-1-0' 'Modify' 'Allow'
$us = New-Rule 'Users' 'S-1-5-32-545' 'WriteData' 'Allow'
# (a read-only principal is deliberately not used: the existing rights mask includes Modify, whose bits overlap ReadData, so such a rule is conservatively reported; behaviour unchanged here)
$dn = New-Rule 'Denied' 'S-1-5-32-547' 'FullControl' 'Deny'

function Check-Shape([string]$Id, $r, [string[]]$Expected) {
  # the contract: ALWAYS one string[]; .Count / indexing / -join work under StrictMode
  $isArr = ($r -is [string[]])
  $cnt = -1; try { $cnt = $r.Count } catch { $cnt = -2 }
  $joined = ''; try { $joined = ($r -join ',') } catch { $joined = 'ERR' }
  Report $Id ($isArr -and ($cnt -eq $Expected.Count) -and ($joined -eq ($Expected -join ','))) ("isArray=$isArr count=$cnt expected=$($Expected.Count) joined='$joined'")
}
# Get-ForeignWriterNames (the pure core of Test-OwnerOnlyAcl)
$r0 = Get-ForeignWriterNames @($me, $sys, $dn) $ok;       Check-Shape 'foreign_writers_zero' $r0 @()
$r0b = Get-ForeignWriterNames @() $ok;                         Check-Shape 'foreign_writers_zero_no_rules' $r0b @()
$r1 = Get-ForeignWriterNames @($me, $ev) $ok;             Check-Shape 'foreign_writers_one' $r1 @('Everyone')
$rn = Get-ForeignWriterNames @($me, $ev, $us, $dn) $ok;   Check-Shape 'foreign_writers_multiple' $rn @('Everyone', 'Users')
# the caller pattern of Install-HasmLocalSdk.ps1 / Validate-HasmLocalSdk.ps1 / Test-HasmLocalSdkWindows.ps1
$bad = Get-ForeignWriterNames @($me) $ok
Report 'caller_pattern_count_gt_0_zero' (-not ($bad.Count -gt 0)) ''

# Assert-AdapterHashes with a faked release manifest
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('hasm-ps-contract-' + [guid]::NewGuid().ToString('N'))
$adir = Join-Path $tmp 'adapters'; New-Item -ItemType Directory -Force -Path $adir | Out-Null
try {
  Set-Content -LiteralPath (Join-Path $adir 'a.ps1') -Value 'alpha'; Set-Content -LiteralPath (Join-Path $adir 'b.ps1') -Value 'beta'
  $ha = Get-Sha256 (Join-Path $adir 'a.ps1'); $hb = Get-Sha256 (Join-Path $adir 'b.ps1')
  function Get-AdapterManifest([string]$Distro) { return ($script:ManifestJson | ConvertFrom-Json) }
  $script:ManifestJson = '{"files":{"a.ps1":"' + $ha + '","b.ps1":"' + $hb + '"}}'
  $h0 = Assert-AdapterHashes 'x' $tmp;   Check-Shape 'adapter_hashes_zero' $h0 @()
  $script:ManifestJson = '{"files":{}}'
  $h0b = Assert-AdapterHashes 'x' $tmp;  Check-Shape 'adapter_hashes_zero_empty_manifest' $h0b @()
  $script:ManifestJson = '{"files":{"a.ps1":"' + $ha + '","b.ps1":"deadbeef"}}'
  $h1 = Assert-AdapterHashes 'x' $tmp;   Check-Shape 'adapter_hashes_one' $h1 @('b.ps1')
  $script:ManifestJson = '{"files":{"a.ps1":"00","b.ps1":"deadbeef","c.ps1":"11"}}'
  $hn = Assert-AdapterHashes 'x' $tmp;   Check-Shape 'adapter_hashes_multiple' $hn @('a.ps1', 'b.ps1', 'c.ps1')
} finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }

# Test-OwnerOnlyAcl needs real Windows ACLs
if ($env:OS -eq 'Windows_NT') {
  $d = Join-Path ([System.IO.Path]::GetTempPath()) ('hasm-ps-acl-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory -Force -Path $d | Out-Null
  try {
    Set-OwnerOnlyAcl $d
    $a0 = Test-OwnerOnlyAcl $d; Check-Shape 'owner_only_acl_zero' $a0 @()
    $acl = Get-Acl -LiteralPath $d
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule('Everyone', 'Modify', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))); Set-Acl -LiteralPath $d -AclObject $acl
    $a1 = Test-OwnerOnlyAcl $d; Report 'owner_only_acl_one' (($a1 -is [string[]]) -and ($a1.Count -eq 1)) ("count=$($a1.Count)")
    $acl = Get-Acl -LiteralPath $d
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule('BUILTIN\Users', 'Write', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))); Set-Acl -LiteralPath $d -AclObject $acl
    $an = Test-OwnerOnlyAcl $d; Report 'owner_only_acl_multiple' (($an -is [string[]]) -and ($an.Count -ge 2)) ("count=$($an.Count)")
  } finally { Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue }
} else { Skip 'owner_only_acl_zero_one_multiple' 'NOT VERIFIED: needs real Windows ACLs (the pure core Get-ForeignWriterNames is covered above)' }
if ($script:failed -gt 0) { exit 1 } else { exit 0 }
