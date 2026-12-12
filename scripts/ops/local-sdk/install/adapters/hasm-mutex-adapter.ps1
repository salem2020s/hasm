<#
 PRODUCTION mutex adapter, protocol v1 (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 2). Holds the Windows named mutex Global\HASM-BuildLock-v1 for as long as this process
 lives (stdin EOF or process death releases it; the OS marks it abandoned for the next owner). It accepts ONLY that name: the dry-run probe of the owner's kit
 (Global\HASM-BuildLock-v1-Probe) and any other name are refused. Reports an abandoned mutex as a recovery event (acquired + abandoned=true). holder-info is
 non-authoritative (a small JSON file next to the install, never trusted for decisions). The broker feeds this exact text through -EncodedCommand after verifying its sha256
 against the release manifest. NOT VERIFIED on Windows from the Cloud environment: run Validate-HasmLocalSdk.ps1.
#>
$ErrorActionPreference = 'Stop'
$ProductionName = 'Global\HASM-BuildLock-v1'
$InfoFile = Join-Path $env:ProgramData 'HASM-AgentSDK\buildlock-holder.json'
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | ConvertTo-Json -Compress -Depth 5)); [Console]::Out.Flush() }
$mutex = $null
function Test-Name([string]$n) { return ($n -ceq $ProductionName) }
function Try-Acquire([string]$name, [int]$timeoutMs) {
  $created = $false
  $m = New-Object System.Threading.Mutex($false, $name, [ref]$created)
  $abandoned = $false
  try { $ok = $m.WaitOne($timeoutMs) } catch [System.Threading.AbandonedMutexException] { $ok = $true; $abandoned = $true }   # previous holder died: we own it now (a recovery event)
  if ($ok) { return @{ mutex = $m; abandoned = $abandoned } } else { $m.Dispose(); return $null }
}
function Write-Info([string]$holder) {
  try { New-Item -ItemType Directory -Force -Path (Split-Path $InfoFile) | Out-Null; @{ holder = $holder; pid = $PID; since = (Get-Date).ToUniversalTime().ToString('o') } | ConvertTo-Json -Compress | Set-Content -LiteralPath $InfoFile -Encoding UTF8 } catch { }
}
function Clear-Info { try { Remove-Item -LiteralPath $InfoFile -Force -ErrorAction SilentlyContinue } catch { } }
while (($line = [Console]::In.ReadLine()) -ne $null) {
  if ($line.Length -gt 4096) { Out @{ status = 'error'; error = 'line too long' }; exit 3 }
  try { $req = $line | ConvertFrom-Json } catch { Out @{ status = 'error'; error = 'invalid json' }; exit 3 }
  switch ($req.op) {
    'acquire' {
      if (-not (Test-Name ([string]$req.name))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      if ($null -ne $mutex) { Out @{ status = 'error'; error = 'already holding' }; exit 3 }
      $r = Try-Acquire $req.name ([int]$req.timeout_ms)
      if ($null -eq $r) { Out @{ status = 'busy' }; exit 0 }
      $mutex = $r.mutex
      Write-Info ([string]$req.holder)
      Out @{ status = 'acquired'; owner_pid = $PID; abandoned = [bool]$r.abandoned }
    }
    'release' { if ($mutex) { Clear-Info; $mutex.ReleaseMutex(); $mutex.Dispose(); $mutex = $null }; Out @{ status = 'released' }; exit 0 }
    'probe' {
      if (-not (Test-Name ([string]$req.name))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      $r = Try-Acquire $req.name 0
      if ($null -eq $r) { Out @{ status = 'busy' } } else { $r.mutex.ReleaseMutex(); $r.mutex.Dispose(); Out @{ status = 'free' } }
      exit 0
    }
    'info' {
      if (-not (Test-Name ([string]$req.name))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      $info = $null
      if (Test-Path -LiteralPath $InfoFile) { try { $info = Get-Content -Raw -LiteralPath $InfoFile | ConvertFrom-Json } catch { $info = $null } }
      Out @{ status = 'info'; info = $info }; exit 0
    }
    default { Out @{ status = 'error'; error = 'unknown op' }; exit 3 }
  }
}
if ($mutex) { Clear-Info; $mutex.ReleaseMutex(); $mutex.Dispose() }   # stdin EOF: release
