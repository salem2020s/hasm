// Read-only check: each test class added by owner-patch/s6-protected-changes.patch equals its .cs.draft source minus the leading banner of '//' lines
// (the derivation unit test is the one deliberate exception: the patched copy loads the embedded migration, see its CandidateSql()).
const fs = require('fs'), path = require('path');
const dir = __dirname, patch = fs.readFileSync(path.join(dir, 'owner-patch/s6-protected-changes.patch'), 'utf8').split('\n');
const pairs = { 'SupplierInvoiceClearingRegisterTests': 1, 'SupplierInvoiceClearingRegisterCasesTests': 1, 'SupplierInvoiceClearingSchemaDerivationTests': 0 };
let bad = 0;
for (const [name, strict] of Object.entries(pairs)) {
  const i = patch.findIndex(l => /^diff --git .*\/(\w+)\.cs /.test(l) && l.includes('/' + name + '.cs '));
  if (i < 0) { console.log(name, 'NOT IN PATCH'); bad++; continue; }
  let j = patch.findIndex((l, k) => k > i && l.startsWith('@@')); const body = [];
  for (let k = j + 1; k < patch.length && !patch[k].startsWith('diff --git'); k++) if (patch[k].startsWith('+')) body.push(patch[k].slice(1));
  const draft = fs.readFileSync(path.join(dir, name + '.cs.draft'), 'utf8').split('\n'); while (draft.length && draft[0].startsWith('//')) draft.shift();
  const norm = a => a.join('\n').trim();
  const eq = norm(body) === norm(draft);
  console.log(name, eq ? 'IDENTICAL minus banner' : (strict ? 'DIFFERENT' : 'differs (allowed: embedded-loader variant)'));
  if (strict && !eq) bad++;
}
process.exit(bad ? 1 : 0);
