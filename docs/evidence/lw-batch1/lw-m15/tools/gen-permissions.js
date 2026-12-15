// LW-M15 M-J: appends the per-code table to docs/api-reference/permissions.md.
// It re-implements, from the SOURCE TEXT, exactly what PermissionCatalog.Default, PrivilegedAccess.IsPrivilegedPermission and PresetRoles.Definitions compute,
// and reads the route tables of docs/api-reference/*/*.md. The C# test PermissionCatalogReferenceConformanceTests re-checks every column against the real classes.
// Run from the repository root: node docs/evidence/lw-batch1/lw-m15/tools/gen-permissions.js
const fs = require('fs');
const path = require('path');

const catalogSrc = fs.readFileSync('src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', 'utf8');
const privSrc = fs.readFileSync('src/backend/Hasm.Infrastructure/Access/PrivilegedAccess.cs', 'utf8');

// 1. resources and codes (the Default catalog block)
const defStart = catalogSrc.indexOf('public static PermissionCatalog Default');
const defEnd = catalogSrc.indexOf(']);', defStart);
const block = catalogSrc.slice(defStart, defEnd);
const resources = [];
for (const line of block.split('\n')) {
  const m = line.match(/^\s*new\("([a-z0-9.]+)", ScopeKind\.(\w+), \[([^\]]*)\]/);
  if (!m) continue;
  const actions = m[3].split(',').map(s => s.trim().replace('PermissionAction.', '').toLowerCase()).filter(Boolean);
  resources.push({ key: m[1], scope: m[2].toLowerCase(), actions });
}
const codes = [];
for (const r of resources) for (const a of r.actions) codes.push({ code: `${r.key}.${a}`, resource: r.key, action: a });
const all = new Set(codes.map(c => c.code));

// 2. Codes.* constant names -> strings
const consts = {};
for (const m of catalogSrc.matchAll(/public const string (\w+) = "([^"]+)";/g)) consts[m[1]] = m[2];
const resolve = (tokens) => tokens.map(t => t.startsWith('"') ? t.slice(1, -1) : consts[t.replace('PermissionCatalog.Codes.', '')]).filter(Boolean);
const tokensOf = (text) => [...text.matchAll(/PermissionCatalog\.Codes\.\w+|"[a-z0-9.]+"/g)].map(m => m[0]);

// 3. privileged
const setOf = (name) => {
  const i = privSrc.indexOf(name);
  const body = privSrc.slice(i, privSrc.indexOf('};', i));
  return new Set([...body.matchAll(/"([a-z0-9.]+)"/g)].map(m => m[1]));
};
const privRes = setOf('PrivilegedResources');
const privPerm = setOf('PrivilegedPermissions');
const ordinary = setOf('OrdinaryResources');
const privActions = new Set(['approve', 'override', 'reopen', 'finalclose', 'negativeexception']);
const isPriv = (c) => privRes.has(c.resource) || privPerm.has(c.code) || !ordinary.has(c.resource) || privActions.has(c.action);

// 4. presets
const arrays = {};
for (const m of catalogSrc.matchAll(/private static readonly string\[\] (\w+) =\s*(?:\n\s*)?\[([\s\S]*?)\];/g)) arrays[m[1]] = resolve(tokensOf(m[2]));
const defsStart = catalogSrc.indexOf('public static IReadOnlyDictionary<Guid');
const defsText = catalogSrc.slice(defsStart, catalogSrc.indexOf('\n}\n', defsStart));
const presets = {};
const caLine = defsText.split('\n').find(l => l.includes('[CompanyAdministratorId]'));
const exceptPart = caLine.slice(caLine.indexOf('.Except(['));
const excluded = new Set();
for (const tok of exceptPart.matchAll(/\.\. (\w+)|PermissionCatalog\.Codes\.(\w+)/g)) {
  if (tok[1]) (arrays[tok[1]] || (() => { throw new Error('unknown array ' + tok[1]); })()).forEach(c => excluded.add(c));
  else excluded.add(consts[tok[2]]);
}
presets['company-administrator'] = new Set([...all].filter(c => !excluded.has(c)));
const entryRe = /\[(\w+Id)\] = \("([a-z-]+)", new HashSet<string>\s*(?:\{|\()?([\s\S]*?)\}\),?/g;
for (const m of defsText.matchAll(entryRe)) presets[m[2]] = new Set(resolve(tokensOf(m[3])));

// 5. documented routes per code, from the route tables of the reference
const refRoot = 'docs/api-reference';
const routes = {};
for (const dir of fs.readdirSync(refRoot, { withFileTypes: true })) {
  if (!dir.isDirectory()) continue;
  for (const f of fs.readdirSync(path.join(refRoot, dir.name))) {
    if (!f.endsWith('.md')) continue;
    for (const line of fs.readFileSync(path.join(refRoot, dir.name, f), 'utf8').split('\n')) {
      const m = line.match(/^\| (GET|POST|PUT|PATCH|DELETE) \| (\/\S*) \| (.*?) \|/);
      if (!m) continue;
      for (const c of m[3].matchAll(/`([a-z0-9.]+\.[a-z]+)`/g)) {
        if (!all.has(c[1])) continue;
        const key = `${dir.name}/${f}`;
        ((routes[c[1]] ||= {})[key] ||= 0);
        routes[c[1]][key]++;
      }
    }
  }
}

// 6. write
const presetNames = Object.keys(presets);
const out = [];
out.push('## Per-code table');
out.push('');
out.push('One row per permission code of the catalog. Columns:');
out.push('- Privileged: `yes` when `PrivilegedAccess.IsPrivilegedPermission` is true (resource listed as privileged, individually listed, resource not listed as ordinary, or one of the actions approve, override, reopen, finalclose, negativeexception).');
out.push('- Presets: the preset role keys of `PresetRoles.Definitions` that contain the code; `none` when no preset contains it. The Company Administrator preset is every catalog code except the exclusion list in `PresetRoles`.');
out.push('- Documented routes: the route-table files of this reference whose rows name the code, with the number of rows, as `folder/file.md (n)`; `none documented` when no row names it. A route that enforces the code through a service that this reference did not read is not counted.');
out.push('- The catalog has no per-code description text (only per-resource comments, quoted in the table above).');
out.push('');
out.push('| Code | Privileged | Presets | Documented routes |');
out.push('|---|---|---|---|');
for (const c of codes) {
  const pr = presetNames.filter(n => presets[n].has(c.code));
  const rt = routes[c.code] ? Object.entries(routes[c.code]).map(([k, n]) => `${k} (${n})`).join(', ') : 'none documented';
  out.push(`| \`${c.code}\` | ${isPriv(c) ? 'yes' : 'no'} | ${pr.length ? pr.join(', ') : 'none'} | ${rt} |`);
}
out.push('');

const target = 'docs/api-reference/permissions.md';
let text = fs.readFileSync(target, 'utf8');
const cut = text.indexOf('## Per-code table');
const srcIdx = text.indexOf('## Sources');
const head = cut >= 0 ? text.slice(0, cut) : text.slice(0, srcIdx);
const tail = text.slice(text.indexOf('## Sources'));
fs.writeFileSync(target, head + out.join('\n') + '\n' + tail);
console.log(`codes=${codes.length} resources=${resources.length} presets=${presetNames.join(',')} documentedCodes=${Object.keys(routes).length}`);
