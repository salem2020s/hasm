'use strict';
// LW-M15 standalone launcher entry (launched with an explicit -BaseSha; the launcher default stays the LW-M14 pin): allowed list identical to the brief, accepted by the broker parser, no protected path,
// pinned base is a 40-hex default of -BaseSha, console pinned, and (when LW-M15-LAUNCH.md exists) the single-line command structure.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFileSync } = require('child_process');
const root = path.resolve(__dirname, '..', '..', '..');
const { globToAllowed } = require(path.join(root, 'scripts/ops/local-worker/broker-reserve.js'));
const docPath = path.join(root, 'docs/local-worker/LW-M15-LAUNCH.md');
const ps = fs.readFileSync(path.join(root, 'scripts/ops/local-worker/Setup-HasmWorker.ps1'), 'utf8');
const brief = fs.readFileSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-M15.md'), 'utf8');
const briefList = brief.split('### Compact allowed-path list')[1].split('```')[1].trim().split('\n').map(s => s.trim()).filter(Boolean);
const m = /\$AllowedM15 = @\((.*)\)\r?\n/.exec(ps);
const launcherList = m ? [...m[1].matchAll(/'([^']+)'/g)].map(x => x[1]) : [];
const PROTECTED = /^(CLAUDE\.md|\.github\/|tools\/verify\/|tools\/schema\/|\.claude\/|docs\/SESSION-ROTATION\.md|docs\/CLAUDE-OPERATIONS-REFERENCE\.md)|(^|\/)(migrations|Migrations|CODEOWNERS|AGENTS\.md)(\/|$)|Program\.cs|PermissionCatalog/;

test('launcher LW-M15 allowed list equals the brief list, is non-empty and has no duplicates', () => {
  assert.ok(launcherList.length === 12);
  assert.deepStrictEqual(launcherList, briefList);
  assert.strictEqual(new Set(launcherList).size, launcherList.length);
});
test('every entry is exact file or dir/*, accepted by the broker parser, and none is protected', () => {
  for (const g of launcherList) {
    assert.doesNotThrow(() => globToAllowed(g), g);
    assert.ok(/^[A-Za-z0-9_][A-Za-z0-9._\/-]*(\/\*)?$/.test(g) && !g.includes('..'), g);
    assert.ok(!PROTECTED.test(g), g);
  }
});
test('LW-M15 table entry: brief path, dir, milestones M-A..M-J, package registered', () => {
  const line = ps.split('\n').find(l => l.startsWith("  'LW-M15' = @{"));
  assert.ok(line);
  assert.ok(line.includes("Brief = 'docs/local-worker/ASSIGNMENT-LW-M15.md'") && line.includes("Dir = 'lw-m15'") && line.includes('Allowed = $AllowedM15'));
  for (const k of ['M-A', 'M-B', 'M-C', 'M-D', 'M-E', 'M-F', 'M-G', 'M-H', 'M-I', 'M-J']) assert.ok(line.includes(k), k);
  assert.ok(fs.existsSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-M15.md')));
});
test('base is a pinned 40-hex parameter used for setup.sh --base; no hard-coded old base remains', () => {
  assert.ok(/\[string\]\$BaseSha = '[0-9a-f]{40}'/.test(ps));
  assert.ok(/--base __BASE__/.test(ps) && /Replace\('__BASE__', \$BaseSha\)/.test(ps));
  assert.ok(!ps.includes('245635ed9534186f1eb20d96dc5d00d7977f9def'));
  assert.ok(/-BaseSha[^\n]*40 hex/.test(ps));
});
test('console defaults are pinned to the interactive console and its sha256', () => {
  assert.ok(/\[string\]\$ConsoleSha256 = '0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e'/.test(ps));
  assert.ok(/\[string\]\$ConsoleRef = 'origin\/claude\/console-interactive-launch'/.test(ps));
});
test('first-message file is written before Install-Console (launch block order)', () => {
  const code = ps.split('\n').filter(l => !/^\s*#/.test(l)).join('\n');
  const launch = code.slice(code.indexOf('if ($Launch) {'), code.indexOf('# ---------- setup mode'));
  const a = launch.indexOf("rm -f -- ' + $fmFile"), b = launch.indexOf('; set -C; echo '), c = launch.indexOf('\n  Install-Console\n');
  assert.ok(a > 0 && b > a && c > b);
});
test('LW-M15-LAUNCH.md: ONE single-line command with pinned package, sha, hashes; brief hash equals file', { skip: !fs.existsSync(docPath) }, () => {
  const doc = fs.readFileSync(docPath, 'utf8');
  const cmds = doc.split('\n').filter(l => l.startsWith('$f='));
  assert.strictEqual(cmds.length, 1);
  const c = cmds[0];
  assert.ok(!/<[A-Z_]+>/.test(c));
  assert.ok(!/\r|\n/.test(c) && /-File \$f /.test(c) && /-ConsoleSha256 0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e/.test(c) && /-ConsoleRef origin\/claude\/console-interactive-launch/.test(c));
  assert.ok(/ -Package LW-M15 /.test(c) && / -LinuxUser salem /.test(c) && / -Launch\b/.test(c));
  assert.ok(!/raw\.githubusercontent|Invoke-WebRequest/.test(c), 'no unauthenticated raw download');
  const sha = /git -C C:\\HASM\\Repository show ([0-9a-f]{40}):scripts\/ops\/local-worker\/Setup-HasmWorker\.ps1 > C:\\HASM\\Setup-HasmWorker\.ps1"/.exec(c);
  assert.ok(sha, 'git show <sha>:launcher with cmd redirect');
  assert.ok(/cmd \/c "git -C C:\\HASM\\Repository show /.test(c), 'cmd redirection keeps raw bytes');
  assert.ok(/git -C C:\\HASM\\Repository fetch origin docs\/lw-m15-package;/.test(c));
  assert.ok(!/ checkout | reset | pull /.test(c), 'fetch and show only');
  assert.ok(/-ne \$h\) \{ Remove-Item \$f; throw/.test(c), 'hash check refuses and deletes');
  assert.ok(c.includes('-BriefRef ' + sha[1]));
  const h = /\$h='([0-9A-F]{64})'/.exec(c);
  assert.ok(h, 'uppercase launcher sha256 in the command');
  assert.ok(doc.includes(h[1]));
  assert.ok(!/\/home\/user\//.test(doc) && doc.includes('/home/salem/hasm-local/LW-M15') && !/\/finish/.test(doc) && /credential\.helper= push origin HEAD:refs\/heads\/local\/LW-M15/.test(doc) && /VALIDATION\.md/.test(doc));
  const bh = crypto.createHash('sha256').update(fs.readFileSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-M15.md'))).digest('hex');
  assert.strictEqual(bh, '2f4662308cd87544d7b9bdcefc4796aa75f042e1cefd75b8c632f7659bea1c48');
  assert.ok(doc.includes(bh));
  assert.ok(/ -BaseSha e8f3a8071d91c8c0e6d1de6fd3832c1072a051c1 /.test(c));
  // launcher blob at the pinned commit equals the printed hash (only checkable when the object is present locally)
  let blob = null;
  try { blob = execFileSync('git', ['show', sha[1] + ':scripts/ops/local-worker/Setup-HasmWorker.ps1'], { cwd: root, stdio: ['ignore', 'pipe', 'ignore'] }); } catch (e) { /* object not available (shallow clone) */ }
  if (blob) assert.strictEqual(crypto.createHash('sha256').update(blob).digest('hex').toUpperCase(), h[1]);
});
