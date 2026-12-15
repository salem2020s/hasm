# Windows owner-side delivery bridge. No model/API call, automatic merge or force push.
# Default: stage only; Publish requires exact-head approval. Owner may explicitly opt into automatic structurally audited intake publication. No merge or product approval.
[CmdletBinding()]
param(
    [ValidateSet('Stage','Publish','Wake')][string]$Mode = 'Stage',
    [string]$ApprovedHead,
    [string]$ApprovedBase = '2224d4f0b3762d648640f63033d99fdbb5c21ec8',
    [string]$ApprovedScopeFile = (Join-Path $PSScriptRoot 'LB-approved-scope.txt'),
    [string[]]$Resolved = @(),
    [switch]$Watch,
    [switch]$AutoPublishIntake,
    [ValidateRange(30,3600)][int]$IntervalSeconds = 120
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = 'C:\HASM\Repository'
$distro = 'HASM-Worker'
$worker = '/home/salem/hasm-local/lb-launch'
$kit = '/home/salem/hasm-local/kit'
$backup = 'C:\HASM\local-intake\lb-launch'
$unc = '\\wsl.localhost\HASM-Worker'
$branch = 'refs/heads/local/lb-launch'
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
# Optional independent owner-side scope audit. The approved scope must come
# from the final handoff, not from the model-editable worker at runtime.
$ownerScope = @()
$ownerScopeHash = ''
if ($ApprovedScopeFile) {
    Assert-Sha $ApprovedBase
    if ($ApprovedBase -cne '2224d4f0b3762d648640f63033d99fdbb5c21ec8') { throw 'Wrong LB launch pin' }
    $scopeItem = Get-Item -LiteralPath $ApprovedScopeFile
    if ($scopeItem.PSIsContainer -or ($scopeItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Scope must be an ordinary owner-side file' }
    if ($scopeItem.FullName -notmatch '^[A-Za-z]:\\') { throw 'Scope must be on the Windows owner filesystem' }
    $ownerScopeHash = (Get-FileHash -LiteralPath $scopeItem.FullName -Algorithm SHA256).Hash
    $ownerScope = @(Get-Content -LiteralPath $scopeItem.FullName | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if (-not $ownerScope.Count) { throw 'Owner scope is empty' }
    foreach ($g in $ownerScope) {
        if ($g -cnotmatch '^[A-Za-z0-9_][A-Za-z0-9._/*-]*$' -or $g.Contains('..')) { throw "Unsupported owner scope pattern: $g" }
    }
}
function Assert-OwnerHistory([string]$Base,[string]$Head) {
    if (-not $ApprovedScopeFile) { return }
    if ($Base -cne $ApprovedBase) { throw 'Intake base differs from owner-approved base' }
    if ((Get-FileHash -LiteralPath $ApprovedScopeFile -Algorithm SHA256).Hash -cne $ownerScopeHash) { throw 'Owner scope changed; restart required' }
    $null = Win-Git @('merge-base','--is-ancestor',$Base,$Head)
    if ((Win-Git @('rev-list','--merges',"$Base..$Head")).Trim()) { throw 'Merge commit in delivery history' }
    $commits = @((Win-Git @('rev-list','--reverse',"$Base..$Head")) -split '\r?\n' | Where-Object { $_ })
    if (-not $commits.Count) { throw 'No local history to audit' }
    $basePaths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($path in ((Win-Git @('ls-tree','-r','--name-only',$Base)) -split '\r?\n')) { $null = $basePaths.Add($path) }
    $protected = '^(CLAUDE\.md|\.github(/|$)|tools/verify(/|$)|tools/schema(/|$)|\.claude(/|$)|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|docs/COORDINATION\.md|docs/INTEGRATION-STATUS\.md|docs/DECISIONS\.md|scripts/ops/local-sdk(/|$)|scripts/ops/local-worker(/|$)|docs/local-worker(/|$))|(^|/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(/|$)'
    foreach ($commit in $commits) {
        Assert-Sha $commit
        $ids = @((Win-Git @('show','-s','--format=%an <%ae>%n%cn <%ce>',$commit)) -split '\r?\n')
        if ($ids.Count -ne 2 -or @($ids | Where-Object { $_ -cne 'Claude Local <claude-local@hasm.invalid>' }).Count) { throw "Unexpected commit identity: $commit" }
        $rows = @((Win-Git @('diff-tree','--no-commit-id','--raw','--no-abbrev','--no-renames','-r',$commit)) -split '\r?\n' | Where-Object { $_ })
        foreach ($row in $rows) {
            if ($row -cnotmatch '^:([0-9]{6}) ([0-9]{6}) [0-9a-f]{40} [0-9a-f]{40} ([AM])\t([A-Za-z0-9_][A-Za-z0-9._/-]*)$') { throw "Unsupported history change: $commit" }
            $oldMode=$Matches[1]; $newMode=$Matches[2]; $status=$Matches[3]; $p=$Matches[4]
            if ($p.Contains('..') -or $p -match $protected -or $newMode -ne '100644' -or ($status -eq 'M' -and $oldMode -ne $newMode)) { throw "Protected, unsafe or mode-changing history path: $p" }
            $allowed=$false
            foreach ($g in $ownerScope) {
                if ($p -cmatch ('^'+[regex]::Escape($g).Replace('\*','.*')+'$')) { $allowed=$true; break }
            }
            if (-not $allowed) { throw "History path outside owner scope: $p ($commit)" }
            if ($basePaths.Contains($p) -and $p -cnotmatch '^(src/backend/Hasm\.Infrastructure/Updates/|tests/unit/Hasm\.Infrastructure\.Tests/Update|tests/integration/Hasm\.Database\.IntegrationTests/Update|docs/PHASE-4\.4\.md$|docs/evidence/lb-[123]/)') { throw "Existing file in new-only reservation: $p" }
        }
    }
    # Structural history restrictions only; never content, secret, accounting
    # or independent product review.
    $audit=[ordered]@{task='lb-launch';base=$Base;head=$Head;commits=$commits.Count;scopeSha256=$ownerScopeHash;result='STRUCTURAL_HISTORY_PASS';review='PENDING'}
    $auditPath=Join-Path $backup "$Head.audit.json"
    $audit | ConvertTo-Json | Set-Content -LiteralPath $auditPath -Encoding UTF8
    Write-Host "OWNER_HISTORY_AUDIT_OK $Head ($($commits.Count) commits; independent review pending)"
}
function Get-WorkerState {
    $head = (Wsl-Git @('rev-parse','HEAD')).Trim()
    Assert-Sha $head
    if ((Wsl-Git @('symbolic-ref','HEAD')).Trim() -cne $branch) { throw 'Wrong worker branch' }
    if ((Wsl-Git @('remote','get-url','--push','origin')).Trim() -cne 'no-push://disabled-for-local-worker') { throw 'Worker push guard changed' }
    $base = (Wsl-Run @('cat',"$kit/tasks/lb-launch.base")).Trim()
    Assert-Sha $base
    $null = Wsl-Run @('cmp',"$kit/tasks/lb-launch.base","$worker/.local-worker/BASE_SHA")
    $null = Wsl-Run @('cmp',"$kit/tasks/lb-launch.allowed","$worker/.local-worker/allowed-paths.txt")
    if ($ApprovedScopeFile) {
        if ($base -cne $ApprovedBase) { throw 'Worker base differs from owner-approved base' }
        $actual=@((Wsl-Run @('cat',"$kit/tasks/lb-launch.allowed")) -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        if (($actual -join [Environment]::NewLine) -cne ($ownerScope -join [Environment]::NewLine)) { throw 'Worker scope differs from Windows owner scope' }
    }
    [pscustomobject]@{ Head=$head; Base=$base; Dirty=[bool]((Wsl-Git @('status','--porcelain','--untracked-files=all')).Trim()) }
}
function Get-RemoteHead {
    # A new V4 delivery branch does not yet exist. Distinguish an empty successful listing from a failed remote query.
    $line = (Win-Git @('ls-remote','origin',$branch)).Trim()
    if (-not $line) { return '' }
    if ($line -cnotmatch '^([0-9a-f]{40})\s+refs/heads/local/lb-launch$') { throw 'Unexpected remote branch response' }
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
    $ref = "refs/hasm-intake/lb-launch/$($s.Head)"
    $dst = Join-Path $backup "$($s.Head).bundle"
    $receipt = "$dst.sha256"
    if (-not (Test-Path -LiteralPath $dst) -or -not (Test-Path -LiteralPath $receipt)) {
        # Existing trusted finish.sh enforces scope, authorship, modes, binary policy and clean history.
        $transfer = "/home/salem/hasm-local/transfer/bridge-$([guid]::NewGuid().ToString('N'))"
        $result = Wsl-Run @('bash',"$kit/finish.sh",'--dir',$worker,'--transfer',$transfer,'--kit',$kit)
        $lines = @($result -split '\r?\n' | Where-Object { $_ -clike 'EXPORTED bundle=*' })
        if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^EXPORTED bundle=(/home/salem/hasm-local/transfer/bridge-[a-f0-9]{32}/lb-launch-[a-f0-9]{12}\.bundle) sha256=([a-f0-9]{64}) head=([a-f0-9]{40}) base=([a-f0-9]{40}) branch=local/lb-launch$') { throw 'Unexpected finish export' }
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
    Assert-OwnerHistory $s.Base $s.Head
    Write-Host "STAGED $($s.Head) $dst"
    Write-Host "REVIEW: git -C '$repo' diff '$($s.Base)..$($s.Head)'"
    return $s.Head
}
function Publish-Delivery {
    Assert-Sha $ApprovedHead
    Assert-ExpectedRemote
    $null = Confirm-Backup $ApprovedHead
    $ref = "refs/hasm-intake/lb-launch/$ApprovedHead"
    if ((Win-Git @('rev-parse',$ref)).Trim() -cne $ApprovedHead) { throw 'Intake ref mismatch' }
    if ($ApprovedScopeFile) { Assert-OwnerHistory $ApprovedBase $ApprovedHead }
    $remote = Get-RemoteHead
    if ($remote -ceq $ApprovedHead) { Write-Host "ALREADY_PUBLISHED $remote"; return }
    if ($remote) {
        $null = Win-Git @('fetch','--no-tags','origin',$branch)
        $null = Win-Git @('merge-base','--is-ancestor',$remote,$ApprovedHead)
    }
    # First publication creates only local/lb-launch. All pushes remain non-force and exact-head approved.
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
    $temp = Join-Path $dir "lb-launch.resume.$nonce.tmp"
    $json = [ordered]@{nonce=$nonce;base=$ApprovedBase;head=$ApprovedHead;resolved=@($Resolved)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($temp,$json,(New-Object System.Text.UTF8Encoding($false)))
    $null = Wsl-Run @('mv','-f','--',"$kit/tasks/lb-launch.resume.$nonce.tmp","$kit/tasks/lb-launch.resume.json")
    Write-Host "RESUME_EVENT_WRITTEN $nonce (requires LB console already in dependency wait; no permission change)"
}
if ($AutoPublishIntake -and (-not $Watch -or $Mode -ne 'Stage' -or -not $ApprovedScopeFile)) { throw 'AutoPublishIntake requires Stage Watch and owner-approved scope' }
if (-not $ApprovedScopeFile) { throw 'Owner scope required for LB' }
if ($Watch -and $Mode -ne 'Stage') { throw '-Watch is allowed only with Stage' }
$null = New-Item -ItemType Directory -Force -Path $backup
$mutex = New-Object System.Threading.Mutex($false,'Local\HASM-lb-launch-OwnerBridge')
$locked = $false
try {
    do {
        try {
            $locked = $mutex.WaitOne(0)
            if (-not $locked) { throw 'Another owner bridge operation is active' }
            switch ($Mode) { 'Stage' { $staged = Stage-Delivery; if ($AutoPublishIntake -and $staged) { $ApprovedHead = [string]$staged; Publish-Delivery } }; 'Publish' { Publish-Delivery }; 'Wake' { Wake-Worker } }
        } catch {
            if (-not $Watch) { throw }
            Write-Warning $_.Exception.Message
        } finally {
            if ($locked) { $mutex.ReleaseMutex(); $locked = $false }
        }
        if ($Watch) { Start-Sleep -Seconds $IntervalSeconds }
    } while ($Watch)
} finally { $mutex.Dispose() }
