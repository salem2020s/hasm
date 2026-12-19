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


# ---- PKG-WIN-03 (F-413, F-414): stamps, hasm-env.json, merge, runtime record, process identity, expiry, start decision, health hints.
function New-Utc([int]$y, [int]$mo, [int]$d, [int]$h = 0, [int]$mi = 0, [int]$sec = 0) { return (New-Object DateTime $y, $mo, $d, $h, $mi, $sec, ([DateTimeKind]::Utc)) }
$t0 = New-Utc 2026 12 6 10 15 0
Expect 'stamp format' (ConvertTo-HasmStamp $t0) '20261206T101500Z'
Expect 'stamp round trip' ((ConvertFrom-HasmStamp '20261206T101500Z').ToString('o')) $t0.ToString('o')
Expect 'stamp round trip kind' ((ConvertFrom-HasmStamp '20261206T101500Z').Kind -eq [DateTimeKind]::Utc) $true
foreach ($v in @('', $null, '2026-12-06T10:15:00Z', '20261306T101500Z', '20261206T251500Z', '20261206T101500', '20261206 101500Z', "20261206T101500Z`n")) { Expect "stamp bad [$v]" ($null -eq (ConvertFrom-HasmStamp $v)) $true }

$goodRec = @{
  schemaVersion = 1; createdUtc = '20261206T101500Z'; updatedUtc = '20261206T111500Z'; packageRoot = 'C:\HasmTest\package'; workDir = 'C:\Users\u\AppData\Local\HasmTest'
  apiUrl = 'https://localhost:7241'; pgHost = 'localhost'; pgPort = 5433; pgLoopbackNoTls = $true; pgAdminUser = 'hasm_createdb'; pgRoleAdminUser = 'hasm_createrole'
  systemDatabaseName = 'hasm_test_system'; runtimeRole = 'hasm_test_runtime'; adminLogin = 'testadmin'; keyId = 'test-1'
  companyIds = @('0f8fad5b-d9cb-469f-a165-70867728950e'); trustCa = $true; caSubject = 'CN=HASM test CA'; caThumbprint = ('AB' * 20); previousCaThumbprints = @(('CD' * 20)); certNotAfterUtc = '20261213T101500Z'; setupComplete = $true
}
$json = ConvertTo-HasmEnvJson $goodRec
Expect 'env json no password word' ([regex]::IsMatch($json, 'password|secret|token', 'IgnoreCase')) $false
$rd = Read-HasmEnvJson $json
Expect 'env round trip ok' $rd.Ok $true
Expect 'env round trip port' $rd.Values['pgPort'] 5433
Expect 'env round trip bool' $rd.Values['pgLoopbackNoTls'] $true
Expect 'env round trip company count' (@($rd.Values['companyIds']).Count) 1
Expect 'env round trip company value' (@($rd.Values['companyIds'])[0]) '0f8fad5b-d9cb-469f-a165-70867728950e'
Expect 'env round trip path' $rd.Values['workDir'] 'C:\Users\u\AppData\Local\HasmTest'
Expect 'env round trip thumb list' (@($rd.Values['previousCaThumbprints']).Count) 1
$minimal = @{ schemaVersion = 1; packageRoot = 'C:\p'; workDir = 'C:\w'; apiUrl = 'https://localhost:7241'; pgHost = 'localhost'; pgPort = 5433; systemDatabaseName = 'hasm_test_system'; runtimeRole = 'hasm_test_runtime'; keyId = 'test-1'; companyIds = @() }
$rdMin = Read-HasmEnvJson (ConvertTo-HasmEnvJson $minimal)
Expect 'env minimal with empty company list ok' $rdMin.Ok $true
Expect 'env empty list stays empty' (@($rdMin.Values['companyIds']).Count) 0

