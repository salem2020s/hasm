<#
.SYNOPSIS
  Owner-side import of a reviewed Local SDK bundle (owner decision F-04). Windows PowerShell 5.1 compatible, pure ASCII.
.DESCRIPTION
  Verifies the bundle sha256 against the manifest AND the value printed by the WSL export tool, runs git bundle verify, fetches ONLY refs/heads/local/<task>
  into a LOCAL branch of the repository, prints the log and the diff against origin/main for YOUR review, refuses protected paths, and NEVER pushes.
  The last line printed is the manual push command; your own Git Credential Manager credentials are used by that command and never reach WSL or the worker.
  Existing local branch: refused, unless -ReplaceExisting together with -ExpectedOldSha <the sha the branch has now> (lease semantics: the branch is replaced only if it still has that sha).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)] [string] $Manifest,
  [Parameter(Mandatory = $true)] [string] $ExpectedSha256,
  [string] $Repo = 'C:\HASM\Repository',
  [switch] $ReplaceExisting,
  [string] $ExpectedOldSha = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Stop-Import([string] $Message) { Write-Host ('REFUSED: ' + $Message); throw ('REFUSED: ' + $Message) }

# Native git call: stderr merged, never throws, returns an OBJECT (Code, Lines) so no collection is ever unwrapped by the pipeline.
function Invoke-Git([string[]] $GitArgs) {
  $prev = $ErrorActionPreference
  $ErrorActionPreference = 'Continue'
  try {
    $raw = & git -C $script:Repo -c core.hooksPath=.hasm-no-hooks -c gc.auto=0 @GitArgs 2>&1
    $code = $LASTEXITCODE
  } finally { $ErrorActionPreference = $prev }
  $lines = [string[]]@(@($raw) | ForEach-Object { [string]$_ })
  return [pscustomobject]@{ Code = [int]$code; Lines = $lines }
}
function Test-Hex([string] $Value, [int] $Length) { return ($Value -cmatch ('^[0-9a-f]{' + $Length + '}$')) }
function Test-Protected([string] $Path) {
  $p = $Path.Replace('\', '/').ToLowerInvariant()
  $rules = @('^claude\.md$', '/claude\.md$', '^agents\.md$', '/agents\.md$', '^\.github/', '/\.github/', '^tools/verify/', '^\.claude/', '/\.claude/', '^\.codex/', '/\.codex/',
    '^scripts/ops/local-sdk', '^docs/local-sdk', '^docs/claude-operations-reference\.md$', '^docs/session-rotation\.md$', '^docs/coordination\.md$',
    '^docs/integration-status\.md$', '^docs/decisions\.md$', '^docs/roadmap\.md$', '^docs/review-records/', '^scripts/session/', '^scripts/test-pg/',
    '\.sql$', '/migrations/', '/\.git[^/]*(/|$)', '^\.git[^/]*(/|$)', '/\.husky/', '^\.husky/', '/\.env', '^\.env', '\.local\.md$', '/\.mcp\.json$', '^\.mcp\.json$')
  foreach ($r in $rules) { if ($p -match $r) { return $true } }
  return $false
}

if (-not (Test-Path -LiteralPath $Manifest -PathType Leaf)) { Stop-Import ('manifest not found: ' + $Manifest) }
if (-not (Test-Path -LiteralPath $Repo -PathType Container)) { Stop-Import ('repository not found: ' + $Repo) }
$script:Repo = (Resolve-Path -LiteralPath $Repo).Path
$mfile = (Resolve-Path -LiteralPath $Manifest).Path
if ((Get-Item -LiteralPath $mfile).Length -gt 1048576) { Stop-Import 'manifest too large' }
$m = Get-Content -LiteralPath $mfile -Raw -Encoding UTF8 | ConvertFrom-Json

foreach ($k in @('schema', 'reservation_id', 'task_id', 'branch', 'ref', 'base_sha', 'head_sha', 'bundle', 'files')) {
  if (-not ($m.PSObject.Properties.Name -contains $k)) { Stop-Import ('manifest field missing: ' + $k) }
}
if ($m.schema -ne 'hasm-local-sdk-bundle-manifest/1') { Stop-Import 'unknown manifest schema' }
$branch = [string]$m.branch
if ($branch -cnotmatch '^local/LS-[0-9]{3,6}-[a-z0-9][a-z0-9-]{0,60}$') { Stop-Import ('branch is not an assigned local/LS-n-slug branch: ' + $branch) }
foreach ($seg in $branch.ToLowerInvariant().Split('/')) { if ($seg -eq 'main' -or $seg -eq 'master' -or $seg.StartsWith('release') -or $seg -eq 'head') { Stop-Import ('protected branch segment: ' + $seg) } }
if ([string]$m.ref -ne ('refs/heads/' + $branch)) { Stop-Import 'manifest ref differs from branch' }
$base = [string]$m.base_sha; $head = [string]$m.head_sha
if (-not (Test-Hex $base 40) -or -not (Test-Hex $head 40)) { Stop-Import 'base_sha or head_sha is not 40 lowercase hex' }
$bfile = [string]$m.bundle.file; $bsha = [string]$m.bundle.sha256
if ($bfile -cnotmatch '^LS-[0-9]{3,6}-[0-9a-f]{12}\.bundle$') { Stop-Import 'bundle file name is not a plain transfer name' }
if (-not (Test-Hex $bsha 64)) { Stop-Import 'manifest bundle sha256 is not 64 lowercase hex' }
$want = $ExpectedSha256.Trim().ToLowerInvariant()
if (-not (Test-Hex $want 64)) { Stop-Import '-ExpectedSha256 is not 64 hex' }
if ($want -ne $bsha) { Stop-Import 'the sha256 printed by the export tool differs from the manifest (manifest tampered or wrong bundle)' }
$bundle = Join-Path (Split-Path -Parent $mfile) $bfile
if (-not (Test-Path -LiteralPath $bundle -PathType Leaf)) { Stop-Import ('bundle not found: ' + $bundle) }
$actual = (Get-FileHash -LiteralPath $bundle -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -ne $bsha) { Stop-Import ('bundle sha256 mismatch: file ' + $actual + ' manifest ' + $bsha) }
Write-Host ('sha256 ok: ' + $actual)

$r = Invoke-Git @('rev-parse', '--git-dir')
if ($r.Code -ne 0) { Stop-Import ('not a git repository: ' + $script:Repo) }
$r = Invoke-Git @('bundle', 'verify', $bundle)
if ($r.Code -ne 0) { Stop-Import ('git bundle verify failed: ' + ($r.Lines -join ' ')) }
$r = Invoke-Git @('bundle', 'list-heads', $bundle)
if ($r.Code -ne 0) { Stop-Import 'git bundle list-heads failed' }
$heads = [string[]]@($r.Lines | Where-Object { $_ -match '^[0-9a-f]{40} ' })
if (@($heads).Count -ne 1) { Stop-Import ('the bundle must contain exactly ONE ref, found ' + @($heads).Count) }
if ($heads[0] -cne ($head + ' refs/heads/' + $branch)) { Stop-Import ('the bundle ref differs from the manifest: ' + $heads[0]) }
$r = Invoke-Git @('cat-file', '-e', ($base + '^{commit}'))
if ($r.Code -ne 0) { Stop-Import 'the base commit is not in this repository: run git fetch origin first' }
$r = Invoke-Git @('rev-parse', '--verify', 'refs/remotes/origin/main')
if ($r.Code -ne 0) { Stop-Import 'origin/main does not exist locally: run git fetch origin first' }
$r = Invoke-Git @('merge-base', '--is-ancestor', $base, 'refs/remotes/origin/main')
if ($r.Code -ne 0) { Stop-Import 'the base commit is not an ancestor of origin/main: run git fetch origin, or the base is not on main' }

$ref = 'refs/heads/' + $branch
$ex = Invoke-Git @('rev-parse', '--verify', '--quiet', $ref)
$exists = ($ex.Code -eq 0)
$oldSha = ''
if ($exists) {
  $oldSha = ([string]$ex.Lines[0]).Trim()
  if (-not $ReplaceExisting) { Stop-Import ('local branch ' + $branch + ' already exists at ' + $oldSha + '. To replace it pass -ReplaceExisting -ExpectedOldSha ' + $oldSha) }
  if ($ExpectedOldSha.Trim().ToLowerInvariant() -ne $oldSha) { Stop-Import ('lease failed: the branch is at ' + $oldSha + ', not at the -ExpectedOldSha you gave') }
  $cur = Invoke-Git @('symbolic-ref', '--short', '-q', 'HEAD')
  if ($cur.Code -eq 0 -and @($cur.Lines).Count -gt 0 -and ([string]$cur.Lines[0]).Trim() -eq $branch) { Stop-Import 'the branch is checked out; switch to another branch first' }
}

# Fetch ONLY the one ref from the bundle (fetch runs no repository hooks here: core.hooksPath points at a missing directory).
if ($exists) {
  $tmpRef = 'refs/hasm-import/' + $branch
  $r = Invoke-Git @('fetch', '--no-tags', '--no-recurse-submodules', $bundle, ('+' + $ref + ':' + $tmpRef))
  if ($r.Code -ne 0) { Stop-Import ('git fetch from the bundle failed: ' + ($r.Lines -join ' ')) }
  $r = Invoke-Git @('update-ref', $ref, $head, $oldSha)
  if ($r.Code -ne 0) { Stop-Import 'update-ref failed (lease)' }
  Invoke-Git @('update-ref', '-d', $tmpRef) | Out-Null
} else {
  $r = Invoke-Git @('fetch', '--no-tags', '--no-recurse-submodules', $bundle, ($ref + ':' + $ref))
  if ($r.Code -ne 0) { Stop-Import ('git fetch from the bundle failed: ' + ($r.Lines -join ' ')) }
}

function Undo-Import([string] $Why) {
  if ($exists) { Invoke-Git @('update-ref', $ref, $oldSha, $head) | Out-Null } else { Invoke-Git @('update-ref', '-d', $ref, $head) | Out-Null }
  Stop-Import ($Why + ' (the imported local branch was removed again)')
}
$r = Invoke-Git @('rev-parse', '--verify', $ref)
if ($r.Code -ne 0 -or ([string]$r.Lines[0]).Trim() -ne $head) { Undo-Import 'the imported branch head differs from the manifest' }

# Review gate: protected paths, symlinks, submodules, executable bits, and agreement with the manifest file list.
$r = Invoke-Git @('diff', '--raw', '--no-abbrev', '--no-renames', ('refs/remotes/origin/main...' + $ref))
if ($r.Code -ne 0) { Undo-Import 'git diff failed' }
$changed = New-Object 'System.Collections.Generic.List[string]'
$problems = New-Object 'System.Collections.Generic.List[string]'
foreach ($line in $r.Lines) {
  if ([string]::IsNullOrWhiteSpace($line)) { continue }
  $mm = [regex]::Match($line, '^:(\d{6}) (\d{6}) [0-9a-f]{40} [0-9a-f]{40} ([A-Z])\t(.+)$')
  if (-not $mm.Success) { $problems.Add('unparsable diff line: ' + $line); continue }
  $path = $mm.Groups[4].Value
  if ($path.StartsWith('"')) { $problems.Add('quoted (unusual) path: ' + $path); continue }
  $changed.Add($path)
  if (Test-Protected $path) { $problems.Add('protected path: ' + $path) }
  $mo = $mm.Groups[1].Value; $mn = $mm.Groups[2].Value; $st = $mm.Groups[3].Value
  if ($mo -eq '120000' -or $mn -eq '120000') { $problems.Add('symlink: ' + $path) }
  if ($mo -eq '160000' -or $mn -eq '160000') { $problems.Add('submodule: ' + $path) }
  if ($st -eq 'T') { $problems.Add('type change: ' + $path) }
  if ($st -ne 'D' -and $mn -ne '100644') { $problems.Add('file mode ' + $mn + ': ' + $path) }
}
$manifestFiles = [string[]]@(@($m.files) | ForEach-Object { [string]$_.path })
$a1 = [string[]]@($changed.ToArray() | Sort-Object)
$a2 = [string[]]@($manifestFiles | Sort-Object)
if (($a1 -join "`n") -ne ($a2 -join "`n")) { $problems.Add('the changed files differ from the manifest file list (manifest is advisory, but a mismatch is refused)') }
if ($problems.Count -gt 0) {
  foreach ($p in $problems) { Write-Host ('  - ' + $p) }
  Undo-Import ('the diff against origin/main is not acceptable (' + $problems.Count + ' problem(s))')
}

Write-Host ''
Write-Host ('=== git log --oneline origin/main..' + $branch + ' ===')
$r = Invoke-Git @('log', '--oneline', ('refs/remotes/origin/main..' + $ref))
foreach ($l in $r.Lines) { Write-Host $l }
Write-Host ''
Write-Host ('=== git diff --stat origin/main...' + $branch + ' ===')
$r = Invoke-Git @('diff', '--stat', ('refs/remotes/origin/main...' + $ref))
foreach ($l in $r.Lines) { Write-Host $l }
Write-Host ''
Write-Host ('REVIEW the diff yourself: git diff origin/main...' + $branch + ' . The manifest is advisory. Nothing has been pushed.')
Write-Host 'Pushes ONLY this branch, never main. Check first with a dry run, then push, from the repository directory:'
Write-Host ('  cd "' + $script:Repo + '"')
Write-Host ('  git push --dry-run origin ' + $branch)
Write-Host ('git push origin ' + $branch)
