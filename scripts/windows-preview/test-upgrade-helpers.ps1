# Unit-style tests of upgrade-helpers.ps1 and structural checks of upgrade-hasm.ps1 (Pester-free, like test-setup-helpers.ps1). Fails (non-zero) on any wrong verdict.
# Run: pwsh -NoProfile -File scripts/windows-preview/test-upgrade-helpers.ps1   (also works with Windows PowerShell 5.1; platform-neutral, no Windows API is called)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'setup-helpers.ps1')
. (Join-Path $PSScriptRoot 'upgrade-helpers.ps1')
$bad = New-Object System.Collections.Generic.List[string]
$script:count = 0
function Expect([string]$name, $actual, $expected) { $script:count++; if ($actual -ne $expected) { $bad.Add("$name : expected [$expected] got [$actual]") } }
function ExpectTrue([string]$name, $cond) { $script:count++; if (-not $cond) { $bad.Add("$name : condition is false") } }

# ---- port refusal (5432 outright, no override)
Expect 'port 55432' (Test-UpgradePgPort 55432) $true
Expect 'port 5432 refused' (Test-UpgradePgPort 5432) $false
Expect 'port 0' (Test-UpgradePgPort 0) $false
Expect 'port -1' (Test-UpgradePgPort -1) $false
Expect 'port 65536' (Test-UpgradePgPort 65536) $false
Expect 'port 65535' (Test-UpgradePgPort 65535) $true
Expect 'throwaway 55433 live 55432' (Test-ThrowawayPort 55433 55432) $true
Expect 'throwaway equals live' (Test-ThrowawayPort 55432 55432) $false
Expect 'throwaway 5432' (Test-ThrowawayPort 5432 55432) $false

# ---- configuration parsing
$lines = @(
  '# launch script',
  '$env:Hasm__Database__Port = ''55432''',
  '$env:Hasm__Audit__KeyDirectory = "$PSScriptRoot\keys"',
  'set "Cors__AllowedOrigins=http://a.example,http://b.example"',
  'set Hasm__Database__Host=localhost',
  'Hasm__Encryption__ActiveKeyId=key-1',
  '$env:PATH = ''C:\x''',
  '$env:Cors__AllowedOrigins__0 = ''http://tauri.localhost''  # desktop',
  'Write-Host hello')
$e = @(ConvertFrom-ConfigLines $lines)
Expect 'config entries count' $e.Count 6
Expect 'config ps value' $e[0].Value '55432'
Expect 'config ps single-quote not dynamic' $e[0].Dynamic $false
Expect 'config ps dynamic' $e[1].Dynamic $true
Expect 'config cmd quoted' $e[2].Value 'http://a.example,http://b.example'
Expect 'config cmd syntax' $e[2].Syntax 'cmd'
Expect 'config cmd plain' $e[3].Value 'localhost'
Expect 'config env syntax' $e[4].Syntax 'env'
Expect 'config env value' $e[4].Value 'key-1'
Expect 'config ps comment after quoted value' $e[5].Value 'http://tauri.localhost'
Expect 'config line index' $e[5].Line 7
Expect 'config empty input' (@(ConvertFrom-ConfigLines @()).Count) 0

Expect 'expand PSScriptRoot' (Expand-ConfigValue '$PSScriptRoot\keys' 'C:\HASM-Preview' @{}) 'C:\HASM-Preview\keys'
Expect 'expand dp0' (Expand-ConfigValue '%~dp0keys' 'C:\X' @{}) 'C:\X\keys'
Expect 'expand env var' (Expand-ConfigValue '$env:HASM_X\a' 'C:\X' @{ HASM_X = 'D:\w' }) 'D:\w\a'
Expect 'expand percent var' (Expand-ConfigValue '%HASM_X%\a' 'C:\X' @{ HASM_X = 'D:\w' }) 'D:\w\a'
Expect 'expand unresolved refused' (Expand-ConfigValue '$env:NOPE\a' 'C:\X' @{}) $null
Expect 'expand expression refused' (Expand-ConfigValue '$PSScriptRoot + "x"' 'C:\X' @{}) $null
$res = Get-ConfigMap $e 'C:\HASM-Preview' @{}
Expect 'map dynamic expanded' $res.Map['Hasm__Audit__KeyDirectory'] 'C:\HASM-Preview\keys'
Expect 'map case-insensitive' $res.Map['hasm__database__port'] '55432'
Expect 'map no unresolved' $res.Unresolved.Count 0
$res2 = Get-ConfigMap @(ConvertFrom-ConfigLines @('$env:Hasm__Audit__KeyDirectory = "$env:NOPE_ZZ\k"')) 'C:\X' @{}
Expect 'map unresolved reported' $res2.Unresolved.Count 1
Expect 'map unresolved not set' $res2.Map.ContainsKey('Hasm__Audit__KeyDirectory') $false

