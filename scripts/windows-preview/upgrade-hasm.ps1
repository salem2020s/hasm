<#
.SYNOPSIS
  INTERNAL TEST TOOLING (not a release, not Phase 4.4/4.5). Upgrades an EXISTING manual HASM Windows test installation to a newer test package, backup-first, preserving data, keys and configuration.

.DESCRIPTION
  Automates docs/WINDOWS-UPGRADE-PREVIEW.md (the manual procedure stays the fallback). Windows only. Windows PowerShell 5.1 and PowerShell 7.

  Modes (exactly one; the default is -Preflight):
    -StartApi   starts the API after -Upgrade/-Rollback deferred it (see below) and runs the post-upgrade verification; run it from a NON-elevated PowerShell of the same Windows user.
    -Preflight  STRICTLY read-only: validates the installation, the new package and the compatibility, prints the plan, changes nothing, writes nothing.
    -Upgrade    performs the plan: backup (locked-down NTFS folder, pg_dump -Fc, robocopy /COPY:DATS, SHA256 manifest), MANDATORY restore verification on an isolated throwaway PostgreSQL
                instance, then migrations with the NEW Hasm.Admin, binary switch by rename (old folders kept), desktop installer, API restart with the existing configuration, verification.
    -Rollback   restores the old binaries (and the launch configuration) from -BackupDir. Databases are restored ONLY with -RestoreDatabases AND the typed confirmation of every database name.

  Never done by this tool: key generation, audit baseline/anchor, user/company/admin creation, --rotate-credential, dropping a database, regenerating certificates, any action on port 5432.
  EXIT 5 / 6 'DEFERRED' (the normal result from an elevated shell): when upgrade-state.json (in the backup folder) lists the step 'api-start-deferred' (or 'rollback:api-start-deferred'), the files and
  databases are done and ONLY the API start is pending: run the printed -StartApi command from a NON-elevated shell. The same code without that step means a real failure of verification or rollback.
  The API must not run with an Administrator token (the original setup started it unelevated). -Upgrade and -Rollback need an elevated shell for icacls/robocopy, so when the shell is
  elevated they finish the files/databases, record the step 'api-start-deferred' and exit (5 for -Upgrade, 6 for -Rollback) printing the exact -StartApi command to run from a non-elevated shell.
  -AllowElevatedApi is the explicit risk acceptance that starts it from the elevated shell (used by the hosted rehearsal only).
  STOP RULE: any failed mandatory check stops with a non-zero exit code BEFORE anything is modified.

  Secrets: the PostgreSQL administrator password and the runtime role password are read from environment variables (HASM_UPGRADE_PG_ADMIN_PASSWORD, HASM_UPGRADE_PG_ROLEADMIN_PASSWORD,
  HASM_UPGRADE_RUNTIME_PASSWORD), from the existing configuration / DPAPI credential, or with Read-Host -AsSecureString. They are never command-line arguments, never echoed, and every log line is masked.
  State and transcript: <BackupDir>\upgrade-state.json (steps done; lets a failed run be resumed with -Upgrade -BackupDir <dir> or rolled back) and <BackupDir>\upgrade.log (masked).

  EXIT CODES
    0  success (Preflight: every mandatory check passed; Upgrade: upgraded and verified; Rollback: finished)
    1  usage error or unexpected internal error
    2  Preflight / validation refused: a mandatory check failed or could not be run (NOTHING was modified)
    3  backup or restore verification failed (NOTHING in the live databases or binaries was modified)
    4  an upgrade step failed AFTER modification started (state file written; see -Rollback; databases may be partly migrated)
    5  upgraded, but the API start was deferred (elevated shell: run -StartApi unelevated) or a post-upgrade verification failed; investigate, or -Rollback
    6  rollback failed or was refused
    7  the operator declined a confirmation

  NOT VERIFIED on the owner's machine: see docs/WINDOWS-UPGRADE-PREVIEW.md section 'Upgrade helper' for what was and was not exercised.

.EXAMPLE
  .\upgrade-hasm.ps1 -PackageRoot C:\HasmNew\package -Preflight
.EXAMPLE
  .\upgrade-hasm.ps1 -PackageRoot C:\HasmNew\package -Upgrade -PgAdminUser hasm_createdb
.EXAMPLE
  .\upgrade-hasm.ps1 -Rollback -BackupDir C:\HASM-Backup\upgrade-20261130-1200 [-RestoreDatabases]
#>
[CmdletBinding()]
param(
  [switch]$Preflight,
  [switch]$Upgrade,
  [switch]$Rollback,
  # Starts the API (from a NON-elevated shell, same Windows user) after -Upgrade/-Rollback deferred it, then runs the post-upgrade verification.
  [switch]$StartApi,
  [string]$InstallDir = 'C:\HASM-Preview',
  # Assembled package folder of the NEW build (contains SHA256SUMS.txt, package-manifest.json, backend\, desktop\).
  [string]$PackageRoot = '',
  # Launch/environment script of the existing installation (PowerShell, cmd or env-file assignments). Auto-detected in InstallDir when omitted.
  [string]$ConfigFile = '',
  # Folder of the setup-test-environment.ps1 layout (credentials, audit-keys, audit-checkpoints, enc-keys, attachments, tls, secrets). Auto-detected.
  [string]$WorkDir = '',
  [string]$BackupRoot = 'C:\HASM-Backup',
  # Existing backup folder: required for -Rollback; with -Upgrade it resumes a failed run.
  [string]$BackupDir = '',
  [string]$PgBinDir = '',
  [string]$PgHost = '',
  [int]$PgPort = 0,
  [string]$PgAdminUser = '',
  [string]$PgRoleAdminUser = '',
  [string]$PgRootCertPath = '',
  [string]$ApiUrl = '',
  [string]$CaCertPath = '',
  [int]$ThrowawayPort = 55433,
  [string[]]$ExcludeDatabase = @(),
  # Highest migration versions the NEW package carries (docs: system 42, company 45). 0 = not checked by the helper (the loader still refuses a newer database).
  [int]$ExpectedSystemMax = 0,
  [int]$ExpectedCompanyMax = 0,
  [switch]$SkipDesktopInstall,
  # Apply the documented ICACLS correction (after the backup) when a key/checkpoint directory grants access to broad groups.
  [switch]$FixAcls,
  [switch]$Force,
  [switch]$NonInteractive,
  [switch]$RestoreDatabases,
  # Explicit risk acceptance: lets the helper start the API from an ELEVATED shell (the API then runs with an Administrator token). Used by the hosted rehearsal only.
  [switch]$AllowElevatedApi
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'setup-helpers.ps1')
. (Join-Path $PSScriptRoot 'upgrade-helpers.ps1')

$EXIT_OK = 0; $EXIT_USAGE = 1; $EXIT_REFUSED = 2; $EXIT_BACKUP = 3; $EXIT_STEP = 4; $EXIT_VERIFY = 5; $EXIT_ROLLBACK = 6; $EXIT_DECLINED = 7

# ---- logging (every line masked; buffered until the locked-down backup folder exists) -------------------------------------------------------------------------------------
$script:Secrets = New-Object System.Collections.Generic.List[string]
$script:LogFile = $null
$script:LogBuffer = New-Object System.Collections.Generic.List[string]
$script:Checks = New-Object System.Collections.Generic.List[object]
$script:State = $null
$script:StateFile = $null
$script:ServiceName = $null
$script:ApiBase = $null
$script:AclTargets = @()
$script:Cors = $null
$script:StartApiParameterNames = @('BackupDir', 'InstallDir', 'PgAdminUser', 'PgRoleAdminUser', 'PgBinDir', 'CaCertPath', 'PgRootCertPath', 'ApiUrl', 'PgHost', 'PgPort', 'WorkDir', 'ConfigFile')

function Write-Log([string]$Message, [string]$Level = 'INFO') {
  $line = '[{0}] [{1}] {2}' -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'), $Level, (Hide-Secrets $Message $script:Secrets.ToArray())
  Write-Host $line
  if ($script:LogFile) { Add-Content -LiteralPath $script:LogFile -Value $line -Encoding UTF8 } else { $script:LogBuffer.Add($line) }
}
function Add-Secret([string]$Value) {
  if ($Value -and $Value.Length -ge 4 -and -not $script:Secrets.Contains($Value)) {
    $script:Secrets.Add($Value)
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Host "::add-mask::$Value" }
  }
}
function Open-LogFile([string]$Path) {
  $script:LogFile = $Path
  $head = "HASM upgrade transcript (secrets masked). Started $((Get-Date).ToString('o'))"
  if (Test-Path -LiteralPath $Path) { Add-Content -LiteralPath $Path -Value $head -Encoding UTF8 } else { Set-Content -LiteralPath $Path -Value $head -Encoding UTF8 }
  foreach ($l in $script:LogBuffer) { Add-Content -LiteralPath $Path -Value $l -Encoding UTF8 }
  $script:LogBuffer.Clear()
}
function Add-Check([string]$Name, [string]$Status, [string]$Detail = '') {
  $script:Checks.Add([pscustomobject]@{ Name = $Name; Status = $Status; Detail = $Detail })
  $lvl = 'INFO'; if ($Status -eq 'FAIL') { $lvl = 'ERROR' } elseif ($Status -in 'WARN', 'SKIP') { $lvl = 'WARN' }
  Write-Log (("[$Status] $Name $Detail").TrimEnd()) $lvl
}
function Save-State {
  if ($script:StateFile -and $script:State) { [System.IO.File]::WriteAllText($script:StateFile, (ConvertTo-UpgradeStateJson $script:State), (New-Object System.Text.UTF8Encoding($false))) }
}
function Complete-Step([string]$Name, [string]$Detail = '') { Add-UpgradeStep $script:State $Name $Detail; Save-State; Write-Log (("step done: $Name $Detail").TrimEnd()) }
function Stop-Run([int]$Code, [string]$Message) {
  Write-Log "STOP (exit $Code): $Message" 'ERROR'
  if ($script:State) { $script:State.values['lastError'] = (Hide-Secrets $Message $script:Secrets.ToArray()); $script:State.values['exitCode'] = $Code; Save-State }
  exit $Code
}
function Assert-ChecksOrStop {
  $bad = @($script:Checks | Where-Object { $_.Status -eq 'FAIL' })
  $skipped = @($script:Checks | Where-Object { $_.Status -eq 'SKIP' })
  if ($bad.Count -gt 0) { Stop-Run $EXIT_REFUSED "$($bad.Count) mandatory check(s) failed: $((($bad | ForEach-Object { $_.Name }) -join '; ')). Nothing was modified." }
  if ($skipped.Count -gt 0) { Stop-Run $EXIT_REFUSED "$($skipped.Count) mandatory check(s) could not be run, so readiness is NOT proven: $((($skipped | ForEach-Object { $_.Name }) -join '; ')). Nothing was modified." }
}

# ---- mode ---------------------------------------------------------------------------------------------------------------------------------------------------------------
$modeCount = @([bool]$Preflight, [bool]$Upgrade, [bool]$Rollback, [bool]$StartApi | Where-Object { $_ }).Count
if ($modeCount -gt 1) { Write-Host 'upgrade-hasm: choose exactly one of -Preflight, -Upgrade, -Rollback, -StartApi.'; exit $EXIT_USAGE }
$script:Modes = @{ Preflight = ($modeCount -eq 0 -or [bool]$Preflight); Upgrade = [bool]$Upgrade; Rollback = [bool]$Rollback; StartApi = [bool]$StartApi }
$modeName = 'Preflight'; if ($Upgrade) { $modeName = 'Upgrade' } elseif ($Rollback) { $modeName = 'Rollback' } elseif ($StartApi) { $modeName = 'StartApi' }
$isWindowsHost = ($env:OS -eq 'Windows_NT')
$interactive = (-not $NonInteractive) -and [Environment]::UserInteractive
$procEnv = @{}
foreach ($d in [Environment]::GetEnvironmentVariables().GetEnumerator()) { $procEnv[[string]$d.Key] = [string]$d.Value }
$stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')

Write-Log "HASM upgrade helper, mode $modeName (INTERNAL test tooling; NOT a release)."
if (-not $isWindowsHost) { Add-Check 'platform' 'FAIL' 'Windows only (this host is not Windows). Nothing was modified.'; Stop-Run $EXIT_REFUSED 'Windows only.' }
if (($Rollback -or $StartApi) -and -not $BackupDir) { Stop-Run $EXIT_USAGE '-Rollback / -StartApi need -BackupDir <the backup folder of the upgrade to undo>.' }
if (-not $Rollback -and -not $StartApi -and -not $PackageRoot) { Stop-Run $EXIT_USAGE '-PackageRoot <assembled package folder> is required for -Preflight and -Upgrade.' }
if ($RestoreDatabases -and -not $Rollback) { Stop-Run $EXIT_USAGE '-RestoreDatabases is valid with -Rollback only.' }
if ($AllowElevatedApi -and -not ($Upgrade -or $Rollback -or $StartApi)) { Stop-Run $EXIT_USAGE '-AllowElevatedApi is valid with -Upgrade, -Rollback and -StartApi only.' }

# ---- external processes (output captured, never echoed; masked on failure tails only) -----------------------------------------------------------------------------------
function Invoke-External([string]$Exe, [string[]]$Arguments, [hashtable]$Env = $null, [string]$StdIn = $null, [int]$TimeoutSec = 900) {
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $Exe
  $psi.Arguments = (($Arguments | ForEach-Object { Quote-UpgradeArg $_ }) -join ' ')
  $psi.UseShellExecute = $false
  $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
  if ($null -ne $StdIn) { $psi.RedirectStandardInput = $true }
  $e = New-UpgradeCleanEnv $(if ($Env) { $Env } else { @{} }) $procEnv
  $psi.EnvironmentVariables.Clear()
  foreach ($k in $e.Keys) { $psi.EnvironmentVariables[$k] = [string]$e[$k] }
  $p = [System.Diagnostics.Process]::Start($psi)
  try {
    if ($null -ne $StdIn) { $p.StandardInput.Write($StdIn); $p.StandardInput.Close() }
    $outTask = $p.StandardOutput.ReadToEndAsync(); $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutSec * 1000)) { try { $p.Kill() } catch { }; throw "timeout after $TimeoutSec s: $([System.IO.Path]::GetFileName($Exe))" }
    $p.WaitForExit()
    return [pscustomobject]@{ Exit = $p.ExitCode; Out = $outTask.Result; Err = $errTask.Result }
  } finally { $p.Dispose() }
}
function Get-Tail([string]$Text, [int]$Lines = 6) {
  if (-not $Text) { return '' }
  $l = @($Text -split "`r?`n" | Where-Object { $_ -ne '' })
  return (($l | Select-Object -Last $Lines) -join ' | ')
}

