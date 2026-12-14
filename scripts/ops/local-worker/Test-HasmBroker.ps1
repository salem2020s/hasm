<#
.SYNOPSIS
  One-command automated validation of the broker on Windows: powershell -NoProfile -ExecutionPolicy Bypass -File Test-HasmBroker.ps1
  Runs the end-to-end harness (local bare repositories as a fake origin, real git bundles). No network, no credential, no real remote touched.
  Windows PowerShell 5.1 compatible. Output: tool versions, a symlink-capability line, every failing test (name and message), a summary line
  "SUMMARY tests N pass N fail N skipped N cancelled N" and finally BROKER VALIDATION PASS only when the node exit code is 0, tests > 0, fail = 0 and cancelled = 0
  (otherwise BROKER VALIDATION FAIL and exit 1). The full TAP log is kept as a record for Cloud.
#>
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
foreach ($t in 'git','node') { if (-not (Get-Command $t -ErrorAction SilentlyContinue)) { Write-Host "FAIL: $t not found"; exit 1 } }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.txt')
$stdout = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.stdout.tap')
$stderr = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.stderr.txt')
$gitVer = (& git --version); $nodeVer = (& node --version); $osVer = [Environment]::OSVersion.VersionString
Write-Host ('git ' + $gitVer + '; node ' + $nodeVer + '; os ' + $osVer + '; powershell ' + $PSVersionTable.PSVersion.ToString())

# Symlink capability (two broker tests create symlinks; Windows needs Developer Mode or an elevated shell). Reported, never silently skipped.
$symOk = $false
$symDir = Join-Path $env:TEMP ('hasm-symlink-probe-' + $stamp)
try { New-Item -ItemType Directory -Path $symDir | Out-Null; Set-Content -Path (Join-Path $symDir 't') -Value 'x'; New-Item -ItemType SymbolicLink -Path (Join-Path $symDir 'l') -Target (Join-Path $symDir 't') -ErrorAction Stop | Out-Null; $symOk = $true } catch { $symOk = $false } finally { Remove-Item -LiteralPath $symDir -Recurse -Force -ErrorAction SilentlyContinue }
if ($symOk) { Write-Host 'symlink capability: yes' } else { Write-Host 'symlink capability: NO (enable Windows Developer Mode or run elevated; the symlink tests will FAIL, they are never skipped)' }

# node output goes to files (no PowerShell stderr wrapping, UTF-8 as written by node); the reporter is TAP so the counts and failures can be parsed
$files = @('broker-core.test.js','broker-e2e.test.js','broker-single.test.js','broker-launcher.test.js','broker-testenv.test.js') | ForEach-Object { '"' + (Join-Path $here $_) + '"' }
$argList = '--test --test-reporter=tap ' + ($files -join ' ')
$p = Start-Process -FilePath 'node' -ArgumentList $argList -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$code = $p.ExitCode
$lines = @(); if (Test-Path -LiteralPath $stdout) { $lines = @(Get-Content -LiteralPath $stdout -Encoding UTF8) }
$errLines = @(); if (Test-Path -LiteralPath $stderr) { $errLines = @(Get-Content -LiteralPath $stderr -Encoding UTF8) }
($lines + $errLines) | Out-File -FilePath $out -Encoding UTF8
('git ' + $gitVer + '; node ' + $nodeVer + '; os ' + $osVer) | Add-Content $out

# counts: the TAP summary ("# tests 23"); the pattern also accepts the spec reporter's "i tests 23" form (U+2139)
$n = @{ tests = -1; pass = -1; fail = -1; skipped = -1; cancelled = -1 }
foreach ($l in $lines) { if ($l -match '^\s*(?:#|\u2139)\s*(tests|pass|fail|skipped|cancelled)\s+(\d+)\s*$') { $n[$Matches[1]] = [int]$Matches[2] } }

# every failure: name and message (TAP: "not ok N - name" followed by a YAML block with message/error lines)
$failures = 0
for ($i = 0; $i -lt $lines.Count; $i++) {
  if ($lines[$i] -match '^(\s*)not ok \d+ - (.*)$') {
    $failures++
    Write-Host ('FAILED: ' + $Matches[2].Trim())
    $j = $i + 1
    while ($j -lt $lines.Count -and $lines[$j] -notmatch '^\s*(not )?ok \d+ - ' -and $j -lt $i + 40) {
      if ($lines[$j] -match '^\s*(error|message|code|failureType):\s*(.*)$') { Write-Host ('    ' + $Matches[1] + ': ' + $Matches[2]) }
      elseif ($lines[$j] -match 'Error|fatal|expected|actual|cannot|ENOENT|EPERM') { Write-Host ('      ' + $lines[$j].Trim()) }
      $j++
    }
  }
}
if ($errLines.Count -gt 0) { Write-Host ('node stderr (first 15 lines): ' + (($errLines | Select-Object -First 15) -join ' | ')) }
Write-Host ('SUMMARY tests ' + $n.tests + ' pass ' + $n.pass + ' fail ' + $n.fail + ' skipped ' + $n.skipped + ' cancelled ' + $n.cancelled + ' (node exit code ' + $code + ', not-ok lines ' + $failures + ')')
Remove-Item -LiteralPath $stdout, $stderr -Force -ErrorAction SilentlyContinue

# PASS only when everything is consistent: exit code 0, counts parsed, at least one test, no failure, no cancelled test
if ($code -eq 0 -and $n.tests -gt 0 -and $n.fail -eq 0 -and $n.cancelled -le 0 -and $failures -eq 0) { Write-Host ('BROKER VALIDATION PASS (log: ' + $out + ')'); exit 0 }
Write-Host ('BROKER VALIDATION FAIL (log: ' + $out + ')'); exit 1
