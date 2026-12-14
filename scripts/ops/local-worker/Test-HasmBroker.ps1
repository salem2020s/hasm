<#
.SYNOPSIS
  One-command automated validation of the broker on Windows: powershell -NoProfile -ExecutionPolicy Bypass -File Test-HasmBroker.ps1
  Runs the end-to-end harness (local bare repositories as a fake origin, real git bundles). No network, no credential, no real remote touched.
  Windows PowerShell 5.1 compatible. Output: tool versions, a symlink-capability line, every failing test (name and message), a summary line
  "SUMMARY tests N pass N fail N skipped N cancelled N" and finally BROKER VALIDATION PASS only when all six counts parsed, tests = expected, pass = tests, fail = skipped = cancelled = todo = 0, node exit code 0 and no not-ok line
  (otherwise REASON lines, BROKER VALIDATION FAIL and exit 1). The two real-symlink tests need Windows Developer Mode or an elevated shell. The full TAP log is kept as a record for Cloud.
#>
param([int]$ExpectedTests = 0)
$ErrorActionPreference = 'Stop'
# EXPECTED_TESTS must equal EXPECTED_TESTS in validate-broker.sh (a node test enforces it); -ExpectedTests overrides it
if ($ExpectedTests -le 0) { $ExpectedTests = 96 }
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
foreach ($t in 'git','node') { if (-not (Get-Command $t -ErrorAction SilentlyContinue)) { Write-Host "FAIL: $t not found"; exit 1 } }
$nodeExe = (Get-Command node).Source
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.txt')
$stdout = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.stdout.tap')
$stderr = Join-Path $env:TEMP ('hasm-broker-validation-' + $stamp + '.stderr.txt')
$gitVer = (& git --version); $nodeVer = (& node --version); $osVer = [Environment]::OSVersion.VersionString
Write-Host ('git ' + $gitVer + '; node ' + $nodeVer + '; os ' + $osVer + '; powershell ' + $PSVersionTable.PSVersion.ToString())

# Symlink capability (two broker tests create symlinks; Windows needs Developer Mode or an elevated shell). Reported, never silently skipped.
$symOk = $false
$symDir = Join-Path $env:TEMP ('hasm-symlink-probe-' + $stamp)
$symJs = Join-Path $symDir 'probe.js'
try {
  New-Item -ItemType Directory -Path $symDir | Out-Null
  Set-Content -Path (Join-Path $symDir 't') -Value 'x'
  Set-Content -Path $symJs -Value "try { require('fs').symlinkSync('t', process.argv[2] + '/l'); process.exit(0); } catch (e) { process.exit(1); }"
  & $nodeExe $symJs $symDir
  if ($LASTEXITCODE -eq 0) { $symOk = $true }
} catch { $symOk = $false } finally { Remove-Item -LiteralPath $symDir -Recurse -Force -ErrorAction SilentlyContinue }
if ($symOk) { Write-Host 'symlink capability: yes' } else { Write-Host 'symlink capability: NO (enable Windows Developer Mode or run elevated; the 2 real-symlink tests will FAIL with that hint, they are never skipped)' }

# node output goes to files (no PowerShell stderr wrapping, UTF-8 as written by node); the reporter is TAP so the counts and failures can be parsed
$files = @('broker-core.test.js','broker-e2e.test.js','broker-single.test.js','broker-launcher.test.js','broker-testenv.test.js','broker-fs.test.js') | ForEach-Object { '"' + (Join-Path $here $_) + '"' }
$argList = '--test --test-reporter=tap ' + ($files -join ' ')
$p = Start-Process -FilePath $nodeExe -ArgumentList $argList -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$code = $p.ExitCode
$lines = @(); if (Test-Path -LiteralPath $stdout) { $lines = @(Get-Content -LiteralPath $stdout -Encoding UTF8) }
$errLines = @(); if (Test-Path -LiteralPath $stderr) { $errLines = @(Get-Content -LiteralPath $stderr -Encoding UTF8) }
($lines + $errLines) | Out-File -FilePath $out -Encoding UTF8
('git ' + $gitVer + '; node ' + $nodeVer + '; os ' + $osVer) | Add-Content $out

# counts: the TAP summary ("# tests 23"); the pattern also accepts the spec reporter's "i tests 23" form (U+2139)
$n = @{}
foreach ($l in $lines) { if ($l -match '^\s*(?:#|\u2139)\s*(tests|pass|fail|skipped|cancelled|todo)\s+(\d+)\s*$') { $n[$Matches[1]] = [int]$Matches[2] } }

# every failure: name and message (TAP: "not ok N - name" followed by a YAML block with message/error lines)
$failures = 0
for ($i = 0; $i -lt $lines.Count; $i++) {
  if ($lines[$i] -match '^(\s*)not ok \d+ - (.*)$') {
    $failures++
    Write-Host ('FAILED: ' + $Matches[2].Trim())
    $j = $i + 1
    while ($j -lt $lines.Count -and $lines[$j] -notmatch '^\s*(not )?ok \d+ - ' -and $j -lt $i + 40) {
      if ($lines[$j] -match '^\s*(error|message|code|failureType):\s*(.*)$') { Write-Host ('    ' + $Matches[1] + ': ' + $Matches[2]) }
      elseif ($lines[$j] -match 'Error|fatal|expected|actual|cannot|ENOENT|EPERM|reason') { Write-Host ('      ' + $lines[$j].Trim()) }
      $j++
    }
  }
}
if ($errLines.Count -gt 0) { Write-Host ('node stderr (first 15 lines): ' + (($errLines | Select-Object -First 15) -join ' | ')) }
function CountOf($k) { if ($n.ContainsKey($k)) { return $n[$k] } else { return $null } }
$reasons = @()
foreach ($k in 'tests','pass','fail','skipped','cancelled','todo') { if (-not $n.ContainsKey($k)) { $reasons += ('count "' + $k + '" was not parsed from the TAP summary') } }
Write-Host ('SUMMARY tests ' + (CountOf 'tests') + ' pass ' + (CountOf 'pass') + ' fail ' + (CountOf 'fail') + ' skipped ' + (CountOf 'skipped') + ' cancelled ' + (CountOf 'cancelled') + ' todo ' + (CountOf 'todo') + ' (expected tests ' + $ExpectedTests + ', node exit code ' + $code + ', not-ok lines ' + $failures + ')')
Remove-Item -LiteralPath $stdout, $stderr -Force -ErrorAction SilentlyContinue

# PASS only when everything is consistent; every violated condition is listed
if ($code -ne 0) { $reasons += ('node exit code ' + $code) }
if ($n.ContainsKey('tests') -and $n['tests'] -ne $ExpectedTests) { $reasons += ('tests ' + $n['tests'] + ' != expected ' + $ExpectedTests) }
if ($n.ContainsKey('tests') -and $n.ContainsKey('pass') -and $n['pass'] -ne $n['tests']) { $reasons += ('pass ' + $n['pass'] + ' != tests ' + $n['tests']) }
foreach ($k in 'fail','skipped','cancelled','todo') { if ($n.ContainsKey($k) -and $n[$k] -ne 0) { $reasons += ($k + ' = ' + $n[$k] + ' (must be 0)') } }
if ($failures -ne 0) { $reasons += ('' + $failures + ' not ok line(s)') }
if ($reasons.Count -eq 0) { Write-Host ('BROKER VALIDATION PASS (log: ' + $out + ')'); exit 0 }
foreach ($r in $reasons) { Write-Host ('REASON: ' + $r) }
Write-Host ('BROKER VALIDATION FAIL (log: ' + $out + ')'); exit 1
