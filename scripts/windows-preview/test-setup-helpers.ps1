# Unit-style tests of setup-helpers.ps1 (Pester-free, like test-validators.ps1). Fails (non-zero) on any wrong verdict.
# Run: pwsh -NoProfile -File scripts/windows-preview/test-setup-helpers.ps1   (also works with Windows PowerShell 5.1)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'setup-helpers.ps1')
$bad = New-Object System.Collections.Generic.List[string]
function Expect([string]$name, $actual, $expected) { if ($actual -ne $expected) { $bad.Add("$name : expected [$expected] got [$actual]") } }

# Port guard: 5432 refused unless explicitly allowed; range checked.
Expect 'port 5433' (Test-PgPortAllowed 5433 $false) $true
Expect 'port 5432 refused' (Test-PgPortAllowed 5432 $false) $false
Expect 'port 5432 allowed with override' (Test-PgPortAllowed 5432 $true) $true
Expect 'port 0' (Test-PgPortAllowed 0 $true) $false
Expect 'port 65536' (Test-PgPortAllowed 65536 $true) $false
Expect 'port 65535' (Test-PgPortAllowed 65535 $false) $true

# Loopback host.
foreach ($h in @('localhost', '127.0.0.1', '::1')) { Expect "loopback $h" (Test-LoopbackHost $h) $true }
foreach ($h in @('', 'LOCALHOST', 'db.example', '10.0.0.5', '127.0.0.2', 'localhost.evil.example', $null)) { Expect "not loopback [$h]" (Test-LoopbackHost $h) $false }

# Login names.
foreach ($v in @('testadmin', 'a.b', 'abc', 'a1_b-c.d')) { Expect "login ok $v" (Test-LoginName $v) $true }
foreach ($v in @('', 'ab', 'Admin', '1abc', 'a b', "abc`n", "abc`r`n", "`nabc", 'a;b', "a'b", ('a' * 33), $null)) { Expect "login bad [$($v -replace "`n",'\n' -replace "`r",'\r')]" (Test-LoginName $v) $false }

# Identifiers (role / database names used in SQL).
foreach ($v in @('hasm_test_rt', 'abc', 'a1_2')) { Expect "ident ok $v" (Test-SafeIdentifier $v) $true }
foreach ($v in @('', 'ab', 'Hasm', 'a-b', 'a b', "a'b", 'a;drop', "abc`n", '1abc', ('a' * 41), $null)) { Expect "ident bad [$($v -replace "`n",'\n')]" (Test-SafeIdentifier $v) $false }

# Key ids.
foreach ($v in @('test-1', 'A', ('a' * 32))) { Expect "keyid ok $v" (Test-KeyId $v) $true }
foreach ($v in @('', 'a b', 'a/b', '..', "a`n", ('a' * 33), $null)) { Expect "keyid bad [$($v -replace "`n",'\n')]" (Test-KeyId $v) $false }

# HTTPS origin.
foreach ($v in @('https://localhost:7241', 'https://hasm-test.example', 'https://a.b-c.example:65535', 'https://10.0.0.5:443')) { Expect "origin ok $v" (Test-HttpsOrigin $v) $true }
foreach ($v in @('', 'http://localhost:7241', 'https://localhost:0', 'https://localhost:65536', 'https://localhost:007', 'https://u@localhost', 'https://localhost/', 'https://localhost?x=1', "https://localhost`n", ' https://localhost', 'https://', 'https://-a.example', $null)) { Expect "origin bad [$($v -replace "`n",'\n')]" (Test-HttpsOrigin $v) $false }

# Random secrets: length, alphabet, uniqueness, minimum length refused.
$s1 = New-RandomSecret 40; $s2 = New-RandomSecret 40
Expect 'secret length' $s1.Length 40
Expect 'secret alphabet' ([regex]::IsMatch($s1, '\A[A-Za-z0-9]+\z')) $true
Expect 'secrets differ' ($s1 -ceq $s2) $false
Expect 'secret default length' (New-RandomSecret).Length 40
$threw = $false; try { New-RandomSecret 8 | Out-Null } catch { $threw = $true }
Expect 'secret below 16 refused' $threw $true

# Administrator password shape.
foreach ($v in @('Correct-Horse-42x', 'abcdEFGH12345678', 'lowercase-and-1234-sym')) { Expect "pw ok $v" (Test-AdminPasswordShape $v) $true }
foreach ($v in @('', 'short1A!', 'alllowercaseletters', 'ALLUPPERCASELETTERS', '12345678901234567', 'has space Aa1!xxxxxxx', ('Aa1' + ('x' * 130)), $null)) { Expect "pw bad [$v]" (Test-AdminPasswordShape $v) $false }

# Company id parsing.
Expect 'guid parsed' (Get-CompanyIdFromOutput "Company registered: 0F8FAD5B-D9CB-469F-A165-70867728950E`n") '0f8fad5b-d9cb-469f-a165-70867728950e'
Expect 'no guid' (Get-CompanyIdFromOutput 'nothing here') $null
Expect 'null text' (Get-CompanyIdFromOutput $null) $null

# Forbidden API environment names.
foreach ($v in @('HASM_BOOTSTRAP_ADMIN_PASSWORD', 'Hasm__Database__AdminUsername', 'Hasm__Database__AdminPassword', 'Hasm__Database__RoleAdminPassword', 'PGPASSWORD', 'PGUSER', 'HASM_SETUP_PG_ADMIN_PASSWORD')) { Expect "forbidden $v" (Test-ForbiddenApiEnvName $v) $true }
foreach ($v in @('Hasm__Database__Password', 'Hasm__Database__Username', 'Hasm__Audit__KeyDirectory', 'PATH', 'Kestrel__Endpoints__Https__Url', 'Cors__AllowedOrigins__0')) { Expect "allowed $v" (Test-ForbiddenApiEnvName $v) $false }

# QA-01: broad groups and service account names.
foreach ($v in @('S-1-1-0', 'S-1-5-11', 'S-1-5-32-545', 'S-1-5-32-546')) { Expect "broad sid $v" (Test-BroadSid $v) $true }
foreach ($v in @('S-1-5-18', 'S-1-5-32-544', 'S-1-5-21-1-2-3-1001', '', $null)) { Expect "not broad sid [$v]" (Test-BroadSid $v) $false }
foreach ($v in @('svc-hasm', 'HASMHOST\svc.hasm', 'NT SERVICE$', 'NT SERVICE\HasmApi', 'NT SERVICE\hasm-api.1')) { Expect "account ok $v" (Test-AccountName $v) $true }
foreach ($v in @('', 'a:(F)', 'a,b', '*S-1-1-0', 'a(b)', "a`n", 'NT SERVICE\a:(F)', 'NT SERVICE\a,b', 'A\B\C', $null)) { Expect "account bad [$v]" (Test-AccountName $v) $false }

if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host "[FAIL] $_" }; throw "setup helpers: $($bad.Count) wrong verdict(s)" }
Write-Host '[PASS] setup helpers: all verdicts as expected'