# ---- CORS origins and plan
foreach ($o in @('http://tauri.localhost', 'https://localhost:7241', 'https://web.example:8443', 'http://10.0.0.5:8080', 'https://a.b-c.example')) { Expect "cors ok $o" (Test-CorsOrigin $o) $true }
foreach ($o in @('tauri://localhost', 'HTTP://tauri.localhost', 'http://Tauri.localhost', 'https://x.example:443', 'http://x.example:80', 'https://x.example/', 'https://x.example.', 'https://*.x.example', 'https://x.example:0', 'https://x.example:65536', 'https://x.example/path', 'http://x .example', '', $null)) { Expect "cors bad [$o]" (Test-CorsOrigin $o) $false }
$p = Resolve-CorsPlan @{}
Expect 'cors empty adds desktop' ($p.Origins -join ',') 'http://tauri.localhost'
Expect 'cors empty needs change' $p.NeedsChange $true
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'http://tauri.localhost' }
Expect 'cors valid list unchanged' $p.NeedsChange $false
Expect 'cors valid list no changes' (@($p.Changes).Count) 0
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'http://tauri.localhost'; Cors__AllowedOrigins__1 = 'https://web.example:8443' }
Expect 'cors user origin kept' ($p.Origins -join ',') 'http://tauri.localhost,https://web.example:8443'
Expect 'cors user origin no change' $p.NeedsChange $false
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins = 'http://tauri.localhost' }
Expect 'cors bare value converted' $p.NeedsChange $true
Expect 'cors bare value kept' ($p.Origins -join ',') 'http://tauri.localhost'
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins = 'https://web.example.com,http://tauri.localhost' }
Expect 'cors comma list split in order' ($p.Origins -join ',') 'https://web.example.com,http://tauri.localhost'
Expect 'cors comma list needs change' $p.NeedsChange $true
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'tauri://localhost' }
Expect 'cors tauri scheme replaced' ($p.Origins -join ',') 'http://tauri.localhost'
Expect 'cors tauri scheme no error' (@($p.Errors).Count) 0
Expect 'cors tauri scheme needs change' $p.NeedsChange $true
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'http://tauri.localhost'; Cors__AllowedOrigins__1 = 'HTTP://Bad.Example' }
Expect 'cors invalid origin is an error' (@($p.Errors).Count) 1
ExpectTrue 'cors invalid origin not silently rewritten' (-not ($p.Origins -contains 'http://bad.example'))
ExpectTrue 'cors invalid origin not in list' (-not ($p.Origins -contains 'HTTP://Bad.Example'))
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'http://tauri.localhost'; Cors__AllowedOrigins__2 = 'https://a.example' }
Expect 'cors gap renumbered' $p.NeedsChange $true
Expect 'cors gap keeps origins' ($p.Origins -join ',') 'http://tauri.localhost,https://a.example'
$p = Resolve-CorsPlan @{ Cors__AllowedOrigins__0 = 'https://a.example' }
Expect 'cors desktop appended after user origin' ($p.Origins -join ',') 'https://a.example,http://tauri.localhost'

# CORS fix of a launch script, all three syntaxes, then re-parse is a valid list
$ps = @('$env:Hasm__Database__Port = ''55432''', '$env:Cors__AllowedOrigins = ''https://web.example.com''', '$env:Kestrel__Endpoints__Https__Url = ''https://localhost:7241''')
$ent = @(ConvertFrom-ConfigLines $ps)
$m = @{}; foreach ($x in $ent) { $m[$x.Name] = $x.Value }
$plan = Resolve-CorsPlan $m
$new = @(Update-ConfigLinesCors $ps $ent $plan.Origins 'ps')
Expect 'cors fix ps line count' $new.Count 4
Expect 'cors fix ps first line untouched' $new[0] $ps[0]
Expect 'cors fix ps list 0' $new[1] '$env:Cors__AllowedOrigins__0 = ''https://web.example.com'''
Expect 'cors fix ps list 1' $new[2] '$env:Cors__AllowedOrigins__1 = ''http://tauri.localhost'''
Expect 'cors fix ps last line untouched' $new[3] $ps[2]
$ent2 = @(ConvertFrom-ConfigLines $new)
$m2 = @{}; foreach ($x in $ent2) { $m2[$x.Name] = $x.Value }
Expect 'cors fix result is valid' (Resolve-CorsPlan $m2).NeedsChange $false
Expect 'cors fix result keeps user origin' ((Resolve-CorsPlan $m2).Origins -contains 'https://web.example.com') $true
$ps2 = @('$env:Hasm__Database__Port = ''55432''', '$env:Kestrel__Endpoints__Https__Url = ''https://localhost:7241''')
$ent3 = @(ConvertFrom-ConfigLines $ps2)
$new = @(Update-ConfigLinesCors $ps2 $ent3 @('http://tauri.localhost') 'ps')
Expect 'cors insert when absent count' $new.Count 3
Expect 'cors insert when absent line' $new[2] '$env:Cors__AllowedOrigins__0 = ''http://tauri.localhost'''
$new = @(Update-ConfigLinesCors @('set Hasm__Database__Port=55432', 'set "Cors__AllowedOrigins__0=tauri://localhost"') @(ConvertFrom-ConfigLines @('set Hasm__Database__Port=55432', 'set "Cors__AllowedOrigins__0=tauri://localhost"')) @('http://tauri.localhost') 'cmd')
Expect 'cors fix cmd line' $new[1] 'set "Cors__AllowedOrigins__0=http://tauri.localhost"'
$new = @(Update-ConfigLinesCors @('Hasm__Database__Port=55432') @(ConvertFrom-ConfigLines @('Hasm__Database__Port=55432')) @('http://tauri.localhost') 'env')
Expect 'cors fix env line' $new[1] 'Cors__AllowedOrigins__0=http://tauri.localhost'
Expect 'cors fix ps escapes quote' (Format-ConfigAssignment 'ps' 'A' "it's") '$env:A = ''it''''s'''

