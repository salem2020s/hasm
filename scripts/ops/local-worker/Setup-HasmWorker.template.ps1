<#
.SYNOPSIS
  GENERIC one-time, resumable setup and launcher of the dedicated HASM-Worker WSL distro for ONE Cloud-assigned package, with the trusted Broker reservation
  created by the launcher itself BEFORE the model starts. Template (not a per-package file): package id, brief, base SHA and scope are command-line parameters.
.DESCRIPTION
  Windows PowerShell 5.1. Never modifies, unregisters or deletes the source distro or any existing workspace; only the new distro "HASM-Worker" is configured.
  Completed steps are recorded in C:\HASM\wsl\setup-state.txt and skipped on a re-run. Stops at the first genuine error.
  Cloud gives the owner ONE pinned command line per package (Package, BriefRef, BriefPath, BriefSha256, BaseSha, Allowed, Executable, BrokerSha). The launcher
    1. verifies the brief (git show BriefRef:BriefPath) against BriefSha256 and the base SHA against the kit clone,
    2. runs setup.sh with --base <BaseSha> --allowed ... --auto-delivery,
    3. creates the Broker reservation on the Windows side with broker-reserve.js derive-params from ITS OWN parameters, from a clean broker git worktree pinned at
       -BrokerSha (the worker-owned kit scope files are never read; a relaunch renews only an IDENTICAL reservation; any difference is refused),
    4. only then starts the model.
  The owner therefore runs no separate reservation command per package.
  Setup : powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 <pinned parameters from Cloud>
  Launch: the same line plus -Launch.   NOT VERIFIED on Windows by the author (no PowerShell on the authoring machine): see docs/LOCAL-WORKER-P0-BROKER.md.
#>
param(
  [switch]$Launch,
  [switch]$Interactive,
  [switch]$Resume,
  [Parameter(Mandatory)][string]$Package,
  [Parameter(Mandatory)][string]$BriefPath,
  [Parameter(Mandatory)][string]$BriefSha256,
  [Parameter(Mandatory)][string]$BaseSha,
  [Parameter(Mandatory)][string[]]$Allowed,
  [string[]]$Executable = @(),
  [string]$BriefRef = 'origin/main',
  [string]$Phases = '(in the order given by the brief)',
  [Parameter(Mandatory)][string]$BrokerSha,
  [string]$BrokerWorktree = 'C:\HASM\broker-wt',
  [string]$BrokerRoot = 'C:\HASM\broker',
  [int]$ReserveHours = 72,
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
    $o = & wsl.exe -d $Worker -u $user -- sh -c ('echo ' + $b64 + ' | base64 -d | bash --noprofile --norc')
    $code = $LASTEXITCODE
  } finally { $env:WSLENV = $old }
  $txt = ($o -join "`n")
  if ($code -ne 0) { Write-Host $txt; Fail ('script in ' + $Worker + ' failed (exit ' + $code + ')') }
  return $txt
}
function Done([string]$n) { if (Test-Path $State) { return (@(Get-Content $State) -contains $n) } else { return $false } }
function Mark([string]$n) { Add-Content -Path $State -Value $n; Info ('step done: ' + $n) }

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

