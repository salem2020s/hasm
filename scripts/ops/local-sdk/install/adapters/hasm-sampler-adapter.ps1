<#
 Windows HOST sampler adapter, protocol v1 (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 2). Reads Windows performance counters only: it executes nothing from the kit and
 takes no path argument. Output: ts, host{cpu_pct, ram_free_gib, disk_free_gib}; the broker adds the WSL VM facts itself from /proc. Any missing value fails closed.
 The broker feeds this exact text through -EncodedCommand after verifying its sha256 against the release manifest. NOT VERIFIED on Windows from the Cloud environment.
#>
# Review NEW-M3: system module path only, strict mode, fully-qualified cmdlets of signed Microsoft modules (see the mutex adapter).
$env:PSModulePath = [System.IO.Path]::Combine($PSHOME, 'Modules')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | Microsoft.PowerShell.Utility\ConvertTo-Json -Compress -Depth 6)); [Console]::Out.Flush() }
$line = [Console]::In.ReadLine()
try { $req = $line | Microsoft.PowerShell.Utility\ConvertFrom-Json; if ($req.op -ne 'sample') { throw 'unknown op' } } catch { Out @{ status = 'error'; error = 'bad request' }; exit 3 }
try {
  # Locale-independent (audit F-05): CIM class and property names are not localized, unlike the Get-Counter paths. Two reads one second apart; the second is used.
  $null = CimCmdlets\Get-CimInstance -ClassName Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'"
  Microsoft.PowerShell.Utility\Start-Sleep -Seconds 1
  $cpuObj = CimCmdlets\Get-CimInstance -ClassName Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'"
  $cpu = if ($null -eq $cpuObj) { $null } else { @($cpuObj)[0].PercentProcessorTime }
  $os = CimCmdlets\Get-CimInstance Win32_OperatingSystem
  $disk = (Microsoft.PowerShell.Management\Get-PSDrive -Name C).Free / 1GB
  $freeGib = $os.FreePhysicalMemory / 1MB
  if ($null -eq $cpu -or $null -eq $freeGib -or $null -eq $disk) { throw 'a counter returned no value' }
  Out @{ status = 'ok'; ts = [DateTime]::UtcNow.ToString('o'); host = @{ cpu_pct = [math]::Round($cpu, 1); ram_free_gib = [math]::Round($freeGib, 2); disk_free_gib = [math]::Round($disk, 1) } }
} catch { Out @{ status = 'error'; error = $_.Exception.Message }; exit 3 }
