<#
 Protocol v1 ADAPTER for the owner's named mutex (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 3). It adds nothing but the JSON line protocol around a
 System.Threading.Mutex with the SAME name the owner's kit uses (default Global\HASM-AgentSDK-BuildLock). It holds the mutex while the process lives;
 process death or stdin EOF releases it (the OS abandons the mutex). NOT VERIFIED on Windows from the Cloud environment: run Validate-HasmLocalSdk.ps1.
#>
$ErrorActionPreference = 'Stop'
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | ConvertTo-Json -Compress -Depth 5)); [Console]::Out.Flush() }
$mutex = $null
function Try-Acquire([string]$name, [int]$timeoutMs) {
  $created = $false
  $m = New-Object System.Threading.Mutex($false, $name, [ref]$created)
  try { $ok = $m.WaitOne($timeoutMs) } catch [System.Threading.AbandonedMutexException] { $ok = $true }   # previous holder died: we own it now
  if ($ok) { return $m } else { $m.Dispose(); return $null }
}
while (($line = [Console]::In.ReadLine()) -ne $null) {
  if ($line.Length -gt 4096) { Out @{ status = 'error'; error = 'line too long' }; exit 3 }
  try { $req = $line | ConvertFrom-Json } catch { Out @{ status = 'error'; error = 'invalid json' }; exit 3 }
  switch ($req.op) {
    'acquire' {
      if ($req.name -notmatch '^Global\\[A-Za-z0-9._-]{1,100}$') { Out @{ status = 'error'; error = 'bad name' }; exit 3 }
      $mutex = Try-Acquire $req.name ([int]$req.timeout_ms)
      if ($null -eq $mutex) { Out @{ status = 'busy' }; exit 0 }
      Out @{ status = 'acquired'; owner_pid = $PID }
    }
    'release' { if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose(); $mutex = $null }; Out @{ status = 'released' }; exit 0 }
    'probe' {
      $m = Try-Acquire $req.name 0
      if ($null -eq $m) { Out @{ status = 'busy' } } else { $m.ReleaseMutex(); $m.Dispose(); Out @{ status = 'free' } }
      exit 0
    }
    'info' { Out @{ status = 'unsupported' }; exit 0 }
    default { Out @{ status = 'error'; error = 'unknown op' }; exit 3 }
  }
}
if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() }   # stdin EOF: release