# ---- secret masking
# test inputs are assembled at run time so that no secret-shaped literal exists in the repository (the repository secret scan must stay clean)
$sp = 'Sup3r' + 'S3cret!'
$m = Hide-Secrets ('connect Host=db;' + 'Pass' + 'word=' + $sp + ';Port=1') @()
ExpectTrue 'mask connection string password' ($m -notmatch 'Sup3r')
ExpectTrue 'mask keeps other fields' ($m -match 'Host=db' -and $m -match 'Port=1')
Expect 'mask literal secret' (Hide-Secrets 'the value abcd1234XYZ appears' @('abcd1234XYZ')) 'the value *** appears'
ExpectTrue 'mask quoted password with spaces' ((Hide-Secrets ('Hasm__Database__Pass' + 'word = "p w d zz"') @()) -notmatch 'p w d')
ExpectTrue 'mask PGPASSWORD' ((Hide-Secrets ('PGPASS' + 'WORD=abc123xyz') @()) -notmatch 'abc123xyz')
ExpectTrue 'mask bearer' ((Hide-Secrets 'Authorization: Bearer abc.def-ghi_123' @()) -notmatch 'abc\.def')
$url = 'postgresql:' + '//hasm:' + $sp + '@localhost:55432/db'
ExpectTrue 'mask url credentials' ((Hide-Secrets $url @()) -notmatch 'Sup3rS3cret')
ExpectTrue 'mask url keeps host' ((Hide-Secrets $url @()) -match '@localhost:55432/db')
$jwt = 'ey' + 'JhbGciOiJIUzI1NiJ9.' + 'ey' + 'JzdWIiOiIxMjM0NTY3ODkwIn0.abc_def-123'
ExpectTrue 'mask jwt' ((Hide-Secrets $jwt @()) -notmatch 'eyJ')
$pk = '-----' + 'BEGIN EC PRIVATE' + ' KEY-----' + "`nMHcCAQEE`n" + '-----' + 'END EC PRIVATE' + ' KEY-----'
ExpectTrue 'mask private key' ((Hide-Secrets ('x ' + $pk + ' y') @()) -notmatch 'MHcCAQEE')
Expect 'mask leaves plain text' (Hide-Secrets 'Company 0123: Migrated' @('')) 'Company 0123: Migrated'
Expect 'mask short secret ignored' (Hide-Secrets 'abc' @('abc')) 'abc'
Expect 'mask empty' (Hide-Secrets '' @()) ''

# ---- checksums and package validation
$h = 'a' * 64
$sums = Read-Sha256Sums ("$h  ./backend/x.zip`r`n$h *name.exe`r`n`r`n" + ('B' * 64) + '  scripts/y.ps1')
Expect 'sums entries' (@($sums.Entries).Count) 3
Expect 'sums none invalid' (@($sums.Invalid).Count) 0
Expect 'sums ./ stripped' $sums.Entries[0].Path 'backend/x.zip'
Expect 'sums binary marker' $sums.Entries[1].Path 'name.exe'
Expect 'sums hash lowercased' $sums.Entries[2].Hash (('b' * 64))
foreach ($badLine in @('garbage', "$h  ../evil", "$h  /abs", "$h  C:\x", "$h  a/../b", (('g' * 64) + '  x'))) { Expect "sums invalid [$badLine]" (@((Read-Sha256Sums $badLine).Invalid).Count) 1 }
$f = Read-Sha256File "$h *installer.exe`n"
Expect 'sha file hash' $f.Hash $h
Expect 'sha file name' $f.Name 'installer.exe'
Expect 'sha file two spaces' (Read-Sha256File "$h  file.zip").Name 'file.zip'
Expect 'sha file garbage' (Read-Sha256File 'nothash') $null
Expect 'sha file empty' (Read-Sha256File '') $null
Expect 'sha text ok' (Test-Sha256Text $h) $true
Expect 'sha text short' (Test-Sha256Text 'abc') $false
Expect 'sha text trailing newline' (Test-Sha256Text "$h`n") $false
foreach ($v in @('a/b.txt', 'a\b', 'x')) { Expect "safe path $v" (Test-SafeRelativePath $v) $true }
foreach ($v in @('../x', 'a/../b', '/etc', '\x', 'C:\x', '', $null, '..\x')) { Expect "unsafe path [$v]" (Test-SafeRelativePath $v) $false }
$c1 = 'a' * 40; $c2 = 'b' * 40
Expect 'commits consistent' (@(Test-CommitConsistency $c1 $c1 $c1).Count) 0
Expect 'commits backend differs' (@(Test-CommitConsistency $c1 $c2 $c1).Count) 1
Expect 'commits installer differs' (@(Test-CommitConsistency $c1 $c1 $c2).Count) 1
Expect 'commits empty backend' (@(Test-CommitConsistency $c1 '' $c1).Count) 1
Expect 'commits uppercase refused' (@(Test-CommitConsistency ('A' * 40) ('A' * 40) ('A' * 40)).Count) 3
Expect 'commits short refused' (@(Test-CommitConsistency 'abc123' 'abc123' 'abc123').Count -gt 0) $true

