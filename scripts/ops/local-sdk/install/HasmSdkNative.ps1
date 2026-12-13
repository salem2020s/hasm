# Native-command helpers of the Local SDK PowerShell entry points (dot-sourced by HasmSdkCommon.ps1). Windows PowerShell 5.1 compatible, pure ASCII.
# Why: in Windows PowerShell 5.1 a native command whose stderr is redirected with 2>&1 turns the first stderr line into a terminating NativeCommandError
# while $ErrorActionPreference is 'Stop' (audit F-03). These helpers never redirect in PowerShell: the process is started through System.Diagnostics.Process,
# stdout and stderr are read separately and the exit code is checked by the caller. NOT VERIFIED on Windows PowerShell 5.1 from the Cloud environment.

# Returns the value of a property or $default when the object lacks it (safe under Set-StrictMode -Version Latest).
function Get-PropOrDefault($Obj, [string]$Name, $Default = $null) {
  if ($null -eq $Obj) { return $Default }
  $p = $Obj.PSObject.Properties[$Name]
  if ($null -eq $p) { return $Default }
  return $p.Value
}
# Names of the properties of an object; an object without properties (JSON {}) gives an empty array instead of a StrictMode error.
function Get-PropNames($Obj) {
  if ($null -eq $Obj) { return @() }
  return @($Obj.PSObject.Properties | ForEach-Object { $_.Name })
}
# One command-line argument quoted for CreateProcess (MSDN rules for CommandLineToArgvW).
function ConvertTo-CmdArg([string]$Arg) {
  if ($Arg.Length -gt 0 -and $Arg -notmatch '[\s"]') { return $Arg }
  $sb = New-Object System.Text.StringBuilder
  [void]$sb.Append('"')
  $bs = 0
  foreach ($ch in $Arg.ToCharArray()) {
    if ($ch -eq [char]'\') { $bs++; continue }
    if ($ch -eq [char]'"') { [void]$sb.Append('\', ($bs * 2 + 1)); [void]$sb.Append('"'); $bs = 0; continue }
    if ($bs -gt 0) { [void]$sb.Append('\', $bs); $bs = 0 }
    [void]$sb.Append($ch)
  }
  if ($bs -gt 0) { [void]$sb.Append('\', $bs * 2) }
  [void]$sb.Append('"')
  return $sb.ToString()
}
# wsl.exe prints its own diagnostics in UTF-16: decoded as UTF-8/OEM they contain NUL characters (audit F-09). Removes them and splits into lines.
function ConvertTo-CleanLines([string]$Text) {
  if ([string]::IsNullOrEmpty($Text)) { return @() }
  $t = $Text -replace "`0", ''
  $lines = @($t -split "\r?\n")
  while ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') { $lines = @($lines | Select-Object -First ($lines.Count - 1)) }
  $lines   # implicit output enumerates exactly like `return $lines`; every caller wraps the call in @() (StrictMode .Count contract)
}
# Runs a native executable with an argument array and returns [pscustomobject]@{ ExitCode; Out; Err } (Out/Err are string arrays without NULs). Never throws for a non-zero exit code
# or for output on stderr; $global:LASTEXITCODE is set to the exit code so existing callers keep working.
function Invoke-NativeCapture([string]$File, [string[]]$ArgList, [switch]$Live, [switch]$HoldStdin) {
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $File
  $psi.Arguments = (@($ArgList | ForEach-Object { ConvertTo-CmdArg ([string]$_) }) -join ' ')
  $psi.UseShellExecute = $false
  $psi.RedirectStandardOutput = $true
  $psi.RedirectStandardError = $true
  if ($HoldStdin) { $psi.RedirectStandardInput = $true }   # CANCELLATION: the write end stays open for the whole run; closing it (or the death of this process) is the EOF the WSL guard treats as 'launcher gone: stop the run'
  $psi.CreateNoWindow = $true
  $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
  $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
  $p = [System.Diagnostics.Process]::Start($psi)
  if (-not $Live) {
    $so = $p.StandardOutput.ReadToEndAsync(); $se = $p.StandardError.ReadToEndAsync()
    $p.WaitForExit()
    $res = [pscustomobject]@{ ExitCode = [int]$p.ExitCode; Out = @(ConvertTo-CleanLines $so.Result); Err = @(ConvertTo-CleanLines $se.Result) }
  } else {
    # -Live: every line is shown AS IT ARRIVES, stdout and stderr in arrival order (a long wsl.exe step no longer looks hung). Lines that start with '{' (the machine-readable JSON summary) are
    # collected but not echoed; the caller prints them. Lines are still returned in Out/Err exactly as in the buffered mode.
    try {
      $outL = New-Object 'System.Collections.Generic.List[string]'; $errL = New-Object 'System.Collections.Generic.List[string]'
      $ot = $p.StandardOutput.ReadLineAsync(); $et = $p.StandardError.ReadLineAsync()
      while (($null -ne $ot) -or ($null -ne $et)) {
        $moved = $false
        if (($null -ne $ot) -and $ot.IsCompleted) {
          $l = $ot.Result; $moved = $true
          if ($null -eq $l) { $ot = $null } else { $c = ([string]$l) -replace "`0", ''; $outL.Add($c); if (-not $c.StartsWith('{')) { Write-Host $c }; $ot = $p.StandardOutput.ReadLineAsync() }
        }
        if (($null -ne $et) -and $et.IsCompleted) {
          $l = $et.Result; $moved = $true
          if ($null -eq $l) { $et = $null } else { $c = ([string]$l) -replace "`0", ''; $errL.Add($c); Write-Host $c; $et = $p.StandardError.ReadLineAsync() }
        }
        if (-not $moved) { Start-Sleep -Milliseconds 40 }
      }
    } finally {
      # Ctrl-C / pipeline stop / error: close stdin (the guard then stops the WSL run and all its descendants); give it time, then end the wsl.exe process tree as the last resort
      if ($HoldStdin) {
        try { $p.StandardInput.Close() } catch { }
        if (-not $p.HasExited) { [void]$p.WaitForExit(45000) }
        if (-not $p.HasExited) { try { $p.Kill() } catch { } }
      }
    }
    $p.WaitForExit()
    $res = [pscustomobject]@{ ExitCode = [int]$p.ExitCode; Out = @(ConvertTo-CleanLines (($outL.ToArray()) -join "`n")); Err = @(ConvertTo-CleanLines (($errL.ToArray()) -join "`n")) }
  }
  $p.Dispose()
  $global:LASTEXITCODE = $res.ExitCode
  return $res
}
# wsl.exe -d <distro> -u <user> --exec <argv...>, captured (argument ARRAY, no shell).
function Invoke-WslCapture([string]$Distro, [string]$User, [string[]]$Argv, [switch]$Live, [switch]$HoldStdin) {
  $a = @()
  if ($Distro) { $a += @('-d', $Distro) }
  if ($User) { $a += @('-u', $User) }
  $a += '--exec'; $a += $Argv
  return (Invoke-NativeCapture 'wsl.exe' $a -Live:$Live -HoldStdin:$HoldStdin)
}
# One-line hint printed when the worker's new hasm-sdk group membership is not yet effective in the running WSL session (audit F-08): logging in again is not enough.
function Get-WslGroupHint([string]$Distro, [string]$Group = 'hasm-sdk') {
  $r = Invoke-WslCapture $Distro '' @('/usr/bin/id', '-nG')
  if ($r.ExitCode -ne 0) { return '' }
  if ((@($r.Out) -join ' ') -split '\s+' -contains $Group) { return '' }
  $d = $Distro; if (-not $d) { $d = '<distro>' }
  return "The default WSL user is not yet in group '$Group' in the running session. Run this once, then retry: wsl.exe --terminate $d"
}
