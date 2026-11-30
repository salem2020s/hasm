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
