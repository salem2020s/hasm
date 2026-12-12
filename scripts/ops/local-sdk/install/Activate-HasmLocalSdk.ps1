<#
.SYNOPSIS
  Activates the SDK: sets local_workers_enabled=true ONLY after the last validation summary shows every non-activation gate PASS and -ConfirmActivation is passed; records the activation in the journal; refuses otherwise. NOT VERIFIED on Windows from the Cloud environment (static checks only).
#>
[CmdletBinding()]
param([string]$Target = 'C:\HASM\AgentSDK', [string]$Distro = '', [switch]$ConfirmActivation)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HasmSdkCommon.ps1')
$Distro = Resolve-Distro $Distro $Target
if (-not $ConfirmActivation) { Write-Host 'REFUSED: pass -ConfirmActivation to activate (nothing was changed).'; exit 17 }
Invoke-SdkNode $Distro 'root' 'broker/local-sdk-ctl.js' @('activate', '--confirm-activation')
exit $LASTEXITCODE
