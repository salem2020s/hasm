<#
.SYNOPSIS
  Installs the HASM Local Worker Broker on the Windows host (trusted side). NOT VERIFIED on Windows by the author (no pwsh on the authoring machine).
.DESCRIPTION
  Writes <Root>\config.json and registers the scheduled task "HASM-Broker" (at logon, user context, hidden) running:
    node broker-run.js watch --config <Root>\config.json
  Default is a DRY RUN (pushEnabled=false): bundles are verified and receipts written, nothing is pushed.
  -EnablePush turns on delivery to refs/heads/local/<task> and requires -AuthorizationRef (the recorded owner authorization, docs/owner-requests/BROKER-AUTHORIZATIONS.md).
  No credential is requested, read, stored or printed. Credential: -CredentialHelper '<git helper>' (for example 'manager' with a dedicated Credential Manager namespace, see
  docs/LOCAL-WORKER-P0-BROKER.md) or -AppConfig <app.json> (GitHub App installation token minted by broker-app-credential.js). The helper is set ONLY in the broker's own repository.
  -Outbox is the worker outbox as seen from Windows, e.g. \\wsl.localhost\HASM-Worker\home\<user>\hasm-local\outbox (the worker distro has no access to Windows).
  Reservations (<Root>\reservations\<task>.json) are placed there by Cloud/the owner out of band, never by the worker.
#>
param(
  [string]$Root = 'C:\HASM\broker',
  [string]$Outbox = 'C:\HASM\transfer',
  [Parameter(Mandatory)][string]$Remote,
  [string]$Repo = '',
  [switch]$EnablePush,
  [string]$AuthorizationRef = '',
  [switch]$NoTask,
  [string]$CredentialHelper = '',
  [string]$AppConfig = ''
)
$ErrorActionPreference = 'Stop'
if ($EnablePush -and -not $AuthorizationRef) { throw 'Refusing: -EnablePush needs -AuthorizationRef (the owner authorization id from BROKER-AUTHORIZATIONS.md).' }
if ($Remote -match '://[^/@\s]+(:[^/@\s]*)?@') { throw 'Refusing: the remote URL must not contain credentials.' }
foreach ($t in 'git','node') { if (-not (Get-Command $t -ErrorAction SilentlyContinue)) { throw "$t not found in PATH" } }
if ($CredentialHelper -match '(gh[pousr]_|github_pat_|://[^/@\s]+@)') { throw 'Refusing: the credential helper command must not embed a secret.' }
if ($AppConfig) {
  if ($CredentialHelper) { throw 'Refusing: use either -CredentialHelper or -AppConfig.' }
  if (-not (Test-Path -LiteralPath $AppConfig)) { throw "App config not found: $AppConfig" }
}
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$state = Join-Path $Root 'state'; $res = Join-Path $Root 'reservations'
if (-not $Repo) { $Repo = Join-Path $Root 'broker.git' }
New-Item -ItemType Directory -Force -Path $Root, $state, $res, $Outbox | Out-Null
if ($AppConfig) { $CredentialHelper = '!node "' + (Join-Path $here 'broker-app-credential.js') + '" --config "' + $AppConfig + '"' }
$cfg = [ordered]@{ outbox = $Outbox; state = $state; repo = $Repo; remote = $Remote; reservations = $res; pushEnabled = [bool]$EnablePush; authorizationRef = $AuthorizationRef }
if ($CredentialHelper) { $cfg['credentialHelper'] = $CredentialHelper }
[System.IO.File]::WriteAllText((Join-Path $Root 'config.json'), ($cfg | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))   # UTF-8 without BOM (the broker also tolerates a BOM)
if (-not $NoTask) {
  $node = (Get-Command node).Source
  $arg = '"' + (Join-Path $here 'broker-run.js') + '" watch --config "' + (Join-Path $Root 'config.json') + '" --interval 15'
  $act = New-ScheduledTaskAction -Execute $node -Argument $arg
  $trg = New-ScheduledTaskTrigger -AtLogOn
  $set = New-ScheduledTaskSettingsSet -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero)
  Register-ScheduledTask -TaskName 'HASM-Broker' -Action $act -Trigger $trg -Settings $set -Description 'HASM Local Worker Broker' -Force | Out-Null
  Write-Host 'Scheduled task HASM-Broker registered (starts at next logon; start now: Start-ScheduledTask HASM-Broker).'
}
Write-Host ('Broker configured. pushEnabled=' + [bool]$EnablePush + '. Config: ' + (Join-Path $Root 'config.json'))
