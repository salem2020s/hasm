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
# Restricts a folder to the current user, SYSTEM and Administrators (no inheritance); then verifies the result (review H3).
# LEAST PRIVILEGE (owner report 2026-12-13): only the DACL is read and written. `Set-Acl -AclObject <new DirectorySecurity>` makes the .NET security object persist sections beyond the
# DACL, which needs SeSecurityPrivilege (PrivilegeNotHeldException for an ordinary, non-elevated administrator). Here the ACL is loaded with GetAccessControl(Access) (DACL section only: no
# owner, group or SACL is read) and written back with SetAccessControl, which persists only the modified DACL section. No privilege is requested.
# EXACT DACL (PR 778 review L1): the DACL is REPLACED by one fixed SDDL string through SetSecurityDescriptorSddlForm(..., Access) instead of removing the rules GetAccessRules returns: that call
# skips conditional (callback) ACEs, so a pre-planted one would survive. Test-OwnerOnlyAcl compares the stored DACL against the same SDDL (any extra ACE, conditional or not, is a finding).
# Notes: Windows PowerShell 5.1 is the supported shell (PowerShell 7 is not supported by these launchers: its .NET Core ACL API differs, PR 778 review L4). The owner of the folder is not checked
# (a folder owned by another account that still carries exactly this DACL is accepted; the owner check is optional and not part of this gate, PR 778 review L2).
function Get-OwnerOnlySddl([string]$MeSid) { return "D:PAI(A;OICI;FA;;;$MeSid)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" }
function Set-OwnerOnlyAcl([string]$Dir) {
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  $item = Get-Item -LiteralPath $Dir -Force
  $acl = $item.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)
  $acl.SetSecurityDescriptorSddlForm((Get-OwnerOnlySddl $me), [System.Security.AccessControl.AccessControlSections]::Access)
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
# Pure core of Test-OwnerOnlyAcl (testable without a real ACL): findings of a stored DACL (SDDL text) against the exact owner-only DACL. A protected DACL (P) holding exactly the three
# allow-ACEs (current user, SYSTEM, Administrators; full control, object+container inherit) and NOTHING else is clean; every other ACE (including conditional XA ACEs) is a finding.
function Compare-OwnerOnlySddl([string]$Sddl, [string]$MeSid) {
  $find = New-Object System.Collections.Generic.List[string]
  $m = [regex]::Match($Sddl, '^D:([A-Z]*)(.*)$', 'Singleline')
  if (-not $m.Success) { $find.Add("unreadable DACL: $Sddl"); return , ([string[]]$find.ToArray()) }
  if ($m.Groups[1].Value -cnotmatch 'P') { $find.Add('inheritance from the parent is not blocked (protected flag missing)') }
  $aces = New-Object System.Collections.Generic.List[string]; $depth = 0; $cur = New-Object System.Text.StringBuilder
  foreach ($ch in $m.Groups[2].Value.ToCharArray()) {
    if ($ch -eq [char]'(') { $depth++ }
    if ($depth -gt 0) { [void]$cur.Append($ch) }
    if ($ch -eq [char]')') { $depth--; if ($depth -eq 0) { $aces.Add($cur.ToString()); [void]$cur.Clear() } }
  }
  if ($depth -ne 0) { $find.Add("unbalanced ACE list: $Sddl") }
  $meVariants = @("(A;OICI;FA;;;$MeSid)"); if ($MeSid -match '-500$') { $meVariants += '(A;OICI;FA;;;LA)' }
  $expected = @($meVariants, @('(A;OICI;FA;;;SY)'), @('(A;OICI;FA;;;BA)'))
  $seen = New-Object 'bool[]' 3
  foreach ($a in $aces) {
    $hit = -1
    for ($i = 0; $i -lt 3; $i++) { foreach ($v in $expected[$i]) { if ($a -ceq $v) { $hit = $i } } }
    if ($hit -ge 0 -and -not $seen[$hit]) { $seen[$hit] = $true } else { $find.Add("unexpected ACE $a") }
  }
  for ($i = 0; $i -lt 3; $i++) { if (-not $seen[$i]) { $find.Add("missing ACE $($expected[$i][0])") } }
  return , ([string[]]$find.ToArray())
}
function Test-OwnerOnlyAcl([string]$Dir) {
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  $item = Get-Item -LiteralPath $Dir -Force
  $sddl = $item.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access).GetSecurityDescriptorSddlForm([System.Security.AccessControl.AccessControlSections]::Access)
  return , ([string[]](Compare-OwnerOnlySddl $sddl $me))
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

