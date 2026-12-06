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

# PKG-WIN-02: elevation guard (F-411).
Expect 'elev: normal token proceeds' (Get-ElevationDecision $false $false $false).Proceed $true
Expect 'elev: elevated refused' (Get-ElevationDecision $true $false $false).Proceed $false
Expect 'elev: refusal level' (Get-ElevationDecision $true $false $false).Level 'FAIL'
Expect 'elev: refusal says normal PowerShell' ((Get-ElevationDecision $true $false $false).Message -match 'NORMAL') $true
Expect 'elev: switch proceeds with WARN' (Get-ElevationDecision $true $true $false).Level 'WARN'
Expect 'elev: hosted CI proceeds with WARN' (Get-ElevationDecision $true $false $true).Proceed $true
Expect 'elev: Test-Elevated returns a boolean' ((Test-Elevated) -is [bool]) $true

# Tool resolution (F-412).
$exists = { param($f) @('C:\pg\bin\psql.exe', 'D:\x\openssl.exe') -contains $f }
$noCmd = { param($n) $null }
$cmd = { param($n) if ($n -eq 'psql') { 'C:\onpath\psql.exe' } else { $null } }
Expect 'tool: explicit found' (Resolve-HasmTool 'openssl' 'D:\x\openssl.exe' @() $exists $noCmd).Source 'parameter'
Expect 'tool: explicit missing' (Resolve-HasmTool 'openssl' 'D:\nope\openssl.exe' @() $exists $noCmd).Found $false
Expect 'tool: PATH wins over folders' (Resolve-HasmTool 'psql' 'psql.exe' @('C:\pg\bin') $exists $cmd).Path 'C:\onpath\psql.exe'
Expect 'tool: install folder' (Resolve-HasmTool 'psql' 'psql.exe' @('C:\other', 'C:\pg\bin') $exists $noCmd).Path 'C:\pg\bin\psql.exe'
Expect 'tool: not found message names parameter' ((Resolve-HasmTool 'openssl' 'openssl.exe' @('C:\none') $exists $noCmd).Message -match '-OpenSslPath') $true
Expect 'tool: not found' (Resolve-HasmTool 'openssl' 'openssl.exe' @() $exists $noCmd).Found $false

# psql version parse.
Expect 'ver 16.4' (ConvertFrom-PsqlVersion 'psql (PostgreSQL) 16.4') 16
Expect 'ver 18.1 debian' (ConvertFrom-PsqlVersion 'psql (PostgreSQL) 18.1 (Debian 18.1-1)') 18
Expect 'ver garbage' (ConvertFrom-PsqlVersion 'nope') $null
Expect 'ver null' (ConvertFrom-PsqlVersion $null) $null

# Port probe (injected).
Expect 'port in use' (Test-PortInUse 7241 { param($p) $p -eq 7241 }) $true
Expect 'port free' (Test-PortInUse 7242 { param($p) $p -eq 7241 }) $false

# Role privilege verdicts name the account.
Expect 'priv createdb ok' (Test-PgRolePrivilegeOutput 'a' "t|f|f`n" 'createdb').Ok $true
Expect 'priv createdb missing' (Test-PgRolePrivilegeOutput 'a' 'f|t|f' 'createdb').Ok $false
Expect 'priv message names account' ((Test-PgRolePrivilegeOutput 'acct1' 'f|t|f' 'createdb').Message -match "'acct1'") $true
Expect 'priv createrole ok' (Test-PgRolePrivilegeOutput 'a' 'f|t|f' 'createrole').Ok $true
Expect 'priv superuser ok' (Test-PgRolePrivilegeOutput 'a' 'f|f|t' 'createrole').Ok $true
Expect 'priv unreadable' (Test-PgRolePrivilegeOutput 'a' 'garbage' 'createdb').Ok $false
Expect 'priv empty' (Test-PgRolePrivilegeOutput 'a' '' 'createdb').Ok $false

# Mark of the Web and advice (no machine-wide advice).
Expect 'motw zone 3' (Test-HasMarkOfTheWeb 'f' { param($f) "[ZoneTransfer]`r`nZoneId=3`r`n" }) $true
Expect 'motw zone 2' (Test-HasMarkOfTheWeb 'f' { param($f) "[ZoneTransfer]`nZoneId=2" }) $false
Expect 'motw none' (Test-HasMarkOfTheWeb 'f' { param($f) $null }) $false
foreach ($k in 'MarkOfTheWeb', 'ExecutionPolicy') { $a = Get-TrustBlockAdvice $k 'x'; Expect "advice $k present" ($a.Length -gt 20) $true; Expect "advice $k no machine scope" ($a -match 'LocalMachine|disable' -and $a -notmatch 'Do not disable') $false }
Expect 'advice process scope' ((Get-TrustBlockAdvice 'ExecutionPolicy' 'x') -match '-Scope Process') $true