# ---- database output
Expect 'journal highest' (Get-HighestMigrationVersion @('1|a', '42|audit_head_link', '7|x')) 42
Expect 'journal empty' (Get-HighestMigrationVersion @()) 0
$threw = $false; try { [void](Get-HighestMigrationVersion @('abc')) } catch { $threw = $true }
Expect 'journal malformed throws' $threw $true
foreach ($v in @('hasm_system', 'Hasm_C1', '_x')) { Expect "db name ok $v" (Test-PgDatabaseName $v) $true }
foreach ($v in @('a;b', '', '1abc', 'a b', 'a"b', ('a' * 64), $null)) { Expect "db name bad [$v]" (Test-PgDatabaseName $v) $false }
$ids = @(Get-CompanyIdsFromFileNames @('0123456789abcdef0123456789abcdef.cred', 'notes.txt', 'short.cred'))
Expect 'company ids from files' $ids.Count 1
Expect 'company id value' $ids[0] '0123456789abcdef0123456789abcdef'
$ids = @(Get-CompanyIdsFromOutput "Company 01234567-89ab-cdef-0123-456789abcdef: Migrated (applied 0043)`nSummary: 1 company(ies): 1 current`ncompany:0123456789abcdef0123456789abcdef: VERIFIED")
Expect 'company ids from output (deduplicated, normalised)' $ids.Count 1
Expect 'company id from output value' $ids[0] '0123456789abcdef0123456789abcdef'
Expect 'readiness complete' (Test-AuditReadinessComplete "Audit readiness: COMPLETE`nsystem: VERIFIED" 0) $true
Expect 'readiness exit 6' (Test-AuditReadinessComplete 'Audit readiness: COMPLETE' 6) $false
Expect 'readiness exit 7' (Test-AuditReadinessComplete 'Audit readiness: COMPLETE' 7) $false
Expect 'readiness not verified line' (Test-AuditReadinessComplete "Audit readiness: COMPLETE`nbusiness: NOT VERIFIED" 0) $false
Expect 'readiness incomplete text' (Test-AuditReadinessComplete 'Audit readiness: INCOMPLETE' 0) $false
Expect 'readiness empty' (Test-AuditReadinessComplete '' 0) $false
foreach ($c in 0, 1, 3, 7) { Expect "robocopy ok $c" (Test-RobocopyOk $c) $true }
foreach ($c in 8, 16, -1) { Expect "robocopy fail $c" (Test-RobocopyOk $c) $false }
Expect 'restore confirmation exact' (Test-RestoreConfirmation @('hasm_sys', 'hasm_c1') 'hasm_c1,hasm_sys') $true
Expect 'restore confirmation trimmed' (Test-RestoreConfirmation @('hasm_sys', 'hasm_c1') ' hasm_c1,hasm_sys ') $true
Expect 'restore confirmation order' (Test-RestoreConfirmation @('hasm_sys', 'hasm_c1') 'hasm_sys,hasm_c1') $false
Expect 'restore confirmation case' (Test-RestoreConfirmation @('hasm_sys') 'HASM_SYS') $false
Expect 'restore confirmation empty typed' (Test-RestoreConfirmation @('hasm_sys') '') $false
Expect 'restore confirmation null typed' (Test-RestoreConfirmation @('hasm_sys') $null) $false
Expect 'restore confirmation no databases' (Test-RestoreConfirmation @() 'x') $false
foreach ($pair in @(@('Disable', 'disable'), @('Require', 'require'), @('Prefer', 'prefer'), @('VerifyFull', 'verify-full'), @('VerifyCA', 'verify-ca'), @('', 'verify-full'), @('weird', 'verify-full'), @($null, 'verify-full'))) { Expect "sslmode $($pair[0])" (ConvertTo-LibpqSslMode $pair[0]) $pair[1] }

# ---- state file
$st = New-UpgradeState '20261130-120000' 'C:\HASM-Preview' 'C:\HASM-Backup\upgrade-x'
Add-UpgradeStep $st 'backup-verified' 'ok'
$st.values['pgPort'] = 55432
$back = ConvertFrom-UpgradeStateJson (ConvertTo-UpgradeStateJson $st)
Expect 'state step done' (Test-UpgradeStepDone $back 'backup-verified') $true
Expect 'state step not done' (Test-UpgradeStepDone $back 'restore-verified') $false
Expect 'state backup dir' $back.backupDir 'C:\HASM-Backup\upgrade-x'
Expect 'state value' ([int]$back.values['pgPort']) 55432
Expect 'state step count' (@($back.steps).Count) 1
ExpectTrue 'state contains no secret-shaped field' ((ConvertTo-UpgradeStateJson $st) -notmatch '(?i)password')
$empty = ConvertFrom-UpgradeStateJson (ConvertTo-UpgradeStateJson (New-UpgradeState 's' 'i' 'b'))
Expect 'state empty has no steps' (@($empty.steps).Count) 0

