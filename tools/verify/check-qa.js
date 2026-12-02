#!/usr/bin/env node
// Visual/Localization QA static check (owner authorization D-336 section 7; policy docs/VISUAL-LOCALIZATION-QA.md). Node-only, no dependencies, deterministic, offline.
//  1. brand misspellings: the rules of src/frontend/apps/web/src/qa/brandRules.ts are PARSED from that file (single source, no copy that could drift) and applied to every messages*.ts catalog;
//  2. the product name (HASM / حسم) in index.html, the Tauri window title and the base catalog appName keys;
//  3. the approved Arabic terminology (docs/OWNER-DECISIONS-2026-12-02.md section 6, parsed) is never contradicted by a forbidden variant of qa/glossary.ts;
//  4. the QA policy documents exist and are not empty.
"use strict";
const fs = require("fs");
const path = require("path");

const AR_BRAND = "حسم";
const EN_BRAND = "HASM";
const WEB = "src/frontend/apps/web";
const REQUIRED_DOCS = ["docs/VISUAL-LOCALIZATION-QA.md", "docs/QA/FINDING-FORMAT.md", "docs/QA/GLOSSARY.md", "docs/EXTERNAL-AUDIT-AGENTS.md"];
const stripTashkeel = s => s.replace(/[ـً-ٰٟ]/gu, "");

function read(root, rel, problems) {
  try { return fs.readFileSync(path.join(root, rel), "utf8"); } catch { problems.push(`${rel}: cannot be read`); return null; }
}

/** Parses `{ pattern: /.../u, why: "..." }` entries of one exported array of brandRules.ts. */
function parseRules(src, name) {
  const m = new RegExp(`export const ${name}\\b[^=]*=\\s*\\[([\\s\\S]*?)\\n\\];`).exec(src);
  if (!m) return null;
  return [...m[1].matchAll(/pattern:\s*\/(.+?)\/u\s*,\s*why:\s*"([^"]*)"/g)].map(x => ({ pattern: new RegExp(x[1], "u"), why: x[2] }));
}

/** Approved terms: `English: عربي.` pairs of the first paragraph after the "## 6." heading of the owner decision record. */
function parseApproved(doc) {
  const m = /^## 6\.[^\n]*\n([^\n]+)/m.exec(doc);
  if (!m) return null;
  return m[1].split(/\.\s+|\.$/).map(s => s.trim()).filter(Boolean).map(p => { const i = p.indexOf(":"); return i < 0 ? null : { en: p.slice(0, i).trim(), ar: p.slice(i + 1).trim() }; });
}

/** All string literals of every `forbiddenAr: [...]` array of glossary.ts. */
function parseForbiddenAr(src) {
  const out = [];
  for (const m of src.matchAll(/\bforbiddenAr:\s*\[([^\]]*)\]/g)) for (const s of m[1].matchAll(/"([^"]*)"/g)) out.push(s[1]);
  return out;
}

