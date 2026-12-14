'use strict';
// Launcher-integrated reservation (owner correction 2026-12-14, item 2): broker-reserve.js derive-params and the generic launcher template.
// PowerShell itself is NOT executed here (no PowerShell on the authoring machine): the template is checked statically and the node side is tested for real.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path');
const { spawnSync } = require('child_process');
const R = require('./broker-reserve.js');
const BASE = 'a'.repeat(40);
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'broker-launch-')); process.on('exit', () => fs.rmSync(root, { recursive: true, force: true }));
const kit = path.join(root, 'kit'), out = path.join(root, 'res'); fs.mkdirSync(path.join(kit, 'tasks'), { recursive: true });
const BRIEF = 'd'.repeat(64);
const P = (o) => Object.assign({ kit, task: 'T1', base: BASE, briefSha256: BRIEF, allowed: 'docs/t1/*,src/a.js', executable: 'src/a.js', out, ensure: true }, o || {});

test('derive-params: scope and base come from the parameters; a worker-widened kit is ignored', () => {
  // the worker-owned kit claims a much wider scope and another base: none of it is read
  fs.writeFileSync(path.join(kit, 'tasks', 'T1.allowed'), 'src/*\n'); fs.writeFileSync(path.join(kit, 'tasks', 'T1.base'), 'b'.repeat(40) + '\n');
  const r = R.deriveFromParams(P());
  assert.deepEqual(r.allowed, ['docs/t1/', 'src/a.js']); assert.deepEqual(r.executable, ['src/a.js']); assert.equal(r.base_sha, BASE); assert.equal(r.derived_from, 'launcher');
  assert.equal(fs.readFileSync(path.join(kit, 'tasks', 'T1.fencing'), 'utf8').trim(), r.fencing);
  assert.deepEqual(JSON.parse(fs.readFileSync(path.join(out, 'T1.json'), 'utf8')).allowed, ['docs/t1/', 'src/a.js']);
  assert.equal(JSON.parse(fs.readFileSync(path.join(out, 'T1.json'), 'utf8')).brief_sha256, BRIEF);   // bound to the Cloud-authorized brief
  // a reservation without a brief hash (older) is never silently adopted under --ensure
  fs.writeFileSync(path.join(out, 'T0.json'), JSON.stringify({ task: 'T0', base_sha: BASE, allowed: ['docs/t0/'], executable: [] }));
  assert.throws(() => R.deriveFromParams(P({ task: 'T0', allowed: 'docs/t0/*', executable: '' })), /differs from the launcher parameters/);
});
test('derive-params: relaunch renews only an IDENTICAL reservation (new fencing); any widening, base change or missing --ensure is refused', () => {
  const before = JSON.parse(fs.readFileSync(path.join(out, 'T1.json'), 'utf8'));
  const r2 = R.deriveFromParams(P()); assert.notEqual(r2.fencing, before.fencing); assert.deepEqual(r2.allowed, before.allowed);
  for (const bad of [{ allowed: 'docs/t1/*,src/a.js,src/b.js' }, { allowed: 'docs/*', executable: '' }, { base: 'c'.repeat(40) }, { executable: '' }, { briefSha256: 'e'.repeat(64) }]) {
    const snap = fs.readFileSync(path.join(out, 'T1.json'), 'utf8');
    assert.throws(() => R.deriveFromParams(P(bad)), /differs from the launcher parameters/, JSON.stringify(bad));
    assert.equal(fs.readFileSync(path.join(out, 'T1.json'), 'utf8'), snap);
  }
  assert.throws(() => R.deriveFromParams(P({ ensure: false })), /already exists/);
});
test('derive-params refuses protected, unsupported, empty, bad base/task/hours and an executable outside the scope (nothing written)', () => {
  for (const [o, re] of [[{ task: 'T2', allowed: '.github/*' }, /protected/], [{ task: 'T2', allowed: 'docs/*.md' }, /not supported/], [{ task: 'T2', allowed: '' }, /empty allow-list/], [{ task: 'T2', base: 'main' }, /40-hex/], [{ task: 'T2', briefSha256: undefined }, /brief-sha256/], [{ task: 'T2', briefSha256: 'D'.repeat(64) }, /brief-sha256/], [{ task: 'T2', briefSha256: 'd'.repeat(63) }, /brief-sha256/],
    [{ task: '../x' }, /unsafe task/], [{ task: 'T2', hours: 99999 }, /out of range/], [{ task: 'T2', executable: 'other/x.sh' }, /executable path not inside/], [{ task: 'T2', allowed: 'CLAUDE.md' }, /protected/]]) {
    assert.throws(() => R.deriveFromParams(P(o)), re, JSON.stringify(o)); assert.ok(!fs.existsSync(path.join(out, 'T2.json')));
  }
});
test('CLI derive-params works end to end', () => {
  const r = spawnSync(process.execPath, [path.join(__dirname, 'broker-reserve.js'), 'derive-params', '--kit', kit, '--task', 'T3', '--base', BASE, '--brief-sha256', BRIEF, '--allowed', 'docs/t3/*', '--out', out, '--ensure'], { encoding: 'utf8' });
  assert.equal(r.status, 0, r.stderr); assert.equal(JSON.parse(r.stdout).derived_from, 'launcher'); assert.equal(JSON.parse(r.stdout).briefSha256, BRIEF);
  const nb = spawnSync(process.execPath, [path.join(__dirname, 'broker-reserve.js'), 'derive-params', '--kit', kit, '--task', 'T5', '--base', BASE, '--allowed', 'docs/t5/*', '--out', out], { encoding: 'utf8' });
  assert.equal(nb.status, 1); assert.match(nb.stderr, /brief-sha256/);
  const bad = spawnSync(process.execPath, [path.join(__dirname, 'broker-reserve.js'), 'derive-params', '--kit', kit, '--task', 'T4', '--base', BASE, '--allowed', '.claude/*', '--out', out], { encoding: 'utf8' });
  assert.equal(bad.status, 1); assert.match(bad.stderr, /REFUSED/);
});
test('launcher template (static): reservation from its own parameters before the model, --auto-delivery, pinned broker worktree, validated parameters, no kit scope read, no per-package table', () => {
  const t = fs.readFileSync(path.join(__dirname, 'Setup-HasmWorker.template.ps1'), 'utf8').replace(/\r\n/g, '\n');   // CRLF-normalized: a Windows checkout with autocrlf must not change the static assertions
  for (const m of ['[Parameter(Mandatory)][string]$BaseSha', '[Parameter(Mandatory)][string[]]$Allowed', '[Parameter(Mandatory)][string]$BrokerSha', '[Parameter(Mandatory)][string]$BriefSha256', "'derive-params'", "'--ensure'", '--auto-delivery', "'--base ' + $BaseSha", 'BRIEF_HASH_MISMATCH', 'BASE_MISMATCH', 'status --porcelain', 'rev-parse HEAD']) assert.ok(t.includes(m), m);
  assert.ok(t.indexOf('  Ensure-Reservation\n') < t.indexOf('$run = $py'), 'reservation must precede the model start');
  assert.ok(t.indexOf('  Prepare-Package\n  Ensure-Reservation') > 0);
  assert.ok(!/\$Pkgs|\$AllowedM\d|tasks\\|\.allowed|\.executable/.test(t.slice(t.indexOf('function Ensure-Reservation'), t.indexOf('function Prepare-Package'))), 'Ensure-Reservation must not read kit scope files');
  // M1/L3 (round 3): trust decisions on Windows only, hardened validation, stale-copy refusal, no login shell for in-distro scripts
  for (const m of ['Assert-Pinned', 'BRIEF_HASH_MISMATCH (Windows)', 'Get-FileHash -LiteralPath $tmp', "'--brief-sha256', $BriefSha256", '$PSCommandPath', 'stale copy', 'git status of the broker worktree failed', 'bash --noprofile --norc']) assert.ok(t.includes(m), m);
  assert.ok(!/bash -l\b/.test(t), 'no login shell (worker-editable profile)');
  const pv = t.slice(t.indexOf('# ---------- package parameters'), t.indexOf('$ws = ')); assert.ok(!/-notmatch/.test(pv) && /-cnotmatch/.test(pv)); for (const l of pv.split('\n').filter(x => /-cnotmatch '/.test(x))) assert.ok(/\\z'/.test(l), l);
  assert.ok(t.indexOf('\nAssert-Pinned\n') > 0 && t.indexOf('\nAssert-Pinned\n') < t.indexOf('function Prepare-Package'), 'pins checked before any setup step');
  assert.ok(t.indexOf('BRIEF_HASH_MISMATCH (Windows)') < t.indexOf("'derive-params'"), 'brief refused before reserving');
  assert.ok(!/ghp_[A-Za-z0-9]{30}|github_pat_[A-Za-z0-9_]{30}|ANTHROPIC_API_KEY\s*=\s*['"]/.test(t));
});
