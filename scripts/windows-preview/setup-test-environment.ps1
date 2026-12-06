<#
.SYNOPSIS
  INTERNAL TEST TOOLING (not a release, not Phase 4.5, not for production). Prepares a HASM test backend on Windows against an EXISTING, DISPOSABLE PostgreSQL 16.

.DESCRIPTION
  Runs the Hasm.Admin commands in the order of docs/WINDOWS-PREVIEW.md section 2 (audit-keygen, encryption-keygen, init-system-db, grant-system-runtime,
  bootstrap-admin, register-company, provision-company, grant-company-runtime, grant-company-admin), creates a least-privilege runtime login with a random
  password, creates a short-lived test CA and a localhost server certificate with openssl, starts Hasm.Api over HTTPS and checks GET /api/v1/health.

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
  [Parameter(Mandatory)][string]$PackageRoot,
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

# ---- 0. argument and safety validation (nothing is touched before this passes)
if (-not $ConfirmDisposable) { Fail 'refused: pass -ConfirmDisposable to assert that the PostgreSQL server is a disposable test server with no real data.' }
if (-not (Test-PgPortAllowed $PgPort ([bool]$AllowPort5432))) { Fail "refused: PostgreSQL port $PgPort is not allowed (port 5432 needs -AllowPort5432; valid range 1-65535)." }
if ($PgLoopbackNoTls -and -not (Test-LoopbackHost $PgHost)) { Fail '-PgLoopbackNoTls is allowed for loopback hosts only (localhost, 127.0.0.1, ::1).' }
if ($WorkDir.Contains('%')) { Fail 'WorkDir must not contain a percent sign (the API start goes through cmd.exe, which would expand it).' }
if (-not (Test-LoginName $AdminLogin)) { Fail 'AdminLogin must match [a-z][a-z0-9._-]{2,31}.' }
if (-not (Test-SafeIdentifier $SystemDatabaseName)) { Fail 'SystemDatabaseName must match [a-z][a-z0-9_]{2,39}.' }
if (-not (Test-SafeIdentifier $RuntimeRole)) { Fail 'RuntimeRole must match [a-z][a-z0-9_]{2,39}.' }
if (-not (Test-KeyId $KeyId)) { Fail 'KeyId must match [A-Za-z0-9-]{1,32}.' }
if (-not (Test-HttpsOrigin $ApiUrl)) { Fail 'ApiUrl must be an https://host[:port] origin.' }
if (-not [regex]::IsMatch($PgAdminUser, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Fail 'PgAdminUser is not a plain role name.' }
if ($PgRoleAdminUser -eq '') { $PgRoleAdminUser = $PgAdminUser }
if (-not [regex]::IsMatch($PgRoleAdminUser, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')) { Fail 'PgRoleAdminUser is not a plain role name.' }

$PackageRoot = (Resolve-Path -LiteralPath $PackageRoot).Path
$apiExe = Join-Path $PackageRoot 'backend\Hasm.Api.exe'
$adminExe = Join-Path $PackageRoot 'admin\Hasm.Admin.exe'
foreach ($p in @($apiExe, $adminExe)) { if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail "missing $p (expected the layout of publish-backend.sh: backend\ and admin\)." } }
$apiUri = [Uri]$ApiUrl
$isWindowsHost = ($env:OS -eq 'Windows_NT')

# ---- 0b. read-only preflight (F-411, F-412): runs before any prompt or side effect
$hostedCi = ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted')   # self-hosted runners also set GITHUB_ACTIONS; they are not exempt
$pfProviders = @{
  IsElevated = (Test-Elevated); HostedCi = $hostedCi
  FileExists = { param($f) Test-Path -LiteralPath $f -PathType Leaf }
  CommandLookup = { param($n) $c = Get-Command $n -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1; if ($c) { $c.Source } else { $null } }
  ReadStream = { param($f) if ($isWindowsHost) { try { (Get-Content -LiteralPath $f -Stream Zone.Identifier -Raw -ErrorAction Stop) } catch { $null } } else { $null } }
  PortInUse = $null
}
$pgBinDirs = @(); if ($isWindowsHost -and $env:ProgramFiles) { $pgBinDirs = @(Get-HasmPostgresBinDirs $env:ProgramFiles { param($root) @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) }) }
$sslDirs = @(); if ($isWindowsHost -and $env:ProgramFiles) { $sslDirs = @((Join-Path $env:ProgramFiles 'Git\usr\bin'), (Join-Path $env:ProgramFiles 'Git\mingw64\bin')) }
$pfIn = @{ AllowElevatedApi = [bool]$AllowElevatedApi; PsqlPath = $PsqlPath; OpenSslPath = $OpenSslPath; PostgresBinDirs = $pgBinDirs; OpenSslDirs = $sslDirs; PgRootCertPath = $PgRootCertPath; ApiPort = $apiUri.Port; PackageExes = @($apiExe, $adminExe) }
if ($StartBackendOnly) { $pfIn.PsqlPath = 'psql.exe'; $pfIn.OpenSslPath = 'openssl.exe' }
$pf = Get-HasmPreflightFindings $pfIn $pfProviders
foreach ($f in $pf) {
  if ($StartBackendOnly -and $f.Name -in @('psql', 'openssl')) { continue }
  Write-Host ("[preflight] {0,-5} {1}: {2}" -f $f.Status, $f.Name, $f.Message)
}
$pfFail = @($pf | Where-Object { $_.Status -eq 'FAIL' -and -not ($StartBackendOnly -and $_.Name -in @('psql', 'openssl')) })
if ($pfFail.Count -gt 0) { Fail "preflight failed ($($pfFail.Count) problem(s) above). Nothing was changed on this machine or on the database server; fix them and run the same command again." }
if ($CheckOnly) { Write-Host '[preflight] OK: nothing was changed.'; return }
$resolvedPsql = Resolve-HasmTool 'psql' $PsqlPath $pgBinDirs $pfProviders.FileExists $pfProviders.CommandLookup
$resolvedSsl = Resolve-HasmTool 'openssl' $OpenSslPath $sslDirs $pfProviders.FileExists $pfProviders.CommandLookup
if ($resolvedPsql.Found) { $PsqlPath = $resolvedPsql.Path }
if ($resolvedSsl.Found) { $OpenSslPath = $resolvedSsl.Path }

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
# QA-01: re-reads the ACL and refuses to continue while any broad group (Everyone, Authenticated Users, Users, Guests) holds an allow rule. The checkpoint and key directories must never be writable (or readable) by them: the API refuses to anchor audit heads otherwise.
function Assert-DirectoryHardened([string]$Path) {
  foreach ($rule in (Get-Acl -LiteralPath $Path).Access) {
    if ($rule.AccessControlType -ne 'Allow') { continue }
    try { $sid = $rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value } catch { Fail "the directory $Path has an access rule whose identity cannot be resolved ($($rule.IdentityReference)); it cannot be proven safe: remove it (icacls <dir> /remove) and rerun." }
    if (Test-BroadSid $sid) { Fail "the directory $Path still grants access to a broad group ($($rule.IdentityReference)); fix its permissions (icacls <dir> /inheritance:r) and rerun. Audit checkpoints cannot be written while it does." }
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
  if ($PgLoopbackNoTls) { $e['Hasm__Database__SslMode'] = 'Disable'; $e['Hasm__Database__AllowInsecureTransport'] = 'true' }   # disposable loopback only
  return $e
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
  if ($PgLoopbackNoTls) { $pgSslEnv = @{ PGSSLMODE = 'disable' } } else { $pgSslEnv = @{ PGSSLMODE = 'verify-full' }; if ($PgRootCertPath) { $pgSslEnv['PGSSLROOTCERT'] = (Resolve-Path -LiteralPath $PgRootCertPath).Path } }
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
    $st = @{ Ca = Join-Path $tlsStage 'ca.pem'; CaKey = Join-Path $tlsStage 'ca.key'; Cert = Join-Path $tlsStage 'server.pem'; SrvKey = Join-Path $tlsStage 'server.key' }
    Protect-Directory $tlsStage
    Step 'creating a 7-day test CA and a localhost server certificate with openssl'
    $ssl = { param([string[]]$A) [void](Invoke-Tool "openssl $($A[0])" $OpenSslPath $A (New-CleanEnv @{}) ) }
    $csr = Join-Path $tlsStage 'server.csr'; $ext = Join-Path $tlsStage 'server.ext'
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
    Remove-Item -LiteralPath $csr, $ext, $st.CaKey, (Join-Path $tlsStage 'ca.srl') -Force -ErrorAction SilentlyContinue
    # all checks passed up to here: publish the certificate files (the first database change follows)
    foreach ($k in 'Ca', 'Cert', 'SrvKey') { Move-Item -LiteralPath $st[$k] -Destination $tls[$k] -Force }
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
} else {
  Step 'start-only: reading the protected runtime credential'
  if (-not $isWindowsHost) { Fail '-StartBackendOnly needs Windows (DPAPI-protected credential).' }
  if (-not (Test-Path -LiteralPath $credFile)) { Fail "no stored credential at $credFile; run the full setup first." }
  $rtSecret = ConvertTo-PlainText (Get-Content -LiteralPath $credFile -Raw | ConvertTo-SecureString)
  foreach ($f in @($tls.Cert, $tls.SrvKey, $tls.Ca)) { if (-not (Test-Path -LiteralPath $f)) { Fail "missing $f; the test certificate expires after 7 days: rerun the full setup in a fresh WorkDir." } }
}

# ---- 6. start the API with runtime variables only
$apiEnv = Get-RuntimeEnv $rtSecret
$apiEnv['ASPNETCORE_ENVIRONMENT'] = 'Production'
$apiEnv['Kestrel__Endpoints__Https__Url'] = $ApiUrl
$apiEnv['Kestrel__Certificates__Default__Path'] = $tls.Cert
$apiEnv['Kestrel__Certificates__Default__KeyPath'] = $tls.SrvKey
$apiEnv['Cors__AllowedOrigins__0'] = 'http://tauri.localhost'   # the desktop (Tauri) origin; add the web origin by hand for browser tests
$apiFinal = New-CleanEnv $apiEnv
$forbidden = @($apiFinal.Keys | Where-Object { Test-ForbiddenApiEnvName $_ })
if ($forbidden.Count -gt 0) { Fail "internal check failed: the API environment would contain administrative variables: $($forbidden -join ', ')." }
$rtSecret = $null

$apiOutLog = Join-Path $WorkDir 'api.out.log'; $apiErrLog = Join-Path $WorkDir 'api.err.log'
Step "starting Hasm.Api on $ApiUrl (output goes to $apiOutLog and $apiErrLog, never to this console, so the API cannot keep a calling shell or CI step attached)"
# cmd.exe redirects the API's stdout/stderr/stdin to files/NUL: the API holds no pipe or console handle of this process (a held pipe makes CI steps and wrappers wait for the API forever).
$psi = New-StartInfo $env:ComSpec @() $apiFinal (Split-Path -Parent $apiExe)
$psi.Arguments = '/d /c ""' + $apiExe + '" 1>"' + $apiOutLog + '" 2>"' + $apiErrLog + '" <NUL"'
$psi.CreateNoWindow = $true
$api = [System.Diagnostics.Process]::Start($psi)
$apiFinal = $null
# the API is the child of cmd.exe: record ITS pid (stop it with Stop-Process -Id <pid>)
$apiPid = $api.Id
for ($i = 0; $i -lt 20; $i++) {
  $child = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($api.Id)" -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'Hasm.Api.exe' })[0]
  if ($child) { $apiPid = $child.ProcessId; break }
  if ($api.HasExited) { break }
  Start-Sleep -Milliseconds 250
}
Set-Content -LiteralPath (Join-Path $WorkDir 'api.pid') -Value $apiPid -Encoding ASCII

# ---- 7. health check, validating the certificate against the test CA only
Step 'waiting for GET /api/v1/health (certificate validated against the test CA)'
$curl = Get-Command curl.exe -ErrorAction SilentlyContinue
if (-not $curl) { Fail 'curl.exe (ships with Windows 10/11) not found; check https://.../api/v1/health manually.' }
$healthUrl = "$ApiUrl/api/v1/health"
$ok = $false; $deadline = (Get-Date).AddSeconds(90)
while ((Get-Date) -lt $deadline) {
  if ($api.HasExited) { Fail "the API process exited with code $($api.ExitCode); read $apiErrLog and $apiOutLog." }
  # --ssl-no-revoke only skips the revocation lookup (a throw-away test CA publishes no CRL); the chain, host name and validity are still verified against the test CA.
  $body = & $curl.Source --silent --show-error --fail --max-time 5 --ssl-no-revoke --cacert $tls.Ca $healthUrl 2>$null
  if ($LASTEXITCODE -eq 0 -and $body) { try { if ((ConvertFrom-Json ($body -join '')).status -eq 'healthy') { $ok = $true; break } } catch { } }
  Start-Sleep -Seconds 2
}
if (-not $ok) { Fail "no healthy answer from $healthUrl within 90 s (API PID $apiPid is still running; stop it with Stop-Process -Id $apiPid; logs: $apiErrLog, $apiOutLog)." }
Step "OK: health = healthy (API PID $apiPid, stop with: Stop-Process -Id $apiPid; logs in $WorkDir)"
if (-not $StartBackendOnly) {
  Write-Host "[setup] Administrator login: $AdminLogin (password: the one you entered). Sign in, then enrol the authenticator (TOTP) when the app asks."
  Write-Host "[setup] Companies registered for this administrator: $($companyIds.Count) (company ids are shown in the app's company list)."
  if (-not $TrustCa) { Write-Host "[setup] The desktop app validates TLS through Windows: trust the test CA first: Import-Certificate -FilePath '$($tls.Ca)' -CertStoreLocation Cert:\CurrentUser\Root" }
  Write-Host "[setup] Remove the CA afterwards: Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item"
}

# clear the optional secret inputs from this process environment
foreach ($n in 'HASM_SETUP_PG_ADMIN_PASSWORD', 'HASM_SETUP_PG_ROLEADMIN_PASSWORD', 'HASM_SETUP_ADMIN_PASSWORD') { [Environment]::SetEnvironmentVariable($n, $null) }
Write-Host "[setup] Rerun: the full setup is not repeatable on the same databases (the role and system database already exist): drop them on the disposable server and delete $WorkDir first. Use -StartBackendOnly to only restart the API."