# the write guard refuses secrets in BOTH directions (writing and reading)
foreach ($bk in @('password', 'adminPassword', 'runtimePasswordHash', 'secret', 'apiToken', 'privateKey', 'credFile', 'connectionString', 'totpSeed', 'Credential')) {
  Expect "forbidden key name $bk" (Test-HasmEnvKeyForbidden $bk) $true
  $threw = $false; try { $r2 = @{} + $minimal; $r2[$bk] = 'x'; [void](ConvertTo-HasmEnvJson $r2) } catch { $threw = $true }
  Expect "write refuses $bk" $threw $true
  $rj = Read-HasmEnvJson ('{"schemaVersion":1,"packageRoot":"C:\\p","workDir":"C:\\w","apiUrl":"https://localhost:7241","pgHost":"localhost","pgPort":5433,"systemDatabaseName":"hasm_test_system","runtimeRole":"hasm_test_runtime","keyId":"test-1","' + $bk + '":"x"}')
  Expect "read refuses $bk" $rj.Ok $false
}
Expect 'runtimeRole is an allowed name' (Test-HasmEnvKeyForbidden 'runtimeRole') $false
foreach ($ok in $script:HasmEnvKeys) { Expect "schema key not forbidden: $ok" (Test-HasmEnvKeyForbidden $ok) $false }
Expect 'value with embedded secret assignment 1' (Test-HasmEnvValueForbidden 'Host=x;Password=abc') $true
Expect 'value with embedded secret assignment 2' (Test-HasmEnvValueForbidden 'user pwd = abc') $true
Expect 'plain value allowed' (Test-HasmEnvValueForbidden 'C:\Users\secretary\HasmTest') $false
$threw = $false; try { $r3 = @{} + $minimal; $r3['packageRoot'] = 'C:\x;Password=abc'; [void](ConvertTo-HasmEnvJson $r3) } catch { $threw = $true }
Expect 'write refuses secret-looking value' $threw $true
$threw = $false; try { $r4 = @{} + $minimal; $r4['unknownKey'] = 'x'; [void](ConvertTo-HasmEnvJson $r4) } catch { $threw = $true }
Expect 'write refuses unknown key' $threw $true

# reading is fail-closed
$base = '"schemaVersion":1,"packageRoot":"C:\\p","workDir":"C:\\w","apiUrl":"https://localhost:7241","pgHost":"localhost","pgPort":5433,"systemDatabaseName":"hasm_test_system","runtimeRole":"hasm_test_runtime","keyId":"test-1"'
Expect 'base json ok' (Read-HasmEnvJson ('{' + $base + '}')).Ok $true
Expect 'unknown key refused' (Read-HasmEnvJson ('{' + $base + ',"extra":"x"}')).Ok $false
Expect 'wrong case key refused' (Read-HasmEnvJson ('{' + $base + ',"WorkDir":"C:\\w"}')).Ok $false
foreach ($bad2 in @('', '   ', 'not json', '[]', '"x"', '1', 'null', '{', '{"schemaVersion":1}', '{"schemaVersion":2,"packageRoot":"C:\\p","workDir":"C:\\w","apiUrl":"https://localhost:7241","pgHost":"localhost","pgPort":5433,"systemDatabaseName":"hasm_test_system","runtimeRole":"hasm_test_runtime","keyId":"test-1"}')) {
  Expect "env bad json [$bad2]" (Read-HasmEnvJson $bad2).Ok $false
}
$variants = @(
  @('port 0', '"pgPort":0'), @('port 70000', '"pgPort":70000'), @('port string', '"pgPort":"5433"'), @('apiUrl http', '"apiUrl":"http://localhost:7241"'), @('apiUrl path', '"apiUrl":"https://localhost:7241/x"'),
  @('keyId space', '"keyId":"a b"'), @('role upper', '"runtimeRole":"Hasm_Rt"'), @('db quote', '"systemDatabaseName":"a\"b"'), @('workDir percent', '"workDir":"C:\\%TEMP%"'), @('workDir wildcard', '"workDir":"C:\\w*"'),
  @('null value', '"keyId":null'), @('pgHost space', '"pgHost":"a b"'), @('stamp iso', '"createdUtc":"2026-12-06T10:15:00Z"'), @('company bad', '"companyIds":["nope"]'), @('company not list', '"companyIds":"0f8fad5b-d9cb-469f-a165-70867728950e"'),
  @('company too many', '"companyIds":["0f8fad5b-d9cb-469f-a165-70867728950e","0f8fad5b-d9cb-469f-a165-70867728950f","0f8fad5b-d9cb-469f-a165-70867728950a","0f8fad5b-d9cb-469f-a165-70867728950b"]'),
  @('thumb short', '"caThumbprint":"ABCD"'), @('subject other', '"caSubject":"CN=Other"'), @('bool string', '"trustCa":"true"'), @('adminLogin upper', '"adminLogin":"Admin"')
)
foreach ($v in $variants) {
  # replace an existing key of the base or append a new one (the duplicate key case would make the parse order-dependent, so remove the base key first)
  $k = [regex]::Match($v[1], '\A"([A-Za-z]+)"').Groups[1].Value
  $b2 = [regex]::Replace($base, ',?"' + $k + '":("[^"]*"|[0-9]+)', '')
  $b2 = $b2.TrimStart(',')
  Expect "env invalid value: $($v[0])" (Read-HasmEnvJson ('{' + $b2 + ',' + $v[1] + '}')).Ok $false
}
Expect 'loopback-no-tls with remote host refused' (Read-HasmEnvJson ('{' + ($base -replace '"pgHost":"localhost"', '"pgHost":"db.example"') + ',"pgLoopbackNoTls":true}')).Ok $false
Expect 'loopback-no-tls with loopback ok' (Read-HasmEnvJson ('{' + $base + ',"pgLoopbackNoTls":true}')).Ok $true
Expect 'file over 64 KB refused' (Read-HasmEnvJson ('{' + $base + ',"adminLogin":"' + ('a' * 70000) + '"}')).Ok $false

