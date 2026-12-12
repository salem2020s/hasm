<#
.SYNOPSIS
  Graceful shutdown (idempotent): pauses admission, waits up to -WaitSeconds for running jobs, deregisters idle agents, releases slots; never kills a running test. NOT VERIFIED on Windows from the Cloud environment (static checks only).
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [int]$WaitSeconds = 0)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
Invoke-SdkNode $Distro 'hasm-broker' 'broker/local-sdk-broker.js' @('--config', '/etc/hasm-sdk/broker.json', 'shutdown', '--wait', [string]$WaitSeconds)
$rc = $LASTEXITCODE
Invoke-Wsl $Distro 'root' @('/usr/bin/pkill', '-TERM', '-f', 'local-sdk-ctl.js serve') | Out-Null    # stops only the listener process; running jobs are never touched
exit $rc
