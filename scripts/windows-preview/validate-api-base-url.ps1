# Validator of the optional api_base_url input of .github/workflows/desktop-package.yml (dot-sourced by prepare-build.ps1 and test-validators.ps1).
# Accepts exactly one https origin: lower/upper case host labels of letters, digits and inner hyphens separated by dots, an optional port 1-65535 without leading zero.
# Rejects: other schemes or an upper-case scheme, userinfo, path, query, fragment, whitespace and any newline (anchored with \A and \z, case-sensitive match), empty labels, trailing dot, host over 253 characters.
function Test-ApiBaseUrl {
  param([AllowNull()][AllowEmptyString()][string]$Value)
  if ([string]::IsNullOrEmpty($Value) -or $Value.Length -gt 262) { return $false }
  $label = '[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?'
  if (-not ($Value -cmatch "\Ahttps://(?<host>$label(?:\.$label)*)(?::(?<port>[1-9][0-9]{0,4}))?\z")) { return $false }
  if ($Matches['host'].Length -gt 253) { return $false }
  if ($Matches['port'] -and [int]$Matches['port'] -gt 65535) { return $false }
  return $true
}