function check(root) {
  const problems = [];
  // 4. documents
  for (const f of REQUIRED_DOCS) {
    const t = read(root, f, problems);
    if (t !== null && t.trim().length === 0) problems.push(`${f}: is empty`);
  }
  // 1. brand rules applied to the catalogs
  const rulesSrc = read(root, `${WEB}/src/qa/brandRules.ts`, problems);
  let ar = null, en = null;
  if (rulesSrc !== null) {
    ar = parseRules(rulesSrc, "AR_FORBIDDEN"); en = parseRules(rulesSrc, "EN_FORBIDDEN");
    // fail closed when a rule-looking literal is not parsed (another regex form or flags would otherwise be skipped silently)
    for (const [name, rules] of [["AR_FORBIDDEN", ar], ["EN_FORBIDDEN", en]]) {
      const blk = new RegExp(`export const ${name}\\b[^=]*=\\s*\\[([\\s\\S]*?)\\n\\];`).exec(rulesSrc);
      const literals = blk ? (blk[1].match(/\bpattern\s*:/g) || []).length : -1;
      if (!rules || rules.length !== literals) { problems.push(`brandRules.ts: ${name} has ${literals} rule literals but ${rules ? rules.length : 0} were parsed (only /.../u rules are supported)`); ar = en = null; break; }
    }
    if (!ar || ar.length < 3 || !en || en.length < 2) { problems.push("brandRules.ts: AR_FORBIDDEN / EN_FORBIDDEN could not be parsed (expected at least 3 and 2 rules)"); ar = en = null; }
    if (!/export const AR_BRAND = "حسم";/.test(rulesSrc) || !/export const EN_BRAND = "HASM";/.test(rulesSrc)) problems.push("brandRules.ts: AR_BRAND/EN_BRAND must be «حسم» / «HASM»");
  }
  const srcDir = path.join(root, WEB, "src");
  let catalogs = [];
  try { catalogs = fs.readdirSync(srcDir).filter(f => /^messages[^/]*\.ts$/.test(f) && !/\.test\.ts$/.test(f)).sort(); } catch { problems.push(`${WEB}/src: cannot be read`); }
  if (!catalogs.includes("messages.base.ts")) problems.push(`${WEB}/src/messages.base.ts: missing`);
  for (const f of catalogs) {
    const t = read(root, `${WEB}/src/${f}`, problems);
    if (t === null) continue;
    t.split("\n").forEach((line, i) => {
      if (/^\s*(\/\/|\/?\*|import\s|export\s.*\sfrom\s)/.test(line) || !ar || !en) return;
      const plain = stripTashkeel(line);
      for (const r of ar) if (r.pattern.test(plain)) problems.push(`${WEB}/src/${f}:${i + 1}: forbidden Arabic brand spelling (${r.why})`);
      for (const r of en) if (r.pattern.test(line)) problems.push(`${WEB}/src/${f}:${i + 1}: forbidden English brand spelling (${r.why})`);
    });
  }
  // 2. product name
  const base = read(root, `${WEB}/src/messages.base.ts`, problems);
  if (base !== null) {
    const names = [...base.matchAll(/^\s*appName:\s*"([^"]*)"/gm)].map(m => stripTashkeel(m[1]));
    if (names.length !== 2 || names[0] !== AR_BRAND || names[1] !== EN_BRAND) problems.push(`messages.base.ts: appName keys must be exactly «${AR_BRAND}» (Arabic) then «${EN_BRAND}» (English), found ${JSON.stringify(names)}`);
  }
  const html = read(root, `${WEB}/index.html`, problems);
  if (html !== null) {
    const t = /<title>([^<]*)<\/title>/.exec(html);
    if (!t || !t[1].includes(EN_BRAND) || !t[1].includes(AR_BRAND)) problems.push(`index.html: <title> must contain «${EN_BRAND}» and «${AR_BRAND}»`);
  }
  const tauri = read(root, "src/desktop/src-tauri/tauri.conf.json", problems);
  if (tauri !== null) {
    try {
      const c = JSON.parse(tauri);
      const titles = ((c.app && c.app.windows) || c.windows || []).map(w => String(w.title || ""));
      if (titles.length === 0 || titles.some(t => !t.includes(EN_BRAND) || !t.includes(AR_BRAND))) problems.push(`tauri.conf.json: every window title must contain «${EN_BRAND}» and «${AR_BRAND}»`);
      const hay = titles.join("\n");
      if ((ar && ar.some(r => r.pattern.test(hay))) || (en && en.some(r => r.pattern.test(hay)))) problems.push("tauri.conf.json: forbidden brand spelling in a window title");
    } catch { problems.push("tauri.conf.json: not valid JSON"); }
  }
  // 3. approved terminology vs glossary forbidden variants
  const dec = read(root, "docs/OWNER-DECISIONS-2026-12-02.md", problems);
  const gl = read(root, `${WEB}/src/qa/glossary.ts`, problems);
  if (dec !== null && gl !== null) {
    const terms = parseApproved(dec);
    if (!terms || terms.length < 18 || terms.some(x => !x || !x.ar || !x.en)) problems.push("OWNER-DECISIONS-2026-12-02.md section 6: approved term list could not be parsed (expected at least 18 'English: Arabic' pairs)");
    else {
      for (const f of parseForbiddenAr(gl).map(stripTashkeel)) {
        if (!f) { problems.push("glossary.ts: empty forbiddenAr entry"); continue; }
        for (const t of terms) if (stripTashkeel(t.ar).includes(f)) problems.push(`glossary.ts: forbiddenAr «${f}» contradicts the owner-approved term «${t.ar}» (${t.en})`);
      }
    }
  }
  return problems;
}

module.exports = { check, parseRules, parseApproved, parseForbiddenAr, REQUIRED_DOCS };

if (require.main === module) {
  const root = path.resolve(__dirname, "..", "..");
  const problems = check(root);
  if (problems.length) { console.error("check-qa FAILED:\n" + problems.map(p => "  - " + p).join("\n")); process.exit(1); }
  console.log("check-qa OK");
}
