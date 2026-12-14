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
  [switch]$Resume,
  [string]$ConsoleRef = 'origin/claude/console-interactive-launch',
  [string]$ConsoleSha256 = '0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e',
  [string]$Package = 'LW-M1',
  [string]$BriefRef = 'origin/main',
  [string]$BaseSha = 'b743ce5a5b6f3f851f0e6d43d54f0b8d7c4afb24',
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


# ---------- packages (allowed paths come from the assignment; the brief is read from the ref given by -BriefRef) ----------
$AllowedM1 = @('src/backend/Hasm.Infrastructure/Reporting/*', 'src/backend/Hasm.Infrastructure/Inventory/*Report*', 'src/backend/Hasm.Infrastructure/Costing/*Report*', 'src/backend/Hasm.Infrastructure/Updates/*', 'src/backend/Hasm.Api/Company/*Report*', 'src/backend/Hasm.Admin/*', 'src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Report*', 'tests/integration/Hasm.Database.IntegrationTests/*Report*', 'tests/integration/Hasm.Database.IntegrationTests/*Update*', 'docs/api-contracts/*', 'docs/PHASE-3.8E*.md', 'docs/PHASE-3.23.md', 'docs/PHASE-4.4.md', 'docs/evidence/lw-m1/*')
$AllowedM2 = @('src/backend/Hasm.Infrastructure/Receivables/*', 'src/backend/Hasm.Infrastructure/Sales/CreditLimitSeam.cs', 'src/backend/Hasm.Infrastructure/Licensing/*', 'src/backend/Hasm.Infrastructure/Inventory/*Tracking*', 'src/backend/Hasm.Infrastructure/Costing/*Tracking*', 'src/backend/Hasm.Api/Company/*Receivable*', 'src/backend/Hasm.Api/Company/*OpenItem*', 'src/backend/Hasm.Api/Company/*Credit*', 'src/backend/Hasm.Api/Licensing/*', 'src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Receivable*', 'tests/integration/Hasm.Api.Tests/*Credit*', 'tests/integration/Hasm.Database.IntegrationTests/*Receivable*', 'tests/integration/Hasm.Database.IntegrationTests/*Credit*', 'tests/integration/Hasm.Database.IntegrationTests/*Tracking*', 'tests/integration/Hasm.Database.IntegrationTests/*Licence*', 'docs/api-contracts/*', 'docs/PHASE-3.17.md', 'docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md', 'docs/PHASE-4.2-L4B*.md', 'docs/evidence/lw-m2/*')
$AllowedM3 = @('src/backend/Hasm.Infrastructure/Recurring/*', 'src/backend/Hasm.Infrastructure/BankReconciliation/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/*', 'src/backend/Hasm.Api/Company/*Recurring*', 'src/backend/Hasm.Api/Company/*Reconciliation*', 'src/backend/Hasm.Api/Company/*PrintTemplate*', 'src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Recurring*', 'tests/integration/Hasm.Api.Tests/*Reconciliation*', 'tests/integration/Hasm.Api.Tests/*PrintTemplate*', 'tests/integration/Hasm.Database.IntegrationTests/*Recurring*', 'tests/integration/Hasm.Database.IntegrationTests/*Reconciliation*', 'tests/integration/Hasm.Database.IntegrationTests/*PrintTemplate*', 'docs/api-contracts/*', 'docs/PHASE-3.20*.md', 'docs/PHASE-3.21*.md', 'docs/PHASE-3.26*.md', 'docs/evidence/lw-m3/*')
$AllowedM4 = @('src/backend/Hasm.Infrastructure/Purchasing/*', 'src/backend/Hasm.Infrastructure/Sales/SalesDocumentService.cs', 'src/backend/Hasm.Infrastructure/Sales/SalesDocumentManagementService.cs', 'src/backend/Hasm.Infrastructure/Sales/SalesModel.cs', 'src/backend/Hasm.Infrastructure/Sales/Sales*Skeleton*', 'src/backend/Hasm.Infrastructure/Commercial/*', 'src/backend/Hasm.Api/Company/*Purchase*', 'src/backend/Hasm.Api/Company/*Sales*', 'src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Api.Tests/*Purchase*', 'tests/integration/Hasm.Api.Tests/*Sales*', 'tests/integration/Hasm.Database.IntegrationTests/*Purchase*', 'tests/integration/Hasm.Database.IntegrationTests/*Sales*', 'docs/api-contracts/*', 'docs/PHASE-3.15.md', 'docs/PHASE-3.16.md', 'docs/evidence/lw-m4/*')
$AllowedM6 = @('src/backend/Hasm.Api/Company/OperationalReportEndpoints*.cs', 'src/backend/Hasm.Api/Company/StockValuationEndpoints*.cs', 'src/backend/Hasm.Api/Company/ReceivablesStatementEndpoints*.cs', 'src/backend/Hasm.Api/Company/ChequeReportEndpoints*.cs', 'src/backend/Hasm.Api/Company/ReportDesignerEndpoints*.cs', 'src/backend/Hasm.Api/Program.cs', 'src/backend/Hasm.Infrastructure/Reporting/*', 'src/backend/Hasm.Infrastructure/Inventory/*Valuation*', 'tests/unit/Hasm.Infrastructure.Tests/*', 'tests/integration/Hasm.Database.IntegrationTests/*', 'tests/integration/Hasm.Api.Tests/*', 'src/frontend/e2e-fullstack/specs/*', 'docs/api-contracts/operational-reports.md', 'docs/api-contracts/stock-valuation-export.md', 'docs/api-contracts/receivables-statement.md', 'docs/api-contracts/cheque-report.md', 'docs/api-contracts/report-designer.md', 'docs/E2E-FULLSTACK.md', 'docs/evidence/lw-m6/*')
$AllowedM12 = @('src/backend/Hasm.Infrastructure/PrintTemplates/Layout/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Barcode/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Documents/*', 'src/backend/Hasm.Api/Company/PrintEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintTemplateEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintSetup.cs', 'tests/unit/Hasm.Infrastructure.Tests/Print*.cs', 'tests/unit/Hasm.Infrastructure.Tests/Barcode*.cs', 'tests/integration/Hasm.Database.IntegrationTests/DocumentPrint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/PrintEndpoint*.cs', 'tests/integration/Hasm.Api.Tests/Print*.cs', 'docs/api-contracts/print-templates.md', 'src/backend/Hasm.Api/Company/BankReconciliationEndpoints.cs', 'src/backend/Hasm.Api/Company/BankReconciliationApiSetup.cs', 'src/backend/Hasm.Api/Company/RecurringEndpoints.cs', 'src/backend/Hasm.Api/Company/RecurringApiSetup.cs', 'src/backend/Hasm.Infrastructure/BankReconciliation/Api/*', 'src/backend/Hasm.Infrastructure/Recurring/Api/*', 'tests/unit/Hasm.Infrastructure.Tests/BankReconciliationApi*.cs', 'tests/unit/Hasm.Infrastructure.Tests/RecurringApi*.cs', 'tests/integration/Hasm.Database.IntegrationTests/BankReconciliationEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringEndpoint*.cs', 'tests/integration/Hasm.Database.IntegrationTests/ReconciliationIsolation*.cs', 'tests/integration/Hasm.Database.IntegrationTests/RecurringIsolation*.cs', 'tests/integration/Hasm.Api.Tests/BankReconciliationApi*.cs', 'tests/integration/Hasm.Api.Tests/RecurringApi*.cs', 'docs/api-contracts/bank-reconciliation.md', 'docs/api-contracts/recurring-documents.md', 'tools/loadtest/stage3.js', 'tools/loadtest/lib/stage3/*', 'tools/loadtest/tests/stage3-*.test.js', 'docs/PERF-LOAD-STAGE3.md', 'src/backend/Hasm.Infrastructure/Installer/Execution/*', 'src/backend/Hasm.Infrastructure/Installer/Uninstall/*', 'src/backend/Hasm.Infrastructure/Diagnostics/SupportBundleDataSource.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchWorker.cs', 'src/backend/Hasm.Infrastructure/Alerts/AlertDispatchRegistration.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallTransaction*.cs', 'tests/unit/Hasm.Infrastructure.Tests/InstallFailure*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallExecut*.cs', 'tests/unit/Hasm.Infrastructure.Tests/UninstallPreservation*.cs', 'tests/unit/Hasm.Infrastructure.Tests/SupportBundleDataSource*.cs', 'tests/unit/Hasm.Infrastructure.Tests/AlertDispatch*.cs', 'tests/integration/Hasm.Database.IntegrationTests/SupportBundleDataSource*.cs', 'docs/evidence/lw-m12/*')
$AllowedM13 = @('src/backend/Hasm.Api/Company/CommercialReconciliationEndpoints.cs', 'src/backend/Hasm.Api/Company/MigrationTemplateEndpoints.cs', 'src/backend/Hasm.Api/Company/InterBranchEndpoints.cs', 'src/backend/Hasm.Api/Company/PurchaseDocumentEndpoints.cs', 'src/backend/Hasm.Api/Company/PurchaseAccountingEndpoints.cs', 'src/backend/Hasm.Api/Company/SalesDocumentEndpoints.cs', 'src/backend/Hasm.Infrastructure/InterBranch/Api/*', 'tests/unit/Hasm.Infrastructure.Tests/Lw13/*', 'tests/integration/Hasm.Database.IntegrationTests/Lw13/*', 'docs/api-contracts/commercial-reconciliation.md', 'docs/api-contracts/data-migration-templates.md', 'docs/api-contracts/inter-branch-clearing-balance.md', 'docs/api-contracts/purchase-documents.md', 'docs/api-contracts/purchase-accounting.md', 'docs/api-contracts/sales-documents.md', 'docs/evidence/lw-m13/*')
$AllowedM14 = @('src/backend/Hasm.Api/Company/DocumentMovementEndpoints.cs', 'src/backend/Hasm.Api/Company/DailyTransactionEndpoints.cs', 'src/backend/Hasm.Api/Company/PrintSourcesSetup.cs', 'src/backend/Hasm.Api/Company/PrintStandardTemplateEndpoints.cs', 'src/backend/Hasm.Api/Company/BankReconciliationReportEndpoints.cs', 'src/backend/Hasm.Api/Company/AllocationReadEndpoints.cs', 'src/backend/Hasm.Api/Company/TrackingReportEndpoints.cs', 'src/backend/Hasm.Api/Company/NumberingRegisterEndpoints.cs', 'src/backend/Hasm.Api/Company/DocumentFlowEndpoints.cs', 'src/backend/Hasm.Api/Company/AllocationEndpoints.cs', 'src/backend/Hasm.Api/Company/ChequeRegisterEndpoints.cs', 'src/backend/Hasm.Api/Company/LandedCostPreviewEndpoints.cs', 'src/backend/Hasm.Infrastructure/DocumentReports/*', 'src/backend/Hasm.Infrastructure/DailyTransactions/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/Sources/*', 'src/backend/Hasm.Infrastructure/PrintTemplates/CommercialSources/*', 'src/backend/Hasm.Infrastructure/BankReconciliation/Reports/*', 'src/backend/Hasm.Infrastructure/Receivables/Read/*', 'src/backend/Hasm.Infrastructure/Receivables/Workflow/*', 'src/backend/Hasm.Infrastructure/Inventory/TrackingReports/*', 'src/backend/Hasm.Infrastructure/NumberingRegister/*', 'src/backend/Hasm.Infrastructure/Commercial/Flow/*', 'src/backend/Hasm.Infrastructure/Cheques/Api/*', 'src/backend/Hasm.Infrastructure/DataMigration/Reference/*', 'src/backend/Hasm.Infrastructure/Reporting/MasterData/*', 'src/backend/Hasm.Infrastructure/Purchasing/Preview/*', 'tests/unit/Hasm.Infrastructure.Tests/Lw14/*', 'tests/integration/Hasm.Database.IntegrationTests/Lw14/*', 'docs/api-contracts/document-movement-report.md', 'docs/api-contracts/daily-transaction-report.md', 'docs/api-contracts/print-sources-operations.md', 'docs/api-contracts/print-sources-commercial.md', 'docs/api-contracts/bank-reconciliation-report.md', 'docs/api-contracts/allocation-read.md', 'docs/api-contracts/tracking-reports.md', 'docs/api-contracts/numbering-register.md', 'docs/api-contracts/document-flow.md', 'docs/api-contracts/allocation-workflow.md', 'docs/api-contracts/cheque-register.md', 'docs/api-contracts/migration-analysis.md', 'docs/api-contracts/landed-cost-preview.md', 'docs/evidence/lw-m14/*')
$AllowedM15 = @('docs/api-reference/*', 'docs/api-reference/ledger/*', 'docs/api-reference/cash/*', 'docs/api-reference/inventory/*', 'docs/api-reference/parties/*', 'docs/api-reference/commercial/*', 'docs/api-reference/documents/*', 'docs/api-reference/company/*', 'docs/admin-guide/*', 'tests/unit/Hasm.Infrastructure.Tests/Lw15/*', 'tests/integration/Hasm.Api.Tests/Lw15/*', 'docs/evidence/lw-m15/*')
$AllowedB1A = @($AllowedM15 + @('src/backend/Hasm.Infrastructure/Reporting/Operational/*', 'src/backend/Hasm.Infrastructure/Receivables/Reports/*', 'src/backend/Hasm.Infrastructure/Diagnostics/Operations/*', 'src/backend/Hasm.Infrastructure/Inbox/NotificationSettings/*', 'tests/unit/Hasm.Infrastructure.Tests/Lw17/*', 'tests/integration/Hasm.Api.Tests/Lw17/*', 'tests/integration/Hasm.Database.IntegrationTests/Lw17/*', 'docs/evidence/lw-m17/*', 'tests/unit/Hasm.Infrastructure.Tests/Lw18/*', 'tests/integration/Hasm.Api.Tests/Lw18/*', 'tests/integration/Hasm.Database.IntegrationTests/Lw18/*', 'docs/evidence/lw-m18/*', 'docs/runbooks/lw18-attachment-drills.md', 'tests/unit/Hasm.Infrastructure.Tests/Lw20/*', 'tests/integration/Hasm.Api.Tests/Lw20/*', 'docs/evidence/lw-m20/*', 'docs/evidence/lw-b1a/*'))
$Pkgs = @{
  'LW-M1' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M1.md'; Allowed = $AllowedM1; Phases = '(3.8E, then 3.23, then 4.4)'; Dir = 'lw-m1' }
  'LW-M2' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M2.md'; Allowed = $AllowedM2; Phases = '(P1 3.17 R4/R5, then P2 3.8C S2.0, then P3 4.2 L4b/L4c)'; Dir = 'lw-m2' }
  'LW-M3' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M3.md'; Allowed = $AllowedM3; Phases = '(P1 3.21, then P2 3.20, then P3 3.26, then P4 5.1 plan)'; Dir = 'lw-m3' }
  'LW-M4' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M4.md'; Allowed = $AllowedM4; Phases = '(P1 3.15 S3, then P2 3.16 S3, then P3 contracts and PG tests)'; Dir = 'lw-m4' }
  'LW-M6' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M6.md'; Allowed = $AllowedM6; Phases = '(P1 3.23 operational reports, P2 3.8E stock valuation, P3 3.17 statement and exports, P4 3.19 cheque report, P5 3.25 report designer backend, P6 V-7 e2e scenarios)'; Dir = 'lw-m6' }
  'LW-M12' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M12.md'; Allowed = $AllowedM12; Phases = '(M-A LW-M8 print API, M-B LW-M9 reconciliation/recurring API, M-C LW-M10 load harness, M-D LW-M11 install executors; milestone by milestone, in this order)'; Dir = 'lw-m12' }
  'LW-M13' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M13.md'; Allowed = $AllowedM13; Phases = '(M-A 3.13 reconciliation report, M-B 3.27 M3 template download, M-C 3.22 clearing report, M-D 3.15 purchase documents, M-E 3.15 purchase accounting mapping, M-F 3.16 sales header, M-G consolidation; milestone by milestone, in this order)'; Dir = 'lw-m13' }
  'LW-M14' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M14.md'; Allowed = $AllowedM14; Phases = '(M-A 3.13 document movement report, M-B 3.13 daily transaction report, M-C 3.26 print sources I, M-D 3.26 print sources II and standard templates, M-E 3.20 bank reconciliation report, M-F 3.17 allocation read surface, M-G 3.8C tracking exports and expiry register, M-H 3.2 numbering register, M-I 3.13 document flow, M-J consolidation; milestone by milestone, in this order; reserve list only when a milestone is blocked)'; Dir = 'lw-m14' }
  'LW-M15' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-M15.md'; Allowed = $AllowedM15; Phases = '(M-A conventions and conformance harness, M-B ledger and fiscal reference, M-C cash reference, M-D inventory and stock reference, M-E parties pricing and tax reference, M-F commercial reference, M-G imports attachments and documents reference, M-H company access and personal reference, M-I Hasm.Admin CLI reference, M-J permission and error catalogs and consolidation; milestone by milestone, in this order; documentation and tests only, no production code; reserve list only when a milestone is blocked)'; Dir = 'lw-m15' }
  'LW-B1A' = @{ Brief = 'docs/local-worker/ASSIGNMENT-LW-BATCH1.md'; Allowed = $AllowedB1A; Phases = '(master assignment: ALL packages of Wave A in dependency-ready order as internal milestones, LW-M15 then LW-M17 then LW-M18 then the non-Linux milestones M-A to M-D of LW-M20)'; Dir = 'lw-b1a'; Message = 'Start package LW-B1A (Local Batch 1 master assignment, Wave A). Your master assignment is ALL packages of Wave A in dependency-ready order, treated as internal milestones: LW-M15 (its own brief docs/local-worker/ASSIGNMENT-LW-M15.md prevails for it; if that file is not in this clone record the gap in NEEDS.md and begin with the next package), then LW-M17, then LW-M18 (M-B only after the lead recorded Q-QA-004 confirmation), then the non-Linux milestones M-A to M-D of LW-M20 (M-C only after the lead recorded its start, M-D chapters only after LW-M15 is delivered; the Linux milestones M-E to M-G are NOT part of this launch). Read .local-worker/TASK.md (docs/local-worker/ASSIGNMENT-LW-BATCH1.md: sections 1 to 3, section 6 and only the sections of your packages) and the allocation policy appended below it. First write docs/evidence/lw-b1a/PLAN.md with one milestone section per package (the package milestones in order), commit it, then start. Commit prefix: local(LW-M<n>/<M-X>/<phase>): <task>, so that Cloud can verify per-package path ownership; each package keeps its own docs/evidence/lw-m<n>/ folder (RESULTS, DONE, request files) and the allowed list is exactly the union of the package lists. Keep docs/evidence/lw-b1a/STATE.md current with the fields LOCAL-COMMIT, DELIVERY-READY, REMOTE-VERIFIED, current package and milestone, next step and per-package status, and record blockers in docs/evidence/lw-b1a/NEEDS.md. WIP checkpoint rule (D-635): commit at least every 15 minutes of productive work, after every milestone, before any refactoring and before the session ends; incomplete or failing work is committed as wip(LW-M<n>/<M-X>): <what is unfinished> and never presented as validated. Sequencing: when a milestone awaits Cloud review or delivery write DELIVERY-READY and continue with the next dependency-ready package or milestone; when blocked record NEEDS.md and take the next one; never idle and never ask the owner. A path outside the allowed list goes to CLOUD-REQUESTS.md. Finish with the metrics and end your last message with ALL_TASKS_COMPLETE only when the whole Wave A scope is DONE or documented as blocked.' }
}
if (-not $Pkgs.ContainsKey($Package)) { Fail ('unknown package ' + $Package + '; known: ' + (($Pkgs.Keys | Sort-Object) -join ', ')) }
$Pk = $Pkgs[$Package]
if ($BaseSha -notmatch '^[0-9a-f]{40}$') { Fail 'unsafe -BaseSha (40 hex expected)' }
$ws = '/home/' + $U + '/hasm-local/' + $Package
$FirstMessage = if ($Pk.ContainsKey('Message')) { $Pk.Message } else { 'Start package ' + $Package + ': read .local-worker/TASK.md and the allocation policy appended below it; work phase by phase ' + $Pk.Phases + ' writing PLAN.md for each, keep docs/evidence/' + $Pk.Dir + '/STATE.md current, record blockers in NEEDS.md and continue, finish with the metrics and ALL_TASKS_COMPLETE.' }
$sfx = if ($Package -eq 'LW-M1') { '' } else { ':' + $Package }

