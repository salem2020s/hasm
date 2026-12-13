'use strict';
// Static (any OS) and dynamic (pwsh / Windows PowerShell, else SKIPPED = NOT VERIFIED) tests of the StrictMode return contract of the Local SDK PowerShell helpers.
// Regression of the owner's failed Windows install: `return $bad` unwrapped to $null/scalar and `.Count` threw PropertyNotFoundStrict under Set-StrictMode.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const os = require('os');
const { spawnSync } = require('child_process');
const { lint } = require('./helpers/ps-contract-lint.js');
const INST = path.join(__dirname, '..', 'install');
const PS = fs.readdirSync(INST).filter((f) => f.endsWith('.ps1')).map((f) => 'install/' + f).concat(fs.readdirSync(path.join(INST, 'adapters')).map((f) => 'install/adapters/' + f));
const read = () => Object.fromEntries(PS.map((f) => [f, fs.readFileSync(path.join(__dirname, '..', f), 'utf8')]));
const COMMON = 'install/HasmSdkCommon.ps1';

test('ps contract (static): no bare collection return, no wrapped comma helper, no .Count on an unwrapped pipeline result in any PowerShell script', () => {
  assert.ok(PS.length >= 12); assert.deepEqual(lint(read()), []);
});
test('ps contract (static): the lint catches the ORIGINAL bug (return $bad in both helpers) and its relatives (mutants)', () => {
  const orig = read(); const mut = (fn) => { const f = { ...orig }; f[COMMON] = fn(f[COMMON]); return lint(f); };
  const asm = (s) => s.replace(/(function Assert-AdapterHashes[\s\S]*?)return , \(\[string\[\]\]\$bad\.ToArray\(\)\)/, '$1return $bad');
  assert.ok(mut(asm).some((x) => x.rule === 'R1' && x.fn === 'Assert-AdapterHashes'), 'bare return in Assert-AdapterHashes');
  assert.ok(mut((s) => s.replace(/(function Get-ForeignWriterNames[\s\S]*?)return , \(\[string\[\]\]\$bad\.ToArray\(\)\)/, '$1return $bad')).some((x) => x.rule === 'R1'), 'bare return of a List');
  assert.ok(mut((s) => s.replace('return , ([string[]](Get-ForeignWriterNames', 'return ([string[]](Get-ForeignWriterNames')).some((x) => x.rule === 'R1' && x.fn === 'Test-OwnerOnlyAcl'), 'comma removed');
  const f = { ...orig }; f['install/Install-HasmLocalSdk.ps1'] = f['install/Install-HasmLocalSdk.ps1'].replace('$bad = Test-OwnerOnlyAcl $adapterDst', '$bad = @(Test-OwnerOnlyAcl $adapterDst)');
  assert.ok(lint(f).some((x) => x.rule === 'R2'), 'wrapped helper');
  const g = { ...orig }; g['install/Validate-HasmLocalSdk.ps1'] = '$kids = Get-ChildItem x\nif ($kids.Count -gt 0) { }\n'; assert.ok(lint(g).some((x) => x.rule === 'R3'), '.Count on unwrapped pipeline');
  const h = { 'x.ps1': 'function F {\n  $bad = @()\n  $bad += 1\n  return $bad\n}\n' }; assert.ok(lint(h).some((x) => x.rule === 'R1'), 'the original pattern');
});

const WIN = '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';
const PWSH = process.env.HASM_PWSH || spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
const EXE = PWSH ? { exe: PWSH, conv: (p) => p } : (fs.existsSync(WIN) ? { exe: WIN, conv: (p) => spawnSync('/usr/bin/wslpath', ['-w', p], { encoding: 'utf8' }).stdout.trim() } : null);
const runPs = (common) => spawnSync(EXE.exe, ['-NoProfile', '-NonInteractive', '-File', EXE.conv(path.join(__dirname, 'ps', 'ReturnContract.ps1')), '-CommonPath', EXE.conv(common)], { encoding: 'utf8', env: { ...process.env, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1' } });
const dyn = (name, fn) => test(name, { skip: EXE ? false : 'NOT VERIFIED: neither pwsh nor Windows PowerShell is available here' }, fn);
dyn('ps contract (dynamic, StrictMode): zero, one and several findings of Get-ForeignWriterNames and Assert-AdapterHashes return ONE string[] with a working .Count', () => {
  const r = runPs(path.join(INST, 'HasmSdkCommon.ps1')); assert.equal(r.status, 0, r.stdout + r.stderr);
  const lines = r.stdout.split('\n').filter((l) => l.startsWith('RESULT ')); const pass = lines.filter((l) => / PASS /.test(l)).map((l) => l.split(' ')[1]);
  for (const id of ['foreign_writers_zero', 'foreign_writers_one', 'foreign_writers_multiple', 'adapter_hashes_zero', 'adapter_hashes_one', 'adapter_hashes_multiple', 'adapter_hashes_zero_empty_manifest']) assert.ok(pass.includes(id), id + '\n' + r.stdout);
  assert.ok(!lines.some((l) => / FAIL /.test(l)), r.stdout);
});
dyn('ps contract (dynamic) mutant: with the bare `return $bad` the same test FAILS under StrictMode (the original bug)', () => {
  const src = fs.readFileSync(path.join(INST, 'HasmSdkCommon.ps1'), 'utf8'); const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lsps-'));
  try {
    const m = src.replace(/(function Assert-AdapterHashes[\s\S]*?)return , \(\[string\[\]\]\$bad\.ToArray\(\)\)/, '$1return $bad'); assert.notEqual(m, src);
    const f = path.join(d, 'HasmSdkCommon.ps1'); fs.writeFileSync(f, m); const r = runPs(f); assert.notEqual(r.status, 0, 'mutant must be killed'); assert.ok(/FAIL/.test(r.stdout + r.stderr), r.stdout + r.stderr);
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});
