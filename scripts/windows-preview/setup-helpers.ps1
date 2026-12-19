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

# The Hasm.Api.exe entry of a process list (objects with a Name), or $null. Never indexes the list: under Set-StrictMode an empty array indexed with [0] throws
# "Index was outside the bounds of the array." (QA-001), which is exactly what an empty child list is while cmd.exe has not started the API yet.
function Select-HasmApiChild($Processes) {
  if ($null -eq $Processes) { return $null }
  return (@($Processes) | Where-Object { $null -ne $_ -and $_.Name -eq 'Hasm.Api.exe' } | Select-Object -First 1)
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

# ---- PKG-WIN-03 (F-413, F-414): persisted non-secret parameters (hasm-env.json), runtime state, certificate expiry, start decisions. Pure or provider-injected; no secret is ever read or written here.

# Compact UTC timestamp 'yyyyMMddTHHmmssZ'. Deliberately NOT ISO 8601 with dashes: PowerShell 7 ConvertFrom-Json turns ISO date strings into [datetime], Windows PowerShell 5.1 does not; this form stays a string on both.
function ConvertTo-HasmStamp([datetime]$Utc) {
  return $Utc.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", [System.Globalization.CultureInfo]::InvariantCulture)
}
# Parses a compact stamp; returns a UTC [datetime] or $null.
function ConvertFrom-HasmStamp([string]$Text) {
  if ([string]::IsNullOrEmpty($Text) -or -not [regex]::IsMatch($Text, '\A[0-9]{8}T[0-9]{6}Z\z')) { return $null }
  $d = [datetime]::MinValue
  $ok = [datetime]::TryParseExact($Text, "yyyyMMdd'T'HHmmss'Z'", [System.Globalization.CultureInfo]::InvariantCulture, ([System.Globalization.DateTimeStyles]::AssumeUniversal -bor [System.Globalization.DateTimeStyles]::AdjustToUniversal), [ref]$d)
  if ($ok) { return $d }
  return $null
}

# The only keys hasm-env.json may contain. Unknown keys are refused (never ignored).
$script:HasmEnvKeys = @('schemaVersion', 'createdUtc', 'updatedUtc', 'packageRoot', 'workDir', 'apiUrl', 'pgHost', 'pgPort', 'pgLoopbackNoTls', 'pgAdminUser', 'pgRoleAdminUser', 'systemDatabaseName', 'runtimeRole', 'adminLogin', 'keyId', 'companyIds', 'trustCa', 'caSubject', 'caThumbprint', 'previousCaThumbprints', 'certNotAfterUtc', 'setupComplete', 'serviceAccount')
$script:HasmEnvRequired = @('schemaVersion', 'packageRoot', 'workDir', 'apiUrl', 'pgHost', 'pgPort', 'systemDatabaseName', 'runtimeRole', 'keyId')
# Names that may contain a forbidden word but are plain identifiers (a role NAME is not a secret).
$script:HasmEnvKeyAllow = @('runtimeRole')

# True when a key name looks like it could hold a secret (denylist of the design, B.3).
function Test-HasmEnvKeyForbidden([string]$Key) {
  if ([string]::IsNullOrEmpty($Key)) { return $true }
  if ($script:HasmEnvKeyAllow -contains $Key) { return $false }
  return [regex]::IsMatch($Key, 'password|passwd|secret|token|private|cred|connectionstring|seed', ([System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::CultureInvariant))
}
# True when a string VALUE looks like an embedded secret ('Password=...', 'pwd=...').
function Test-HasmEnvValueForbidden([string]$Value) {
  if ([string]::IsNullOrEmpty($Value)) { return $false }
  return [regex]::IsMatch($Value, '(password|passwd|pwd)\s*=', ([System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::CultureInvariant))
}

# Validates ONE value of hasm-env.json. Returns $null when valid, otherwise an error text.
function Get-HasmEnvValueError([string]$Key, $Value) {
  if ($null -eq $Value) { return "'$Key' must not be null" }
  $isStr = $Value -is [string]
  $isInt = ($Value -is [int] -or $Value -is [long])
  $isBool = $Value -is [bool]
  $isArr = $Value -is [System.Array]
  switch ($Key) {
    'schemaVersion' { if (-not ($isInt -and [int]$Value -eq 1)) { return "'schemaVersion' must be 1" } }
    { $_ -in @('createdUtc', 'updatedUtc', 'certNotAfterUtc') } { if (-not ($isStr -and $null -ne (ConvertFrom-HasmStamp $Value))) { return "'$Key' must be a compact UTC stamp like 20261206T101500Z" } }
    { $_ -in @('packageRoot', 'workDir') } { if (-not ($isStr -and [regex]::IsMatch($Value, '\A[^\x00-\x1f"%<>|*?]{1,260}\z'))) { return "'$Key' must be a plain path (no quotes, percent signs or wildcard characters)" } }
    'apiUrl' { if (-not ($isStr -and (Test-HttpsOrigin $Value))) { return "'apiUrl' must be an https://host[:port] origin" } }
    'pgHost' { if (-not ($isStr -and [regex]::IsMatch($Value, '\A[A-Za-z0-9.:\[\]-]{1,253}\z'))) { return "'pgHost' is not a plain host name" } }
    'pgPort' { if (-not ($isInt -and [long]$Value -ge 1 -and [long]$Value -le 65535)) { return "'pgPort' must be 1-65535" } }
    { $_ -in @('pgLoopbackNoTls', 'trustCa', 'setupComplete') } { if (-not $isBool) { return "'$Key' must be true or false" } }
    { $_ -in @('pgAdminUser', 'pgRoleAdminUser') } { if (-not ($isStr -and [regex]::IsMatch($Value, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z'))) { return "'$Key' is not a plain role name" } }
    { $_ -in @('systemDatabaseName', 'runtimeRole') } { if (-not ($isStr -and (Test-SafeIdentifier $Value))) { return "'$Key' must match [a-z][a-z0-9_]{2,39}" } }
    'adminLogin' { if (-not ($isStr -and (Test-LoginName $Value))) { return "'adminLogin' must match [a-z][a-z0-9._-]{2,31}" } }
    'keyId' { if (-not ($isStr -and (Test-KeyId $Value))) { return "'keyId' must match [A-Za-z0-9-]{1,32}" } }
    'serviceAccount' { if (-not ($isStr -and ($Value -eq '' -or (Test-AccountName $Value)))) { return "'serviceAccount' must be a plain Windows account name or empty" } }
    'caSubject' { if (-not ($isStr -and $Value -ceq 'CN=HASM test CA')) { return "'caSubject' must be exactly 'CN=HASM test CA'" } }
    'caThumbprint' { if (-not ($isStr -and ($Value -eq '' -or [regex]::IsMatch($Value, '\A[0-9A-Fa-f]{40}\z')))) { return "'caThumbprint' must be 40 hexadecimal characters or empty" } }
    'companyIds' {
      if (-not $isArr -or @($Value).Count -gt 3) { return "'companyIds' must be a list of at most 3 GUIDs" }
      foreach ($e in @($Value)) { if (-not ($e -is [string] -and [regex]::IsMatch($e, '\A[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\z'))) { return "'companyIds' holds a value that is not a lower-case GUID" } }
    }
    'previousCaThumbprints' {
      if (-not $isArr -or @($Value).Count -gt 20) { return "'previousCaThumbprints' must be a list of at most 20 thumbprints" }
      foreach ($e in @($Value)) { if (-not ($e -is [string] -and [regex]::IsMatch($e, '\A[0-9A-Fa-f]{40}\z'))) { return "'previousCaThumbprints' holds a value that is not a 40-character thumbprint" } }
    }
    default { return "unknown key '$Key'" }
  }
  return $null
}

# Parses and validates the text of hasm-env.json (a convenience cache, never an authority: every value is re-validated).
# Returns @{ Ok; Message; Values } where Values maps key -> typed value. Fails closed on unknown keys, forbidden key names, secret-looking values, wrong types and size over 64 KB.
function Read-HasmEnvJson([string]$Json) {
  $fail = { param($m) @{ Ok = $false; Message = $m; Values = @{} } }
  if ([string]::IsNullOrWhiteSpace($Json)) { return (& $fail 'hasm-env.json is empty') }
  if ($Json.Length -gt 65536) { return (& $fail 'hasm-env.json is larger than 64 KB') }
  try { $obj = ConvertFrom-Json -InputObject $Json } catch { return (& $fail 'hasm-env.json is not valid JSON') }
  if ($null -eq $obj -or $obj -is [System.Array] -or $obj -isnot [System.Management.Automation.PSCustomObject]) { return (& $fail 'hasm-env.json must hold one JSON object') }
  $values = @{}
  foreach ($p in $obj.PSObject.Properties) {
    if (Test-HasmEnvKeyForbidden $p.Name) { return (& $fail "hasm-env.json holds a forbidden key name '$($p.Name)'; no secret may be stored there") }
    if ($script:HasmEnvKeys -cnotcontains $p.Name) { return (& $fail "hasm-env.json holds the unknown key '$($p.Name)'") }
    if ($p.Value -is [string] -and (Test-HasmEnvValueForbidden $p.Value)) { return (& $fail "hasm-env.json value of '$($p.Name)' looks like an embedded secret") }
    $err = Get-HasmEnvValueError $p.Name $p.Value
    if ($err) { return (& $fail "hasm-env.json: $err") }
    $values[$p.Name] = $p.Value
  }
  foreach ($k in $script:HasmEnvRequired) { if (-not $values.ContainsKey($k)) { return (& $fail "hasm-env.json lacks the required key '$k'") } }
  if ($values.ContainsKey('pgLoopbackNoTls') -and $values['pgLoopbackNoTls'] -and -not (Test-LoopbackHost ([string]$values['pgHost']))) { return (& $fail "hasm-env.json: pgLoopbackNoTls is only valid for a loopback pgHost") }
  return @{ Ok = $true; Message = ''; Values = $values }
}

# Serializes a record (hashtable key -> value) to the text of hasm-env.json. THROWS when a key is unknown or forbidden, a value is invalid or looks like a secret (write guard).
function ConvertTo-HasmEnvJson([hashtable]$Record) {
  $o = [ordered]@{}
  foreach ($k in $Record.Keys) {
    if (Test-HasmEnvKeyForbidden $k) { throw "hasm-env: refusing to store the forbidden key '$k'" }
    if ($script:HasmEnvKeys -cnotcontains $k) { throw "hasm-env: refusing to store the unknown key '$k'" }
    $v = $Record[$k]
    if ($k -in @('companyIds', 'previousCaThumbprints')) { $v = [string[]]@($v) }
    if ($v -is [string] -and (Test-HasmEnvValueForbidden $v)) { throw "hasm-env: the value of '$k' looks like an embedded secret" }
    $err = Get-HasmEnvValueError $k $v
    if ($err) { throw "hasm-env: $err" }
  }
  foreach ($k in $script:HasmEnvKeys) {
    if (-not $Record.ContainsKey($k)) { continue }
    $v = $Record[$k]
    if ($k -in @('companyIds', 'previousCaThumbprints')) { $v = [string[]]@($v) }
    $o[$k] = $v
  }
  return (ConvertTo-Json -InputObject $o -Depth 4)
}

# Maps a script parameter name to the hasm-env.json key that persists it.
$script:HasmEnvParamMap = [ordered]@{ PackageRoot = 'packageRoot'; PgHost = 'pgHost'; PgPort = 'pgPort'; PgAdminUser = 'pgAdminUser'; PgRoleAdminUser = 'pgRoleAdminUser'; SystemDatabaseName = 'systemDatabaseName'; RuntimeRole = 'runtimeRole'; AdminLogin = 'adminLogin'; KeyId = 'keyId'; ApiUrl = 'apiUrl'; PgLoopbackNoTls = 'pgLoopbackNoTls'; ServiceAccount = 'serviceAccount' }

# Combines the stored values with the command-line parameters the operator typed explicitly ($Bound: parameter name -> value, ONLY explicitly bound ones).
# An explicit value that conflicts with the file is REFUSED (never silently preferred). Returns @{ Values (parameter name -> effective value, only where known); Conflicts (messages) }.
function Merge-HasmEnvWithParameters([hashtable]$File, [hashtable]$Bound) {
  $values = @{}; $conflicts = New-Object System.Collections.Generic.List[string]
  foreach ($pname in $script:HasmEnvParamMap.Keys) {
    $key = $script:HasmEnvParamMap[$pname]
    $hasFile = $File.ContainsKey($key); $hasBound = $Bound.ContainsKey($pname)
    if ($hasBound -and $hasFile) {
      $a = $File[$key]; $b = $Bound[$pname]
      if ($a -is [bool] -or $b -is [bool]) { $same = ([bool]$a -eq [bool]$b) }
      elseif ($a -is [int] -or $a -is [long]) { $same = ([long]$a -eq [long]$b) }
      else { $same = (([string]$a).TrimEnd('\', '/') -ieq ([string]$b).TrimEnd('\', '/')) }
      if (-not $same) { $conflicts.Add("-$pname '$b' conflicts with the installed value '$a' recorded in hasm-env.json; omit the parameter (the stored value is used) or do not mix installations"); continue }
      $values[$pname] = $File[$key]
    }
    elseif ($hasBound) { $values[$pname] = $Bound[$pname] }
    elseif ($hasFile) { $values[$pname] = $File[$key] }
  }
  return @{ Values = $values; Conflicts = @($conflicts) }
}

# Volatile state of the running API (<WorkDir>\runtime.json; api.pid stays for compatibility). Returns the JSON text.
function ConvertTo-HasmRuntimeJson([int]$ProcessId, [object]$StartUtc, [datetime]$StartedUtc, [string]$ApiUrl) {
  $o = [ordered]@{ pid = $ProcessId; processStartUtc = $(if ($null -ne $StartUtc) { ConvertTo-HasmStamp ([datetime]$StartUtc) } else { '' }); startedUtc = (ConvertTo-HasmStamp $StartedUtc); apiUrl = $ApiUrl }
  return (ConvertTo-Json -InputObject $o -Depth 2)
}
# Reads runtime.json text, or (legacy) the bare api.pid text. Returns @{ Pid; StartUtc ($null when unknown) } or $null when neither holds a valid process id.
function ConvertFrom-HasmRuntimeRecord([string]$Json, [string]$PidText) {
  if (-not [string]::IsNullOrWhiteSpace($Json) -and $Json.Length -le 4096) {
    try {
      $o = ConvertFrom-Json -InputObject $Json
      $p = $o.pid
      if (($p -is [int] -or $p -is [long]) -and [long]$p -ge 1 -and [long]$p -le 4194304) {
        $start = $null; if ($o.PSObject.Properties.Name -contains 'processStartUtc' -and $o.processStartUtc -is [string]) { $start = ConvertFrom-HasmStamp $o.processStartUtc }
        return @{ Pid = [int]$p; StartUtc = $start }
      }
    } catch { }
  }
  if (-not [string]::IsNullOrWhiteSpace($PidText) -and [regex]::IsMatch($PidText.Trim(), '\A[0-9]{1,7}\z')) { $n = [int]$PidText.Trim(); if ($n -ge 1) { return @{ Pid = $n; StartUtc = $null } } }
  return $null
}

# Decides whether a recorded process id still designates OUR API (defeats PID reuse). $Process: @{ Name; StartTimeUtc } or $null when no such process. Returns @{ Match; Reason; Unverifiable }.
# Strict: a name alone is never enough. When the recorded start time or the live start time is unknown the process is NOT accepted (Unverifiable = $true), so -Stop never ends a process on the strength of a name.
function Test-RecordedApiProcess([hashtable]$Record, [object]$Process) {
  if ($null -eq $Record) { return @{ Match = $false; Reason = 'no record'; Unverifiable = $false } }
  if ($null -eq $Process) { return @{ Match = $false; Reason = 'process not running'; Unverifiable = $false } }
  $name = [string]$Process.Name
  if ($name -notmatch '\A(?i)Hasm\.Api(\.exe)?\z') { return @{ Match = $false; Reason = "pid $($Record.Pid) is now '$name', not Hasm.Api (the id was reused)"; Unverifiable = $false } }
  if ($null -eq $Record.StartUtc -or $null -eq $Process.StartTimeUtc) {
    return @{ Match = $false; Reason = "pid $($Record.Pid) is a Hasm.Api process but its start time cannot be compared with the record (legacy api.pid or an unreadable start time), so it is not treated as the recorded one. If you are sure it is the right process, end it by hand: Stop-Process -Id $($Record.Pid)"; Unverifiable = $true }
  }
  $diff = [math]::Abs((([datetime]$Record.StartUtc) - ([datetime]$Process.StartTimeUtc)).TotalSeconds)
  if ($diff -gt 5) { return @{ Match = $false; Reason = "pid $($Record.Pid) is a Hasm.Api that started at a different time than the recorded one (the id was reused)"; Unverifiable = $false } }
  return @{ Match = $true; Reason = 'recorded API process is running'; Unverifiable = $false }
}

# Judges a certificate lifetime. Returns @{ State ('Valid'|'ExpiringSoon'|'Expired'); Message }; the date is shown in UTC with an invariant format.
function Get-CertificateExpiryVerdict([datetime]$NotAfterUtc, [datetime]$NowUtc, [string]$What = 'test certificate') {
  $na = $NotAfterUtc.ToUniversalTime(); $now = $NowUtc.ToUniversalTime()
  $when = $na.ToString('yyyy-MM-dd HH:mm', [System.Globalization.CultureInfo]::InvariantCulture) + ' UTC'
  if ($now -ge $na) { return @{ State = 'Expired'; Message = "the $What expired on $when. Run this script with -RenewCertificate (databases, keys and data are not touched)." } }
  if (($na - $now).TotalHours -lt 24) { return @{ State = 'ExpiringSoon'; Message = "the $What expires on $when (in less than 24 hours); renew it with -RenewCertificate." } }
  return @{ State = 'Valid'; Message = "the $What works until $when." }
}
# NotAfter (UTC) of a PEM/DER certificate file; $Loader (path -> [datetime] NotAfter) is injectable; the default uses X509Certificate2. Returns $null when the file cannot be read.
function Get-CertNotAfterUtc([string]$Path, [scriptblock]$Loader = $null) {
  try {
    if ($null -ne $Loader) { return ([datetime](& $Loader $Path)).ToUniversalTime() }
    $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $Path
    try { return $c.NotAfter.ToUniversalTime() } finally { $c.Dispose() }
  } catch { return $null }
}

# True when host:port accepts a TCP connection. $Probe (host, port -> bool) is injectable.
function Test-TcpEndpoint([string]$HostName, [int]$Port, [scriptblock]$Probe = $null, [int]$TimeoutMs = 2000) {
  if ($null -ne $Probe) { return [bool](& $Probe $HostName $Port) }
  $c = New-Object System.Net.Sockets.TcpClient
  try { $iar = $c.BeginConnect($HostName, $Port, $null, $null); if ($iar.AsyncWaitHandle.WaitOne($TimeoutMs) -and $c.Connected) { return $true }; return $false } catch { return $false } finally { $c.Close() }
}
function Get-PostgresUnreachableMessage([string]$HostName, [int]$Port) {
  return "PostgreSQL is not reachable on ${HostName}:$Port. Start the test PostgreSQL first (a server started with pg_ctl does not return after a reboot: pg_ctl start -D <your data folder>; a Windows service needs Start-Service <service name> in an Administrator window), then run this command again. Nothing was started or changed."
}

# What to do before starting the API. $Recorded: from ConvertFrom-HasmRuntimeRecord or $null; $Process as in Test-RecordedApiProcess; $PortBusy: something listens on the API port.
# Returns @{ Action ('Start'|'AlreadyRunning'|'PortBusy'); Message }. An already running API is never overwritten or restarted by a start.
function Get-ApiStartDecision([object]$Recorded, [object]$Process, [bool]$PortBusy, [int]$ApiPort) {
  $extra = ''
  if ($null -ne $Recorded) {
    $m = Test-RecordedApiProcess $Recorded $Process
    if ($m.Match) { return @{ Action = 'AlreadyRunning'; Message = "the API is already running (process id $($Recorded.Pid)); nothing was started and the recorded process id was left unchanged. Stop it first with -Stop to restart it." } }
    if ($m.Unverifiable) { $extra = " Note: $($m.Reason)" }
  }
  if ($PortBusy) { return @{ Action = 'PortBusy'; Message = "port $ApiPort is in use by a process this tool could not verify as the HASM API of this installation. Close that program or use another -ApiUrl port; nothing was started.$extra" } }
  return @{ Action = 'Start'; Message = '' }
}

# Plain-language reason for a failed health probe: curl exit code (60/35/58/59/83 certificate or TLS, 7 refused, 28 timeout, 6 name, 0 + http status). Never includes response bodies other than the known 'database_unavailable' code.
function Get-HealthFailureHint([int]$CurlExit, [int]$HttpStatus, [string]$Body, [string]$CertState = '') {
  if ($CertState -eq 'Expired') { return 'the test certificate has expired; run this script with -RenewCertificate.' }
  if ($CurlExit -eq 0) {
    if ($HttpStatus -eq 503 -and $Body -match 'database_unavailable') { return 'the API answers but PostgreSQL is not accepting its connections (503 database_unavailable): check that the test PostgreSQL is running on the recorded host and port.' }
    if ($HttpStatus -eq 200) { return 'the API answered 200 but the body did not report status healthy.' }
    return "the API answered HTTP $HttpStatus instead of 200."
  }
  switch ($CurlExit) {
    { $_ -in @(35, 58, 59, 60, 83, 77) } { return "the TLS certificate was not accepted (curl exit $CurlExit): the test certificate may be expired or does not match the CA file; run with -Status, then -RenewCertificate if it has expired." }
    7 { return 'connection refused (curl exit 7): the API is not listening yet or has stopped; read the API logs in the work folder.' }
    28 { return 'the API did not answer in time (curl exit 28).' }
    6 { return 'the host name could not be resolved (curl exit 6).' }
    default { return "curl failed with exit code $CurlExit." }
  }
}


# ---- PKG-WIN-03 review fixes (PR 562): trust-store removal, reparse points, package manifest.

# First path segment (the path itself or a parent, below the drive root) that is a reparse point (symlink or junction), or $null. $GetAttributes (path -> [int] file attributes, or $null when it does not exist) is injectable.
function Get-ReparseSegment([string]$Path, [scriptblock]$GetAttributes) {
  if ([string]::IsNullOrEmpty($Path)) { return $null }
  $cur = $Path.TrimEnd('\', '/')
  $guard = 0
  while ($cur.Length -gt 0 -and $guard -lt 64) {
    $guard++
    $isRoot = [regex]::IsMatch($cur, '\A[A-Za-z]:\z') -or $cur -eq '' -or $cur -eq '/'
    if ($isRoot) { break }
    $attr = & $GetAttributes $cur
    if ($null -ne $attr -and ((([int]$attr) -band 0x400) -ne 0)) { return $cur }
    $m = [regex]::Match($cur, '\A(?<parent>.*)[\\/][^\\/]+\z')
    if (-not $m.Success) { break }
    $cur = $m.Groups['parent'].Value
  }
  return $null
}

# SHA-256 recorded in a manifest.sha256 (lines '<64 hex>  <relative path>', as written by publish-backend.sh) for a relative path ('backend/Hasm.Api.exe'), or $null.
function Get-ManifestHashFor([string[]]$Lines, [string]$RelativePath) {
  $want = ($RelativePath -replace '\\', '/').TrimStart('.', '/').ToLowerInvariant()
  foreach ($l in @($Lines)) {
    $m = [regex]::Match([string]$l, '\A(?<h>[0-9a-fA-F]{64})[ ]{1,2}\*?(?<f>.+?)\s*\z')
    if (-not $m.Success) { continue }
    $f = ($m.Groups['f'].Value -replace '\\', '/')
    if ($f.StartsWith('./')) { $f = $f.Substring(2) }
    if ($f.ToLowerInvariant() -eq $want) { return $m.Groups['h'].Value.ToLowerInvariant() }
  }
  return $null
}

# May a certificate in the trust store be removed as "this tool's old CA"? Requires the 40-hex thumbprint AND the exact subject. $GetCert (thumbprint -> @{ Subject; Thumbprint } or $null) is injectable.
# Returns @{ Action ('Remove'|'Absent'|'Skip'); Message }. Anything that is not exactly the recorded test CA is skipped, never removed.
function Get-CaRemovalDecision([string]$Thumbprint, [string]$ExpectedSubject, [scriptblock]$GetCert) {
  if ([string]::IsNullOrEmpty($Thumbprint) -or -not [regex]::IsMatch($Thumbprint, '\A[0-9A-Fa-f]{40}\z')) { return @{ Action = 'Skip'; Message = 'the recorded thumbprint is not a 40-character hexadecimal value; nothing was removed' } }
  $c = & $GetCert $Thumbprint
  if ($null -eq $c) { return @{ Action = 'Absent'; Message = "no certificate with thumbprint $Thumbprint is in the store" } }
  if (([string]$c.Thumbprint) -ine $Thumbprint) { return @{ Action = 'Skip'; Message = "the store entry for $Thumbprint does not report that thumbprint; nothing was removed" } }
  if (([string]$c.Subject) -cne $ExpectedSubject) { return @{ Action = 'Skip'; Message = "the certificate $Thumbprint in the store has the subject '$($c.Subject)', not '$ExpectedSubject'; it is not this tool's CA and was NOT removed" } }
  return @{ Action = 'Remove'; Message = "removing the previous test CA $Thumbprint" }
}

# After a renewal: which old CA thumbprints may still be trusted (they must stay recorded so a later renewal can remove them). $StillPresent (thumbprint -> bool) is injectable.
function Get-StillTrustedThumbprints([string[]]$Candidates, [string]$NewThumbprint, [scriptblock]$StillPresent) {
  $out = New-Object System.Collections.Generic.List[string]
  foreach ($t in @($Candidates)) {
    if ([string]::IsNullOrEmpty($t) -or $t -ieq $NewThumbprint) { continue }
    if ($out -contains $t.ToUpperInvariant()) { continue }
    if (& $StillPresent $t) { $out.Add($t.ToUpperInvariant()) }
  }
  return @($out | Select-Object -Last 20)
}

# What a leftover tls.old means at the start of a renewal. $TlsExists / $OldExists: folders present; $TlsState: Get-CertificateExpiryVerdict State of the current tls folder or 'Unreadable'.
# Returns 'None' | 'RestoreOld' (tls missing: an interrupted swap) | 'DeleteOld' (the current tls is usable: tls.old is a leftover) | 'Manual' (both exist and tls is not usable).
function Get-LeftoverTlsAction([bool]$TlsExists, [bool]$OldExists, [string]$TlsState) {
  if (-not $OldExists) { return 'None' }
  if (-not $TlsExists) { return 'RestoreOld' }
  if ($TlsState -eq 'Valid' -or $TlsState -eq 'ExpiringSoon') { return 'DeleteOld' }
  return 'Manual'
}