function Prepare-Package {
  if (-not (Done ('kit' + $sfx))) {
    $kit = @'
set -e
[ -d ~/hasm-kit/.git ] || { echo "KIT_MISSING: ~/hasm-kit is not a git clone in this distro"; exit 3; }
[ -x ~/hasm-local/.venv/bin/python ] || { echo "VENV_MISSING: ~/hasm-local/.venv"; exit 3; }
git -C ~/hasm-kit remote set-url origin https://github.com/salem2020s/hasm.git
git -C ~/hasm-kit fetch -q origin main
case "__REF__" in origin/main) ;; *) git -C ~/hasm-kit fetch -q origin "__REF__" 2>/dev/null || git -C ~/hasm-kit fetch -q origin '+refs/heads/*:refs/remotes/origin/*';; esac
git -C ~/hasm-kit checkout -q --detach origin/main
git -C ~/hasm-kit show "__REF__:__BRIEF__" > ~/__PKG__-brief.md
git -C ~/hasm-kit show origin/main:docs/LOCAL-WORKER-ALLOCATION.md >> ~/__PKG__-brief.md
echo "BRIEF_READY from __REF__ ($(wc -l < ~/__PKG__-brief.md) lines), kit at $(git -C ~/hasm-kit rev-parse --short HEAD)"
'@
    $kit = $kit.Replace('__REF__', $BriefRef).Replace('__BRIEF__', $Pk.Brief).Replace('__PKG__', $Package)
    Write-Host (Wsl-Script $kit $U)
    Mark ('kit' + $sfx)
  }
  if (-not (Done ('workspace' + $sfx))) {
    $args2 = ($Pk.Allowed | ForEach-Object { "--allowed '" + $_ + "'" }) -join ' '
    $wsx = @'
set -e
if [ -f ~/hasm-local/__PKG__/.local-worker/TASK.md ]; then echo "WORKSPACE_EXISTS (kept)"; else
  bash ~/hasm-kit/scripts/ops/local-worker/setup.sh --task __PKG__ --no-venv --base __BASE__ --brief ~/__PKG__-brief.md __ALLOWED__
fi
test -f ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_MISSING"; exit 3; }
grep -q -- '--autocontinue' ~/hasm-local/kit/hasm_console_v07.py || { echo "CONSOLE_TOO_OLD (no --autocontinue)"; exit 3; }
echo WORKSPACE_READY
'@
    Write-Host (Wsl-Script $wsx.Replace('__ALLOWED__', $args2).Replace('__PKG__', $Package).Replace('__BASE__', $BaseSha) $U)
    Mark ('workspace' + $sfx)
  }
  if (-not (Done ('restored' + $sfx))) {
    Info 'restoring dependencies (dotnet restore)'
    Write-Host (Wsl-Script ('set -e; cd ~/hasm-local/' + $Package + ' && dotnet restore src/backend/Hasm.slnx && echo RESTORED') $U)
    Mark ('restored' + $sfx)
  }
}

