<#
.SYNOPSIS
  INTERNAL TEST TOOLING (not a release, not Phase 4.5, not for production). Prepares a HASM test backend on Windows against an EXISTING, DISPOSABLE PostgreSQL 16.

.DESCRIPTION
  Runs the Hasm.Admin commands in the order of docs/WINDOWS-PREVIEW.md section 2 (audit-keygen, encryption-keygen, init-system-db, grant-system-runtime,
  bootstrap-admin, register-company, provision-company, grant-company-runtime, grant-company-admin), creates a least-privilege runtime login with a random
  password, creates a short-lived test CA and a localhost server certificate with openssl, starts Hasm.Api over HTTPS and checks GET /api/v1/health.

  After a successful setup the non-secret installation parameters are stored in <WorkDir>\hasm-env.json (never a password, key or credential). Later:
   * -StartBackendOnly -ConfirmDisposable [-WorkDir <dir>]   restarts the API from that file (no other option needs to be repeated; a conflicting explicit option is refused);
   * -Stop and -Status                                        stop the recorded API process / show its state, health, PostgreSQL reachability and certificate expiry;
   * -RenewCertificate -ConfirmDisposable                     replaces ONLY the 7-day test CA and server certificate (databases, keys and credentials are never touched).

  Safety properties:
   * No secret is printed, logged or written in clear text. The runtime database password is random and stored only DPAPI-protected (current Windows user)
     in <WorkDir>\secrets\runtime-db.cred. Database administrator passwords and the first administrator's password are read with Read-Host -AsSecureString
     (or HASM_SETUP_* environment variables) and handed to one child process at a time. The administrator password is chosen by the tester and never generated or echoed.
   * Hasm.Api receives NO administrative database variable (checked before start). Hasm.Admin receives the administrative variables, nothing else from the parent.
   * TLS is never bypassed: the API serves a certificate chained to a throw-away test CA (7 days); the health check validates against that CA only (curl.exe --cacert).
     The CA is trusted in the Windows store only with the explicit -TrustCa switch (current user, Windows asks for confirmation); removal is printed.
   * Port 5432 is refused unless -AllowPort5432 is given; the run always needs -ConfirmDisposable (you assert that the server holds no real data).
   * MFA/authentication are untouched: the administrator enrols TOTP in the app on first sign-in.

  NOT VERIFIED on a real Windows machine (written and syntax-reviewed without one). Run it first on a disposable VM.

.EXAMPLE
  .\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -PgPort 5433 -PgAdminUser hasm_createdb -PgRoleAdminUser hasm_createrole -ConfirmDisposable -TrustCa

.EXAMPLE
  .\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -StartBackendOnly
