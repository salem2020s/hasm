'use strict';
// Static lint (no PowerShell needed) of the StrictMode return contract in the Local SDK PowerShell scripts.
// Bug class: a function that `return`s a bare collection (`return $bad`) hands the caller $null (0 items) or a scalar (1 item); `.Count` on that throws PropertyNotFoundStrict.
// Rules:  R1 a function must not `return` a variable it initialised as a collection (@(), List) unless with the unary comma (`return , ...`); the comma-contract helpers must have `return ,`;
//         R2 the helpers that follow the comma contract must not be called inside @(...) / $(...) (the result would be nested);
//         R3 a variable assigned directly from a pipeline-producing cmdlet (Get-ChildItem, Where-Object, Select-Object, ...) without @() must not be used with .Count/.Length.
const COMMA_FUNCS = ['Test-OwnerOnlyAcl', 'Assert-AdapterHashes', 'Get-ForeignWriterNames', 'Compare-OwnerOnlySddl'];
const PIPE_CMDLETS = /\b(Get-ChildItem|Where-Object|Select-Object|ForEach-Object|Get-Content|Get-Process|Sort-Object|Group-Object)\b/;
function functionsOf(text) {
  const out = []; const re = /^\s*function\s+([A-Za-z][\w-]*)[^{\n]*\{/gm; let m;
  while ((m = re.exec(text))) {
    let d = 1; let i = re.lastIndex;
    for (; i < text.length && d > 0; i++) { if (text[i] === '{') d++; else if (text[i] === '}') d--; }
    out.push({ name: m[1], body: text.slice(re.lastIndex, i), at: text.slice(0, m.index).split('\n').length });
  }
  return out;
}
function lint(files) {          // files: { name: text }
  const f = [];
  for (const [file, text] of Object.entries(files)) {
    const fns = functionsOf(text);
    for (const fn of fns) {
      const coll = new Set();
      for (const m of fn.body.matchAll(/\$(\w+)\s*=\s*(?:\[[\w.[\]]+\]\s*)?(?:@\(|New-Object\s+System\.Collections\.Generic\.List|\[System\.Collections\.Generic\.List)/g)) coll.add(m[1]);
      for (const m of fn.body.matchAll(/\breturn\s+(?!,)(?:@\()?\s*\$(\w+)\s*\)?\s*(?:$|;|\})/gm)) { if (coll.has(m[1])) f.push({ rule: 'R1', file, fn: fn.name, detail: `return $${m[1]} (bare collection)` }); }
      for (const m of fn.body.matchAll(/\breturn\s+(?!,)\$(\w+)\.ToArray\(\)/g)) f.push({ rule: 'R1', file, fn: fn.name, detail: `return $${m[1]}.ToArray() (bare)` });
      if (COMMA_FUNCS.includes(fn.name) && !/\breturn\s*,/.test(fn.body)) f.push({ rule: 'R1', file, fn: fn.name, detail: 'a comma-contract helper has no `return ,`' });
    }
    for (const name of COMMA_FUNCS) {
      if (new RegExp(`[@$]\\(\\s*${name}\\b`).test(text)) f.push({ rule: 'R2', file, fn: name, detail: 'comma-contract helper wrapped in @()/$() (nested array)' });
      // the helper's one-item array piped on (`Helper ... | ForEach-Object`, `| Where-Object`, `| % {`) or iterated with foreach is seen as ONE item
      if (new RegExp(`^(?!\\s*function\\b)[^\\n#]*\\b${name}\\b[^|\\n]*\\|\\s*(?:ForEach-Object|Where-Object|Select-Object|Sort-Object|%|\\?)`, 'm').test(text)) f.push({ rule: 'R2', file, fn: name, detail: 'comma-contract helper piped to a cmdlet (the array is ONE pipeline item)' });
      if (new RegExp(`\\bforeach\\s*\\([^)]*\\bin\\s+\\(?\\s*${name}\\b`, 'i').test(text)) f.push({ rule: 'R2', file, fn: name, detail: 'foreach directly over a comma-contract helper (one iteration over the whole array)' });
    }
    const lines = text.split('\n'); const unwrapped = new Map();
    lines.forEach((l, i) => { const a = /^\s*\$(\w+)\s*=\s*(?!@\()(.*)$/.exec(l); if (a && PIPE_CMDLETS.test(a[2]) && !/^\s*\(?\s*\[/.test(a[2])) unwrapped.set(a[1], i + 1); });
    lines.forEach((l, i) => { for (const m of l.matchAll(/\$(\w+)\.(Count|Length)\b/g)) if (unwrapped.has(m[1]) && unwrapped.get(m[1]) <= i + 1) f.push({ rule: 'R3', file, fn: '-', detail: `$${m[1]}.${m[2]} at line ${i + 1}, assigned from a pipeline without @() at line ${unwrapped.get(m[1])}` }); });
  }
  return f;
}
module.exports = { lint, functionsOf, COMMA_FUNCS };