# ---- plan rendering (Preflight prints it; it must never contain a secret and must state that nothing changes)
$ctx = @{ InstallDir = 'C:\HASM-Preview'; PackageRoot = 'C:\HasmNew\package'; PackageCommit = $c1; PgHost = 'localhost'; PgPort = 55432; Databases = @('hasm_system', 'hasm_co1'); CompanyIds = @('0123456789abcdef0123456789abcdef'); BackupDir = 'C:\HASM-Backup\upgrade-<yyyyMMdd-HHmmss>'; ThrowawayPort = 55433; Launch = 'same mechanism'; CorsSummary = 'http://tauri.localhost (already valid)' }
$plan = (Format-UpgradePlan $ctx) -join "`n"
ExpectTrue 'plan says nothing changes' ($plan -match 'Preflight changes NOTHING')
ExpectTrue 'plan names port 55432 and refuses 5432' ($plan -match '55432' -and $plan -match 'port 5432 is refused')
ExpectTrue 'plan lists databases' ($plan -match 'hasm_system, hasm_co1')
ExpectTrue 'plan lists throwaway restore before migrations' ($plan.IndexOf('throwaway instance') -lt $plan.IndexOf('init-system-db'))
ExpectTrue 'plan lists backup before migrations' ($plan.IndexOf('pg_dump -Fc') -lt $plan.IndexOf('init-system-db'))
ExpectTrue 'plan states what is never done' ($plan -match 'Never done by this tool')
ExpectTrue 'plan has no password' ($plan -notmatch '(?i)password\s*[=:]')
Expect 'plan is masked-safe' (Hide-Secrets $plan @()) $plan

