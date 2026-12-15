#!/usr/bin/env node
// SQL quote lexer scan (D-669). Parse-level defects in SQL candidates (an unescaped apostrophe inside a RAISE
// EXCEPTION literal ends the string early: SQLSTATE 42601 on PostgreSQL) pass every generator and unit check,
// because nothing parses the text. This read-only scan flags, per line (line comments removed, dollar-quote
// markers dropped so bodies are lexed as SQL, '' treated as an escaped quote):
//   - a closing quote directly followed by an identifier character (the signature of an unescaped apostrophe);
//   - a string still open at the end of a line that carries RAISE or EXCEPTION (unterminated RAISE string).
// It is a lexical pre-check, NOT a parser: a real PostgreSQL apply stays mandatory before an owner package.
// Usage: node scripts/ops/sql-quote-scan.js [paths...]   (default: docs/strategy, *.sql.candidate and *.sql; directories are walked)
// Exit 0 when no findings, 1 on findings, 2 on usage or read errors.
'use strict';
const fs = require('fs');
const path = require('path');

function scanText(text, file) {
  const findings = [];
  const lines = text.split('\n');
  for (let n = 0; n < lines.length; n++) {
    let s = lines[n];
    let q = false;
    let cut = -1;
    for (let k = 0; k < s.length - 1; k++) {
      if (s[k] === "'") q = !q;
      if (!q && s[k] === '-' && s[k + 1] === '-') { cut = k; break; }
    }
    if (cut >= 0) s = s.slice(0, cut);
    s = s.replace(/\$[A-Za-z_0-9]*\$/g, ' ');
    q = false;
    for (let i = 0; i < s.length; i++) {
      if (s[i] !== "'") continue;
      if (q) {
        if (s[i + 1] === "'") { i++; continue; }
        q = false;
        if (/[A-Za-z0-9_]/.test(s[i + 1] || '')) {
          findings.push({ file, line: n + 1, kind: 'quote-then-identifier', text: s.slice(Math.max(0, i - 30), i + 8).trim() });
        }
      } else q = true;
    }
    if (q && /RAISE|EXCEPTION/.test(s)) findings.push({ file, line: n + 1, kind: 'unterminated-raise-string', text: s.trim().slice(0, 80) });
  }
  return findings;
}

function walk(p, out) {
  const st = fs.statSync(p);
  if (st.isDirectory()) {
    for (const e of fs.readdirSync(p)) if (e !== 'node_modules' && e !== '.git') walk(path.join(p, e), out);
  } else if (/\.sql(\.candidate)?$/.test(p) || /\.sql\.draft$/.test(p)) out.push(p);
}

function main(argv) {
  const roots = argv.length ? argv : [path.resolve(__dirname, '..', '..', 'docs', 'strategy')];
  const files = [];
  try { for (const r of roots) walk(r, files); } catch (e) { console.error('sql-quote-scan: ' + e.message); return 2; }
  let bad = 0;
  for (const f of files.sort()) {
    for (const x of scanText(fs.readFileSync(f, 'utf8'), f)) {
      console.log(`${x.file}:${x.line}: ${x.kind}: ${x.text}`);
      bad++;
    }
  }
  console.log(`sql-quote-scan: ${files.length} file(s), ${bad} finding(s)`);
  return bad ? 1 : 0;
}

if (require.main === module) process.exit(main(process.argv.slice(2)));
module.exports = { scanText };
