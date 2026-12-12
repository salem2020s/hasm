<#
 Protocol v1 sampler ADAPTER (docs/LOCAL-SDK-EXECUTION-DESIGN.md section 4). With -KitSampler <script> it runs the owner's existing sampler/preflight (never
 re-implemented) and maps its JSON output; without it, it reads Windows performance counters directly. Output fields: ts, cpu_pct, ram_available_gib, pressure,
 host{cpu_pct,ram_free_gib,disk_free_gib}. Any missing value fails closed (error). NOT VERIFIED on Windows from the Cloud environment.
#>
param([string]$KitSampler = '')
$ErrorActionPreference = 'Stop'
function Out($o) { $o['v'] = 1; [Console]::Out.WriteLine(($o | ConvertTo-Json -Compress -Depth 6)); [Console]::Out.Flush() }
$line = [Console]::In.ReadLine()
try { $req = $line | ConvertFrom-Json; if ($req.op -ne 'sample') { throw 'unknown op' } } catch { Out @{ status = 'error'; error = 'bad request' }; exit 3 }
try {
  if ($KitSampler) {
    $raw = & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $KitSampler 2>&1 | Out-String
    $k = $raw | ConvertFrom-Json
    foreach ($f in 'cpu_pct','ram_available_gib','host') { if ($null -eq $k.$f) { throw "kit sampler output lacks $f (adapter mapping needs the kit to emit protocol v1 field names)" } }
    $s = @{ status = 'ok'; ts = (Get-Date).ToUniversalTime().ToString('o'); cpu_pct = [double]$k.cpu_pct; ram_available_gib = [double]$k.ram_available_gib; pressure = [bool]$k.pressure; host = @{ cpu_pct = [double]$k.host.cpu_pct; ram_free_gib = [double]$k.host.ram_free_gib; disk_free_gib = [double]$k.host.disk_free_gib } }
  } else {
    $cpu = (Get-Counter '\Processor(_Total)\% Processor Time' -SampleInterval 1 -MaxSamples 2).CounterSamples[-1].CookedValue
    $os = Get-CimInstance Win32_OperatingSystem
    $disk = (Get-PSDrive -Name C).Free / 1GB
    $freeGib = $os.FreePhysicalMemory / 1MB
    $s = @{ status = 'ok'; ts = (Get-Date).ToUniversalTime().ToString('o'); cpu_pct = [math]::Round($cpu, 1); ram_available_gib = [math]::Round($freeGib, 2); pressure = ($freeGib -lt 1); host = @{ cpu_pct = [math]::Round($cpu, 1); ram_free_gib = [math]::Round($freeGib, 2); disk_free_gib = [math]::Round($disk, 1) } }
  }
  Out $s
} catch { Out @{ status = 'error'; error = $_.Exception.Message }; exit 3 }