# ---- process helpers
Expect 'quote plain' (Quote-UpgradeArg 'plain') 'plain'
Expect 'quote space' (Quote-UpgradeArg 'a b') '"a b"'
Expect 'quote empty' (Quote-UpgradeArg '') '""'
Expect 'quote inner quote' (Quote-UpgradeArg 'x"y') '"x\"y"'
Expect 'quote trailing backslash is doubled' (Quote-UpgradeArg 'C:\a b\') '"C:\a b\\"'
Expect 'quote backslash before inner quote' (Quote-UpgradeArg 'a\"b') '"a\\\"b"'
Expect 'quote plain backslash path unchanged' (Quote-UpgradeArg 'C:\x\y') 'C:\x\y'
$ce = New-UpgradeCleanEnv @{ A = '1' } @{ PATH = 'p'; SECRET = 's'; PGPASSWORD = 'z'; Hasm__Database__AdminPassword = 'q' }
Expect 'clean env keeps PATH' $ce['PATH'] 'p'
Expect 'clean env adds extra' $ce['A'] '1'
Expect 'clean env drops SECRET' $ce.ContainsKey('SECRET') $false
Expect 'clean env drops PGPASSWORD' $ce.ContainsKey('PGPASSWORD') $false
Expect 'clean env drops admin password' $ce.ContainsKey('Hasm__Database__AdminPassword') $false

# ---- path safety (backup/throwaway folders are re-permissioned: never a drive root, the install dir, a key folder or a parent of one)
$prot = @('C:\HASM-Preview', 'C:\HasmTest', 'C:\Users\op\keys\audit')
Expect 'safe folder ok' (Test-SafeNewFolder 'D:\HASM-Backup\upgrade-1' $prot) $null
Expect 'safe folder ok on the system drive' (Test-SafeNewFolder 'C:\HASM-Backup\upgrade-1' $prot) $null
foreach ($v in @('D:\', 'C:\', 'C:', 'D:/')) { ExpectTrue "unsafe drive root [$v]" ($null -ne (Test-SafeNewFolder $v $prot)) }
foreach ($v in @('C:\HASM-Preview', 'C:\HASM-Preview\bk', 'c:\hasm-preview\x', 'C:\HasmTest\audit-checkpoints', 'C:\Users', 'C:\Users\op', 'C:\Users\op\keys')) { ExpectTrue "unsafe protected overlap [$v]" ($null -ne (Test-SafeNewFolder $v $prot)) }
foreach ($v in @('bk', '..\bk', '\\srv\share\bk', 'C:\a\..\b', '', $null)) { ExpectTrue "unsafe not absolute / dotdot [$v]" ($null -ne (Test-SafeNewFolder $v $prot)) }
Expect 'sibling with a common prefix is not inside' (Test-SafeNewFolder 'C:\HASM-Preview2\bk' $prot) $null
Expect 'under: equal' (Test-PathUnder 'C:\HASM-Preview' 'C:\HASM-Preview') $true
Expect 'under: child' (Test-PathUnder 'C:\HASM-Preview\backend\Hasm.Api.exe' 'c:\hasm-preview') $true
Expect 'under: prefix sibling is NOT under' (Test-PathUnder 'C:\HASM-Preview2\backend\Hasm.Api.exe' 'C:\HASM-Preview') $false
Expect 'under: empty child' (Test-PathUnder '' 'C:\x') $false

# ---- restore target SQL (template0 with the source encoding and locale; every value validated)
Expect 'create database sql' (New-CreateDatabaseSql 'hasm_system' 'UTF8' 'English_United States.1252' 'English_United States.1252') ('CREATE DATABASE "hasm_system" TEMPLATE template0 ENCODING ' + "'UTF8' LC_COLLATE 'English_United States.1252' LC_CTYPE 'English_United States.1252'")
foreach ($args3 in @(@('a;b', 'UTF8', 'C', 'C'), @('hasm_x', "UTF8'", 'C', 'C'), @('hasm_x', 'UTF8', "C'; DROP", 'C'), @('hasm_x', 'UTF8', 'C', ''))) {
  $threw = $false; try { [void](New-CreateDatabaseSql $args3[0] $args3[1] $args3[2] $args3[3]) } catch { $threw = $true }
  Expect "create database sql refuses [$($args3 -join '|')]" $threw $true
}

# ---- companies of migrate-companies: only Migrated / UpToDate, never NotReady / Busy / Failed
$mc = "Company 01234567-89ab-cdef-0123-456789abcdef: Migrated (applied 0043)`nCompany 11111111-2222-3333-4444-555555555555: UpToDate`nCompany aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee: NotReady`nCompany 99999999-8888-7777-6666-555555555555: Failed [x]`nCompany 12121212-1212-1212-1212-121212121212: Busy`nSummary: 5 company(ies): 2 current"
$mid = @(Get-MigratedCompanyIds $mc)
Expect 'migrated companies count' $mid.Count 2
Expect 'migrated company 1' $mid[0] '0123456789abcdef0123456789abcdef'
Expect 'migrated company 2' $mid[1] '11111111222233334444555555555555'
Expect 'no migrated companies in empty output' @(Get-MigratedCompanyIds '').Count 0
Expect 'company id text ok' (Test-CompanyIdText '0123456789abcdef0123456789abcdef') $true
Expect 'company id text bad' (Test-CompanyIdText "0123456789abcdef0123456789abcde'") $false

# ---- rollback: the state key of the renamed old folders (a char + string expression would throw in PowerShell) and the restore gate
Expect 'old binary key backend' (Get-OldBinaryStateKey 'backend') 'oldBackend'
Expect 'old binary key admin' (Get-OldBinaryStateKey 'admin') 'oldAdmin'
$threw = $false; try { [void](Get-OldBinaryStateKey 'other') } catch { $threw = $true }
Expect 'old binary key unknown throws' $threw $true
$st1 = New-UpgradeState 's' 'i' 'b'
Expect 'restore refused for an empty run' (Test-RestoreAllowed $st1) $false
Add-UpgradeStep $st1 'backup-verified'; Add-UpgradeStep $st1 'restore-verified'
Expect 'restore refused before any modification' (Test-RestoreAllowed $st1) $false
Add-UpgradeStep $st1 'config-and-acl-prepared'
Expect 'restore allowed after verification and modification' (Test-RestoreAllowed $st1) $true
$st2 = New-UpgradeState 's' 'i' 'b'; Add-UpgradeStep $st2 'config-and-acl-prepared'
Expect 'restore refused without restore-verified' (Test-RestoreAllowed $st2) $false

# ---- launch script encoding is preserved (PowerShell 5.1 reads BOM-less UTF-8 as ANSI, cmd.exe as OEM)
$i1 = Get-TextFileInfo ([System.Text.Encoding]::ASCII.GetBytes("`$env:A = 'x'`r`n`$env:B = 'y'`r`n"))
Expect 'ascii crlf safe' $i1.SafeToRewrite $true
Expect 'ascii crlf newline' $i1.NewLine "`r`n"
Expect 'ascii lf newline' (Get-TextFileInfo ([System.Text.Encoding]::ASCII.GetBytes("a`nb`n"))).NewLine "`n"
$i2 = Get-TextFileInfo ([byte[]](0xEF, 0xBB, 0xBF, 0xD8, 0xA7, 0x0D, 0x0A))
Expect 'utf8 bom safe' $i2.SafeToRewrite $true
Expect 'utf8 bom name' $i2.Encoding 'utf8bom'
Expect 'bomless non-ascii refused' (Get-TextFileInfo ([byte[]](0x61, 0xD8, 0xA7, 0x62))).SafeToRewrite $false
Expect 'utf16le bom' (Get-TextFileInfo ([byte[]](0xFF, 0xFE, 0x61, 0x00))).Encoding 'utf16le'
Expect 'utf8 with bom writes a bom' (Get-TextEncodingObject 'utf8bom').GetPreamble().Length 3
Expect 'plain utf8 writes no bom' (Get-TextEncodingObject 'utf8').GetPreamble().Length 0
Expect 'utf16le writes a bom' (Get-TextEncodingObject 'utf16le').GetPreamble().Length 2

# ---- structural checks of upgrade-hasm.ps1 (parse, parameters, Preflight is read-only by construction)
$scriptPath = Join-Path $PSScriptRoot 'upgrade-hasm.ps1'
foreach ($f in @($scriptPath, (Join-Path $PSScriptRoot 'upgrade-helpers.ps1'))) {
  $tokens = $null; $errs = $null
  $ast = [System.Management.Automation.Language.Parser]::ParseFile($f, [ref]$tokens, [ref]$errs)
  Expect "parses without errors: $(Split-Path -Leaf $f)" (@($errs).Count) 0
}
$tokens = $null; $errs = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errs)
$paramNames = @($ast.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
foreach ($n in 'Preflight', 'Upgrade', 'Rollback', 'RestoreDatabases', 'PackageRoot', 'InstallDir', 'Force') { ExpectTrue "parameter -$n exists" ($paramNames -contains $n) }
ExpectTrue 'no password / secret / token / connection-string parameter' (@($paramNames | Where-Object { $_ -match '(?i)password|secret|token|connection' }).Count -eq 0)
ExpectTrue 'no switch that allows port 5432' (@($paramNames | Where-Object { $_ -match '5432' }).Count -eq 0)
$text = Get-Content -LiteralPath $scriptPath -Raw
ExpectTrue 'exit codes documented' ($text -match 'EXIT CODES' -and $text -match '7  the operator declined')
ExpectTrue 'never uses Invoke-Expression' ($text -notmatch 'Invoke-Expression|\biex\b')
ExpectTrue 'never uses --rotate-credential' ($text -notmatch "'--rotate-credential'")
ExpectTrue 'never calls audit-anchor / baseline / keygen / bootstrap' ($text -notmatch "'(audit-anchor|audit-keygen|encryption-keygen|bootstrap-admin|register-company|provision-company)'" -and $text -notmatch 'establish-baseline')
ExpectTrue 'never drops a database' ($text -notmatch '(?i)DROP\s+DATABASE|dropdb')
ExpectTrue 'Preflight is the default mode' ($text -match '\$modeCount -eq 0')
# no top-level (or $script:) assignment may reuse a parameter name: the helper once overwrote -PgHost/-PgPort this way and could not pass with any other port
$paramSet = @{}; foreach ($n in $paramNames) { $paramSet[$n.ToLowerInvariant()] = $true }
$reuse = @()
foreach ($asg in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] }, $true)) {
  $left = $asg.Left
  if ($left -isnot [System.Management.Automation.Language.VariableExpressionAst]) { continue }
  $vn = $left.VariablePath.UserPath.ToLowerInvariant()
  $inFunction = $false; $up = $asg.Parent
  while ($null -ne $up) { if ($up -is [System.Management.Automation.Language.FunctionDefinitionAst]) { $inFunction = $true; break }; $up = $up.Parent }
  if ($vn -like 'script:*') { $vn = $vn.Substring(7); if ($paramSet.ContainsKey($vn)) { $reuse += "`$script:$vn (line $($asg.Extent.StartLineNumber))" } }
  elseif (-not $inFunction -and $paramSet.ContainsKey($vn)) { $reuse += "`$$vn (line $($asg.Extent.StartLineNumber))" }
}
Expect 'no assignment reuses a parameter name' ($reuse -join '; ') ''

