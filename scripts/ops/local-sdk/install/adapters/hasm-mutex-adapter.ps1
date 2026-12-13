<#
 PRODUCTION mutex adapter, protocol v1 (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 2). Holds the Windows named mutex Global\HASM-BuildLock-v1 for as long as this process
 lives (stdin EOF or process death releases it; the OS marks it abandoned for the next owner). It accepts ONLY that name: the dry-run probe of the owner's kit
 (Global\HASM-BuildLock-v1-Probe) and any other name are refused. Reports an abandoned mutex as a recovery event (acquired + abandoned=true). holder-info is
 non-authoritative (a small JSON file next to the install, never trusted for decisions). The broker feeds this exact text through -EncodedCommand after verifying its sha256
 against the release manifest. NOT VERIFIED on Windows from the Cloud environment: run Validate-HasmLocalSdk.ps1.
#>
# Review NEW-M3: the module search path is the system one only (no user-writable Documents\WindowsPowerShell\Modules), strict mode, and only fully-qualified cmdlets of the signed
# Microsoft.PowerShell.* modules or .NET APIs are used, so a planted module cannot shadow a command. Started with -NoProfile -ExecutionPolicy AllSigned from hash-pinned bytes.
$env:PSModulePath = [System.IO.Path]::Combine($PSHOME, 'Modules')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProductionName = 'Global\HASM-BuildLock-v1'
$InfoFile = [System.IO.Path]::Combine($env:ProgramData, 'HASM-AgentSDK', 'buildlock-holder.json')
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | Microsoft.PowerShell.Utility\ConvertTo-Json -Compress -Depth 5)); [Console]::Out.Flush() }
$mutex = $null
function Prop($o, [string]$n) { if ($null -eq $o) { return $null }; $p = $o.PSObject.Properties[$n]; if ($null -eq $p) { return $null }; return $p.Value }   # StrictMode-safe read (audit F-13)
function IsProductionName([string]$n) { return ($n -ceq $ProductionName) }
function TryAcquireMutex([string]$name, [int]$timeoutMs) {
  $created = $false
  $m = Microsoft.PowerShell.Utility\New-Object System.Threading.Mutex($false, $name, [ref]$created)
  $abandoned = $false
  try { $ok = $m.WaitOne($timeoutMs) } catch [System.Threading.AbandonedMutexException] { $ok = $true; $abandoned = $true }   # previous holder died: we own it now (a recovery event)
  if ($ok) { return @{ mutex = $m; abandoned = $abandoned } } else { $m.Dispose(); return $null }
}
function WriteHolderInfo([string]$holder) {
  try { [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($InfoFile)) | Microsoft.PowerShell.Core\Out-Null; [System.IO.File]::WriteAllText($InfoFile, (@{ holder = $holder; pid = $PID; since = [DateTime]::UtcNow.ToString('o') } | Microsoft.PowerShell.Utility\ConvertTo-Json -Compress)) } catch { }
}
# stale_holder_info: NON-AUTHORITATIVE hint (never influences acquiring). A clean release deletes the info file, so a file that is still present when WE have just acquired
# names a previous holder that did not release cleanly. True when that file names a pid that is no longer running. Best effort: a reused pid is detected only when that
# process started after the recorded 'since' time; an unreadable file or any error gives false. The kernel flag 'abandoned' stays the truth (it is reported only while another handle keeps the mutex object alive).
function StaleHolderInfo {
  try {
    if (-not [System.IO.File]::Exists($InfoFile)) { return $false }
    $i = [System.IO.File]::ReadAllText($InfoFile) | Microsoft.PowerShell.Utility\ConvertFrom-Json
    $hp = Prop $i 'pid'; if ($null -eq $hp) { return $false }
    $hpid = [int]$hp
    try { $proc = [System.Diagnostics.Process]::GetProcessById($hpid) } catch { return $true }   # no such process: the holder is gone
    try {
      $since = Prop $i 'since'
      if ($null -ne $since -and $proc.StartTime.ToUniversalTime() -gt ([DateTime]::Parse([string]$since, [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::RoundtripKind)).ToUniversalTime().AddSeconds(2)) { return $true }   # pid reused by a younger process
    } catch { }
    return $false
  } catch { return $false }
}
function ClearHolderInfo { try { [System.IO.File]::Delete($InfoFile) } catch { } }
while (($line = [Console]::In.ReadLine()) -ne $null) {
  if ($line.Length -gt 4096) { Out @{ status = 'error'; error = 'line too long' }; exit 3 }
  try { $req = $line | Microsoft.PowerShell.Utility\ConvertFrom-Json } catch { Out @{ status = 'error'; error = 'invalid json' }; exit 3 }
  switch (Prop $req 'op') {
    'acquire' {
      if (-not (IsProductionName ([string](Prop $req 'name')))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      if ($null -ne $mutex) { Out @{ status = 'error'; error = 'already holding' }; exit 3 }
      if ($null -eq (Prop $req 'timeout_ms') -or $null -eq (Prop $req 'holder')) { Out @{ status = 'error'; error = 'timeout_ms and holder are required' }; exit 3 }
      $r = TryAcquireMutex ([string](Prop $req 'name')) ([int](Prop $req 'timeout_ms'))
      if ($null -eq $r) { Out @{ status = 'busy' }; exit 0 }
      $mutex = $r.mutex
      $stale = StaleHolderInfo      # read BEFORE WriteHolderInfo overwrites the file; a hint only
      WriteHolderInfo ([string](Prop $req 'holder'))
      Out @{ status = 'acquired'; owner_pid = $PID; abandoned = [bool]$r.abandoned; stale_holder_info = [bool]$stale }
    }
    'release' { if ($mutex) { ClearHolderInfo; $mutex.ReleaseMutex(); $mutex.Dispose(); $mutex = $null }; Out @{ status = 'released' }; exit 0 }
    'probe' {
      if (-not (IsProductionName ([string](Prop $req 'name')))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      $r = TryAcquireMutex ([string](Prop $req 'name')) 0
      if ($null -eq $r) { Out @{ status = 'busy' } } else { $r.mutex.ReleaseMutex(); $r.mutex.Dispose(); Out @{ status = 'free' } }
      exit 0
    }
    'info' {
      if (-not (IsProductionName ([string](Prop $req 'name')))) { Out @{ status = 'error'; error = 'only the production mutex name is accepted' }; exit 3 }
      $info = $null
      if ([System.IO.File]::Exists($InfoFile)) { try { $info = [System.IO.File]::ReadAllText($InfoFile) | Microsoft.PowerShell.Utility\ConvertFrom-Json } catch { $info = $null } }
      Out @{ status = 'info'; info = $info }; exit 0
    }
    default { Out @{ status = 'error'; error = 'unknown op' }; exit 3 }
  }
}
if ($mutex) { ClearHolderInfo; $mutex.ReleaseMutex(); $mutex.Dispose() }   # stdin EOF: release