# NOTE: this check runs inside the worker distro through the existing login-shell wrapper (bash -l, worker-editable profile and PATH), so it only catches ACCIDENTAL mismatches, not a malicious worker.
# Installs the interactive-launch console (supports --initial-prompt-file / --resume) from the in-distro kit clone at -ConsoleRef, pinned by -ConsoleSha256 (a mismatch refuses; nothing is launched).
# The workspace step is not repeated on a later launch, so without this a previously prepared worker keeps an older console. Runs only after Assert-WorkerIdle.
function Install-Console {
  if ($ConsoleSha256 -notmatch '^[0-9a-f]{64}$') { Fail 'launch needs -ConsoleSha256 <64 hex> (the pinned sha256 of hasm_console_v07.py given by Cloud)' }
  if ($ConsoleRef -notmatch '^[A-Za-z0-9._/-]{1,100}$') { Fail 'unsafe -ConsoleRef' }
  $sc = @'
set -e
git -C ~/hasm-kit fetch -q origin '+refs/heads/*:refs/remotes/origin/*'
git -C ~/hasm-kit show "__REF__:scripts/ops/local-sdk/console/hasm_console_v07.py" > /tmp/hasm_console_v07.py.new
if [ "$(sha256sum /tmp/hasm_console_v07.py.new | cut -d' ' -f1)" != "__SHA__" ]; then echo CONSOLE_HASH_MISMATCH; rm -f /tmp/hasm_console_v07.py.new; exit 4; fi
grep -q -- '--initial-prompt-file' /tmp/hasm_console_v07.py.new
mkdir -p ~/hasm-local/kit
install -m 0644 /tmp/hasm_console_v07.py.new ~/hasm-local/kit/hasm_console_v07.py
rm -f /tmp/hasm_console_v07.py.new
echo CONSOLE_INSTALLED
'@
  Write-Host (Wsl-Script $sc.Replace('__REF__', $ConsoleRef).Replace('__SHA__', $ConsoleSha256) $U)
}

# ---------- launch mode ----------
if ($Launch) {
  foreach ($s in 'imported', 'configured', 'scrubbed', 'hardened') { if (-not (Done $s)) { Fail ('setup is not complete (missing step: ' + $s + '); run the setup command first') } }
  Assert-WorkerIdle
  Verify-Isolation
  Prepare-Package
  Normalize-Runtime
  # INTERACTIVE LAUNCH (fix of the "[Input closed; waiting for the pending work to finish]" defect): the first assignment is NEVER piped into the console.
  # It is written to a file and the console queues it internally (--initial-prompt-file) while its stdin stays this terminal, so wsl.exe gives the console a real tty:
  # the HASM prompt stays usable while the agent works. The old shape `echo <script> | base64 -d | bash` with `(printf ..; cat) | python` made bash read its SCRIPT from
  # stdin, so `cat` hit EOF at once and the console saw a closed pipe.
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
Write-Host 'SETUP COMPLETE. Isolation verified. Launch with this single line:' -ForegroundColor Green
Write-Host '  powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Launch'
Write-Host 'Use a dedicated, spend-limited API key. The model-run code in this distro can still read that key and use the network.'
