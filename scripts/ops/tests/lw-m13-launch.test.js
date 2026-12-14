'use strict';
// LW-M13 launch documentation: the pinned command's allow-list must be accepted by the broker's own glob rules, touch no protected path,
// and the brief hash in the doc must equal the hash of the brief file.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const root = path.resolve(__dirname, '..', '..', '..');
const { globToAllowed } = require(path.join(root, 'scripts/ops/local-worker/broker-reserve.js'));
const doc = fs.readFileSync(path.join(root, 'docs/local-worker/LW-M13-LAUNCH.md'), 'utf8');
const lines = doc.split('\n').filter(l => l.startsWith('powershell -NoProfile'));
const setup = lines.find(l => !/ -Launch$/.test(l));
const launch = lines.find(l => / -Launch$/.test(l));
const arg = (l, n) => { const m = new RegExp(' -' + n + ' (\'[^\']*\'(?:,\'[^\']*\')*|\\S+)').exec(l); assert.ok(m, 'missing -' + n); return m[1]; };

test('exactly one setup and one launch line, launch = setup + -Launch, single line', () => {
  assert.strictEqual(lines.length, 2);
  assert.strictEqual(launch, setup + ' -Launch');
});
test('only the three documented placeholders remain', () => {
  const ph = [...new Set(doc.match(/<[A-Z_]+>/g))].sort();
  assert.deepStrictEqual(ph, ['<BASE_SHA>', '<BRIEF_REF>', '<BROKER_SHA>']);
  assert.strictEqual(arg(setup, 'Package'), 'LW-M13');
  assert.strictEqual(arg(setup, 'BriefPath'), 'docs/local-worker/ASSIGNMENT-LW-M13.md');
});
test('allow-list entries are all accepted by globToAllowed and none is protected', () => {
  const allowed = arg(setup, 'Allowed').split(',').map(s => s.replace(/^'|'$/g, ''));
  assert.ok(allowed.length >= 10);
  for (const g of allowed) {
    assert.doesNotThrow(() => globToAllowed(g), g);
    assert.ok(!/^(CLAUDE\.md|\.github\/|tools\/verify\/|migrations\/)/.test(g), g);
    assert.ok(!/Program\.cs|PermissionCatalog|SESSION-ROTATION|OPERATIONS-REFERENCE/.test(g), g);
  }
  for (const g of ['CLAUDE.md', '.github/workflows/x.yml', 'tools/verify/x.js']) assert.throws(() => globToAllowed(g), g);
  assert.throws(() => globToAllowed('tests/unit/Foo*.cs'));
});
test('brief hash in the doc equals the brief file hash', () => {
  const h = crypto.createHash('sha256').update(fs.readFileSync(path.join(root, 'docs/local-worker/ASSIGNMENT-LW-M13.md'))).digest('hex');
  assert.strictEqual(arg(setup, 'BriefSha256'), h);
});