# ---- Single-instance lock, exact source commit and the guarded WSL run (items A, B, C of the launcher hardening; NOT VERIFIED on Windows from the Cloud environment) ----
# WINDOWS-SIDE LOCK: a file in the kit folder opened with FileShare.Read for the whole run. A second launcher cannot open it for writing and refuses naming the holder. When the holder dies the
# OS closes its handle: a stale lock needs no cleanup. The WSL side has its own flock (run-guard.sh) that also covers runs started from inside WSL.
function Enter-HasmLauncherLock([string]$Target, [string]$Kind) {
  $f = Join-Path $Target 'hasm-launcher.lock'
  New-Item -ItemType Directory -Force -Path $Target | Out-Null
  $fs = $null
  try { $fs = New-Object System.IO.FileStream($f, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::Read) }
  catch [System.IO.IOException] {
    $info = ''
    try { $r = New-Object System.IO.FileStream($f, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite); $sr = New-Object System.IO.StreamReader($r); $info = $sr.ReadToEnd().Trim(); $sr.Dispose(); $r.Dispose() } catch { $info = '(holder details unreadable)' }
    throw "REFUSED: another HASM Local SDK launcher is running on this machine ($info). Wait for it to finish or cancel it first. Lock: $f"
  }
  $me = [System.Diagnostics.Process]::GetCurrentProcess()
  $text = "kind=$Kind pid=$($me.Id) started=$($me.StartTime.ToUniversalTime().ToString('o')) by=$($env:USERNAME)@$($env:COMPUTERNAME)"
  $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($text)
  $fs.SetLength(0); $fs.Write($bytes, 0, $bytes.Length); $fs.Flush()
  return , $fs
}
function Exit-HasmLauncherLock($Lock) { if ($null -ne $Lock) { $Lock.Dispose() } }
# The EXACT commit that is installed/validated (explicit; the Windows checkout is only an input of one `git clone/fetch` in WSL). Uncommitted changes are NOT part of the commit: warned about.
function Get-SourceCommit([string]$Source, [string]$Commit) {
  if ($Commit) { if ($Commit -cnotmatch '^[0-9a-f]{40}$') { throw "-Commit must be a full lowercase 40-hex commit id: $Commit" }; return $Commit }
  if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) { throw 'git.exe not found: pass the exact commit explicitly with -Commit <40-hex>.' }
  $r = Invoke-NativeCapture 'git.exe' @('-c', 'core.fsmonitor=false', '-C', $Source, 'rev-parse', '--verify', 'HEAD^{commit}')
  $sha = (@($r.Out) | Select-Object -Last 1)
  if ($r.ExitCode -ne 0 -or -not $sha -or ([string]$sha).Trim() -cnotmatch '^[0-9a-f]{40}$') { throw "cannot read the commit of $Source (git rev-parse failed); pass -Commit <40-hex>." }
  $st = Invoke-NativeCapture 'git.exe' @('-c', 'core.fsmonitor=false', '-C', $Source, 'status', '--porcelain')
  if (@($st.Out).Count -gt 0) { Write-Host "WARNING: the checkout $Source has uncommitted changes: they are NOT installed or validated. Only commit $($sha.Trim()) is." }
  return ([string]$sha).Trim()
}
# Runs run-guard.sh in WSL as root (`wsl.exe --exec`, argv array, no shell parses a path). The guard and make-root-clone.sh are passed as base64 text (read here, LF normalised) so that NO code is
# executed from the Windows drive: the guard takes the lock, makes the root-owned ext4 checkout of the exact commit (git clone/fetch of the Windows repo, hooks off), runs the command from it
# (@SRC@ = that directory) in its own session, stops the WHOLE run when this launcher is cancelled or dies (stdin EOF), and scrubs only the run's own residue.
function Invoke-HasmGuarded([string]$Distro, [string]$Kind, [string]$SourceWsl, [string]$Commit, [string[]]$Command, [string]$PostCleanupJs = '') {
  $here = $PSScriptRoot
  $b = @{}
  foreach ($n in 'run-guard.sh', 'make-root-clone.sh') { $b[$n] = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes(((Get-Content -Raw -LiteralPath (Join-Path $here $n)) -replace "`r`n", "`n"))) }
  $boot = 'set -e; d=$(/usr/bin/mktemp -d /run/hasm-boot.XXXXXX); printf %s "$1" | /usr/bin/base64 -d > "$d/run-guard.sh"; printf %s "$2" | /usr/bin/base64 -d > "$d/make-root-clone.sh"; shift 2; exec /usr/bin/bash "$d/run-guard.sh" --boot-dir "$d" "$@"'
  $who = "$($env:USERNAME)@$($env:COMPUTERNAME) windows-pid $PID"
  $argv = @('/usr/bin/bash', '-c', $boot, 'hasm-boot', $b['run-guard.sh'], $b['make-root-clone.sh'], '--kind', $Kind, '--who', $who, '--stdin-eof-kills', '--clone-from', $SourceWsl, '--commit', $Commit)
  if ($PostCleanupJs) { $argv += @('--post-cleanup-js', $PostCleanupJs) }
  $argv += '--'; $argv += $Command
  if ((($argv -join ' ').Length) -gt 30000) { throw 'the guarded command line is too long for CreateProcess' }
  return (Invoke-WslCapture $Distro 'root' $argv -Live -HoldStdin)
}