# Preflight is read-only: mechanical checks over everything reachable from its entry points (this is a lint, not a formal proof):
#  - no mutating cmdlet / mutating function of this script / .NET write call / call operator,
#  - every Invoke-External call outside the two wrappers runs psql, every Invoke-Psql statement starts with SELECT or SHOW, every Invoke-HasmAdmin call is audit-verify.
$funcs = @{}
foreach ($fd in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) { $funcs[$fd.Name] = $fd }
$skipFunctions = @('Write-Log', 'Save-State', 'Stop-Run', 'Open-LogFile', 'Complete-Step', 'Invoke-External')   # log/state files exist only after -Upgrade/-Rollback opened them; Invoke-External is the runner whose callers are checked below
$wrappers = @('Invoke-Psql', 'Invoke-HasmAdmin')
$forbidden = @('Set-Content', 'Add-Content', 'Out-File', 'Remove-Item', 'New-Item', 'Copy-Item', 'Move-Item', 'Rename-Item', 'Stop-Process', 'Stop-Service', 'Start-Service', 'Start-Process', 'Expand-Archive', 'Set-Acl', 'Invoke-Expression',
  'Protect-Folder', 'Copy-Tree', 'Invoke-Backup', 'Invoke-ThrowawayRestore', 'Stop-HasmProcesses', 'Start-HasmApi', 'Update-LaunchConfigCors', 'Repair-Acls', 'Invoke-Migrations', 'Expand-BackendZip', 'Invoke-UpgradeMode', 'Invoke-RollbackMode', 'Invoke-StartApiMode')