# ---- configuration of the existing installation ------------------------------------------------------------------------------------------------------------------------
function Find-ConfigFile([string]$Dir) {
  if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return @() }
  $found = @()
  foreach ($f in @(Get-ChildItem -LiteralPath $Dir -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.ps1', '.cmd', '.bat', '.env' -and $_.Length -lt 262144 })) {
    if ($f.Name -like 'upgrade-*' -or $f.Name -like 'setup-*') { continue }
    try { if ((Get-Content -LiteralPath $f.FullName -Raw) -match 'Hasm__Database__') { $found += $f.FullName } } catch { }
  }
  return $found
}

$script:Cfg = @{}
$script:CfgFile = $null; $script:CfgLines = @(); $script:CfgEntries = @(); $script:CfgSyntax = 'ps'
$script:Layout = $null

function Initialize-Configuration {
  $layoutDirs = @{ Credentials = 'credentials'; AuditKeys = 'audit-keys'; AuditCheckpoints = 'audit-checkpoints'; EncKeys = 'enc-keys'; Attachments = 'attachments'; Imports = 'imports'; Tls = 'tls'; Secrets = 'secrets' }
  # the setup-test-environment.ps1 folder layout is used ONLY when -WorkDir is given explicitly (a stale layout must never fill values of the owner's real configuration)
  $work = $WorkDir
  $map = @{}
  $src = @{}
  if ($work -and (Test-Path -LiteralPath $work -PathType Container)) {
    $script:Layout = @{ Work = $work }
    foreach ($k in $layoutDirs.Keys) { $script:Layout[$k] = Join-Path $work $layoutDirs[$k] }
    $defaults = @{ Hasm__Database__CompanyCredentialDirectory = 'Credentials'; Hasm__Audit__KeyDirectory = 'AuditKeys'; Hasm__Audit__CheckpointDirectory = 'AuditCheckpoints'; Hasm__Encryption__KeyDirectory = 'EncKeys'; Hasm__Attachments__StorageDirectory = 'Attachments'; Hasm__Imports__StorageDirectory = 'Imports' }
    foreach ($k in $defaults.Keys) { if (Test-Path -LiteralPath $script:Layout[$defaults[$k]] -PathType Container) { $map[$k] = $script:Layout[$defaults[$k]]; $src[$k] = '-WorkDir layout' } }
    $tlsDir = $script:Layout['Tls']
    if (Test-Path -LiteralPath (Join-Path $tlsDir 'server.pem')) { $map['Kestrel__Certificates__Default__Path'] = Join-Path $tlsDir 'server.pem'; $src['Kestrel__Certificates__Default__Path'] = '-WorkDir layout' }
    if (Test-Path -LiteralPath (Join-Path $tlsDir 'server.key')) { $map['Kestrel__Certificates__Default__KeyPath'] = Join-Path $tlsDir 'server.key'; $src['Kestrel__Certificates__Default__KeyPath'] = '-WorkDir layout' }
  }
  foreach ($k in $procEnv.Keys) { if ($k -imatch '\A(Hasm__|Cors__|Kestrel__|ASPNETCORE_)' -and -not (Test-ForbiddenApiEnvName $k)) { $map[$k] = $procEnv[$k]; $src[$k] = 'shell environment' } }
  $cfg = $ConfigFile
  if (-not $cfg) {
    $c = @(Find-ConfigFile $InstallDir)
    if ($c.Count -eq 1) { $cfg = $c[0] }
    elseif ($c.Count -gt 1) { Add-Check 'configuration source' 'FAIL' "several candidate launch/environment scripts in ${InstallDir}: $($c -join ', '). Pass -ConfigFile <the one that starts the API>." }
  }
  if ($cfg) {
    if (-not (Test-Path -LiteralPath $cfg -PathType Leaf)) { Add-Check 'configuration source' 'FAIL' "-ConfigFile not found: $cfg" }
    else {
      $script:CfgFile = (Resolve-Path -LiteralPath $cfg).Path
      $script:CfgLines = @(Get-Content -LiteralPath $script:CfgFile)
      $script:CfgEntries = @(ConvertFrom-ConfigLines $script:CfgLines)
      $ext = [System.IO.Path]::GetExtension($script:CfgFile).ToLowerInvariant()
      if ($ext -in '.cmd', '.bat') { $script:CfgSyntax = 'cmd' } elseif ($ext -eq '.env') { $script:CfgSyntax = 'env' } else { $script:CfgSyntax = 'ps' }
      $res = Get-ConfigMap $script:CfgEntries (Split-Path -Parent $script:CfgFile) $procEnv
      foreach ($k in $res.Map.Keys) { $map[$k] = $res.Map[$k]; $src[$k] = 'launch script' }
      foreach ($u in $res.Unresolved) {
        if ($u -imatch '\ACors__') { Add-Check 'CORS configuration' 'FAIL' "the value of $u needs an expansion that could not be resolved; its origins would be lost by the list-form fix. Give a literal value or fix it by hand." }
        else { Write-Log "configuration value of $u needs an expansion that could not be resolved; it is ignored (set it in the shell or give a literal value)." 'WARN' }
      }
      Add-Check 'configuration source' 'PASS' "launch/environment script $($script:CfgFile) ($($script:CfgEntries.Count) relevant assignments)"
    }
  } elseif ($map.Count -gt 0) {
    Add-Check 'configuration source' 'PASS' "no launch script found; using the setup-test-environment layout under '$work' and Hasm__* variables of this shell (the API start is then built from them)"
  } else {
    Add-Check 'configuration source' 'FAIL' "no existing configuration found in $InstallDir (looked for a launch/environment script that sets Hasm__Database__*, and for the setup layout folders). Pass -ConfigFile and/or -WorkDir."
  }
  $script:Cfg = $map
  foreach ($k in ($map.Keys | Sort-Object)) { if ($k -inotmatch 'password|secret|token') { Write-Log "config $k = $($map[$k])   [from $($src[$k])]" } }
  # mandatory keys
  $required = @('Hasm__Database__SystemDatabaseName', 'Hasm__Database__Username', 'Hasm__Database__CompanyCredentialDirectory', 'Hasm__Audit__KeyDirectory', 'Hasm__Audit__ActiveKeyId', 'Hasm__Audit__CheckpointDirectory', 'Hasm__Encryption__KeyDirectory', 'Hasm__Encryption__ActiveKeyId', 'Kestrel__Endpoints__Https__Url', 'Kestrel__Certificates__Default__Path', 'Kestrel__Certificates__Default__KeyPath')
  $missing = @($required | Where-Object { -not $map.ContainsKey($_) -or -not $map[$_] })
  if ($missing.Count -gt 0) { Add-Check 'required configuration' 'FAIL' "missing: $($missing -join ', ') (nothing is invented; point -ConfigFile to the script that starts the API)" }
  else { Add-Check 'required configuration' 'PASS' 'database, audit, encryption, credential directories and Kestrel certificate settings are present' }
}

function Get-Cfg([string]$Name, [string]$Default = '') {
  if ($script:Cfg.ContainsKey($Name) -and $script:Cfg[$Name]) { return [string]$script:Cfg[$Name] }
  return $Default
}

# ---- secrets ------------------------------------------------------------------------------------------------------------------------------------------------------------
function ConvertTo-PlainText([System.Security.SecureString]$Secure) {
  $ptr = [System.Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($Secure)
  try { return [System.Runtime.InteropServices.Marshal]::PtrToStringUni($ptr) } finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($ptr) }
}
function Read-SecretValue([string]$EnvName, [string]$Prompt) {
  $v = [Environment]::GetEnvironmentVariable($EnvName)
  if ([string]::IsNullOrEmpty($v)) {
    if (-not $interactive) { return $null }
    $v = ConvertTo-PlainText (Read-Host -Prompt $Prompt -AsSecureString)
  }
  if ([string]::IsNullOrEmpty($v)) { return $null }
  Add-Secret $v
  return $v
}
$script:PgAdminPw = $null; $script:PgRoleAdminPw = $null; $script:RuntimePw = $null
function Get-AdminPassword { if ($null -eq $script:PgAdminPw) { $script:PgAdminPw = Read-SecretValue 'HASM_UPGRADE_PG_ADMIN_PASSWORD' "Password of PostgreSQL account '$($script:LiveAdminUser)' (CREATEDB, not a superuser)" }; return $script:PgAdminPw }
function Get-RoleAdminPassword {
  if ($script:LiveRoleAdminUser -ceq $script:LiveAdminUser) { return (Get-AdminPassword) }
  if ($null -eq $script:PgRoleAdminPw) { $script:PgRoleAdminPw = Read-SecretValue 'HASM_UPGRADE_PG_ROLEADMIN_PASSWORD' "Password of PostgreSQL account '$($script:LiveRoleAdminUser)' (CREATEROLE)" }
  return $script:PgRoleAdminPw
}
function Get-RuntimePassword {
  if ($null -ne $script:RuntimePw) { return $script:RuntimePw }
  $v = Get-Cfg 'Hasm__Database__Password'
  if (-not $v) {
    $env1 = [Environment]::GetEnvironmentVariable('HASM_UPGRADE_RUNTIME_PASSWORD')
    if ($env1) { $v = $env1 }
  }
  if (-not $v -and $script:Layout) {
    $cred = Join-Path $script:Layout['Secrets'] 'runtime-db.cred'
    if (Test-Path -LiteralPath $cred -PathType Leaf) { try { $v = ConvertTo-PlainText ((Get-Content -LiteralPath $cred -Raw).Trim() | ConvertTo-SecureString) } catch { Write-Log "the DPAPI runtime credential could not be read by this Windows account ($($_.Exception.GetType().Name))." 'WARN' } }
  }
  if (-not $v) { $v = Read-SecretValue 'HASM_UPGRADE_RUNTIME_PASSWORD' "Password of the runtime role '$(Get-Cfg 'Hasm__Database__Username')' (existing configuration; not changed)" }
  if ($v) { Add-Secret $v; $script:RuntimePw = $v }
  return $script:RuntimePw
}

