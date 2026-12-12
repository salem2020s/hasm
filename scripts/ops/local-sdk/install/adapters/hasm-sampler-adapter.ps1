<#
 Windows HOST sampler adapter, protocol v1 (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 2). Reads Windows performance counters only: it executes nothing from the kit and
 takes no path argument. Output: ts, host{cpu_pct, ram_free_gib, disk_free_gib}; the broker adds the WSL VM facts itself from /proc. Any missing value fails closed.
 The broker feeds this exact text through -EncodedCommand after verifying its sha256 against the release manifest. NOT VERIFIED on Windows from the Cloud environment.
#>
$ErrorActionPreference = 'Stop'
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | ConvertTo-Json -Compress -Depth 6)); [Console]::Out.Flush() }
$line = [Console]::In.ReadLine()
try { $req = $line | ConvertFrom-Json; if ($req.op -ne 'sample') { throw 'unknown op' } } catch { Out @{ status = 'error'; error = 'bad request' }; exit 3 }
try {
  $cpu = (Get-Counter '\Processor(_Total)\% Processor Time' -SampleInterval 1 -MaxSamples 2).CounterSamples[-1].CookedValue
  $os = Get-CimInstance Win32_OperatingSystem
  $disk = (Get-PSDrive -Name C).Free / 1GB
  $freeGib = $os.FreePhysicalMemory / 1MB
  if ($null -eq $cpu -or $null -eq $freeGib -or $null -eq $disk) { throw 'a counter returned no value' }
  Out @{ status = 'ok'; ts = (Get-Date).ToUniversalTime().ToString('o'); host = @{ cpu_pct = [math]::Round($cpu, 1); ram_free_gib = [math]::Round($freeGib, 2); disk_free_gib = [math]::Round($disk, 1) } }
} catch { Out @{ status = 'error'; error = $_.Exception.Message }; exit 3 }
