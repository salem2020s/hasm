# Installation smoke test of the UNSIGNED INTERNAL preview installer. Runs on a GitHub-hosted windows runner, NOT a clean Windows 11 VM; results say only what was executed.
# Steps: silent install into a temp directory; installed files; registry uninstall entry; launch the installed executable (no dev server) and check it stays alive; silent uninstall;
# removal of the app files; canary files outside the install directory untouched. No database exists or is touched here. Writes smoke-result.json and a step summary.
param([Parameter(Mandatory)][string]$OutputDir, [int]$AliveSeconds = 20)
$ErrorActionPreference = 'Stop'
$installer = @(Get-ChildItem $OutputDir -Filter '*-setup.exe' -File)[0].FullName
$installDir = Join-Path $env:RUNNER_TEMP 'hasm-preview-install'
$canaryDir = Join-Path $env:RUNNER_TEMP 'hasm-preview-canary'
$results = [ordered]@{}
function Record($step, $status, $detail) { $results[$step] = [ordered]@{ status = $status; detail = $detail }; Write-Host "[$status] $step - $detail" }
function Flush {
  $results | ConvertTo-Json -Depth 5 | Out-File (Join-Path $OutputDir 'smoke-result.json') -Encoding utf8
  if ($env:GITHUB_STEP_SUMMARY) {
    $lines = @('### Installation smoke test (GitHub-hosted windows runner, not a clean Windows 11 VM)', '', '| Step | Status | Detail |', '|---|---|---|')
    foreach ($k in $results.Keys) { $lines += "| $k | $($results[$k].status) | $($results[$k].detail -replace '\|','/') |" }
    $lines | Out-File $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8
  }
}
function Uninstall-Key { foreach ($root in 'HKCU:', 'HKLM:') { Get-ChildItem "$root\Software\Microsoft\Windows\CurrentVersion\Uninstall" -ErrorAction SilentlyContinue | ForEach-Object { $p = Get-ItemProperty $_.PSPath; if ($p.DisplayName -like 'HASM Preview*') { $p } } } }
try {
  if (Test-Path $installDir) { throw "$installDir already exists" }
  New-Item -ItemType Directory -Force -Path $canaryDir | Out-Null
  'canary' | Out-File (Join-Path $canaryDir 'canary.txt')
  $appData = Join-Path $env:APPDATA 'hasm-preview-smoke-canary'
  New-Item -ItemType Directory -Force -Path $appData | Out-Null
  'canary' | Out-File (Join-Path $appData 'canary.txt')

  # 1. silent install (/D must be the last argument and unquoted)
  $p = Start-Process -FilePath $installer -ArgumentList '/S', "/D=$installDir" -Wait -PassThru
  if ($p.ExitCode -ne 0) { Record 'install' 'FAIL' "installer exit code $($p.ExitCode)"; throw 'install failed' }
  Record 'install' 'PASS' "silent NSIS install to $installDir, exit code 0"

  # 2. installed files and registry entry
  $exes = @(Get-ChildItem $installDir -Filter '*.exe' -File | Where-Object { $_.Name -notmatch '^uninstall' })
  $uninst = Join-Path $installDir 'uninstall.exe'
  if ($exes.Count -ne 1 -or -not (Test-Path $uninst)) { Record 'installed-files' 'FAIL' "app executables: $($exes.Name -join ','); uninstall.exe present: $(Test-Path $uninst)"; throw 'files missing' }
  Record 'installed-files' 'PASS' "application executable '$($exes[0].Name)' and uninstall.exe present"
  $keys = @(Uninstall-Key)
  if ($keys.Count -ge 1) { Record 'registry-entry' 'PASS' "uninstall entry '$($keys[0].DisplayName)' version $($keys[0].DisplayVersion)" } else { Record 'registry-entry' 'FAIL' 'no uninstall registry entry found' }

  # 3. launch without a dev server; alive for N seconds; window check is informational
  $app = Start-Process -FilePath $exes[0].FullName -PassThru
  $alive = $true
  for ($i = 0; $i -lt $AliveSeconds; $i++) { Start-Sleep 1; $app.Refresh(); if ($app.HasExited) { $alive = $false; break } }
  if ($alive) {
    $app.Refresh()
    $title = $app.MainWindowTitle
    $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id)" | Where-Object { $_.Name -like 'msedgewebview2*' }).Count
    Record 'launch' 'PASS' "process alive after $AliveSeconds s without a dev server; main window handle $($app.MainWindowHandle); title '$title'; WebView2 child processes: $children"
    if ($app.MainWindowHandle -eq 0) { Record 'launch-window' 'NOT VERIFIED' 'no main window handle visible to the runner session (headless limits); the process stayed alive' }
    else { Record 'launch-window' 'PASS' "window title '$title'" }
  } else { Record 'launch' 'FAIL' "process exited early with code $($app.ExitCode)" }
  if (-not $app.HasExited) { & taskkill.exe /PID $app.Id /T /F | Out-Null; Start-Sleep 2 }

  # 4. silent uninstall: the NSIS uninstaller relaunches itself from a temp copy, so wait for the files to disappear
  $u = Start-Process -FilePath $uninst -ArgumentList '/S' -Wait -PassThru
  $deadline = (Get-Date).AddSeconds(90)
  while ((Get-Date) -lt $deadline -and (@(Get-ChildItem $installDir -Filter '*.exe' -File -ErrorAction SilentlyContinue).Count -gt 0)) { Start-Sleep 2 }
  $left = @(Get-ChildItem $installDir -Recurse -File -ErrorAction SilentlyContinue)
  if ($left.Count -eq 0) { Record 'uninstall-files' 'PASS' "no file left in $installDir (uninstaller exit code $($u.ExitCode))" }
  else { Record 'uninstall-files' 'FAIL' "files left: $(($left | Select-Object -First 5).Name -join ', ')" }
  if (@(Uninstall-Key).Count -eq 0) { Record 'uninstall-registry' 'PASS' 'uninstall registry entry removed' } else { Record 'uninstall-registry' 'FAIL' 'uninstall registry entry still present' }
  $okCanary = (Test-Path (Join-Path $canaryDir 'canary.txt')) -and (Test-Path (Join-Path $appData 'canary.txt'))
  if ($okCanary) { Record 'nothing-else-deleted' 'PASS' 'canary files outside the install directory (temp and %APPDATA%) are intact' } else { Record 'nothing-else-deleted' 'FAIL' 'a canary file outside the install directory was deleted' }
  $webview = Join-Path $env:LOCALAPPDATA 'com.hasm.desktop'
  Record 'app-data-after-uninstall' 'INFO' "WebView2 profile folder $(if (Test-Path $webview) { 'kept' } else { 'not present' }) (silent uninstall keeps app data by default)"
  Record 'database-untouched' 'NOT VERIFIED' 'no PostgreSQL exists on this runner; this smoke test cannot show the preservation of server data (WIN-008 remains NOT VERIFIED)'
}
catch { Record 'smoke-test-aborted' 'FAIL' $_.Exception.Message }
finally {
  Remove-Item -Recurse -Force $canaryDir, (Join-Path $env:APPDATA 'hasm-preview-smoke-canary') -ErrorAction SilentlyContinue
  Flush
}
$failed = @($results.Keys | Where-Object { $results[$_].status -eq 'FAIL' })
if ($failed.Count -gt 0) { throw "smoke test failed: $($failed -join ', ')" }
