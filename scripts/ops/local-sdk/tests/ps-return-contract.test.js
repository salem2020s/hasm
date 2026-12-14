'use strict';
// STATIC tests (pure node, run everywhere including the windows-wsl-kit profile; the dynamic PowerShell tests are in ps-return-contract-dynamic.test.js and never run in the kit profile)  of the StrictMode return contract of the Local SDK PowerShell helpers.
// Regression of the owner's failed Windows install: `return $bad` unwrapped to $null/scalar and `.Count` threw PropertyNotFoundStrict under Set-StrictMode.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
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
  for (const bad of ['$b = Assert-AdapterHashes $d $t | ForEach-Object { $_ }', 'Test-OwnerOnlyAcl $d | Where-Object { $_ }', 'foreach ($x in Assert-AdapterHashes $d $t) { }']) assert.ok(lint({ 'x.ps1': bad + '\n' }).some((x) => x.rule === 'R2'), bad);
  const h = { 'x.ps1': 'function F {\n  $bad = @()\n  $bad += 1\n  return $bad\n}\n' }; assert.ok(lint(h).some((x) => x.rule === 'R1'), 'the original pattern');
});
