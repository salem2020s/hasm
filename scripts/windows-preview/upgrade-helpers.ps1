# Pure helper functions of upgrade-hasm.ps1 (no side effects, no process execution, no database or network access). Dot-sourced by the upgrade script and by test-upgrade-helpers.ps1.
# INTERNAL TEST TOOLING, NOT A RELEASE. Works on Windows PowerShell 5.1 and PowerShell 7 (no 7-only syntax).
Set-StrictMode -Version Latest

$script:UpCI = [System.Text.RegularExpressions.RegexOptions]::CultureInvariant

# ---- ports --------------------------------------------------------------------------------------------------------------------------------------------------------------

# The upgrade helper refuses PostgreSQL port 5432 OUTRIGHT (no override switch exists) and anything outside 1-65535.
function Test-UpgradePgPort([int]$Port) {
  if ($Port -lt 1 -or $Port -gt 65535) { return $false }
  if ($Port -eq 5432) { return $false }
  return $true
}

# The throwaway restore instance must use its own valid port, never 5432 and never the live instance's port.
function Test-ThrowawayPort([int]$Port, [int]$LivePort) {
  if (-not (Test-UpgradePgPort $Port)) { return $false }
  if ($Port -eq $LivePort) { return $false }
  return $true
}

# ---- configuration / launch script parsing -----------------------------------------------------------------------------------------------------------------------------

$script:UpRelevantName = '\A(Hasm__|Cors__|Kestrel__|ASPNETCORE_|DOTNET_|Logging__|Serilog__|AllowedHosts\z)'

# Reads one quoted or bare value at the start of $Text. Returns @{ Value; Quote } where Quote is "'", '"' or ''.
function Read-ConfigValue([string]$Text) {
  $t = $Text.Trim()
  if ($t.Length -ge 1 -and $t[0] -eq "'") {
    $sb = New-Object System.Text.StringBuilder
    $i = 1
    while ($i -lt $t.Length) {
      if ($t[$i] -eq "'") { if (($i + 1) -lt $t.Length -and $t[$i + 1] -eq "'") { [void]$sb.Append("'"); $i += 2; continue } else { break } }
      [void]$sb.Append($t[$i]); $i++
    }
    return @{ Value = $sb.ToString(); Quote = "'" }
  }
  if ($t.Length -ge 1 -and $t[0] -eq '"') {
    $end = $t.IndexOf('"', 1)
    if ($end -lt 0) { return @{ Value = $t.Substring(1); Quote = '"' } }
    return @{ Value = $t.Substring(1, $end - 1); Quote = '"' }
  }
  $hash = $t.IndexOf(' #')
  if ($hash -ge 0) { $t = $t.Substring(0, $hash).TrimEnd() }
  return @{ Value = $t; Quote = '' }
}

