# Windows owner-side delivery bridge. No model/API call, automatic merge or force push.
# Default: stage only; Publish requires exact-head approval. Owner may explicitly opt into automatic structurally audited intake publication. No merge or product approval.
[CmdletBinding()]
param(
    [ValidateSet('Stage','Publish','Wake')][string]$Mode = 'Stage',
    [Parameter(Mandatory=$true)][string]$Task,
    [string]$ApprovedHead,
    [Parameter(Mandatory=$true)][string]$ApprovedBase,
    [string[]]$Resolved = @(),
    [switch]$Watch,
    [switch]$AutoPublishIntake,
    [ValidateRange(30,3600)][int]$IntervalSeconds = 120
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = 'C:\HASM\Repository'
$distro = 'HASM-Worker'
if ($Task -cnotmatch '^lb-master-[0-9]{2,4}-full$') { throw 'Invalid package task' }
$worker = "/home/salem/hasm-local/$Task"
$kit = '/home/salem/hasm-local/kit'
$backup = Join-Path 'C:\HASM\local-intake' $Task
$unc = '\\wsl.localhost\HASM-Worker'
$branch = "refs/heads/local/$Task"
$evidence = "docs/evidence/$Task/"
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
# Admission is the immutable manifest from the exact owner-supplied launch commit.
Assert-Sha $ApprovedBase
$remoteUrl = (Win-Git @('remote','get-url','--push','origin')).Trim()
if ($remoteUrl -cnotin @('https://github.com/salem2020s/hasm.git','https://github.com/salem2020s/hasm','git@github.com:salem2020s/hasm.git')) { throw 'Unexpected Windows push remote' }
$fetchUrl = (Win-Git @('remote','get-url','origin')).Trim()
if ($fetchUrl -cnotin @('https://github.com/salem2020s/hasm.git','https://github.com/salem2020s/hasm','git@github.com:salem2020s/hasm.git')) { throw 'Unexpected Windows fetch remote' }
# Fix LB-1 delivery failure: fetch exact base once if absent, BEFORE verifying any bundle.
& git -C $repo cat-file -e "$ApprovedBase^{commit}" 2>$null
if ($LASTEXITCODE -ne 0) { $null = Win-Git @('fetch','--no-tags','origin',$ApprovedBase) }
$null = Win-Git @('cat-file','-e',"$ApprovedBase^{commit}")
$manifestPath = "docs/local-worker/packages/$Task/ADMISSION.json"
$manifest = (Win-Git @('show',"${ApprovedBase}:$manifestPath")) | ConvertFrom-Json
$expectedFields=@('version','task','status','assignment_sha256','scope','edit_existing','phases','capabilities','lead_reservation_record')
$actualFields=@($manifest.PSObject.Properties.Name)
if ($actualFields.Count -ne $expectedFields.Count -or @($expectedFields | Where-Object { $_ -cnotin $actualFields }).Count) { throw 'Incorrect manifest fields' }
if (($manifest.version -isnot [int] -and $manifest.version -isnot [long]) -or $manifest.version -ne 1 -or $manifest.task -cne $Task -or $manifest.status -cne 'APPROVED_FOR_LAUNCH') { throw 'Final approved package manifest required' }
if ($manifest.capabilities -isnot [Array] -or @($manifest.capabilities).Count -ne 0 -or $manifest.edit_existing -isnot [Array] -or @($manifest.edit_existing).Count -ne 0) { throw 'Backend/docs new-only profile required' }
if ($manifest.assignment_sha256 -cnotmatch '^[a-f0-9]{64}$' -or [string]::IsNullOrWhiteSpace($manifest.lead_reservation_record)) { throw 'Assignment hash and lead reservation required' }
$ownerScope = @($manifest.scope)
$ownerScopeHash = (Win-Git @('rev-parse',"${ApprovedBase}:$manifestPath")).Trim()
$protected = '^(CLAUDE\.md|\.github(/|$)|tools/verify(/|$)|tools/schema(/|$)|\.claude(/|$)|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|docs/COORDINATION\.md|docs/INTEGRATION-STATUS\.md|docs/DECISIONS\.md|scripts/ops/local-sdk(/|$)|scripts/ops/local-worker(/|$)|docs/local-worker(/|$))|(^|/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(/|$)'
function Test-ExactPath([string]$Path) {
    if ($Path -cnotmatch '^[A-Za-z0-9_][A-Za-z0-9._/-]*$' -or $Path.Contains('..') -or $Path -match $protected) { return $false }
    foreach ($part in $Path.Split('/')) {
        if (-not $part -or $part.StartsWith('.') -or $part.EndsWith('.') -or $part -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$') { return $false }
    }
    return $true
}
function Test-PackagePath([string]$Path) {
    if (-not (Test-ExactPath $Path)) { return $false }
    if ($Path -cmatch '^(src/backend/Hasm\.Infrastructure/(Recurring|Reporting|Inventory/Reservations|Ledger/FxRates|Purchasing|Sales|PrintTemplates|Alerts|Inbox)/|tests/(unit/Hasm\.Infrastructure\.Tests|integration/Hasm\.Database\.IntegrationTests|integration/Hasm\.Api\.Tests)/)[A-Za-z0-9_./-]+\.cs$') {
        return $Path -notmatch '(?:^|/)(?:Program|PermissionCatalog|PrivilegedAccess|CompanyRuntimePrivileges|SystemRuntimePrivileges|[A-Za-z0-9_]*(?:Setup|Registration|Gate|Foundation|Endpoints|Migration|Permissions))\.cs$'
    }
    return $Path -cmatch '^docs/(user-guide|admin-guide|runbooks/linux|api-reference)/[A-Za-z0-9_./-]+\.md$'
}
function Test-DeliveryPath([string]$Path) {
    if (-not (Test-ExactPath $Path)) { return $false }
    if ($Path.StartsWith($evidence,[StringComparison]::Ordinal)) { return $Path -cmatch '\.(md|json|txt)$' }
    return ((Test-PackagePath $Path) -and $Path -cin $ownerScope)
}
if ($manifest.scope -isnot [Array] -or $ownerScope.Count -lt 2 -or $ownerScope.Count -gt 1000 -or @($ownerScope | Where-Object { $_ -ceq "$evidence**" }).Count -ne 1) { throw 'Invalid owner scope' }
$names = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($g in $ownerScope) {
    if ($g -isnot [string] -or -not $names.Add($g)) { throw 'Duplicate or non-string scope path' }
    if ($g -ceq "$evidence**") { continue }
    if (-not (Test-PackagePath $g)) { throw "Non-exact or forbidden scope: $g" }
}
$paths=@($ownerScope | Where-Object { $_ -cne "$evidence**" })
foreach ($p in $paths) {
    $parts=$p.Split('/')
    for ($i=1; $i -lt $parts.Count; $i++) {
        if ($names.Contains(($parts[0..($i-1)] -join '/'))) { throw 'File/ancestor collision' }
    }
}
$phaseFields=@('id','title','acceptance','paths','requirements','admission_evidence')
$ids=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$allocated=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($manifest.phases -isnot [Array] -or @($manifest.phases).Count -lt 1 -or @($manifest.phases).Count -gt 100) { throw 'Invalid phases' }
foreach ($phase in @($manifest.phases)) {
    $fields=@($phase.PSObject.Properties.Name)
    if ($fields.Count -ne $phaseFields.Count -or @($phaseFields | Where-Object { $_ -cnotin $fields }).Count) { throw 'Invalid phase fields' }
    if ($phase.id -isnot [string] -or $phase.id -cnotmatch '^P-[A-Z][A-Z0-9-]{0,39}$' -or -not $ids.Add($phase.id) -or $phase.title -isnot [string] -or [string]::IsNullOrWhiteSpace($phase.title)) { throw 'Invalid or duplicate phase' }
    foreach ($k in @('acceptance','requirements','admission_evidence','paths')) {
        if ($phase.$k -isnot [Array] -or @($phase.$k).Count -lt 1 -or @($phase.$k | Where-Object { $_ -isnot [string] -or [string]::IsNullOrWhiteSpace($_) }).Count) { throw "Missing phase field $k" }
    }
    foreach ($p in @($phase.paths)) {
        if ($p -cnotin $paths -or -not $allocated.Add($p)) { throw "Overlap or unadmitted phase path: $p" }
    }
    if (@($phase.paths | Where-Object { $_ -clike 'src/*' }).Count -and -not @($phase.paths | Where-Object { $_ -clike 'tests/*' }).Count) { throw 'Production phase needs tests' }
}
if ($allocated.Count -ne $paths.Count) { throw 'Unallocated scope' }
$basePaths=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($p in ((Win-Git @('ls-tree','-r','--name-only',$ApprovedBase)) -split '\r?\n')) { if ($p) { $null=$basePaths.Add($p) } }
foreach ($p in ($paths+@($evidence.TrimEnd('/')))) {
    $parts=$p.Split('/')
    for ($i=1; $i -le $parts.Count; $i++) {
        if ($basePaths.Contains(($parts[0..($i-1)] -join '/'))) { throw "Existing base path or ancestor: $p" }
    }
    foreach ($existing in $basePaths) {
        if ($existing.StartsWith("$p/",[StringComparison]::OrdinalIgnoreCase)) { throw "Existing base tree: $p" }
    }
}
function Assert-OwnerHistory([string]$Base,[string]$Head) {
    if ($Base -cne $ApprovedBase) { throw 'Intake base differs from owner-approved base' }
    if ((Win-Git @('rev-parse',"${ApprovedBase}:$manifestPath")).Trim() -cne $ownerScopeHash) { throw 'Pinned manifest mismatch' }
    $null = Win-Git @('merge-base','--is-ancestor',$Base,$Head)
    if ((Win-Git @('rev-list','--merges',"$Base..$Head")).Trim()) { throw 'Merge commit in delivery history' }
    $commits = @((Win-Git @('rev-list','--reverse',"$Base..$Head")) -split '\r?\n' | Where-Object { $_ })
    if (-not $commits.Count) { throw 'No local history to audit' }
    $historyNames=[System.Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($commit in $commits) {
        Assert-Sha $commit
        $ids = @((Win-Git @('show','-s','--format=%an <%ae>%n%cn <%ce>',$commit)) -split '\r?\n')
        if ($ids.Count -ne 2 -or @($ids | Where-Object { $_ -cne 'Claude Local <claude-local@hasm.invalid>' }).Count) { throw "Unexpected commit identity: $commit" }
        $rows = @((Win-Git @('diff-tree','--no-commit-id','--raw','--no-abbrev','--no-renames','-r',$commit)) -split '\r?\n' | Where-Object { $_ })
        foreach ($row in $rows) {
            if ($row -cnotmatch '^:([0-9]{6}) ([0-9]{6}) [0-9a-f]{40} [0-9a-f]{40} ([AM])\t([A-Za-z0-9_][A-Za-z0-9._/-]*)$') { throw "Unsupported history change: $commit" }
            $oldMode=$Matches[1]; $newMode=$Matches[2]; $status=$Matches[3]; $p=$Matches[4]
            if (-not (Test-DeliveryPath $p) -or $newMode -ne '100644' -or ($status -eq 'M' -and $oldMode -ne $newMode)) { throw "Protected, unsafe or mode-changing history path: $p" }
            if ($basePaths.Contains($p)) { throw "Existing file in new-only reservation: $p" }
            if ($historyNames.ContainsKey($p) -and $historyNames[$p] -cne $p) { throw "Case-colliding history path: $p" }
            $historyNames[$p]=$p
        }
    }
    # Structural history restrictions only; never content, secret, accounting
    # or independent product review.
    $audit=[ordered]@{task=$Task;base=$Base;head=$Head;commits=$commits.Count;manifestBlob=$ownerScopeHash;result='STRUCTURAL_HISTORY_PASS';review='PENDING'}
    $auditPath=Join-Path $backup "$Head.audit.json"
    $audit | ConvertTo-Json | Set-Content -LiteralPath $auditPath -Encoding UTF8
    Write-Host "OWNER_HISTORY_AUDIT_OK $Head ($($commits.Count) commits; independent review pending)"
}
function Get-WorkerState {
    $head = (Wsl-Git @('rev-parse','HEAD')).Trim()
    Assert-Sha $head
    if ((Wsl-Git @('symbolic-ref','HEAD')).Trim() -cne $branch) { throw 'Wrong worker branch' }
    if ((Wsl-Git @('remote','get-url','--push','origin')).Trim() -cne 'no-push://disabled-for-local-worker') { throw 'Worker push guard changed' }
    $base = (Wsl-Run @('cat',"$kit/tasks/$Task.base")).Trim()
    Assert-Sha $base
    $null = Wsl-Run @('cmp',"$kit/tasks/$Task.base","$worker/.local-worker/BASE_SHA")
    $null = Wsl-Run @('cmp',"$kit/tasks/$Task.allowed","$worker/.local-worker/allowed-paths.txt")
    if ($base -cne $ApprovedBase) { throw 'Worker base differs from owner-approved base' }
    $actual=@((Wsl-Run @('cat',"$kit/tasks/$Task.allowed")) -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if (($actual -join [Environment]::NewLine) -cne ($ownerScope -join [Environment]::NewLine)) { throw 'Worker scope differs from Windows owner scope' }
    [pscustomobject]@{ Head=$head; Base=$base; Dirty=[bool]((Wsl-Git @('status','--porcelain','--untracked-files=all')).Trim()) }
}
function Get-RemoteHead {
    # A new V4 delivery branch does not yet exist. Distinguish an empty successful listing from a failed remote query.
    $line = (Win-Git @('ls-remote','origin',$branch)).Trim()
    if (-not $line) { return '' }
    if ($line -cnotmatch ('^([0-9a-f]{40})\s+'+[regex]::Escape($branch)+'$')) { throw 'Unexpected remote branch response' }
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
    if ($AutoPublishIntake -and (Get-RemoteHead) -ceq $s.Head) { Write-Host "ALREADY_PUBLISHED $($s.Head)"; return }
    $ref = "refs/hasm-intake/$Task/$($s.Head)"
    $dst = Join-Path $backup "$($s.Head).bundle"
    $receipt = "$dst.sha256"
    if (-not (Test-Path -LiteralPath $dst) -or -not (Test-Path -LiteralPath $receipt)) {
        # Existing trusted finish.sh enforces scope, authorship, modes, binary policy and clean history.
        $transfer = "/home/salem/hasm-local/transfer/bridge-$([guid]::NewGuid().ToString('N'))"
        $result = Wsl-Run @('bash',"$kit/finish.sh",'--dir',$worker,'--transfer',$transfer,'--kit',$kit)
        $lines = @($result -split '\r?\n' | Where-Object { $_ -clike 'EXPORTED bundle=*' })
        if ($lines.Count -ne 1 -or $lines[0] -cnotmatch ('^EXPORTED bundle=(/home/salem/hasm-local/transfer/bridge-[a-f0-9]{32}/'+[regex]::Escape($Task)+'-[a-f0-9]{12}\.bundle) sha256=([a-f0-9]{64}) head=([a-f0-9]{40}) base=([a-f0-9]{40}) branch=local/'+[regex]::Escape($Task)+'$')) { throw 'Unexpected finish export' }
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
    $ref = "refs/hasm-intake/$Task/$ApprovedHead"
    if ((Win-Git @('rev-parse',$ref)).Trim() -cne $ApprovedHead) { throw 'Intake ref mismatch' }
    Assert-OwnerHistory $ApprovedBase $ApprovedHead
    $remote = Get-RemoteHead
    if ($remote -ceq $ApprovedHead) { Write-Host "ALREADY_PUBLISHED $remote"; return }
    if ($remote) {
        $null = Win-Git @('fetch','--no-tags','origin',$branch)
        $null = Win-Git @('merge-base','--is-ancestor',$remote,$ApprovedHead)
    }
    # First publication creates only the owner-approved package branch. All pushes remain non-force and exact-head approved.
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
    $temp = Join-Path $dir "$Task.resume.$nonce.tmp"
    $json = [ordered]@{nonce=$nonce;base=$ApprovedBase;head=$ApprovedHead;resolved=@($Resolved)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($temp,$json,(New-Object System.Text.UTF8Encoding($false)))
    $null = Wsl-Run @('mv','-f','--',"$kit/tasks/$Task.resume.$nonce.tmp","$kit/tasks/$Task.resume.json")
    Write-Host "RESUME_EVENT_WRITTEN $nonce (requires package console already in dependency wait; no permission change)"
}
if ($AutoPublishIntake -and (-not $Watch -or $Mode -ne 'Stage')) { throw 'AutoPublishIntake requires Stage Watch and explicit owner approval' }
if ($Watch -and $Mode -ne 'Stage') { throw '-Watch is allowed only with Stage' }
$null = New-Item -ItemType Directory -Force -Path $backup
$mutex = New-Object System.Threading.Mutex($false,'Local\HASM-lb-next-OwnerBridge')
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
