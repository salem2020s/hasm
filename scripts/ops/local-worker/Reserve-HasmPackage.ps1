<#
.SYNOPSIS
  Owner-side, once per package, AFTER setup.sh created the workspace and BEFORE the model runs: derives the trusted Broker reservation from the kit scope files.
  NOT VERIFIED on Windows by the author (no pwsh on the authoring machine).
.DESCRIPTION
  Runs broker-reserve.js (Windows node) against the kit inside the worker distro (read through \\wsl.localhost, the worker never gets Windows access) and writes
  <BrokerRoot>\reservations\<Package>.json plus the fencing token into the kit. -ExpectBase must be the base commit Cloud assigned in the brief; any difference refuses.
  Prints the reserved scope: compare it with the brief before launching. Use -Renew for a follow-up delivery of the same package (new fencing token, same scope check).
#>
param(
  [Parameter(Mandatory)][string]$Package,
  [Parameter(Mandatory)][string]$ExpectBase,
  [string]$Distro = 'HASM-Worker',
  [Parameter(Mandatory)][string]$LinuxUser,
  [string]$BrokerRoot = 'C:\HASM\broker',
  [int]$Hours = 72,
  [switch]$Renew
)
$ErrorActionPreference = 'Stop'
if ($Package -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$') { throw 'unsafe package id' }
if ($ExpectBase -notmatch '^[0-9a-f]{40}$') { throw '-ExpectBase must be a 40-hex commit id' }
if ($LinuxUser -notmatch '^[a-z_][a-z0-9_-]{0,31}$') { throw 'unsafe Linux user name' }
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$kit = '\\wsl.localhost\' + $Distro + '\home\' + $LinuxUser + '\hasm-local\kit'
$a = @((Join-Path $here 'broker-reserve.js'), 'derive', '--kit', $kit, '--task', $Package, '--expect-base', $ExpectBase, '--out', (Join-Path $BrokerRoot 'reservations'), '--hours', "$Hours")
if ($Renew) { $a += '--renew' }
& node @a
if ($LASTEXITCODE -ne 0) { throw "reservation refused (exit $LASTEXITCODE); nothing was reserved" }
Write-Host "Reservation written. Compare the printed allowed list with the Cloud brief BEFORE launching the worker."
