<#
.SYNOPSIS
  Owner-side import of a reviewed Local SDK bundle (owner decision F-04). Windows PowerShell 5.1 compatible, pure ASCII.
.DESCRIPTION
  Copies the manifest and the bundle into a private owner-only temp directory FIRST and hashes, verifies and fetches ONLY from that copy (the transfer directory is never trusted after the copy).
  The manifest head and the bundle sha256 are bound to the two values the WSL export tool printed (-ExpectedHead, -ExpectedSha256), which you wrote down out of band.
  Then: git bundle verify, the bundle prerequisite must equal the manifest base, fetches ONLY refs/heads/local/<task> into a LOCAL branch, prints the log and the diff against origin/main for YOUR review,
  refuses protected paths, and NEVER pushes. The last line printed is the manual push command; your own Git Credential Manager credentials are used by that command and never reach WSL or the worker.
  Any error after the fetch removes the imported branch again (only if this run created or replaced it).
  Lease: the manifest records whether the reservation was expired AT EXPORT TIME. Such an import is refused unless you pass -AllowExpiredLease (then it is printed in the review output).
  Existing local branch: refused, unless -ReplaceExisting together with -ExpectedOldSha <the sha the branch has now> (lease semantics: the branch is replaced only if it still has that sha).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)] [string] $Manifest,
  [Parameter(Mandatory = $true)] [string] $ExpectedSha256,
  [Parameter(Mandatory = $true)] [string] $ExpectedHead,
  [string] $Repo = 'C:\HASM\Repository',
  [switch] $ReplaceExisting,
  [string] $ExpectedOldSha = '',
  [switch] $AllowExpiredLease,
  [switch] $SimulateFaultAfterFetch   # TEST HOOK ONLY (proves the rollback of the imported branch); never printed in any command, never use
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
# StrictMode-safe optional property read (a missing property would otherwise throw PropertyNotFound).
function Get-Prop($Obj, [string] $Name, $Default) {
  if ($null -ne $Obj -and ($Obj.PSObject.Properties.Name -contains $Name)) { $found = $Obj.$Name; return ,$found }
  return ,$Default
}
# Windows path forms that name the same file as a protected path (review L-2): alternate data streams, trailing dots and spaces, 8.3 short names, reserved device names, case folding.
function Test-Protected([string] $Path) {
  $raw = $Path.Replace('\', '/')
  if ($raw.Contains(':')) { return $true }
  $segs = New-Object 'System.Collections.Generic.List[string]'
  foreach ($seg in $raw.Split('/')) {
    $t = $seg.TrimEnd('.', ' ')
    if ($t -match '~[0-9]') { return $true }
    $stem = $t.Split('.')[0].TrimEnd(' ').ToLowerInvariant()
    if ($stem -match '^(con|prn|aux|nul|conin\$|conout\$|com[0-9]|lpt[0-9])$') { return $true }
    $segs.Add($t)
  }
  $p = ($segs.ToArray() -join '/').ToLowerInvariant()
  $rules = @('^claude\.md$', '/claude\.md$', '^agents\.md$', '/agents\.md$', '^\.github/', '/\.github/', '^tools/verify/', '^\.claude/', '/\.claude/', '^\.codex/', '/\.codex/',
    '^scripts/ops/local-sdk', '^docs/local-sdk', '^docs/claude-operations-reference\.md$', '^docs/session-rotation\.md$', '^docs/coordination\.md$',
    '^docs/integration-status\.md$', '^docs/decisions\.md$', '^docs/roadmap\.md$', '^docs/review-records/', '^scripts/session/', '^scripts/test-pg/',
    '\.sql$', '/migrations/', '/\.git[^/]*(/|$)', '^\.git[^/]*(/|$)', '/\.husky/', '^\.husky/', '/\.env', '^\.env', '\.local\.md$', '/\.mcp\.json$', '^\.mcp\.json$')
  foreach ($r in $rules) { if ($p -match $r) { return $true } }
  return $false
}
# Undo the imported local branch (review L-1). Idempotent. Acts only if THIS run created or replaced the branch and the review gate has not passed.
function Restore-Import {
  if (-not $script:Imported -or $script:Accepted) { return }
  $script:Imported = $false
  if ($script:Existed) { Invoke-Git @('update-ref', $script:Ref, $script:OldSha, $script:Head) | Out-Null } else { Invoke-Git @('update-ref', '-d', $script:Ref, $script:Head) | Out-Null }
}
function Undo-Import([string] $Why) { Restore-Import; Stop-Import ($Why + ' (the imported local branch was removed again)') }

$script:Imported = $false; $script:Accepted = $false; $script:Existed = $false; $script:Ref = ''; $script:OldSha = ''; $script:Head = ''; $script:TmpRef = ''
$wantHead = $ExpectedHead.Trim().ToLowerInvariant()
if (-not (Test-Hex $wantHead 40)) { Stop-Import '-ExpectedHead is not 40 lowercase hex (use the value printed by the export tool)' }
$want = $ExpectedSha256.Trim().ToLowerInvariant()
if (-not (Test-Hex $want 64)) { Stop-Import '-ExpectedSha256 is not 64 hex' }
if (-not (Test-Path -LiteralPath $Manifest -PathType Leaf)) { Stop-Import ('manifest not found: ' + $Manifest) }
if (-not (Test-Path -LiteralPath $Repo -PathType Container)) { Stop-Import ('repository not found: ' + $Repo) }
$script:Repo = (Resolve-Path -LiteralPath $Repo).Path
$mfile = (Resolve-Path -LiteralPath $Manifest).Path

# Review M-2: everything below works on a private copy; the transfer directory is read exactly once per file.
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('hasm-import-' + [guid]::NewGuid().ToString('N'))
[void][System.IO.Directory]::CreateDirectory($work)
try {
  if ($env:OS -eq 'Windows_NT') {
    $acl = New-Object System.Security.AccessControl.DirectorySecurity
    $acl.SetAccessRuleProtection($true, $false)
    $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($me, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')))
    Set-Acl -LiteralPath $work -AclObject $acl
  } else { & chmod 700 $work 2>&1 | Out-Null }

  if ((Get-Item -LiteralPath $mfile).Length -gt 1048576) { Stop-Import 'manifest too large' }
  $mbytes = [System.IO.File]::ReadAllBytes($mfile)
  if ($mbytes.Length -gt 1048576) { Stop-Import 'manifest too large' }
  $mcopy = Join-Path $work 'manifest.json'
  [System.IO.File]::WriteAllBytes($mcopy, $mbytes)
  $m = ([System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($mcopy))).TrimStart([char]0xFEFF) | ConvertFrom-Json

  foreach ($k in @('schema', 'reservation_id', 'task_id', 'branch', 'ref', 'base_sha', 'head_sha', 'bundle', 'files', 'reservation_expired_at_export')) {
    if (-not ($m.PSObject.Properties.Name -contains $k)) { Stop-Import ('manifest field missing: ' + $k) }
  }
  if ($m.schema -ne 'hasm-local-sdk-bundle-manifest/1') { Stop-Import 'unknown manifest schema' }
  $taskId = [string]$m.task_id
  if ($taskId -cnotmatch '^LS-[0-9]{3,6}$') { Stop-Import ('task_id is not LS-n: ' + $taskId) }
  $branch = [string]$m.branch
  if ($branch -cnotmatch '^local/LS-[0-9]{3,6}-[a-z0-9][a-z0-9-]{0,60}$') { Stop-Import ('branch is not an assigned local/LS-n-slug branch: ' + $branch) }
  if (-not $branch.StartsWith('local/' + $taskId + '-')) { Stop-Import 'branch does not belong to the manifest task_id' }
  foreach ($seg in $branch.ToLowerInvariant().Split('/')) { if ($seg -eq 'main' -or $seg -eq 'master' -or $seg.StartsWith('release') -or $seg -eq 'head') { Stop-Import ('protected branch segment: ' + $seg) } }
  if ([string]$m.ref -ne ('refs/heads/' + $branch)) { Stop-Import 'manifest ref differs from branch' }
  $base = [string]$m.base_sha; $head = [string]$m.head_sha
  if (-not (Test-Hex $base 40) -or -not (Test-Hex $head 40)) { Stop-Import 'base_sha or head_sha is not 40 lowercase hex' }
  if ($head -cne $wantHead) { Stop-Import 'the manifest head_sha differs from -ExpectedHead (the value the export tool printed): manifest or bundle was replaced' }
  $script:Head = $head
  $expired = Get-Prop $m 'reservation_expired_at_export' $null
  if ($expired -isnot [bool]) { Stop-Import 'manifest reservation_expired_at_export is not a boolean' }
  $expiresAt = [string](Get-Prop $m 'reservation_expires_at' 'unknown')
  if ($expired -and -not $AllowExpiredLease) { Stop-Import ('the reservation was EXPIRED at export time (expires_at ' + $expiresAt + '). Import only if you accept finished-but-expired work: pass -AllowExpiredLease') }
  $bfile = [string](Get-Prop $m.bundle 'file' ''); $bsha = [string](Get-Prop $m.bundle 'sha256' '')
  if ($bfile -cne ($taskId + '-' + $head.Substring(0, 12) + '.bundle')) { Stop-Import 'bundle file name is not <task_id>-<first 12 of head_sha>.bundle' }
  if (-not (Test-Hex $bsha 64)) { Stop-Import 'manifest bundle sha256 is not 64 lowercase hex' }
  if ($want -ne $bsha) { Stop-Import 'the sha256 printed by the export tool differs from the manifest (manifest tampered or wrong bundle)' }
  # manifest shape BEFORE the fetch (review L-1): every files entry must be an object with a string path
  $fileEntries = @($m.files)
  $manifestFiles = New-Object 'System.Collections.Generic.List[string]'
  foreach ($fe in $fileEntries) {
    $fp = Get-Prop $fe 'path' $null
    if ($fp -isnot [string] -or $fp.Length -eq 0) { Stop-Import 'manifest files entry without a path' }
    $manifestFiles.Add([string]$fp)
  }

  $srcBundle = Join-Path (Split-Path -Parent $mfile) $bfile
  if (-not (Test-Path -LiteralPath $srcBundle -PathType Leaf)) { Stop-Import ('bundle not found: ' + $srcBundle) }
  if ((Get-Item -LiteralPath $srcBundle).Length -gt 67108864) { Stop-Import 'bundle too large' }
  $bundle = Join-Path $work $bfile
  [System.IO.File]::Copy($srcBundle, $bundle)
  $actual = (Get-FileHash -LiteralPath $bundle -Algorithm SHA256).Hash.ToLowerInvariant()
  if ($actual -ne $bsha) { Stop-Import ('bundle sha256 mismatch: file ' + $actual + ' manifest ' + $bsha) }
  Write-Host ('sha256 ok (private copy): ' + $actual)
  Write-Host ('head bound to -ExpectedHead: ' + $wantHead)

  # prerequisite of the bundle = exactly the manifest base (review L-3), read from the header of the verified private copy
  $hf = [System.IO.File]::OpenRead($bundle)
  try { $hbuf = New-Object 'byte[]' 65536; $hn = $hf.Read($hbuf, 0, 65536) } finally { $hf.Dispose() }
  $htext = [System.Text.Encoding]::GetEncoding(28591).GetString($hbuf, 0, $hn)
  $hend = $htext.IndexOf("`n`n")
  if ($hend -lt 0) { Stop-Import 'bundle header not found' }
  $prereq = New-Object 'System.Collections.Generic.List[string]'
  foreach ($hl in $htext.Substring(0, $hend).Split("`n")) { if ($hl -cmatch '^-([0-9a-f]{40})( .*)?$') { $prereq.Add($Matches[1]) } }
  if ($prereq.Count -ne 1 -or $prereq[0] -cne $base) { Stop-Import 'the bundle prerequisite is not exactly the manifest base_sha' }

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
  $script:Ref = $ref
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
  $script:Existed = $exists; $script:OldSha = $oldSha

  # Fetch ONLY the one ref from the private bundle copy (fetch runs no repository hooks here: core.hooksPath points at a missing directory).
  if ($exists) {
    $script:TmpRef = 'refs/hasm-import/' + $branch
    $r = Invoke-Git @('fetch', '--no-tags', '--no-recurse-submodules', $bundle, ('+' + $ref + ':' + $script:TmpRef))
    if ($r.Code -ne 0) { Stop-Import ('git fetch from the bundle failed: ' + ($r.Lines -join ' ')) }
    $r = Invoke-Git @('update-ref', $ref, $head, $oldSha)
    if ($r.Code -ne 0) { Invoke-Git @('update-ref', '-d', $script:TmpRef) | Out-Null; Stop-Import 'update-ref failed (lease)' }
    $script:Imported = $true
    Invoke-Git @('update-ref', '-d', $script:TmpRef) | Out-Null
  } else {
    $r = Invoke-Git @('fetch', '--no-tags', '--no-recurse-submodules', $bundle, ($ref + ':' + $ref))
    if ($r.Code -ne 0) { Stop-Import ('git fetch from the bundle failed: ' + ($r.Lines -join ' ')) }
    $script:Imported = $true
  }

  if ($SimulateFaultAfterFetch) { throw 'simulated unexpected error after the fetch' }
  $r = Invoke-Git @('rev-parse', '--verify', $ref)
  if ($r.Code -ne 0 -or ([string]$r.Lines[0]).Trim() -ne $wantHead) { Undo-Import 'the imported branch head differs from -ExpectedHead' }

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
  $a1 = [string[]]@($changed.ToArray() | Sort-Object)
  $a2 = [string[]]@($manifestFiles.ToArray() | Sort-Object)
  if (($a1 -join "`n") -ne ($a2 -join "`n")) { $problems.Add('the changed files differ from the manifest file list (manifest is advisory, but a mismatch is refused)') }
  if ($problems.Count -gt 0) {
    foreach ($p in $problems) { Write-Host ('  - ' + $p) }
    Undo-Import ('the diff against origin/main is not acceptable (' + $problems.Count + ' problem(s))')
  }
  $script:Accepted = $true

  Write-Host ''
  if ($expired) { Write-Host ('LEASE: the reservation was EXPIRED at export time (expires_at ' + $expiresAt + '); imported only because you passed -AllowExpiredLease.') }
  else { Write-Host ('LEASE: the reservation was not expired at export time (expires_at ' + $expiresAt + ').') }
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
  Write-Host ('  git push --dry-run origin ' + $ref + ':' + $ref)
  Write-Host ('git push origin ' + $ref + ':' + $ref)
} catch {
  Restore-Import
  throw
} finally {
  if ($script:TmpRef -ne '' -and -not $script:Accepted) { Invoke-Git @('update-ref', '-d', $script:TmpRef) | Out-Null }
  Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
