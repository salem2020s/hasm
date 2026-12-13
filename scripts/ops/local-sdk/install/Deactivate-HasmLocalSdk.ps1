<#
.SYNOPSIS
  Deactivates the SDK (local_workers_enabled=false, idempotent); -Rollback [-Timestamp t] also restores broker.json from a backup (workers stay disabled). NOT VERIFIED on Windows from the Cloud environment (static checks only).
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [switch]$Rollback, [string]$Timestamp = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
if ($Rollback) { $a = @('rollback'); if ($Timestamp) { $a += @('--timestamp', $Timestamp) } } else { $a = @('deactivate') }
Invoke-SdkNode $Distro 'root' 'broker/local-sdk-ctl.js' $a
exit $LASTEXITCODE
