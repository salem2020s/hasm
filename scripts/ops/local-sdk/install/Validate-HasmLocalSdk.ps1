<#
.SYNOPSIS
  ONE validation command: runs scripts/ops/local-sdk-validate.sh --profile windows-wsl-kit inside WSL, prints the machine-readable JSON summary and a short
  table. Exit code 0 only if every NON-activation gate passes. Activation gates stay NOT_VERIFIED until the owner records them. NOT VERIFIED on Windows from the Cloud environment.
#>
[CmdletBinding()]
param([string]$Distro = '', [string]$Source = '', [string]$Config = '/etc/hasm-sdk/broker.json')
$ErrorActionPreference = 'Stop'
if (-not $Source) { $Source = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path }
$wslArgs = @(); if ($Distro) { $wslArgs += @('-d', $Distro) }
$srcWsl = (& wsl.exe @wslArgs -- wslpath -a ($Source -replace '\\', '/')).Trim()
if ($LASTEXITCODE -ne 0 -or -not $srcWsl) { throw 'wslpath failed' }
$out = & wsl.exe @wslArgs -u root -- bash "$srcWsl/scripts/ops/local-sdk-validate.sh" --profile windows-wsl-kit --config $Config 2>&1
$json = ($out | Where-Object { $_ -match '^\{"schema":"hasm-local-sdk-validation/1"' } | Select-Object -Last 1)
$out | Where-Object { $_ -ne $json } | ForEach-Object { Write-Host $_ }
if (-not $json) { Write-Host 'No validation summary was produced.'; exit 3 }
Write-Output $json
$s = $json | ConvertFrom-Json
Write-Host ''
Write-Host ('{0,-34} {1}' -f 'GATE', 'STATUS')
foreach ($p in $s.gates.PSObject.Properties) { Write-Host ('{0,-34} {1}' -f $p.Name, $p.Value.status) }
foreach ($p in $s.activation_gates.PSObject.Properties) { Write-Host ('{0,-34} {1}' -f ('activation: ' + $p.Name), $(if ($p.Value.verified) { 'VERIFIED' } else { 'NOT_VERIFIED' })) }
Write-Host ('OVERALL: ' + $s.overall)
if ($s.overall -eq 'PASS') { exit 0 } else { exit 1 }
