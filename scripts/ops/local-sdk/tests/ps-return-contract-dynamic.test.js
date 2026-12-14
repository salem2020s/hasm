'use strict';
// DYNAMIC regression tests of the StrictMode return contract: run ReturnContract.ps1 under pwsh 7 (or $HASM_PWSH). Development / CI regression tests of the helper code, NOT kit validation:
//  - they are registered ONLY outside the windows-wsl-kit profile (the validation driver does not even list this file there, and the file registers nothing when HASM_SDK_PROFILE=windows-wsl-kit),
//    so on the owner's machine they can neither fail nor be skipped;
//  - Windows PowerShell through WSL interop is deliberately NOT used here (execution policy, \\wsl.localhost paths); the owner runs the one-liner of docs/LOCAL-SDK-INSTALL.md instead.
// Without pwsh the tests are SKIPPED (NOT VERIFIED) in the linux-ci profile.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const os = require('os');
const { spawnSync } = require('child_process');

if (process.env.HASM_SDK_PROFILE !== 'windows-wsl-kit') {
  const INST = path.join(__dirname, '..', 'install');
  const PWSH = process.env.HASM_PWSH || spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
  const dyn = (name, fn) => test(name, { skip: PWSH ? false : 'NOT VERIFIED: pwsh is not available here' }, fn);
  const runPs = (common) => spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', path.join(__dirname, 'ps', 'ReturnContract.ps1'), '-CommonPath', common], { encoding: 'utf8', env: { ...process.env, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1' } });
  const IDS = ['foreign_writers_zero', 'foreign_writers_one', 'foreign_writers_multiple', 'adapter_hashes_zero', 'adapter_hashes_one', 'adapter_hashes_multiple', 'adapter_hashes_zero_empty_manifest'];
  dyn('ps contract (dynamic, StrictMode): zero, one and several findings of Get-ForeignWriterNames and Assert-AdapterHashes return ONE string[] with a working .Count', () => {
    const r = runPs(path.join(INST, 'HasmSdkCommon.ps1')); assert.equal(r.status, 0, r.stdout + r.stderr);
    const lines = r.stdout.split('\n').filter((l) => l.startsWith('RESULT ')); const pass = lines.filter((l) => / PASS /.test(l)).map((l) => l.split(' ')[1]);
    for (const id of IDS) assert.ok(pass.includes(id), id + '\n' + r.stdout);
    assert.ok(!lines.some((l) => / FAIL /.test(l)), r.stdout);
  });
  dyn('ps contract (dynamic) mutant: with the bare `return $bad` the contract checks FAIL for the right reason (the zero/one/multiple Assert-AdapterHashes results), not a load error', () => {
    const src = fs.readFileSync(path.join(INST, 'HasmSdkCommon.ps1'), 'utf8'); const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lsps-')); fs.chmodSync(d, 0o755);
    try {
      const m = src.replace(/(function Assert-AdapterHashes[\s\S]*?)return , \(\[string\[\]\]\$bad\.ToArray\(\)\)/, '$1return $bad'); assert.notEqual(m, src);
      const f = path.join(d, 'HasmSdkCommon.ps1'); fs.writeFileSync(f, m, { mode: 0o644 });
      for (const dep of fs.readdirSync(INST).filter((x) => /^HasmSdk(?!Common)[A-Za-z]*\.ps1$/.test(x))) fs.copyFileSync(path.join(INST, dep), path.join(d, dep));   // helpers the common file dot-sources (HasmSdkNative.ps1)
      const base = runPs(path.join(INST, 'HasmSdkCommon.ps1')); assert.equal(base.status, 0, 'the unmutated helper must pass first: ' + base.stdout + base.stderr);
      const r = runPs(f); assert.equal(r.status, 1, 'exit code 1 = a contract check failed (not a load error): ' + r.stdout + r.stderr);
      assert.ok(/^RESULT adapter_hashes_zero FAIL isArray=False/m.test(r.stdout), 'the zero-findings case must fail because the result is not a string[]: ' + r.stdout);
      assert.ok(/^RESULT adapter_hashes_one FAIL/m.test(r.stdout), r.stdout);
      assert.ok(/^RESULT foreign_writers_zero PASS/m.test(r.stdout), 'the untouched helper still passes in the mutant run: ' + r.stdout);
    } finally { fs.rmSync(d, { recursive: true, force: true }); }
  });
}
