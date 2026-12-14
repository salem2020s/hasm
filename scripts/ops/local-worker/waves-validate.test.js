'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), path = require('path');
const V = require('./waves-validate.js');
const BASE = 'a'.repeat(40);
const mk = (o) => Object.assign({ id: 'W1', packages: ['P1'], brief: 'docs/local-worker/B.md', baseSha: BASE, allowed: ['docs/evidence/w1/*', 'tests/unit/X/Lw1/*'], dependsOn: [], firstMessage: 'go' }, o || {});
const man = (waves, env) => ({ schema: 'hasm-local-waves/1', envelope: env || { roots: ['docs/evidence/', 'tests/unit/X/', 'docs/api-reference/'], maxEntries: 20 }, waves });
const errs = (m, o) => V.validateManifest(m, o);

test('a valid single-wave manifest passes; the committed example passes with ancestry unchecked', () => {
  assert.deepEqual(errs(man([mk()])), []);
  const ex = JSON.parse(fs.readFileSync(path.join(__dirname, '../../../docs/local-worker/WAVES.json'), 'utf8'));
  assert.deepEqual(errs(ex), []); assert.equal(ex.waves.length, 1); assert.equal(ex.waves[0].id, 'LW-B1A'); assert.equal(ex.waves[0].allowed.length, 29);
});
test('allow-list entries: only exact files or a final dir/*; absolute, .., middle or bare wildcard refused', () => {
  for (const bad of ['/abs/x/*', '../x/*', 'a/../b/*', 'docs/a*b/c', 'docs/*/x', '*', 'docs/api-reference/*.md', 'docs/**', 'docs/api-reference/', 'C:/x', 'docs\\x', 'docs/a b/*', 'docs/$x/*', '']) assert.ok(V.entryProblem(bad), 'accepted: ' + bad);
  for (const good of ['docs/api-reference/*', 'docs/runbooks/x.md']) assert.equal(V.entryProblem(good), null);
});
test('protected, migration, SQL, CI, gates and coordination paths are refused even inside a wide envelope', () => {
  for (const p of ['CLAUDE.md', '.github/workflows/x.yml', '.github/*', 'tools/verify/*', 'docs/COORDINATION.md', 'docs/INTEGRATION-STATUS.md', 'docs/DECISIONS.md', 'docs/SESSION-ROTATION.md',
    'src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/*', 'src/db/Migrations/x.cs', 'db/migrations/*', 'docs/x/schema.sql', '.claude/*', 'docs/CLAUDE.md', 'a/CODEOWNERS', '.local-worker/*', 'src/migrations/*'])
    assert.ok(V.entryProblem(p), 'accepted: ' + p);
  const e = errs(man([mk({ allowed: ['docs/evidence/w1/*', '.github/*'] })], { roots: ['docs/evidence/', '.github/'], maxEntries: 9 }));
  assert.ok(e.some(x => /protected|forbidden/.test(x)) && e.some(x => /unsafe envelope root|covers a protected path/.test(x)));
});
test('envelope: an entry outside the approved roots is an ENVELOPE VIOLATION; a root of a top-level directory is refused', () => {
  assert.ok(errs(man([mk({ allowed: ['docs/evidence/w1/*', 'src/backend/Hasm.Api/Company/*'] })])).some(x => /ENVELOPE VIOLATION/.test(x)));
  assert.ok(errs(man([mk()], { roots: ['docs/'], maxEntries: 5 })).some(x => /too wide/.test(x)));
  assert.ok(errs(man([mk()], { roots: ['docs/evidence/'], maxEntries: 5, extra: 1 })).some(x => /unknown envelope field/.test(x)));
});
test('maximum entries, unique ids, the wave evidence directory, baseSha format, unknown fields', () => {
  assert.ok(errs(man([mk({ allowed: ['docs/evidence/w1/*'].concat(Array.from({ length: 25 }, (_, i) => 'tests/unit/X/f' + i + '.cs')) })])).some(x => /too many allowed/.test(x)));
  assert.ok(errs(man([mk(), mk()])).some(x => /duplicate wave id/.test(x)));
  assert.ok(errs(man([mk({ allowed: ['tests/unit/X/Lw1/*'] })])).some(x => /docs\/evidence\/w1\/\*/.test(x)));
  assert.ok(errs(man([mk({ baseSha: 'abc' })])).some(x => /40 lowercase hex/.test(x)));
  assert.ok(errs(man([mk({ extra: 1 })])).some(x => /unknown field/.test(x)));
  assert.ok(errs(man([mk({ allowed: ['docs/evidence/w1/*', 'docs/evidence/w1/*'] })])).some(x => /duplicate allowed/.test(x)));
});
test('baseSha must be an ancestor (callback); dependsOn: unknown, self and cycles refused, valid chain accepted', () => {
  assert.ok(errs(man([mk()]), { isAncestor: () => false }).some(x => /not an ancestor/.test(x)));
  assert.deepEqual(errs(man([mk()]), { isAncestor: () => true }), []);
  const w2 = (o) => mk(Object.assign({ id: 'W2', allowed: ['docs/evidence/w2/*'] }, o));
  assert.deepEqual(errs(man([mk(), w2({ dependsOn: ['W1'] })])), []);
  assert.ok(errs(man([mk({ dependsOn: ['W2'] }), w2({ dependsOn: ['W1'] })])).some(x => /cycle/.test(x)));
  assert.ok(errs(man([mk({ dependsOn: ['W1'] })])).some(x => /itself/.test(x)));
  assert.ok(errs(man([mk({ dependsOn: ['W9'] })])).some(x => /unknown wave/.test(x)));
});
test('nextWave: ready, blocked, complete; envelope hash is stable and key-order independent', () => {
  const m = man([mk(), mk({ id: 'W2', allowed: ['docs/evidence/w2/*'], dependsOn: ['W1'] })]);
  assert.equal(V.nextWave(m, []).wave.id, 'W1'); assert.equal(V.nextWave(m, ['W1']).wave.id, 'W2'); assert.equal(V.nextWave(m, ['W1', 'W2']).state, 'complete');
  const b = man([mk({ id: 'W2', allowed: ['docs/evidence/w2/*'], dependsOn: ['W1'] }), mk()]); b.waves.reverse(); b.waves[0].id = 'W2'; // W1 missing from done and not first: still the ready one
  assert.equal(V.nextWave(man([mk({ id: 'W2', allowed: ['docs/evidence/w2/*'], dependsOn: ['W1'] }), mk()]), []).wave.id, 'W1');
  assert.equal(V.nextWave(man([mk({ id: 'W2', allowed: ['docs/evidence/w2/*'], dependsOn: ['W1'] })]), []).state, 'blocked');
  assert.equal(V.envelopeHash({ roots: ['a/b/'], maxEntries: 1 }), V.envelopeHash({ maxEntries: 1, roots: ['a/b/'] }));
});