# precedence: explicit parameters that conflict with the file are refused, never silently preferred
$fileVals = @{ packageRoot = 'C:\HasmTest\package'; pgHost = 'localhost'; pgPort = 5433; pgLoopbackNoTls = $true; apiUrl = 'https://localhost:7241'; keyId = 'test-1'; systemDatabaseName = 'hasm_test_system'; runtimeRole = 'hasm_test_runtime' }
$m0 = Merge-HasmEnvWithParameters $fileVals @{}
Expect 'merge: file only, no conflict' $m0.Conflicts.Count 0
Expect 'merge: file value used' $m0.Values['PgPort'] 5433
Expect 'merge: file bool used' $m0.Values['PgLoopbackNoTls'] $true
Expect 'merge: no value for unstored param' ($m0.Values.ContainsKey('AdminLogin')) $false
$m1 = Merge-HasmEnvWithParameters $fileVals @{ PgPort = 5433; PackageRoot = 'c:\hasmtest\PACKAGE\'; PgLoopbackNoTls = $true; ApiUrl = 'HTTPS://LOCALHOST:7241' }
Expect 'merge: equal explicit values (case, trailing slash) accepted' $m1.Conflicts.Count 0
$m2 = Merge-HasmEnvWithParameters $fileVals @{ PgPort = 5432 }
Expect 'merge: port conflict refused' $m2.Conflicts.Count 1
$m3 = Merge-HasmEnvWithParameters $fileVals @{ PgLoopbackNoTls = $false }
Expect 'merge: bool conflict refused' $m3.Conflicts.Count 1
$m4 = Merge-HasmEnvWithParameters $fileVals @{ KeyId = 'other'; RuntimeRole = 'other_role'; ApiUrl = 'https://localhost:9999' }
Expect 'merge: three conflicts' $m4.Conflicts.Count 3
$m5 = Merge-HasmEnvWithParameters $fileVals @{ AdminLogin = 'someoneelse' }
Expect 'merge: explicit value for an unstored key is kept' $m5.Values['AdminLogin'] 'someoneelse'
Expect 'merge: explicit value for an unstored key is no conflict' $m5.Conflicts.Count 0

# runtime record (runtime.json / legacy api.pid)
$rtJson = ConvertTo-HasmRuntimeJson 4321 $t0 (New-Utc 2026 12 6 10 16 0) 'https://localhost:7241'
$rr = ConvertFrom-HasmRuntimeRecord $rtJson $null
Expect 'runtime pid' $rr.Pid 4321
Expect 'runtime start' ($rr.StartUtc.ToString('o')) $t0.ToString('o')
$rrNoStart = ConvertFrom-HasmRuntimeRecord (ConvertTo-HasmRuntimeJson 77 $null (New-Utc 2026 12 6 10 16 0) 'https://localhost:7241') $null
Expect 'runtime no start time' ($null -eq $rrNoStart.StartUtc) $true
Expect 'runtime json preferred over pid text' (ConvertFrom-HasmRuntimeRecord $rtJson '999').Pid 4321
Expect 'legacy pid text' (ConvertFrom-HasmRuntimeRecord $null "1234`r`n").Pid 1234
Expect 'legacy pid has no start time' ($null -eq (ConvertFrom-HasmRuntimeRecord $null '1234').StartUtc) $true
foreach ($v in @('', 'abc', '0', '-5', '12345678', '12 34', "12`n34")) { Expect "legacy pid bad [$($v -replace "`n",'\n')]" ($null -eq (ConvertFrom-HasmRuntimeRecord $null $v)) $true }
Expect 'broken runtime json falls back to pid text' (ConvertFrom-HasmRuntimeRecord '{broken' '55').Pid 55
Expect 'runtime json pid zero falls back' ($null -eq (ConvertFrom-HasmRuntimeRecord '{"pid":0}' $null)) $true

# process identity (defeats PID reuse); the process table is injected
$rec = @{ Pid = 4321; StartUtc = $t0 }
Expect 'proc match' (Test-RecordedApiProcess $rec @{ Name = 'Hasm.Api'; StartTimeUtc = $t0.AddSeconds(2) }).Match $true
Expect 'proc match with exe suffix and lower case' (Test-RecordedApiProcess $rec @{ Name = 'hasm.api.exe'; StartTimeUtc = $t0 }).Match $true
Expect 'proc other name refused' (Test-RecordedApiProcess $rec @{ Name = 'notepad'; StartTimeUtc = $t0 }).Match $false
Expect 'proc other name similar refused' (Test-RecordedApiProcess $rec @{ Name = 'Hasm.Api.Evil'; StartTimeUtc = $t0 }).Match $false
Expect 'proc reused pid (other start) refused' (Test-RecordedApiProcess $rec @{ Name = 'Hasm.Api'; StartTimeUtc = $t0.AddMinutes(5) }).Match $false
Expect 'proc not running' (Test-RecordedApiProcess $rec $null).Match $false
Expect 'proc no record' (Test-RecordedApiProcess $null @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 }).Match $false
Expect 'proc legacy record (no start time) is NOT matched by name alone' (Test-RecordedApiProcess @{ Pid = 5; StartUtc = $null } @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 }).Match $false
Expect 'proc legacy record is flagged unverifiable' (Test-RecordedApiProcess @{ Pid = 5; StartUtc = $null } @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 }).Unverifiable $true
Expect 'proc unverifiable reason gives the manual command' ((Test-RecordedApiProcess @{ Pid = 5; StartUtc = $null } @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 }).Reason -match 'Stop-Process -Id 5') $true
Expect 'proc unreadable live start time is NOT matched by name alone' (Test-RecordedApiProcess $rec @{ Name = 'Hasm.Api'; StartTimeUtc = $null }).Match $false
Expect 'proc unreadable live start time is unverifiable' (Test-RecordedApiProcess $rec @{ Name = 'Hasm.Api'; StartTimeUtc = $null }).Unverifiable $true
Expect 'proc other name is not flagged unverifiable' (Test-RecordedApiProcess $rec @{ Name = 'notepad'; StartTimeUtc = $t0 }).Unverifiable $false
Expect 'start: unverifiable record and busy port mentions the reason' ((Get-ApiStartDecision @{ Pid = 5; StartUtc = $null } @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 } $true 7241).Message -match 'cannot be compared') $true

# start decision: an already running API is never restarted or overwritten
$run = @{ Name = 'Hasm.Api'; StartTimeUtc = $t0 }
Expect 'start: free' (Get-ApiStartDecision $null $null $false 7241).Action 'Start'
Expect 'start: already running' (Get-ApiStartDecision $rec $run $true 7241).Action 'AlreadyRunning'
Expect 'start: already running message mentions -Stop' ((Get-ApiStartDecision $rec $run $true 7241).Message -match '-Stop') $true
Expect 'start: stale record, port free' (Get-ApiStartDecision $rec $null $false 7241).Action 'Start'
Expect 'start: stale record but port taken by a stranger' (Get-ApiStartDecision $rec $null $true 7241).Action 'PortBusy'
Expect 'start: reused pid + port busy' (Get-ApiStartDecision $rec @{ Name = 'chrome'; StartTimeUtc = $t0 } $true 7241).Action 'PortBusy'
Expect 'start: port busy without record' (Get-ApiStartDecision $null $null $true 7241).Action 'PortBusy'

# certificate expiry
$na = New-Utc 2026 12 13 10 15 0
$v1 = Get-CertificateExpiryVerdict $na (New-Utc 2026 12 6 10 15 0)
Expect 'expiry valid' $v1.State 'Valid'
Expect 'expiry valid text has date' ($v1.Message -match '2026-12-13 10:15 UTC') $true
Expect 'expiry soon' (Get-CertificateExpiryVerdict $na (New-Utc 2026 12 12 12 0 0)).State 'ExpiringSoon'
Expect 'expiry exactly 24h is still valid' (Get-CertificateExpiryVerdict $na (New-Utc 2026 12 12 10 15 0)).State 'Valid'
$v3 = Get-CertificateExpiryVerdict $na (New-Utc 2026 12 14 0 0 0)
Expect 'expiry expired' $v3.State 'Expired'
Expect 'expiry expired names the renew switch' ($v3.Message -match '-RenewCertificate') $true
Expect 'expiry at the second' (Get-CertificateExpiryVerdict $na $na).State 'Expired'
Expect 'expiry date is culture invariant' ((Get-CertificateExpiryVerdict $na (New-Utc 2026 12 14 0 0 0)).Message -match '2026-12-13') $true
Expect 'notafter via injected loader' ((Get-CertNotAfterUtc 'x' { param($p) New-Utc 2026 12 13 10 15 0 }).ToString('o')) $na.ToString('o')
Expect 'notafter loader throws -> null' ($null -eq (Get-CertNotAfterUtc 'x' { param($p) throw 'nope' })) $true
Expect 'notafter missing file -> null' ($null -eq (Get-CertNotAfterUtc (Join-Path $PSScriptRoot 'no-such-certificate.pem'))) $true
Expect 'notafter garbage file -> null' ($null -eq (Get-CertNotAfterUtc $PSCommandPath)) $true

# PostgreSQL reachability (provider injected) and its message
Expect 'tcp probe true' (Test-TcpEndpoint 'localhost' 5433 { param($h, $p) $h -eq 'localhost' -and $p -eq 5433 }) $true
Expect 'tcp probe false' (Test-TcpEndpoint 'localhost' 5434 { param($h, $p) $false }) $false
$pgMsg = Get-PostgresUnreachableMessage 'localhost' 5433
Expect 'pg message names host and port' ($pgMsg -match 'localhost:5433') $true
Expect 'pg message says nothing was started' ($pgMsg -match 'Nothing was started') $true
Expect 'tcp real closed port' (Test-TcpEndpoint '127.0.0.1' 1 $null 300) $false

# health failure hints
Expect 'hint expired' ((Get-HealthFailureHint 60 0 '' 'Expired') -match '-RenewCertificate') $true
Expect 'hint tls 60' ((Get-HealthFailureHint 60 0 '' '') -match 'certificate') $true
Expect 'hint tls 35' ((Get-HealthFailureHint 35 0 '' '') -match 'certificate') $true
Expect 'hint refused' ((Get-HealthFailureHint 7 0 '' '') -match 'refused') $true
Expect 'hint timeout' ((Get-HealthFailureHint 28 0 '' '') -match 'in time') $true
Expect 'hint 503 db' ((Get-HealthFailureHint 0 503 '{"status":"unhealthy","code":"database_unavailable"}' '') -match 'PostgreSQL') $true
Expect 'hint other http' ((Get-HealthFailureHint 0 500 '' '') -match 'HTTP 500') $true
Expect 'hint other exit' ((Get-HealthFailureHint 99 0 '' '') -match '99') $true
Expect 'hint never echoes the body' ((Get-HealthFailureHint 0 500 'SECRET-BODY-TEXT' '') -match 'SECRET') $false


# ---- PR 562 review fixes: trust-store removal by subject AND thumbprint, reparse points, manifest hash, leftovers, serviceAccount.
$thumbOld = ('AB' * 20); $thumbNew = ('CD' * 20)
$store = @{}
$store[$thumbOld] = @{ Subject = 'CN=HASM test CA'; Thumbprint = $thumbOld }
$store[('EF' * 20)] = @{ Subject = 'CN=Contoso Root CA'; Thumbprint = ('EF' * 20) }
$store[('12' * 20)] = @{ Subject = 'cn=hasm test ca'; Thumbprint = ('12' * 20) }
$store[('34' * 20)] = @{ Subject = 'CN=HASM test CA'; Thumbprint = ('99' * 20) }
$getC = { param($t) if ($store.ContainsKey($t)) { $store[$t] } else { $null } }
Expect 'removal: our CA is removed' (Get-CaRemovalDecision $thumbOld 'CN=HASM test CA' $getC).Action 'Remove'
Expect 'removal: foreign subject is skipped, never removed' (Get-CaRemovalDecision ('EF' * 20) 'CN=HASM test CA' $getC).Action 'Skip'
Expect 'removal: foreign subject message names the subject' ((Get-CaRemovalDecision ('EF' * 20) 'CN=HASM test CA' $getC).Message -match 'Contoso') $true
Expect 'removal: subject comparison is case sensitive' (Get-CaRemovalDecision ('12' * 20) 'CN=HASM test CA' $getC).Action 'Skip'
Expect 'removal: store entry reporting another thumbprint is skipped' (Get-CaRemovalDecision ('34' * 20) 'CN=HASM test CA' $getC).Action 'Skip'
Expect 'removal: absent entry' (Get-CaRemovalDecision ('77' * 20) 'CN=HASM test CA' $getC).Action 'Absent'
foreach ($bt in @('', 'xyz', ('AB' * 19), ('AB' * 21), ('GG' * 20), $null)) { Expect "removal: malformed thumbprint [$bt] skipped" (Get-CaRemovalDecision $bt 'CN=HASM test CA' $getC).Action 'Skip' }
Expect 'removal: lower-case thumbprint of our CA is accepted' (Get-CaRemovalDecision $thumbOld.ToLowerInvariant() 'CN=HASM test CA' { param($t) @{ Subject = 'CN=HASM test CA'; Thumbprint = $thumbOld } }).Action 'Remove'
$still = Get-StillTrustedThumbprints @($thumbOld, ('EF' * 20), '', $thumbNew, $thumbOld.ToLowerInvariant()) $thumbNew { param($t) (Get-CaRemovalDecision $t 'CN=HASM test CA' $getC).Action -eq 'Remove' }
Expect 'still trusted: only our still-present old CA is kept, once, upper case, new excluded' ($still -join ',') $thumbOld
Expect 'still trusted: nothing present' (@(Get-StillTrustedThumbprints @($thumbOld) $thumbNew { param($t) $false }).Count) 0

# reparse points: injected attributes (0x400 = ReparsePoint)
$attrs = @{ 'C:\Users\u\AppData\Local\HasmTest' = 16; 'C:\Users\u\AppData\Local' = 16; 'C:\Users\u\AppData' = 1040; 'C:\Users\u' = 16; 'C:\Users' = 16 }
Expect 'reparse: junction in a parent is found' (Get-ReparseSegment 'C:\Users\u\AppData\Local\HasmTest\hasm-env.json' { param($p) if ($attrs.ContainsKey($p)) { $attrs[$p] } else { $null } }) 'C:\Users\u\AppData'
Expect 'reparse: the file itself is found first' (Get-ReparseSegment 'C:\w\hasm-env.json' { param($p) if ($p -eq 'C:\w\hasm-env.json') { 1056 } elseif ($p -eq 'C:\w') { 1040 } else { $null } }) 'C:\w\hasm-env.json'
Expect 'reparse: clean path' ($null -eq (Get-ReparseSegment 'C:\a\b\c' { param($p) 16 })) $true
Expect 'reparse: nonexistent segments are ignored' ($null -eq (Get-ReparseSegment 'C:\a\b\c' { param($p) $null })) $true
Expect 'reparse: forward slashes work' (Get-ReparseSegment 'C:/a/b/c' { param($p) if ($p -eq 'C:/a/b') { 1040 } else { 16 } }) 'C:/a/b'
Expect 'reparse: drive root itself is not inspected' ($null -eq (Get-ReparseSegment 'C:\a' { param($p) if ($p -eq 'C:') { 1040 } else { 16 } })) $true
Expect 'reparse: empty path' ($null -eq (Get-ReparseSegment '' { param($p) 1040 })) $true

# manifest.sha256 lookup (publish-backend.sh format: '<hash>  <relative path>')
$h1 = ('a1' * 32); $h2 = ('B2' * 32)
$mf = @("$h1  backend/Hasm.Api.exe", "$h2  admin/Hasm.Admin.exe", 'garbage line', (('00' * 32) + '  backend/other.dll'))
Expect 'manifest: api hash found (lower case)' (Get-ManifestHashFor $mf 'backend/Hasm.Api.exe') $h1
Expect 'manifest: lookup tolerates backslashes and case' (Get-ManifestHashFor $mf 'BACKEND\hasm.api.exe') $h1
Expect 'manifest: admin hash lower-cased' (Get-ManifestHashFor $mf 'admin/Hasm.Admin.exe') $h2.ToLowerInvariant()
Expect 'manifest: missing entry' ($null -eq (Get-ManifestHashFor $mf 'backend/missing.exe')) $true
Expect 'manifest: dot-slash prefix in the file' (Get-ManifestHashFor @("$h1  ./backend/Hasm.Api.exe") 'backend/Hasm.Api.exe') $h1
Expect 'manifest: short hash line ignored' ($null -eq (Get-ManifestHashFor @('abcd  backend/Hasm.Api.exe') 'backend/Hasm.Api.exe')) $true
Expect 'manifest: empty' ($null -eq (Get-ManifestHashFor @() 'backend/Hasm.Api.exe')) $true

# leftover tls.old at the start of a renewal
Expect 'leftover: none' (Get-LeftoverTlsAction $true $false 'Valid') 'None'
Expect 'leftover: tls missing -> restore' (Get-LeftoverTlsAction $false $true 'Unreadable') 'RestoreOld'
Expect 'leftover: valid tls -> delete old automatically' (Get-LeftoverTlsAction $true $true 'Valid') 'DeleteOld'
Expect 'leftover: expiring tls -> delete old' (Get-LeftoverTlsAction $true $true 'ExpiringSoon') 'DeleteOld'
Expect 'leftover: expired tls -> manual' (Get-LeftoverTlsAction $true $true 'Expired') 'Manual'
Expect 'leftover: unreadable tls -> manual' (Get-LeftoverTlsAction $true $true 'Unreadable') 'Manual'

# serviceAccount is persisted, validated and merged like the other options
$withSvc = @{} + $minimal; $withSvc['serviceAccount'] = 'NT SERVICE\HasmApi'
$rdSvc = Read-HasmEnvJson (ConvertTo-HasmEnvJson $withSvc)
Expect 'env: serviceAccount round trip' $rdSvc.Values['serviceAccount'] 'NT SERVICE\HasmApi'
$threw = $false; try { $bs = @{} + $minimal; $bs['serviceAccount'] = 'a:(F)'; [void](ConvertTo-HasmEnvJson $bs) } catch { $threw = $true }
Expect 'env: serviceAccount with icacls metacharacters refused on write' $threw $true
Expect 'env: serviceAccount with icacls metacharacters refused on read' (Read-HasmEnvJson ('{' + $base + ',"serviceAccount":"a,b"}')).Ok $false
Expect 'merge: serviceAccount conflict refused' (Merge-HasmEnvWithParameters @{ serviceAccount = 'svc-one' } @{ ServiceAccount = 'svc-two' }).Conflicts.Count 1
Expect 'merge: serviceAccount taken from file' (Merge-HasmEnvWithParameters @{ serviceAccount = 'svc-one' } @{}).Values['ServiceAccount'] 'svc-one'

# QA-001: finding the API among the children of cmd.exe must never index an empty list (strict mode throws 'Index was outside the bounds of the array.')
Set-StrictMode -Version Latest
Expect 'api child: empty list -> null' ($null -eq (Select-HasmApiChild @())) $true
Expect 'api child: null -> null' ($null -eq (Select-HasmApiChild $null)) $true
Expect 'api child: no match -> null' ($null -eq (Select-HasmApiChild @([pscustomobject]@{ Name = 'conhost.exe'; ProcessId = 7 }))) $true
Expect 'api child: single object match' (Select-HasmApiChild ([pscustomobject]@{ Name = 'Hasm.Api.exe'; ProcessId = 11 })).ProcessId 11
Expect 'api child: first match of several' (Select-HasmApiChild @([pscustomobject]@{ Name = 'conhost.exe'; ProcessId = 7 }, [pscustomobject]@{ Name = 'Hasm.Api.exe'; ProcessId = 12 }, [pscustomobject]@{ Name = 'Hasm.Api.exe'; ProcessId = 13 })).ProcessId 12
$setupText = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'setup-test-environment.ps1') -Raw
Expect 'setup script does not index a CIM process list with [0]' ($setupText -match 'Get-CimInstance[^\r\n]*\)\[0\]') $false

if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host "[FAIL] $_" }; throw "setup helpers: $($bad.Count) wrong verdict(s)" }
Write-Host '[PASS] setup helpers: all verdicts as expected'