# ---- PostgreSQL ---------------------------------------------------------------------------------------------------------------------------------------------------------
$script:LiveHost = 'localhost'; $script:LivePort = 55432
$script:LiveAdminUser = $null; $script:LiveRoleAdminUser = $null   # set by Test-DatabaseSettings; read by later checks even when it stopped early (strict mode)
$script:PgDir = $null
$script:SslMode = 'verify-full'
function Find-PgBin {
  $cands = @()
  if ($PgBinDir) { $cands += $PgBinDir }
  else {
    $cands += @(Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue | Sort-Object { [int]([regex]::Match($_.Name, '[0-9]+').Value) } -Descending | ForEach-Object { Join-Path $_.FullName 'bin' })
    $p = Get-Command psql.exe -ErrorAction SilentlyContinue
    if ($p) { $cands += (Split-Path -Parent $p.Source) }
  }
  foreach ($c in $cands) { if (Test-Path -LiteralPath (Join-Path $c 'psql.exe')) { return $c } }
  return $null
}
function Get-PgEnv([hashtable]$Extra = $null) {
  $e = @{ PGSSLMODE = $script:SslMode; PGCONNECT_TIMEOUT = '10' }
  if ($PgRootCertPath) { $e['PGSSLROOTCERT'] = $PgRootCertPath }
  $pw = Get-AdminPassword
  if ($pw) { $e['PGPASSWORD'] = $pw }
  if ($Extra) { foreach ($k in $Extra.Keys) { $e[$k] = $Extra[$k] } }
  return $e
}
function Invoke-Psql([string]$Db, [string]$Sql) {
  $a = @('-h', $script:LiveHost, '-p', "$($script:LivePort)", '-U', $script:LiveAdminUser, '-d', $Db, '-At', '-F', '|', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-c', $Sql)
  $r = Invoke-External (Join-Path $script:PgDir 'psql.exe') $a (Get-PgEnv) $null 300
  if ($r.Exit -ne 0) { throw "psql failed (exit $($r.Exit)) on database '$Db': $(Get-Tail $r.Err)" }
  return @($r.Out -split "`r?`n" | Where-Object { $_ -ne '' })
}
function Get-LiveDatabases {
  $all = @(Invoke-Psql 'postgres' "SELECT datname FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY 1")
  return @($all | Where-Object { $ExcludeDatabase -notcontains $_ })
}

# ---- Hasm.Admin ---------------------------------------------------------------------------------------------------------------------------------------------------------
function Get-AdminEnv {
  $e = @{}
  foreach ($k in $script:Cfg.Keys) { if ($k -imatch '\AHasm__' -and $k -inotmatch '\AHasm__Database__(Admin|RoleAdmin)') { $e[$k] = $script:Cfg[$k] } }
  $e['Hasm__Database__Host'] = $script:LiveHost; $e['Hasm__Database__Port'] = "$($script:LivePort)"
  $rt = Get-RuntimePassword
  if ($rt) { $e['Hasm__Database__Password'] = $rt }
  $e['Hasm__Database__AdminUsername'] = $script:LiveAdminUser
  $ap = Get-AdminPassword; if ($ap) { $e['Hasm__Database__AdminPassword'] = $ap }
  $e['Hasm__Database__RoleAdminUsername'] = $script:LiveRoleAdminUser
  $rp = Get-RoleAdminPassword; if ($rp) { $e['Hasm__Database__RoleAdminPassword'] = $rp }
  return $e
}
function Invoke-HasmAdmin([string]$AdminExe, [string[]]$Arguments, [int]$TimeoutSec = 900) {
  $r = Invoke-External $AdminExe $Arguments (Get-AdminEnv) $null $TimeoutSec
  return $r
}

# ---- Windows helpers -----------------------------------------------------------------------------------------------------------------------------------------------------
function Test-Elevated { try { return ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) } catch { return $false } }
function Get-AclBroadFindings([string]$Path) {
  $bad = @()
  foreach ($rule in (Get-Acl -LiteralPath $Path).Access) {
    if ($rule.AccessControlType -ne 'Allow') { continue }
    try { $sid = $rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value } catch { $bad += "unresolvable identity '$($rule.IdentityReference)'"; continue }
    if (Test-BroadSid $sid) { $bad += "$($rule.IdentityReference) ($sid)" }
  }
  return $bad
}
function Get-ProtectedFolders {
  $l = @($InstallDir, $WorkDir, $env:SystemRoot)
  foreach ($n in 'Hasm__Audit__KeyDirectory', 'Hasm__Audit__CheckpointDirectory', 'Hasm__Encryption__KeyDirectory', 'Hasm__Database__CompanyCredentialDirectory', 'Hasm__Attachments__StorageDirectory', 'Hasm__Imports__StorageDirectory') { $l += (Get-Cfg $n) }
  if ($script:Layout) { $l += $script:Layout['Work'] }
  return @($l | Where-Object { $_ })
}
# Re-permissions ONE folder. New backup/throwaway folders are checked against the protected folders (never a drive root, the install dir, the work dir, a key folder or a parent of one);
# -AllowExisting is only for folders this tool must (re)protect by design (the restored checkpoint folder, the API log folder).
function Protect-Folder([string]$Path, [switch]$AllowExisting) {
  if (-not $AllowExisting) {
    $problem = Test-SafeNewFolder $Path (Get-ProtectedFolders)
    if ($problem) { throw "refusing to re-permission '$Path': $problem" }
  }
  New-Item -ItemType Directory -Force -Path $Path | Out-Null
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
  $r = Invoke-External 'icacls.exe' @($Path, '/inheritance:r', '/remove:g', '*S-1-1-0', '*S-1-5-11', '*S-1-5-32-545', '*S-1-5-32-546', '/grant:r', "${me}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F') $null $null 120
  if ($r.Exit -ne 0) { throw "icacls failed ($($r.Exit)) for $Path" }
  $bad = @(Get-AclBroadFindings $Path)
  if ($bad.Count -gt 0) { throw "$Path still grants access to: $($bad -join ', ')" }
}
function Copy-Tree([string]$From, [string]$To, [string]$Why) {
  if (-not (Test-Path -LiteralPath $From -PathType Container)) { Write-Log "copy skipped (missing source): $Why" 'WARN'; return $false }
  $r = Invoke-External 'robocopy.exe' @($From, $To, '/E', '/COPY:DATS', '/DCOPY:DAT', '/R:2', '/W:2', '/NFL', '/NDL', '/NJH', '/NJS', '/NP') $null $null 3600
  if (-not (Test-RobocopyOk $r.Exit)) { throw "robocopy failed ($($r.Exit)) copying $Why" }
  return $true
}
function Get-TreeHashes([string]$Dir) {
  $h = @{}
  if (Test-Path -LiteralPath $Dir -PathType Container) {
    foreach ($f in @(Get-ChildItem -LiteralPath $Dir -File -Recurse -ErrorAction SilentlyContinue)) { $h[$f.FullName.Substring($Dir.Length).TrimStart('\')] = (Get-FileHash -Algorithm SHA256 -LiteralPath $f.FullName).Hash.ToLowerInvariant() }
  }
  return $h
}
function Compare-TreeHashes([hashtable]$Before, [hashtable]$After) {
  $diff = @()
  foreach ($k in $Before.Keys) { if (-not $After.ContainsKey($k)) { $diff += "missing: $k" } elseif ($After[$k] -ne $Before[$k]) { $diff += "changed: $k" } }
  return $diff
}
function Get-FreeBytes([string]$Path) {
  $root = [System.IO.Path]::GetPathRoot((Resolve-Path -LiteralPath $Path).Path)
  return (New-Object System.IO.DriveInfo $root).AvailableFreeSpace
}
function Get-DirBytes([string]$Path) { if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Container)) { return 0 }; [int64]$s = 0; foreach ($f in @(Get-ChildItem -LiteralPath $Path -File -Recurse -ErrorAction SilentlyContinue)) { $s += $f.Length }; return $s }   # explicit sum: Measure-Object has no 'Sum' property on an empty set under strict mode

# ---- package validation (read-only) -------------------------------------------------------------------------------------------------------------------------------------
$script:Pkg = @{}
function Test-NewPackage {
  $root = $null
  try { $root = (Resolve-Path -LiteralPath $PackageRoot -ErrorAction Stop).Path } catch { Add-Check 'package folder' 'FAIL' "not found: $PackageRoot"; return }
  $script:Pkg['Root'] = $root
  $sums = Join-Path $root 'SHA256SUMS.txt'
  if (-not (Test-Path -LiteralPath $sums -PathType Leaf)) { Add-Check 'package SHA256SUMS.txt' 'FAIL' "missing $sums"; return }
  $parsed = Read-Sha256Sums (Get-Content -LiteralPath $sums -Raw)
  if ($parsed.Invalid.Count -gt 0) { Add-Check 'package SHA256SUMS.txt' 'FAIL' "$($parsed.Invalid.Count) malformed or unsafe line(s)"; return }
  if ($parsed.Entries.Count -lt 5) { Add-Check 'package SHA256SUMS.txt' 'FAIL' "only $($parsed.Entries.Count) entries"; return }
  $bad = @()
  foreach ($e in $parsed.Entries) {
    $fp = Join-Path $root $e.Path
    if (-not (Test-Path -LiteralPath $fp -PathType Leaf)) { $bad += "missing $($e.Path)"; continue }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $fp).Hash.ToLowerInvariant() -ne $e.Hash) { $bad += "hash mismatch $($e.Path)" }
  }
  if ($bad.Count -gt 0) { Add-Check 'package SHA256SUMS.txt' 'FAIL' ($bad -join '; '); return }
  Add-Check 'package SHA256SUMS.txt' 'PASS' "$($parsed.Entries.Count) files verified"
  try {
    $pm = Get-Content -LiteralPath (Join-Path $root 'package-manifest.json') -Raw | ConvertFrom-Json
    $bm = Get-Content -LiteralPath (Join-Path $root 'backend\backend-manifest.json') -Raw | ConvertFrom-Json
    $dm = Get-Content -LiteralPath (Join-Path $root 'desktop\manifest.json') -Raw | ConvertFrom-Json
  } catch { Add-Check 'package manifests' 'FAIL' "a manifest is missing or unreadable: $($_.Exception.Message)"; return }
  $script:Pkg['Commit'] = [string]$pm.commit
  $problems = @(Test-CommitConsistency ([string]$pm.commit) ([string]$bm.commit) ([string]$dm.commit))
  if ($problems.Count -gt 0) { Add-Check 'component revision consistency' 'FAIL' ($problems -join '; ') } else { Add-Check 'component revision consistency' 'PASS' "backend, admin and installer all from commit $($pm.commit)" }
  $zip = Join-Path $root 'backend\HASM-Backend-win-x64.zip'
  $zipSha = Read-Sha256File (Get-Content -LiteralPath "$zip.sha256" -Raw)
  $zipActual = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
  if (-not $zipSha -or $zipSha.Hash -ne $zipActual -or ([string]$bm.zipSha256).ToLowerInvariant() -ne $zipActual) { Add-Check 'backend zip sha256' 'FAIL' 'the zip differs from its .sha256 file or backend-manifest.json' } else { Add-Check 'backend zip sha256' 'PASS' $zipActual }
  $inst = @(Get-ChildItem -LiteralPath (Join-Path $root 'desktop') -Filter '*-setup.exe' -File)
  if ($inst.Count -ne 1) { Add-Check 'installer sha256' 'FAIL' "expected exactly one *-setup.exe in desktop\, found $($inst.Count)" }
  else {
    $script:Pkg['Installer'] = $inst[0].FullName
    $iSha = Read-Sha256File (Get-Content -LiteralPath "$($inst[0].FullName).sha256" -Raw)
    $iActual = (Get-FileHash -Algorithm SHA256 -LiteralPath $inst[0].FullName).Hash.ToLowerInvariant()
    if (-not $iSha -or $iSha.Hash -ne $iActual -or ([string]$dm.sha256).ToLowerInvariant() -ne $iActual) { Add-Check 'installer sha256' 'FAIL' 'the installer differs from its .sha256 file or desktop manifest.json' }
    elseif ([string]$dm.authenticode -ne 'NotSigned') { Add-Check 'installer sha256' 'WARN' "hash ok, but the manifest says authenticode=$($dm.authenticode) (expected the unsigned internal build)" }
    else { Add-Check 'installer sha256' 'PASS' $iActual }
  }
  try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [System.IO.Compression.ZipFile]::OpenRead($zip)
    try { $names = @($z.Entries | ForEach-Object { $_.FullName }) } finally { $z.Dispose() }
    $need = @('backend/Hasm.Api.exe', 'admin/Hasm.Admin.exe', 'manifest.sha256')
    $miss = @($need | Where-Object { $names -notcontains $_ })
    if ($miss.Count -gt 0) { Add-Check 'backend zip layout' 'FAIL' "missing in zip: $($miss -join ', ')" } else { Add-Check 'backend zip layout' 'PASS' "$($names.Count) entries incl. backend\Hasm.Api.exe, admin\Hasm.Admin.exe" }
  } catch { Add-Check 'backend zip layout' 'FAIL' "zip unreadable: $($_.Exception.Message)" }
}

