// LW-M15 M-J P2: writes docs/api-reference/error-codes.md from the SOURCE TEXT of Hasm.Api and Hasm.Infrastructure.
// Run from the repository root: node docs/evidence/lw-batch1/lw-m15/tools/gen-error-codes.js
const fs = require('fs');
const path = require('path');

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (e.name === 'obj' || e.name === 'bin' || e.name === 'node_modules') continue;
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else if (e.name.endsWith('.cs')) out.push(p);
  }
  return out;
}
const roots = [['api', 'src/backend/Hasm.Api'], ['infra', 'src/backend/Hasm.Infrastructure']];
const statusOfConfig = { Forbidden: 403, NotFound: 404, Conflict: 409, Invalid: 400, PreconditionRequired: 428, PreconditionFailed: 412, EntitlementDenied: 403 };
const statusOfAccess = { Forbidden: 403, NotFound: 404, Conflict: 409, Invalid: 400, PreconditionRequired: 428, PreconditionFailed: 412 };
const codes = new Map(); // code -> { statuses:Set, files:Set, kinds:Set }
const add = (code, status, file, kind) => {
  if (!/^[a-z][a-z0-9_]*$/.test(code) || code.length < 3) return;
  const e = codes.get(code) || { statuses: new Set(), files: new Set(), kinds: new Set() };
  if (status) e.statuses.add(status);
  e.files.add(file); e.kinds.add(kind);
  codes.set(code, e);
};
let fileCount = 0;
for (const [kind, root] of roots) {
  for (const f of walk(root)) {
    fileCount++;
    const rel = f.replace(/^src\/backend\//, '');
    const text = fs.readFileSync(f, 'utf8');
    for (const line of text.split('\n')) {
      for (const m of line.matchAll(/\bError\((\d{3}), "([a-z0-9_]+)"\)/g)) add(m[2], +m[1], rel, 'api');
      for (const m of line.matchAll(/error = "([a-z0-9_]+)"/g)) {
        const st = line.match(/statusCode:\s*(?:StatusCodes\.Status(\d{3})\w*|(\d{3}))/);
        add(m[1], st ? +(st[1] || st[2]) : null, rel, kind);
      }
      for (const m of line.matchAll(/\bBad\("[A-Za-z.\[\]]+", "([a-z0-9_]+)"\)/g)) add(m[1], 400, rel, 'api');
      for (const m of line.matchAll(/\.Fail\(ConfigStatus\.(\w+), "([a-z0-9_]+)"/g)) add(m[2], statusOfConfig[m[1]] || null, rel, 'service');
      for (const m of line.matchAll(/\.Fail\(AccessStatus\.(\w+), "([a-z0-9_]+)"/g)) add(m[2], statusOfAccess[m[1]] || null, rel, 'service');
      for (const m of line.matchAll(/\bnew\("[A-Za-z.\[\]${}]+", "([a-z0-9_]+)"\)/g)) add(m[1], 400, rel, 'field');
    }
  }
}
const sorted = [...codes.keys()].sort();
const kindName = { api: 'endpoint', service: 'service result', field: 'field validation' };
const out = [];
out.push('# Error code reference');
out.push('');
out.push('Every error code string that the HTTP interface can put in an error body and that this reference found as a string literal in the source of `Hasm.Api` and `Hasm.Infrastructure`. Shared mapping of service results to HTTP statuses: [CONVENTIONS](CONVENTIONS.md).');
out.push('');
out.push('How this file was produced: `node docs/evidence/lw-batch1/lw-m15/tools/gen-error-codes.js` scans the source text for these patterns: `Error(<status>, "code")`, `error = "code"` (with `statusCode:` on the same line when present), `Bad("field", "code")`, `.Fail(ConfigStatus.X, "code")`, `.Fail(AccessStatus.X, "code")` and the field-error constructor `new("field", "code")`. It is a TEXT scan: it does not follow a code that is built at run time, passed through a variable or defined in a constant, so a code that never appears as one of these literals is NOT listed (NOT DETERMINABLE by this method).');
out.push('');
out.push('Columns: HTTP status = the status the same literal pattern states (`Error(NNN, ...)`, `statusCode:`) or the status of the result kind (`Fail(ConfigStatus.Conflict, ...)` is 409, `NotFound` 404, `Forbidden` 403, `Invalid` 400, `PreconditionFailed` 412, `PreconditionRequired` 428, as mapped by `CompanyConfigurationEndpoints.Map`); empty when the source states none; several statuses mean the code is used with each. Field validation codes are carried inside a `fields` list of a 400 body. "Emitted by" is the number of source files containing the literal and up to three example files; it names SOURCE FILES, not routes: attributing a service code to routes needs the call graph, which this reference does not derive (NOT DETERMINED). For the routes of a group see its route table.');
out.push('');
out.push('This file is machine-checked by `ErrorCodesReferenceConformanceTests` (every code in the table is a string literal in `src/backend`). Codes found in source but absent here are counted in `docs/evidence/lw-batch1/lw-m15/COVERAGE.md` and do not fail a test.');
out.push('');
out.push(`Scanned ${fileCount} source files; ${sorted.length} distinct codes.`);
out.push('');
out.push('| Code | HTTP status | Kind | Emitted by |');
out.push('|---|---|---|---|');
for (const c of sorted) {
  const e = codes.get(c);
  const files = [...e.files].sort();
  const sample = files.slice(0, 3).map(f => '`' + f.replace(/^Hasm\./, '') + '`').join(', ');
  out.push(`| \`${c}\` | ${[...e.statuses].sort((a, b) => a - b).join(', ')} | ${[...e.kinds].map(k => kindName[k] || k).sort().join(', ')} | ${files.length} file${files.length === 1 ? '' : 's'}: ${sample}${files.length > 3 ? ', ...' : ''} |`);
}
out.push('');
fs.writeFileSync('docs/api-reference/error-codes.md', out.join('\n'));
console.log(`files=${fileCount} codes=${sorted.length}`);
