# Locates the NSIS installer built by Tauri, gives it the labelled name, writes the SHA-256 checksum file and the manifest. Records the Authenticode status (expected: NotSigned).
param([Parameter(Mandatory)][string]$OutputDir)
$ErrorActionPreference = 'Stop'
$bundle = Join-Path $PSScriptRoot '../../src/desktop/src-tauri/target/release/bundle/nsis'
$setup = @(Get-ChildItem -Path $bundle -Filter '*-setup.exe' -File)
if ($setup.Count -ne 1) { throw "expected exactly one NSIS installer in $bundle, found $($setup.Count)" }
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$name = "$($env:HASM_PREVIEW_ARTIFACT)_x64-setup.exe"
$dest = Join-Path $OutputDir $name
Copy-Item $setup[0].FullName $dest
# Guard: a private key or certificate must never end up in the package.
$bytes = [System.IO.File]::ReadAllBytes($dest)
$text = [System.Text.Encoding]::ASCII.GetString($bytes)
if ($text -match 'BEGIN (RSA |EC |OPENSSH |ENCRYPTED )?PRIVATE KEY') { throw 'the installer contains private key material' }
$hash = (Get-FileHash -Algorithm SHA256 $dest).Hash.ToLowerInvariant()
"$hash *$name" | Out-File -FilePath "$dest.sha256" -Encoding ascii
$sig = Get-AuthenticodeSignature $dest
@{
  label       = 'UNSIGNED INTERNAL TEST BUILD - technical preview, not Phase 4.5, not for production'
  version     = $env:HASM_PREVIEW_VERSION
  commit      = $env:HASM_PREVIEW_COMMIT
  builtFromSha = $env:HASM_PREVIEW_BUILT_SHA
  eventName   = $env:GITHUB_EVENT_NAME
  run         = "$($env:GITHUB_RUN_ID)/$($env:GITHUB_RUN_NUMBER)"
  installer   = $name
  sha256      = $hash
  sizeBytes   = (Get-Item $dest).Length
  authenticode = [string]$sig.Status
  apiBaseUrl  = $(if ($env:HASM_PREVIEW_API_BASE_URL) { $env:HASM_PREVIEW_API_BASE_URL } else { 'built-in default https://localhost:7241' })
} | ConvertTo-Json | Out-File -FilePath (Join-Path $OutputDir 'manifest.json') -Encoding utf8
if ($sig.Status -ne 'NotSigned') { throw "the preview installer must be unsigned, Authenticode status is $($sig.Status)" }
Write-Host "installer $name sha256 $hash (Authenticode: $($sig.Status))"
