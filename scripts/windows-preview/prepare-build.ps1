# Derives the internal preview version and writes the Tauri configuration override for this build. Used only by .github/workflows/desktop-package.yml.
# The committed tauri.conf.json is not modified; the override (--config) changes only: productName, version, description texts and, when an api base URL is given, the CSP connect-src.
param(
  [string]$ApiBaseUrl = "",
  [Parameter(Mandatory)][int]$RunNumber,
  [Parameter(Mandatory)][string]$Sha
)
$ErrorActionPreference = 'Stop'
$conf = Get-Content -Raw (Join-Path $PSScriptRoot '../../src/desktop/src-tauri/tauri.conf.json') | ConvertFrom-Json
$base = [string]$conf.version
if ($base -notmatch '^\d+\.\d+\.\d+$') { throw "unexpected base version '$base'" }
$short = $Sha.Substring(0, 7)
$version = "$base-internal.$RunNumber"
$csp = [string]$conf.app.security.csp
if ($ApiBaseUrl) {
  # an https origin only: no credentials, path, query or fragment; the same value feeds the frontend build (VITE_API_BASE_URL) and the CSP of the shell
  if ($ApiBaseUrl -notmatch '^https://[A-Za-z0-9.-]+(:\d{1,5})?$') { throw "api_base_url must be an https origin such as https://hasm-test.example:7241 (no credentials, path or query)" }
  $csp = [regex]::Replace($csp, 'https://localhost:7241', [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $ApiBaseUrl })
  "HASM_PREVIEW_API_BASE_URL=$ApiBaseUrl" | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
}
$override = [ordered]@{
  productName = 'HASM Preview'
  version     = $version
  app         = [ordered]@{ security = [ordered]@{ csp = $csp } }
  bundle      = [ordered]@{
    shortDescription = 'HASM desktop preview - UNSIGNED INTERNAL TEST BUILD'
    longDescription  = 'UNSIGNED INTERNAL TEST BUILD of the HASM desktop app. Technical preview for internal testing only; not a release, not for production.'
  }
}
$override | ConvertTo-Json -Depth 6 | Out-File -FilePath (Join-Path $env:RUNNER_TEMP 'tauri-preview.json') -Encoding utf8
$artifact = "HASM-Preview-UNSIGNED-INTERNAL-TEST-BUILD_$($version)_$short"
@("HASM_PREVIEW_VERSION=$version", "HASM_PREVIEW_SHORT_SHA=$short", "HASM_PREVIEW_ARTIFACT=$artifact") | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
Write-Host "version $version, artifact $artifact, api base url: $(if ($ApiBaseUrl) { $ApiBaseUrl } else { '(built-in default)' })"
