# Owner-only launch. Do not execute before ChatGPT issues exact admitted base SHA.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-f]{40}$')][string]$ApprovedBase,
      [switch]$AutoPublishIntake,
      [switch]$ResumeExisting)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo='C:\HASM\Repository'
$worker='/home/salem/hasm-local/lb-next'
$kit='/home/salem/hasm-local/kit'
$tools='/home/salem/LB-Next-Kit/scripts/ops/local-sdk/console'
function Invoke-Checked([string]$exe,[string[]]$argv) {
    & $exe @argv
    if ($LASTEXITCODE -ne 0) { throw "$exe failed ($LASTEXITCODE)" }
}
if (-not $env:ANTHROPIC_API_KEY) { throw 'Set the existing API key environment variable locally before launch; never paste it into chat.' }
$remote=(& git -C $repo remote get-url origin)
if ($LASTEXITCODE -ne 0 -or $remote -cnotin @('https://github.com/salem2020s/hasm.git','https://github.com/salem2020s/hasm','git@github.com:salem2020s/hasm.git')) { throw 'Unexpected repo remote' }
& git -C $repo cat-file -e "$ApprovedBase^{commit}" 2>$null
if ($LASTEXITCODE -ne 0) { Invoke-Checked 'git' @('-C',$repo,'fetch','--no-tags','origin',$ApprovedBase) }
$raw=& git -C $repo show "${ApprovedBase}:docs/local-worker/next/LB-NEXT-ADMISSION.json"
if ($LASTEXITCODE -ne 0) { throw 'No final admission at this commit; do not launch.' }
$m=($raw -join "`n") | ConvertFrom-Json
if ($m.version -ne 1 -or $m.task -cne 'lb-next' -or $m.status -cne 'APPROVED_FOR_LAUNCH') { throw 'Final production admission required' }
$requiredIds=@('P-REC','P-RPT','P-RES','P-FXS','P-PUR','P-SAL','P-QA')
$actualIds=@($m.phases | ForEach-Object { $_.id })
if ($actualIds.Count -ne $requiredIds.Count -or @($requiredIds | Where-Object { $_ -cnotin $actualIds }).Count -ne 0) { throw 'Full LB-NEXT seven-phase admission required' }
Invoke-Checked 'wsl.exe' @('-d','HASM-Worker','-u','salem','--exec','env','-u','ANTHROPIC_API_KEY','-u','ANTHROPIC_AUTH_TOKEN','bash',"$tools/Preflight-HasmLBNext.sh")
if ($ResumeExisting) {
    $baseFile='\\wsl.localhost\HASM-Worker\home\salem\hasm-local\lb-next\.local-worker\BASE_SHA'
    if (-not (Test-Path -LiteralPath $baseFile)) { throw 'No existing workspace; use normal launch after admission' }
    if ((Get-Content -LiteralPath $baseFile -Raw).Trim() -cne $ApprovedBase) { throw 'Existing workspace belongs to a different launch pin' }
    Invoke-Checked 'wsl.exe' @('-d','HASM-Worker','-u','salem','--exec','env','-u','ANTHROPIC_API_KEY','-u','ANTHROPIC_AUTH_TOKEN','/home/salem/hasm-local/.venv/bin/python',"$kit/hasm_console_lb_next.py",'--supervised','--workdir',$worker,'--phase-check')
    Write-Host 'Resuming existing workspace. No reset, rebase or second bridge. Keep or restart the owner bridge separately if necessary.'
} else {
Invoke-Checked 'wsl.exe' @('-d','HASM-Worker','-u','salem','--exec','env','-u','ANTHROPIC_API_KEY','-u','ANTHROPIC_AUTH_TOKEN','bash',"$tools/Prepare-HasmLBNext.sh",$ApprovedBase)
$bridge=Join-Path $PSScriptRoot 'Invoke-HasmLBNextOwnerBridge.ps1'
$argsBridge=@('-NoProfile','-ExecutionPolicy','Bypass','-File',('"' + $bridge + '"'),'-ApprovedBase',$ApprovedBase,'-Mode','Stage','-Watch','-IntervalSeconds','120')
if ($AutoPublishIntake) { $argsBridge+='-AutoPublishIntake' }
Start-Process -FilePath 'pwsh.exe' -ArgumentList $argsBridge
}
$prev=$env:WSLENV
try {
    $items=@($prev -split ':' | Where-Object { $_ -and $_ -notmatch '^ANTHROPIC_API_KEY(/|$)' })
    $env:WSLENV=($items+@('ANTHROPIC_API_KEY/u')) -join ':'
    Invoke-Checked 'wsl.exe' @('-d','HASM-Worker','-u','salem','--cd',$worker,'--exec','/home/salem/hasm-local/.venv/bin/python',"$kit/hasm_console_lb_next.py",'--supervised','--workdir',$worker,'--autocontinue','unlimited','--no-progress-turns','20','--start')
} finally { $env:WSLENV=$prev }
