# Pure helper functions of setup-test-environment.ps1 (no side effects, no I/O). Dot-sourced by the setup script and by test-setup-helpers.ps1.
# INTERNAL TEST TOOLING, NOT A RELEASE.
Set-StrictMode -Version Latest

$script:CI = [System.Text.RegularExpressions.RegexOptions]::CultureInvariant

# True when the host name designates this machine only.
function Test-LoopbackHost([string]$HostName) {
  if ([string]::IsNullOrEmpty($HostName)) { return $false }
  return ($HostName -ceq 'localhost' -or $HostName -ceq '127.0.0.1' -or $HostName -ceq '::1' -or $HostName -ceq '[::1]')
}

# Port 5432 is the default production-like PostgreSQL port: refused unless the operator passes the explicit override. Ports outside 1-65535 are refused.
function Test-PgPortAllowed([int]$Port, [bool]$AllowPort5432) {
  if ($Port -lt 1 -or $Port -gt 65535) { return $false }
  if ($Port -eq 5432 -and -not $AllowPort5432) { return $false }
  return $true
}

# Test login names: lower-case letter first, then letters, digits, dot, underscore or hyphen; 3-32 characters; anchored with \A...\z.
function Test-LoginName([string]$Name) {
  if ($null -eq $Name) { return $false }
  return [regex]::IsMatch($Name, '\A[a-z][a-z0-9._-]{2,31}\z', $script:CI)
}

# PostgreSQL role / database identifiers used by this tool: lower-case letters, digits and underscore only, 3-40 characters.
function Test-SafeIdentifier([string]$Name) {
  if ($null -eq $Name) { return $false }
  return [regex]::IsMatch($Name, '\A[a-z][a-z0-9_]{2,39}\z', $script:CI)
}

# Key ids: letters, digits, hyphen; 1-32 characters.
function Test-KeyId([string]$Id) {
  if ($null -eq $Id) { return $false }
  return [regex]::IsMatch($Id, '\A[A-Za-z0-9-]{1,32}\z', $script:CI)
}

# https://host[:port] origin (no userinfo, path, query or fragment; port 1-65535 without leading zero).
function Test-HttpsOrigin([string]$Url) {
  if ($null -eq $Url) { return $false }
  $m = [regex]::Match($Url, '\Ahttps://[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*(:(?<port>[1-9][0-9]{0,4}))?\z', $script:CI)
  if (-not $m.Success) { return $false }
  if ($m.Groups['port'].Success -and [int]$m.Groups['port'].Value -gt 65535) { return $false }
  return $true
}

# Cryptographically secure random alphanumeric secret (no characters that need quoting in SQL, URLs or command lines).
function New-RandomSecret([int]$Length = 40) {
  if ($Length -lt 16) { throw 'secret length below 16 refused' }
  $alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
  $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
  try {
    $sb = New-Object System.Text.StringBuilder
    $buf = New-Object byte[] 1
    $limit = 256 - (256 % $alphabet.Length)   # rejection sampling: no modulo bias
    while ($sb.Length -lt $Length) {
      $rng.GetBytes($buf)
      if ($buf[0] -lt $limit) { [void]$sb.Append($alphabet[$buf[0] % $alphabet.Length]) }
    }
    return $sb.ToString()
  } finally { $rng.Dispose() }
}

# Minimum bar for the bootstrap administrator password chosen by the tester: 14-128 characters, three of four character classes, no whitespace. (The server enforces its own policy as well.)
function Test-AdminPasswordShape([string]$Password) {
  if ([string]::IsNullOrEmpty($Password) -or $Password.Length -lt 14 -or $Password.Length -gt 128) { return $false }
  if ($Password -match '\s') { return $false }
  $classes = 0
  if ($Password -cmatch '[a-z]') { $classes++ }
  if ($Password -cmatch '[A-Z]') { $classes++ }
  if ($Password -match '[0-9]') { $classes++ }
  if ($Password -match '[^A-Za-z0-9]') { $classes++ }
  return ($classes -ge 3)
}