# Preflight aggregation with injected providers.
$P = @{ IsElevated = $false; HostedCi = $false; FileExists = $exists; CommandLookup = $cmd; ReadStream = { param($f) $null }; PortInUse = { param($p) $false } }
$In = @{ AllowElevatedApi = $false; PsqlPath = 'psql.exe'; OpenSslPath = 'openssl.exe'; PostgresBinDirs = @('C:\pg\bin'); OpenSslDirs = @(); PgRootCertPath = ''; ApiPort = 7241; PackageExes = @('C:\p\Hasm.Api.exe') }
$f = Get-HasmPreflightFindings $In $P
Expect 'pf: missing openssl fails' (@($f | Where-Object { $_.Name -eq 'openssl' -and $_.Status -eq 'FAIL' }).Count) 1
Expect 'pf: psql passes' (@($f | Where-Object { $_.Name -eq 'psql' -and $_.Status -eq 'PASS' }).Count) 1
Expect 'pf: curl missing fails' (@($f | Where-Object { $_.Name -eq 'curl' -and $_.Status -eq 'FAIL' }).Count) 1
Expect 'pf: no elevation fail' (@($f | Where-Object { $_.Name -eq 'elevation' -and $_.Status -eq 'PASS' }).Count) 1
$P2 = $P.Clone(); $P2.IsElevated = $true; $P2.PortInUse = { param($p) $true }; $P2.ReadStream = { param($f) 'ZoneId=3' }; $P2.CommandLookup = { param($n) "C:\x\$n.exe" }
$f2 = Get-HasmPreflightFindings $In $P2
Expect 'pf: elevated fails' (@($f2 | Where-Object { $_.Name -eq 'elevation' -and $_.Status -eq 'FAIL' }).Count) 1
Expect 'pf: port busy fails' (@($f2 | Where-Object { $_.Name -eq 'api-port' -and $_.Status -eq 'FAIL' }).Count) 1
Expect 'pf: motw warns' (@($f2 | Where-Object { $_.Name -eq 'mark-of-the-web' -and $_.Status -eq 'WARN' }).Count) 1
$P3 = $P2.Clone(); $P3.IsElevated = $false; $P3.PortInUse = { param($p) $false }; $P3.ReadStream = { param($f) $null }
Expect 'pf: all pass has no FAIL' (@((Get-HasmPreflightFindings $In $P3) | Where-Object { $_.Status -eq 'FAIL' }).Count) 0
Expect 'pf: elevated + switch warns, not fails' (@((Get-HasmPreflightFindings (@{ AllowElevatedApi = $true; PsqlPath = 'psql.exe'; OpenSslPath = 'openssl.exe'; PostgresBinDirs = @(); OpenSslDirs = @(); PgRootCertPath = ''; ApiPort = 7241; PackageExes = @() }) $P2) | Where-Object { $_.Name -eq 'elevation' -and $_.Status -eq 'WARN' }).Count) 1

# Fail-closed elevation check, Postgres bin discovery (real wildcard shape: folders named by version under PostgreSQL\).
Expect 'elev: throwing check on Windows is elevated' (Test-Elevated { throw 'x' } $true) $true
Expect 'elev: throwing check off Windows is not elevated' (Test-Elevated { throw 'x' } $false) $false
Expect 'elev: injected true' (Test-Elevated { $true } $false) $true
$bins = @(Get-HasmPostgresBinDirs 'C:\Program Files' { param($r) @('9.6', '16', '18', '17') })
Expect 'pgbin count' $bins.Count 4
Expect 'pgbin newest first' $bins[0] 'C:\Program Files\PostgreSQL\18\bin'
Expect 'pgbin oldest last' $bins[3] 'C:\Program Files\PostgreSQL\9.6\bin'
$bins2 = @(Get-HasmPostgresBinDirs 'C:\Program Files' { param($r) @('pgAdmin 4', '16', '16.2', '9.6', 'v17', '18') })
Expect 'pgbin mixed order' ($bins2 -join '|') ('C:\Program Files\PostgreSQL\18\bin|C:\Program Files\PostgreSQL\v17\bin|C:\Program Files\PostgreSQL\16.2\bin|C:\Program Files\PostgreSQL\16\bin|C:\Program Files\PostgreSQL\9.6\bin|C:\Program Files\PostgreSQL\pgAdmin 4\bin')
Expect 'pgbin none' (@(Get-HasmPostgresBinDirs 'C:\Program Files' { param($r) @() }).Count) 0
Expect 'pgbin non-numeric tolerated' (@(Get-HasmPostgresBinDirs 'C:\Program Files' { param($r) @('pgAdmin') }).Count) 1
# Single-account setup needs BOTH attributes from one account.
Expect 'single acct createdb only fails createrole' (Test-PgRolePrivilegeOutput 'one' 't|f|f' 'createrole').Ok $false
Expect 'single acct both attributes' (((Test-PgRolePrivilegeOutput 'one' 't|t|f' 'createdb').Ok) -and ((Test-PgRolePrivilegeOutput 'one' 't|t|f' 'createrole').Ok)) $true

if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host "[FAIL] $_" }; throw "setup helpers: $($bad.Count) wrong verdict(s)" }
Write-Host '[PASS] setup helpers: all verdicts as expected'