#>
[CmdletBinding()]
param(
  # Directory holding backend\Hasm.Api.exe and admin\Hasm.Admin.exe (output of scripts/windows-preview/publish-backend.sh).
  # Optional with -StartBackendOnly/-RenewCertificate/-Stop/-Status when <WorkDir>\hasm-env.json exists (the stored value is used).
  [string]$PackageRoot = '',
  # Owner-only working directory for keys, credentials, certificates, attachments, imports and the protected runtime credential.
  [string]$WorkDir = (Join-Path $env:LOCALAPPDATA 'HasmTest'),
  [string]$PgHost = 'localhost',
  [int]$PgPort = 5433,
  [string]$PgAdminUser = 'postgres',
  [string]$PgRoleAdminUser = '',
  [string]$SystemDatabaseName = 'hasm_test_system',
  [string]$RuntimeRole = 'hasm_test_runtime',
  [string]$AdminLogin = 'testadmin',
  [string]$KeyId = 'test-1',
  [string]$ApiUrl = 'https://localhost:7241',
  # Number of companies to register, provision and grant to the administrator (1-3).
  [ValidateRange(1, 3)][int]$CompanyCount = 1,
  [string]$PsqlPath = 'psql.exe',
  [string]$OpenSslPath = 'openssl.exe',
  # Required: you assert the PostgreSQL server is disposable and holds no real data.
  [switch]$ConfirmDisposable,
  # Required in addition when PgPort is 5432.
  [switch]$AllowPort5432,
  # Loopback test server without TLS: sets SslMode=Disable and AllowInsecureTransport=true (refused for non-loopback hosts).
  [switch]$PgLoopbackNoTls,
  # Optional PEM root certificate that signed the PostgreSQL server certificate (psql then verifies the server with sslmode=verify-full; the default trust store is used when omitted).
  [string]$PgRootCertPath = '',
  # Import the test CA into Cert:\CurrentUser\Root (Windows shows a confirmation).
  [switch]$TrustCa,
  # Skip database/key/certificate preparation; start the API again with the stored protected runtime credential.
  [switch]$StartBackendOnly,
  # Stop the API recorded in <WorkDir>\runtime.json (or api.pid): only a process that is verified to be Hasm.Api is stopped.
  [switch]$Stop,
  # Show the API process, health, PostgreSQL reachability and certificate expiry; read-only.
  [switch]$Status,
  # Replace the test CA and server certificate (new 7-day pair) without touching databases, keys or credentials, then restart the API.
  [switch]$RenewCertificate,
  # With -StartBackendOnly: seconds to wait for PostgreSQL to accept connections before giving up (default 0: fail at once).
  [ValidateRange(0, 600)][int]$WaitForPostgres = 0,
  # With a failed start: also print the last lines of api.err.log (it may contain connection details; not printed by default).
  [switch]$Logs,
  # Optional Windows account the API service runs as when it is not the account running this script (DOMAIN\name or name). It receives Modify on the audit/key/attachment directories; nothing else but the current user, SYSTEM and Administrators ever has access.
  [string]$ServiceAccount = '',
  # Only for a disposable test machine: accept starting the API with an Administrator token (setup refuses an elevated shell otherwise; F-411).
  [switch]$AllowElevatedApi,
  # Run the read-only prerequisite checks (tools, port, trust blocks, elevation) and exit; changes nothing and asks for no password.
  [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
try { . (Join-Path $PSScriptRoot 'setup-helpers.ps1') }
catch {
  if ($_.Exception.GetType().Name -match 'Security|Unauthorized' -or $_.Exception.Message -match 'execution policy|not digitally signed|cannot be loaded') {
    throw "setup-test-environment: PowerShell blocked setup-helpers.ps1 (execution policy or the download mark). For THIS window only run: Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass; and unblock the extracted files you trust: Get-ChildItem -LiteralPath '$PSScriptRoot' -Recurse -File | Unblock-File ; then run the same command again. No machine-wide change is needed. Nothing was changed on this machine."
  }
  throw
}

if ($ServiceAccount -and -not (Test-AccountName $ServiceAccount)) { throw "setup-test-environment: -ServiceAccount must be a plain Windows account name (letters, digits, . _ - and an optional DOMAIN\ prefix)." }

function Fail([string]$Message) { throw "setup-test-environment: $Message" }
function Step([string]$Message) { Write-Host "[setup] $Message" }

# QA-01: re-reads the ACL and refuses to continue while any broad group (Everyone, Authenticated Users, Users, Guests) holds an allow rule. The checkpoint and key directories must never be writable (or readable) by them: the API refuses to anchor audit heads otherwise.
function Assert-DirectoryHardened([string]$Path) {
  foreach ($rule in (Get-Acl -LiteralPath $Path).Access) {
    if ($rule.AccessControlType -ne 'Allow') { continue }
    try { $sid = $rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value } catch { Fail "the directory $Path has an access rule whose identity cannot be resolved ($($rule.IdentityReference)); it cannot be proven safe: remove it (icacls <dir> /remove) and rerun." }
    if (Test-BroadSid $sid) { Fail "the directory $Path still grants access to a broad group ($($rule.IdentityReference)); fix its permissions (icacls <dir> /inheritance:r) and rerun. Audit checkpoints cannot be written while it does." }
  }
}

# ---- 0a. mode and stored installation parameters (F-413): hasm-env.json is a convenience cache, never an authority. Every value is re-validated below with the same checks as a typed one; an explicit parameter that conflicts with it is REFUSED.
$modeCount = [int][bool]$StartBackendOnly + [int][bool]$Stop + [int][bool]$Status + [int][bool]$RenewCertificate
if ($modeCount -gt 1) { Fail '-StartBackendOnly, -Stop, -Status and -RenewCertificate are separate modes; use only one of them.' }
if ($CheckOnly -and $modeCount -gt 0) { Fail '-CheckOnly cannot be combined with -StartBackendOnly, -Stop, -Status or -RenewCertificate.' }
$lightMode = ($modeCount -gt 0)
$readOnlyMode = [bool]($Stop -or $Status)   # these two need no package, no tools and no -ConfirmDisposable
if ($WorkDir.Contains('%')) { Fail 'WorkDir must not contain a percent sign (the API start goes through cmd.exe, which would expand it).' }
$WorkDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDir)   # a relative path means the PowerShell location, not the process directory
$envFile = Join-Path $WorkDir 'hasm-env.json'
$noTls = [bool]$PgLoopbackNoTls
$envStored = @{}; $envLoaded = $false; $pkgFromFile = $false
if ($lightMode) {
  if (Test-Path -LiteralPath $envFile -PathType Leaf) {
    # integrity controls of the plan (B.3): the file decides which executable later receives the database password, so it is read only from an owner-only folder reached without a symlink or junction
    $rpAttr = { param($pp) if (Test-Path -LiteralPath $pp) { [int](Get-Item -LiteralPath $pp -Force).Attributes } else { $null } }
    $rpHit = Get-ReparseSegment $envFile $rpAttr
    if ($rpHit) { Fail "refused: '$rpHit' on the way to $envFile is a symbolic link, a junction or another reparse point (it may also be a OneDrive placeholder or a relocated user profile); hasm-env.json is not read through links. Choose a plain local folder (for example C:\HasmTest\work) as -WorkDir. Nothing was changed." }
    if ($env:OS -eq 'Windows_NT') { Assert-DirectoryHardened $WorkDir }   # refuses while Everyone, Authenticated Users, Users or Guests hold an allow rule
    if ((Get-Item -LiteralPath $envFile).Length -gt 65536) { Fail "$envFile is larger than 64 KB; refusing to read it. Nothing was changed." }
    $rd = Read-HasmEnvJson ([System.IO.File]::ReadAllText($envFile))
    if (-not $rd.Ok) { Fail "$($rd.Message) ($envFile). Nothing was changed; delete the file only if you are sure it is not needed and pass the original setup options once." }
    if (([string]$rd.Values['workDir']).TrimEnd('\', '/') -ine $WorkDir.TrimEnd('\', '/')) { Fail "hasm-env.json records the work folder '$($rd.Values['workDir'])' but this run uses '$WorkDir': the file was copied or the folder moved. Nothing was changed." }
    $bound = @{}; foreach ($k in $PSBoundParameters.Keys) { $bound[$k] = $PSBoundParameters[$k] }
    # a typed relative -PackageRoot designates the same folder as the stored absolute one: compare resolved paths
    if ($bound.ContainsKey('PackageRoot')) { $rpr = Resolve-Path -LiteralPath ([string]$bound['PackageRoot']) -ErrorAction SilentlyContinue; if ($rpr) { $bound['PackageRoot'] = [string]$rpr.ProviderPath } }
    if ($bound.ContainsKey('PgLoopbackNoTls')) { $bound['PgLoopbackNoTls'] = [bool]$bound['PgLoopbackNoTls'] }
    $mg = Merge-HasmEnvWithParameters $rd.Values $bound
    if ($mg.Conflicts.Count -gt 0) { Fail ("refused: " + ($mg.Conflicts -join '; ') + '. Nothing was changed.') }
    $mv = $mg.Values
    if ($mv.ContainsKey('PackageRoot')) { $PackageRoot = [string]$mv['PackageRoot'] }
    if ($mv.ContainsKey('PgHost')) { $PgHost = [string]$mv['PgHost'] }
    if ($mv.ContainsKey('PgPort')) { $PgPort = [int]$mv['PgPort'] }
    if ($mv.ContainsKey('PgAdminUser')) { $PgAdminUser = [string]$mv['PgAdminUser'] }
    if ($mv.ContainsKey('PgRoleAdminUser')) { $PgRoleAdminUser = [string]$mv['PgRoleAdminUser'] }
    if ($mv.ContainsKey('SystemDatabaseName')) { $SystemDatabaseName = [string]$mv['SystemDatabaseName'] }
    if ($mv.ContainsKey('RuntimeRole')) { $RuntimeRole = [string]$mv['RuntimeRole'] }
    if ($mv.ContainsKey('AdminLogin')) { $AdminLogin = [string]$mv['AdminLogin'] }
    if ($mv.ContainsKey('KeyId')) { $KeyId = [string]$mv['KeyId'] }
    if ($mv.ContainsKey('ApiUrl')) { $ApiUrl = [string]$mv['ApiUrl'] }
    if ($mv.ContainsKey('ServiceAccount')) { $ServiceAccount = [string]$mv['ServiceAccount'] }
    if ($ServiceAccount -and -not (Test-AccountName $ServiceAccount)) { Fail 'the stored service account is not a plain Windows account name.' }
    if ($mv.ContainsKey('PgLoopbackNoTls')) { $noTls = [bool]$mv['PgLoopbackNoTls'] }
    $envStored = $rd.Values; $envLoaded = $true; $pkgFromFile = -not $bound.ContainsKey('PackageRoot')
    Step "using the installation parameters stored in $envFile"
  }
  elseif ($RenewCertificate) { Fail "no ${envFile}: -RenewCertificate needs the stored installation parameters. Run -StartBackendOnly once with the original setup options (it writes hasm-env.json after a healthy start), then renew. Nothing was changed." }
  elseif ($StartBackendOnly) { Step "no $envFile (installed by an earlier build): the options you typed are used as before; after a healthy start they are stored there so the next restart needs only -WorkDir." }
}

# ---- 0. argument and safety validation (nothing is touched before this passes)
if (-not $ConfirmDisposable -and -not $readOnlyMode) { Fail 'refused: pass -ConfirmDisposable to assert that the PostgreSQL server is a disposable test server with no real data.' }
if (-not (Test-PgPortAllowed $PgPort ([bool]$AllowPort5432))) { Fail "refused: PostgreSQL port $PgPort is not allowed (port 5432 needs -AllowPort5432; valid range 1-65535)." }
if ($noTls -and -not (Test-LoopbackHost $PgHost)) { Fail '-PgLoopbackNoTls is allowed for loopback hosts only (localhost, 127.0.0.1, ::1).' }
if (-not (Test-LoginName $AdminLogin)) { Fail 'AdminLogin must match [a-z][a-z0-9._-]{2,31}.' }
if (-not (Test-SafeIdentifier $SystemDatabaseName)) { Fail 'SystemDatabaseName must match [a-z][a-z0-9_]{2,39}.' }
if (-not (Test-SafeIdentifier $RuntimeRole)) { Fail 'RuntimeRole must match [a-z][a-z0-9_]{2,39}.' }
if (-not (Test-KeyId $KeyId)) { Fail 'KeyId must match [A-Za-z0-9-]{1,32}.' }
if (-not (Test-HttpsOrigin $ApiUrl)) { Fail 'ApiUrl must be an https://host[:port] origin.' }
if (-not [regex]::IsMatch($PgAdminUser, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Fail 'PgAdminUser is not a plain role name.' }
if ($PgRoleAdminUser -eq '') { $PgRoleAdminUser = $PgAdminUser }
if (-not [regex]::IsMatch($PgRoleAdminUser, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Fail 'PgRoleAdminUser is not a plain role name.' }

$apiExe = $null; $adminExe = $null
if (-not $readOnlyMode) {
  if (-not $PackageRoot) { Fail '-PackageRoot is required (the folder holding backend\ and admin\); only a restart of an installation that has a hasm-env.json can omit it.' }
  $PackageRoot = (Resolve-Path -LiteralPath $PackageRoot).Path
  if ($pkgFromFile) {
    $rpHit2 = Get-ReparseSegment $PackageRoot { param($pp) if (Test-Path -LiteralPath $pp) { [int](Get-Item -LiteralPath $pp -Force).Attributes } else { $null } }
    if ($rpHit2) { Fail "refused: the package folder recorded in hasm-env.json goes through the symbolic link, junction or other reparse point '$rpHit2' (it may also be a OneDrive placeholder or a relocated profile). Use a plain local folder, or pass -PackageRoot explicitly if the link is intended. Nothing was changed." }
  }
  $apiExe = Join-Path $PackageRoot 'backend\Hasm.Api.exe'
  $adminExe = Join-Path $PackageRoot 'admin\Hasm.Admin.exe'
  foreach ($p in @($apiExe, $adminExe)) { if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail "missing $p (expected the layout of publish-backend.sh: backend\ and admin\)." } }
}
$apiUri = [Uri]$ApiUrl
$isWindowsHost = ($env:OS -eq 'Windows_NT')

# ---- 0b. read-only preflight (F-411, F-412): runs before any prompt or side effect. -Stop and -Status skip it (they start nothing).
$hostedCi = ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted')   # self-hosted runners also set GITHUB_ACTIONS; they are not exempt
$pgBinDirs = @(); if ($isWindowsHost -and $env:ProgramFiles) { $pgBinDirs = @(Get-HasmPostgresBinDirs $env:ProgramFiles { param($root) @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) }) }
$sslDirs = @(); if ($isWindowsHost -and $env:ProgramFiles) { $sslDirs = @((Join-Path $env:ProgramFiles 'Git\usr\bin'), (Join-Path $env:ProgramFiles 'Git\mingw64\bin')) }
$pfProviders = @{
  IsElevated = (Test-Elevated); HostedCi = $hostedCi
  FileExists = { param($f) Test-Path -LiteralPath $f -PathType Leaf }
  CommandLookup = { param($n) $c = Get-Command $n -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1; if ($c) { $c.Source } else { $null } }
  ReadStream = { param($f) if ($isWindowsHost) { try { (Get-Content -LiteralPath $f -Stream Zone.Identifier -Raw -ErrorAction Stop) } catch { $null } } else { $null } }
  PortInUse = $null
}
if (-not $readOnlyMode) {
  $pfIn = @{ AllowElevatedApi = [bool]$AllowElevatedApi; PsqlPath = $PsqlPath; OpenSslPath = $OpenSslPath; PostgresBinDirs = $pgBinDirs; OpenSslDirs = $sslDirs; PgRootCertPath = $PgRootCertPath; ApiPort = $apiUri.Port; PackageExes = @($apiExe, $adminExe) }
  # restart and renewal need no psql; a restart needs no openssl; the API-port question of a restart is decided later (an API that is already running is reported, not refused)
  $pfSkip = @()
  if ($StartBackendOnly) { $pfSkip = @('psql', 'openssl', 'api-port'); $pfIn.PsqlPath = 'psql.exe'; $pfIn.OpenSslPath = 'openssl.exe' }
  elseif ($RenewCertificate) { $pfSkip = @('psql', 'api-port'); $pfIn.PsqlPath = 'psql.exe' }
  $pf = Get-HasmPreflightFindings $pfIn $pfProviders
  foreach ($f in $pf) {
    if ($f.Name -in $pfSkip) { continue }
    Write-Host ("[preflight] {0,-5} {1}: {2}" -f $f.Status, $f.Name, $f.Message)
  }
  $pfFail = @($pf | Where-Object { $_.Status -eq 'FAIL' -and $_.Name -notin $pfSkip })
  if ($pfFail.Count -gt 0) { Fail "preflight failed ($($pfFail.Count) problem(s) above). Nothing was changed on this machine or on the database server; fix them and run the same command again." }
  if ($CheckOnly) { Write-Host '[preflight] OK: nothing was changed.'; return }
  $resolvedPsql = Resolve-HasmTool 'psql' $PsqlPath $pgBinDirs $pfProviders.FileExists $pfProviders.CommandLookup
  $resolvedSsl = Resolve-HasmTool 'openssl' $OpenSslPath $sslDirs $pfProviders.FileExists $pfProviders.CommandLookup
  if ($resolvedPsql.Found) { $PsqlPath = $resolvedPsql.Path }
  if ($resolvedSsl.Found) { $OpenSslPath = $resolvedSsl.Path }
}

# ---- helpers with side effects
function ConvertTo-PlainText([System.Security.SecureString]$Secure) {
  $ptr = [System.Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($Secure)
  try { return [System.Runtime.InteropServices.Marshal]::PtrToStringUni($ptr) } finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($ptr) }
}
function Read-SecretInput([string]$EnvName, [string]$Prompt) {
  $v = [Environment]::GetEnvironmentVariable($EnvName)
  if (-not [string]::IsNullOrEmpty($v)) { return $v }
  $s = Read-Host -Prompt $Prompt -AsSecureString
  return (ConvertTo-PlainText $s)
}
function Protect-Directory([string]$Path) {
  New-Item -ItemType Directory -Force -Path $Path | Out-Null
  if ($isWindowsHost) {
    $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    # QA-01: only the current user, SYSTEM (S-1-5-18) and Administrators (S-1-5-32-544), plus the optional service account. Inherited grants (e.g. Authenticated Users: modify from the parent) are removed.
    $grants = @("${me}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
    if ($ServiceAccount) { $grants += "${ServiceAccount}:(OI)(CI)M" }
    # explicit (non-inherited) grants to broad groups survive /inheritance:r, so they are removed by SID as well
    & icacls.exe $Path /inheritance:r /remove:g '*S-1-1-0' '*S-1-5-11' '*S-1-5-32-545' '*S-1-5-32-546' /grant:r @grants | Out-Null
    if ($LASTEXITCODE -ne 0) { Fail "could not restrict access to $Path (icacls exit $LASTEXITCODE)." }
    Assert-DirectoryHardened $Path
  }
}
function Quote-Arg([string]$a) { if ($a -match '[\s"]') { return '"' + ($a -replace '"', '\"') + '"' } return $a }

# Minimal inherited variables only; callers add exactly what the process needs.
function New-CleanEnv([hashtable]$Extra) {
  $keep = @('PATH', 'PATHEXT', 'SystemRoot', 'SystemDrive', 'windir', 'ComSpec', 'TEMP', 'TMP', 'USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'ProgramData', 'ProgramFiles', 'ProgramW6432', 'COMPUTERNAME', 'USERNAME', 'OS', 'PROCESSOR_ARCHITECTURE', 'NUMBER_OF_PROCESSORS')
  $e = @{}
  foreach ($k in $keep) { $v = [Environment]::GetEnvironmentVariable($k); if ($null -ne $v) { $e[$k] = $v } }
  foreach ($k in $Extra.Keys) { $e[$k] = [string]$Extra[$k] }
  return $e
}
function New-StartInfo([string]$Exe, [string[]]$Arguments, [hashtable]$Env, [string]$WorkingDirectory) {
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $Exe
  $psi.Arguments = (($Arguments | ForEach-Object { Quote-Arg $_ }) -join ' ')
  $psi.UseShellExecute = $false
  $psi.WorkingDirectory = $WorkingDirectory
  $psi.EnvironmentVariables.Clear()
  foreach ($k in $Env.Keys) { $psi.EnvironmentVariables[$k] = [string]$Env[$k] }
  return $psi
}
# Runs a short-lived tool, returns stdout. stderr and stdout are NOT printed (they may carry connection details); only the tool name and exit code are reported on failure.
function Invoke-Tool([string]$Label, [string]$Exe, [string[]]$Arguments, [hashtable]$Env, [object]$StdIn = $null) {
  $psi = New-StartInfo $Exe $Arguments $Env $PackageRoot
  $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
  if ($null -ne $StdIn) { $psi.RedirectStandardInput = $true }
  try { $p = [System.Diagnostics.Process]::Start($psi) } catch { Fail "$Label could not be started: $Exe ($($_.Exception.Message)). Check the path or install the tool." }
  try {
    if ($null -ne $StdIn) { $p.StandardInput.Write($StdIn); $p.StandardInput.Close() }
    $outTask = $p.StandardOutput.ReadToEndAsync(); $errTask = $p.StandardError.ReadToEndAsync()
    $p.WaitForExit()
    $out = $outTask.Result; $errText = $errTask.Result
    # Diagnostics for disposable CI runs only: HASM_SETUP_SHOW_TOOL_OUTPUT=1 prints the failing tool's output (it may carry connection details; honoured only inside GitHub Actions, where the runtime password is masked before any tool runs).
    if ($p.ExitCode -ne 0 -and $env:HASM_SETUP_SHOW_TOOL_OUTPUT -eq '1' -and $env:GITHUB_ACTIONS -eq 'true') { Write-Host "--- $Label stdout/stderr (diagnostic) ---"; Write-Host $out; Write-Host $errText }
    if ($p.ExitCode -ne 0) { Fail "$Label failed with exit code $($p.ExitCode) (output suppressed; rerun the command by hand on the test machine to see it)." }
    return $out
  } finally { $p.Dispose() }
}

# Generates the test CA and the localhost server certificate (ECDSA P-256, 7 days) into $StageDir: ca.pem, server.pem, server.key. The CA private key, the CSR, the extension file and the serial file are deleted right after signing.
# Used by the full setup (staging folder, published afterwards) and by -RenewCertificate (tls.new). The caller removes $StageDir on failure.
function New-HasmTestCertificates([string]$StageDir) {
  $st = @{ Ca = Join-Path $StageDir 'ca.pem'; CaKey = Join-Path $StageDir 'ca.key'; Cert = Join-Path $StageDir 'server.pem'; SrvKey = Join-Path $StageDir 'server.key' }
  Protect-Directory $StageDir
  Step 'creating a 7-day test CA and a localhost server certificate with openssl'
  $ssl = { param([string[]]$A) [void](Invoke-Tool "openssl $($A[0])" $OpenSslPath $A (New-CleanEnv @{}) ) }
  $csr = Join-Path $StageDir 'server.csr'; $ext = Join-Path $StageDir 'server.ext'
  $san = "DNS:localhost,IP:127.0.0.1"
  if ($apiUri.HostNameType -eq 'Dns' -and $apiUri.Host -ne 'localhost') { $san = "DNS:localhost,DNS:$($apiUri.Host),IP:127.0.0.1" }
  elseif ($apiUri.HostNameType -eq 'IPv4' -and $apiUri.Host -ne '127.0.0.1') { $san = "DNS:localhost,IP:127.0.0.1,IP:$($apiUri.Host)" }
  Set-Content -LiteralPath $ext -Encoding ASCII -Value "basicConstraints=critical,CA:FALSE`nkeyUsage=critical,digitalSignature`nextendedKeyUsage=serverAuth`nsubjectAltName=$san"
  # The CA may only certify the test hosts (name constraints), so trusting it with -TrustCa cannot be used to mint certificates for other sites.
  $nameConstraints = 'nameConstraints=critical,permitted;DNS:localhost,permitted;IP:127.0.0.1/255.255.255.255'
  if ($apiUri.HostNameType -eq 'Dns' -and $apiUri.Host -ne 'localhost') { $nameConstraints += ",permitted;DNS:$($apiUri.Host)" }
  elseif ($apiUri.HostNameType -eq 'IPv4' -and $apiUri.Host -ne '127.0.0.1') { $nameConstraints += ",permitted;IP:$($apiUri.Host)/255.255.255.255" }
  & $ssl @('ecparam', '-name', 'prime256v1', '-genkey', '-noout', '-out', $st.CaKey)
  & $ssl @('req', '-x509', '-new', '-key', $st.CaKey, '-sha256', '-days', '7', '-subj', '/CN=HASM test CA', '-addext', 'basicConstraints=critical,CA:TRUE,pathlen:0', '-addext', $nameConstraints, '-addext', 'keyUsage=critical,keyCertSign,cRLSign', '-out', $st.Ca)
  & $ssl @('ecparam', '-name', 'prime256v1', '-genkey', '-noout', '-out', $st.SrvKey)
  & $ssl @('req', '-new', '-key', $st.SrvKey, '-subj', '/CN=localhost', '-out', $csr)
  & $ssl @('x509', '-req', '-in', $csr, '-CA', $st.Ca, '-CAkey', $st.CaKey, '-CAcreateserial', '-sha256', '-days', '7', '-extfile', $ext, '-out', $st.Cert)
  # the CA private key and serial file are deleted right after signing: nothing can mint further certificates
  Remove-Item -LiteralPath $csr, $ext, $st.CaKey, (Join-Path $StageDir 'ca.srl') -Force -ErrorAction SilentlyContinue
}

# ---- paths
$dirs = @{
  Credentials = Join-Path $WorkDir 'credentials'; AuditKeys = Join-Path $WorkDir 'audit-keys'; AuditCheckpoints = Join-Path $WorkDir 'audit-checkpoints'
  EncKeys = Join-Path $WorkDir 'enc-keys'; Attachments = Join-Path $WorkDir 'attachments'; Imports = Join-Path $WorkDir 'imports'
  Tls = Join-Path $WorkDir 'tls'; Secrets = Join-Path $WorkDir 'secrets'
}
$credFile = Join-Path $dirs.Secrets 'runtime-db.cred'
$tls = @{ Ca = Join-Path $dirs.Tls 'ca.pem'; CaKey = Join-Path $dirs.Tls 'ca.key'; Cert = Join-Path $dirs.Tls 'server.pem'; SrvKey = Join-Path $dirs.Tls 'server.key' }

function Get-RuntimeEnv([string]$RuntimePassword) {
  $e = @{
    Hasm__Database__Host = $PgHost; Hasm__Database__Port = "$PgPort"; Hasm__Database__SystemDatabaseName = $SystemDatabaseName
    Hasm__Database__Username = $RuntimeRole; Hasm__Database__Password = $RuntimePassword
    Hasm__Database__CompanyCredentialDirectory = $dirs.Credentials
    Hasm__Audit__KeyDirectory = $dirs.AuditKeys; Hasm__Audit__ActiveKeyId = $KeyId; Hasm__Audit__CheckpointDirectory = $dirs.AuditCheckpoints
    Hasm__Encryption__KeyDirectory = $dirs.EncKeys; Hasm__Encryption__ActiveKeyId = $KeyId
    Hasm__Attachments__StorageDirectory = $dirs.Attachments; Hasm__Imports__StorageDirectory = $dirs.Imports
  }
  if ($noTls) { $e['Hasm__Database__SslMode'] = 'Disable'; $e['Hasm__Database__AllowInsecureTransport'] = 'true' }   # disposable loopback only
  return $e
}

# ---- runtime state, health probe, API start (shared by the full setup, -StartBackendOnly, -RenewCertificate, -Stop and -Status)
$runtimeFile = Join-Path $WorkDir 'runtime.json'; $pidFile = Join-Path $WorkDir 'api.pid'
$apiOutLog = Join-Path $WorkDir 'api.out.log'; $apiErrLog = Join-Path $WorkDir 'api.err.log'
$healthUrl = "$ApiUrl/api/v1/health"
$curlExe = $null; $curlCmd = Get-Command curl.exe -ErrorAction SilentlyContinue; if ($curlCmd) { $curlExe = $curlCmd.Source }

# UTF-8 without BOM, written next to the target, then swapped in: File.Replace for an existing target (a replacing swap on NTFS in Windows PowerShell 5.1 and PowerShell 7), a plain move for a new file. Move-Item -Force is NOT used over an existing file (delete-then-move under 5.1).
function Write-TextAtomic([string]$Path, [string]$Text) {
  $tmp = "$Path.tmp"
  [System.IO.File]::WriteAllText($tmp, $Text, (New-Object System.Text.UTF8Encoding $false))
  if (Test-Path -LiteralPath $Path -PathType Leaf) { [System.IO.File]::Replace($tmp, $Path, [NullString]::Value) }
  else { Move-Item -LiteralPath $tmp -Destination $Path }
}
# Name and start time (UTC) of a process id, or $null when no such process. The start time is $null when it cannot be read.
function Get-ApiProcessInfo([int]$ProcessId) {
  $p = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
  if (-not $p) { return $null }
  $st = $null; try { $st = $p.StartTime.ToUniversalTime() } catch { }
  return @{ Name = $p.ProcessName; StartTimeUtc = $st }
}
# The recorded API process (runtime.json, or the bare api.pid of earlier builds), or $null.
function Get-RecordedApi {
  $json = $null; $pidText = $null
  if ((Test-Path -LiteralPath $runtimeFile -PathType Leaf) -and (Get-Item -LiteralPath $runtimeFile).Length -le 4096) { $json = [System.IO.File]::ReadAllText($runtimeFile) }
  if ((Test-Path -LiteralPath $pidFile -PathType Leaf) -and (Get-Item -LiteralPath $pidFile).Length -le 64) { $pidText = [System.IO.File]::ReadAllText($pidFile) }
  return (ConvertFrom-HasmRuntimeRecord $json $pidText)
}
function Save-RuntimeState([int]$ProcessId) {
  $st = $null; $info = Get-ApiProcessInfo $ProcessId; if ($info) { $st = $info.StartTimeUtc }
  Set-Content -LiteralPath $pidFile -Value $ProcessId -Encoding ASCII
  Write-TextAtomic $runtimeFile (ConvertTo-HasmRuntimeJson $ProcessId $st ([datetime]::UtcNow) $ApiUrl)
}
# Stops the recorded API only when it is verified to be Hasm.Api (name and start time). Returns 'none', 'stale', or 'stopped'; throws when it does not exit within 10 s.
function Stop-RecordedApi {
  $rec = Get-RecordedApi
  if (-not $rec) { return 'none' }
  $m = Test-RecordedApiProcess $rec (Get-ApiProcessInfo $rec.Pid)
  if (-not $m.Match -and $m.Unverifiable) { Fail "the API was NOT stopped: $($m.Reason)" }
  if (-not $m.Match) {
    Step "no API stopped: $($m.Reason); removing the stale record"
    Remove-Item -LiteralPath $runtimeFile, $pidFile -Force -ErrorAction SilentlyContinue
    return 'stale'
  }
  Stop-Process -Id $rec.Pid -Force
  $gone = $false
  for ($i = 0; $i -lt 20; $i++) { if (-not (Get-Process -Id $rec.Pid -ErrorAction SilentlyContinue)) { $gone = $true; break }; Start-Sleep -Milliseconds 500 }
  if (-not $gone) { Fail "the API (process id $($rec.Pid)) did not exit within 10 s." }
  Remove-Item -LiteralPath $runtimeFile, $pidFile -Force -ErrorAction SilentlyContinue
  return 'stopped'
}
# One health probe validated against the test CA only. Returns @{ Exit; Http; Body }; the curl error text is NOT captured (only its exit code), so nothing sensitive can be echoed.
function Invoke-HealthProbe([string]$Url) {
  $tmp = Join-Path $WorkDir 'health.tmp'
  Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
  # --ssl-no-revoke only skips the revocation lookup (a throw-away test CA publishes no CRL); the chain, host name and validity are still verified against the test CA.
  $code = & $curlExe --silent --max-time 5 --ssl-no-revoke --cacert $tls.Ca -o $tmp -w '%{http_code}' $Url 2>$null
  $exit = $LASTEXITCODE
  $body = ''
  if (Test-Path -LiteralPath $tmp -PathType Leaf) { if ((Get-Item -LiteralPath $tmp).Length -le 65536) { $body = [System.IO.File]::ReadAllText($tmp) }; Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
  $http = 0; [void][int]::TryParse((([string]($code -join '')).Trim()), [ref]$http)
  return @{ Exit = $exit; Http = $http; Body = $body }
}
# Lifetime of the certificates in <WorkDir>\tls: @{ State ('Valid'|'ExpiringSoon'|'Expired'|'Unreadable'); Message }.
function Get-TlsExpiry {
  $worst = $null
  foreach ($f in @($tls.Ca, $tls.Cert)) {
    $na = Get-CertNotAfterUtc $f
    if ($null -eq $na) { return @{ State = 'Unreadable'; Message = "the certificate file $f is missing or unreadable; run -RenewCertificate." } }
    if ($null -eq $worst -or $na -lt $worst) { $worst = $na }
  }
  return (Get-CertificateExpiryVerdict $worst ([datetime]::UtcNow))
}
function Get-CaThumbprint([string]$Path) {
  try { $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $Path; try { return $c.Thumbprint } finally { $c.Dispose() } } catch { return '' }
}
# Starts Hasm.Api with the runtime variables only. Returns @{ Process (the cmd.exe wrapper); Pid (the Hasm.Api process id) }.
function Start-HasmApiProcess([string]$RuntimePassword) {
  $apiEnv = Get-RuntimeEnv $RuntimePassword
  $apiEnv['ASPNETCORE_ENVIRONMENT'] = 'Production'
  $apiEnv['Kestrel__Endpoints__Https__Url'] = $ApiUrl
  $apiEnv['Kestrel__Certificates__Default__Path'] = $tls.Cert
  $apiEnv['Kestrel__Certificates__Default__KeyPath'] = $tls.SrvKey
  $apiEnv['Cors__AllowedOrigins__0'] = 'http://tauri.localhost'   # the desktop (Tauri) origin; add the web origin by hand for browser tests
  $apiFinal = New-CleanEnv $apiEnv
  $forbidden = @($apiFinal.Keys | Where-Object { Test-ForbiddenApiEnvName $_ })
  if ($forbidden.Count -gt 0) { Fail "internal check failed: the API environment would contain administrative variables: $($forbidden -join ', ')." }
  $apiEnv = $null
  Step "starting Hasm.Api on $ApiUrl (output goes to $apiOutLog and $apiErrLog, never to this console, so the API cannot keep a calling shell or CI step attached)"
  # cmd.exe redirects the API's stdout/stderr/stdin to files/NUL: the API holds no pipe or console handle of this process (a held pipe makes CI steps and wrappers wait for the API forever).
  $psi = New-StartInfo $env:ComSpec @() $apiFinal (Split-Path -Parent $apiExe)
  $psi.Arguments = '/d /c ""' + $apiExe + '" 1>"' + $apiOutLog + '" 2>"' + $apiErrLog + '" <NUL"'
  $psi.CreateNoWindow = $true
  $api = [System.Diagnostics.Process]::Start($psi)
  $apiFinal = $null
  # the API is the child of cmd.exe: record ITS pid (stop it with -Stop)
  $apiPid = 0   # only a VERIFIED Hasm.Api child id is ever recorded; the cmd.exe wrapper id never is
  try {
  for ($i = 0; $i -lt 40; $i++) {
    $child = Select-HasmApiChild (Get-CimInstance Win32_Process -Filter "ParentProcessId=$($api.Id)" -ErrorAction SilentlyContinue)   # QA-001: no index [0] on a list that may be empty (strict mode throws)
    if ($child) { $apiPid = [int]$child.ProcessId; break }
    if ($api.HasExited) { break }
    Start-Sleep -Milliseconds 250
  }
  } catch {
    # an unexpected failure while identifying the API must not leave a started, unrecorded API behind (a later run would then find the port in use)
    $why = $_.Exception.Message
    try { $kids = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($api.Id)" -ErrorAction SilentlyContinue); foreach ($k in $kids) { Stop-Process -Id $k.ProcessId -Force -ErrorAction SilentlyContinue } } catch { }
    try { Stop-Process -Id $api.Id -Force -ErrorAction SilentlyContinue } catch { }
    Remove-Item -LiteralPath $runtimeFile, $pidFile -Force -ErrorAction SilentlyContinue
    Fail "the API process could not be identified after it was started ($why); it was stopped again, nothing was left running. Read $apiErrLog and run the command again."
  }
  if ($apiPid -gt 0) { Save-RuntimeState $apiPid }
  else { Remove-Item -LiteralPath $runtimeFile, $pidFile -Force -ErrorAction SilentlyContinue; Write-Host '[setup] WARNING: the Hasm.Api process could not be identified, so no process id is recorded; -Stop will not find it (end it in Task Manager if needed).' }
  return @{ Process = $api; Pid = $apiPid }
}
# Waits up to 90 s for GET /api/v1/health = healthy, validated against the test CA. On failure names the cause (certificate, refused connection, 503 database_unavailable) instead of a bare timeout.
function Wait-HasmHealthy([System.Diagnostics.Process]$Proc, [int]$ApiPid) {
  Step 'waiting for GET /api/v1/health (certificate validated against the test CA)'
  if (-not $curlExe) { Fail 'curl.exe (ships with Windows 10/11) not found; check https://.../api/v1/health manually.' }
  $last = $null; $deadline = (Get-Date).AddSeconds(90)
  while ((Get-Date) -lt $deadline) {
    if ($Proc.HasExited) { Fail "the API process exited with code $($Proc.ExitCode); read $apiErrLog and $apiOutLog." }
    $r = Invoke-HealthProbe $healthUrl
    if ($r.Exit -eq 0 -and $r.Http -eq 200) {
      $st = $null; try { $st = (ConvertFrom-Json $r.Body).status } catch { }
      if ($st -eq 'healthy') { return $true }
    }
    $last = $r
    Start-Sleep -Seconds 2
  }
  $certState = ''; $tv = Get-TlsExpiry; if ($tv.State -eq 'Expired') { $certState = 'Expired' }
  if ($last) { $hint = Get-HealthFailureHint $last.Exit $last.Http $last.Body $certState } else { $hint = 'no probe could be made.' }
  if ($Logs -and (Test-Path -LiteralPath $apiErrLog -PathType Leaf)) { Write-Host '--- last lines of api.err.log (may contain connection details) ---'; Get-Content -LiteralPath $apiErrLog -Tail 20 | ForEach-Object { Write-Host $_ } }
  Fail "no healthy answer from $healthUrl within 90 s: $hint (API process id $ApiPid (0 = could not be identified); stop it with -Stop; logs: $apiErrLog and $apiOutLog; add -Logs to print the last lines of the error log)."
}
# The runtime database password, decrypted from the DPAPI file (current Windows user and computer only). Never printed.
function Read-RuntimeSecret {
  try { return (ConvertTo-PlainText (Get-Content -LiteralPath $credFile -Raw | ConvertTo-SecureString)) }
  catch { Fail "the stored runtime credential could not be decrypted ($credFile). It is protected for the Windows user and computer that ran the setup (DPAPI): run this command as that same user on that same computer. If the user or computer changed, or the file is damaged, this installation cannot be restarted from here; nothing was changed. (A new setup needs a new -WorkDir and a new disposable database set.)" }
}
# Checks Hasm.Api.exe against <PackageRoot>\manifest.sha256 (written by publish-backend.sh) BEFORE it is started with the database password. -Strict (the package folder came from hasm-env.json):
# a missing manifest, a missing entry or a mismatch refuses the start. Otherwise a problem is a warning (a typed -PackageRoot is the operator's own choice; an upgrade may have replaced the files).
# What this does NOT protect against: someone who can rewrite both the folder and its manifest. The state file's own protection is the owner-only work folder, the refusal of links, and the package folder being re-checked here.
function Assert-ApiExecutable([bool]$Strict) {
  $manifest = Join-Path $PackageRoot 'manifest.sha256'
  $expected = $null
  if ((Test-Path -LiteralPath $manifest -PathType Leaf) -and (Get-Item -LiteralPath $manifest).Length -le 1048576) { $expected = Get-ManifestHashFor @([System.IO.File]::ReadAllLines($manifest)) 'backend/Hasm.Api.exe' }
  if (-not $expected) {
    $msg = "Hasm.Api.exe in $PackageRoot could not be checked: there is no manifest.sha256 entry for backend/Hasm.Api.exe next to it."
    if ($Strict) { Fail "$msg The package folder came from hasm-env.json, so nothing was started with the database credential. Pass -PackageRoot <folder> explicitly to confirm the folder you mean." }
    Write-Host "[setup] WARNING: $msg"; return
  }
  $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $apiExe).Hash.ToLowerInvariant()
  if ($actual -ne $expected) {
    $msg = "Hasm.Api.exe in $PackageRoot does not match manifest.sha256."
    if ($Strict) { Fail "$msg The package folder came from hasm-env.json, so nothing was started with the database credential. Check the folder (was it replaced or upgraded?) and pass -PackageRoot <folder> explicitly to confirm it." }
    Write-Host "[setup] WARNING: $msg"
  }
}
# Writes <WorkDir>\hasm-env.json (non-secret parameters only; the write guard refuses anything that looks like a secret). Returns $true when written, $false (with a warning) otherwise; callers that must not continue without it check the result.
function Write-HasmEnvFile([hashtable]$Overrides) {
  try {
    $rec = @{}
    foreach ($k in $envStored.Keys) { $rec[$k] = $envStored[$k] }   # keeps createdUtc, companyIds and the thumbprint history
    $now = [datetime]::UtcNow
    $rec['schemaVersion'] = 1
    if (-not $rec.ContainsKey('createdUtc')) { $rec['createdUtc'] = ConvertTo-HasmStamp $now }
    $rec['updatedUtc'] = ConvertTo-HasmStamp $now
    $rec['packageRoot'] = $PackageRoot; $rec['workDir'] = $WorkDir; $rec['apiUrl'] = $ApiUrl
    $rec['pgHost'] = $PgHost; $rec['pgPort'] = [int]$PgPort; $rec['pgLoopbackNoTls'] = [bool]$noTls
    $rec['pgAdminUser'] = $PgAdminUser; $rec['pgRoleAdminUser'] = $PgRoleAdminUser
    $rec['systemDatabaseName'] = $SystemDatabaseName; $rec['runtimeRole'] = $RuntimeRole; $rec['adminLogin'] = $AdminLogin; $rec['keyId'] = $KeyId
    if (-not $rec.ContainsKey('trustCa')) { $rec['trustCa'] = [bool]$TrustCa } elseif ($TrustCa) { $rec['trustCa'] = $true }
    $rec['caSubject'] = 'CN=HASM test CA'
    if ($ServiceAccount) { $rec['serviceAccount'] = $ServiceAccount }
    $thumb = Get-CaThumbprint $tls.Ca; if ($thumb) { $rec['caThumbprint'] = $thumb }
    $na = $null; foreach ($f in @($tls.Ca, $tls.Cert)) { $d = Get-CertNotAfterUtc $f; if ($null -ne $d -and ($null -eq $na -or $d -lt $na)) { $na = $d } }
    if ($null -ne $na) { $rec['certNotAfterUtc'] = ConvertTo-HasmStamp $na }
    foreach ($k in $Overrides.Keys) { $rec[$k] = $Overrides[$k] }
    Write-TextAtomic $envFile (ConvertTo-HasmEnvJson $rec)
    Step "installation parameters stored in $envFile (no password, key or credential is ever written there)"
    return $true
  } catch { Write-Host "[setup] WARNING: hasm-env.json could not be written ($($_.Exception.Message)); the installation is unaffected, but a restart then needs the original options."; return $false }
}

# ---- -Stop: only a process verified to be Hasm.Api is stopped
if ($Stop) {
  $r = Stop-RecordedApi
  if ($r -eq 'none') { Step 'no recorded API (no runtime.json or api.pid in the work folder): nothing to stop.' } elseif ($r -eq 'stopped') { Step 'the API was stopped.' }
  return
}

# ---- -Status: read-only
if ($Status) {
  Step "work folder: $WorkDir"
  if ($envLoaded) { Step "installation parameters: stored in $envFile (host ${PgHost}:$PgPort, API $ApiUrl)" } else { Step "installation parameters: no $envFile (installed by an earlier build; run -StartBackendOnly once with the original options to create it); defaults shown: host ${PgHost}:$PgPort, API $ApiUrl" }
  $rec = Get-RecordedApi
  if ($rec) { $m = Test-RecordedApiProcess $rec (Get-ApiProcessInfo $rec.Pid); Step "API process: $($m.Reason)" } else { Step 'API process: none recorded' }
  if (Test-TcpEndpoint $PgHost $PgPort) { Step "PostgreSQL: accepting connections on ${PgHost}:$PgPort" } else { Step "PostgreSQL: NOT reachable on ${PgHost}:$PgPort" }
  if ((Test-Path -LiteralPath $tls.Ca -PathType Leaf) -and (Test-Path -LiteralPath $tls.Cert -PathType Leaf)) {
    $tv = Get-TlsExpiry; Step "certificate: $($tv.State): $($tv.Message)"
    if ($isWindowsHost -and $envStored.ContainsKey('caThumbprint') -and $envStored['caThumbprint']) {
      $trusted = $false; try { $trusted = Test-Path -LiteralPath ('Cert:\CurrentUser\Root\' + $envStored['caThumbprint']) } catch { }
      if ($trusted) { Step 'test CA: trusted by this Windows user (the desktop app can validate TLS)' } else { Step 'test CA: not in Cert:\CurrentUser\Root (the desktop app will refuse the connection until it is imported; see the guide)' }
    }
    if ($curlExe) {
      foreach ($path in @('/api/v1/health', '/api/v1/health/ready')) {
        $pr = Invoke-HealthProbe ($ApiUrl + $path)
        if ($pr.Exit -eq 0) { Step "GET ${path}: HTTP $($pr.Http)" } else { Step "GET ${path}: no answer ($(Get-HealthFailureHint $pr.Exit $pr.Http $pr.Body))" }
      }
    }
  } else { Step 'certificate: files missing in the tls folder' }
  Step "logs: $apiOutLog and $apiErrLog"
  return
}

# ---- -RenewCertificate: new 7-day CA and server certificate only; databases, keys, credentials and the DPAPI file are never touched (they do not depend on TLS)
if ($RenewCertificate) {
  if (-not $isWindowsHost) { Fail '-RenewCertificate needs Windows (DPAPI-protected credential for the restart).' }
  if (-not (Test-Path -LiteralPath $credFile -PathType Leaf)) { Fail "no stored credential at $credFile; the installation looks incomplete. Nothing was changed." }
  $tlsNew = Join-Path $WorkDir 'tls.new'; $tlsOld = Join-Path $WorkDir 'tls.old'
  # a leftover tls.old of an earlier renewal is handled automatically when that is safe; otherwise one explicit recovery line is printed
  $tlsState = 'Unreadable'; if (Test-Path -LiteralPath $dirs.Tls) { $tlsState = [string](Get-TlsExpiry).State }
  $leftover = Get-LeftoverTlsAction (Test-Path -LiteralPath $dirs.Tls) (Test-Path -LiteralPath $tlsOld) $tlsState
  if ($leftover -eq 'RestoreOld') { Step 'an interrupted renewal left no tls folder: restoring tls.old'; Move-Item -LiteralPath $tlsOld -Destination $dirs.Tls }
  elseif ($leftover -eq 'DeleteOld') { Step "removing the leftover $tlsOld of an earlier renewal (the current tls folder is valid; tls.old held only the previous server key)"; Remove-Item -LiteralPath $tlsOld -Recurse -Force }
  elseif ($leftover -eq 'Manual') { Fail "$tlsOld exists and the current tls folder is expired or unreadable. If tls.old holds the certificate you want to keep, run: Remove-Item -LiteralPath '$($dirs.Tls)' -Recurse -Force; Rename-Item -LiteralPath '$tlsOld' -NewName 'tls'. Otherwise delete tls.old. Then run -RenewCertificate again. Nothing was changed." }
  if (-not (Test-TcpEndpoint $PgHost $PgPort)) { Fail (Get-PostgresUnreachableMessage $PgHost $PgPort) }
  Assert-ApiExecutable $pkgFromFile   # before anything is stopped or changed
  $rec = Get-RecordedApi
  if ($rec -and (Test-RecordedApiProcess $rec (Get-ApiProcessInfo $rec.Pid)).Match) { Step 'stopping the running API before the swap'; [void](Stop-RecordedApi) }
  elseif (Test-PortInUse $apiUri.Port $null) { Fail "port $($apiUri.Port) is in use by a program this tool could not verify as the HASM API of this installation (if it is the API, see the message of -Stop); close it and run -RenewCertificate again. Nothing was changed." }
  $diskOldThumb = ''; if (Test-Path -LiteralPath $tls.Ca) { $diskOldThumb = [string](Get-CaThumbprint $tls.Ca) }   # the CA that is in use right now, whatever the state file says
  $swapped = $false; $started = $null
  try {
    Remove-Item -LiteralPath $tlsNew -Recurse -Force -ErrorAction SilentlyContinue   # leftover of an earlier failed attempt (created by this script)
    New-HasmTestCertificates $tlsNew
    # the new chain must verify and both certificates must be inside their validity window before anything is swapped
    [void](Invoke-Tool 'openssl verify' $OpenSslPath @('verify', '-CAfile', (Join-Path $tlsNew 'ca.pem'), (Join-Path $tlsNew 'server.pem')) (New-CleanEnv @{}))
    foreach ($f in @('ca.pem', 'server.pem')) { $na = Get-CertNotAfterUtc (Join-Path $tlsNew $f); if ($null -eq $na -or $na -le [datetime]::UtcNow) { Fail "the new $f is not usable (unreadable or already expired); check the clock of this machine. The previous certificate files were not changed." } }
    Move-Item -LiteralPath $dirs.Tls -Destination $tlsOld
    $swapped = $true
    Move-Item -LiteralPath $tlsNew -Destination $dirs.Tls
    $rtSecret = Read-RuntimeSecret
    $started = Start-HasmApiProcess $rtSecret
    $rtSecret = $null
    [void](Wait-HasmHealthy $started.Process $started.Pid)   # validated against the NEW ca.pem
    $oldCaStillValid = $false
    try { [void](Invoke-Tool 'openssl verify (old CA, expected to fail)' $OpenSslPath @('verify', '-CAfile', (Join-Path $tlsOld 'ca.pem'), $tls.Cert) (New-CleanEnv @{})); $oldCaStillValid = $true } catch { }
    if ($oldCaStillValid) { Write-Host '[setup] WARNING: the OLD CA still validates the new server certificate (unexpected).' } else { Step 'the old CA no longer validates the new server certificate' }
  } catch {
    $why = ([string]$_.Exception.Message) -replace '\Asetup-test-environment:\s*', ''
    if ($started) {
      try { if ($started.Pid -gt 0) { Stop-Process -Id $started.Pid -Force -ErrorAction SilentlyContinue } else { Stop-Process -Id $started.Process.Id -Force -ErrorAction SilentlyContinue } } catch { }
      Remove-Item -LiteralPath $runtimeFile, $pidFile -Force -ErrorAction SilentlyContinue
    }
    $restored = -not $swapped
    if ($swapped) {
      try {
        if (Test-Path -LiteralPath $dirs.Tls) { Remove-Item -LiteralPath $dirs.Tls -Recurse -Force }
        Move-Item -LiteralPath $tlsOld -Destination $dirs.Tls
        $restored = $true
      } catch { Write-Host "[setup] WARNING: could not put the previous certificate files back ($($_.Exception.Message))." }
    }
    if ($restored) { $tail = 'The previous certificate files are back in place and nothing else was changed' }
    else { $tail = "The previous certificate files are still in '$tlsOld' and the tls folder may be missing or incomplete: the next -RenewCertificate puts them back automatically, or run: Move-Item -LiteralPath '$tlsOld' -Destination '$($dirs.Tls)'" }
    throw "setup-test-environment: certificate renewal failed: $why. $tail. The API is stopped (start it with -StartBackendOnly if the old certificate is still valid)."
  } finally { Remove-Item -LiteralPath $tlsNew -Recurse -Force -ErrorAction SilentlyContinue }   # a half-made new CA (and its key) never survives

  # healthy on the new certificate. Trust store first (import the NEW CA, then remove the old one; every step tolerates a declined Windows prompt), then the state file, then the old key material.
  $newThumb = Get-CaThumbprint $tls.Ca
  $envOldThumb = ''; if ($envStored.ContainsKey('caThumbprint')) { $envOldThumb = [string]$envStored['caThumbprint'] }
  $history = @(); if ($envStored.ContainsKey('previousCaThumbprints')) { $history = @($envStored['previousCaThumbprints']) }
  $candidates = @(@($diskOldThumb, $envOldThumb) + $history | Where-Object { $_ -and $_ -ine $newThumb } | Select-Object -Unique)
  $trust = [bool]$TrustCa; if ($envStored.ContainsKey('trustCa') -and $envStored['trustCa']) { $trust = $true }
  $getCert = { param($t) try { $pp = 'Cert:\CurrentUser\Root\' + $t; if (Test-Path -LiteralPath $pp) { $c = Get-Item -LiteralPath $pp; @{ Subject = [string]$c.Subject; Thumbprint = [string]$c.Thumbprint } } else { $null } } catch { $null } }
  if ($isWindowsHost -and $trust) {
    Step 'importing the new test CA into Cert:\CurrentUser\Root (confirm the Windows prompt)'
    $imported = $false
    try { Import-Certificate -FilePath $tls.Ca -CertStoreLocation Cert:\CurrentUser\Root | Out-Null; $imported = $true }
    catch { Write-Host "[setup] WARNING: the new test CA was not imported ($($_.Exception.Message)). The API already runs on the new certificate and the previous CA was left in place. Import it by hand: Import-Certificate -FilePath '$($tls.Ca)' -CertStoreLocation Cert:\CurrentUser\Root" }
    if ($imported) {
      foreach ($t in $candidates) {
        $dec = Get-CaRemovalDecision $t 'CN=HASM test CA' $getCert
        if ($dec.Action -eq 'Remove') {
          Step "$($dec.Message) from Cert:\CurrentUser\Root (confirm the Windows prompt)"
          try { Remove-Item -LiteralPath ('Cert:\CurrentUser\Root\' + $t) } catch { Write-Host "[setup] WARNING: the previous test CA $t was not removed ($($_.Exception.Message)); it stays recorded, remove it by hand: Remove-Item -LiteralPath 'Cert:\CurrentUser\Root\$t'" }
        }
        elseif ($dec.Action -eq 'Skip') { Write-Host "[setup] WARNING: $($dec.Message)" }
      }
    }
  } else { Step "the new test CA has thumbprint $newThumb; the desktop app validates TLS through Windows, so import it as in the guide (the previous one, if you imported it, has the thumbprint(s): $($candidates -join ', '))" }
  # record what may STILL be trusted (only entries that exist and are exactly this tool's CA stay in the history)
  $stillOurs = { param($t) (Get-CaRemovalDecision $t 'CN=HASM test CA' $getCert).Action -eq 'Remove' }
  $newHistory = @(Get-StillTrustedThumbprints $candidates $newThumb $stillOurs)
  $envOk = Write-HasmEnvFile @{ caThumbprint = $newThumb; previousCaThumbprints = $newHistory; trustCa = [bool]$trust; setupComplete = $true }
  if (-not $envOk) { Fail "the API runs on the new certificate, but hasm-env.json could not be updated (see the warning above), so $tlsOld (the previous server key) was KEPT. Fix the cause (disk space, permissions), then run -RenewCertificate again: the leftover is removed automatically and the trust store is reconciled. Until then -StartBackendOnly still works." }
  try { Remove-Item -LiteralPath $tlsOld -Recurse -Force } catch { Write-Host "[setup] WARNING: $tlsOld (the previous server key) could not be deleted ($($_.Exception.Message)); the next -RenewCertificate removes it." }
  $tv = Get-TlsExpiry
  Step "OK: certificate renewed; $($tv.Message) (API process id $($started.Pid); stop with -Stop; databases, keys and credentials were not touched)"
  return
}

if (-not $StartBackendOnly) {
  # ---- 1. directories (owner-only)
  Step "preparing owner-only directories under $WorkDir"
  Protect-Directory $WorkDir
  foreach ($d in $dirs.Values) { Protect-Directory $d }

  # ---- 2. secrets: database administrator accounts and the first administrator (never echoed)
  $pgAdminPw = Read-SecretInput 'HASM_SETUP_PG_ADMIN_PASSWORD' "Password of PostgreSQL account '$PgAdminUser' (CREATEDB)"
  if ($PgRoleAdminUser -ceq $PgAdminUser) { $pgRoleAdminPw = $pgAdminPw } else { $pgRoleAdminPw = Read-SecretInput 'HASM_SETUP_PG_ROLEADMIN_PASSWORD' "Password of PostgreSQL account '$PgRoleAdminUser' (CREATEROLE)" }
  $adminPw = Read-SecretInput 'HASM_SETUP_ADMIN_PASSWORD' "Choose the first administrator's password for '$AdminLogin' (14+ chars, not echoed)"
  if (-not (Test-AdminPasswordShape $adminPw)) { Fail 'the administrator password is too weak (14-128 characters, no whitespace, at least three of: lower, upper, digit, symbol).' }
  $runtimePw = New-RandomSecret 40
  if ($env:HASM_SETUP_SHOW_TOOL_OUTPUT -eq '1' -and $env:GITHUB_ACTIONS -eq 'true') { Write-Host "::add-mask::$runtimePw" }   # diagnostics on a hosted runner must never reveal the generated password

  # ---- 2b. validate both database accounts BEFORE any change (read-only SELECT): names the account that fails
  if ($noTls) { $pgSslEnv = @{ PGSSLMODE = 'disable' } } else { $pgSslEnv = @{ PGSSLMODE = 'verify-full' }; if ($PgRootCertPath) { $pgSslEnv['PGSSLROOTCERT'] = (Resolve-Path -LiteralPath $PgRootCertPath).Path } }
  $privSql = 'select rolcreatedb, rolcreaterole, rolsuper from pg_roles where rolname = current_user;'
  if ($PgRoleAdminUser -ceq $PgAdminUser) { $acctChecks = @(, @($PgAdminUser, $pgAdminPw, @('createdb', 'createrole'))) }
  else { $acctChecks = @(@($PgAdminUser, $pgAdminPw, @('createdb')), @($PgRoleAdminUser, $pgRoleAdminPw, @('createrole'))) }
  foreach ($acct in $acctChecks) {
    try { $o = Invoke-Tool "psql check of account '$($acct[0])'" $PsqlPath @('-h', $PgHost, '-p', "$PgPort", '-U', $acct[0], '-d', 'postgres', '-At', '-F', '|', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-c', $privSql) (New-CleanEnv ($pgSslEnv + @{ PGPASSWORD = $acct[1]; PGCONNECT_TIMEOUT = '10' })) }
    catch { Fail "PostgreSQL account '$($acct[0])' could not be used on ${PgHost}:$PgPort (wrong password, server not running, wrong port, or TLS settings; for a plain local test server add -PgLoopbackNoTls). No database change was made." }
    foreach ($need in $acct[2]) {
      $v = Test-PgRolePrivilegeOutput $acct[0] $o $need
      if (-not $v.Ok) { Fail "$($v.Message) No database change was made." }
    }
  }
  Step 'prerequisites and database accounts verified; no database change has been made yet (the owner-only folders under WorkDir already exist)'

  # ---- 2c. test CA and server certificate (7 days; ECDSA P-256) generated in a staging folder BEFORE any database change, so an openssl problem cannot strand a database (F-412)
  $tlsStage = Join-Path $WorkDir 'tls.staging'
  try {
    New-HasmTestCertificates $tlsStage
    # all checks passed up to here: publish the certificate files (the first database change follows)
    foreach ($k in 'Ca', 'Cert', 'SrvKey') { Move-Item -LiteralPath (Join-Path $tlsStage (Split-Path -Leaf $tls[$k])) -Destination $tls[$k] -Force }
  } finally { Remove-Item -LiteralPath $tlsStage -Recurse -Force -ErrorAction SilentlyContinue }   # the CA private key never survives a failure

  # ---- 3. runtime login role (least privilege). The password is random alphanumeric, so the SQL literal needs no escaping.
  Step "creating runtime login role '$RuntimeRole' (NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS)"
  # psql never uses the opportunistic default (sslmode=prefer): verify-full, or disable only for a loopback test server with -PgLoopbackNoTls.
  $sql = "CREATE ROLE $RuntimeRole LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '$runtimePw';`n"
  [void](Invoke-Tool 'psql CREATE ROLE' $PsqlPath @('-h', $PgHost, '-p', "$PgPort", '-U', $PgRoleAdminUser, '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-X', '-q') (New-CleanEnv ($pgSslEnv + @{ PGPASSWORD = $pgRoleAdminPw })) $sql)
  $sql = $null

  # protect the runtime password for later restarts (DPAPI, current Windows user only)
  if ($isWindowsHost) { (ConvertTo-SecureString $runtimePw -AsPlainText -Force | ConvertFrom-SecureString) | Set-Content -LiteralPath $credFile -Encoding ASCII }

  # ---- 4. Hasm.Admin in the documented order
  $adminEnv = Get-RuntimeEnv $runtimePw
  $adminEnv['Hasm__Database__AdminUsername'] = $PgAdminUser; $adminEnv['Hasm__Database__AdminPassword'] = $pgAdminPw
  $adminEnv['Hasm__Database__RoleAdminUsername'] = $PgRoleAdminUser; $adminEnv['Hasm__Database__RoleAdminPassword'] = $pgRoleAdminPw
  $tool = { param([string]$Label, [string[]]$A, [hashtable]$More = @{}) $e = @{} + $adminEnv; foreach ($k in $More.Keys) { $e[$k] = $More[$k] }; Invoke-Tool "Hasm.Admin $Label" $adminExe $A (New-CleanEnv $e) }
  Step 'audit-keygen';           [void](& $tool 'audit-keygen' @('audit-keygen', $KeyId))
  Step 'encryption-keygen';      [void](& $tool 'encryption-keygen' @('encryption-keygen', $KeyId))
  Step 'init-system-db';         [void](& $tool 'init-system-db' @('init-system-db'))
  Step 'grant-system-runtime';   [void](& $tool 'grant-system-runtime' @('grant-system-runtime'))
  Step "bootstrap-admin '$AdminLogin'"
  [void](& $tool 'bootstrap-admin' @('bootstrap-admin', $AdminLogin, 'Test Administrator') @{ HASM_BOOTSTRAP_ADMIN_PASSWORD = $adminPw })
  Step 'audit-readiness (system stream anchored and VERIFIED)'; [void](& $tool 'audit-readiness' @('audit-readiness'))
  $companyIds = @()
  for ($i = 1; $i -le $CompanyCount; $i++) {
    Step "register, provision and grant company $i of $CompanyCount"
    $id = Get-CompanyIdFromOutput (& $tool 'register-company' @('register-company'))
    if (-not $id) { Fail 'register-company printed no company id.' }
    [void](& $tool 'provision-company' @('provision-company', $id))
    [void](& $tool 'grant-company-runtime' @('grant-company-runtime', $id))
    [void](& $tool 'grant-company-admin' @('grant-company-admin', $AdminLogin, $id))
    $companyIds += $id
  }
  # QA-01 readiness gate: success is declared only when the checkpoint store is usable and every stream (system, company access, company business) verifies COMPLETE. Nothing here creates a baseline.
  Step 'audit-readiness (every stream VERIFIED)'; [void](& $tool 'audit-readiness' @('audit-readiness'))
  # drop every secret from memory references of this script
  $pgAdminPw = $null; $pgRoleAdminPw = $null; $adminPw = $null; $adminEnv = $null

  $caThumb = (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $tls.Ca).Thumbprint
  Step "test CA thumbprint (compare with the value shown on the machine that trusts it): $caThumb"

  if ($TrustCa) {
    Step 'importing the test CA into Cert:\CurrentUser\Root (confirm the Windows prompt)'
    Import-Certificate -FilePath $tls.Ca -CertStoreLocation Cert:\CurrentUser\Root | Out-Null
  }
  $rtSecret = $runtimePw; $runtimePw = $null
  # the non-secret installation parameters are stored BEFORE the API start, so a failed start still leaves a restartable installation
  [void](Write-HasmEnvFile @{ companyIds = @($companyIds); caThumbprint = $caThumb; trustCa = [bool]$TrustCa; setupComplete = $true })
} else {
  Step 'start-only: checking the installation before anything is started'
  if (-not $isWindowsHost) { Fail '-StartBackendOnly needs Windows (DPAPI-protected credential).' }
  if (-not (Test-Path -LiteralPath $credFile)) { Fail "no stored credential at $credFile; run the full setup first." }
  foreach ($f in @($tls.Cert, $tls.SrvKey, $tls.Ca)) { if (-not (Test-Path -LiteralPath $f)) { Fail "missing $f; if the test certificate files are gone or expired, run this script with -RenewCertificate (the installation, its data and keys are kept)." } }
  # an API that is already running is reported and left alone (its recorded process id is never overwritten)
  $rec0 = Get-RecordedApi; $proc0 = $null; if ($rec0) { $proc0 = Get-ApiProcessInfo $rec0.Pid }
  $sd = Get-ApiStartDecision $rec0 $proc0 ([bool](Test-PortInUse $apiUri.Port $null)) $apiUri.Port
  if ($sd.Action -eq 'AlreadyRunning') { Step $sd.Message; return }
  if ($sd.Action -eq 'PortBusy') { Fail $sd.Message }
  $tv = Get-TlsExpiry
  if ($tv.State -eq 'Expired' -or $tv.State -eq 'Unreadable') { Fail "$($tv.Message) Nothing was started." }
  if ($tv.State -eq 'ExpiringSoon') { Write-Host "[setup] WARNING: $($tv.Message)" } else { Step $tv.Message }
  $pgDeadline = (Get-Date).AddSeconds($WaitForPostgres)
  while (-not (Test-TcpEndpoint $PgHost $PgPort)) {
    if ((Get-Date) -ge $pgDeadline) { Fail (Get-PostgresUnreachableMessage $PgHost $PgPort) }
    Start-Sleep -Seconds 2
  }
  Assert-ApiExecutable $pkgFromFile
  Step 'start-only: reading the protected runtime credential'
  $rtSecret = Read-RuntimeSecret
}

# ---- 6. start the API with runtime variables only, and 7. health check validated against the test CA only
Assert-ApiExecutable $false
$started = Start-HasmApiProcess $rtSecret
$rtSecret = $null
$apiPid = $started.Pid
[void](Wait-HasmHealthy $started.Process $apiPid)
$tvEnd = Get-TlsExpiry
Step "OK: health = healthy (API process id $apiPid; stop it with: .\setup-test-environment.ps1 -WorkDir '$WorkDir' -Stop; logs in $WorkDir)"
Step $tvEnd.Message
if ($StartBackendOnly -and -not $envLoaded) { [void](Write-HasmEnvFile @{ setupComplete = $true }) }   # installation of an earlier build: store the options that just worked
if (-not $StartBackendOnly) {
  Write-Host "[setup] Administrator login: $AdminLogin (password: the one you entered). Sign in, then enrol the authenticator (TOTP) when the app asks."
  Write-Host "[setup] Companies registered for this administrator: $($companyIds.Count) (company ids are shown in the app's company list)."
  if (-not $TrustCa) { Write-Host "[setup] The desktop app validates TLS through Windows: trust the test CA first: Import-Certificate -FilePath '$($tls.Ca)' -CertStoreLocation Cert:\CurrentUser\Root" }
  Write-Host "[setup] Remove the CA afterwards: Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item"
}

# clear the optional secret inputs from this process environment
foreach ($n in 'HASM_SETUP_PG_ADMIN_PASSWORD', 'HASM_SETUP_PG_ROLEADMIN_PASSWORD', 'HASM_SETUP_ADMIN_PASSWORD') { [Environment]::SetEnvironmentVariable($n, $null) }
Write-Host "[setup] Next day or after a reboot: start PostgreSQL first, then run: .\setup-test-environment.ps1 -WorkDir '$WorkDir' -StartBackendOnly -ConfirmDisposable   (also: -Status, -Stop, -RenewCertificate). The full setup is not repeatable on the same databases (resume and cleanup of an interrupted setup are PKG-WIN-04, not implemented)."
