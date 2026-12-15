// Generates docs/api-reference/GLOSSARY.md from docs/QA/GLOSSARY.md (term table only).
// Run from the repository root: node docs/evidence/lw-batch1/lw-m15/tools/gen-glossary.js
const fs = require('fs');
const src = fs.readFileSync('docs/QA/GLOSSARY.md', 'utf8').split('\n');
const rows = [];
for (const line of src) {
  if (!line.startsWith('| ') || line.startsWith('| Id ') || line.startsWith('|---')) continue;
  // split on unescaped pipes
  const cells = line.replace(/^\|\s*/, '').replace(/\s*\|\s*$/, '').split(/\s\|\s/);
  if (cells.length < 7) continue;
  const [id, status, ar, en] = cells;
  rows.push({ id, status: status.startsWith('approved') ? 'owner-approved wording (source register)' : 'shipped catalog wording, awaiting owner confirmation', ar, en });
}
let out = '# Terminology glossary for the API reference\n\n';
out += 'Derived mechanically from `docs/QA/GLOSSARY.md` (term table only; forbidden variants and sources are not repeated) by `docs/evidence/lw-batch1/lw-m15/tools/gen-glossary.js`. The QA glossary is the record; this file adds nothing and decides nothing.\n\n';
out += '**Arabic review status: no human Arabic sign-off is claimed by this file.** The column "Status" only repeats what the QA glossary records. Open questions Q-UI-001 and Q-UI-002 remain OPEN. Where a term is "shipped", the wording is the current catalog wording and may change.\n\n';
out += 'Official product name: **حسم** (Arabic), **HASM** (English).\n\n';
out += '| Id | Arabic | English | Status |\n|---|---|---|---|\n';
for (const r of rows) out += `| ${r.id} | ${r.ar} | ${r.en} | ${r.status} |\n`;
out += `\nTerm count: ${rows.length}.\n`;
fs.writeFileSync('docs/api-reference/GLOSSARY.md', out);
console.log('terms', rows.length);
