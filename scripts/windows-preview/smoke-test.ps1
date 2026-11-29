# Installation smoke test of the UNSIGNED INTERNAL preview installer. Runs on a GitHub-hosted windows runner, NOT a clean Windows 11 VM; results say only what was executed.
# Steps: silent install into a temp directory (a dedicated parent directory); installed files; registry uninstall entry; launch the installed executable (no dev server), assert it stays alive,
# has a WebView2 process and the stable part of the window title, and (best effort) that the WebView loaded the app page; silent uninstall with its exit code asserted;
# ASSERT that the app-owned files and the registry entry are gone while canaries placed where a faulty uninstaller could plausibly delete them are intact:
# a sibling file and directory in the install parent, a foreign file inside the install directory, and files in the app's own %APPDATA%\com.hasm.desktop and %LOCALAPPDATA%\com.hasm.desktop folders.
# No database exists or is touched here. Writes smoke-result.json (runner paths replaced by placeholders) and a step summary.
param([Parameter(Mandatory)][string]$OutputDir, [int]$AliveSeconds = 20)
$ErrorActionPreference = 'Stop'
$installer = @(Get-ChildItem $OutputDir -Filter '*-setup.exe' -File)[0].FullName
$parent = Join-Path $env:RUNNER_TEMP 'hasm-preview-parent'
$installDir = Join-Path $parent 'install'
$results = [ordered]@{}
function Scrub([string]$t) {
  foreach ($pair in @(@($env:RUNNER_TEMP, '<RUNNER_TEMP>'), @($env:LOCALAPPDATA, '<LOCALAPPDATA>'), @($env:APPDATA, '<APPDATA>'), @($env:USERPROFILE, '<USERPROFILE>'))) { if ($pair[0]) { $t = $t.Replace($pair[0], $pair[1]) } }
  return $t
}
function Record($step, $status, $detail) { $d = Scrub ([string]$detail); $results[$step] = [ordered]@{ status = $status; detail = $d }; Write-Host "[$status] $step - $d" }
function Flush {
  $results | ConvertTo-Json -Depth 5 | Out-File (Join-Path $OutputDir 'smoke-result.json') -Encoding utf8
  if ($env:GITHUB_STEP_SUMMARY) {
    $lines = @('### Installation smoke test (GitHub-hosted windows runner, not a clean Windows 11 VM)', '', '| Step | Status | Detail |', '|---|---|---|')
    foreach ($k in $results.Keys) { $lines += "| $k | $($results[$k].status) | $($results[$k].detail -replace '\|','/') |" }
    $lines | Out-File $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8
  }
}
function Uninstall-Key { foreach ($root in 'HKCU:', 'HKLM:') { Get-ChildItem "$root\Software\Microsoft\Windows\CurrentVersion\Uninstall" -ErrorAction SilentlyContinue | ForEach-Object { $p = Get-ItemProperty $_.PSPath; if ($p.DisplayName -like 'HASM Preview*') { $p } } } }

