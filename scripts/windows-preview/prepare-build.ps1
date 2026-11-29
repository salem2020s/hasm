# Derives the internal preview version and writes the Tauri configuration override for this build. Used only by .github/workflows/desktop-package.yml.
# The committed tauri.conf.json is not modified; the override (--config) changes only: productName, version, description texts and, when an api base URL is given, the CSP connect-src.
param(
  [string]$ApiBaseUrl = "",
  [Parameter(Mandatory)][int]$RunNumber,
  [Parameter(Mandatory)][string]$Sha,
  [string]$HeadSha = ""
)
$ErrorActionPreference = 'Stop'
$conf = Get-Content -Raw (Join-Path $PSScriptRoot '../../src/desktop/src-tauri/tauri.conf.json') | ConvertFrom-Json
$base = [string]$conf.version
if ($base -notmatch '^\d+\.\d+\.\d+$') { throw "unexpected base version '$base'" }
# $Sha is github.sha: on pull_request events the synthetic merge commit. The identity of the build is the PR head commit when there is one (passed through env, never interpolated into the command).
if (-not $HeadSha) { $HeadSha = $Sha }
foreach ($x in $Sha, $HeadSha) { if ($x -cnotmatch '\A[0-9a-f]{40}\z') { throw "unexpected commit id '$x'" } }
$short = $HeadSha.Substring(0, 7)
$version = "$base-internal.$RunNumber"
$csp = [string]$conf.app.security.csp
. (Join-Path $PSScriptRoot 'validate-api-base-url.ps1')
if ($ApiBaseUrl) {
  # an https origin only: no credentials, path, query or fragment; the same value feeds the frontend build (VITE_API_BASE_URL) and the CSP of the shell
  if (-not (Test-ApiBaseUrl $ApiBaseUrl)) { throw "api_base_url must be an https origin such as https://hasm-test.example:7241 (case-sensitive https, port 1-65535, no credentials, path, query, fragment or whitespace)" }
  if (-not $csp.Contains('https://localhost:7241')) { throw 'the committed CSP no longer contains https://localhost:7241; the api base URL override would be a silent no-op' }
  $csp = $csp.Replace('https://localhost:7241', $ApiBaseUrl)
  if (-not $csp.Contains($ApiBaseUrl)) { throw 'the CSP override did not take effect' }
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
@("HASM_PREVIEW_VERSION=$version", "HASM_PREVIEW_SHORT_SHA=$short", "HASM_PREVIEW_ARTIFACT=$artifact", "HASM_PREVIEW_COMMIT=$HeadSha", "HASM_PREVIEW_BUILT_SHA=$Sha") | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
if ($env:GITHUB_OUTPUT) { "artifact=$artifact" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8 }
Write-Host "commit (PR head or push) $HeadSha, built tree commit $Sha"
Write-Host "version $version, artifact $artifact, api base url: $(if ($ApiBaseUrl) { $ApiBaseUrl } else { '(built-in default)' })"
