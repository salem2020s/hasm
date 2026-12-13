'use strict';
// Local SDK PowerShell fixes (audit A: F-02, F-03, F-05, F-08, F-09, F-13, F-14, F-19): static rules plus a pwsh run against a stub wsl.exe.
// Windows PowerShell 5.1 behaviour is NOT VERIFIED here (pwsh 7 does not throw NativeCommandError, so the helper avoids the redirect altogether).
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const F = require('./fixtures');
const INST = path.resolve(__dirname, '..', 'install');
const rd = (f) => fs.readFileSync(path.join(INST, f), 'utf8');
const strip = (t) => t.replace(/<#[\s\S]*?#>/g, '').replace(/#.*$/gm, '');
const PS_FILES = fs.readdirSync(INST).filter((f) => f.endsWith('.ps1')).map((f) => f).concat(['adapters/hasm-mutex-adapter.ps1', 'adapters/hasm-sampler-adapter.ps1']);

test('PS 5.1 syntax rules: ASCII only, no PS7-only operators, same line endings as before', () => {
  for (const f of PS_FILES) {
    const t = rd(f); assert.ok(!/[^\x00-\x7f]/.test(t), `${f}: non-ASCII`);
    const code = strip(t).replace(/'[^'\n]*'/g, "''").replace(/"[^"\n]*"/g, '""');
    assert.ok(!/\s\?\?\s|\?\.\w|\)\s*\?\s|\s&&\s|\s\|\|\s|-Parallel|-AsHashtable|-AsByteStream|\$IsWindows/.test(code), `${f}: PowerShell 7-only syntax`);
    assert.ok(!/\r/.test(t) || !/[^\r]\n/.test(t), `${f}: mixed line endings`);
  }
});
test('no native wsl.exe call is combined with 2>&1 or a direct & wsl.exe call; every call goes through the capture helper', () => {
  for (const f of PS_FILES.filter((x) => !x.startsWith('adapters'))) {
    const t = strip(rd(f));
    assert.ok(!/2>&1/.test(t), `${f}: 2>&1`); assert.ok(!/&\s*wsl(\.exe)?\b/.test(t), `${f}: direct & wsl.exe`);
    if (f !== 'HasmSdkNative.ps1') assert.ok(!/Start-Process[^\n]*wsl|\[System\.Diagnostics\.Process\]::Start/.test(t.replace(/Start-Process -FilePath 'wsl\.exe' -ArgumentList \(@\(\$sa/, '')) || f.startsWith('Test-'), `${f}: raw process start`);
  }
  assert.match(strip(rd('HasmSdkNative.ps1')), /FileName = \$File/);
});
test('F-02: the self-check reads status/ok/detail through StrictMode-safe accessors', () => {
  const t = rd('Test-HasmLocalSdkWindows.ps1'); assert.ok(!/\$c\.status|\$c\.ok|\$c\.detail|\$bj\.checks|\$bj\.ok|\$_\.ok/.test(t));
  assert.match(t, /Get-PropOrDefault \$c 'status'/);
});
test('F-05: the sampler uses the locale-independent CIM class and keeps its output contract', () => {
  const s = rd('adapters/hasm-sampler-adapter.ps1'); assert.ok(!/Get-Counter/.test(strip(s))); assert.match(s, /Win32_PerfFormattedData_PerfOS_Processor/); assert.match(s, /PercentProcessorTime/);
  for (const k of ['cpu_pct', 'ram_free_gib', 'disk_free_gib', "status = 'ok'", 'FreePhysicalMemory']) assert.ok(s.includes(k), k);
});
test('F-13: the mutex adapter reads request properties through a StrictMode-safe accessor', () => {
  const m = strip(rd('adapters/hasm-mutex-adapter.ps1')); assert.ok(!/\$req\.(op|name|timeout_ms|holder)\b/.test(m)); assert.match(m, /timeout_ms and holder are required/);
});
test('F-08: install and validate print the wsl.exe --terminate hint; the install doc names it', () => {
  assert.match(rd('Install-HasmLocalSdk.ps1'), /Get-WslGroupHint/); assert.match(rd('Validate-HasmLocalSdk.ps1'), /Get-WslGroupHint/);
  assert.match(fs.readFileSync(path.resolve(INST, '../../../../docs/LOCAL-SDK-INSTALL.md'), 'utf8'), /wsl\.exe --terminate <distro>/);
});

const PWSH = process.env.HASM_PWSH || spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
const SKIP = PWSH ? false : 'NOT VERIFIED: pwsh is not available here';
const STUB = `#!/bin/sh
case "$STUB_MODE" in
  noisy) echo out1; echo err1 >&2; exit 3;;
  argv) for a in "$@"; do echo "[$a]"; done;;
  wslpath) printf 'w\\0s\\0l\\0: warning\\r\\n'; echo /mnt/c/HASM/x;;
  wslpath_bad) printf 'w\\0s\\0l\\0: failed\\r\\n';;
  manifest) printf 'wsl: warning\\n{\\n "files": {"a.ps1":"abc"}\\n}\\n';;
  manifest_bad) echo 'wsl: no distribution';;
  id_nogroup) echo 'hasm1 adm';;
  id_group) echo 'hasm1 adm hasm-sdk';;
  live) echo a1; sleep 0.3; echo e1 >&2; sleep 0.3; echo a2; sleep 0.3; echo e2 >&2; echo '{"schema":"x"}'; exit 4;;
esac
exit 0
`;
const runPwsh = (file, args, env) => spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-File', file, ...args], { encoding: 'utf8', env: { ...process.env, ...env }, timeout: 120000 });
test('pwsh: native helpers against a stub wsl.exe (no throw under Stop, separate streams, NUL/warning tolerance, quoting, StrictMode-safe access)', { skip: SKIP }, () => {
  const d = F.tmp(); const bin = path.join(d, 'bin'); fs.mkdirSync(bin); fs.writeFileSync(path.join(bin, 'wsl.exe'), STUB, { mode: 0o755 });
  const r = runPwsh(path.join(__dirname, 'ps', 'NativeHelpers.ps1'), ['-Install', INST], { PATH: bin + path.delimiter + process.env.PATH });
  assert.equal(r.status, 0, r.stdout + r.stderr); assert.match(r.stdout, /OK/);
});
test('pwsh: all changed scripts parse', { skip: SKIP }, () => {
  const cmd = PS_FILES.map((f) => `$e=$null;[void][System.Management.Automation.Language.Parser]::ParseFile('${path.join(INST, f)}',[ref]$null,[ref]$e);if($e){$e|%{$_.Message};exit 1}`).join(';');
  const r = spawnSync(PWSH, ['-NoProfile', '-Command', cmd], { encoding: 'utf8' }); assert.equal(r.status, 0, r.stdout + r.stderr);
});
test('pwsh: the mutex adapter answers a request without timeout_ms/holder with a JSON error (no StrictMode crash)', { skip: SKIP }, () => {
  const r = spawnSync(PWSH, ['-NoProfile', '-File', path.join(INST, 'adapters/hasm-mutex-adapter.ps1')], { input: '{"v":1,"op":"acquire","name":"Global\\\\HASM-BuildLock-v1"}\n', encoding: 'utf8', timeout: 60000 });
  assert.match(r.stdout, /"status":"error"/); assert.equal(r.status, 3);
  const r2 = spawnSync(PWSH, ['-NoProfile', '-File', path.join(INST, 'adapters/hasm-mutex-adapter.ps1')], { input: '{"v":1}\n', encoding: 'utf8', timeout: 60000 });
  assert.match(r2.stdout, /unknown op/);
});
