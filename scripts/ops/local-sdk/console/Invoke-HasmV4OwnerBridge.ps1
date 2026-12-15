# Windows owner-side delivery bridge. No model/API call, automatic merge or force push.
# Stage periodically; Publish requires explicit approval of the exact reviewed commit.
[CmdletBinding()]
param(
    [ValidateSet('Stage','Publish','Wake')][string]$Mode = 'Stage',
    [string]$ApprovedHead,
    [string]$ApprovedBase,
    [string[]]$Resolved = @(),
    [switch]$Watch,
    [ValidateRange(30,3600)][int]$IntervalSeconds = 120
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = 'C:\HASM\Repository'
$distro = 'HASM-Worker'
$worker = '/home/salem/hasm-local/LW-V4'
$kit = '/home/salem/hasm-local/kit'
$backup = 'C:\HASM\local-intake\LW-V4'
$unc = '\\wsl.localhost\HASM-Worker'
$branch = 'refs/heads/local/LW-V4'
function Invoke-Checked {
    param([string]$Exe,[string[]]$Arguments)
    $out = & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed with exit $LASTEXITCODE" }
    return (($out | ForEach-Object { [string]$_ }) -join [Environment]::NewLine)
}
function Wsl-Run { param([string[]]$Arguments) Invoke-Checked 'wsl.exe' (@('-d',$distro,'-u','salem','--exec')+$Arguments) }
function Wsl-Git { param([string[]]$Arguments) Wsl-Run (@('git','-C',$worker)+$Arguments) }
function Win-Git { param([string[]]$Arguments) Invoke-Checked 'git' (@('-C',$repo)+$Arguments) }
function Assert-Sha([string]$Value) {
    if ($Value -cnotmatch '^[0-9a-f]{40}$') { throw 'Expected an exact full commit SHA' }
}
function Get-WorkerState {
    $head = (Wsl-Git @('rev-parse','HEAD')).Trim()
    Assert-Sha $head
    if ((Wsl-Git @('symbolic-ref','HEAD')).Trim() -cne $branch) { throw 'Wrong worker branch' }
    if ((Wsl-Git @('remote','get-url','--push','origin')).Trim() -cne 'no-push://disabled-for-local-worker') { throw 'Worker push guard changed' }
    $base = (Wsl-Run @('cat',"$kit/tasks/LW-V4.base")).Trim()
    Assert-Sha $base
    $null = Wsl-Run @('cmp',"$kit/tasks/LW-V4.base","$worker/.local-worker/BASE_SHA")
    $null = Wsl-Run @('cmp',"$kit/tasks/LW-V4.allowed","$worker/.local-worker/allowed-paths.txt")
    [pscustomobject]@{ Head=$head; Base=$base; Dirty=[bool]((Wsl-Git @('status','--porcelain','--untracked-files=all')).Trim()) }
}
function Get-RemoteHead {
    # A new V4 delivery branch does not yet exist. Distinguish an empty successful listing from a failed remote query.
    $line = (Win-Git @('ls-remote','origin',$branch)).Trim()
    if (-not $line) { return '' }
    if ($line -cnotmatch '^([0-9a-f]{40})\s+refs/heads/local/LW-V4$') { throw 'Unexpected remote branch response' }
    return $Matches[1]
}
function Assert-ExpectedRemote {
    $url = (Win-Git @('remote','get-url','--push','origin')).Trim()
    if ($url -cnotin @('https://github.com/salem2020s/hasm.git','https://github.com/salem2020s/hasm','git@github.com:salem2020s/hasm.git')) { throw 'Unexpected Windows push remote' }
}
function Confirm-Backup([string]$Head) {
    Assert-Sha $Head
    $dst = Join-Path $backup "$Head.bundle"
    $receipt = "$dst.sha256"
    if (-not (Test-Path -LiteralPath $dst) -or -not (Test-Path -LiteralPath $receipt)) { throw 'Missing staged bundle or checksum receipt' }
    $hash = (Get-Content -LiteralPath $receipt -Raw).Trim()
    if ($hash -cnotmatch '^[a-f0-9]{64}$' -or (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ine $hash) { throw 'Backup checksum mismatch' }
    if ((Win-Git @('bundle','list-heads',$dst)).Trim() -cne "$Head $branch") { throw 'Bundle head mismatch' }
    $null = Win-Git @('bundle','verify',$dst)
    return $dst
}
function Stage-Delivery {
    $s = Get-WorkerState
    if ($s.Dirty) { Write-Host "DEFERRED dirty worker $($s.Head)"; return }
    if ($s.Head -ceq $s.Base) { Write-Host 'NO_LOCAL_COMMITS'; return }
    $ref = "refs/hasm-intake/LW-V4/$($s.Head)"
    $dst = Join-Path $backup "$($s.Head).bundle"
    $receipt = "$dst.sha256"
    if (-not (Test-Path -LiteralPath $dst) -or -not (Test-Path -LiteralPath $receipt)) {
        # Existing trusted finish.sh enforces scope, authorship, modes, binary policy and clean history.
        $transfer = "/home/salem/hasm-local/transfer/bridge-$([guid]::NewGuid().ToString('N'))"
        $result = Wsl-Run @('bash',"$kit/finish.sh",'--dir',$worker,'--transfer',$transfer,'--kit',$kit)
        $lines = @($result -split '\r?\n' | Where-Object { $_ -clike 'EXPORTED bundle=*' })
        if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^EXPORTED bundle=(/home/salem/hasm-local/transfer/bridge-[a-f0-9]{32}/LW-V4-[a-f0-9]{12}\.bundle) sha256=([a-f0-9]{64}) head=([a-f0-9]{40}) base=([a-f0-9]{40}) branch=local/LW-V4$') { throw 'Unexpected finish export' }
        $export = $Matches[1]; $hash = $Matches[2]; $head = $Matches[3]; $base = $Matches[4]
        if ($head -cne $s.Head -or $base -cne $s.Base) { throw 'HEAD or base changed while exporting; retry later' }
        if ((Wsl-Git @('bundle','list-heads',$export)).Trim() -cne "$head $branch") { throw 'Bundle ref mismatch' }
        $src = $unc + ($export.Replace('/','\'))
        $tmp = "$dst.$([guid]::NewGuid().ToString('N')).tmp"
        Copy-Item -LiteralPath $src -Destination $tmp
        if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ine $hash) { throw 'Transfer checksum mismatch' }
        if (Test-Path -LiteralPath $dst) {
            if ((Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ine $hash) { throw 'Existing backup mismatch; preserving both copies' }
            Remove-Item -LiteralPath $tmp
        } else { Move-Item -LiteralPath $tmp -Destination $dst }
        [IO.File]::WriteAllText($receipt,$hash)
    }
    $dst = Confirm-Backup $s.Head
    $null = Win-Git @('fetch','--no-tags',$dst,"$($branch):$($ref)")
    if ((Win-Git @('rev-parse',$ref)).Trim() -cne $s.Head) { throw 'Intake ref mismatch' }
    Write-Host "STAGED $($s.Head) $dst"
    Write-Host "REVIEW: git -C '$repo' diff '$($s.Base)..$($s.Head)'"
}
function Publish-Delivery {
    Assert-Sha $ApprovedHead
    Assert-ExpectedRemote
    $null = Confirm-Backup $ApprovedHead
    $ref = "refs/hasm-intake/LW-V4/$ApprovedHead"
    if ((Win-Git @('rev-parse',$ref)).Trim() -cne $ApprovedHead) { throw 'Intake ref mismatch' }
    $remote = Get-RemoteHead
    if ($remote -ceq $ApprovedHead) { Write-Host "ALREADY_PUBLISHED $remote"; return }
    if ($remote) {
        $null = Win-Git @('fetch','--no-tags','origin',$branch)
        $null = Win-Git @('merge-base','--is-ancestor',$remote,$ApprovedHead)
    }
    # First publication creates only local/LW-V4. All pushes remain non-force and exact-head approved.
    $null = Win-Git @('push','origin',"$($ApprovedHead):$($branch)")
    if ((Get-RemoteHead) -cne $ApprovedHead) { throw 'Remote verification mismatch' }
    Write-Host "PUBLISHED_VERIFIED $ApprovedHead"
}
function Wake-Worker {
    Assert-Sha $ApprovedHead
    Assert-Sha $ApprovedBase
    if (-not $Resolved.Count -or @($Resolved | Where-Object { $_ -cnotmatch '^N-[0-9]{1,6}$' }).Count) { throw 'Provide exact approved resolved dependency IDs' }
    $s = Get-WorkerState
    if ($s.Dirty -or $s.Head -cne $ApprovedHead -or $s.Base -cne $ApprovedBase) { throw 'Worker state differs; do not wake' }
    $dir = "$unc\home\salem\hasm-local\kit\tasks"
    $nonce = [guid]::NewGuid().ToString('N')
    $temp = Join-Path $dir "LW-V4.resume.$nonce.tmp"
    $json = [ordered]@{nonce=$nonce;base=$ApprovedBase;head=$ApprovedHead;resolved=@($Resolved)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($temp,$json,(New-Object System.Text.UTF8Encoding($false)))
    $null = Wsl-Run @('mv','-f','--',"$kit/tasks/LW-V4.resume.$nonce.tmp","$kit/tasks/LW-V4.resume.json")
    Write-Host "RESUME_EVENT_WRITTEN $nonce (requires V09 already in dependency wait; no permission change)"
}
if ($Watch -and $Mode -ne 'Stage') { throw '-Watch is allowed only with Stage' }
$null = New-Item -ItemType Directory -Force -Path $backup
$mutex = New-Object System.Threading.Mutex($false,'Local\HASM-LW-V4-OwnerBridge')
$locked = $false
try {
    do {
        try {
            $locked = $mutex.WaitOne(0)
            if (-not $locked) { throw 'Another owner bridge operation is active' }
            switch ($Mode) { 'Stage' { Stage-Delivery }; 'Publish' { Publish-Delivery }; 'Wake' { Wake-Worker } }
        } catch {
            if (-not $Watch) { throw }
            Write-Warning $_.Exception.Message
        } finally {
            if ($locked) { $mutex.ReleaseMutex(); $locked = $false }
        }
        if ($Watch) { Start-Sleep -Seconds $IntervalSeconds }
    } while ($Watch)
} finally { $mutex.Dispose() }
