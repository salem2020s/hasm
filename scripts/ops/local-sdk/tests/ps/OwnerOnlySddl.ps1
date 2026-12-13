# Pure-core test of Compare-OwnerOnlySddl (PR 778 review L1): the stored DACL text must be EXACTLY the owner-only DACL; every extra ACE (also a conditional one) is a finding.
# usage: pwsh -NoProfile -File OwnerOnlySddl.ps1 -CommonPath <HasmSdkCommon.ps1>   Prints "RESULT <id> PASS|FAIL <detail>"; exit 1 if any FAIL. Windows PowerShell 5.1 syntax only.
param([Parameter(Mandatory = $true)][string]$CommonPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. $CommonPath
$script:failed = 0
function Report([string]$Id, [bool]$Ok, [string]$Detail) { $st = 'PASS'; if (-not $Ok) { $st = 'FAIL'; $script:failed = $script:failed + 1 }; Write-Output ("RESULT $Id $st $Detail") }
$me = 'S-1-5-21-1-2-3-1000'
$good = Get-OwnerOnlySddl $me
Report 'sddl_text' ($good -ceq "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)") $good
function Shape([string]$Id, [string]$Sddl, [string]$Sid, [int]$Count, [string]$Like) {
  $r = Compare-OwnerOnlySddl $Sddl $Sid
  $isArr = ($r -is [string[]]); $cnt = -1; try { $cnt = $r.Count } catch { $cnt = -2 }
  $joined = ''; try { $joined = ($r -join ' | ') } catch { $joined = 'ERR' }
  $likeOk = $true; if ($Like) { $likeOk = ($joined -like "*$Like*") }
  Report $Id ($isArr -and $cnt -eq $Count -and $likeOk) "isArray=$isArr count=$cnt expected=$Count joined='$joined'"
}
Shape 'exact_dacl_zero_findings' $good $me 0 ''
Shape 'reordered_aces_zero_findings' "D:PAI(A;OICI;FA;;;BA)(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)" $me 0 ''
Shape 'conditional_ace_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(XA;OICI;FA;;;WD;(@User.Title==`"x`"))" $me 1 'unexpected ACE (XA;'
Shape 'extra_everyone_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;WD)" $me 1 'unexpected ACE (A;OICI;FA;;;WD)'
Shape 'read_only_extra_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)" $me 1 'unexpected ACE'
Shape 'deny_ace_is_a_finding' "D:PAI(D;OICI;FA;;;WD)(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" $me 1 'unexpected ACE (D;'
Shape 'duplicate_ace_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" $me 1 'unexpected ACE'
Shape 'missing_system_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;OICI;FA;;;BA)" $me 1 'missing ACE (A;OICI;FA;;;SY)'
Shape 'not_protected_is_a_finding' "D:AI(A;OICI;FA;;;$me)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" $me 1 'protected flag missing'
Shape 'wrong_inheritance_is_a_finding' "D:PAI(A;OICI;FA;;;$me)(A;;FA;;;SY)(A;OICI;FA;;;BA)" $me 2 ''
Shape 'unreadable_text_is_a_finding' 'garbage' $me 1 'unreadable DACL'
Shape 'rid500_abbreviation_accepted' 'D:PAI(A;OICI;FA;;;LA)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)' 'S-1-5-21-1-2-3-500' 0 ''
if ($script:failed -gt 0) { exit 1 } else { exit 0 }