function Expand-BackendZip([string]$Zip, [string]$Dest) {
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $full = [System.IO.Path]::GetFullPath($Dest).TrimEnd('\') + '\'
  New-Item -ItemType Directory -Force -Path $Dest | Out-Null
  $z = [System.IO.Compression.ZipFile]::OpenRead($Zip)
  try {
    foreach ($e in $z.Entries) {
      if (-not (Test-SafeRelativePath $e.FullName)) { throw "unsafe zip entry '$($e.FullName)'" }
      $target = [System.IO.Path]::GetFullPath((Join-Path $Dest ($e.FullName -replace '/', '\')))
      if (-not $target.StartsWith($full, [StringComparison]::OrdinalIgnoreCase)) { throw "zip entry escapes the target: '$($e.FullName)'" }
      if ($e.FullName.EndsWith('/')) { New-Item -ItemType Directory -Force -Path $target | Out-Null; continue }
      New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
      [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $target, $true)
    }
  } finally { $z.Dispose() }
  # verify against the manifest that travels inside the zip
  $m = Read-Sha256Sums (Get-Content -LiteralPath (Join-Path $Dest 'manifest.sha256') -Raw)
  if ($m.Invalid.Count -gt 0 -or $m.Entries.Count -lt 1) { throw 'the zip manifest.sha256 is malformed' }
  foreach ($en in $m.Entries) { $fp = Join-Path $Dest $en.Path; if (-not (Test-Path -LiteralPath $fp -PathType Leaf) -or (Get-FileHash -Algorithm SHA256 -LiteralPath $fp).Hash.ToLowerInvariant() -ne $en.Hash) { throw "staged file differs from manifest.sha256: $($en.Path)" } }
}

# ---- installation / environment checks (read-only) ------------------------------------------------------------------------------------------------------------------------
$script:Databases = @(); $script:CompanyIds = @(); $script:Cors = $null
$script:OldAdmin = $null; $script:OldApi = $null
$script:JournalBefore = @{}

function Test-Installation {
  if (-not (Test-Path -LiteralPath $InstallDir -PathType Container)) { Add-Check 'install directory' 'FAIL' "not found: $InstallDir"; return }
  $script:OldApi = Join-Path $InstallDir 'backend\Hasm.Api.exe'; $script:OldAdmin = Join-Path $InstallDir 'admin\Hasm.Admin.exe'
  $ok = $true
  foreach ($p in @($script:OldApi, $script:OldAdmin)) { if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Add-Check 'install directory' 'FAIL' "missing $p (expected backend\ and admin\ under the install directory)"; $ok = $false } }
  if ($ok) {
    $vi = (Get-Item -LiteralPath $script:OldApi).VersionInfo
    Add-Check 'install directory' 'PASS' "$InstallDir (backend file version $($vi.FileVersion))"
  }
  if ($InstallDir -match '%') { Add-Check 'install directory' 'FAIL' 'the install path must not contain a percent sign' }
}

function Test-DatabaseSettings {
  $cfgPort = Get-Cfg 'Hasm__Database__Port'
  $ports = @()
  if ($cfgPort) { $ports += [int]$cfgPort }
  if ($PgPort -gt 0) { $ports += $PgPort }
  if ($ports.Count -eq 0) { $ports += 55432 }
  foreach ($p in $ports) { if (-not (Test-UpgradePgPort $p)) { Add-Check 'PostgreSQL port' 'FAIL' "port $p is refused: the helper never touches port 5432 (valid range otherwise 1-65535)"; return } }
  if (@($ports | Select-Object -Unique).Count -gt 1) { Add-Check 'PostgreSQL port' 'FAIL' "-PgPort $PgPort contradicts the configured port $cfgPort"; return }
  $script:LivePort = $ports[0]
  if (-not (Test-ThrowawayPort $ThrowawayPort $script:LivePort)) { Add-Check 'throwaway port' 'FAIL' "throwaway port $ThrowawayPort is invalid (not 5432, not the live port $($script:LivePort))"; return }
  $h = $PgHost; if (-not $h) { $h = Get-Cfg 'Hasm__Database__Host' 'localhost' }
  if (-not (Test-LoopbackHost $h)) { Add-Check 'PostgreSQL host' 'FAIL' "host '$h' is not loopback: only the local isolated instance is supported"; return }
  $script:LiveHost = $h
  $script:SslMode = ConvertTo-LibpqSslMode (Get-Cfg 'Hasm__Database__SslMode')
  Add-Check 'PostgreSQL instance' 'PASS' "$($script:LiveHost):$($script:LivePort) (port 5432 is never used), client sslmode $($script:SslMode), throwaway port $ThrowawayPort"
  $au = $PgAdminUser; if (-not $au) { $au = Get-Cfg 'Hasm__Database__AdminUsername' }
  if (-not $au) { Add-Check 'PostgreSQL administrator account' 'FAIL' 'pass -PgAdminUser <the CREATEDB account used by Hasm.Admin>; it is not in the existing configuration.'; return }
  if (-not [regex]::IsMatch($au, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Add-Check 'PostgreSQL administrator account' 'FAIL' 'not a plain role name'; return }
  $script:LiveAdminUser = $au
  $ra = $PgRoleAdminUser; if (-not $ra) { $ra = Get-Cfg 'Hasm__Database__RoleAdminUsername' }
  if (-not $ra) { $ra = $au }
  if (-not [regex]::IsMatch($ra, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Add-Check 'PostgreSQL role administrator account' 'FAIL' 'not a plain role name'; return }
  $script:LiveRoleAdminUser = $ra
  $script:Cors = Resolve-CorsPlan $script:Cfg
}

function Test-PgTools {
  $script:PgDir = Find-PgBin
  if (-not $script:PgDir) { Add-Check 'PostgreSQL client tools' 'FAIL' 'psql.exe not found (pass -PgBinDir <PostgreSQL bin folder>)'; return }
  $miss = @('psql.exe', 'pg_dump.exe', 'pg_restore.exe', 'initdb.exe', 'pg_ctl.exe', 'pg_dumpall.exe' | Where-Object { -not (Test-Path -LiteralPath (Join-Path $script:PgDir $_)) })
  if ($miss.Count -gt 0) { Add-Check 'PostgreSQL client tools' 'FAIL' "missing in $($script:PgDir): $($miss -join ', ')"; return }
  Add-Check 'PostgreSQL client tools' 'PASS' "$($script:PgDir)"
}

function Test-DatabaseState {
  if (-not $script:PgDir -or -not $script:LiveAdminUser) { Add-Check 'database checks' 'SKIP' 'PostgreSQL tools or account unknown'; return }
  if (-not (Get-AdminPassword)) { Add-Check 'database checks' 'SKIP' 'no PostgreSQL administrator password available (set HASM_UPGRADE_PG_ADMIN_PASSWORD or run interactively); the database checks could not be run'; return }
  try {
    $vnum = [int](@(Invoke-Psql 'postgres' 'SHOW server_version_num')[0])
    $cv = Invoke-External (Join-Path $script:PgDir 'psql.exe') @('--version')
    $cm = [regex]::Match($cv.Out, '(?<m>[0-9]+)(\.[0-9]+)*')
    if ($cv.Exit -ne 0 -or -not $cm.Success) { Add-Check 'PostgreSQL tool version' 'FAIL' "psql --version failed or is unreadable (exit $($cv.Exit))"; return }
    $serverMajor = [int][math]::Floor($vnum / 10000)
    if ([int]$cm.Groups['m'].Value -lt $serverMajor) { Add-Check 'PostgreSQL tool version' 'FAIL' "client tools major $($cm.Groups['m'].Value) are older than the server major $serverMajor (pg_dump would refuse); pass -PgBinDir of the matching version"; return }
    Add-Check 'PostgreSQL connectivity' 'PASS' "server version number $vnum on port $($script:LivePort), as '$($script:LiveAdminUser)'"
    $su = @(Invoke-Psql 'postgres' 'SELECT rolsuper FROM pg_roles WHERE rolname = current_user')[0]
    if ($su -ne 'f') { Add-Check 'no PostgreSQL superuser login' 'FAIL' "'$($script:LiveAdminUser)' is a superuser: the migration tool refuses it. Use the CREATEDB account."; return }
    Add-Check 'no PostgreSQL superuser login' 'PASS' "'$($script:LiveAdminUser)' is not a superuser"
    $rt = Get-Cfg 'Hasm__Database__Username'
    if ($rt -and [regex]::IsMatch($rt, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) {
      $rsu = @(Invoke-Psql 'postgres' "SELECT rolsuper FROM pg_roles WHERE rolname = '$rt'")
      if ($rsu.Count -eq 1 -and $rsu[0] -eq 't') { Add-Check 'runtime role' 'FAIL' "runtime role '$rt' is a superuser" } elseif ($rsu.Count -eq 0) { Add-Check 'runtime role' 'FAIL' "runtime role '$rt' does not exist on this instance" } else { Add-Check 'runtime role' 'PASS' "'$rt' exists and is not a superuser" }
    }
    $script:Databases = @(Get-LiveDatabases)
    foreach ($d in $script:Databases) { if (-not (Test-PgDatabaseName $d)) { Add-Check 'database names' 'FAIL' "database '$d' has a name this tool does not handle"; return } }
    $sysDb = Get-Cfg 'Hasm__Database__SystemDatabaseName'
    if ($script:Databases -cnotcontains $sysDb) { Add-Check 'HASM databases' 'FAIL' "system database '$sysDb' is not on port $($script:LivePort) (databases: $($script:Databases -join ', '))"; return }
    Add-Check 'HASM databases' 'PASS' "$($script:Databases.Count) database(s): $($script:Databases -join ', ') (use -ExcludeDatabase for any foreign one)"
    $trigBad = @(); $jrnBad = @()
    foreach ($d in $script:Databases) {
      try { $j = @(Invoke-Psql $d 'SELECT version, name FROM migration_journal ORDER BY version') } catch { $jrnBad += "$d (no readable migration_journal)"; continue }
      $hi = Get-HighestMigrationVersion $j
      $script:JournalBefore[$d] = @{ Rows = $j; Highest = $hi }
      $isSys = ($d -ceq $sysDb)
      $exp = $ExpectedCompanyMax; if ($isSys) { $exp = $ExpectedSystemMax }
      if ($exp -gt 0 -and $hi -gt $exp) { $jrnBad += "$d journal highest $hi is NEWER than the expected $exp (database newer than the new package)" }
      $t = @(Invoke-Psql $d "SELECT tgrelid::regclass, tgname, tgenabled FROM pg_trigger WHERE NOT tgisinternal AND tgenabled NOT IN ('O','A')")
      $et = @(Invoke-Psql $d "SELECT evtname, evtenabled FROM pg_event_trigger WHERE evtenabled <> 'O'")
      if ($t.Count -gt 0 -or $et.Count -gt 0) { $trigBad += "$d ($($t.Count + $et.Count) switched-off trigger(s))" }
    }
    if ($jrnBad.Count -gt 0) { Add-Check 'migration journals' 'FAIL' ($jrnBad -join '; ') } else { Add-Check 'migration journals' 'PASS' (($script:Databases | ForEach-Object { "$_=v$($script:JournalBefore[$_].Highest)" }) -join ', ') }
    if ($trigBad.Count -gt 0) { Add-Check 'switched-off triggers' 'FAIL' ($trigBad -join '; ') } else { Add-Check 'switched-off triggers' 'PASS' 'none (regular and event triggers)' }
    $size = [int64](@(Invoke-Psql 'postgres' "SELECT COALESCE(SUM(pg_database_size(datname)),0) FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres'")[0])
    $script:Pkg['DbBytes'] = $size
  } catch { Add-Check 'database checks' 'FAIL' (Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()) }
}

function Test-DirectoriesAndAcls {
  $dirs = [ordered]@{
    'audit key directory' = Get-Cfg 'Hasm__Audit__KeyDirectory'; 'audit checkpoint directory' = Get-Cfg 'Hasm__Audit__CheckpointDirectory'
    'encryption key directory' = Get-Cfg 'Hasm__Encryption__KeyDirectory'; 'company credential directory' = Get-Cfg 'Hasm__Database__CompanyCredentialDirectory'
  }
  $att = Get-Cfg 'Hasm__Attachments__StorageDirectory'
  $script:AclTargets = @()
  foreach ($k in $dirs.Keys) {
    $p = $dirs[$k]
    if (-not $p -or -not (Test-Path -LiteralPath $p -PathType Container)) { Add-Check $k 'FAIL' "not found: '$p'"; continue }
    $bad = @(Get-AclBroadFindings $p)
    foreach ($f in @(Get-ChildItem -LiteralPath $p -File -ErrorAction SilentlyContinue)) { $bad += @(Get-AclBroadFindings $f.FullName | ForEach-Object { "$($f.Name): $_" }) }
    if ($bad.Count -gt 0) { $aclStatus = 'FAIL'; if ($FixAcls) { $aclStatus = 'WARN' }; Add-Check "$k permissions" $aclStatus "broad groups hold access ($($bad -join '; ')). Fix: rerun -Upgrade with -FixAcls (documented icacls pattern, after the backup) or section 4 step 4 of docs/WINDOWS-UPGRADE-PREVIEW.md. Never re-baseline the audit to fix this."; $script:AclTargets += $p }
    else { Add-Check "$k permissions" 'PASS' $p }
  }
  if ($att -and -not (Test-Path -LiteralPath $att -PathType Container)) { Add-Check 'attachment directory' 'WARN' "configured but not found: $att" }
  $credDir = Get-Cfg 'Hasm__Database__CompanyCredentialDirectory'
  $credNames = @()
  if ($credDir -and (Test-Path -LiteralPath $credDir -PathType Container)) { $credNames = @(Get-ChildItem -LiteralPath $credDir -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) }
  $script:CompanyIds = @(Get-CompanyIdsFromFileNames $credNames)
  if ($script:CompanyIds.Count -eq 0) { Add-Check 'company ids' 'WARN' 'no company credential file found; migrate-companies output will be used for the companies' } else { Add-Check 'company ids' 'PASS' "$($script:CompanyIds.Count) company id(s) from the credential directory" }
}

function Test-CorsAndLaunch {
  if (-not $script:Cors) { return }
  if ($script:Cors.Errors.Count -gt 0) { Add-Check 'CORS configuration' 'FAIL' ($script:Cors.Errors -join '; ') }
  elseif ($script:Cors.NeedsChange) { Add-Check 'CORS configuration' 'WARN' "will be fixed in -Upgrade after the backup: $($script:Cors.Changes -join '; '). Resulting list: $($script:Cors.Origins -join ', ')" }
  else { Add-Check 'CORS configuration' 'PASS' "list form: $($script:Cors.Origins -join ', ')" }
  if ($script:Cors.NeedsChange -and $script:CfgFile -and -not (Get-TextFileInfo ([System.IO.File]::ReadAllBytes($script:CfgFile))).SafeToRewrite) { Add-Check 'launch script encoding' 'FAIL' "the CORS fix must rewrite $($script:CfgFile), which is not ASCII and has no byte-order mark: its encoding cannot be preserved. Edit the CORS lines by hand (list form: $($script:Cors.Origins -join ', ')) and rerun." }
  $base = $ApiUrl; if (-not $base) { $base = Get-Cfg 'Kestrel__Endpoints__Https__Url' 'https://localhost:7241' }
  if (-not (Test-HttpsOrigin $base)) { Add-Check 'API address' 'FAIL' "'$base' is not an https://host[:port] origin" } else { $script:ApiBase = $base.TrimEnd('/'); Add-Check 'API address' 'PASS' $script:ApiBase }
  foreach ($k in $script:Cfg.Keys) { if (Test-ForbiddenApiEnvName $k) { Add-Check 'API environment' 'WARN' "the existing configuration sets $k, which must not reach the API; the helper removes it from the API environment" } }
  if (-not (Test-Path -LiteralPath (Get-Cfg 'Kestrel__Certificates__Default__Path') -PathType Leaf)) { Add-Check 'TLS certificate files' 'FAIL' 'the configured server certificate file does not exist' }
  elseif (-not (Test-Path -LiteralPath (Get-Cfg 'Kestrel__Certificates__Default__KeyPath') -PathType Leaf)) { Add-Check 'TLS certificate files' 'FAIL' 'the configured server key file does not exist' }
  else { Add-Check 'TLS certificate files' 'PASS' 'present (never regenerated by this tool)' }
}

function Test-AuditOldTool([string]$Why) {
  $sys = Get-Cfg 'Hasm__Database__SystemDatabaseName'
  if (-not $script:OldAdmin -or -not (Test-Path -LiteralPath $script:OldAdmin)) { Add-Check "old-tool audit-verify ($Why)" 'SKIP' 'old Hasm.Admin not found'; return }
  if (-not (Get-RuntimePassword) -or -not (Get-AdminPassword)) { Add-Check "old-tool audit-verify ($Why)" 'SKIP' 'passwords unavailable (non-interactive without HASM_UPGRADE_* variables)'; return }
  $streams = @('system') + @($script:CompanyIds) + @($script:CompanyIds | ForEach-Object { "business:$_" })
  $fails = @()
  foreach ($s in $streams) {
    $r = Invoke-HasmAdmin $script:OldAdmin @('audit-verify', $s) 600
    if ($r.Exit -eq 1 -and ($r.Err -match 'Usage' -or $r.Out -match 'Usage')) { $fails += "$s (the old tool does not support this stream form)"; continue }
    if ($r.Exit -ne 0) { $fails += "$s exit $($r.Exit): $(Get-Tail $r.Err 2)" }
  }
  if ($fails.Count -gt 0) { Add-Check "old-tool audit-verify ($Why)" 'FAIL' ($fails -join '; ') } else { Add-Check "old-tool audit-verify ($Why)" 'PASS' "$($streams.Count) stream(s) exit 0" }
}

function Test-DiskSpace {
  $unsafe = Test-SafeNewFolder (Join-Path $BackupRoot 'upgrade-yyyymmdd-hhmmss') (Get-ProtectedFolders)
  if ($unsafe) { Add-Check 'backup folder location' 'FAIL' "-BackupRoot '$BackupRoot': $unsafe"; return }
  $probe = $BackupRoot; while ($probe -and -not (Test-Path -LiteralPath $probe)) { $probe = Split-Path -Parent $probe }
  if (-not $probe) { Add-Check 'backup volume' 'FAIL' "no existing parent of $BackupRoot"; return }
  $need = 2 * ([int64]$(if ($script:Pkg.ContainsKey('DbBytes')) { $script:Pkg['DbBytes'] } else { 0 }) + (Get-DirBytes (Join-Path $InstallDir 'backend')) + (Get-DirBytes (Join-Path $InstallDir 'admin')) + (Get-DirBytes (Get-Cfg 'Hasm__Attachments__StorageDirectory')) + 104857600)
  $free = Get-FreeBytes $probe
  if ($free -lt $need) { Add-Check 'backup volume free space' 'FAIL' "$([math]::Round($free / 1MB)) MB free, about $([math]::Round($need / 1MB)) MB needed (dumps + files + throwaway restore)" } else { Add-Check 'backup volume free space' 'PASS' "$([math]::Round($free / 1MB)) MB free (need about $([math]::Round($need / 1MB)) MB)" }
  try { $fmt = (New-Object System.IO.DriveInfo ([System.IO.Path]::GetPathRoot((Resolve-Path -LiteralPath $probe).Path))).DriveFormat } catch { $fmt = '' }
  if ($fmt -ne 'NTFS') { Add-Check 'backup volume file system' 'FAIL' "the backup volume is '$fmt', not NTFS: ACLs and /COPY:DATS cannot protect keys there" } else { Add-Check 'backup volume file system' 'PASS' 'NTFS' }
}

function Test-ProcessState {
  $api = @(Get-Process -Name 'Hasm.Api' -ErrorAction SilentlyContinue)
  $svc = @(Get-CimInstance Win32_Service -ErrorAction SilentlyContinue | Where-Object { $_.PathName -and $_.PathName -like "*$InstallDir*backend*Hasm.Api*" })
  $desk = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like 'hasm*' -and $_.ProcessName -ne 'Hasm.Api' -and $_.ProcessName -ne 'Hasm.Admin' -and $_.MainWindowHandle -ne 0 })
  $script:ServiceName = $null; if ($svc.Count -ge 1) { $script:ServiceName = $svc[0].Name }
  Add-Check 'running processes' 'INFO' "Hasm.Api processes: $($api.Count); API Windows service: $(if ($script:ServiceName) { $script:ServiceName } else { 'none (the original setup starts the API as a plain process)' }); desktop windows: $($desk.Count). -Upgrade stops/closes them."
}

# ---- Preflight -----------------------------------------------------------------------------------------------------------------------------------------------------------
function Invoke-PreflightChecks([bool]$IncludeAudit) {
  Test-Installation
  Initialize-Configuration
  Test-DatabaseSettings
  Test-NewPackage
  Test-PgTools
  Test-DatabaseState
  Test-DirectoriesAndAcls
  Test-CorsAndLaunch
  if ($IncludeAudit) { Test-AuditOldTool 'preflight, read-only' }
  Test-DiskSpace
  Test-ProcessState
  if (-not (Test-Elevated)) { if ($script:Modes.Preflight) { Add-Check 'elevation' 'WARN' 'not elevated: -Upgrade and -Rollback need an elevated (Administrator) PowerShell for icacls and robocopy /COPY:S' } else { Add-Check 'elevation' 'FAIL' 'start PowerShell as Administrator' } }
}

function Show-Plan {
  $ctx = @{
    InstallDir = $InstallDir; PackageRoot = $(if ($script:Pkg.ContainsKey('Root')) { $script:Pkg['Root'] } else { $PackageRoot }); PackageCommit = $(if ($script:Pkg.ContainsKey('Commit')) { $script:Pkg['Commit'] } else { 'unknown' })
    PgHost = $script:LiveHost; PgPort = $script:LivePort; Databases = @($script:Databases); CompanyIds = @($script:CompanyIds)
    BackupDir = (Join-Path $BackupRoot "upgrade-<yyyyMMdd-HHmmss>"); ThrowawayPort = $ThrowawayPort
    Launch = $(if ($script:ServiceName) { "Windows service '$($script:ServiceName)'" } elseif ($script:CfgFile) { "same mechanism as the original setup (process started by this helper with the environment parsed from $($script:CfgFile))" } else { 'same mechanism as the original setup (process started by this helper from the setup layout)' })
    CorsSummary = $(if ($script:Cors) { ($script:Cors.Origins -join ', ') + $(if ($script:Cors.NeedsChange) { ' (change needed in -Upgrade)' } else { ' (already valid)' }) } else { 'unknown' })
  }
  foreach ($l in (Format-UpgradePlan $ctx)) { Write-Log $l }
}

function Write-Summary([string]$Title) {
  Write-Log "---- $Title ----"
  foreach ($c in $script:Checks) { Write-Log ("{0,-5} {1}" -f $c.Status, $c.Name) }
}

# ---- Upgrade -------------------------------------------------------------------------------------------------------------------------------------------------------------
function Confirm-Action([string]$Prompt) {
  if ($Force) { return $true }
  if (-not $interactive) { Stop-Run $EXIT_DECLINED "confirmation needed ('$Prompt') but the session is non-interactive: pass -Force to confirm in advance." }
  $a = Read-Host -Prompt "$Prompt Type YES to continue"
  return ($a -ceq 'YES')
}

function Stop-HasmProcesses {
  if ($script:ServiceName) { try { Stop-Service -Name $script:ServiceName -Force -ErrorAction Stop; Write-Log "stopped service $($script:ServiceName)" } catch { throw "could not stop service $($script:ServiceName): $($_.Exception.Message)" } }
  foreach ($p in @(Get-Process -Name 'Hasm.Api' -ErrorAction SilentlyContinue)) {
    $path = ''; try { $path = $p.Path } catch { }
    if ($path -and (Test-PathUnder $path $InstallDir)) { Stop-Process -Id $p.Id -Force; [void]$p.WaitForExit(30000); Write-Log "stopped Hasm.Api (pid $($p.Id))" }
    elseif (-not $path) { throw "Hasm.Api (pid $($p.Id)) is running but its path cannot be read, so it cannot be shown to belong to this installation: stop it by hand and rerun." }
    else { Write-Log "Hasm.Api pid $($p.Id) runs from another folder ($path) and is left alone" 'WARN' }
  }
  foreach ($p in @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like 'hasm*' -and $_.ProcessName -notin 'Hasm.Api', 'Hasm.Admin' -and $_.MainWindowHandle -ne 0 })) {
    Write-Log "closing the desktop app window ($($p.ProcessName), pid $($p.Id))"
    [void]$p.CloseMainWindow()
    if (-not $p.WaitForExit(20000)) { throw "the desktop app (pid $($p.Id)) did not close; close it by hand and rerun (it is not killed)." }
  }
  if (@(Get-Process -Name 'Hasm.Api' -ErrorAction SilentlyContinue | Where-Object { try { Test-PathUnder $_.Path $InstallDir } catch { $true } }).Count -gt 0) { throw 'Hasm.Api is still running' }
}

function Invoke-Backup([string]$Bk) {
  $dumpDir = $Bk
  $manifest = @()
  foreach ($d in $script:Databases) {
    $f = Join-Path $dumpDir "$d.dump"
    $r = Invoke-External (Join-Path $script:PgDir 'pg_dump.exe') @('-h', $script:LiveHost, '-p', "$($script:LivePort)", '-U', $script:LiveAdminUser, '-Fc', '-f', $f, $d) (Get-PgEnv) $null 7200
    if ($r.Exit -ne 0) { throw "pg_dump of '$d' failed (exit $($r.Exit)): $(Get-Tail $r.Err)" }
    $l = Invoke-External (Join-Path $script:PgDir 'pg_restore.exe') @('--list', '-f', (Join-Path $env:TEMP "hasm-list-$stamp.txt"), $f) (Get-PgEnv) $null 600
    Remove-Item -LiteralPath (Join-Path $env:TEMP "hasm-list-$stamp.txt") -Force -ErrorAction SilentlyContinue
    if ($l.Exit -ne 0) { throw "pg_restore --list of '$d.dump' failed (exit $($l.Exit))" }
    Write-Log "dump $d.dump ok ($([math]::Round((Get-Item -LiteralPath $f).Length / 1KB)) KB), pg_restore --list ok"
  }
  $r = Invoke-External (Join-Path $script:PgDir 'pg_dumpall.exe') @('-h', $script:LiveHost, '-p', "$($script:LivePort)", '-U', $script:LiveAdminUser, '--globals-only', '--no-role-passwords', '-f', (Join-Path $Bk 'globals-no-passwords.sql')) (Get-PgEnv) $null 300
  if ($r.Exit -ne 0) { Write-Log "pg_dumpall --globals-only --no-role-passwords failed (exit $($r.Exit)); the roles are NOT in the backup (non-fatal: roles are not recreated by this tool)." 'WARN' }
  $pairs = @(
    @((Get-Cfg 'Hasm__Audit__KeyDirectory'), 'files\audit-keys'), @((Get-Cfg 'Hasm__Encryption__KeyDirectory'), 'files\encryption-keys'),
    @((Get-Cfg 'Hasm__Database__CompanyCredentialDirectory'), 'files\company-credentials'), @((Get-Cfg 'Hasm__Audit__CheckpointDirectory'), 'files\audit-checkpoints'),
    @((Get-Cfg 'Hasm__Attachments__StorageDirectory'), 'files\attachments'), @((Get-Cfg 'Hasm__Imports__StorageDirectory'), 'files\imports'),
    @((Join-Path $InstallDir 'backend'), 'old-binaries\backend'), @((Join-Path $InstallDir 'admin'), 'old-binaries\admin'))
  # TLS certificate/key and the DPAPI-protected runtime credential of the setup layout are never modified; they are copied too so the backup is a complete restore point
  if ($script:Layout) { $pairs += @(, @($script:Layout['Tls'], 'files\tls')); $pairs += @(, @($script:Layout['Secrets'], 'files\secrets')) }
  foreach ($p in $pairs) { if ($p[0]) { [void](Copy-Tree $p[0] (Join-Path $Bk $p[1]) $p[1]) } }
  if ($script:CfgFile) { Copy-Item -LiteralPath $script:CfgFile -Destination (Join-Path $Bk 'config-original.txt') -Force; $script:State.values['configBackup'] = 'config-original.txt'; $script:State.values['configFile'] = $script:CfgFile; $script:State.values['configSyntax'] = $script:CfgSyntax }
  # ACL snapshots (undo data for -FixAcls)
  $saveFailed = 0
  foreach ($p in @(@((Get-Cfg 'Hasm__Audit__CheckpointDirectory'), 'acl-checkpoints.txt'), @((Get-Cfg 'Hasm__Audit__KeyDirectory'), 'acl-audit-keys.txt'), @((Get-Cfg 'Hasm__Encryption__KeyDirectory'), 'acl-encryption-keys.txt'))) {
    if ($p[0] -and (Test-Path -LiteralPath $p[0])) {
      $sv = Invoke-External 'icacls.exe' @($p[0], '/save', (Join-Path $Bk $p[1]), '/T') $null $null 120
      if ($sv.Exit -ne 0) { $saveFailed++; Write-Log "icacls /save of $($p[0]) failed (exit $($sv.Exit)): no ACL undo data for it" 'WARN' }
    }
  }
  if ($saveFailed -gt 0 -and $script:AclTargets.Count -gt 0) { throw 'the ACL snapshot (undo data) could not be saved and an ACL correction is needed: stopping before any change' }
  $bad = @(Get-ChildItem -LiteralPath (Join-Path $Bk 'files') -Recurse -ErrorAction SilentlyContinue | ForEach-Object { Get-AclBroadFindings $_.FullName } | Select-Object -First 3)
  if ($bad.Count -gt 0) {
    Write-Log "the backup copy carries broad ACL entries copied from the source ($($bad -join ', ')); locking the backup copy down" 'WARN'
    $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    $fx = Invoke-External 'icacls.exe' @((Join-Path $Bk 'files'), '/inheritance:r', '/remove:g', '*S-1-1-0', '*S-1-5-11', '*S-1-5-32-545', '*S-1-5-32-546', '/grant:r', "${me}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '/T') $null $null 600
    if ($fx.Exit -ne 0) { throw "icacls on the backup copy failed ($($fx.Exit))" }
    $bad2 = @(Get-ChildItem -LiteralPath (Join-Path $Bk 'files') -Recurse -ErrorAction SilentlyContinue | ForEach-Object { Get-AclBroadFindings $_.FullName } | Select-Object -First 3)
    if ($bad2.Count -gt 0) { throw "the backup copy still carries broad ACL entries: $($bad2 -join ', ')" }
  }
  # SHA256 manifest and immediate verification
  $lines = @()
  foreach ($f in @(Get-ChildItem -LiteralPath $Bk -File -Recurse | Where-Object { $_.Name -notin 'SHA256SUMS.txt', 'upgrade.log', 'upgrade-state.json' })) {
    $rel = $f.FullName.Substring($Bk.Length).TrimStart('\') -replace '\\', '/'
    $lines += ((Get-FileHash -Algorithm SHA256 -LiteralPath $f.FullName).Hash.ToLowerInvariant() + '  ' + $rel)
  }
  [System.IO.File]::WriteAllText((Join-Path $Bk 'SHA256SUMS.txt'), (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
  $chk = Read-Sha256Sums (Get-Content -LiteralPath (Join-Path $Bk 'SHA256SUMS.txt') -Raw)
  foreach ($en in $chk.Entries) { if ((Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $Bk ($en.Path -replace '/', '\'))).Hash.ToLowerInvariant() -ne $en.Hash) { throw "backup manifest verification failed for $($en.Path)" } }
  Write-Log "backup manifest SHA256SUMS.txt written and re-verified ($($chk.Entries.Count) files)"
}

function Get-TableCounts([string]$HostName, [string]$Port, [string]$User, [string]$Pw, [string]$Db, [bool]$Throwaway) {
  $sql = "SELECT table_schema || '.' || table_name || '=' || (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', table_schema, table_name), false, true, '')))[1]::text FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema') AND table_type = 'BASE TABLE' ORDER BY 1"
  $e = @{ PGSSLMODE = $(if ($Throwaway) { 'disable' } else { $script:SslMode }); PGPASSWORD = $Pw; PGCONNECT_TIMEOUT = '10' }
  if (-not $Throwaway -and $PgRootCertPath) { $e['PGSSLROOTCERT'] = $PgRootCertPath }
  $r = Invoke-External (Join-Path $script:PgDir 'psql.exe') @('-h', $HostName, '-p', $Port, '-U', $User, '-d', $Db, '-At', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-c', $sql) $e $null 600
  if ($r.Exit -ne 0) { return $null }
  return @($r.Out -split "`r?`n" | Where-Object { $_ -ne '' })
}

function Invoke-ThrowawayRestore([string]$Bk) {
  $tdir = Join-Path $BackupRoot "_throwaway-$stamp"
  $tport = "$ThrowawayPort"
  $started = $false
  $tuser = 'hasm_throwaway'
  $tpw = New-RandomSecret 32
  Add-Secret $tpw
  try {
    $q = Invoke-External 'powershell.exe' @('-NoProfile', '-Command', "try { `$l = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $ThrowawayPort); `$l.Start(); `$l.Stop(); exit 0 } catch { exit 9 }") $null $null 30
    if ($q.Exit -ne 0) { throw "throwaway port $ThrowawayPort is already in use; pass another -ThrowawayPort (never 5432 or $($script:LivePort))" }
    Protect-Folder $tdir
    $data = Join-Path $tdir 'data'; $pwfile = Join-Path $tdir 'pw.txt'
    [System.IO.File]::WriteAllText($pwfile, $tpw)
    try {
      $i = Invoke-External (Join-Path $script:PgDir 'initdb.exe') @('-D', $data, '-U', $tuser, '--auth=scram-sha-256', '--encoding=UTF8', "--pwfile=$pwfile") $null $null 300
      if ($i.Exit -ne 0) { throw "initdb of the throwaway instance failed (exit $($i.Exit)): $(Get-Tail $i.Err)" }
    } finally { Remove-Item -LiteralPath $pwfile -Force -ErrorAction SilentlyContinue }
    # pg_ctl leaves the postmaster running with inherited handles: start it with file redirection and wait for pg_ctl only (same pattern as windows-test-smoke.yml).
    $nul = Join-Path $tdir 'empty.in'; Set-Content -LiteralPath $nul -Value ''
    $pgArgs = @('start', '-D', ('"' + $data + '"'), '-w', '-t', '60', '-l', ('"' + (Join-Path $tdir 'pg.log') + '"'), '-o', "`"-p $tport -c listen_addresses=localhost`"")
    $pc = Start-Process -FilePath (Join-Path $script:PgDir 'pg_ctl.exe') -ArgumentList $pgArgs -PassThru -NoNewWindow -RedirectStandardInput $nul -RedirectStandardOutput (Join-Path $tdir 'pg_ctl.out') -RedirectStandardError (Join-Path $tdir 'pg_ctl.err')
    if (-not $pc.WaitForExit(120000)) { try { $pc.Kill() } catch { }; throw 'pg_ctl start of the throwaway instance did not return within 120 s' }
    if ($pc.ExitCode -ne 0) { throw "pg_ctl start of the throwaway instance failed (exit $($pc.ExitCode))" }
    $started = $true
    $te = @{ PGSSLMODE = 'disable'; PGPASSWORD = $tpw; PGCONNECT_TIMEOUT = '10' }
    $tpsql = { param([string]$Db, [string]$Sql) $r = Invoke-External (Join-Path $script:PgDir 'psql.exe') @('-h', 'localhost', '-p', $tport, '-U', $tuser, '-d', $Db, '-At', '-F', '|', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-c', $Sql) $te $null 300; if ($r.Exit -ne 0) { throw "throwaway psql failed (exit $($r.Exit)): $(Get-Tail $r.Err)" }; return @($r.Out -split "`r?`n" | Where-Object { $_ -ne '' }) }
    $one = @(& $tpsql 'postgres' 'SELECT 1')
    if ($one.Count -ne 1 -or $one[0] -ne '1') { throw 'the throwaway instance does not answer' }
    foreach ($d in $script:Databases) {
      $meta = @(Invoke-Psql 'postgres' "SELECT pg_encoding_to_char(encoding), datcollate, datctype FROM pg_database WHERE datname = '$d'")
      $mp = ([string]$meta[0]) -split '\|'
      if ($mp.Count -ne 3) { throw "could not read encoding and locale of '$d'" }
      [void](& $tpsql 'postgres' (New-CreateDatabaseSql $d $mp[0] $mp[1] $mp[2]))
      $rr = Invoke-External (Join-Path $script:PgDir 'pg_restore.exe') @('--no-owner', '--no-privileges', '--exit-on-error', '-h', 'localhost', '-p', $tport, '-U', $tuser, '-d', $d, (Join-Path $Bk "$d.dump")) $te $null 7200
      if ($rr.Exit -ne 0) { throw "pg_restore of '$d' into the throwaway instance FAILED (exit $($rr.Exit)): $(Get-Tail $rr.Err)" }
      $jr = @(& $tpsql $d 'SELECT version, name FROM migration_journal ORDER BY version')
      $live = @($script:JournalBefore[$d].Rows)
      if (($jr -join "`n") -cne ($live -join "`n")) { throw "restored migration journal of '$d' differs from the live database" }
      $tc = Get-TableCounts 'localhost' $tport $tuser $tpw $d $true
      $lc = Get-TableCounts $script:LiveHost "$($script:LivePort)" $script:LiveAdminUser (Get-AdminPassword) $d $false
      if ($null -eq $tc -or $null -eq $lc) { throw "the row counts of '$d' could not be read on the live or the restored database; the restore is NOT verified (mandatory)" }
      elseif (($tc -join "`n") -cne ($lc -join "`n")) { throw "restored table row counts of '$d' differ from the live database" }
      else { Write-Log "restore verification of '$d': journal ($($jr.Count) rows) and row counts of $($tc.Count) tables identical" }
    }
  } finally {
    if ($started -or (Test-Path -LiteralPath (Join-Path $tdir 'data\postmaster.pid'))) { $s = Start-Process -FilePath (Join-Path $script:PgDir 'pg_ctl.exe') -ArgumentList @('stop', '-D', ('"' + (Join-Path $tdir 'data') + '"'), '-m', 'immediate') -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $env:TEMP "hasm-pgstop-$stamp.out") -RedirectStandardError (Join-Path $env:TEMP "hasm-pgstop-$stamp.err"); [void]$s.WaitForExit(60000); Remove-Item (Join-Path $env:TEMP "hasm-pgstop-$stamp.*") -Force -ErrorAction SilentlyContinue }
    $expectedPrefix = [System.IO.Path]::GetFullPath($BackupRoot).TrimEnd('\') + '\_throwaway-'
    if ((Test-Path -LiteralPath $tdir) -and ([System.IO.Path]::GetFullPath($tdir)).StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
      Remove-Item -LiteralPath $tdir -Recurse -Force -ErrorAction SilentlyContinue
      if (Test-Path -LiteralPath $tdir) { Write-Log "the throwaway instance folder $tdir could NOT be removed (it holds a copy of all data): stop any postgres process on port $tport and delete the folder by hand." 'ERROR' } else { Write-Log 'throwaway PostgreSQL instance stopped and removed' }
    }
  }
}

function Update-LaunchConfigCors([string]$Bk) {
  if (-not $script:Cors -or -not $script:Cors.NeedsChange) { return }
  if (-not $script:CfgFile) { Write-Log "CORS: no launch script; the helper-started API uses the corrected list ($($script:Cors.Origins -join ', ')) and nothing is persisted." 'WARN'; return }
  $bytes = [System.IO.File]::ReadAllBytes($script:CfgFile)
  $info = Get-TextFileInfo $bytes
  if (-not $info.SafeToRewrite) { throw "refusing to rewrite $($script:CfgFile): it is not ASCII and has no byte-order mark, so its encoding cannot be preserved (Windows PowerShell 5.1 / cmd.exe would read it differently). Edit the CORS lines by hand: $($script:Cors.Origins -join ', ')" }
  $new = Update-ConfigLinesCors $script:CfgLines $script:CfgEntries $script:Cors.Origins $script:CfgSyntax
  [System.IO.File]::WriteAllText($script:CfgFile, ((@($new) -join $info.NewLine) + $info.NewLine), (Get-TextEncodingObject $info.Encoding))
  $script:State.values['configEdited'] = $true
  foreach ($c in $script:Cors.Changes) { Write-Log "CORS change in $($script:CfgFile): $c (the original is in the backup as config-original.txt)" }
}

function Repair-Acls([string]$Bk) {
  if ($script:AclTargets.Count -eq 0) { return }
  if (-not $FixAcls) { throw "ACL correction needed for: $($script:AclTargets -join ', '). Rerun with -FixAcls (or fix by hand per docs section 4 step 4); nothing else was changed." }
  $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
  foreach ($p in $script:AclTargets) {
    $items = @($p) + @(Get-ChildItem -LiteralPath $p -File -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
    foreach ($i in $items) {
      $isDir = (Get-Item -LiteralPath $i).PSIsContainer
      if ($isDir) { $grants = @("${me}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F') } else { $grants = @("${me}:F", '*S-1-5-18:F', '*S-1-5-32-544:F') }
      $r = Invoke-External 'icacls.exe' (@($i, '/inheritance:r', '/remove:g', '*S-1-1-0', '*S-1-5-11', '*S-1-5-32-545', '*S-1-5-32-546', '/grant:r') + $grants) $null $null 120
      if ($r.Exit -ne 0) { throw "icacls failed ($($r.Exit)) for $i" }
    }
    if (@(Get-AclBroadFindings $p).Count -gt 0) { throw "$p still grants broad access after the correction" }
    Write-Log "ACL corrected for $p (undo data: acl-*.txt in the backup folder)"
  }
}

function Invoke-Migrations([string]$AdminExe) {
  $steps = @(@('init-system-db'), @('migrate-companies'), @('grant-system-runtime'))
  $companyIds = New-Object System.Collections.Generic.List[string]
  foreach ($c in $script:CompanyIds) { $companyIds.Add($c) }
  foreach ($s in $steps) {
    $r = Invoke-HasmAdmin $AdminExe $s 1800
    Write-Log "Hasm.Admin $($s[0]) exit $($r.Exit): $(Get-Tail $r.Out 4)"
    if ($r.Exit -ne 0) { throw "Hasm.Admin $($s[0]) failed with exit $($r.Exit): $(Get-Tail $r.Err 4)" }
    if ($s[0] -eq 'migrate-companies') {
      if ($r.Out -match '(?m): (Failed|Busy)\b') { throw 'migrate-companies reported a Failed or Busy company' }
      # only companies that migrate-companies reports Migrated/UpToDate are granted; NotReady (pending) ones are never touched. With such lines present they replace the credential-file list.
      $ready = @(Get-MigratedCompanyIds $r.Out)
      if ($r.Out -match '(?im)^\s*Company\s') { $companyIds.Clear() }
      foreach ($id in $ready) { if (-not $companyIds.Contains($id)) { $companyIds.Add($id) } }
    }
    Complete-Step "migrate:$($s[0])"
  }
  foreach ($id in $companyIds) {
    $r = Invoke-HasmAdmin $AdminExe @('grant-company-runtime', $id) 900
    Write-Log "Hasm.Admin grant-company-runtime $id exit $($r.Exit)"
    if ($r.Exit -ne 0) { throw "grant-company-runtime $id failed with exit $($r.Exit): $(Get-Tail $r.Err 4)" }
  }
  $script:CompanyIds = @($companyIds.ToArray())
  $script:State.values['companyIds'] = ($script:CompanyIds -join ',')
  Complete-Step 'migrate:grant-company-runtime' "$($companyIds.Count) company(ies)"
  $ar = Invoke-HasmAdmin $AdminExe @('audit-readiness') 900
  if (-not (Test-AuditReadinessComplete ($ar.Out + "`n" + $ar.Err) $ar.Exit)) { throw "audit-readiness is not COMPLETE (exit $($ar.Exit)): $(Get-Tail $ar.Out 6) $(Get-Tail $ar.Err 3). The API is NOT started." }
  Complete-Step 'migrate:audit-readiness' 'COMPLETE'
}

# Starts the API like setup-test-environment.ps1: runtime variables only, through cmd.exe with output redirected to files.
function Start-HasmApi([string]$ApiExe) {
  if ($script:ServiceName) { Start-Service -Name $script:ServiceName; Write-Log "started service $($script:ServiceName)"; return }
  $e = @{}
  foreach ($k in $script:Cfg.Keys) { if (-not (Test-ForbiddenApiEnvName $k)) { $e[$k] = $script:Cfg[$k] } }
  foreach ($k in @($e.Keys)) { if ($k -imatch '\ACors__AllowedOrigins') { [void]$e.Remove($k) } }
  for ($i = 0; $i -lt $script:Cors.Origins.Count; $i++) { $e["Cors__AllowedOrigins__$i"] = $script:Cors.Origins[$i] }
  $e['Hasm__Database__Host'] = $script:LiveHost; $e['Hasm__Database__Port'] = "$($script:LivePort)"
  $rt = Get-RuntimePassword; if ($rt) { $e['Hasm__Database__Password'] = $rt }
  if (-not $e.ContainsKey('ASPNETCORE_ENVIRONMENT')) { $e['ASPNETCORE_ENVIRONMENT'] = 'Production' }
  $final = New-UpgradeCleanEnv $e $procEnv
  $forbidden = @($final.Keys | Where-Object { Test-ForbiddenApiEnvName $_ })
  if ($forbidden.Count -gt 0) { throw "internal check failed: the API environment would contain administrative variables: $($forbidden -join ', ')" }
  $logDir = Join-Path $InstallDir 'logs'; Protect-Folder $logDir -AllowExisting
  $out = Join-Path $logDir "api-upgrade-$stamp.out.log"; $err = Join-Path $logDir "api-upgrade-$stamp.err.log"
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $env:ComSpec; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
  $psi.WorkingDirectory = Split-Path -Parent $ApiExe
  $psi.EnvironmentVariables.Clear()
  foreach ($k in $final.Keys) { $psi.EnvironmentVariables[$k] = [string]$final[$k] }
  $psi.Arguments = '/d /c ""' + $ApiExe + '" 1>"' + $out + '" 2>"' + $err + '" <NUL"'
  $p = [System.Diagnostics.Process]::Start($psi)
  $apiPid = $p.Id
  for ($i = 0; $i -lt 20; $i++) {
    $child = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id)" -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'Hasm.Api.exe' }) | Select-Object -First 1   # not @()[0]: indexing an empty array throws under strict mode
    if ($child) { $apiPid = $child.ProcessId; break }
    if ($p.HasExited) { break }
    Start-Sleep -Milliseconds 250
  }
  Set-Content -LiteralPath (Join-Path $logDir 'api.pid') -Value $apiPid -Encoding ASCII
  $script:State.values['apiPid'] = $apiPid; $script:State.values['apiLogs'] = "$out; $err"
  Write-Log "API started (pid $apiPid); output goes to $out and $err"
}

function Get-Health([string]$Path) {
  $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
  if (-not $curl) { throw 'curl.exe not found' }
  $a = @('--silent', '--show-error', '--fail', '--max-time', '8')
  $ca = $CaCertPath; if (-not $ca -and $script:Layout -and (Test-Path -LiteralPath (Join-Path $script:Layout['Tls'] 'ca.pem'))) { $ca = Join-Path $script:Layout['Tls'] 'ca.pem' }
  if ($ca) { $a += @('--ssl-no-revoke', '--cacert', $ca) }
  $r = Invoke-External $curl.Source ($a + @("$($script:ApiBase)$Path")) $null $null 30
  return $r
}
function Wait-ApiHealthy([string]$Path, [int]$Seconds = 90) {
  $deadline = (Get-Date).AddSeconds($Seconds); $last = ''
  while ((Get-Date) -lt $deadline) {
    try { $r = Get-Health $Path; if ($r.Exit -eq 0) { return $r.Out.Trim() }; $last = "curl exit $($r.Exit)" } catch { $last = $_.Exception.Message }
    Start-Sleep -Seconds 2
  }
  throw "no healthy answer from $($script:ApiBase)$Path within $Seconds s ($last)"
}

function Test-PostUpgrade([string]$AdminExe, [hashtable]$KeyHashesBefore, [bool]$SkipReadiness = $false) {
  $fails = @()
  try { $h = Wait-ApiHealthy '/api/v1/health'; Write-Log "GET /api/v1/health -> $h"; if ($h -notmatch 'healthy') { $fails += '/api/v1/health did not report healthy' } } catch { $fails += $_.Exception.Message }
  try { $h = Wait-ApiHealthy '/api/v1/health/ready' 60; Write-Log "GET /api/v1/health/ready -> $h"; if ($h -notmatch 'ready') { $fails += '/api/v1/health/ready did not report ready' } } catch { $fails += $_.Exception.Message }
  try {
    foreach ($d in $script:Databases) { $j = @(Invoke-Psql $d 'SELECT version, name FROM migration_journal ORDER BY version'); Write-Log "database $d reachable, journal highest v$(Get-HighestMigrationVersion $j)" }
  } catch { $fails += "database connectivity: $($_.Exception.Message)" }
  $streams = @('system') + @($script:CompanyIds) + @($script:CompanyIds | ForEach-Object { "business:$_" })
  foreach ($s in $streams) {
    $r = Invoke-HasmAdmin $AdminExe @('audit-verify', $s) 600
    if ($r.Exit -ne 0) { $fails += "audit-verify $s exit $($r.Exit)" } else { Write-Log "audit-verify $s exit 0" }
  }
  if (-not $SkipReadiness) {
    $ar = Invoke-HasmAdmin $AdminExe @('audit-readiness') 900
    if (-not (Test-AuditReadinessComplete ($ar.Out + "`n" + $ar.Err) $ar.Exit)) { $fails += "audit-readiness exit $($ar.Exit)" }
  }
  foreach ($pair in @(@('audit-keys', 'Hasm__Audit__KeyDirectory'), @('enc-keys', 'Hasm__Encryption__KeyDirectory'), @('credentials', 'Hasm__Database__CompanyCredentialDirectory'))) {
    $diff = @(Compare-TreeHashes $KeyHashesBefore[$pair[0]] (Get-TreeHashes (Get-Cfg $pair[1])))
    if ($diff.Count -gt 0) { $fails += "$($pair[0]) changed during the upgrade: $($diff -join ', ')" } else { Write-Log "$($pair[0]): every file hash unchanged" }
  }
  return $fails
}

function Test-MayStartApi { return ((-not (Test-Elevated)) -or [bool]$AllowElevatedApi) }
function Get-StartApiInstruction([string]$Bk) {
  # every non-secret parameter that -StartApi needs to rebuild the same configuration, health check and tool lookup (passwords are never printed: HASM_UPGRADE_* or a prompt)
  $v = @{ BackupDir = $Bk; InstallDir = $InstallDir; PgAdminUser = $script:LiveAdminUser; PgRoleAdminUser = $script:LiveRoleAdminUser; PgBinDir = $PgBinDir; CaCertPath = $CaCertPath; PgRootCertPath = $PgRootCertPath
    ApiUrl = $ApiUrl; PgHost = $PgHost; PgPort = $PgPort; WorkDir = $WorkDir; ConfigFile = $ConfigFile }
  return (Format-StartApiCommand $script:StartApiParameterNames $v)
}
function Read-KeyHashes([string]$Path) {
  $o = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
  $r = @{}
  foreach ($grp in $o.PSObject.Properties) { $h = @{}; if ($null -ne $grp.Value) { foreach ($f in $grp.Value.PSObject.Properties) { $h[$f.Name] = [string]$f.Value } }; $r[$grp.Name] = $h }
  return $r
}

function Invoke-UpgradeMode {
  $bk = $BackupDir
  $resume = $false
  if ($bk) {
    if (-not (Test-Path -LiteralPath (Join-Path $bk 'upgrade-state.json'))) { Stop-Run $EXIT_USAGE "$bk has no upgrade-state.json (resume needs the backup folder of the failed run)" }
    $script:State = ConvertFrom-UpgradeStateJson (Get-Content -LiteralPath (Join-Path $bk 'upgrade-state.json') -Raw)
    $resume = $true
    if (Test-UpgradeStepDone $script:State 'restore-verified') { Stop-Run $EXIT_USAGE 'this run already passed the restore verification and may have modified the installation: resuming it automatically is refused. Use -Rollback, or the manual procedure, after reading upgrade-state.json.' }
  }
  Invoke-PreflightChecks $false
  Show-Plan
  Write-Summary 'preflight results'
  Assert-ChecksOrStop
  if ($script:Cors.Errors.Count -gt 0) { Stop-Run $EXIT_REFUSED 'CORS origins need manual correction.' }
  $dbs = ($script:Databases -join ', ')
  if (-not (Confirm-Action "About to upgrade $InstallDir against the databases [$dbs] on port $($script:LivePort) using package commit $($script:Pkg['Commit']).")) { Stop-Run $EXIT_DECLINED 'the operator declined.' }
  if (-not $resume) { $bk = Join-Path $BackupRoot "upgrade-$stamp" }
  if (-not (Test-Path -LiteralPath $BackupRoot)) { New-Item -ItemType Directory -Force -Path $BackupRoot | Out-Null }   # the root itself is never re-permissioned; only the new run folder is locked down
  Protect-Folder $bk
  Open-LogFile (Join-Path $bk 'upgrade.log')
  if (-not $resume) { $script:State = New-UpgradeState $stamp $InstallDir $bk }
  $script:StateFile = Join-Path $bk 'upgrade-state.json'
  $script:State.values['packageCommit'] = $script:Pkg['Commit']; $script:State.values['pgPort'] = $script:LivePort; $script:State.values['databases'] = ($script:Databases -join ','); $script:State.values['companyIds'] = ($script:CompanyIds -join ',')
  Complete-Step 'backup-folder-locked' $bk
  $keyHashes = @{ 'audit-keys' = (Get-TreeHashes (Get-Cfg 'Hasm__Audit__KeyDirectory')); 'enc-keys' = (Get-TreeHashes (Get-Cfg 'Hasm__Encryption__KeyDirectory')); 'credentials' = (Get-TreeHashes (Get-Cfg 'Hasm__Database__CompanyCredentialDirectory')) }
  [System.IO.File]::WriteAllText((Join-Path $bk 'key-hashes.json'), (ConvertTo-Json -InputObject $keyHashes -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
  $ckBefore = Get-TreeHashes (Get-Cfg 'Hasm__Audit__CheckpointDirectory')
  $modified = $false
  try {
    Stop-HasmProcesses
    Complete-Step 'stopped-api-and-app'
    $conn = @(Invoke-Psql 'postgres' ("SELECT count(*) FROM pg_stat_activity WHERE pid <> pg_backend_pid() AND datname = ANY(ARRAY[" + (($script:Databases | ForEach-Object { "'$_'" }) -join ',') + "])"))[0]
    if ([int]$conn -ne 0) { throw "$conn other connection(s) are open on the HASM databases; close them and rerun" }
    Test-AuditOldTool 'API stopped'
    Assert-ChecksOrStop
  } catch { Stop-Run $EXIT_BACKUP "before backup: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()). Nothing was modified." }
  try {
    Invoke-Backup $bk
    Complete-Step 'backup-verified'
    Invoke-ThrowawayRestore $bk
    Complete-Step 'restore-verified' 'all dumps restored on the isolated throwaway instance; journals and row counts equal'
  } catch { Stop-Run $EXIT_BACKUP "backup or restore verification failed: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()). The live databases and binaries were NOT modified (the API/desktop app were stopped: restart them from the old installation)." }
  # ---- from here on the installation is modified
  $stage = Join-Path $InstallDir ".upgrade-$stamp"
  try {
    Expand-BackendZip (Join-Path $script:Pkg['Root'] 'backend\HASM-Backend-win-x64.zip') $stage
    Complete-Step 'new-binaries-staged' $stage
    $newAdmin = Join-Path $stage 'admin\Hasm.Admin.exe'
    $pre = Invoke-HasmAdmin $newAdmin @('audit-readiness') 900
    Write-Log "new-tool audit-readiness BEFORE migration (information only): exit $($pre.Exit)"
    Repair-Acls $bk
    Update-LaunchConfigCors $bk
    $modified = $true
    Complete-Step 'config-and-acl-prepared'
    Invoke-Migrations $newAdmin
    # switch binaries by rename
    $oldBackend = Join-Path $InstallDir "backend.old-$stamp"; $oldAdmin = Join-Path $InstallDir "admin.old-$stamp"
    $script:State.values['oldBackend'] = $oldBackend; $script:State.values['oldAdmin'] = $oldAdmin; Save-State   # recorded BEFORE the first rename so a failure in between can be rolled back by name
    Rename-Item -LiteralPath (Join-Path $InstallDir 'backend') -NewName "backend.old-$stamp"
    try { Rename-Item -LiteralPath (Join-Path $InstallDir 'admin') -NewName "admin.old-$stamp" } catch { Rename-Item -LiteralPath $oldBackend -NewName 'backend'; throw }
    Move-Item -LiteralPath (Join-Path $stage 'backend') -Destination (Join-Path $InstallDir 'backend')
    Move-Item -LiteralPath (Join-Path $stage 'admin') -Destination (Join-Path $InstallDir 'admin')
    Complete-Step 'binaries-switched' "old folders kept: backend.old-$stamp, admin.old-$stamp"
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
  } catch { Stop-Run $EXIT_STEP "upgrade step failed: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()). Databases may be partly migrated. Backup: $bk. Roll back with: .\upgrade-hasm.ps1 -Rollback -BackupDir '$bk' [-RestoreDatabases]." }
  $desktopFailed = $false
  if (-not $SkipDesktopInstall -and $script:Pkg.ContainsKey('Installer')) {
    try {
      if (Confirm-Action 'Install the new desktop app (silent NSIS installer) over the existing one?') {
        $p = Start-Process -FilePath $script:Pkg['Installer'] -ArgumentList '/S' -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "installer exit code $($p.ExitCode)" }
        Complete-Step 'desktop-installed'
      } else { Write-Log 'desktop installation declined; skipped' 'WARN' }
    } catch { $desktopFailed = $true; Write-Log "desktop installation failed: $($_.Exception.Message) (the backend upgrade is unaffected; install the desktop app by hand)" 'ERROR' }
  }
  if (-not (Test-MayStartApi)) {
    Complete-Step 'api-start-deferred' 'elevated shell'
    Stop-Run $EXIT_VERIFY "Files and databases are upgraded, but the API was NOT started: this shell is elevated and the network-facing API must not run with an Administrator token. Open a NON-elevated PowerShell as the same Windows user and run: $(Get-StartApiInstruction $bk)"
  }
  try {
    Start-HasmApi (Join-Path $InstallDir 'backend\Hasm.Api.exe')
    Complete-Step 'api-started'
  } catch { Stop-Run $EXIT_VERIFY "the API could not be started: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()). Databases are migrated; fix the cause or use -Rollback -RestoreDatabases." }
  $fails = @(Test-PostUpgrade (Join-Path $InstallDir 'admin\Hasm.Admin.exe') $keyHashes)
  $ckAfter = Get-TreeHashes (Get-Cfg 'Hasm__Audit__CheckpointDirectory')
  $ckDiff = @(Compare-TreeHashes $ckBefore $ckAfter)
  Write-Log "audit checkpoints: $($ckBefore.Count) file(s) before, $($ckAfter.Count) after; $($ckDiff.Count) changed (a checkpoint grows with audited events; none is deleted)"
  if ($ckAfter.Count -lt $ckBefore.Count) { $fails += 'audit checkpoint files are missing after the upgrade' }
  if ($fails.Count -gt 0) { Stop-Run $EXIT_VERIFY "post-upgrade verification failed: $($fails -join '; '). Backup: $bk." }
  Complete-Step 'verified'
  if ($desktopFailed) { Stop-Run $EXIT_VERIFY 'backend upgraded and verified, but the desktop installation failed (see the log).' }
  Write-Log "UPGRADE COMPLETE. Backup and state: $bk. Old binaries kept in $InstallDir (backend.old-$stamp, admin.old-$stamp). Do not delete them until the new version is accepted."
  exit $EXIT_OK
}

# ---- Rollback ------------------------------------------------------------------------------------------------------------------------------------------------------------
function Invoke-RollbackMode {
  $bk = $BackupDir
  $sf = Join-Path $bk 'upgrade-state.json'
  if (-not (Test-Path -LiteralPath $sf)) { Stop-Run $EXIT_USAGE "no upgrade-state.json in $bk" }
  $script:State = ConvertFrom-UpgradeStateJson (Get-Content -LiteralPath $sf -Raw)
  $script:StateFile = $sf
  Open-LogFile (Join-Path $bk "rollback-$stamp.log")
  if (-not (Test-Elevated)) { Stop-Run $EXIT_ROLLBACK 'start PowerShell as Administrator' }
  if ($script:State.installDir -ne $InstallDir) { Stop-Run $EXIT_ROLLBACK "the state belongs to install dir '$($script:State.installDir)', not '$InstallDir'" }
  if (-not (Test-UpgradeStepDone $script:State 'backup-verified')) { Stop-Run $EXIT_ROLLBACK 'the backup of this run was never verified; nothing to restore from' }
  $chk = Read-Sha256Sums (Get-Content -LiteralPath (Join-Path $bk 'SHA256SUMS.txt') -Raw)
  foreach ($en in $chk.Entries) { $fp = Join-Path $bk ($en.Path -replace '/', '\'); if (-not (Test-Path -LiteralPath $fp) -or (Get-FileHash -Algorithm SHA256 -LiteralPath $fp).Hash.ToLowerInvariant() -ne $en.Hash) { Stop-Run $EXIT_ROLLBACK "the backup is damaged: $($en.Path)" } }
  Write-Log "backup manifest verified ($($chk.Entries.Count) files)"
  $vals = $script:State.values
  # restore the launch configuration first (the original file is in the backup) so the configuration below is the old one
  if ($vals.ContainsKey('configEdited') -and $vals['configEdited'] -and $vals.ContainsKey('configFile')) { Copy-Item -LiteralPath (Join-Path $bk 'config-original.txt') -Destination ([string]$vals['configFile']) -Force; Write-Log "launch configuration restored from the backup: $($vals['configFile'])" }
  if (-not $ConfigFile -and $vals.ContainsKey('configFile')) { $ConfigFile = [string]$vals['configFile'] }
  Initialize-Configuration
  Test-DatabaseSettings
  Test-PgTools
  Test-ProcessState
  $script:ApiBase = (Get-Cfg 'Kestrel__Endpoints__Https__Url' 'https://localhost:7241').TrimEnd('/')
  $script:Databases = @(([string]$vals['databases']) -split ',' | Where-Object { $_ })
  $script:CompanyIds = @(([string]$vals['companyIds']) -split ',' | Where-Object { $_ })
  # the state file is not covered by the backup manifest: its values are re-validated before they reach SQL, a command line or a path
  foreach ($d in $script:Databases) { if (-not (Test-PgDatabaseName $d)) { Stop-Run $EXIT_ROLLBACK "the state file lists an unsafe database name '$d'" } }
  foreach ($c in $script:CompanyIds) { if (-not (Test-CompanyIdText $c)) { Stop-Run $EXIT_ROLLBACK "the state file lists an invalid company id '$c'" } }
  $failed = @($script:Checks | Where-Object { $_.Status -eq 'FAIL' })
  if ($failed.Count -gt 0) { Stop-Run $EXIT_ROLLBACK "configuration cannot be loaded: $(($failed | ForEach-Object { $_.Name }) -join '; ')" }
  $migrated = ((Test-UpgradeStepDone $script:State 'migrate:init-system-db') -or (Test-UpgradeStepDone $script:State 'config-and-acl-prepared'))
  if ($RestoreDatabases -and -not (Test-RestoreAllowed $script:State)) { Stop-Run $EXIT_ROLLBACK 'database restore refused: this run never passed the restore verification and started modifying, so the live databases are untouched and must not be replaced.' }
  if ($RestoreDatabases) {
    $typed = $env:HASM_UPGRADE_RESTORE_CONFIRM
    if (-not $typed) {
      if (-not $interactive) { Stop-Run $EXIT_DECLINED 'database restore needs the typed confirmation (HASM_UPGRADE_RESTORE_CONFIRM in non-interactive runs).' }
      Write-Log "Restoring REPLACES these databases with the backup (the current ones are renamed to <name>_failed_$stamp, never dropped). Type EXACTLY this text to confirm: $((($script:Databases | Sort-Object -CaseSensitive) -join ','))"
      $typed = Read-Host -Prompt 'Type the sorted, comma separated database names exactly as printed above to confirm'
    }
    if (-not (Test-RestoreConfirmation $script:Databases $typed)) { Stop-Run $EXIT_DECLINED 'the typed confirmation does not match the database names; nothing was restored.' }
  }
  try {
    Stop-HasmProcesses
    # binaries
    foreach ($n in @('backend', 'admin')) {
      $cur = Join-Path $InstallDir $n
      $old = ''; $key = Get-OldBinaryStateKey $n
      if ($vals.ContainsKey($key)) { $old = [string]$vals[$key] }
      if (-not $old -or -not (Test-Path -LiteralPath $old)) { $old = Join-Path $InstallDir "$n.old-$($script:State.stamp)" }
      if (Test-Path -LiteralPath $old) {
        if (Test-Path -LiteralPath $cur) { Rename-Item -LiteralPath $cur -NewName "$n.failed-$stamp" }
        Rename-Item -LiteralPath $old -NewName $n
      } elseif (-not (Test-Path -LiteralPath $cur)) { [void](Copy-Tree (Join-Path $bk "old-binaries\$n") $cur "old $n") }
      elseif ($migrated) { Write-Log "old $n folder not found by name; the current folder is left and the backup copy is in $bk\old-binaries\$n" 'WARN' }
      Write-Log "binaries restored: $n"
    }
    if ($RestoreDatabases) {
      $sysDb = Get-Cfg 'Hasm__Database__SystemDatabaseName'
      if (-not (Get-AdminPassword)) { throw 'no PostgreSQL administrator password available' }
      # every database must be free BEFORE any is renamed (a non-superuser cannot end other roles' sessions), and the encoding/locale of each is read before the rename
      $inUse = @(Invoke-Psql 'postgres' ("SELECT datname || ':' || count(*) FROM pg_stat_activity WHERE pid <> pg_backend_pid() AND datname = ANY(ARRAY[" + (($script:Databases | ForEach-Object { "'$_'" }) -join ',') + "]) GROUP BY datname"))
      if ($inUse.Count -gt 0) { throw "connections are open on: $($inUse -join ', '); close them and rerun (nothing was renamed or restored)" }
      $createSql = @{}
      foreach ($d in $script:Databases) {
        $meta = @(Invoke-Psql 'postgres' "SELECT pg_encoding_to_char(encoding), datcollate, datctype FROM pg_database WHERE datname = '$d'")
        $mp = ([string]$meta[0]) -split '\|'
        if ($mp.Count -ne 3) { throw "could not read encoding and locale of '$d'" }
        $createSql[$d] = New-CreateDatabaseSql $d $mp[0] $mp[1] $mp[2]
      }
      foreach ($d in $script:Databases) {
        [void](Invoke-Psql 'postgres' "ALTER DATABASE `"$d`" RENAME TO `"${d}_failed_$stamp`"")
        [void](Invoke-Psql 'postgres' $createSql[$d])
        $rr = Invoke-External (Join-Path $script:PgDir 'pg_restore.exe') @('--no-owner', '--no-privileges', '--exit-on-error', '--single-transaction', '-h', $script:LiveHost, '-p', "$($script:LivePort)", '-U', $script:LiveAdminUser, '-d', $d, (Join-Path $bk "$d.dump")) (Get-PgEnv) $null 7200
        if ($rr.Exit -ne 0) { throw "pg_restore of '$d' failed (exit $($rr.Exit)): $(Get-Tail $rr.Err). The failed state is kept as ${d}_failed_$stamp." }
        Write-Log "database $d restored from the backup (previous state kept as ${d}_failed_$stamp)"
      }
      # checkpoints must match the database state: the current folder is renamed and the backup copy restored into a protected new folder
      $ck = Get-Cfg 'Hasm__Audit__CheckpointDirectory'
      if (Test-Path -LiteralPath $ck) { Rename-Item -LiteralPath $ck -NewName ((Split-Path -Leaf $ck) + ".failed-$stamp") }
      Protect-Folder $ck -AllowExisting
      [void](Copy-Tree (Join-Path $bk 'files\audit-checkpoints') $ck 'audit checkpoints')
      foreach ($pair in @(@('files\audit-keys', 'Hasm__Audit__KeyDirectory'), @('files\encryption-keys', 'Hasm__Encryption__KeyDirectory'), @('files\company-credentials', 'Hasm__Database__CompanyCredentialDirectory'), @('files\attachments', 'Hasm__Attachments__StorageDirectory'))) {
        $target = Get-Cfg $pair[1]; if ($target) { [void](Copy-Tree (Join-Path $bk $pair[0]) $target $pair[0]) }
      }
      $oldAdmin = Join-Path $InstallDir 'admin\Hasm.Admin.exe'
      $g = Invoke-HasmAdmin $oldAdmin @('grant-system-runtime') 900
      if ($g.Exit -ne 0) { Write-Log "old-tool grant-system-runtime exit $($g.Exit): $(Get-Tail $g.Err 3)" 'WARN' }
      foreach ($id in $script:CompanyIds) { $g = Invoke-HasmAdmin $oldAdmin @('grant-company-runtime', $id) 900; if ($g.Exit -ne 0) { Write-Log "old-tool grant-company-runtime $id exit $($g.Exit): $(Get-Tail $g.Err 3)" 'WARN' } }
      Complete-Step 'rollback:databases-restored'
    } elseif ($migrated) {
      Write-Log 'The databases were migrated by the upgrade and were NOT restored: the OLD API refuses a newer schema and is therefore NOT started. Restore them with -Rollback -RestoreDatabases (typed confirmation), or continue with the new version.' 'WARN'
      Complete-Step 'rollback:binaries-restored'
      exit $EXIT_ROLLBACK
    }
    $script:Cors = Resolve-CorsPlan $script:Cfg
    if (-not (Test-MayStartApi)) {
      Complete-Step 'rollback:api-start-deferred' 'elevated shell'
      Stop-Run $EXIT_ROLLBACK "Rollback applied, but the old API was NOT started: this shell is elevated and the API must not run with an Administrator token. Open a NON-elevated PowerShell as the same Windows user and run: $(Get-StartApiInstruction $bk)"
    }
    Start-HasmApi (Join-Path $InstallDir 'backend\Hasm.Api.exe')
    [void](Wait-ApiHealthy '/api/v1/health')
    $bad = @()
    foreach ($s in (@('system') + @($script:CompanyIds) + @($script:CompanyIds | ForEach-Object { "business:$_" }))) { $r = Invoke-HasmAdmin (Join-Path $InstallDir 'admin\Hasm.Admin.exe') @('audit-verify', $s) 600; if ($r.Exit -ne 0) { $bad += "$s exit $($r.Exit)" } }
    if ($bad.Count -gt 0) { throw "old-tool audit-verify failed: $($bad -join '; ')" }
    Complete-Step 'rollback:verified'
    Write-Log "ROLLBACK COMPLETE. The desktop app was not uninstalled (it holds no business data)."
    exit $EXIT_OK
  } catch { Stop-Run $EXIT_ROLLBACK "rollback failed: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray()). The backup in $bk is untouched." }
}

# ---- StartApi (non-elevated) ----------------------------------------------------------------------------------------------------------------------------------------------
function Invoke-StartApiMode {
  $bk = $BackupDir
  $sf = Join-Path $bk 'upgrade-state.json'
  if (-not (Test-Path -LiteralPath $sf)) { Stop-Run $EXIT_USAGE "no upgrade-state.json in $bk" }
  if (-not (Test-MayStartApi)) { Stop-Run $EXIT_USAGE 'this shell is elevated: start the API from a NON-elevated PowerShell of the same Windows user (the API must not run with an Administrator token).' }
  $script:State = ConvertFrom-UpgradeStateJson (Get-Content -LiteralPath $sf -Raw)
  $script:StateFile = $sf
  Open-LogFile (Join-Path $bk "startapi-$stamp.log")
  if ($script:State.installDir -ne $InstallDir) { Stop-Run $EXIT_USAGE "the state belongs to install dir '$($script:State.installDir)', not '$InstallDir'" }
  if (-not ((Test-UpgradeStepDone $script:State 'api-start-deferred') -or (Test-UpgradeStepDone $script:State 'rollback:api-start-deferred'))) { Stop-Run $EXIT_USAGE 'this run did not defer the API start; nothing to do.' }
  $vals = $script:State.values
  if (-not $ConfigFile -and $vals.ContainsKey('configFile')) { $ConfigFile = [string]$vals['configFile'] }
  Initialize-Configuration
  Test-DatabaseSettings
  Test-PgTools
  Test-ProcessState
  $script:Databases = @(([string]$vals['databases']) -split ',' | Where-Object { $_ })
  $script:CompanyIds = @(([string]$vals['companyIds']) -split ',' | Where-Object { $_ })
  foreach ($d in $script:Databases) { if (-not (Test-PgDatabaseName $d)) { Stop-Run $EXIT_USAGE "unsafe database name '$d' in the state file" } }
  foreach ($c in $script:CompanyIds) { if (-not (Test-CompanyIdText $c)) { Stop-Run $EXIT_USAGE "invalid company id '$c' in the state file" } }
  Test-CorsAndLaunch
  $failed = @($script:Checks | Where-Object { $_.Status -eq 'FAIL' })
  if ($failed.Count -gt 0) { Stop-Run $EXIT_REFUSED "configuration cannot be loaded: $(($failed | ForEach-Object { $_.Name }) -join '; ')" }
  if (@(Get-Process -Name 'Hasm.Api' -ErrorAction SilentlyContinue).Count -gt 0) { Stop-Run $EXIT_USAGE 'a Hasm.Api process is already running; stop it first.' }
  if (-not (Get-AdminPassword)) { Stop-Run $EXIT_REFUSED 'no PostgreSQL administrator password available (HASM_UPGRADE_PG_ADMIN_PASSWORD or an interactive prompt).' }
  try {
    Start-HasmApi (Join-Path $InstallDir 'backend\Hasm.Api.exe')
    Complete-Step 'api-started' 'non-elevated'
    $skipReadiness = ((Test-UpgradeStepDone $script:State 'rollback:api-start-deferred') -or (Test-UpgradeStepDone $script:State 'rollback:databases-restored'))
    $fails = @(Test-PostUpgrade (Join-Path $InstallDir 'admin\Hasm.Admin.exe') (Read-KeyHashes (Join-Path $bk 'key-hashes.json')) $skipReadiness)
    if ($fails.Count -gt 0) { Stop-Run $EXIT_VERIFY "verification failed: $($fails -join '; ')" }
    Complete-Step 'verified' 'after non-elevated API start'
    Write-Log 'API started non-elevated and verified.'
    exit $EXIT_OK
  } catch { Stop-Run $EXIT_VERIFY "could not start or verify the API: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray())" }
}

# ---- main ----------------------------------------------------------------------------------------------------------------------------------------------------------------
try {
  if ($Rollback) { Invoke-RollbackMode }
  elseif ($StartApi) { Invoke-StartApiMode }
  elseif ($Upgrade) { Invoke-UpgradeMode }
  else {
    Invoke-PreflightChecks $true
    Show-Plan
    Write-Summary 'preflight results'
    Assert-ChecksOrStop
    Write-Log 'PREFLIGHT PASSED: every mandatory check succeeded. Nothing was changed. Run again with -Upgrade to perform the plan.'
    exit $EXIT_OK
  }
} catch {
  Write-Log "unexpected error: $(Hide-Secrets $_.Exception.Message $script:Secrets.ToArray())" 'ERROR'
  if ($script:State) { Stop-Run $EXIT_USAGE "unexpected error: $($_.Exception.Message)" }
  exit $EXIT_USAGE
}
finally {
  # the passwords handed over for this run must not stay in the operator's shell (setup-test-environment.ps1 clears its inputs the same way)
  foreach ($n in @(Get-ChildItem Env: | Where-Object { $_.Name -like 'HASM_UPGRADE_*' } | ForEach-Object { $_.Name })) { Remove-Item -LiteralPath "Env:$n" -ErrorAction SilentlyContinue }
}
