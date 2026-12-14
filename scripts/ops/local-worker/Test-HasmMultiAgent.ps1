<#
.SYNOPSIS
  Automated validation of the 4-agent capacity of HASM-Worker. Launches 4 harmless dummy agents at the same instant and reports PASS/FAIL with measured CPU/RAM/disk.
.DESCRIPTION
  Windows PowerShell 5.1, run by the owner (or the Local side):
    powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Test-HasmMultiAgent.ps1
  Does NOT start Claude, uses no API key, no network. It copies two files into /tmp of HASM-Worker (the distro is started if needed, never terminated, restarted or
  re-imported), runs scripts/ops/local-worker/multi-agent-validate.js there with a throw-away root, and records the Windows-side CPU/RAM/disk before, during and after.
  It never touches ~/hasm-local, a workspace (for example LW-M4), another distro or any process it did not start. The report is written to C:\HASM\validation\.
  NOT VERIFIED on Windows: written without PowerShell available; the Linux part is the tested multi-agent-validate.js.
#>
param([string]$Root = 'C:\HASM\wsl', [int]$Seconds = 15, [int]$MemMbPerAgent = 256, [int]$DiskMbPerAgent = 128, [string]$Out = 'C:\HASM\validation')
$ErrorActionPreference = 'Stop'
$Worker = 'HASM-Worker'
function Fail([string]$m) { Write-Host ('VALIDATION STOPPED: ' + $m) -ForegroundColor Red; exit 1 }
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) { Fail 'wsl.exe not found' }
$names = @(& wsl.exe -l -q | ForEach-Object { ($_ -replace "`0", '').Trim() } | Where-Object { $_ })
if ($Worker -notin $names) { Fail ($Worker + ' is not installed') }
$u = (Get-Content (Join-Path $Root 'linux-user.txt') -TotalCount 1).Trim()
if ($u -notmatch '^[a-z_][a-z0-9_-]{0,31}$' -or $u -eq 'root') { Fail 'unexpected Linux user' }
New-Item -ItemType Directory -Force $Out | Out-Null
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
foreach ($f in 'multi-agent.js', 'multi-agent-validate.js') { if (-not (Test-Path (Join-Path $here $f))) { Fail ('missing ' + $f + ' next to this script') } }
# idempotent start of the distro (a no-op when running); nothing is terminated
& wsl.exe -d $Worker -u $u -- true
$dest = $null
foreach ($unc in ('\\wsl.localhost\' + $Worker + '\tmp'), ('\\wsl$\' + $Worker + '\tmp')) { if (Test-Path $unc) { $dest = $unc; break } }
if (-not $dest) { Fail 'cannot reach the distro file system from Windows' }
$stage = Join-Path $dest 'hasm-multi-validate'; New-Item -ItemType Directory -Force $stage | Out-Null
foreach ($f in 'multi-agent.js', 'multi-agent-validate.js') { Copy-Item (Join-Path $here $f) (Join-Path $stage $f) -Force }
function Host-Sample {
  $os = Get-CimInstance Win32_OperatingSystem
  $cpu = (Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average
  $d = Get-PSDrive -Name ($Root.Substring(0, 1))
  [pscustomobject]@{ t = (Get-Date).ToString('o'); cpuPercent = $cpu; freeRamMB = [math]::Round($os.FreePhysicalMemory / 1024); totalRamMB = [math]::Round($os.TotalVisibleMemorySize / 1024); freeDiskGB = [math]::Round($d.Free / 1GB, 1) }
}
$bootBefore = (& wsl.exe -d $Worker -u $u -- cat /proc/sys/kernel/random/boot_id).Trim()
$before = Host-Sample; $samples = New-Object System.Collections.ArrayList
$report = Join-Path $Out ('multi-agent-' + (Get-Date).ToString('yyyyMMdd-HHmmss') + '.json')
$linuxOut = '/tmp/hasm-multi-validate/report.json'
$job = Start-Job -ScriptBlock { param($w, $u, $s, $m, $d, $o) & wsl.exe -d $w -u $u -- node /tmp/hasm-multi-validate/multi-agent-validate.js --seconds $s --mem-mb $m --disk-mb $d --out $o; $LASTEXITCODE } -ArgumentList $Worker, $u, $Seconds, $MemMbPerAgent, $DiskMbPerAgent, $linuxOut
while ($job.State -eq 'Running') { [void]$samples.Add((Host-Sample)); Start-Sleep -Seconds 2 }
$jobOut = Receive-Job $job; Remove-Job $job
$after = Host-Sample
$bootAfter = (& wsl.exe -d $Worker -u $u -- cat /proc/sys/kernel/random/boot_id).Trim()
$linuxJson = Get-Content (Join-Path $stage 'report.json') -Raw -ErrorAction SilentlyContinue
if (-not $linuxJson) { Write-Host ($jobOut -join "`n"); Fail 'the validation inside the distro produced no report' }
$lin = $linuxJson | ConvertFrom-Json
$hostPeakCpu = ($samples | Measure-Object -Property cpuPercent -Maximum).Maximum
$hostMinRam = ($samples | Measure-Object -Property freeRamMB -Minimum).Minimum
$winChecks = @(
  [pscustomobject]@{ name = 'HASM-Worker was not restarted from Windows (boot_id unchanged)'; pass = ($bootBefore -eq $bootAfter) },
  [pscustomobject]@{ name = 'Windows host kept at least 2 GiB free RAM during the run'; pass = ($hostMinRam -ge 2048) }
)
$allPass = ($lin.result -eq 'PASS') -and (@($winChecks | Where-Object { -not $_.pass }).Count -eq 0)
$final = [pscustomobject]@{ result = $(if ($allPass) { 'PASS' } else { 'FAIL' }); linux = $lin; windows = [pscustomobject]@{ before = $before; after = $after; peakCpuPercent = $hostPeakCpu; minFreeRamMB = $hostMinRam; samples = $samples.Count; checks = $winChecks } }
$final | ConvertTo-Json -Depth 8 | Set-Content -Path $report -Encoding UTF8
& wsl.exe -d $Worker -u $u -- rm -rf /tmp/hasm-multi-validate   # own staging dir only
Write-Host ('Report: ' + $report)
Write-Host ('Linux checks: ' + (@($lin.checks | Where-Object { $_.pass }).Count) + '/' + @($lin.checks).Count + ' passed; peak load1 ' + $lin.measured.peakLoad1 + '; min MemAvailable ' + $lin.measured.minMemAvailMb + ' MiB')
Write-Host ('Windows: peak CPU ' + $hostPeakCpu + ' percent; min free RAM ' + $hostMinRam + ' MiB')
if ($allPass) { Write-Host 'RESULT: PASS' -ForegroundColor Green; exit 0 } else { Write-Host 'RESULT: FAIL (see the report)' -ForegroundColor Red; exit 1 }
