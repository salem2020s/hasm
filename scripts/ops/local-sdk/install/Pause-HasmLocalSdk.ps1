<#
.SYNOPSIS
  Stops ADMITTING new work (running tests finish; nothing is killed). NOT VERIFIED on Windows from the Cloud environment (static checks only).
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
Invoke-SdkNode $Distro 'hasm-broker' 'broker/local-sdk-broker.js' @('--config', '/etc/hasm-sdk/broker.json', 'pause')
exit $LASTEXITCODE