# Runtime state that the Claude SDK and dotnet legitimately recreate (~/.claude, ~/.claude.json, ~/.nuget/NuGet) is not a leak by presence.
# It is normalised by CONTENT and well-known credential file names: only offending files are deleted, nothing else. Parameterised by $HOME only.
$NormalizeRuntimeState = @'
set -u
H="${HOME:?}"
fail=0; scanned=0; found=0; nrem=0; removed=""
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
  else
    found=$((found+1))
  fi
}
# $1 root path, $2 nuget flag, $3 mode
walk() {
  if [ -L "$1" ]; then
    if [ "$3" = delete ]; then
      if rm -f -- "$1"; then note_removed "$1"; else fail=1; echo "NORMALIZE_ERROR: cannot remove link $(rel "$1")"; fi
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
for mode in delete check; do
  for spec in ".claude:0" ".claude.json:0" ".nuget/NuGet:1"; do
    walk "$H/${spec%:*}" "${spec#*:}" "$mode"
  done
  if [ "$mode" = delete ]; then echo "NORMALIZE: scanned=$scanned removed=$nrem files:${removed:- none}"; scanned=0; fi
done
if [ "$fail" = 0 ] && [ "$found" = 0 ]; then echo NORMALIZED_OK; else echo "NORMALIZE_FAIL: unresolved=$found errors=$fail"; exit 1; fi
'@

function Normalize-Runtime {
  $r = Wsl-Script $NormalizeRuntimeState $U
  Write-Host $r
  if ($r -notmatch 'NORMALIZED_OK') { Fail 'runtime-state normalisation failed (NORMALIZE_FAIL); nothing was launched' }
}

# Safety guard (launch mode only): Verify-Isolation runs "wsl.exe --terminate", which would kill a RUNNING Local session.
# This probe runs INSIDE the worker distro and prints exactly CLEAR only when no console / Agent-SDK / workspace process exists.
# Anything else (BUSY, UNREADABLE, no output, a failing wsl.exe) refuses to continue and terminates nothing (fail closed).
$IdleProbe = @'
set -u
cd / 2>/dev/null || true
PROC="${HASM_PROBE_PROC:-/proc}"
WSROOT="${HOME:-/nonexistent}/hasm-local"
[ -d "$PROC" ] && [ -r "$PROC" ] || { echo "UNREADABLE: process table not readable"; exit 0; }
n=0; busy=""
for d in "$PROC"/[0-9]*; do
  pid="${d##*/}"
  [ "$pid" = "$$" ] && continue
  [ "$pid" = "$PPID" ] && continue
  [ -d "$d" ] || continue
  n=$((n+1))
  # per-argument match (NUL separated); multi-line arguments (such as this script passed to bash -c) are ignored, so the probe never matches itself
  while IFS= read -r -d '' a; do
    case "$a" in
      *$'\n'*) ;;
      */hasm_console_v07.py|hasm_console_v07.py|*claude_agent_sdk*|*claude-agent-sdk*) busy="$busy $pid(arg:${a##*/})";;
    esac
  done < <(cat "$d/cmdline" 2>/dev/null)
  cw=$(readlink "$d/cwd" 2>/dev/null || true)
  case "$cw" in "$WSROOT"|"$WSROOT"/*) busy="$busy $pid(cwd:$cw)";; esac
done
[ "$n" -gt 0 ] || { echo "UNREADABLE: no process enumerated"; exit 0; }
if [ -n "$busy" ]; then echo "BUSY:$busy"; else echo "CLEAR"; fi
exit 0
'@
function Assert-WorkerIdle {
  Info 'checking that no Local session is running in the worker distro (nothing is terminated)'
  $out = ''
  try { $out = Wsl-Script $IdleProbe $U } catch { Fail 'idle probe could not run; refusing to continue (nothing terminated)' }
  $lines = @(($out -split "`n") | ForEach-Object { $_.Trim() } | Where-Object { $_ })
  if (($lines -contains 'CLEAR') -and -not ($lines | Where-Object { $_ -match '^(BUSY|UNREADABLE)' })) { Info 'idle probe: CLEAR'; return }
  Fail ('a Local session or workspace process is running (or the probe is inconclusive): ' + ($lines -join ' | ') + '. NOTHING was terminated or started. Finish it with /finish or wait, then relaunch.')
}

function Verify-Isolation {
  Info 'verifying isolation of the worker distro'
  & wsl.exe --terminate $Worker | Out-Null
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
  Copy-Item $src (Join-Path $dest 'hasm-iso-test.exe') -Force
  $t = Wsl-Script 'chmod +x /tmp/hasm-iso-test.exe; out=$(/tmp/hasm-iso-test.exe 2>&1); rc=$?; rm -f /tmp/hasm-iso-test.exe; echo "EXEC_RC=$rc"; echo "EXEC_OUT=$out"' $U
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


# ---------- package parameters (validated; nothing here is read from the worker) ----------
if ($Package -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,48}\z') { Fail 'unsafe -Package' }
if ($BaseSha -cnotmatch '^[0-9a-f]{40}\z') { Fail '-BaseSha must be the 40-hex commit id Cloud assigned' }
if ($BrokerSha -cnotmatch '^[0-9a-f]{40}\z') { Fail '-BrokerSha must be the 40-hex commit id of the pinned broker checkout' }
if ($BriefSha256 -cnotmatch '^[0-9a-f]{64}\z') { Fail '-BriefSha256 must be the 64-hex SHA-256 of the brief Cloud authorized' }
if ($BriefPath -cnotmatch '^docs/local-worker/[A-Za-z0-9._-]+\.md\z') { Fail '-BriefPath must be docs/local-worker/<name>.md' }
if ($BriefRef -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._/-]{0,100}\z') { Fail 'unsafe -BriefRef' }
if ($Phases -cnotmatch '^[A-Za-z0-9 ,.()/_:;+-]{0,400}\z') { Fail 'unsafe -Phases text' }
if ($ReserveHours -lt 1 -or $ReserveHours -gt 336) { Fail '-ReserveHours out of range (1..336)' }
$Allowed = @($Allowed | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Executable = @($Executable | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Allowed.Count -eq 0) { Fail 'at least one -Allowed entry is required' }
foreach ($g in $Allowed) { if ($g -cnotmatch '^[A-Za-z0-9._@+/*-]+\z') { Fail ('unsafe -Allowed entry: ' + $g) } }
foreach ($g in $Executable) { if ($g -cnotmatch '^[A-Za-z0-9_][A-Za-z0-9._/-]*\z' -or $g.Contains('..')) { Fail ('unsafe -Executable entry: ' + $g) } }
$ws = '/home/' + $U + '/hasm-local/' + $Package
$EvDir = $Package.ToLower()
$FirstMessage = 'Start package ' + $Package + ': read .local-worker/TASK.md and the allocation policy appended below it; work phase by phase ' + $Phases + ' writing PLAN.md for each, keep docs/evidence/' + $EvDir + '/STATE.md current, record blockers in NEEDS.md and continue, finish with the metrics and ALL_TASKS_COMPLETE.'
$sfx = ':' + $Package

# Everything below that decides trust runs on WINDOWS from the pinned broker worktree. Nothing is taken from the worker distro (its profile, git config and clone are worker-writable).
function Assert-Pinned {
  if ($BrokerWorktree -cnotmatch '^[A-Za-z]:\\[A-Za-z0-9._\\-]+\z') { Fail 'unsafe -BrokerWorktree' }
  $rj = Join-Path $BrokerWorktree 'scripts\ops\local-worker\broker-reserve.js'
  if (-not (Test-Path $rj)) { Fail ('broker worktree not found at ' + $BrokerWorktree + ' (create it with: git -C C:\HASM\Repository -c core.autocrlf=false worktree add --detach ' + $BrokerWorktree + ' <sha>)') }
  $head = ((& git -C $BrokerWorktree rev-parse HEAD) -join '').Trim()
  if ($LASTEXITCODE -ne 0 -or $head -cne $BrokerSha) { Fail ('broker worktree HEAD ' + $head + ' is not the pinned -BrokerSha ' + $BrokerSha + '; nothing reserved') }
  $st = & git -C $BrokerWorktree status --porcelain
  if ($LASTEXITCODE -ne 0) { Fail 'git status of the broker worktree failed; nothing reserved' }
  if (($st -join '')) { Fail 'broker worktree is not clean; nothing reserved' }
  # a stale copy of this launcher must not keep running after the pin moved
  $tpl = Join-Path $BrokerWorktree 'scripts\ops\local-worker\Setup-HasmWorker.template.ps1'
  $self = $PSCommandPath
  if (-not $self -or -not (Test-Path $tpl)) { Fail 'cannot locate this launcher or the pinned template to compare them' }
  if ((Get-FileHash -LiteralPath $self -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $tpl -Algorithm SHA256).Hash) { Fail ('this launcher differs from the template at -BrokerSha ' + $BrokerSha + ' (stale copy): copy the template over ' + $self + ' and run again; nothing started') }
  # the brief Cloud authorized: hashed HERE from the trusted repository (byte-exact, no pipeline), refused on mismatch BEFORE anything is reserved
  $tmp = Join-Path $env:TEMP ('hasm-brief-' + [Guid]::NewGuid().ToString('N') + '.md')
  try {
    $pr = Start-Process -FilePath 'git' -ArgumentList @('-C', ('"' + $BrokerWorktree + '"'), 'show', ($BriefRef + ':' + $BriefPath)) -RedirectStandardOutput $tmp -NoNewWindow -Wait -PassThru
    if ($pr.ExitCode -ne 0 -or -not (Test-Path $tmp)) { Fail ('cannot read ' + $BriefRef + ':' + $BriefPath + ' from the trusted repository (run: git -C C:\HASM\Repository fetch origin); nothing reserved') }
    $bh = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash.ToLower()
  } finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
  if ($bh -cne $BriefSha256) { Fail ('BRIEF_HASH_MISMATCH (Windows): ' + $BriefRef + ':' + $BriefPath + ' hashes to ' + $bh + ', not the authorized ' + $BriefSha256 + '; nothing reserved') }
  if (-not (Get-Command node -ErrorAction SilentlyContinue)) { Fail 'node not found on Windows' }
}
Assert-Pinned

# Trusted reservation (Windows side). Source of truth = this command line. The worker-owned kit scope files (tasks/<id>.allowed/.base/.executable) are NEVER read here.
# Residual (NOT VERIFIED, 9P): the fencing token is written into the worker-owned kit/tasks directory over \\wsl.localhost, which could follow a worker-made symlink; the content is 32 hex characters (a replay guard, not a secret).
function Ensure-Reservation {
  Assert-Pinned
  $rj = Join-Path $BrokerWorktree 'scripts\ops\local-worker\broker-reserve.js'
  $kitUnc = '\\wsl.localhost\' + $Worker + '\home\' + $U + '\hasm-local\kit'
  $a = @($rj, 'derive-params', '--kit', $kitUnc, '--task', $Package, '--base', $BaseSha, '--brief-sha256', $BriefSha256, '--allowed', ($Allowed -join ','), '--out', (Join-Path $BrokerRoot 'reservations'), '--hours', "$ReserveHours", '--ensure')
  if ($Executable.Count -gt 0) { $a += @('--executable', ($Executable -join ',')) }
  & node @a
  if ($LASTEXITCODE -ne 0) { Fail ('reservation refused (exit ' + $LASTEXITCODE + '); the model was NOT started') }
  Info 'reservation written from the launcher parameters; compare the printed allowed list with the Cloud brief'
}

function Prepare-Package {
  if (-not (Done ('kit' + $sfx + ':' + $BriefSha256.Substring(0, 12)))) {
    $kit = @'
set -e
[ -d ~/hasm-kit/.git ] || { echo "KIT_MISSING: ~/hasm-kit is not a git clone in this distro"; exit 3; }
[ -x ~/hasm-local/.venv/bin/python ] || { echo "VENV_MISSING: ~/hasm-local/.venv"; exit 3; }
git -C ~/hasm-kit remote set-url origin https://github.com/salem2020s/hasm.git
git -C ~/hasm-kit fetch -q origin main
case "__REF__" in origin/main) ;; *) git -C ~/hasm-kit fetch -q origin "__REF__" 2>/dev/null || git -C ~/hasm-kit fetch -q origin '+refs/heads/*:refs/remotes/origin/*';; esac
git -C ~/hasm-kit checkout -q --detach origin/main
git -C ~/hasm-kit show "__REF__:__BRIEF__" > ~/__PKG__-brief.md
[ "$(sha256sum ~/__PKG__-brief.md | cut -d' ' -f1)" = "__BRIEFSHA__" ] || { echo "BRIEF_HASH_MISMATCH: the brief at __REF__:__BRIEF__ is not the one Cloud authorized"; rm -f ~/__PKG__-brief.md; exit 4; }
git -C ~/hasm-kit cat-file -e "__BASE__^{commit}" || { echo "BASE_MISSING: __BASE__ is not a commit of the fetched repository"; exit 4; }
git -C ~/hasm-kit show origin/main:docs/LOCAL-WORKER-ALLOCATION.md >> ~/__PKG__-brief.md
echo "BRIEF_READY from __REF__ ($(wc -l < ~/__PKG__-brief.md) lines), kit at $(git -C ~/hasm-kit rev-parse --short HEAD)"
'@
    $kit = $kit.Replace('__REF__', $BriefRef).Replace('__BRIEF__', $BriefPath).Replace('__PKG__', $Package).Replace('__BRIEFSHA__', $BriefSha256).Replace('__BASE__', $BaseSha)
    Write-Host (Wsl-Script $kit $U)
    Mark ('kit' + $sfx + ':' + $BriefSha256.Substring(0, 12))
  }
  if (-not (Done ('workspace' + $sfx))) {
    $args2 = '--base ' + $BaseSha + ' --auto-delivery ' + ((($Allowed | ForEach-Object { "--allowed '" + $_ + "'" }) + ($Executable | ForEach-Object { "--executable '" + $_ + "'" })) -join ' ')
    $wsx = @'
set -e
if [ -f ~/hasm-local/__PKG__/.local-worker/TASK.md ]; then echo "WORKSPACE_EXISTS (kept)"; else
  bash ~/hasm-kit/scripts/ops/local-worker/setup.sh --task __PKG__ --no-venv --brief ~/__PKG__-brief.md __ALLOWED__
fi
test -f ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_MISSING"; exit 3; }
grep -q -- '--autocontinue' ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_TOO_OLD (no --autocontinue)"; exit 3; }
[ "$(head -1 ~/hasm-local/__PKG__/.local-worker/BASE_SHA)" = "__BASE__" ] || { echo "BASE_MISMATCH: workspace base differs from -BaseSha"; exit 4; }
echo WORKSPACE_READY
'@
    Write-Host (Wsl-Script $wsx.Replace('__ALLOWED__', $args2).Replace('__PKG__', $Package).Replace('__BASE__', $BaseSha) $U)
    Mark ('workspace' + $sfx)
  }
  if (-not (Done ('restored' + $sfx))) {
    Info 'restoring dependencies (dotnet restore)'
    Write-Host (Wsl-Script ('set -e; export PATH="$HOME/.dotnet:/usr/share/dotnet:/usr/lib/dotnet:$PATH"; cd ~/hasm-local/' + $Package + ' && dotnet restore src/backend/Hasm.slnx && echo RESTORED') $U)
    Mark ('restored' + $sfx)
  }
}

# Installs the console of THIS pinned broker worktree into the worker kit (the one the broker-pinned template is verified against), after the worker was found idle and
# isolation was verified. The workspace step is not repeated on a later launch, so without this a previously prepared worker keeps an older console.
function Install-Console {
  $src = Join-Path $BrokerWorktree 'scripts\ops\local-sdk\console\hasm_console_v07.py'
  if (-not (Test-Path -LiteralPath $src)) { Fail ('console not found in the pinned broker worktree: ' + $src) }
  $dest = $null
  foreach ($unc in ('\\wsl.localhost\' + $Worker + '\tmp'), ('\\wsl$\' + $Worker + '\tmp')) { if (Test-Path $unc) { $dest = $unc; break } }
  if (-not $dest) { Fail 'cannot reach the distro file system from Windows to install the console (nothing was launched)' }
  Copy-Item -LiteralPath $src (Join-Path $dest 'hasm_console_v07.py.new') -Force
  $want = (Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash.ToLower()
  $r = Wsl-Script 'set -e; f=/tmp/hasm_console_v07.py.new; test -s "$f"; grep -q -- "--initial-prompt-file" "$f"; mkdir -p ~/hasm-local/kit; install -m 0644 "$f" ~/hasm-local/kit/hasm_console_v07.py; rm -f "$f"; sha256sum ~/hasm-local/kit/hasm_console_v07.py | cut -d" " -f1' $U
  if (($r -split "`n" | Select-Object -Last 1).Trim() -ne $want) { Fail 'the installed console does not match the pinned broker worktree (nothing was launched)' }
  Info ('console installed from the pinned broker worktree (sha256 ' + $want.Substring(0, 12) + ')')
}

# ---------- launch mode ----------
if ($Launch) {
  foreach ($s in 'imported', 'configured', 'scrubbed', 'hardened') { if (-not (Done $s)) { Fail ('setup is not complete (missing step: ' + $s + '); run the setup command first') } }
  Assert-WorkerIdle
  Verify-Isolation
  Prepare-Package
  Ensure-Reservation
  Normalize-Runtime
  # INTERACTIVE LAUNCH (fix of the "[Input closed; waiting for the pending work to finish]" defect): the first assignment is NEVER piped into the console.
  # It is written to a file and the console queues it internally (--initial-prompt-file) while its stdin stays this terminal, so wsl.exe gives the console a real tty:
  # the HASM prompt stays usable while the agent works (/status /cost /queue, more prompts). The old shape `echo <script> | base64 -d | bash` with `(printf ..; cat) | python` made
  # bash read its SCRIPT from stdin, so `cat` hit EOF at once and the console saw a closed pipe.
  $flags = ' --supervised --workdir ' + $ws + ' --autocontinue unlimited'
  if ($Resume) { $flags = $flags + ' --resume' }
  elseif (-not $Interactive) {
    $fmFile = '/home/' + $U + '/hasm-local/kit/first-message-' + $Package + '.txt'
    $fmB64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($FirstMessage + "`n"))
    # the file is removed first (a planted file or symlink is never followed) and created exclusively (noclobber)
    Wsl-Script ('set -e; rm -f -- ' + $fmFile + '; umask 077; set -C; echo ' + $fmB64 + ' | base64 -d > ' + $fmFile) $U | Out-Null
    $flags = $flags + ' --initial-prompt-file ' + $fmFile
  }
  Install-Console
  Info ('starting Claude Local on ' + $Package + ' (unlimited auto-continue, no application-level budget cap; the only bound is your key limit). Type at the HASM prompt at any time; /finish delivers.')
  $old = $env:WSLENV; $env:WSLENV = 'ANTHROPIC_API_KEY/u'
  try {
    & wsl.exe -d $Worker --cd $ws --exec $py $console ($flags.Trim() -split ' ')   # no pipe, no redirection: the console inherits the owner's terminal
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
Write-Host 'SETUP COMPLETE. Isolation verified. Launch with the SAME pinned command line plus -Launch (the reservation is created then, before the model starts).' -ForegroundColor Green
Write-Host 'Use a dedicated, spend-limited API key. The model-run code in this distro can still read that key and use the network.'
