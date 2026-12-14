<#
.SYNOPSIS
  One-time, resumable setup of the dedicated HASM-Worker WSL distro and launcher for package LW-M1.
.DESCRIPTION
  Windows PowerShell 5.1. Never modifies, unregisters or deletes the source distro or any existing workspace;
  only the new distro "HASM-Worker" is configured. Completed steps are recorded in C:\HASM\wsl\setup-state.txt
  and skipped on a re-run. Stops at the first genuine error.
  Setup : powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1
  Launch: powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Launch
  Nothing here has been run on Windows by the author: see docs/LOCAL-WORKER-SUPERVISED.md (NOT VERIFIED on Windows).
#>
param(
  [switch]$Launch,
  [switch]$Interactive,
  [string]$Package = 'LW-M1',
  [ValidateRange(0, 4)][int]$AgentSlot = 0,   # 0 = lowest free slot; at most 4 agents run at once (docs/LOCAL-MULTI-AGENT.md)
  [switch]$Status,                            # list the agent slots (read-only; never starts, stops or terminates anything)
  [string]$BriefRef = 'origin/main',
  [string]$CoreRef = 'origin/main',           # git ref the pinned multi-agent core and kit scripts are taken from on every launch (before the core is merged: origin/claude/local-multi-agent)
  [string]$SourceDistro = 'Ubuntu-24.04',
  [string]$LinuxUser = '',
  [string]$Root = 'C:\HASM\wsl'
)
$ErrorActionPreference = 'Stop'
$Worker = 'HASM-Worker'
$Tar = Join-Path $Root 'hasm-worker.tar'
$TarPartial = $Tar + '.partial'
$State = Join-Path $Root 'setup-state.txt'

function Fail([string]$m) { Write-Host ('SETUP STOPPED: ' + $m) -ForegroundColor Red; exit 1 }
function Info([string]$m) { Write-Host ('[hasm-worker] ' + $m) }

# wsl.exe wrappers. The source distro is only ever read (whoami, list); every write goes to $Worker.
function Wsl-Out([string[]]$a) {
  $o = & wsl.exe @a
  if ($LASTEXITCODE -ne 0) { Fail ('wsl.exe ' + ($a -join ' ') + ' failed (exit ' + $LASTEXITCODE + ')') }
  return ($o -join "`n")
}
function Wsl-List {
  $o = & wsl.exe -l -q
  return @(($o | ForEach-Object { ($_ -replace "`0", '').Trim() }) | Where-Object { $_ })
}
# Run a bash script (LF, passed base64-encoded: no quoting problems) inside the worker distro.
function Wsl-Script([string]$script, [string]$user, [bool]$passKey = $false) {
  $s = ($script -replace "`r", '')
  $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s))
  $old = $env:WSLENV
  if ($passKey) { $env:WSLENV = 'ANTHROPIC_API_KEY/u' } else { $env:WSLENV = '' }
  try {
    $o = & wsl.exe -d $Worker -u $user -- sh -c ('echo ' + $b64 + ' | base64 -d | bash -l')
    $code = $LASTEXITCODE
  } finally { $env:WSLENV = $old }
  $txt = ($o -join "`n")
  if ($code -ne 0) { Write-Host $txt; Fail ('script in ' + $Worker + ' failed (exit ' + $code + ')') }
  return $txt
}
# Base steps (imported, configured, ...) live in setup-state.txt (setup mode only, one process). Package steps (kit/workspace/restored[:PKG]) are per package in
# state-<Package>.txt so that concurrent launches of different packages never write the same file; the legacy file is still READ for them (never rewritten).
$PkgState = Join-Path $Root ('state-' + $Package + '.txt')
function Read-Lines([string]$f) { for ($i = 0; $i -lt 5; $i++) { try { return @(Get-Content $f -ErrorAction Stop) } catch { Start-Sleep -Milliseconds 200 } }; return @() }
function Done([string]$n) {
  $f = $State; if ($n -match '^(kit|workspace|restored)') { if ((Test-Path $PkgState) -and (@(Read-Lines $PkgState) -contains $n)) { return $true } }
  if (Test-Path $f) { return (@(Read-Lines $f) -contains $n) } else { return $false }
}
function Mark([string]$n) {
  $f = $State; if ($n -match '^(kit|workspace|restored)') { $f = $PkgState }
  for ($i = 0; $i -lt 10; $i++) { try { Add-Content -Path $f -Value $n -ErrorAction Stop; break } catch { Start-Sleep -Milliseconds 300 } }
  Info ('step done: ' + $n)
}

# ---------- user name, preflight ----------
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { Fail 'wsl.exe not found' }
$distros = Wsl-List
if ($distros -notcontains $SourceDistro -and -not (Done 'imported')) { Fail ('source distro ' + $SourceDistro + ' not found; installed: ' + ($distros -join ', ')) }
if (-not $LinuxUser) {
  if (Test-Path (Join-Path $Root 'linux-user.txt')) { $LinuxUser = (Get-Content (Join-Path $Root 'linux-user.txt') -TotalCount 1).Trim() }
  else { $LinuxUser = (Wsl-Out @('-d', $SourceDistro, '--', 'whoami')).Trim() }
}
if ($LinuxUser -notmatch '^[a-z_][a-z0-9_-]{0,31}$' -or $LinuxUser -eq 'root') { Fail ('unexpected Linux user name: ' + $LinuxUser) }
$U = $LinuxUser
Info ('Linux user: ' + $U)

$py = '/home/' + $U + '/hasm-local/.venv/bin/python'
$console = '/home/' + $U + '/hasm-local/kit/hasm_console_v07.py'
$LocalRoot = '/home/' + $U + '/hasm-local'
# the core is PINNED: every launch copies the scripts of $CoreRef into an immutable versioned directory and switches the symlink "core" atomically (running agents keep their copy)
$CoreDir = $LocalRoot + '/core/scripts/ops/local-worker'
$Core = $CoreDir + '/multi-agent.js'

# Runtime state that the Claude SDK and dotnet legitimately recreate (~/.claude, ~/.claude.json, ~/.nuget/NuGet) is not a leak by presence.
# It is normalised by CONTENT and well-known credential file names: only offending files are deleted, nothing else. Parameterised by $HOME only.
$NormalizeRuntimeState = @'
set -u
H="${HOME:?}"
# one normaliser at a time (another agent may be launching); waits, never skips
mkdir -p "$H/hasm-local/locks" 2>/dev/null && { nl="$H/hasm-local/locks/normalize.lock"; [ ! -L "$nl" ] || { echo "NORMALIZE_ERROR: lock path is a symbolic link"; exit 1; }; exec 8>>"$nl"; flock -w 120 8 || { echo "NORMALIZE_ERROR: lock timeout"; exit 1; }; }
fail=0; scanned=0; found=0; nrem=0; nrep=0; removed=""
# a console of the old launcher (or any live agent) may be using the shared ~/.claude: then that tree is only REPORTED (quarantine report), never modified
live=0
for c in /proc/[0-9]*/cmdline; do
  if tr '\0' ' ' < "$c" 2>/dev/null | grep -F -e "$H/hasm-local/" | grep -Eq 'hasm_console_v[0-9]+\.py'; then live=1; break; fi