# Parses environment-variable assignments of a launch/environment script: PowerShell ($env:NAME = 'value'), cmd (set NAME=value / set "NAME=value") and env files (NAME=value, export NAME=value).
# Only configuration names the API and Hasm.Admin read are returned (Hasm__*, Cors__*, Kestrel__*, ASPNETCORE_*, ...). Dynamic = the value needs expansion ($..., %...%).
function ConvertFrom-ConfigLines([string[]]$Lines) {
  $result = New-Object System.Collections.Generic.List[object]
  for ($n = 0; $n -lt $Lines.Count; $n++) {
    $line = $Lines[$n]
    if ($null -eq $line) { continue }
    $name = $null; $raw = $null; $syntax = $null; $quote = ''
    $m = [regex]::Match($line, '\A\s*\$env:(?<n>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<v>.*)\z', $script:UpCI)
    if ($m.Success) { $syntax = 'ps'; $name = $m.Groups['n'].Value; $v = Read-ConfigValue $m.Groups['v'].Value; $raw = $v.Value; $quote = $v.Quote }
    if (-not $syntax) {
      $m = [regex]::Match($line, '\A\s*@?set\s+"(?<n>[A-Za-z_][A-Za-z0-9_]*)=(?<v>.*)"\s*\z', ($script:UpCI -bor [System.Text.RegularExpressions.RegexOptions]::IgnoreCase))
      if (-not $m.Success) { $m = [regex]::Match($line, '\A\s*@?set\s+(?<n>[A-Za-z_][A-Za-z0-9_]*)=(?<v>.*)\z', ($script:UpCI -bor [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) }
      if ($m.Success) { $syntax = 'cmd'; $name = $m.Groups['n'].Value; $raw = $m.Groups['v'].Value.TrimEnd() }
    }
    if (-not $syntax) {
      $m = [regex]::Match($line, '\A\s*(export\s+)?(?<n>[A-Za-z_][A-Za-z0-9_]*)=(?<v>.*)\z', $script:UpCI)
      if ($m.Success) { $syntax = 'env'; $name = $m.Groups['n'].Value; $v = Read-ConfigValue $m.Groups['v'].Value; $raw = $v.Value; $quote = $v.Quote }
    }
    if (-not $syntax) { continue }
    if (-not [regex]::IsMatch($name, $script:UpRelevantName, ($script:UpCI -bor [System.Text.RegularExpressions.RegexOptions]::IgnoreCase))) { continue }
    $dynamic = $false
    if ($syntax -eq 'cmd') { $dynamic = $raw.Contains('%') }
    elseif ($quote -ne "'") { $dynamic = ($raw.Contains('$') -or $raw.Contains('`')) }
    $result.Add([pscustomobject]@{ Name = $name; Value = $raw; Line = $n; Syntax = $syntax; Dynamic = $dynamic })
  }
  return $result.ToArray()
}

# Replaces every match of $Pattern (group "n" = variable name) by the value in $ProcessEnv; unknown names are left in place (the caller then refuses).
function Expand-NamedVariables([string]$Text, [string]$Pattern, [hashtable]$ProcessEnv) {
  $sb = New-Object System.Text.StringBuilder
  $pos = 0
  foreach ($m in [regex]::Matches($Text, $Pattern, $script:UpCI)) {
    [void]$sb.Append($Text.Substring($pos, $m.Index - $pos))
    $k = $m.Groups['n'].Value
    if ($ProcessEnv.ContainsKey($k)) { [void]$sb.Append([string]$ProcessEnv[$k]) } else { [void]$sb.Append($m.Value) }
    $pos = $m.Index + $m.Length
  }
  [void]$sb.Append($Text.Substring($pos))
  return $sb.ToString()
}

# Expands $PSScriptRoot, %~dp0, $env:NAME, ${env:NAME} and %NAME% in a configuration value. Returns $null when something stays unresolved (the caller then refuses; nothing is guessed).
function Expand-ConfigValue([string]$Value, [string]$ScriptDir, [hashtable]$ProcessEnv) {
  $v = $Value
  if ($ScriptDir) {
    $v = $v.Replace('$PSScriptRoot', $ScriptDir.TrimEnd('\', '/'))
    $v = $v.Replace('%~dp0', ($ScriptDir.TrimEnd('\', '/') + '\'))
  }
  $v = Expand-NamedVariables $v '\$\{?env:(?<n>[A-Za-z_][A-Za-z0-9_]*)\}?' $ProcessEnv
  $v = Expand-NamedVariables $v '%(?<n>[A-Za-z_][A-Za-z0-9_]*)%' $ProcessEnv
  if ($v.Contains('"') -or $v.Contains(' + ')) { return $null }
  if ($v.Contains('$') -or $v.Contains('%') -or $v.Contains('`')) { return $null }
  return $v
}

# Name -> value map (case-insensitive, last assignment wins) built from parsed entries. Dynamic values are expanded; an unresolvable one is reported in Unresolved.
function Get-ConfigMap([object[]]$Entries, [string]$ScriptDir, [hashtable]$ProcessEnv) {
  $map = @{}
  $unresolved = New-Object System.Collections.Generic.List[string]
  foreach ($e in $Entries) {
    $val = $e.Value
    if ($e.Dynamic) { $val = Expand-ConfigValue $e.Value $ScriptDir $ProcessEnv }
    if ($null -eq $val) { $unresolved.Add($e.Name); continue }
    $map[$e.Name] = $val
  }
  return @{ Map = $map; Unresolved = $unresolved.ToArray() }
}

# ---- CORS ----------------------------------------------------------------------------------------------------------------------------------------------------------------

# Exact lower-case http/https origin without default port, trailing dot, path, wildcard or whitespace (the API's startup validator, QA-06).
function Test-CorsOrigin([string]$Origin) {
  if ([string]::IsNullOrEmpty($Origin)) { return $false }
  $m = [regex]::Match($Origin, '\A(?<s>https?)://[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*(:(?<p>[1-9][0-9]{0,4}))?\z', $script:UpCI)
  if (-not $m.Success) { return $false }
  if ($m.Groups['p'].Success) {
    $p = [int]$m.Groups['p'].Value
    if ($p -gt 65535) { return $false }
    if ($m.Groups['s'].Value -eq 'http' -and $p -eq 80) { return $false }
    if ($m.Groups['s'].Value -eq 'https' -and $p -eq 443) { return $false }
  }
  return $true
}

# Plans the CORS configuration. Input: the configuration map. Output: Origins (the desired list, in order), Changes (human readable), Errors (origins the helper refuses to guess), NeedsChange.
# Rules: a single-value or comma/semicolon separated Cors__AllowedOrigins is converted to the list form (every origin kept); tauri://localhost (rejected by the validator) becomes
# http://tauri.localhost; http://tauri.localhost is added when missing; any other invalid origin is an ERROR (never silently removed or rewritten); user-added valid origins are always kept.
function Resolve-CorsPlan([hashtable]$Map) {
  $origins = New-Object System.Collections.Generic.List[string]
  $changes = New-Object System.Collections.Generic.List[string]
  $errors = New-Object System.Collections.Generic.List[string]
  $needs = $false
  $desktop = 'http://tauri.localhost'
  $raw = New-Object System.Collections.Generic.List[string]
  $hasBare = $false
  foreach ($k in @($Map.Keys)) { if ([string]$k -ieq 'Cors__AllowedOrigins') { $hasBare = $true; foreach ($t in ([string]$Map[$k] -split '[,;\s]+')) { if ($t) { $raw.Add($t) } } } }
  $indexed = @()
  foreach ($k in @($Map.Keys)) {
    $m = [regex]::Match([string]$k, '\ACors__AllowedOrigins__(?<i>[0-9]+)\z', ($script:UpCI -bor [System.Text.RegularExpressions.RegexOptions]::IgnoreCase))
    if ($m.Success) { $indexed += [pscustomobject]@{ Index = [int]$m.Groups['i'].Value; Value = [string]$Map[$k] } }
  }
  $indexed = @($indexed | Sort-Object Index)
  foreach ($e in $indexed) { $raw.Add($e.Value.Trim()) }
  if ($hasBare) { $needs = $true; $changes.Add('single-value Cors__AllowedOrigins converted to the list form Cors__AllowedOrigins__<n> (all origins kept)') }
  for ($i = 0; $i -lt $indexed.Count; $i++) { if ($indexed[$i].Index -ne $i) { $needs = $true; $changes.Add('Cors__AllowedOrigins__<n> indices renumbered to be contiguous from 0'); break } }
  foreach ($o in $raw) {
    $cand = $o
    if ($o -ceq 'tauri://localhost') { $cand = $desktop; $needs = $true; $changes.Add("replaced tauri://localhost (rejected by the startup validator) with $desktop") }
    elseif (-not (Test-CorsOrigin $o)) { $errors.Add("origin '$o' is not a valid exact lower-case http/https origin (no default port, trailing dot, path, wildcard or whitespace); fix it by hand: it is NOT removed or rewritten automatically"); continue }
    if (-not $origins.Contains($cand)) { $origins.Add($cand) } else { $changes.Add("duplicate origin '$cand' listed once") ; $needs = $true }
  }
  if (-not $origins.Contains($desktop)) { $origins.Add($desktop); $needs = $true; $changes.Add("added the desktop origin $desktop") }
  return @{ Origins = $origins.ToArray(); Changes = $changes.ToArray(); Errors = $errors.ToArray(); NeedsChange = $needs }
}

function Format-ConfigAssignment([string]$Syntax, [string]$Name, [string]$Value) {
  if ($Syntax -eq 'ps') { return ('$env:' + $Name + " = '" + $Value.Replace("'", "''") + "'") }
  if ($Syntax -eq 'cmd') { return ('set "' + $Name + '=' + $Value + '"') }
  return ($Name + '=' + $Value)
}

# Rewrites the CORS assignments of a launch script: the first Cors__AllowedOrigins* line is replaced by the complete desired list, the other Cors__AllowedOrigins* lines are dropped (their valid
# values are in the list; invalid ones stop the run earlier through Resolve-CorsPlan errors). Without a CORS line the list is inserted after the last recognised assignment (or appended).
function Update-ConfigLinesCors([string[]]$Lines, [object[]]$Entries, [string[]]$Origins, [string]$Syntax) {
  $corsLines = @($Entries | Where-Object { $_.Name -imatch '\ACors__AllowedOrigins(__[0-9]+)?\z' } | ForEach-Object { $_.Line })
  $block = @()
  for ($i = 0; $i -lt $Origins.Count; $i++) { $block += (Format-ConfigAssignment $Syntax "Cors__AllowedOrigins__$i" $Origins[$i]) }
  $out = New-Object System.Collections.Generic.List[string]
  if ($corsLines.Count -gt 0) {
    $first = @($corsLines | Sort-Object)[0]
    for ($n = 0; $n -lt $Lines.Count; $n++) {
      if ($n -eq $first) { foreach ($b in $block) { $out.Add($b) } }
      elseif ($corsLines -contains $n) { continue }
      else { $out.Add($Lines[$n]) }
    }
  } else {
    $after = -1
    foreach ($e in $Entries) { if ($e.Line -gt $after) { $after = $e.Line } }
    for ($n = 0; $n -lt $Lines.Count; $n++) {
      $out.Add($Lines[$n])
      if ($n -eq $after) { foreach ($b in $block) { $out.Add($b) } }
    }
    if ($after -lt 0) { foreach ($b in $block) { $out.Add($b) } }
  }
  return $out.ToArray()
}

# ---- secret masking -----------------------------------------------------------------------------------------------------------------------------------------------------

# Masks known secret values (literal) and common secret shapes (password/secret/token assignments, bearer tokens, URL credentials, JWTs, private keys). Used for EVERY log line.
function Hide-Secrets([string]$Text, [string[]]$Secrets) {
  if ([string]::IsNullOrEmpty($Text)) { return $Text }
  $t = $Text
  foreach ($s in $Secrets) { if ($s -and $s.Length -ge 4) { $t = $t.Replace($s, '***') } }
  $t = [regex]::Replace($t, '-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----', '[REDACTED PRIVATE KEY]')
  $t = [regex]::Replace($t, '(?i)\b([A-Za-z0-9_]*(?:password|passwd|pwd|secret|token|passphrase)[A-Za-z0-9_]*)(\s*[=:]\s*)("[^"]*"|''[^'']*''|[^;\s]+)', '${1}${2}***')
  $t = [regex]::Replace($t, '(?i)(Bearer\s+)[A-Za-z0-9._~+/=-]+', '${1}***')
  $t = [regex]::Replace($t, '(?i)(postgres(?:ql)?://[^:/@\s]+:)[^@\s]+@', '${1}***@')
  $t = [regex]::Replace($t, 'eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]*', '***')
  return $t
}

# ---- checksums / package validation -------------------------------------------------------------------------------------------------------------------------------------

function Test-Sha256Text([string]$Text) {
  if ($null -eq $Text) { return $false }
  return [regex]::IsMatch($Text, '\A[0-9a-fA-F]{64}\z')
}

# A relative path that stays inside its root: no drive, no leading slash, no .. segment, no colon.
function Test-SafeRelativePath([string]$Path) {
  if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
  if ($Path.Contains(':') -or $Path.StartsWith('/') -or $Path.StartsWith('\')) { return $false }
  foreach ($seg in ($Path -split '[\\/]')) { if ($seg -eq '..') { return $false } }
  return $true
}

# Parses sha256sum output ("<64 hex>  <path>", optional * binary marker, optional ./ prefix). Returns entries; Invalid lists lines that are neither blank nor a valid, safe entry.
function Read-Sha256Sums([string]$Text) {
  $entries = New-Object System.Collections.Generic.List[object]
  $invalid = New-Object System.Collections.Generic.List[string]
  foreach ($line in ($Text -split "`r?`n")) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $m = [regex]::Match($line, '\A(?<h>[0-9a-fA-F]{64}) [ *](?<p>.+?)\s*\z', $script:UpCI)
    if (-not $m.Success) { $invalid.Add($line); continue }
    $p = $m.Groups['p'].Value -replace '\A\./', ''
    if (-not (Test-SafeRelativePath $p)) { $invalid.Add($line); continue }
    $entries.Add([pscustomobject]@{ Hash = $m.Groups['h'].Value.ToLowerInvariant(); Path = $p })
  }
  return @{ Entries = $entries.ToArray(); Invalid = $invalid.ToArray() }
}

# First token of a single-file checksum (.sha256) file: "<hash> *<name>" or "<hash>  <name>". Returns @{ Hash; Name } or $null.
function Read-Sha256File([string]$Text) {
  if ([string]::IsNullOrWhiteSpace($Text)) { return $null }
  $m = [regex]::Match($Text.Trim(), '\A(?<h>[0-9a-fA-F]{64})(\s+\*?(?<n>[^\r\n]+))?', $script:UpCI)
  if (-not $m.Success) { return $null }
  $name = ''
  if ($m.Groups['n'].Success) { $name = $m.Groups['n'].Value.Trim() }
  return @{ Hash = $m.Groups['h'].Value.ToLowerInvariant(); Name = $name }
}

function Test-CommitSha([string]$Sha) {
  if ($null -eq $Sha) { return $false }
  return [regex]::IsMatch($Sha, '\A[0-9a-f]{40}\z')
}

# Backend, admin (same zip as the backend) and installer must come from the SAME commit (package manifest, backend manifest, desktop manifest). Returns the list of problems (empty = consistent).
function Test-CommitConsistency([string]$PackageCommit, [string]$BackendCommit, [string]$DesktopCommit) {
  $problems = New-Object System.Collections.Generic.List[string]
  foreach ($p in @(@('package-manifest.json', $PackageCommit), @('backend-manifest.json', $BackendCommit), @('desktop manifest.json', $DesktopCommit))) {
    if (-not (Test-CommitSha ([string]$p[1]))) { $problems.Add("$($p[0]) has no valid 40-character lower-case commit id") }
  }
  if ($problems.Count -eq 0) {
    if ($PackageCommit -ne $BackendCommit) { $problems.Add("backend commit $BackendCommit differs from the package commit $PackageCommit") }
    if ($PackageCommit -ne $DesktopCommit) { $problems.Add("installer commit $DesktopCommit differs from the package commit $PackageCommit") }
  }
  return $problems.ToArray()
}

# ---- database output parsing --------------------------------------------------------------------------------------------------------------------------------------------

# PostgreSQL database names this tool will pass to command lines and file names.
function Test-PgDatabaseName([string]$Name) {
  if ($null -eq $Name) { return $false }
  return [regex]::IsMatch($Name, '\A[A-Za-z_][A-Za-z0-9_]{0,62}\z')
}

# Highest "version" from psql -At -F "|" output of "SELECT version, name FROM migration_journal ORDER BY version". Throws on malformed output; 0 for no rows.
function Get-HighestMigrationVersion([string[]]$Lines) {
  $max = 0
  foreach ($l in $Lines) {
    if ([string]::IsNullOrWhiteSpace($l)) { continue }
    $m = [regex]::Match($l, '\A(?<v>[0-9]{1,6})\|')
    if (-not $m.Success) { throw "unexpected migration_journal row: '$l'" }
    $v = [int]$m.Groups['v'].Value
    if ($v -gt $max) { $max = $v }
  }
  return $max
}

# Company ids (32 hex, "N" format) from credential file names (<id>.<ext>) of the company credential directory.
function Get-CompanyIdsFromFileNames([string[]]$Names) {
  $ids = New-Object System.Collections.Generic.List[string]
  foreach ($n in $Names) { $m = [regex]::Match([string]$n, '\A(?<id>[0-9a-f]{32})\.[A-Za-z0-9]+\z', $script:UpCI); if ($m.Success -and -not $ids.Contains($m.Groups['id'].Value)) { $ids.Add($m.Groups['id'].Value) } }
  return $ids.ToArray()
}

# Company ids printed by Hasm.Admin ("Company <guid>: Status", "company:<id>: VERIFIED"), normalised to the 32-hex "N" format.
function Get-CompanyIdsFromOutput([string]$Text) {
  $ids = New-Object System.Collections.Generic.List[string]
  if ([string]::IsNullOrEmpty($Text)) { return $ids.ToArray() }
  foreach ($m in [regex]::Matches($Text, '(?im)\bcompany[ :]\s*(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})\b')) {
    $n = ($m.Groups['id'].Value -replace '-', '').ToLowerInvariant()
    if (-not $ids.Contains($n)) { $ids.Add($n) }
  }
  return $ids.ToArray()
}

# audit-readiness is accepted only with exit code 0 AND the COMPLETE line AND no "NOT VERIFIED" stream.
function Test-AuditReadinessComplete([string]$Text, [int]$ExitCode) {
  if ($ExitCode -ne 0) { return $false }
  if ([string]::IsNullOrEmpty($Text)) { return $false }
  if ($Text -notmatch 'Audit readiness: COMPLETE') { return $false }
  if ($Text -match 'NOT VERIFIED') { return $false }
  return $true
}

# robocopy: exit codes 0-7 are success, 8 or more is a failure.
function Test-RobocopyOk([int]$ExitCode) { return ($ExitCode -ge 0 -and $ExitCode -lt 8) }

# Rollback database restore needs the operator to type the exact, sorted, comma separated database list.
function Test-RestoreConfirmation([string[]]$DatabaseNames, [string]$Typed) {
  if ($null -eq $Typed -or $DatabaseNames.Count -eq 0) { return $false }
  $expected = (($DatabaseNames | Sort-Object -CaseSensitive) -join ',')
  return ($Typed.Trim() -ceq $expected)
}

# ---- state file ---------------------------------------------------------------------------------------------------------------------------------------------------------

function New-UpgradeState([string]$Stamp, [string]$InstallDir, [string]$BackupDir) {
  return @{ version = 1; stamp = $Stamp; installDir = $InstallDir; backupDir = $BackupDir; startedAt = (Get-Date).ToUniversalTime().ToString('o'); steps = @(); values = @{} }
}
function Add-UpgradeStep([hashtable]$State, [string]$Name, [string]$Detail = '') {
  $State.steps = @($State.steps) + @(@{ name = $Name; at = (Get-Date).ToUniversalTime().ToString('o'); detail = $Detail })
}
function Test-UpgradeStepDone([hashtable]$State, [string]$Name) {
  foreach ($s in @($State.steps)) { if ($s.name -eq $Name) { return $true } }
  return $false
}
function ConvertTo-UpgradeStateJson([hashtable]$State) { return (ConvertTo-Json -InputObject $State -Depth 8) }
# Reads a state JSON back into a hashtable with steps (array of hashtables) and values.
function ConvertFrom-UpgradeStateJson([string]$Json) {
  $o = ConvertFrom-Json -InputObject $Json
  $steps = @()
  if ($o.PSObject.Properties['steps']) { foreach ($s in @($o.steps)) { $steps += @(@{ name = [string]$s.name; at = [string]$s.at; detail = [string]$s.detail }) } }
  $values = @{}
  if ($o.PSObject.Properties['values'] -and $null -ne $o.values) { foreach ($p in $o.values.PSObject.Properties) { $values[$p.Name] = $p.Value } }
  return @{ version = [int]$o.version; stamp = [string]$o.stamp; installDir = [string]$o.installDir; backupDir = [string]$o.backupDir; startedAt = [string]$o.startedAt; steps = $steps; values = $values }
}

# ---- plan rendering (Preflight prints this; nothing is changed) --------------------------------------------------------------------------------------------------------

# Renders the plan from a context hashtable. Contains no secret by construction (only names, ports, paths and counts).
function Format-UpgradePlan([hashtable]$Ctx) {
  $l = New-Object System.Collections.Generic.List[string]
  $l.Add('PLAN (Preflight changes NOTHING; -Upgrade would perform these steps in this order):')
  $l.Add("  install dir          : $($Ctx.InstallDir)")
  $l.Add("  new package          : $($Ctx.PackageRoot) (commit $($Ctx.PackageCommit))")
  $l.Add("  PostgreSQL           : $($Ctx.PgHost):$($Ctx.PgPort) (isolated HASM instance; port 5432 is refused outright)")
  $l.Add("  databases            : $($Ctx.Databases -join ', ')")
  $l.Add("  companies            : $($Ctx.CompanyIds -join ', ')")
  $l.Add("  backup folder        : $($Ctx.BackupDir)")
  $l.Add("  throwaway restore    : new data dir, port $($Ctx.ThrowawayPort), removed afterwards")
  $l.Add("  launch              : $($Ctx.Launch)")
  $l.Add("  CORS                 : $($Ctx.CorsSummary)")
  $steps = @(
    'confirm (unless -Force)', 'create + lock down the backup folder (icacls), start the transcript and the state file',
    'stop the API and close the desktop app', 'verify no other connections on the HASM databases',
    'pg_dump -Fc of every HASM database, robocopy /COPY:DATS of key/credential/checkpoint/attachment dirs and old binaries, SHA256 manifest, pg_restore --list',
    'restore ALL dumps into the throwaway instance and compare migration journals (abort on any failure BEFORE touching the live databases)',
    'extract the new backend and admin to staging folders and verify them against the package manifest',
    'old-tool audit-verify (system, every company, business) must exit 0; new-tool audit-readiness recorded (information)',
    'CORS list-form fix in the launch config (only after the backup; origins are never silently dropped)',
    'new Hasm.Admin: init-system-db, migrate-companies, grant-system-runtime, grant-company-runtime <id> (no --rotate-credential), audit-readiness must be COMPLETE (exit 0)',
    'switch binaries by rename (backend.old-<stamp>, admin.old-<stamp> are kept)', 'silent install of the desktop installer (confirmation unless -Force)',
    'start the API with the existing secure configuration from a NON-elevated shell (an elevated shell defers this step to -StartApi); /api/v1/health, /health/ready, database connectivity, audit-verify system/company/business exit 0')
  for ($i = 0; $i -lt $steps.Count; $i++) { $l.Add(('  {0,2}. {1}' -f ($i + 1), $steps[$i])) }
  $l.Add('Never done by this tool: key generation, audit baseline, user/company/admin creation, --rotate-credential, dropping any database, touching port 5432.')
  return $l.ToArray()
}

# ---- process helpers (pure) ---------------------------------------------------------------------------------------------------------------------------------------------

function Quote-UpgradeArg([string]$a) {
  if ($a -ne '' -and $a -notmatch '[\s"]') { return $a }
  # CommandLineToArgvW rules: backslashes before a quote are doubled (and the quote escaped); backslashes before the closing quote are doubled.
  $sb = New-Object System.Text.StringBuilder
  [void]$sb.Append('"')
  $bs = 0
  foreach ($c in $a.ToCharArray()) {
    if ($c -eq '\') { $bs++; continue }
    if ($c -eq '"') { [void]$sb.Append([char]92, 2 * $bs + 1); [void]$sb.Append('"'); $bs = 0; continue }
    if ($bs -gt 0) { [void]$sb.Append([char]92, $bs); $bs = 0 }
    [void]$sb.Append($c)
  }
  if ($bs -gt 0) { [void]$sb.Append([char]92, 2 * $bs) }
  [void]$sb.Append('"')
  return $sb.ToString()
}

# Minimal inherited environment; callers add exactly what the process needs (same list as setup-test-environment.ps1).
function New-UpgradeCleanEnv([hashtable]$Extra, [hashtable]$Parent) {
  $keep = @('PATH', 'PATHEXT', 'SystemRoot', 'SystemDrive', 'windir', 'ComSpec', 'TEMP', 'TMP', 'USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'ProgramData', 'ProgramFiles', 'ProgramW6432', 'COMPUTERNAME', 'USERNAME', 'OS', 'PROCESSOR_ARCHITECTURE', 'NUMBER_OF_PROCESSORS')
  $e = @{}
  foreach ($k in $keep) { if ($Parent.ContainsKey($k) -and $null -ne $Parent[$k]) { $e[$k] = [string]$Parent[$k] } }
  foreach ($k in $Extra.Keys) { $e[$k] = [string]$Extra[$k] }
  return $e
}

# Maps the configured Hasm__Database__SslMode to a libpq sslmode for psql/pg_dump. Unknown or absent = verify-full (the strict default).
function ConvertTo-LibpqSslMode([string]$Configured) {
  switch -Regex ($(if ($null -eq $Configured) { '' } else { $Configured.Trim().ToLowerInvariant() })) {
    '\Adisable\z' { return 'disable' }
    '\Aprefer\z' { return 'prefer' }
    '\Arequire\z' { return 'require' }
    '\Averify-?ca\z' { return 'verify-ca' }
    default { return 'verify-full' }
  }
}


# ---- additional pure helpers (path safety, SQL text, rollback keys, file encodings) ------------------------------------------------------------------------------------

function ConvertTo-WinPathKey([string]$Path) { return (($Path -replace '/', '\').TrimEnd('\')).ToLowerInvariant() }

# True when $Child equals $Parent or lies below it (a path separator is required: C:\HASM-Preview2 is NOT under C:\HASM-Preview). Absolute drive paths only.
function Test-PathUnder([string]$Child, [string]$Parent) {
  if ([string]::IsNullOrWhiteSpace($Child) -or [string]::IsNullOrWhiteSpace($Parent)) { return $false }
  $c = ConvertTo-WinPathKey $Child; $p = ConvertTo-WinPathKey $Parent
  return ($c -eq $p -or $c.StartsWith($p + '\'))
}

# A folder this tool may re-permission (backup folder, throwaway folder): an absolute drive path, not a drive root or UNC share root, and neither equal to, inside nor a parent of any protected folder
# (install dir, work dir, key/credential/checkpoint/attachment folders, the Windows folder). Returns the problem text, or $null when the folder is acceptable.
function Test-SafeNewFolder([string]$Path, [string[]]$Protected) {
  if ([string]::IsNullOrWhiteSpace($Path) -or $Path -notmatch '\A[A-Za-z]:[\\/]') { return 'not an absolute drive path' }
  $k = ConvertTo-WinPathKey $Path
  if ($k -match '\A[a-z]:\z') { return 'a drive root' }
  if ($k -match '(\A|\\)\.\.(\\|\z)') { return 'contains a .. segment' }
  foreach ($q in $Protected) {
    if ([string]::IsNullOrWhiteSpace($q)) { continue }
    $pk = ConvertTo-WinPathKey $q
    if ($k -eq $pk -or $k.StartsWith($pk + '\')) { return "equal to or inside the protected folder '$q'" }
    if ($pk.StartsWith($k + '\')) { return "a parent of the protected folder '$q'" }
  }
  return $null
}

# CREATE DATABASE for a restore target: template0 with the source encoding and locale (like the code's own PgBackupTool), every value validated before it reaches SQL.
function New-CreateDatabaseSql([string]$Name, [string]$Encoding, [string]$Collate, [string]$Ctype) {
  if (-not (Test-PgDatabaseName $Name)) { throw "unsafe database name '$Name'" }
  if ($Encoding -notmatch '\A[A-Z0-9_]{2,20}\z') { throw "unsafe encoding name '$Encoding'" }
  foreach ($l in $Collate, $Ctype) { if ($l -notmatch '\A[A-Za-z0-9_.@ -]{1,64}\z') { throw "unsafe locale name '$l'" } }
  return ('CREATE DATABASE "' + $Name + "`" TEMPLATE template0 ENCODING '" + $Encoding + "' LC_COLLATE '" + $Collate + "' LC_CTYPE '" + $Ctype + "'")
}

# Company ids of the lines "Company <guid>: Migrated|UpToDate ..." of migrate-companies (never NotReady, Busy or Failed), 32-hex "N" format.
function Get-MigratedCompanyIds([string]$Text) {
  $ids = New-Object System.Collections.Generic.List[string]
  if ([string]::IsNullOrEmpty($Text)) { return $ids.ToArray() }
  foreach ($m in [regex]::Matches($Text, '(?im)^\s*Company\s+(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})\s*:\s*(Migrated|UpToDate)\b')) {
    $n = ($m.Groups['id'].Value -replace '-', '').ToLowerInvariant()
    if (-not $ids.Contains($n)) { $ids.Add($n) }
  }
  return $ids.ToArray()
}
function Test-CompanyIdText([string]$Id) { if ($null -eq $Id) { return $false }; return [regex]::IsMatch($Id, '\A[0-9a-f]{32}\z') }

# The state-file key under which the renamed old binary folder is recorded ('backend' -> 'oldBackend', 'admin' -> 'oldAdmin').
function Get-OldBinaryStateKey([string]$Name) {
  $map = @{ backend = 'oldBackend'; admin = 'oldAdmin' }
  if (-not $map.ContainsKey($Name)) { throw "unknown binary folder '$Name'" }
  return $map[$Name]
}

# Database restore in -Rollback is allowed only for a run that passed the restore verification AND started modifying (otherwise the live databases are untouched and must not be replaced).
function Test-RestoreAllowed([hashtable]$State) {
  return ((Test-UpgradeStepDone $State 'restore-verified') -and (Test-UpgradeStepDone $State 'config-and-acl-prepared'))
}

# Text encoding of a launch script from its bytes: BOM aware; BOM-less content is "utf8" when pure ASCII or valid UTF-8, "unknown" otherwise. SafeToRewrite = has a BOM or is pure ASCII
# (a BOM-less non-ASCII file would be re-read as ANSI/OEM by PowerShell 5.1 / cmd.exe, so it is never rewritten).
function Get-TextFileInfo([byte[]]$Bytes) {
  $nl = "`n"
  $text = ''
  $name = 'utf8'; $bom = $false
  if ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF) { $name = 'utf8bom'; $bom = $true; $text = [System.Text.Encoding]::UTF8.GetString($Bytes, 3, $Bytes.Length - 3) }
  elseif ($Bytes.Length -ge 2 -and $Bytes[0] -eq 0xFF -and $Bytes[1] -eq 0xFE) { $name = 'utf16le'; $bom = $true; $text = [System.Text.Encoding]::Unicode.GetString($Bytes, 2, $Bytes.Length - 2) }
  elseif ($Bytes.Length -ge 2 -and $Bytes[0] -eq 0xFE -and $Bytes[1] -eq 0xFF) { $name = 'utf16be'; $bom = $true; $text = [System.Text.Encoding]::BigEndianUnicode.GetString($Bytes, 2, $Bytes.Length - 2) }
  else { $text = [System.Text.Encoding]::ASCII.GetString($Bytes) }
  $ascii = $true
  if (-not $bom) { foreach ($b in $Bytes) { if ($b -ge 0x80) { $ascii = $false; break } } }
  if ($text.Contains("`r`n")) { $nl = "`r`n" }
  return @{ Encoding = $name; HasBom = $bom; Ascii = $ascii; NewLine = $nl; SafeToRewrite = ($bom -or $ascii) }
}
function Get-TextEncodingObject([string]$Name) {
  switch ($Name) {
    'utf8bom' { return (New-Object System.Text.UTF8Encoding($true)) }
    'utf16le' { return (New-Object System.Text.UnicodeEncoding($false, $true)) }
    'utf16be' { return (New-Object System.Text.UnicodeEncoding($true, $true)) }
    default { return (New-Object System.Text.UTF8Encoding($false)) }
  }
}


# The -StartApi command printed after a deferred API start: every non-empty (and non-zero) non-secret value of the named parameters, single-quoted with embedded apostrophes doubled.
function Format-StartApiCommand([string[]]$Names, [hashtable]$Values) {
  $c = '.\upgrade-hasm.ps1 -StartApi'
  foreach ($n in $Names) {
    if (-not $Values.ContainsKey($n)) { continue }
    $v = [string]$Values[$n]
    if ([string]::IsNullOrEmpty($v) -or $v -eq '0') { continue }
    $c += ' -' + $n + " '" + $v.Replace("'", "''") + "'"
  }
  return $c
}
