# Unit-style tests of validate-api-base-url.ps1; run as a step of .github/workflows/desktop-package.yml before the build. Fails (non-zero) on any wrong verdict.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'validate-api-base-url.ps1')
$accept = @('https://localhost:7241', 'https://hasm-test.example', 'https://hasm-test.example:1', 'https://a.b-c.example:65535', 'https://10.0.0.5:443', 'https://H.Example')
$reject = @(
  '', 'http://hasm-test.example', 'HTTPS://hasm-test.example', 'Https://hasm-test.example', 'ftp://hasm-test.example', 'hasm-test.example', '//hasm-test.example',
  "https://hasm-test.example`n", "https://hasm-test.example`r`n", "`nhttps://hasm-test.example", "https://hasm-test.example`nhttps://evil.example", ' https://hasm-test.example', 'https://hasm-test.example ', 'https://has m.example',
  'https://user@hasm-test.example', 'https://user:pw@hasm-test.example', 'https://hasm-test.example/', 'https://hasm-test.example/path', 'https://hasm-test.example?q=1', 'https://hasm-test.example#f',
  'https://hasm-test.example:0', 'https://hasm-test.example:65536', 'https://hasm-test.example:99999', 'https://hasm-test.example:007', 'https://hasm-test.example:', 'https://hasm-test.example:80a', 'https://hasm-test.example:123456',
  'https://', 'https://..', 'https://-', 'https://-a.example', 'https://a-.example', 'https://a..example', 'https://hasm-test.example.', 'https://*.example', 'https://[::1]:7241', "https://hasm-test.example;x", "https://hasm-test.example'",
  ('https://' + ('a' * 64) + '.example'), ('https://' + (('a' * 60 + '.') * 5) + 'example')
)
$bad = @()
foreach ($v in $accept) { if (-not (Test-ApiBaseUrl $v)) { $bad += "should ACCEPT: [$v]" } }
foreach ($v in $reject) { if (Test-ApiBaseUrl $v) { $bad += "should REJECT: [$($v -replace "`r",'\r' -replace "`n",'\n')]" } }
if (Test-ApiBaseUrl $null) { $bad += 'should REJECT: $null' }
if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host "[FAIL] $_" }; throw "api_base_url validator: $($bad.Count) wrong verdict(s)" }
Write-Host "[PASS] api_base_url validator: $($accept.Count) accepted and $($reject.Count + 1) rejected inputs gave the expected verdict"
