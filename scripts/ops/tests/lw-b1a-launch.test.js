'use strict';
// LW-B1A master launcher entry (Local Batch 1, Wave A): the allow-list is the EXACT union of LW-M15 (unchanged), LW-M17, LW-M18 and the non-Linux part of LW-M20,
// every entry is an exact file or dir/* accepted by the broker parser, none is protected, no existing source file is listed, and the launch document is consistent.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFileSync } = require('child_process');
const root = path.resolve(__dirname, '..', '..', '..');
const { globToAllowed } = require(path.join(root, 'scripts/ops/local-worker/broker-reserve.js'));
const core = require(path.join(root, 'scripts/ops/local-worker/broker-core.js'));
const ps = fs.readFileSync(path.join(root, 'scripts/ops/local-worker/Setup-HasmWorker.ps1'), 'utf8');
const docPath = path.join(root, 'docs/local-worker/LW-B1A-LAUNCH.md');
const finish = fs.readFileSync(path.join(root, 'scripts/ops/local-worker/finish.sh'), 'utf8');
const quoted = re => { const m = re.exec(ps); return m ? [...m[1].matchAll(/'([^']+)'/g)].map(x => x[1]) : []; };
const m15 = quoted(/\$AllowedM15 = @\((.*)\)\r?\n/);
const b1a = quoted(/\$AllowedB1A = @\(\$AllowedM15 \+ @\((.*)\)\)\r?\n/);
const U = 'tests/unit/Hasm.Infrastructure.Tests', A = 'tests/integration/Hasm.Api.Tests', D = 'tests/integration/Hasm.Database.IntegrationTests', I = 'src/backend/Hasm.Infrastructure';
const EXPECT_NEW = [
  // LW-M17 (ASSIGNMENT-LW-BATCH1.md section 5, allowed paths proposal; exact new endpoint and contract files cannot be named: see LW-B1A-LAUNCH.md)
  I + '/Reporting/Operational/*', I + '/Receivables/Reports/*', I + '/Diagnostics/Operations/*', I + '/Inbox/NotificationSettings/*',
  U + '/Lw17/*', A + '/Lw17/*', D + '/Lw17/*', 'docs/evidence/lw-m17/*',
  // LW-M18
  U + '/Lw18/*', A + '/Lw18/*', D + '/Lw18/*', 'docs/evidence/lw-m18/*', 'docs/runbooks/lw18-attachment-drills.md',
  // LW-M20 non-Linux (M-A..M-D)
  U + '/Lw20/*', A + '/Lw20/*', 'docs/evidence/lw-m20/*',
  // master state folder
  'docs/evidence/lw-b1a/*'];
const expected = [...m15, ...EXPECT_NEW];

test('LW-B1A list is the exact union (LW-M15 unchanged first), no duplicates, 29 entries', () => {
  assert.strictEqual(m15.length, 12);
  assert.deepStrictEqual(b1a, EXPECT_NEW);
  assert.strictEqual(new Set(expected).size, expected.length);
  assert.strictEqual(expected.length, 29);
});
test('every entry is exact file or dir/*, accepted by globToAllowed, and none is protected (core, finish.sh and test sets)', () => {
  const fin = new RegExp(/^PROTECTED='(.*)'$/m.exec(finish)[1], 'i');
  const extra = /Program\.cs|PermissionCatalog|Foundation|App\.tsx|\/packages\/ui\//;
  for (const g of expected) {
    assert.doesNotThrow(() => globToAllowed(g), g);
    assert.ok(/^[A-Za-z0-9_][A-Za-z0-9._\/-]*(\/\*)?$/.test(g) && !g.includes('..') && !g.includes('**'), g);
    const probe = g.endsWith('/*') ? g.slice(0, -1) + 'x' : g;
    assert.ok(!core.PROTECTED.test(probe) && !fin.test(probe) && !extra.test(g), g);
  }
});
test('no existing file is listed; every dir/* is a new directory or an already-reserved package folder; exact files do not exist yet', () => {
  const tracked = execFileSync('git', ['ls-files'], { cwd: root, maxBuffer: 1 << 28 }).toString().split('\n');
  for (const g of EXPECT_NEW) {
    if (g.endsWith('/*')) assert.ok(!tracked.some(f => f.startsWith(g.slice(0, -1)) && !/^docs\/evidence\//.test(g)), 'directory already holds tracked files: ' + g);
    else assert.ok(!tracked.includes(g), 'exact file already exists: ' + g);
  }
  assert.ok(!EXPECT_NEW.some(g => /Hasm\.Api\/Company\//.test(g) || /\.cs$/.test(g)), 'endpoint files are not listed');
});
test('LW-B1A table entry: master brief, dir, message content, other rows untouched', () => {
  const line = ps.split('\n').find(l => l.startsWith("  'LW-B1A' = @{"));
  assert.ok(line);
  assert.ok(line.includes("Brief = 'docs/local-worker/ASSIGNMENT-LW-BATCH1.md'") && line.includes("Dir = 'lw-b1a'") && line.includes('Allowed = $AllowedB1A'));
  const msg = /Message = '([^']*)' \}$/.exec(line.trimEnd());
  assert.ok(msg, 'message is one single-quoted string without apostrophes');
  for (const k of ['ALL packages of Wave A', 'dependency-ready order', 'internal milestones', 'PLAN.md', 'local(LW-M<n>/<M-X>/<phase>)', 'LOCAL-COMMIT', 'DELIVERY-READY', 'REMOTE-VERIFIED', 'D-635', 'every 15 minutes', 'wip(LW-M<n>/<M-X>)', 'never idle', 'ALL_TASKS_COMPLETE only when the whole Wave A scope']) assert.ok(msg[1].includes(k), k);
  assert.ok(fs.existsSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-BATCH1.md')));
  for (const id of ['LW-M1', 'LW-M2', 'LW-M3', 'LW-M4', 'LW-M6', 'LW-M12', 'LW-M13', 'LW-M14', 'LW-M15']) assert.ok(!ps.split('\n').find(l => l.startsWith("  '" + id + "' = @{")).includes('Message ='), id);
  assert.ok(ps.includes("if ($Pk.ContainsKey('Message')) { $Pk.Message } else { 'Start package '"));
});
test('LW-B1A-LAUNCH.md: ONE single-line command, pins, launcher sha and brief hash match', { skip: !fs.existsSync(docPath) }, () => {
  const doc = fs.readFileSync(docPath, 'utf8');
  const cmds = doc.split('\n').filter(l => l.startsWith('$f='));
  assert.strictEqual(cmds.length, 1);
  const c = cmds[0];
  assert.ok(!/<[A-Z_]+>/.test(c) && !/\r/.test(c));
  assert.ok(/ -Package LW-B1A /.test(c) && / -LinuxUser salem /.test(c) && / -Launch\b/.test(c));
  assert.ok(/ -BaseSha e1da178973991a8bea7467e3de24829a9cf6ba94 /.test(c));
  assert.ok(/-ConsoleSha256 0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e/.test(c) && /-ConsoleRef origin\/claude\/console-interactive-launch/.test(c));
  assert.ok(!/raw\.githubusercontent|Invoke-WebRequest/.test(c) && !/ checkout | reset | pull /.test(c));
  assert.ok(/-ne \$h\) \{ Remove-Item \$f; throw/.test(c) && /cmd \/c "git -C C:\\HASM\\Repository show /.test(c));
  assert.ok(/git -C C:\\HASM\\Repository fetch origin docs\/lw-master-launch;/.test(c));
  const sha = /show ([0-9a-f]{40}):scripts\/ops\/local-worker\/Setup-HasmWorker\.ps1 > /.exec(c);
  assert.ok(sha && c.includes('-BriefRef ' + sha[1]));
  const h = /\$h='([0-9A-F]{64})'/.exec(c);
  assert.ok(h && doc.includes(h[1]));
  const bh = crypto.createHash('sha256').update(fs.readFileSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-BATCH1.md'))).digest('hex');
  assert.ok(doc.includes(bh));
  assert.ok(!/\/home\/user\//.test(doc) && doc.includes('/home/salem/hasm-local/LW-B1A') && /credential\.helper= push origin HEAD:refs\/heads\/local\/LW-B1A/.test(doc));
  let blob = null;
  try { blob = execFileSync('git', ['show', sha[1] + ':scripts/ops/local-worker/Setup-HasmWorker.ps1'], { cwd: root, stdio: ['ignore', 'pipe', 'ignore'] }); } catch (e) { /* object not local */ }
  if (blob) assert.strictEqual(crypto.createHash('sha256').update(blob).digest('hex').toUpperCase(), h[1]);
});
