<#
.SYNOPSIS
  Starts the broker service (admission listener + PostgreSQL queue drain) in its own window and opens the v07 console (worker slot 1 by default; -Slot 2 for the second agent window). NOT VERIFIED on Windows from the Cloud environment (static checks only).
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [ValidateSet(1,2)][int]$Slot = 1, [switch]$NoService, [string]$Reservation = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
$st = Invoke-WslCapture $Distro 'hasm-broker' (@($script:NodeArgv) + @("$script:SdkRoot/broker/local-sdk-broker.js", '--config', '/etc/hasm-sdk/broker.json', 'status'))   # no 2>&1 under 'Stop' (audit F-03)
if ((@($st.Out) + @($st.Err)) -join "`n" -notmatch '"workers_enabled":true') { Write-Host 'REFUSED: workers are not activated (run Activate-HasmLocalSdk.ps1 -ConfirmActivation after a passing validation).'; exit 17 }
if (-not $NoService) {
  $sa = @('-d', $Distro, '-u', 'root', '--exec', '/usr/bin/env', 'node', "$script:SdkRoot/broker/local-sdk-ctl.js", 'serve')
  Start-Process -FilePath 'wsl.exe' -ArgumentList (@($sa | ForEach-Object { ConvertTo-CmdArg ([string]$_) }) -join ' ') -WindowStyle Minimized
  Start-Sleep -Seconds 3
}
$py = Join-Path $Target 'hasm_console_v07.py'
if (-not (Test-Path -LiteralPath $py)) { throw "$py not found: run Install-HasmLocalSdk.ps1" }
if (-not $Reservation) { $Reservation = Join-Path $Target ("reservations\slot$Slot.json") }   # the Cloud-issued reservation file of this slot
if (-not (Test-Path -LiteralPath $Reservation)) { throw "Reservation file not found: $Reservation (place the Cloud-issued reservation there or pass -Reservation)" }
& python $py --worker --slot $Slot --reservation $Reservation
exit $LASTEXITCODE