# Canaries: path -> expected content. Each is created by this script and removed by it in `finally`.
$roaming = Join-Path $env:APPDATA 'com.hasm.desktop'
$local = Join-Path $env:LOCALAPPDATA 'com.hasm.desktop'
$canaries = [ordered]@{
  'install-parent sibling file'      = Join-Path $parent 'sibling-canary.txt'
  'install-parent sibling directory' = Join-Path $parent 'sibling-dir\canary.txt'
  'foreign file in install dir'      = Join-Path $installDir 'user-added-canary.txt'
  'APPDATA app folder file'          = Join-Path $roaming 'hasm-smoke-canary.txt'
  'LOCALAPPDATA app folder file'     = Join-Path $local 'hasm-smoke-canary.txt'
}
$token = [guid]::NewGuid().ToString()
$createdDirs = @()
function Put-Canary($path) {
  $d = Split-Path $path -Parent
  if (-not (Test-Path $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null; $script:createdDirs += $d }
  $token | Out-File $path -Encoding ascii -NoNewline
}
$app = $null
try {
  if (Test-Path $parent) { throw "$parent already exists" }
  New-Item -ItemType Directory -Force -Path $parent | Out-Null
  foreach ($k in @('install-parent sibling file', 'install-parent sibling directory', 'APPDATA app folder file', 'LOCALAPPDATA app folder file')) { Put-Canary $canaries[$k] }

  # 1. silent install (/D must be the last argument and unquoted)
  $p = Start-Process -FilePath $installer -ArgumentList '/S', "/D=$installDir" -Wait -PassThru
  if ($p.ExitCode -ne 0) { Record 'install' 'FAIL' "installer exit code $($p.ExitCode)"; throw 'install failed' }
  Record 'install' 'PASS' "silent NSIS install to $installDir, exit code 0"

  # 2. installed files and registry entry; the foreign file is added AFTER the install so the installer did not create it
  $exes = @(Get-ChildItem $installDir -Filter '*.exe' -File | Where-Object { $_.Name -notmatch '^uninstall' })
  $uninst = Join-Path $installDir 'uninstall.exe'
  if ($exes.Count -ne 1 -or -not (Test-Path $uninst)) { Record 'installed-files' 'FAIL' "app executables: $($exes.Name -join ','); uninstall.exe present: $(Test-Path $uninst)"; throw 'files missing' }
  Record 'installed-files' 'PASS' "application executable '$($exes[0].Name)' and uninstall.exe present"
  $appOwned = @(Get-ChildItem $installDir -Recurse -File | ForEach-Object { $_.FullName })
  Put-Canary $canaries['foreign file in install dir']
  $keys = @(Uninstall-Key)
  if ($keys.Count -ge 1) { Record 'registry-entry' 'PASS' "uninstall entry '$($keys[0].DisplayName)' version $($keys[0].DisplayVersion)" } else { Record 'registry-entry' 'FAIL' 'no uninstall registry entry found' }

  # 3. launch without a dev server. A loopback-only DevTools port on the embedded WebView2 (environment variable, set for this child only) lets us read the loaded page target.
  $port = 9223
  $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=$port --remote-allow-origins=*"
  $app = Start-Process -FilePath $exes[0].FullName -PassThru
  Remove-Item Env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS -ErrorAction SilentlyContinue
  $alive = $true
  for ($i = 0; $i -lt $AliveSeconds; $i++) { Start-Sleep 1; $app.Refresh(); if ($app.HasExited) { $alive = $false; break } }
  if ($alive) {
    $app.Refresh()
    $title = $app.MainWindowTitle
    $children = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'msedgewebview2*' -and $_.CommandLine -like '*com.hasm.desktop*' }).Count
    Record 'launch' 'PASS' "process alive after $AliveSeconds s without a dev server; main window handle $($app.MainWindowHandle); title '$title'"
    if ($app.MainWindowHandle -eq 0) { Record 'launch-window' 'NOT VERIFIED' 'no main window handle visible to the runner session (headless limits); the process stayed alive' }
    elseif ($title -cmatch '^HASM') { Record 'launch-window' 'PASS' "window title '$title' starts with the stable part 'HASM' (bilingual suffix not asserted)" }
    else { Record 'launch-window' 'FAIL' "window title '$title' does not start with 'HASM'" }
    if ($children -ge 1) { Record 'launch-webview' 'PASS' "WebView2 processes using the app's profile folder: $children" } else { Record 'launch-webview' 'FAIL' 'no WebView2 process with the app profile folder was found' }
    try {
      $targets = @(Invoke-RestMethod -Uri "http://127.0.0.1:$port/json" -TimeoutSec 10 | Where-Object { $_.type -eq 'page' })
      $loaded = @($targets | Where-Object { $_.url -match '^https?://tauri\.localhost' })
      if ($loaded.Count -ge 1) { Record 'launch-page' 'PASS' "WebView page target loaded from the embedded app origin $((([uri]$loaded[0].url).GetLeftPart('Authority'))), page title '$($loaded[0].title)'" }
      else { Record 'launch-page' 'FAIL' "no page target from the embedded app origin; targets: $(($targets | ForEach-Object { $_.url }) -join ', ')" }
    }
    catch { Record 'launch-page' 'NOT VERIFIED' "DevTools endpoint not reachable on the runner ($($_.Exception.Message)); page content was not checked" }
  } else { Record 'launch' 'FAIL' "process exited early with code $($app.ExitCode)" }
  if ($app -and -not $app.HasExited) { & taskkill.exe /PID $app.Id /T /F | Out-Null; Start-Sleep 2 }

  # 4. silent uninstall: the NSIS uninstaller may relaunch itself from a temp copy, so wait for the app files to disappear
  $u = Start-Process -FilePath $uninst -ArgumentList '/S' -Wait -PassThru
  $deadline = (Get-Date).AddSeconds(90)
  while ((Get-Date) -lt $deadline -and (@(Get-ChildItem $installDir -Filter '*.exe' -File -ErrorAction SilentlyContinue).Count -gt 0)) { Start-Sleep 2 }
  if ($u.ExitCode -eq 0) { Record 'uninstall-exit-code' 'PASS' 'uninstaller exit code 0' } else { Record 'uninstall-exit-code' 'FAIL' "uninstaller exit code $($u.ExitCode)" }
  $stillThere = @($appOwned | Where-Object { Test-Path $_ })
  if ($stillThere.Count -eq 0) { Record 'uninstall-files' 'PASS' "all $($appOwned.Count) files the installer created are gone" }
  else { Record 'uninstall-files' 'FAIL' "app-owned files left: $((($stillThere | Select-Object -First 5) | ForEach-Object { Split-Path $_ -Leaf }) -join ', ')" }
  if (@(Uninstall-Key).Count -eq 0) { Record 'uninstall-registry' 'PASS' 'uninstall registry entry removed' } else { Record 'uninstall-registry' 'FAIL' 'uninstall registry entry still present' }

  $missing = @(); $changed = @()
  foreach ($k in $canaries.Keys) {
    $f = $canaries[$k]
    if (-not (Test-Path $f)) { $missing += $k }
    elseif ((Get-Content -Raw $f) -cne $token) { $changed += $k }
  }
  if ($missing.Count -eq 0 -and $changed.Count -eq 0) { Record 'nothing-else-deleted' 'PASS' "all $($canaries.Count) canaries intact with unchanged content: $($canaries.Keys -join '; ')" }
  else { Record 'nothing-else-deleted' 'FAIL' "deleted: [$($missing -join '; ')] modified: [$($changed -join '; ')]" }
  Record 'app-data-after-uninstall' 'INFO' "WebView2 profile folder $(if (Test-Path (Join-Path $local 'EBWebView')) { 'kept' } else { 'not present' }) (silent uninstall keeps app data by default)"
  Record 'database-untouched' 'NOT VERIFIED' 'no PostgreSQL exists on this runner; this smoke test cannot show the preservation of server data (WIN-008 remains NOT VERIFIED)'
}
catch { Record 'smoke-test-aborted' 'FAIL' $_.Exception.Message }
finally {
  if ($app -and -not $app.HasExited) { & taskkill.exe /PID $app.Id /T /F 2>$null | Out-Null }
  foreach ($f in $canaries.Values) { Remove-Item -Force $f -ErrorAction SilentlyContinue }
  foreach ($d in ($createdDirs | Sort-Object -Descending)) { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue }
  Remove-Item -Recurse -Force $parent -ErrorAction SilentlyContinue
  Flush
}
$failed = @($results.Keys | Where-Object { $results[$_].status -eq 'FAIL' })
if ($failed.Count -gt 0) { throw "smoke test failed: $($failed -join ', ')" }