# First GUID printed by `Hasm.Admin register-company`, or $null.
function Get-CompanyIdFromOutput([string]$Text) {
  if ([string]::IsNullOrEmpty($Text)) { return $null }
  $m = [regex]::Match($Text, '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}')
  if ($m.Success) { return $m.Value.ToLowerInvariant() }
  return $null
}

# Environment variable names that must never reach the API process (administrative database credentials, bootstrap password, setup inputs, libpq variables).
function Test-ForbiddenApiEnvName([string]$Name) {
  if ([string]::IsNullOrEmpty($Name)) { return $false }
  return [regex]::IsMatch($Name, '\A(HASM_BOOTSTRAP_|HASM_SETUP_|PG[A-Z]*\z|HASM__DATABASE__(ADMIN|ROLEADMIN))', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

# QA-01: SIDs of broad groups that must never appear in an allow rule of the audit key/checkpoint directories: Everyone, Authenticated Users, BUILTIN\Users, BUILTIN\Guests.
function Test-BroadSid([string]$Sid) {
  if ([string]::IsNullOrEmpty($Sid)) { return $false }
  return @('S-1-1-0', 'S-1-5-11', 'S-1-5-32-545', 'S-1-5-32-546') -contains $Sid.ToUpperInvariant()
}

# QA-01: plain Windows account name for -ServiceAccount (optional DOMAIN\ prefix, so NT SERVICE\<name> works; no icacls metacharacters such as : ( ) , or *). The value is passed to icacls as ONE array element, never through a shell.
function Test-AccountName([string]$Name) {
  if ([string]::IsNullOrEmpty($Name)) { return $false }
  return [regex]::IsMatch($Name, '\A([A-Za-z0-9_.\- ]{1,64}\\)?[A-Za-z0-9_.\- $]{1,64}\z')
}

# ---- PKG-WIN-02 (F-411, F-412): elevation guard and prerequisite preflight. Every function below is pure or takes injectable providers, so it is unit-testable without Windows.

# True when the current Windows token is an Administrator. Fails closed (true) on Windows if the check throws; false on non-Windows hosts.
function Test-Elevated([scriptblock]$Check = $null, [bool]$OnWindows = ($env:OS -eq 'Windows_NT')) {
  try {
    if ($null -ne $Check) { return [bool](& $Check) }
    return ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  } catch { return [bool]$OnWindows }   # fail closed: on Windows an unreadable token counts as elevated (refused unless -AllowElevatedApi); non-Windows hosts are never elevated
}

# PostgreSQL bin folders under '<ProgramFiles>\PostgreSQL\<version>\bin', newest version first. $ListDirs (root -> folder names) is injectable.
function Get-HasmPostgresBinDirs([string]$ProgramFiles, [scriptblock]$ListDirs) {
  $root = $ProgramFiles.TrimEnd('\', '/') + '\PostgreSQL'
  $names = @(& $ListDirs $root)
  $ranked = @($names | ForEach-Object {
    $n = [string]$_
    $m = [regex]::Match($n, '\A[vV]?(?<maj>[0-9]{1,3})(\.(?<min>[0-9]{1,3}))?')
    $rank = -1   # folders that are not a version number rank last
    if ($m.Success) { $rank = [int]$m.Groups['maj'].Value * 1000; if ($m.Groups['min'].Success) { $rank += [int]$m.Groups['min'].Value } }
    [pscustomobject]@{ Name = $n; Rank = $rank }
  } | Sort-Object -Property Rank -Descending)
  return @($ranked | ForEach-Object { $root + '\' + $_.Name + '\bin' })
}

# Decides whether setup may run with the current token. Never starts the API with an Administrator token unless the operator accepts that explicitly (-AllowElevatedApi) or the run is a hosted GitHub Actions job (the runner account is an Administrator and the machine is disposable).
# Returns @{ Proceed; Level ('OK'|'WARN'|'FAIL'); Message }.
function Get-ElevationDecision([bool]$IsElevated, [bool]$AllowElevatedApi, [bool]$HostedCi) {
  if (-not $IsElevated) { return @{ Proceed = $true; Level = 'OK'; Message = 'running with a normal (non-elevated) token' } }
  if ($AllowElevatedApi) { return @{ Proceed = $true; Level = 'WARN'; Message = 'the API will run with an Administrator token because -AllowElevatedApi was given; do this on a disposable test machine only' } }
  if ($HostedCi) { return @{ Proceed = $true; Level = 'WARN'; Message = 'elevated token accepted because this is a hosted GitHub Actions job (disposable runner); on your own machine this is refused' } }
  return @{ Proceed = $false; Level = 'FAIL'; Message = 'refused: this PowerShell is running as Administrator, and setup starts the network-facing API with the same token. Close it and open a NORMAL (not "Run as administrator") PowerShell as the Windows user who will use the app, then run the same command again. Nothing was changed. (Only for a disposable test machine: -AllowElevatedApi accepts the risk.)' }
}

# Resolves a tool: explicit path first, then the command search (PATH), then the usual install folders (newest PostgreSQL first). Providers: $FileExists (path -> bool), $CommandLookup (name -> path or $null), $GlobDirs (pattern -> directories).
# Returns @{ Found; Path; Source; Message }.
function Resolve-HasmTool([string]$Name, [string]$Explicit, [string[]]$FallbackDirs, [scriptblock]$FileExists, [scriptblock]$CommandLookup) {
  $isDefault = [string]::IsNullOrEmpty($Explicit) -or ($Explicit -ieq $Name) -or ($Explicit -ieq "$Name.exe")
  if (-not $isDefault) {
    if (& $FileExists $Explicit) { return @{ Found = $true; Path = $Explicit; Source = 'parameter'; Message = '' } }
    return @{ Found = $false; Path = $null; Source = 'parameter'; Message = "$Name not found at the path you passed ($Explicit). Fix the path or omit the parameter to search PATH and the usual install folders." }
  }
  $hit = & $CommandLookup $Name
  if ($hit) { return @{ Found = $true; Path = $hit; Source = 'PATH'; Message = '' } }
  foreach ($d in $FallbackDirs) {
    $cand = ($d.TrimEnd('\', '/')) + '\' + $Name + '.exe'
    if (& $FileExists $cand) { return @{ Found = $true; Path = $cand; Source = 'install folder'; Message = '' } }
  }
  return @{ Found = $false; Path = $null; Source = ''; Message = "$Name was not found on PATH or in the usual install folders. Install it or pass its full path with the matching parameter (-PsqlPath / -OpenSslPath)." }
}

# Major version from `psql --version` style text ('psql (PostgreSQL) 16.4', '18.1 (Debian ...)'), or $null.
function ConvertFrom-PsqlVersion([string]$Text) {
  if ([string]::IsNullOrEmpty($Text)) { return $null }
  $m = [regex]::Match($Text, '(?<![0-9.])(?<major>[0-9]{1,2})\.[0-9]+')
  if ($m.Success) { return [int]$m.Groups['major'].Value }
  return $null
}

# True when something already listens on the port. $Probe (port -> bool) is injectable; the default tries a loopback TCP connect.
function Test-PortInUse([int]$Port, [scriptblock]$Probe = $null) {
  if ($null -ne $Probe) { return [bool](& $Probe $Port) }
  $c = New-Object System.Net.Sockets.TcpClient
  try { $iar = $c.BeginConnect('127.0.0.1', $Port, $null, $null); if ($iar.AsyncWaitHandle.WaitOne(500) -and $c.Connected) { return $true }; return $false } catch { return $false } finally { $c.Close() }
}

# Judges the output of: select rolcreatedb, rolcreaterole, rolsuper from pg_roles where rolname = current_user   (psql -At -F '|' => 't|f|f').
# $Need: 'createdb' or 'createrole'. Returns @{ Ok; Message } naming the account.
function Test-PgRolePrivilegeOutput([string]$Account, [string]$Output, [string]$Need) {
  $line = if ($null -eq $Output) { '' } else { ($Output -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) }
  if (-not $line -or $line.Trim() -notmatch '\A([tf])\|([tf])\|([tf])\z') { return @{ Ok = $false; Message = "PostgreSQL account '$Account' answered, but its attributes could not be read." } }
  $db = $Matches[1] -eq 't'; $role = $Matches[2] -eq 't'; $super = $Matches[3] -eq 't'
  if ($Need -eq 'createdb' -and -not ($db -or $super)) { return @{ Ok = $false; Message = "PostgreSQL account '$Account' needs the CREATEDB attribute (or superuser); it has neither." } }
  if ($Need -eq 'createrole' -and -not ($role -or $super)) { return @{ Ok = $false; Message = "PostgreSQL account '$Account' needs the CREATEROLE attribute (or superuser); it has neither." } }
  return @{ Ok = $true; Message = '' }
}

# Advice text for the three Windows trust blocks that stop an unsigned preview package. Per-file / per-process only; nothing machine-wide, no SmartScreen or Defender change.
function Get-TrustBlockAdvice([string]$Kind, [string]$Path) {
  switch ($Kind) {
    'MarkOfTheWeb' { return "The file '$Path' carries the Windows download mark (Mark of the Web) and may be blocked. Unblock only the extracted package files you trust: Get-ChildItem -LiteralPath '<folder>' -Recurse -File | Unblock-File. Do not disable SmartScreen or Defender." }
    'ExecutionPolicy' { return "PowerShell's execution policy blocked a script. For this window only run: Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass (it ends when the window closes; no machine-wide change), then run the same command again. If the files came from a download, unblock them first (Unblock-File)." }
    default { return '' }
  }
}

# True when the file has a Zone.Identifier alternate stream with ZoneId >= 3 (Internet). $ReadStream (path -> text or $null) is injectable.
function Test-HasMarkOfTheWeb([string]$Path, [scriptblock]$ReadStream) {
  $text = & $ReadStream $Path
  if ([string]::IsNullOrEmpty($text)) { return $false }
  $m = [regex]::Match($text, '(?im)^\s*ZoneId\s*=\s*(?<z>[0-9]+)')
  return ($m.Success -and [int]$m.Groups['z'].Value -ge 3)
}

# Read-only preflight. Returns a list of @{ Name; Status ('PASS'|'WARN'|'FAIL'); Message }. Performs no side effect itself: all I/O goes through the providers in $P:
# FileExists, CommandLookup, ReadStream, PortInUse, IsElevated, HostedCi (values/scriptblocks). $In holds the parameter values.
function Get-HasmPreflightFindings([hashtable]$In, [hashtable]$P) {
  $r = New-Object System.Collections.Generic.List[object]
  $add = { param($n, $s, $m) $r.Add(@{ Name = $n; Status = $s; Message = $m }) }
  $dec = Get-ElevationDecision ([bool]$P.IsElevated) ([bool]$In.AllowElevatedApi) ([bool]$P.HostedCi)
  & $add 'elevation' $(if ($dec.Level -eq 'OK') { 'PASS' } else { $dec.Level }) $dec.Message
  foreach ($t in @(@('psql', $In.PsqlPath, @($In.PostgresBinDirs)), @('openssl', $In.OpenSslPath, @($In.OpenSslDirs)))) {
    $res = Resolve-HasmTool $t[0] $t[1] $t[2] $P.FileExists $P.CommandLookup
    if ($res.Found) { & $add $t[0] 'PASS' "$($res.Path) ($($res.Source))" } else { & $add $t[0] 'FAIL' $res.Message }
  }
  $curl = & $P.CommandLookup 'curl'
  if ($curl) { & $add 'curl' 'PASS' $curl } else { & $add 'curl' 'FAIL' 'curl.exe (ships with Windows 10/11) was not found; the health check needs it.' }
  if ($In.PgRootCertPath -and -not (& $P.FileExists $In.PgRootCertPath)) { & $add 'pg-root-cert' 'FAIL' "-PgRootCertPath does not exist: $($In.PgRootCertPath)" }
  if (Test-PortInUse ([int]$In.ApiPort) $P.PortInUse) { & $add 'api-port' 'FAIL' "port $($In.ApiPort) is already in use (an earlier API still running?). Stop it or pass a different -ApiUrl port." } else { & $add 'api-port' 'PASS' "port $($In.ApiPort) is free" }
  foreach ($f in @($In.PackageExes)) {
    if (Test-HasMarkOfTheWeb $f $P.ReadStream) { & $add 'mark-of-the-web' 'WARN' (Get-TrustBlockAdvice 'MarkOfTheWeb' $f) }
  }
  return , $r
}
