# Contract test of the native-command helpers (HasmSdkNative.ps1 via HasmSdkCommon.ps1) against a stub wsl.exe on PATH. Runs under pwsh; Windows PowerShell 5.1 is NOT VERIFIED here.
param([string]$Install)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $Install 'HasmSdkCommon.ps1')
$fails = New-Object System.Collections.Generic.List[string]
function Check([string]$Name, [bool]$Ok, $Detail = '') { if (-not $Ok) { $fails.Add("$Name :: $Detail") } }

# F-03: stderr output and a non-zero exit code never throw under 'Stop'; stdout and stderr stay separate
$env:STUB_MODE = 'noisy'
$r = Invoke-WslCapture 'D' 'root' @('/bin/x')
Check 'noisy.exit' ($r.ExitCode -eq 3 -and $global:LASTEXITCODE -eq 3) "$($r.ExitCode)"
Check 'noisy.out' ((@($r.Out) -join '|') -eq 'out1') (@($r.Out) -join '|')
Check 'noisy.err' ((@($r.Err) -join '|') -eq 'err1') (@($r.Err) -join '|')
$o = @(Invoke-Wsl 'D' 'root' @('/bin/x') 6>&1 | ForEach-Object { [string]$_ })
Check 'invoke-wsl.pipeline' (($o -contains 'out1') -and ($o -contains 'err1') -and ($global:LASTEXITCODE -eq 3)) ($o -join '|')

# argument quoting round trip (spaces, quotes, trailing backslash, empty)
$env:STUB_MODE = 'argv'
$r = Invoke-WslCapture '' '' @('a b', 'say "hi"', 'C:\dir with space\', '', 'plain')
$got = (@($r.Out) -join '|')
Check 'argv.quote' ($got -eq '[--exec]|[a b]|[say "hi"]|[C:\dir with space\]|[]|[plain]') $got

# F-09: NULs and warning lines before the path / the JSON
$env:STUB_MODE = 'wslpath'
Check 'wslpath.last-line' ((ConvertTo-WslPath 'D' 'C:\HASM\x') -eq '/mnt/c/HASM/x') (ConvertTo-WslPath 'D' 'C:\HASM\x')
$env:STUB_MODE = 'wslpath_bad'
$t = $false; try { ConvertTo-WslPath 'D' 'C:\x' | Out-Null } catch { $t = $true }
Check 'wslpath.rejects-non-path' $t
$env:STUB_MODE = 'manifest'
$m = Get-AdapterManifest 'D'
Check 'manifest.parse' ($m.files.PSObject.Properties['a.ps1'].Value -eq 'abc')
$env:STUB_MODE = 'manifest_bad'
$t = $false; try { Get-AdapterManifest 'D' | Out-Null } catch { $t = $true }
Check 'manifest.rejects-non-json' $t

# F-02/F-13/F-14: StrictMode-safe property access
$chk = [pscustomobject]@{ id = 'a'; ok = $true; detail = 'd' }
Check 'prop.missing' ($null -eq (Get-PropOrDefault $chk 'status' $null) -and (Get-PropOrDefault $chk 'ok' $false) -eq $true)
$e = '{}' | ConvertFrom-Json
Check 'propnames.empty' ((@(Get-PropNames $e)).Count -eq 0)
Check 'propnames.some' ((@(Get-PropNames $chk)) -join ',' -eq 'id,ok,detail')
Check 'propnames.null' ((@(Get-PropNames $null)).Count -eq 0)

# F-08 hint
$env:STUB_MODE = 'id_nogroup'; $h = Get-WslGroupHint 'Ubuntu-24.04'
Check 'hint.shown' ($h -match 'wsl\.exe --terminate Ubuntu-24\.04') $h
$env:STUB_MODE = 'id_group'; $h = Get-WslGroupHint 'Ubuntu-24.04'
Check 'hint.silent' ($h -eq '') $h

# L4: -Live shows stdout and stderr lines in arrival order WHILE the command runs (the JSON line is collected, not echoed); the returned objects are the same as in the buffered mode
$env:STUB_MODE = 'live'
$o = @(Invoke-WslCapture 'D' 'root' @('/bin/x') -Live 6>&1 | ForEach-Object { [string]$_ })
$shown = @($o | Where-Object { $_ -match '^(a1|e1|a2|e2)$' }) -join '|'
Check 'live.order' ($shown -eq 'a1|e1|a2|e2') $shown
Check 'live.json-not-echoed' (@($o | Where-Object { $_ -eq '{"schema":"x"}' }).Count -eq 0) ($o -join '|')
$r = Invoke-WslCapture 'D' 'root' @('/bin/x') -Live 6>$null
Check 'live.result' (($r.ExitCode -eq 4) -and ((@($r.Out) -join '|') -eq 'a1|a2|{"schema":"x"}') -and ((@($r.Err) -join '|') -eq 'e1|e2')) ((@($r.Out) -join '|') + ' / ' + (@($r.Err) -join '|') + ' / ' + $r.ExitCode)
$null = Invoke-Wsl 'D' 'root' @('/bin/x') -Live 6>$null
Check 'live.invoke-wsl-exit' ($global:LASTEXITCODE -eq 4) "$($global:LASTEXITCODE)"

if ($fails.Count -gt 0) { $fails | ForEach-Object { Write-Output "FAIL $_" }; exit 1 }
Write-Output 'OK'
