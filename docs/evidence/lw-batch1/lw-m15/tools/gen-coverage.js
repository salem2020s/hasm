// LW-M15 M-J P3: estimates route coverage of docs/api-reference by a TEXT scan of the endpoint files (an estimate; the authoritative figure is the report-only output of ApiReferenceConformanceTests).
// Run from the repository root: node docs/evidence/lw-batch1/lw-m15/tools/gen-coverage.js   (writes docs/evidence/lw-batch1/lw-m15/COVERAGE.md)
const fs = require('fs');
const path = require('path');
function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (e.name === 'obj' || e.name === 'bin') continue;
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else if (p.endsWith('Endpoints.cs')) out.push(p);
  }
  return out;
}
const norm = (p) => ('/' + p.replace(/^\/+/, '')).replace(/\{[^}]*\}/g, '{}').replace(/\/+$/, '').toLowerCase() || '/';
const join = (a, b) => (a.replace(/\/+$/, '') + (b ? (b.startsWith('/') ? b : '/' + b) : ''));

const src = [];
for (const f of walk('src/backend/Hasm.Api')) {
  const text = fs.readFileSync(f, 'utf8');
  const groups = { app: '' };
  // string constants of the file (a group may be declared as MapGroup(Root) or MapGroup($"{Root}...") ): substituted before matching
  const consts = {};
  for (const m of text.matchAll(/const string (\w+) = "([^"]*)";/g)) consts[m[1]] = m[2];
  let body = text;
  for (const [k, v] of Object.entries(consts)) {
    body = body.replace(new RegExp('MapGroup\\(' + k + '\\)', 'g'), 'MapGroup("' + v + '")');
    body = body.replace(new RegExp('MapGroup\\(\\$"\\{' + k + '\\}([^"]*)"\\)', 'g'), 'MapGroup("' + v + '$1")');
    body = body.replace(new RegExp('\\.Map(Get|Post|Put|Patch|Delete)\\(\\$"\\{' + k + '\\}([^"]*)"', 'g'), '.Map$1("' + v + '$2"');
  }
  // drop // comments (outside string literals) so that a trailing comment does not merge two statements
  const stripComment = (line) => {
    let inStr = false;
    for (let i = 0; i < line.length; i++) {
      const ch = line[i];
      if (ch === '"' && line[i - 1] !== '\\') inStr = !inStr;
      else if (!inStr && ch === '/' && line[i + 1] === '/') return line.slice(0, i);
    }
    return line;
  };
  body = body.replace(/\r/g, '').split('\n').map(stripComment).join('\n');
  // the statements of a file in order; a chained call is one statement
  const statements = body.split(/;\s*\n/);
  for (const st of statements) {
    const flat = st.replace(/\s+/g, ' ');
    const decl = flat.match(/var (\w+) = (\w+)\.MapGroup\("([^"]*)"\)/);
    if (decl && groups[decl[2]] !== undefined) { groups[decl[1]] = join(groups[decl[2]], decl[3]); continue; }
    // inline chain: app.MapGroup("/p")....MapGet("/x", H)
    const inline = flat.match(/(\w+)\.MapGroup\("([^"]*)"\)[^;]*?\.Map(Get|Post|Put|Patch|Delete)\("([^"]*)"/);
    if (inline && groups[inline[1]] !== undefined) { src.push({ file: path.basename(f), method: inline[3].toUpperCase(), path: join(join(groups[inline[1]], inline[2]), inline[4]) }); continue; }
    const m = flat.match(/\b(\w+)\.Map(Get|Post|Put|Patch|Delete)\("([^"]*)"/);
    if (m && groups[m[1]] !== undefined) src.push({ file: path.basename(f), method: m[2].toUpperCase(), path: join(groups[m[1]], m[3]) });
  }
}
// documented routes
const docRows = new Set();
const docFiles = {};
const ref = 'docs/api-reference';
for (const d of fs.readdirSync(ref, { withFileTypes: true })) {
  if (!d.isDirectory()) continue;
  for (const f of fs.readdirSync(path.join(ref, d.name))) {
    if (!f.endsWith('.md')) continue;
    for (const line of fs.readFileSync(path.join(ref, d.name, f), 'utf8').split('\n')) {
      const m = line.match(/^\| (GET|POST|PUT|PATCH|DELETE) \| (\/\S*) \|/);
      if (m) { docRows.add(m[1] + ' ' + norm(m[2])); docFiles[d.name + '/' + f] = (docFiles[d.name + '/' + f] || 0) + 1; }
    }
  }
}
const byFile = {};
for (const r of src) {
  const k = r.method + ' ' + norm(r.path);
  const e = (byFile[r.file] ||= { total: 0, doc: 0, missing: [] });
  e.total++;
  if (docRows.has(k)) e.doc++; else e.missing.push(`${r.method} ${r.path}`);
}
// existing contract per endpoint file (by file name under docs/api-contracts; the mapping is by topic name and was NOT checked route by route)
const contractOf = {
  'AggregationEndpoints.cs': 'aggregation.md', 'AllocationReadEndpoints.cs': 'allocation-read.md', 'BankReconciliationReportEndpoints.cs': 'bank-reconciliation-report.md',
  'ChequeReadEndpoints.cs': 'cheques-receivables-read.md', 'ChequeReportEndpoints.cs': 'cheque-report.md', 'DailyTransactionEndpoints.cs': 'daily-transaction-report.md',
  'DocumentFlowEndpoints.cs': 'document-flow.md', 'DocumentMovementEndpoints.cs': 'document-movement-report.md', 'ExpiryCorrectionEndpoints.cs': 'expiry-correction.md',
  'NumberingRegisterEndpoints.cs': 'numbering-register.md', 'OperationalReportEndpoints.cs': 'operational-reports.md', 'PrintEndpoints.cs': 'print-templates.md',
  'PrintStandardTemplateEndpoints.cs': 'print-templates.md', 'PrintTemplateEndpoints.cs': 'print-templates.md', 'ReceivablesReadEndpoints.cs': 'cheques-receivables-read.md',
  'ReceivablesStatementEndpoints.cs': 'receivables-statement.md', 'ReportDesignerEndpoints.cs': 'report-designer.md', 'StockValuationEndpoints.cs': 'stock-valuation-export.md',
  'TrackingReassignmentEndpoints.cs': 'tracking-reassignment.md', 'TrackingReportEndpoints.cs': 'tracking-reports.md',
};
const srcKeys = new Set(src.map(r => r.method + ' ' + norm(r.path)));
const docNotInSource = [...docRows].filter(k => !srcKeys.has(k)).sort();
let T = 0, D = 0;
const lines = [];
for (const [f, e] of Object.entries(byFile).sort()) { T += e.total; D += e.doc; }
lines.push('# LW-M15 coverage (text-scan estimate)');
lines.push('');
lines.push('How measured: `node docs/evidence/lw-batch1/lw-m15/tools/gen-coverage.js` scans `src/backend/Hasm.Api/**/*Endpoints.cs` for `MapGroup(...)` and `Map<Verb>(...)` calls (plain string patterns, groups followed through local variables) and compares each route (verb plus path with parameter names ignored) with the route tables of `docs/api-reference/*/*.md`. It is an ESTIMATE: a route registered by a helper, a loop or a variable path is not seen. The authoritative figure is the report-only output of `ApiReferenceConformanceTests` (requires the owner-run restore, see NEEDS N-1). The same method found the numbers below at the time of writing.');
lines.push('');
lines.push(`Routes found by the scan: ${T}. Documented: ${D}. Not documented: ${T - D}. Rows in the reference tables: ${docRows.size} distinct verb and path pairs.`);
lines.push('');
lines.push('"Covered by an existing contract" is not measured here: contract files under `docs/api-contracts/` were not cross-checked route by route.');
lines.push('');
lines.push('| Endpoint file | Routes found | Documented | Not documented | Existing contract with the same topic (by name only) |');
lines.push('|---|---|---|---|---|');
for (const [f, e] of Object.entries(byFile).sort()) {
  const c = contractOf[f];
  lines.push(`| ${f} | ${e.total} | ${e.doc} | ${e.total - e.doc} | ${e.total - e.doc === 0 ? '' : c ? (fs.existsSync('docs/api-contracts/' + c) ? c : c + ' (file not found)') : 'none found'} |`);
}
lines.push('');
const undocContract = Object.entries(byFile).filter(([f, e]) => e.total - e.doc > 0 && contractOf[f] && fs.existsSync('docs/api-contracts/' + contractOf[f])).reduce((n, [, e]) => n + e.total - e.doc, 0);
lines.push(`Undocumented routes whose endpoint file has an existing contract of the same topic: ${undocContract} of ${T - D}.`);
lines.push('');
lines.push('## Routes found and not documented');
lines.push('');
for (const [f, e] of Object.entries(byFile).sort()) {
  if (!e.missing.length) continue;
  lines.push(`### ${f}`);
  for (const r of e.missing) lines.push(`- ${r}`);
  lines.push('');
}
lines.push('## Documented rows the scan did not find in source');
lines.push('');
lines.push('A row listed here is either a route the text scan cannot see (registered through a helper, a loop or a path built at run time) or a documentation error. `ApiReferenceConformanceTests` (real endpoint enumeration) is the authority; each row below is to be checked when that test can run.');
lines.push('');
for (const k of docNotInSource) lines.push(`- ${k}`);
lines.push('');
fs.writeFileSync('docs/evidence/lw-batch1/lw-m15/COVERAGE.md', lines.join('\n'));
console.log('docNotInSource=' + docNotInSource.length);
console.log(`found=${T} documented=${D} undocumented=${T - D} docRows=${docRows.size}`);