$seen = New-Object System.Collections.Generic.HashSet[string]
$queue = New-Object System.Collections.Generic.Queue[string]
foreach ($entry in 'Invoke-PreflightChecks', 'Show-Plan', 'Write-Summary', 'Assert-ChecksOrStop') { $queue.Enqueue($entry) }
$hits = @()
$checkedCalls = 0
while ($queue.Count -gt 0) {
  $name = $queue.Dequeue()
  if (-not $seen.Add($name)) { continue }
  if (-not $funcs.ContainsKey($name) -or ($skipFunctions -contains $name)) { continue }
  $body = $funcs[$name].Body
  foreach ($c in $body.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] }, $true)) {
    if ($c.InvocationOperator -eq [System.Management.Automation.Language.TokenKind]::Ampersand -or $c.InvocationOperator -eq [System.Management.Automation.Language.TokenKind]::Dot) { $hits += "$name -> call operator"; continue }
    $cn = $c.GetCommandName()
    if (-not $cn) { $hits += "$name -> dynamic command"; continue }
    if ($forbidden -contains $cn) { $hits += "$name -> $cn" }
    if ($funcs.ContainsKey($cn)) { $queue.Enqueue($cn) }
    $el = @($c.CommandElements)
    if ($cn -eq 'Invoke-External' -and ($wrappers -notcontains $name)) { $checkedCalls++; if ($el.Count -lt 2 -or $el[1].Extent.Text -notmatch 'psql\.exe') { $hits += "$name -> Invoke-External with a non-psql program" } }
    if ($cn -eq 'Invoke-Psql') { $checkedCalls++; if ($el.Count -lt 3 -or $el[2].Extent.Text -notmatch '\A["''(]*\s*(SELECT|SHOW)\b') { $hits += "$name -> Invoke-Psql with a statement that is not SELECT/SHOW" } }
    if ($cn -eq 'Invoke-HasmAdmin') { $checkedCalls++; if ($el.Count -lt 3 -or $el[2].Extent.Text -notmatch 'audit-verify') { $hits += "$name -> Invoke-HasmAdmin with something other than audit-verify" } }
  }
  foreach ($m in $body.FindAll({ param($n) $n -is [System.Management.Automation.Language.InvokeMemberExpressionAst] }, $true)) {
    $tx = $m.Expression
    if ($tx -is [System.Management.Automation.Language.TypeExpressionAst] -and $tx.TypeName.Name -match '(\A|\.)IO\.(File|Directory|FileInfo|DirectoryInfo)\z' -and $m.Member.Extent.Text -notmatch '\A(Exists|ReadAll\w*|Open|OpenRead)\z') { $hits += "$name -> [IO] $($m.Member.Extent.Text)" }
    if ($tx -is [System.Management.Automation.Language.TypeExpressionAst] -and $tx.TypeName.Name -match 'Diagnostics\.Process\z') { $hits += "$name -> [Process]::$($m.Member.Extent.Text)" }
  }
}
Expect 'Preflight call graph reaches no mutating command and runs only read-only tools' ($hits -join '; ') ''
ExpectTrue 'Preflight call graph is non-trivial (analysis really ran)' ($seen.Count -ge 15 -and $checkedCalls -ge 5)

# ---- every $script: variable the script uses has a script-level initialisation (strict mode: reading an unset variable throws; a check that stops early must not crash the next one)
$topInit = @{}
$usedScript = @{}
foreach ($v in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.VariableExpressionAst] }, $true)) {
  $u = $v.VariablePath.UserPath
  if ($u -notlike 'script:*') { continue }
  $nm = $u.Substring(7).ToLowerInvariant()
  $usedScript[$nm] = $true
  $isTopAssignment = ($v.Parent -is [System.Management.Automation.Language.AssignmentStatementAst] -and $v.Parent.Left -eq $v)
  if ($isTopAssignment) {
    $inFn = $false; $up = $v.Parent
    while ($null -ne $up) { if ($up -is [System.Management.Automation.Language.FunctionDefinitionAst]) { $inFn = $true; break }; $up = $up.Parent }
    if (-not $inFn) { $topInit[$nm] = $true }
  }
}
$uninit = @($usedScript.Keys | Where-Object { -not $topInit.ContainsKey($_) } | Sort-Object)
Expect 'every $script: variable is initialised at script level' ($uninit -join ',') ''
ExpectTrue 'the script-variable analysis really ran' ($usedScript.Count -ge 20 -and $topInit.ContainsKey('liveadminuser') -and $topInit.ContainsKey('liveroleadminuser'))

# ---- the printed -StartApi command carries every parameter that mode needs
$sa = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$script:StartApiParameterNames' }, $true)
Expect 'StartApiParameterNames is defined once' (@($sa).Count) 1
$saNames = @($sa[0].Right.FindAll({ param($n) $n -is [System.Management.Automation.Language.StringConstantExpressionAst] }, $true) | ForEach-Object { $_.Value })
foreach ($req in 'BackupDir', 'InstallDir', 'PgAdminUser', 'PgRoleAdminUser', 'PgBinDir', 'CaCertPath', 'PgRootCertPath', 'ApiUrl', 'PgHost', 'PgPort', 'WorkDir', 'ConfigFile') { ExpectTrue "StartApi command parameter list names $req" ($saNames -contains $req) }
foreach ($nm in $saNames) { ExpectTrue "StartApi command parameter -$nm is a real script parameter" ($paramNames -contains $nm) }
$vals = @{}; foreach ($nm in $saNames) { $vals[$nm] = "v-$nm" }
$cmd = Format-StartApiCommand $saNames $vals
ExpectTrue 'StartApi command starts with the mode' ($cmd.StartsWith('.\upgrade-hasm.ps1 -StartApi'))
foreach ($nm in $saNames) { ExpectTrue "StartApi command contains -$nm" ($cmd.Contains(" -$nm 'v-$nm'")) }
Expect 'StartApi command skips empty and zero values' (Format-StartApiCommand @('A', 'B', 'C') @{ A = ''; B = 0; C = 'x' }) ".\upgrade-hasm.ps1 -StartApi -C 'x'"
Expect 'StartApi command doubles apostrophes' (Format-StartApiCommand @('A') @{ A = "C:\o'k" }) ".\upgrade-hasm.ps1 -StartApi -A 'C:\o''k'"
Expect 'StartApi command ignores a missing key' (Format-StartApiCommand @('A') @{}) '.\upgrade-hasm.ps1 -StartApi'

if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host "[FAIL] $_" }; throw "upgrade helpers: $($bad.Count) of $($script:count) assertion(s) wrong" }
Write-Host "[PASS] upgrade helpers: all $($script:count) assertions as expected"
