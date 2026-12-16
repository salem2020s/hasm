# Windows owner-side delivery bridge. No model/API call, automatic merge or force push.
# Default: stage only; Publish requires exact-head approval. Owner may explicitly opt into automatic structurally audited intake publication. No merge or product approval.
[CmdletBinding()]
param(
    [ValidateSet('Stage','Publish','Wake')][string]$Mode = 'Stage',
    [string]$ApprovedHead,
    [Parameter(Mandatory=$true)][string]$ApprovedBase,
    [string[]]$Resolved = @(),
    [switch]$Watch,
    [switch]$AutoPublishIntake,
    [ValidateRange(30,3600)][int]$IntervalSeconds = 120,
    [ValidateSet('lb-next','lb-master-03-full')][string]$Task = 'lb-next'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = 'C:\HASM\Repository'
$distro = 'HASM-Worker'
if ($Task -cnotin @('lb-next','lb-master-03-full')) { throw 'Unsupported task' }
$isM3 = $Task -ceq 'lb-master-03-full'
if ($isM3 -and $AutoPublishIntake) { throw 'MASTER-03 requires explicit exact-head owner Publish after content and secret review' }
$worker = "/home/salem/hasm-local/$Task"
$kit = '/home/salem/hasm-local/kit'
$backup = "C:\HASM\local-intake\$Task"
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
    if ($Value -cnotmatch '^[0-9a-f]{40}\z') { throw 'Expected an exact full commit SHA' }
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
$manifestPath = 'docs/local-worker/next/LB-NEXT-ADMISSION.json'
if ($isM3) {
    $sourceBase='b83fc1f6c8d79fff322954a01633900af378f6b1'
    $manifestPath='docs/local-worker/packages/lb-master-03-full/ADMISSION.json'
    $assignmentPath='docs/local-worker/packages/lb-master-03-full/ASSIGNMENT.md'
    if ((Win-Git @('rev-list','--parents','-n','1',$ApprovedBase)).Trim() -cne "$ApprovedBase $sourceBase") { throw 'MASTER-03 pin must directly follow the reviewed code base' }
    $pinRows=@((Win-Git @('diff','--name-status','--no-renames',$sourceBase,$ApprovedBase)) -split '\r?\n' | Where-Object { $_ })
    $tab=[char]9
    if ($pinRows.Count -ne 2 -or "A$tab$manifestPath" -cnotin $pinRows -or "A$tab$assignmentPath" -cnotin $pinRows) { throw 'MASTER-03 pin may add only admission and assignment' }
    foreach ($p in @($manifestPath,$assignmentPath)) {
        if ((Win-Git @('ls-tree',$ApprovedBase,'--',$p)) -cnotmatch ('^100644 blob [0-9a-f]{40}\t'+[regex]::Escape($p)+'\z')) { throw 'Invalid pin metadata file mode' }
    }
}
$manifest = (Win-Git @('show',"${ApprovedBase}:$manifestPath")) | ConvertFrom-Json
if ($manifest.version -ne 1 -or $manifest.task -cne $Task -or $manifest.status -cne 'APPROVED_FOR_LAUNCH' -or @($manifest.capabilities).Count -ne 0) { throw 'Final admitted backend manifest required' }
$requiredIds=@('P-REC','P-RPT','P-RES','P-FXS','P-PUR','P-SAL','P-QA')
$m3PhasePaths=@{
    'P-B-1'=@(
        'src/backend/Hasm.Infrastructure/Reporting/ReceivablesReportDefinitions.cs',
        'src/backend/Hasm.Infrastructure/Reporting/StockReportDefinitions.cs',
        'src/backend/Hasm.Infrastructure/Reporting/ChequeAndAggregationReportDefinitions.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ReportData/ExtraReportDefinitionsTests.cs'
    )
    'P-B-2'=@(
        'src/backend/Hasm.Infrastructure/Reporting/ReportDiscoveryService.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ReportData/ReportDiscoveryServiceTests.cs',
        'tests/integration/Hasm.Database.IntegrationTests/Reporting/ReportDiscoveryPgTests.cs'
    )
    'P-B-3'=@(
        'src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintSampleData.cs',
        'src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintPreviewService.cs',
        'tests/unit/Hasm.Infrastructure.Tests/PrintPreviewServiceTests.cs'
    )
    'P-B-4'=@(
        'src/backend/Hasm.Infrastructure/PrintTemplates/CommercialSources/ChequePrintSource.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ChequePrintSourceTests.cs',
        'tests/integration/Hasm.Database.IntegrationTests/ChequePrintSourcePgTests.cs'
    )
    'P-B-6'=@(
        'src/backend/Hasm.Infrastructure/Alerts/OperationalAlertEvaluator.cs',
        'tests/unit/Hasm.Infrastructure.Tests/OperationalAlertEvaluatorTests.cs',
        'src/backend/Hasm.Infrastructure/Alerts/OperationalAlertSnapshots.cs',
        'tests/unit/Hasm.Infrastructure.Tests/OperationalAlertSnapshotsTests.cs'
    )
}
if ($isM3) { $requiredIds=@('P-B-1','P-B-2','P-B-3','P-B-4','P-B-6') }
$actualIds=@($manifest.phases | ForEach-Object { $_.id })
if ($actualIds.Count -ne $requiredIds.Count -or @($requiredIds | Where-Object { $_ -cnotin $actualIds }).Count -ne 0) { throw 'Full exact package phase admission required' }
$ownerScope = @($manifest.scope)
$editExisting = @($manifest.edit_existing)
if (-not $ownerScope.Count -or ($evidence+'**') -cnotin $ownerScope) { throw 'Invalid owner scope' }
$m3Paths=@()
if ($isM3) {
    $m3Paths=@($requiredIds | ForEach-Object { $m3PhasePaths[$_] })
    $expected=@($m3Paths)+@($evidence+'**')
    if ($ownerScope.Count -ne $expected.Count -or @($expected | Where-Object { $_ -cnotin $ownerScope }).Count -or $editExisting.Count) { throw 'MASTER-03 requires exact new-only scope' }
    if ($manifest.assignment_sha256 -cnotmatch '^[a-f0-9]{64}\z' -or [string]::IsNullOrWhiteSpace($manifest.lead_reservation_record)) { throw 'Assignment hash and lead reservation required' }
    foreach ($phase in $manifest.phases) {
        $paths=@($m3PhasePaths[$phase.id])
        if (@($phase.paths).Count -ne $paths.Count -or @($paths | Where-Object { $_ -cnotin $phase.paths }).Count) { throw "Wrong exact phase paths: $($phase.id)" }
    }
}
$ownerScopeHash = (Win-Git @('rev-parse',"${ApprovedBase}:$manifestPath")).Trim()
foreach ($g in $ownerScope) {
    if ($g -ceq ($evidence+'**')) { continue }
    if ($isM3) { if ($g -cnotin $m3Paths) { throw "Non-exact MASTER-03 path: $g" }; continue }
    if ($g -cnotmatch '^(src/backend/Hasm\.Infrastructure/(Recurring|Reporting/Designer|Inventory/Reservations|Ledger/FxRates|Purchasing|Sales)/|tests/(unit/Hasm\.Infrastructure\.Tests|integration/Hasm\.Database\.IntegrationTests)/)[A-Za-z0-9_./-]+\.cs\z' -or $g.Contains('..') -or $g -match '(?:^|/)(?:Program|PermissionCatalog|PrivilegedAccess|CompanyRuntimePrivileges|SystemRuntimePrivileges|[A-Za-z0-9_]*Setup|[A-Za-z0-9_]*Gate|[A-Za-z0-9_]*Foundation)\.cs\z') { throw "Non-exact or forbidden scope: $g" }
}
foreach ($p in $editExisting) { if ($p -cnotin $ownerScope -or $p.Contains('*')) { throw "Invalid existing edit path: $p" } }
# Source tripwire only; exact-head semantic review and secret review remain mandatory.
function Assert-M3Source([string]$Path,[string]$Commit) {
    if (-not $Path.EndsWith('.cs',[StringComparison]::Ordinal)) { return }
    $source=Win-Git @('show',"$($Commit):$Path")
    if ($source.Contains([char]0xFFFD) -or $source.Contains([char]0) -or $source -cmatch '\b(?:partial|ModuleInitializer(?:Attribute)?)\b|\[\s*(?:assembly|module)\s*:|\\[uU][0-9a-fA-F]') { throw "Forbidden C# content: $Path ($Commit)" }
    if ($Path -cmatch '^src/backend/Hasm\.Infrastructure/(Reporting|PrintTemplates|Alerts)/') {
        $expected='Hasm.Infrastructure.'+$Matches[1]
    } elseif ($Path -cmatch '^tests/(?:unit|integration)/(Hasm\.(?:Infrastructure\.Tests|Database\.IntegrationTests))/') {
        $expected=$Matches[1]
    } else { throw "C# module outside scope: $Path" }
    $namespaces=[regex]::Matches($source,'\bnamespace\s+([A-Za-z_][A-Za-z0-9_.]*)\s*[;{]')
    if (-not $namespaces.Count) { throw "Missing explicit namespace: $Path" }
    foreach ($ns in $namespaces) {
        $name=$ns.Groups[1].Value
        if ($name -cne $expected -and -not $name.StartsWith("$expected.",[StringComparison]::Ordinal)) { throw "Namespace outside reserved module: $Path" }
    }
}
function Assert-M3HistoryPath([string]$Path) {
    if ($Path -cnotmatch '^[A-Za-z0-9_][A-Za-z0-9._/-]*\z' -or $Path.Contains('..')) { throw "Unsafe path: $Path" }
    foreach ($part in $Path.Split('/')) {
        if (-not $part -or $part.StartsWith('.') -or $part.EndsWith('.') -or $part -match '^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\..*)?\z') { throw "Unsafe path component: $Path" }
    }
    if ($Path -cin $m3Paths) { return }
    if (-not $Path.StartsWith($evidence,[StringComparison]::Ordinal) -or $Path -cnotmatch '\.(md|json|txt)\z') { throw "History outside exact MASTER-03 scope: $Path" }
}
function Assert-OwnerHistory([string]$Base,[string]$Head) {
    if ($Base -cne $ApprovedBase) { throw 'Intake base differs from owner-approved base' }
    if ((Win-Git @('rev-parse',"${ApprovedBase}:$manifestPath")).Trim() -cne $ownerScopeHash) { throw 'Pinned manifest mismatch' }
    $null = Win-Git @('merge-base','--is-ancestor',$Base,$Head)
    if ((Win-Git @('rev-list','--merges',"$Base..$Head")).Trim()) { throw 'Merge commit in delivery history' }
    $commits = @((Win-Git @('rev-list','--reverse',"$Base..$Head")) -split '\r?\n' | Where-Object { $_ })
    if (-not $commits.Count) { throw 'No local history to audit' }
    $pathComparer=[StringComparer]::Ordinal
    if ($isM3) { $pathComparer=[StringComparer]::OrdinalIgnoreCase }
    $basePaths = [System.Collections.Generic.HashSet[string]]::new($pathComparer)
    $m3HistoryNames=[System.Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $m3HistoryFiles=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($path in ((Win-Git @('ls-tree','-r','--name-only',$Base)) -split '\r?\n')) { $null = $basePaths.Add($path) }
    if ($isM3) {
        foreach ($p in @($m3Paths)+@($evidence.TrimEnd('/'))) {
            $parts=$p.Split('/')
            for ($i=1; $i -le $parts.Count; $i++) {
                if ($basePaths.Contains(($parts[0..($i-1)] -join '/'))) { throw "New-only base collision: $p" }
            }
            foreach ($existing in $basePaths) {
                if ($existing.StartsWith("$p/",[StringComparison]::OrdinalIgnoreCase)) { throw "New-only subtree collision: $p" }
            }
        }
    }
    $protected = '^(CLAUDE\.md|\.github(/|$)|tools/verify(/|$)|tools/schema(/|$)|\.claude(/|$)|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|docs/COORDINATION\.md|docs/INTEGRATION-STATUS\.md|docs/DECISIONS\.md|scripts/ops/local-sdk(/|$)|scripts/ops/local-worker(/|$)|docs/local-worker(/|$))|(^|/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(/|$)'
    foreach ($commit in $commits) {
        Assert-Sha $commit
        $ids = @((Win-Git @('show','-s','--format=%an <%ae>%n%cn <%ce>',$commit)) -split '\r?\n')
        if ($ids.Count -ne 2 -or @($ids | Where-Object { $_ -cne 'Claude Local <claude-local@hasm.invalid>' }).Count) { throw "Unexpected commit identity: $commit" }
        $rows = @((Win-Git @('diff-tree','--no-commit-id','--raw','--no-abbrev','--no-renames','-r',$commit)) -split '\r?\n' | Where-Object { $_ })
        foreach ($row in $rows) {
            if ($row -cnotmatch '^:([0-9]{6}) ([0-9]{6}) [0-9a-f]{40} [0-9a-f]{40} ([AM])\t([A-Za-z0-9_][A-Za-z0-9._/-]*)\z') { throw "Unsupported history change: $commit" }
            $oldMode=$Matches[1]; $newMode=$Matches[2]; $status=$Matches[3]; $p=$Matches[4]
            if ($p.Contains('..') -or $p -match $protected -or $newMode -ne '100644' -or ($status -eq 'M' -and $oldMode -ne $newMode)) { throw "Protected, unsafe or mode-changing history path: $p" }
            $allowed=$false
            foreach ($g in $ownerScope) {
                if ($p -cmatch ('^'+[regex]::Escape($g).Replace('\*','.*')+'\z')) { $allowed=$true; break }
            }
            if (-not $allowed) { throw "History path outside owner scope: $p ($commit)" }
            if ($basePaths.Contains($p) -and $p -cnotin $editExisting) { throw "Existing file in new-only reservation: $p" }
            if ($isM3) {
                Assert-M3HistoryPath $p
                if (($status -eq 'A' -and ($oldMode -ne '000000' -or $m3HistoryFiles.Contains($p))) -or ($status -eq 'M' -and ($oldMode -ne '100644' -or -not $m3HistoryFiles.Contains($p)))) { throw "Invalid historical change: $p" }
                $parts=$p.Split('/')
                for ($i=1; $i -le $parts.Count; $i++) {
                    $name=($parts[0..($i-1)] -join '/')
                    if ($m3HistoryNames.ContainsKey($name) -and $m3HistoryNames[$name] -cne $name) { throw "Case-colliding history path: $name" }
                    if ($i -lt $parts.Count -and $m3HistoryFiles.Contains($name)) { throw "Historical file/ancestor collision: $p" }
                    $m3HistoryNames[$name]=$name
                }
                foreach ($prior in $m3HistoryFiles) {
                    if ($prior.StartsWith("$p/",[StringComparison]::OrdinalIgnoreCase)) { throw "Historical subtree collision: $p" }
                }
                $null=$m3HistoryFiles.Add($p)
                Assert-M3Source $p $commit
            }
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
    if ($line -cnotmatch ('^([0-9a-f]{40})\s+'+[regex]::Escape($branch)+'\z')) { throw 'Unexpected remote branch response' }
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
    if ($hash -cnotmatch '^[a-f0-9]{64}\z' -or (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ine $hash) { throw 'Backup checksum mismatch' }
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
        if ($lines.Count -ne 1 -or $lines[0] -cnotmatch ('^EXPORTED bundle=(/home/salem/hasm-local/transfer/bridge-[a-f0-9]{32}/'+[regex]::Escape($Task)+'-[a-f0-9]{12}\.bundle) sha256=([a-f0-9]{64}) head=([a-f0-9]{40}) base=([a-f0-9]{40}) branch=local/'+[regex]::Escape($Task)+'\z')) { throw 'Unexpected finish export' }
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
    if ($isM3) {
        $null = Win-Git @('-c','fetch.fsckObjects=true','-c','transfer.fsckObjects=true','fetch','--no-tags',$dst,"$($branch):$($ref)")
    } else {
        $null = Win-Git @('fetch','--no-tags',$dst,"$($branch):$($ref)")
    }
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
    # First publication creates only local/lb-next. All pushes remain non-force and exact-head approved.
    $null = Win-Git @('push','origin',"$($ApprovedHead):$($branch)")
    if ((Get-RemoteHead) -cne $ApprovedHead) { throw 'Remote verification mismatch' }
    Write-Host "PUBLISHED_VERIFIED $ApprovedHead"
}
function Wake-Worker {
    Assert-Sha $ApprovedHead
    Assert-Sha $ApprovedBase
    if (-not $Resolved.Count -or @($Resolved | Where-Object { $_ -cnotmatch '^N-[0-9]{1,6}\z' }).Count) { throw 'Provide exact approved resolved dependency IDs' }
    $s = Get-WorkerState
    if ($s.Dirty -or $s.Head -cne $ApprovedHead -or $s.Base -cne $ApprovedBase) { throw 'Worker state differs; do not wake' }
    $dir = "$unc\home\salem\hasm-local\kit\tasks"
    $nonce = [guid]::NewGuid().ToString('N')
    $temp = Join-Path $dir "$Task.resume.$nonce.tmp"
    $json = [ordered]@{nonce=$nonce;base=$ApprovedBase;head=$ApprovedHead;resolved=@($Resolved)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($temp,$json,(New-Object System.Text.UTF8Encoding($false)))
    $null = Wsl-Run @('mv','-f','--',"$kit/tasks/$Task.resume.$nonce.tmp","$kit/tasks/$Task.resume.json")
    Write-Host "RESUME_EVENT_WRITTEN $nonce (requires LB console already in dependency wait; no permission change)"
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