done
RE_ALL='sk-ant-[A-Za-z0-9_-]{16,}|ghp_[A-Za-z0-9]{20,}|github_pat_|gh[osu]_[A-Za-z0-9]{20,}|AKIA[0-9A-Z]{16}|-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----|https?://[^/@ ]+:[^/@ ]+@'
RE_NUGET='packageSourceCredentials|ClearTextPassword|<add key="Password"'
rel() { printf '%s' "${1#"$H"/}"; }
note_removed() { nrem=$((nrem+1)); removed="$removed $(rel "$1")"; }
is_bad_name() {
  case "$1" in
    .credentials.json|credentials.json|auth.json|*.token|id_rsa*|id_dsa*|id_ecdsa*|id_ed25519*) return 0;;
  esac
  return 1
}
# returns 0 = offending, 1 = clean, 2 = cannot be read (fail closed)
check_file() {
  b=$(basename -- "$1")
  if is_bad_name "$b"; then return 0; fi
  [ -r "$1" ] || return 2
  grep -aqE -e "$RE_ALL" -- "$1"; rc=$?
  [ "$rc" -eq 0 ] && return 0
  [ "$rc" -eq 1 ] || return 2
  if [ "$2" = 1 ]; then
    grep -aqE -e "$RE_NUGET" -- "$1"; rc=$?
    [ "$rc" -eq 0 ] && return 0
    [ "$rc" -eq 1 ] || return 2
  fi
  return 1
}
# $1 path, $2 nuget flag, $3 mode (delete|check), $4 real path of the tree root
handle() {
  if [ -L "$1" ]; then
    t=$(readlink -f -- "$1" 2>/dev/null) || t=""
    case "$t" in
      "$4"|"$4"/*) return 0;;
    esac
    if [ "$3" = delete ]; then
      if rm -f -- "$1"; then note_removed "$1"; else fail=1; echo "NORMALIZE_ERROR: cannot remove link $(rel "$1")"; fi
    elif [ "$3" = report ]; then
      nrep=$((nrep+1)); echo "QUARANTINE_REPORT: link $(rel "$1") (not modified)"
    else
      found=$((found+1))
    fi
    return 0
  fi
  [ -f "$1" ] || return 0
  scanned=$((scanned+1))
  check_file "$1" "$2"; r=$?
  if [ "$r" -eq 2 ]; then fail=1; echo "NORMALIZE_ERROR: cannot read $(rel "$1")"; return 0; fi
  [ "$r" -eq 0 ] || return 0
  if [ "$3" = delete ]; then
    if rm -f -- "$1"; then note_removed "$1"; else fail=1; echo "NORMALIZE_ERROR: cannot remove $(rel "$1")"; fi
  elif [ "$3" = report ]; then
    nrep=$((nrep+1)); echo "QUARANTINE_REPORT: $(rel "$1") (matches a credential rule; not modified because a live agent may be using it)"
  else
    found=$((found+1))
  fi
}
# $1 root path, $2 nuget flag, $3 mode
walk() {
  if [ -L "$1" ]; then
    if [ "$3" = delete ]; then
      if rm -f -- "$1"; then note_removed "$1"; else fail=1; echo "NORMALIZE_ERROR: cannot remove link $(rel "$1")"; fi
    elif [ "$3" = report ]; then
      nrep=$((nrep+1)); echo "QUARANTINE_REPORT: link $(rel "$1") (not modified)"
    else
      found=$((found+1))
    fi
    return 0
  fi
  [ -e "$1" ] || return 0
  if [ -f "$1" ]; then handle "$1" "$2" "$3" "$H/.claude"; return 0; fi
  [ -d "$1" ] || return 0
  rr=$(readlink -f -- "$1") || { fail=1; return 0; }
  list=$(mktemp) || { fail=1; return 0; }
  find "$1" -mindepth 1 \( -type f -o -type l \) -print0 > "$list" 2>/dev/null || { fail=1; echo "NORMALIZE_ERROR: cannot traverse $(rel "$1")"; }
  while IFS= read -r -d '' p; do handle "$p" "$2" "$3" "$rr"; done < "$list"
  rm -f "$list"
}
if [ -L "$H/.nuget" ]; then fail=1; echo "NORMALIZE_ERROR: ~/.nuget is a symbolic link"; fi
# an agent is active when its package lock is held (read from /proc/locks, which never acquires) OR any process carries HASM_AGENT_PACKAGE=<pkg> in its environment (an orphaned child of a crashed supervisor)
agent_active() {
  pk="$1"; lf="$2"
  if [ -f "$lf" ] && [ ! -L "$lf" ]; then
    ino=$(stat -c %i -- "$lf" 2>/dev/null)
    if [ -n "$ino" ] && grep -E "FLOCK +[A-Z]+ +WRITE [0-9]+ [0-9a-f]+:[0-9a-f]+:$ino " /proc/locks >/dev/null 2>&1; then return 0; fi
  fi
  for e in /proc/[0-9]*/environ; do
    if tr '\0' '\n' < "$e" 2>/dev/null | grep -qx "HASM_AGENT_PACKAGE=$pk"; then return 0; fi
  done
  return 1
}
# trees: ~/.claude and ~/.claude.json (shared: report-only while a live agent exists), ~/.nuget/NuGet, and every agent's own claude-home (report-only while that agent is active)
specs=".claude:0:S .claude.json:0:S .nuget/NuGet:1:N"
for ch in "$H"/hasm-local/agents/*/claude-home; do
  [ -d "$ch" ] || continue
  specs="$specs ${ch#"$H"/}:0:A"
done
for mode in delete check; do
  for spec in $specs; do
    sp="${spec%%:*}"; rest="${spec#*:}"; nug="${rest%%:*}"; kind="${rest#*:}"; m="$mode"
    case "$kind" in
      S) [ "$live" = 1 ] && m=report;;
      A) pkg="$(basename -- "$(dirname -- "$sp")")"; lf="$H/hasm-local/locks/pkg-$pkg.lock"
         if agent_active "$pkg" "$lf"; then m=report; fi;;
    esac
    [ "$m" = report ] && [ "$mode" = check ] && continue
    walk "$H/$sp" "$nug" "$m"
  done
  if [ "$mode" = delete ]; then echo "NORMALIZE: scanned=$scanned removed=$nrem reported=$nrep live-agent=$live files:${removed:- none}"; scanned=0; fi
done
if [ "$fail" = 0 ] && [ "$found" = 0 ]; then echo NORMALIZED_OK; else echo "NORMALIZE_FAIL: unresolved=$found errors=$fail"; exit 1; fi
'@

function Normalize-Runtime {
  $r = Wsl-Script $NormalizeRuntimeState $U
  Write-Host $r
  if ($r -notmatch 'NORMALIZED_OK') { Fail 'runtime-state normalisation failed (NORMALIZE_FAIL); nothing was launched' }
}

function Wsl-List-Running {
  $o = & wsl.exe -l --running -q
  if ($LASTEXITCODE -ne 0) { throw 'wsl --list --running failed' }
  return @(($o | ForEach-Object { ($_ -replace "`0", '').Trim() }) | Where-Object { $_ })
}
# Process probe (bash, no node needed): CLEAR only when /proc is readable and no console of any launcher and no process working inside an agent workspace exists.
$AgentProbeScript = @'
set -u
H="${HOME:?}"; R="$H/hasm-local"; me=$$; busy=0; listed=0; unreadable=0
[ -r /proc/self/stat ] && [ -d /proc ] || { echo "AGENT_PROBE: UNKNOWN (cannot read /proc)"; exit 0; }
# parent chain of this probe (the shell that runs it) is not an agent
skip=" $me "; q=$me; i=0
while [ "$i" -lt 32 ]; do pp=$(awk '{print $4}' "/proc/$q/stat" 2>/dev/null) || break; [ -n "$pp" ] && [ "$pp" != 0 ] || break; skip="$skip$pp "; q=$pp; i=$((i+1)); done
for d in /proc/[0-9]*; do
  pid="${d#/proc/}"; listed=$((listed+1))
  case "$skip" in *" $pid "*) continue;; esac
  [ -d "$d" ] || continue
  cmd=$(tr '\0' ' ' < "$d/cmdline" 2>/dev/null) || { [ -d "$d" ] && unreadable=$((unreadable+1)); continue; }
  case "$cmd" in
    *hasm_console_v[0-9]*.py*|*multi-agent.js*) busy=$((busy+1)); continue;;   # any console of any launcher, anywhere, in any argument form; any core process
  esac
  cwd=$(readlink "$d/cwd" 2>/dev/null) || continue
  case "$cwd" in
    "$R"/kit|"$R"/kit/*|"$R"/locks|"$R"/locks/*|"$R"/.venv|"$R"/.venv/*|"$R"/core*) ;;
    "$R"|"$R"/?*|"$H"/hasm-kit|"$H"/hasm-kit/*) busy=$((busy+1));;   # a build or tool working in a workspace, the kit clone or the local root
  esac
done
[ "$listed" -gt 0 ] || { echo "AGENT_PROBE: UNKNOWN (empty /proc)"; exit 0; }
[ "$unreadable" -eq 0 ] || { echo "AGENT_PROBE: UNKNOWN ($unreadable processes not fully readable)"; exit 0; }
if [ "$busy" -eq 0 ]; then echo "AGENT_PROBE: CLEAR"; else echo "AGENT_PROBE: BUSY $busy"; fi
'@
function Probe-Agents {
  try {
    $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($AgentProbeScript -replace "`r", '')))
    $o = & wsl.exe -d $Worker -u $U -- sh -c ('echo ' + $b64 + ' | base64 -d | bash')
    if ($LASTEXITCODE -ne 0) { return 'AGENT_PROBE: UNKNOWN (probe failed)' }
    return ($o -join "`n")
  } catch { return 'AGENT_PROBE: UNKNOWN (probe error)' }
}

function Verify-Isolation {
  Info 'verifying isolation of the worker distro'
  # Never terminate the shared distro while ANY agent may be running. The probe is independent of the multi-agent core (an agent of the OLD launcher has no core state):
  # it looks at the processes of the distro itself. Only an explicit CLEAR allows the terminate; any busy state, error or unparsable answer means: do not terminate (fail closed).
  $running = $false
  try { $running = ($Worker -in (Wsl-List-Running)) } catch { $running = $true }
  if (-not $running) { Info ($Worker + ' is not running; nothing to terminate (wsl.conf applies at its next start)') }
  elseif ($Launch) { Info 'a launch never terminates the distro (non-destructive start; other agents keep running)' }
  else {
    $probe = Probe-Agents
    if ($probe -match 'AGENT_PROBE: CLEAR') { Info 'no agent process in HASM-Worker; restarting the distro so that wsl.conf applies'; & wsl.exe --terminate $Worker | Out-Null }
    else { Info ('NOT terminating ' + $Worker + ' (' + $probe.Trim() + '): an agent may be running. If the effective-interop test below fails, finish or stop that agent yourself and re-run this setup.') }
  }
  Normalize-Runtime
  $chk = @'
set -u
fail=0
bad() { echo "ISOLATION_FAIL: $1"; fail=1; }
# actual Windows mounts (9p/drvfs with a drive-letter source), not directory presence; /mnt/wsl and /mnt/wslg are WSL system mounts
win=$(findmnt -rn -o SOURCE,FSTYPE,TARGET 2>/dev/null | awk '$1 ~ /^[A-Za-z]:/ || $2 == "drvfs" {print $3}' | tr '\n' ' ')
[ -z "$win" ] || bad "Windows drive mounted: $win"
for d in /mnt/*; do [ -e "$d" ] || continue; case "$d" in /mnt/wsl|/mnt/wslg) continue;; esac; { [ -z "$(ls -A "$d" 2>/dev/null)" ] && ! mountpoint -q "$d"; } || bad "residual /mnt entry is not an empty plain directory: $d"; done
[ "$(id -un)" = "__U__" ] || bad "default user is $(id -un)"
# the kernel registration is shared by the whole WSL VM and may still read "enabled"; the effective behaviour is tested from PowerShell below
echo "INFO: binfmt WSLInterop: $(head -1 /proc/sys/fs/binfmt_misc/WSLInterop 2>/dev/null || echo absent)"
case " $(id -nG) " in *" sudo "*|*" docker "*|*" lxd "*|*" admin "*|*" wheel "*|*" root "*) bad "privileged group membership: $(id -nG)";; esac
if command -v sudo >/dev/null 2>&1 && sudo -n true >/dev/null 2>&1; then bad "passwordless sudo works"; fi
command -v cmd.exe >/dev/null 2>&1 && bad "cmd.exe is on PATH"
command -v powershell.exe >/dev/null 2>&1 && bad "powershell.exe is on PATH"
for p in .ssh .config/gh .git-credentials .netrc .npmrc .docker .aws .azure .kube .gnupg .config/gcloud .vscode-server; do
  [ ! -e "$HOME/$p" ] || bad "credential location still present: ~/$p"
done
[ -z "$(git config --global --get-regexp '^credential' 2>/dev/null)" ] || bad "global git credential configuration present"
[ -z "$(env | grep -c '^ANTHROPIC' | grep -v '^0$')" ] || bad "an ANTHROPIC variable is set without forwarding"
hits=$( { find "$HOME" -maxdepth 1 -type f -name '.*' ; find "$HOME" -maxdepth 5 -path '*/.git/config' -type f ; } 2>/dev/null | xargs -r grep -lE 'ghp_[A-Za-z0-9]{20}|github_pat_|sk-ant-|://[^/@ ]+:[^/@ ]+@' 2>/dev/null | head -5)
[ -z "$hits" ] || bad "possible embedded credentials in: $hits"
[ "$fail" = 0 ] && echo ISOLATION_OK
'@
  $chk = $chk.Replace('__U__', $U)
  $r = Wsl-Script $chk $U
  Write-Host $r
  if ($r -notmatch 'ISOLATION_OK') { Fail 'isolation verification failed (see ISOLATION_FAIL lines above); nothing was launched' }
  # effective interop test: place a harmless Windows executable in the distro and try to run it; it must NOT run
  $src = Join-Path $env:SystemRoot 'System32\whoami.exe'
  $dest = $null
  foreach ($unc in ('\\wsl.localhost\' + $Worker + '\tmp'), ('\\wsl$\' + $Worker + '\tmp')) { if (Test-Path $unc) { $dest = $unc; break } }
  if (-not $dest) { Fail 'cannot reach the distro file system from Windows to run the effective interop test (fail closed)' }
  $isoName = 'hasm-iso-test-' + [guid]::NewGuid().ToString('N') + '.exe'   # unique per launch: concurrent launches never delete each other's file
  Copy-Item $src (Join-Path $dest $isoName) -Force
  $t = Wsl-Script ('chmod +x /tmp/' + $isoName + '; out=$(/tmp/' + $isoName + ' 2>&1); rc=$?; rm -f /tmp/' + $isoName + '; echo "EXEC_RC=$rc"; echo "EXEC_OUT=$out"') $U
  Write-Host $t
  if ($t -notmatch 'EXEC_RC=(\d+)' -or [int]$Matches[1] -eq 0 -or $t -match [regex]::Escape($env:USERNAME)) { Fail 'EFFECTIVE INTEROP: a Windows executable ran inside HASM-Worker; interop is not disabled (nothing was launched)' }
  Info 'effective interop test: a Windows executable cannot be run from the distro'
  # the key must reach the distro through WSLENV only, with interop disabled
  if (-not $env:ANTHROPIC_API_KEY) {
    $sec = Read-Host -AsSecureString 'Dedicated, spend-limited ANTHROPIC_API_KEY (held in this process only, never written to disk)'
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
    try { $env:ANTHROPIC_API_KEY = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
  }
  if (-not $env:ANTHROPIC_API_KEY) { Fail 'no ANTHROPIC_API_KEY provided' }
  $k = Wsl-Script 'if [ -n "${ANTHROPIC_API_KEY:-}" ]; then echo KEY_FORWARDED; else echo KEY_MISSING; fi' $U $true
  if ($k -notmatch 'KEY_FORWARDED') { Fail 'the API key was not forwarded into the distro (WSLENV)' }
  Info 'isolation OK, key forwarded (not printed)'
}


# ---------- packages (allowed paths come from the assignment; the brief is read from the ref given by -BriefRef) ----------
$AllowedM1 = @('src/backend/Hasm.Infrastructure/Reporting/*', 'src/backend/Hasm.Infrastructure/Inventory/*Report*', 'src/backend/Hasm.Infrastructure/Costing/*Report*', 'src/backend/Hasm.Infrastructure/Updates/*', 'src/backend/Hasm.Api/Company/*Report*', 'src/backend/Hasm.Admin/*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Report*', 'tests/integration/Hasm.Database.IntegrationTests/*Report*', 'tests/integration/Hasm.Database.IntegrationTests/*Update*', 'docs/api-contracts/*', 'docs/PHASE-3.8E*.md', 'docs/PHASE-3.23.md', 'docs/PHASE-4.4.md', 'docs/evidence/lw-m1/*')
$AllowedM2 = @('src/backend/Hasm.Infrastructure/Receivables/*', 'src/backend/Hasm.Infrastructure/Sales/CreditLimitSeam.cs', 'src/backend/Hasm.Infrastructure/Licensing/*', 'src/backend/Hasm.Infrastructure/Inventory/*Tracking*', 'src/backend/Hasm.Infrastructure/Costing/*Tracking*', 'src/backend/Hasm.Api/Company/*Receivable*', 'src/backend/Hasm.Api/Company/*OpenItem*', 'src/backend/Hasm.Api/Company/*Credit*', 'src/backend/Hasm.Api/Licensing/*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Receivable*', 'tests/integration/Hasm.Api.Tests/*Credit*', 'tests/integration/Hasm.Database.IntegrationTests/*Receivable*', 'tests/integration/Hasm.Database.IntegrationTests/*Credit*', 'tests/integration/Hasm.Database.IntegrationTests/*Tracking*', 'tests/integration/Hasm.Database.IntegrationTests/*Licence*', 'docs/api-contracts/*', 'docs/PHASE-3.17.md', 'docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md', 'docs/PHASE-4.2-L4B*.md', 'docs/evidence/lw-m2/*')
$AllowedM3 = @('src/backend/Hasm.Infrastructure/Recurring/*', 'src/backend/Hasm.Infrastructure/BankReconciliation/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/*', 'src/backend/Hasm.Api/Company/*Recurring*', 'src/backend/Hasm.Api/Company/*Reconciliation*', 'src/backend/Hasm.Api/Company/*PrintTemplate*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Recurring*', 'tests/integration/Hasm.Api.Tests/*Reconciliation*', 'tests/integration/Hasm.Api.Tests/*PrintTemplate*', 'tests/integration/Hasm.Database.IntegrationTests/*Recurring*', 'tests/integration/Hasm.Database.IntegrationTests/*Reconciliation*', 'tests/integration/Hasm.Database.IntegrationTests/*PrintTemplate*', 'docs/api-contracts/*', 'docs/PHASE-3.20*.md', 'docs/PHASE-3.21*.md', 'docs/PHASE-3.26*.md', 'docs/evidence/lw-m3/*')
$AllowedM4 = @('src/backend/Hasm.Infrastructure/Purchasing/*', 'src/backend/Hasm.Infrastructure/Sales/SalesDocumentService.cs', 'src/backend/Hasm.Infrastructure/Sales/SalesDocumentManagementService.cs', 'src/backend/Hasm.Infrastructure/Sales/SalesModel.cs', 'src/backend/Hasm.Infrastructure/Sales/Sales*Skeleton*', 'src/backend/Hasm.Infrastructure/Commercial/*', 'src/backend/Hasm.Api/Company/*Purchase*', 'src/backend/Hasm.Api/Company/*Sales*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Purchase*', 'tests/integration/Hasm.Api.Tests/*Sales*', 'tests/integration/Hasm.Database.IntegrationTests/*Purchase*', 'tests/integration/Hasm.Database.IntegrationTests/*Sales*', 'docs/api-contracts/*', 'docs/PHASE-3.15.md', 'docs/PHASE-3.16.md', 'docs/evidence/lw-m4/*')
# LW-M6 (report endpoints and exports 3.23/3.8E/3.17/3.19, report designer backend 3.25, e2e scenarios): the allowed-paths section of origin/docs/lw-next-packages:docs/local-worker/ASSIGNMENT-LW-M6.md (head f32361de).
# Its prose abbreviates file names, so the list is spelled out here (not parsed); the assignment file stays the authority and a change there needs a matching edit here.
$AllowedM6 = @('src/backend/Hasm.Api/Company/OperationalReport*', 'src/backend/Hasm.Api/Company/StockValuation*', 'src/backend/Hasm.Api/Company/ReceivablesStatement*', 'src/backend/Hasm.Api/Company/ChequeReport*', 'src/backend/Hasm.Api/Company/ReportDesigner*', 'src/backend/Hasm.Api/Program.cs', 'src/backend/Hasm.Infrastructure/Reporting/*', 'src/backend/Hasm.Infrastructure/Inventory/*Valuation*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Database.IntegrationTests/*', 'tests/integration/Hasm.Api.Tests/*', 'src/frontend/e2e-fullstack/specs/*', 'docs/api-contracts/report-designer.md', 'docs/api-contracts/operational-reports.md', 'docs/api-contracts/stock-valuation-export.md', 'docs/api-contracts/receivables-statement.md', 'docs/api-contracts/cheque-report.md', 'docs/E2E-FULLSTACK.md', 'docs/evidence/lw-m6/*')
# LW-M12 (consolidated M-A print API, M-B reconciliation/recurring API, M-C load harness, M-D install executors): the UNION of the allowed-paths of origin/docs/lw-m12-package ASSIGNMENT-LW-M12.md (same list as the standalone variant 4a7141b1).
$AllowedM12 = @('src/backend/Hasm.Infrastructure/PrintTemplates/Layout/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Barcode/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Documents/*', 'src/backend/Hasm.Api/Company/PrintEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintTemplateEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintSetup.cs', 'tests/unit/Hasm.Infrastructure.Tests/Print*.cs', 'tests/unit/Hasm.Infrastructure.Tests/Barcode*.cs', 'tests/integration/Hasm.Database.IntegrationTests/DocumentPrint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/PrintEndpoint*.cs', 'tests/integration/Hasm.Api.Tests/Print*.cs', 'docs/api-contracts/print-templates.md', 'src/backend/Hasm.Api/Company/BankReconciliationEndpoints.cs', 'src/backend/Hasm.Api/Company/BankReconciliationApiSetup.cs', 'src/backend/Hasm.Api/Company/RecurringEndpoints.cs', 'src/backend/Hasm.Api/Company/RecurringApiSetup.cs', 'src/backend/Hasm.Infrastructure/BankReconciliation/Api/*', 'src/backend/Hasm.Infrastructure/Recurring/Api/*', 'tests/unit/Hasm.Infrastructure.Tests/BankReconciliationApi*.cs', 'tests/unit/Hasm.Infrastructure.Tests/RecurringApi*.cs', 'tests/integration/Hasm.Database.IntegrationTests/BankReconciliationEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/ReconciliationIsolation*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringIsolation*.cs', 'tests/integration/Hasm.Api.Tests/BankReconciliationApi*.cs', 'tests/integration/Hasm.Api.Tests/RecurringApi*.cs', 'docs/api-contracts/bank-reconciliation.md', 'docs/api-contracts/recurring-documents.md', 'tools/loadtest/stage3.js', 'tools/loadtest/lib/stage3/*', 'tools/loadtest/tests/stage3-*.test.js', 'docs/PERF-LOAD-STAGE3.md', 'src/backend/Hasm.Infrastructure/Installer/Execution/*', 'src/backend/Hasm.Infrastructure/Installer/Uninstall/*', 'src/backend/Hasm.Infrastructure/Diagnostics/SupportBundleDataSource.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchWorker.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchRegistration.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallTransaction*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallFailure*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallPreservation*.cs', 'tests/unit/Hasm.Infrastructure.Tests/SupportBundleDataSource*.cs', 'tests/unit/Hasm.Infrastructure.Tests/AlertDispatch*.cs', 'tests/integration/Hasm.Database.IntegrationTests/SupportBundleDataSource*.cs', 'docs/evidence/lw-m12/*')
# Editable = existing files inside a new-files-only area that the package may update (exact paths); AddOnly = files that may only receive added Map.../Add... registration lines (finish.sh checks the diff).
# Cloud-owned integration points (PermissionCatalog.cs, the backend.yml registry, errorCodes.test.ts) are in NO package: Local writes requests/notes, Cloud edits them at integration.
# These areas (all tests, API contracts, e2e specs) receive NEW files only (finish.sh --newonly refuses a modified existing file there); the core never treats them as an overlap between packages.
$NewOnly = @('tests/*', 'docs/api-contracts/*', 'src/frontend/e2e-fullstack/specs/*')
$Pkgs = @{
  'LW-M1' = @{ Status = 'retired'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M1.md'; Allowed = $AllowedM1; Phases = '(3.8E, then 3.23, then 4.4)'; Dir = 'lw-m1' }
  'LW-M2' = @{ Status = 'retired'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M2.md'; Allowed = $AllowedM2; Phases = '(P1 3.17 R4/R5, then P2 3.8C S2.0, then P3 4.2 L4b/L4c)'; Dir = 'lw-m2' }
  'LW-M3' = @{ Status = 'retired'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M3.md'; Allowed = $AllowedM3; Phases = '(P1 3.21, then P2 3.20, then P3 3.26, then P4 5.1 plan)'; Dir = 'lw-m3' }
  'LW-M4' = @{ Status = 'retired'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M4.md'; Allowed = $AllowedM4; Phases = '(P1 3.15 S3, then P2 3.16 S3, then P3 contracts and PG tests)'; Dir = 'lw-m4' }
  'LW-M6' = @{ Status = 'retired'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M6.md'; Allowed = $AllowedM6; Editable = @('docs/api-contracts/operational-reports.md', 'docs/api-contracts/stock-valuation-export.md'); AddOnly = @('src/backend/Hasm.Api/Program.cs'); Phases = '(P1-P4 report endpoints/exports 3.23 3.8E 3.17 3.19, P5 3.25 report designer backend, P6 e2e scenarios)'; Dir = 'lw-m6' }
  'LW-M12' = @{ Status = 'active'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M12.md'; Allowed = $AllowedM12; Phases = '(M-A LW-M8 print API, M-B LW-M9 reconciliation/recurring API, M-C LW-M10 load harness, M-D LW-M11 install executors; milestone by milestone, in this order)'; Dir = 'lw-m12' }
  # Status: active (launchable/running) | retired (delivered or closed: excluded from the overlap checks by multi-agent.js --table packages.json and by package-plan.js; running workspaces and legacy agents stay protected) | gated (not launchable). The same table is scripts/ops/local-worker/packages.json (the Cloud pre-validation reads it): keep both in step.
  # gated: not launchable until the lead splits LW-M12 (stop it first) and flips Status/Gated after `package-plan.js --packages LW-M8,LW-M9,LW-M10,LW-M11` exits 0
  'LW-M8' = @{ Status = 'gated'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M8.md'; Allowed = @('src/backend/Hasm.Infrastructure/PrintTemplates/Layout/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Barcode/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Documents/*', 'src/backend/Hasm.Api/Company/PrintEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintTemplateEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintSetup.cs', 'tests/unit/Hasm.Infrastructure.Tests/Print*.cs', 'tests/unit/Hasm.Infrastructure.Tests/Barcode*.cs', 'tests/integration/Hasm.Database.IntegrationTests/DocumentPrint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/PrintEndpoint*.cs', 'tests/integration/Hasm.Api.Tests/Print*.cs', 'docs/api-contracts/print-templates.md', 'docs/evidence/lw-m8/*'); Phases = '(gated)'; Dir = 'lw-m8'; Gated = $true }
  'LW-M9' = @{ Status = 'gated'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M9.md'; Allowed = @('src/backend/Hasm.Api/Company/BankReconciliationEndpoints.cs', 'src/backend/Hasm.Api/Company/BankReconciliationApiSetup.cs', 'src/backend/Hasm.Api/Company/RecurringEndpoints.cs', 'src/backend/Hasm.Api/Company/RecurringApiSetup.cs', 'src/backend/Hasm.Infrastructure/BankReconciliation/Api/*', 'src/backend/Hasm.Infrastructure/Recurring/Api/*', 'tests/unit/Hasm.Infrastructure.Tests/BankReconciliationApi*.cs', 'tests/unit/Hasm.Infrastructure.Tests/RecurringApi*.cs', 'tests/integration/Hasm.Database.IntegrationTests/BankReconciliationEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/ReconciliationIsolation*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringIsolation*.cs', 'tests/integration/Hasm.Api.Tests/BankReconciliationApi*.cs', 'tests/integration/Hasm.Api.Tests/RecurringApi*.cs', 'docs/api-contracts/bank-reconciliation.md', 'docs/api-contracts/recurring-documents.md', 'docs/evidence/lw-m9/*'); Phases = '(gated)'; Dir = 'lw-m9'; Gated = $true }
  'LW-M10' = @{ Status = 'gated'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M10.md'; Allowed = @('tools/loadtest/stage3.js', 'tools/loadtest/lib/stage3/*', 'tools/loadtest/tests/stage3-*.test.js', 'docs/PERF-LOAD-STAGE3.md', 'docs/evidence/lw-m10/*'); Phases = '(gated)'; Dir = 'lw-m10'; Gated = $true }
  'LW-M11' = @{ Status = 'gated'; Brief = 'docs/local-worker/ASSIGNMENT-LW-M11.md'; Allowed = @('src/backend/Hasm.Infrastructure/Installer/Execution/*', 'src/backend/Hasm.Infrastructure/Installer/Uninstall/*', 'src/backend/Hasm.Infrastructure/Diagnostics/SupportBundleDataSource.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchWorker.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchRegistration.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallTransaction*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallFailure*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallPreservation*.cs', 'tests/unit/Hasm.Infrastructure.Tests/SupportBundleDataSource*.cs', 'tests/unit/Hasm.Infrastructure.Tests/AlertDispatch*.cs', 'tests/integration/Hasm.Database.IntegrationTests/SupportBundleDataSource*.cs', 'docs/evidence/lw-m11/*'); Phases = '(gated)'; Dir = 'lw-m11'; Gated = $true }
}
if (-not $Pkgs.ContainsKey($Package)) { Fail ('unknown package ' + $Package + '; known: ' + (($Pkgs.Keys | Sort-Object) -join ', ')) }
$Pk = $Pkgs[$Package]
if ($Pk.Status -eq 'retired') { Write-Host ('NOTE: ' + $Package + ' is retired (delivered): it only resumes an unfinished workspace and is excluded from the overlap checks of other packages') }
if ($Pk.Gated) { Fail ($Package + ' is gated: it cannot be launched until PR #794 is on main and its allow-list is added to the package table') }
$ws = '/home/' + $U + '/hasm-local/' + $Package
$FirstMessage = 'Start package ' + $Package + ': read .local-worker/TASK.md and the allocation policy appended below it; work phase by phase ' + $Pk.Phases + ' writing PLAN.md for each, keep docs/evidence/' + $Pk.Dir + '/STATE.md current, record blockers in NEEDS.md and continue, finish with the metrics and ALL_TASKS_COMPLETE.'
# the scope arguments, identical for setup.sh, the core's rescope and the core's start (the core refuses a workspace whose recorded scope differs)
$ScopeArgs = (($Pk.Allowed | ForEach-Object { "--allowed '" + $_ + "'" }) + ($NewOnly | ForEach-Object { "--newonly '" + $_ + "'" }) + (@($Pk.Editable) | Where-Object { $_ } | ForEach-Object { "--editable '" + $_ + "'" }) + (@($Pk.AddOnly) | Where-Object { $_ } | ForEach-Object { "--addonly '" + $_ + "'" })) -join ' '
$sfx = if ($Package -eq 'LW-M1') { '' } else { ':' + $Package }

function Prepare-Package {
  # 1. EVERY launch: refresh the kit and the pinned core under kit.lock (idempotent, atomic). Missing core or unreadable ref stops the launch (fail closed).
  $kit = @'
set -e
mkdir -p ~/hasm-local/locks; f=~/hasm-local/locks/kit.lock; [ ! -L "$f" ] || { echo "KIT_LOCK_IS_SYMLINK"; exit 3; }
exec 7>>"$f"; flock -w 300 7   # the shared kit clone is updated by one launch at a time
[ -d ~/hasm-kit/.git ] || { echo "KIT_MISSING: ~/hasm-kit is not a git clone in this distro"; exit 3; }
[ -x ~/hasm-local/.venv/bin/python ] || { echo "VENV_MISSING: ~/hasm-local/.venv"; exit 3; }
git -C ~/hasm-kit remote set-url origin https://github.com/salem2020s/hasm.git
git -C ~/hasm-kit fetch -q origin main
# fetch exactly the named ref (a full sha, or a branch into its remote-tracking name); a failure stops the launch (fail closed), a stale ref is never used silently
for r in "__REF__" "__COREREF__"; do
  case "$r" in
    origin/main) ;;
    [0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f]*) git -C ~/hasm-kit fetch -q origin "$r" || { echo "REF_FETCH_FAILED: $r"; exit 3; };;
    origin/*) git -C ~/hasm-kit fetch -q origin "+refs/heads/${r#origin/}:refs/remotes/origin/${r#origin/}" || { echo "REF_FETCH_FAILED: $r"; exit 3; };;
    *) echo "REF_UNSUPPORTED: $r (use origin/<branch> or a sha)"; exit 3;;
  esac
done
git -C ~/hasm-kit checkout -q --detach origin/main
t=$(mktemp ~/__PKG__-brief.XXXXXX)
{ git -C ~/hasm-kit show "__REF__:__BRIEF__"; git -C ~/hasm-kit show origin/main:docs/LOCAL-WORKER-ALLOCATION.md; } > "$t" && mv -f "$t" ~/__PKG__-brief.md
sha=$(git -C ~/hasm-kit rev-parse --verify "__COREREF__^{commit}") || { echo "CORE_REF_MISSING: __COREREF__"; exit 3; }
d=~/hasm-local/core-${sha:0:12}
if [ ! -d "$d" ]; then
  n=$(mktemp -d ~/hasm-local/.core-new.XXXXXX)
  git -C ~/hasm-kit archive "$sha" scripts/ops/local-worker scripts/ops/local-sdk/console | tar -x -C "$n" || { rm -rf "$n"; echo "CORE_FILES_MISSING in __COREREF__"; exit 3; }
  chmod -R a-w "$n"   # the pinned copy is read-only (the same uid can still change modes; nothing runs it as another user)
  mv -T "$n" "$d"
fi
ln -sfn "core-${sha:0:12}" ~/hasm-local/.core.lnk.$$ && mv -T ~/hasm-local/.core.lnk.$$ ~/hasm-local/core
test -f ~/hasm-local/core/scripts/ops/local-worker/multi-agent.js || { echo "CORE_MISSING"; exit 3; }
# shared kit files (finish.sh, console) are replaced atomically under setup.lock; a running agent never reads a half-written file
sl=~/hasm-local/locks/setup.lock; [ ! -L "$sl" ] || exit 3; exec 9>>"$sl"; flock -w 300 9
mkdir -p ~/hasm-local/kit/tasks
# finish.sh (the earlier name) is NEVER overwritten: a workspace of the earlier launcher (a live agent) keeps the script it started with; new workspaces use finish-v2.sh
for pair in "scripts/ops/local-worker/finish.sh:finish-v2.sh" "scripts/ops/local-sdk/console/hasm_console_v07.py:hasm_console_v07.py"; do
  install -m 0644 ~/hasm-local/core/"${pair%%:*}" ~/hasm-local/kit/."${pair##*:}".new.$$ && mv -f ~/hasm-local/kit/."${pair##*:}".new.$$ ~/hasm-local/kit/"${pair##*:}"
done
echo "KIT_READY brief from __REF__ ($(wc -l < ~/__PKG__-brief.md) lines), core __COREREF__ pinned at ${sha:0:12}, kit at $(git -C ~/hasm-kit rev-parse --short HEAD)"
'@
  $kit = $kit.Replace('__REF__', $BriefRef).Replace('__COREREF__', $CoreRef).Replace('__BRIEF__', $Pk.Brief).Replace('__PKG__', $Package)
  Write-Host (Wsl-Script $kit $U)
  # 2. Package-level steps run under the per-package preparation lock and refuse while the package is active (two launches of one package never prepare at the same time)
  $prep = @'
mkdir -p ~/hasm-local/locks
pl=~/hasm-local/locks/prep-__PKG__.lock; kl=~/hasm-local/locks/pkg-__PKG__.lock
for f in "$pl" "$kl"; do [ ! -L "$f" ] || { echo "LOCK_IS_SYMLINK $f"; exit 3; }; done
exec 6>>"$pl"; flock -w 900 6 || { echo "PREP_BUSY __PKG__"; exit 3; }
exec 5>>"$kl"; flock -n 5 || { echo "PACKAGE_ACTIVE: __PKG__ is running; nothing prepared"; exit 3; }
exec 5>&-
'@.Replace('__PKG__', $Package)
  if (-not (Done ('workspace' + $sfx))) {
    $args2 = $ScopeArgs
    $wsx = @'
set -e
if [ -f ~/hasm-local/__PKG__/.local-worker/TASK.md ]; then echo "WORKSPACE_EXISTS (kept)"; else
  bash ~/hasm-local/core/scripts/ops/local-worker/setup.sh --task __PKG__ --no-venv --brief ~/__PKG__-brief.md __ALLOWED__
fi
test -f ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_MISSING"; exit 3; }
grep -q -- '--autocontinue' ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_TOO_OLD (no --autocontinue)"; exit 3; }
echo WORKSPACE_READY
'@
    Write-Host (Wsl-Script ($prep + $wsx.Replace('__ALLOWED__', $args2).Replace('__PKG__', $Package)) $U)
    Mark ('workspace' + $sfx)
  }
  if (-not (Done ('restored' + $sfx))) {
    Info 'restoring dependencies (dotnet restore, under the heavy-build mutex)'
    Write-Host (Wsl-Script ($prep + 'set -e; cd ~/hasm-local/' + $Package + ' && node ' + $Core + ' with-lock --kind heavy --root ' + $LocalRoot + ' --package ' + $Package + ' -- dotnet restore src/backend/Hasm.slnx && echo RESTORED') $U)
    Mark ('restored' + $sfx)
  }
  # a workspace prepared by an earlier launcher: narrow its recorded scope (never widens; refuses a running package; the workspace is never deleted). A refusal (exit 9) stops the launch.
  Write-Host (Wsl-Script ('if [ -f ~/hasm-local/kit/tasks/' + $Package + '.allowed ] && [ ! -f ~/hasm-local/kit/tasks/' + $Package + '.deny ]; then node ' + $Core + ' rescope --root ' + $LocalRoot + ' --package ' + $Package + ' ' + $ScopeArgs + ' || exit 9; fi; echo SCOPE_CHECKED') $U)
}

# ---------- status mode (read-only) ----------
if ($Status) {
  if ($Worker -notin (Wsl-List)) { Fail ($Worker + ' is not installed') }
  Write-Host (Wsl-Script ('[ -f ' + $Core + ' ] && node ' + $Core + ' status --root ' + $LocalRoot + ' || echo "multi-agent core not present in the kit yet (no agent has been launched with it)"') $U)
  exit 0
}

# ---------- launch mode ----------
if ($Launch) {
  foreach ($s in 'imported', 'configured', 'scrubbed', 'hardened') { if (-not (Done $s)) { Fail ('setup is not complete (missing step: ' + $s + '); run the setup command first') } }
  # The agent runs under the multi-agent core: per-package/slot lock, overlap refusal against active packages and COORDINATION.md (l), per-agent state/log/outbox/claude-home dirs.
  $coreCmd = 'node ' + $Core + ' start --root ' + $LocalRoot + ' --package ' + $Package + ' --slot ' + $AgentSlot + ' --require-scope --coordination /home/' + $U + '/hasm-kit/docs/COORDINATION.md ' + $ScopeArgs + ' -- '
  Verify-Isolation
  Prepare-Package
  Normalize-Runtime
  $run = $coreCmd + $py + ' ' + $console + ' --supervised --workdir ' + $ws + ' --autocontinue unlimited'
  $Host.UI.RawUI.WindowTitle = 'HASM Claude Local ' + $Package + ' (slot ' + $AgentSlot + ')'
  Info ('starting Claude Local on ' + $Package + ' (unlimited auto-continue, no application-level budget cap; the only bound is your key limit). /finish delivers.')
  $old = $env:WSLENV; $env:WSLENV = 'ANTHROPIC_API_KEY/u'
  try {
    if ($Interactive) {
      $icmd = $coreCmd + $py + ' ' + $console + ' --supervised --workdir ' + $ws + ' --autocontinue unlimited'
      & wsl.exe -d $Worker --cd $ws --exec bash -c $icmd
    } else {
      $fm = $FirstMessage.Replace("'", '')
      $cmd = "(printf '%s\n' '" + $fm + "'; cat) | " + $run
      $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($cmd))
      & wsl.exe -d $Worker --cd $ws --exec bash -c ('echo ' + $b64 + ' | base64 -d | bash')
    }
  } finally { $env:WSLENV = $old }
  exit $LASTEXITCODE
}

# ---------- setup mode ----------
if (-not (Test-Path $Root)) { New-Item -ItemType Directory -Force $Root | Out-Null }
# the directory (and so the temporary archive, which may contain credentials) is owner-only
& icacls.exe $Root /inheritance:r /grant:r ($env:USERDOMAIN + '\' + $env:USERNAME + ':(OI)(CI)F') | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'could not restrict access to the setup directory' }
Set-Content -Path (Join-Path $Root 'linux-user.txt') -Value $U

# 1. disk space (before exporting)
if (-not (Done 'exported') -and -not (Done 'imported')) {
  $vhd = $null
  foreach ($k in Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss' -ErrorAction SilentlyContinue) {
    $p = Get-ItemProperty $k.PSPath
    if ($p.DistributionName -eq $SourceDistro) { $f = (($p.BasePath -replace '^\\\\\?\\', '') + '\ext4.vhdx'); if (Test-Path $f) { $vhd = (Get-Item $f).Length } }
  }
  $need = if ($vhd) { 2 * $vhd + 2GB } else { 60GB }
  $drive = (Get-Item $Root).PSDrive
  $free = $drive.Free
  Info ('free space on ' + $drive.Name + ': ' + [math]::Round($free / 1GB, 1) + ' GB; needed: ' + [math]::Round($need / 1GB, 1) + ' GB' + $(if ($vhd) { '' } else { ' (source size unknown, conservative)' }))
  if ($free -lt $need) { Fail ('not enough free disk space on ' + $drive.Name + ': ' + 'free up space and run the same command again') }
}

# 2. export (protected directory, partial file renamed only on success)
if (-not (Done 'exported') -and -not (Done 'imported')) {
  if ($Worker -in (Wsl-List)) { Fail ($Worker + ' already exists but this setup did not import it; remove it yourself (wsl.exe --unregister ' + $Worker + ') only if it is not needed, then re-run') }
  if (Test-Path $TarPartial) { Remove-Item $TarPartial -Force }
  Info 'exporting the source distro (a few minutes; the distro pauses meanwhile; the original is not changed)'
  & wsl.exe --export $SourceDistro $TarPartial
  if ($LASTEXITCODE -ne 0) { if (Test-Path $TarPartial) { Remove-Item $TarPartial -Force }; Fail 'export failed' }
  Move-Item $TarPartial $Tar -Force
  Mark 'exported'
}

# 3. import, then remove the archive
if (-not (Done 'imported')) {
  if (-not (Test-Path $Tar)) { Fail 'archive missing and the distro was not imported: delete C:\HASM\wsl\setup-state.txt and run again' }
  if ($Worker -in (Wsl-List)) { Fail ($Worker + ' already exists but this setup did not import it; inspect it before re-running') }
  Info 'importing HASM-Worker'
  & wsl.exe --import $Worker (Join-Path $Root $Worker) $Tar
  if ($LASTEXITCODE -ne 0) { Fail 'import failed' }
  Mark 'imported'
}
if (Test-Path $Tar) { Remove-Item $Tar -Force; Info 'temporary archive deleted' }

# 4. wsl.conf in the copy only (other sections kept)
if (-not (Done 'configured')) {
  $conf = @'
set -e
f=/etc/wsl.conf
touch "$f"
awk 'BEGIN{skip=0} /^\[/{skip=($0=="[interop]"||$0=="[automount]"||$0=="[user]")} !skip{print}' "$f" > /tmp/wsl.conf.new
printf '[interop]\nenabled=false\nappendWindowsPath=false\n[automount]\nenabled=false\n[user]\ndefault=__U__\n' >> /tmp/wsl.conf.new
cp /tmp/wsl.conf.new "$f"
echo CONFIG_WRITTEN
cat "$f"
'@
  Write-Host (Wsl-Script $conf.Replace('__U__', $U) 'root')
  Mark 'configured'
}

# 5. credential locations removed in the copy
if (-not (Done 'scrubbed')) {
  $scrub = @'
set -e
for h in /home/__U__ /root; do
  for p in .ssh .config/gh .git-credentials .netrc .claude .npmrc .nuget/NuGet .docker .aws .azure .kube .gnupg .config/gcloud .config/claude .vscode-server .bash_history .python_history; do rm -rf "$h/$p"; done
  for r in .bashrc .profile .bash_profile .zshrc .zprofile; do [ -f "$h/$r" ] && sed -i -E '/^[[:space:]]*(export[[:space:]]+)?[A-Za-z0-9_]*(API_KEY|TOKEN|SECRET|PASSWORD)[A-Za-z0-9_]*=/d' "$h/$r" || true; done
  [ -f "$h/.gitconfig" ] && git config --file "$h/.gitconfig" --remove-section credential 2>/dev/null || true
done
chown -R __U__: /home/__U__ 2>/dev/null || true
echo SCRUBBED
'@
  Write-Host (Wsl-Script $scrub.Replace('__U__', $U) 'root')
  Mark 'scrubbed'
}

# 5b. unnecessary privileges removed in the copy only (resumable; also runs on setups made by an earlier version)
if (-not (Done 'hardened')) {
  $hard = @'
set -e
for g in sudo docker lxd admin wheel; do getent group "$g" >/dev/null 2>&1 && gpasswd -d __U__ "$g" >/dev/null 2>&1 || true; done
for f in /etc/sudoers.d/*; do [ -f "$f" ] && grep -qE '(^|[[:space:]])__U__[[:space:]]' "$f" && rm -f "$f" || true; done
for d in /mnt/*; do case "$d" in /mnt/wsl|/mnt/wslg) continue;; esac; [ -d "$d" ] && ! mountpoint -q "$d" && rmdir "$d" 2>/dev/null || true; done
echo "GROUPS: $(id -nG __U__)"
echo HARDENED
'@
  Write-Host (Wsl-Script $hard.Replace('__U__', $U) 'root')
  Mark 'hardened'
}

# 6. isolation check before anything else runs in the copy
Verify-Isolation

Prepare-Package

Write-Host ''
Write-Host 'SETUP COMPLETE. Isolation verified. Launch with this single line:' -ForegroundColor Green
Write-Host '  powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Launch'
Write-Host 'Use a dedicated, spend-limited API key. The model-run code in this distro can still read that key and use the network.'
