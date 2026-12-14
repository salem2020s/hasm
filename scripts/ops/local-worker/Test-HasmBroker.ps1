<#
.SYNOPSIS
  One-command automated validation of the broker on Windows: powershell -NoProfile -ExecutionPolicy Bypass -File Test-HasmBroker.ps1
  Runs the end-to-end harness (local bare repositories as a fake origin, real git bundles). No network, no credential, no real remote touched.
  Prints BROKER VALIDATION PASS or FAIL and exits 0/1; the output file is a record for Cloud.
#>
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
foreach ($t in 'git','node') { if (-not (Get-Command $t -ErrorAction SilentlyContinue)) { Write-Host "FAIL: $t not found"; exit 1 } }
$out = Join-Path $env:TEMP ('hasm-broker-validation-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.txt')
$log = & node --test (Join-Path $here 'broker-core.test.js') (Join-Path $here 'broker-e2e.test.js') (Join-Path $here 'broker-single.test.js') (Join-Path $here 'broker-launcher.test.js') 2>&1
$code = $LASTEXITCODE
$log | Out-File -FilePath $out -Encoding UTF8
$log | Select-String -Pattern '^(not )?ok |^# (tests|pass|fail)'
('git ' + (& git --version) + '; node ' + (& node --version) + '; os ' + [Environment]::OSVersion.VersionString) | Add-Content $out
if ($code -eq 0) { Write-Host ('BROKER VALIDATION PASS (log: ' + $out + ')'); exit 0 } else { Write-Host ('BROKER VALIDATION FAIL (log: ' + $out + ')'); exit 1 }
