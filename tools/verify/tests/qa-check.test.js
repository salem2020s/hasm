"use strict";
// Tests of tools/verify/check-qa.js: the real tree passes, and every rule fails on a mutated copy of the files it reads.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const qa = require("../check-qa.js");

const REAL = path.resolve(__dirname, "..", "..", "..");
const WEB = "src/frontend/apps/web";
const FILES = [
  ...qa.REQUIRED_DOCS, "docs/OWNER-DECISIONS-2026-12-02.md", "src/desktop/src-tauri/tauri.conf.json",
  `${WEB}/index.html`, `${WEB}/src/qa/brandRules.ts`, `${WEB}/src/qa/glossary.ts`,
  ...fs.readdirSync(path.join(REAL, WEB, "src")).filter(f => /^messages.*\.ts$/.test(f) && !/\.test\.ts$/.test(f)).map(f => `${WEB}/src/${f}`),
];

function fixture(mutations = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "qa-check-"));
  for (const f of FILES) {
    const dst = path.join(root, f);
    fs.mkdirSync(path.dirname(dst), { recursive: true });
    let t = fs.readFileSync(path.join(REAL, f), "utf8");
    if (f in mutations) t = typeof mutations[f] === "function" ? mutations[f](t) : mutations[f];
    if (t !== null) fs.writeFileSync(dst, t);
  }
  return root;
}
const problemsFor = m => { const r = fixture(m); try { return qa.check(r); } finally { fs.rmSync(r, { recursive: true, force: true }); } };
const expectFail = (m, re) => { const p = problemsFor(m); assert.ok(p.some(x => re.test(x)), `expected ${re}, got:\n${p.join("\n")}`); };

test("qa check: the real tree is clean", () => assert.deepStrictEqual(qa.check(REAL), []));

test("qa check: brand rules are parsed from brandRules.ts (no copy that can drift)", () => {
  const src = fs.readFileSync(path.join(REAL, WEB, "src/qa/brandRules.ts"), "utf8");
  const ar = qa.parseRules(src, "AR_FORBIDDEN"), en = qa.parseRules(src, "EN_FORBIDDEN");
  const count = name => (new RegExp(`export const ${name}\\b[^=]*=\\s*\\[([\\s\\S]*?)\\n\\];`).exec(src)[1].match(/pattern:/g) || []).length;
  assert.strictEqual(ar.length, count("AR_FORBIDDEN"));
  assert.strictEqual(en.length, count("EN_FORBIDDEN"));
  assert.ok(ar.some(r => r.pattern.test("هسم")) && ar.some(r => r.pattern.test("هاسم")) && en.some(r => r.pattern.test("Hasm")));
});

test("qa check: forbidden Arabic and English brand spellings in a catalog fail", () => {
  const add = s => t => t.replace(/^(\s*appName: "HASM",)/m, `$1\n  junk: "${s}",`);
  expectFail({ [`${WEB}/src/messages.base.ts`]: add("مرحبا في هسم") }, /forbidden Arabic brand spelling/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: add("مرحبا في هَسْم") }, /forbidden Arabic brand spelling/);
  expectFail({ [`${WEB}/src/messages.ledger.ts`]: t => t + `\nconst x = "مرحبا في هاسم";\n` }, /messages\.ledger\.ts:\d+: forbidden Arabic/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: add("Welcome to Hasm") }, /forbidden English brand spelling/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: add("H.A.S.M system") }, /forbidden English brand spelling/);
});

test("qa check: code identifiers such as the @hasm/ui import are not catalog strings", () => {
  assert.deepStrictEqual(problemsFor({ [`${WEB}/src/messages.ledger.ts`]: t => `import type { X } from "@hasm/ui";\n` + t }), []);
});

test("qa check: brand rules that cannot be parsed fail closed", () => {
  expectFail({ [`${WEB}/src/qa/brandRules.ts`]: t => t.replace("AR_FORBIDDEN", "AR_OTHER") }, /could not be parsed/);
  expectFail({ [`${WEB}/src/qa/brandRules.ts`]: t => t.replace('AR_BRAND = "حسم"', 'AR_BRAND = "هسم"') }, /AR_BRAND\/EN_BRAND/);
  expectFail({ [`${WEB}/src/qa/brandRules.ts`]: null }, /brandRules\.ts: cannot be read/);
});

test("qa check: the product name in appName, index.html and tauri.conf.json is enforced", () => {
  expectFail({ [`${WEB}/src/messages.base.ts`]: t => t.replace('appName: "HASM"', 'appName: "Hasm Pro"') }, /appName keys/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: t => t.replace('appName: "حسم"', 'appName: "برنامج"') }, /appName keys/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: t => t.replace(/^\s*appName: "HASM",\n/m, "") }, /appName keys/);
  expectFail({ [`${WEB}/index.html`]: t => t.replace(/<title>[^<]*<\/title>/, "<title>HASM</title>") }, /index\.html: <title>/);
  expectFail({ [`${WEB}/index.html`]: t => t.replace(/<title>[^<]*<\/title>/, "<title>حسم</title>") }, /index\.html: <title>/);
  expectFail({ [`${WEB}/index.html`]: t => t.replace(/<title>[^<]*<\/title>/, "") }, /index\.html: <title>/);
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": t => t.replace("HASM — حسم", "HASM") }, /window title/);
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": t => t.replace("HASM — حسم", "Hasm — حسم") }, /window title|forbidden brand/);
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": t => t.replace("HASM — حسم", "HASM — هسم") }, /forbidden brand/);
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": t => t + "{" }, /not valid JSON/);
});

test("qa check: the approved Arabic terminology list is parsed from the owner decision record", () => {
  const terms = qa.parseApproved(fs.readFileSync(path.join(REAL, "docs/OWNER-DECISIONS-2026-12-02.md"), "utf8"));
  assert.ok(terms.length >= 18);
  const by = Object.fromEntries(terms.map(t => [t.en, t.ar]));
  assert.strictEqual(by["HASM"], "حسم");
  assert.strictEqual(by["Inventory"], "المخزون");
  assert.strictEqual(by["Trial Balance"], "ميزان المراجعة");
  assert.strictEqual(by["Output Tax"], "ضريبة المخرجات");
});

test("qa check: a glossary forbidden variant that contradicts an approved term fails", () => {
  const withForbidden = s => t => t.replace('forbiddenAr: ["ايرادات"]', `forbiddenAr: ["ايرادات", "${s}"]`);
  const G = `${WEB}/src/qa/glossary.ts`;
  expectFail({ [G]: withForbidden("المخزون") }, /contradicts the owner-approved term «المخزون»/);
  expectFail({ [G]: withForbidden("المُخزون") }, /contradicts the owner-approved term/);
  expectFail({ [G]: withForbidden("ميزان") }, /contradicts the owner-approved term «ميزان المراجعة»/);
  expectFail({ [G]: withForbidden("") }, /empty forbiddenAr/);
  assert.deepStrictEqual(problemsFor({ [G]: withForbidden("المخازن") }), []);
});

test("qa check: an unparsable or shrunken approved term list fails closed", () => {
  const D = "docs/OWNER-DECISIONS-2026-12-02.md";
  expectFail({ [D]: t => t.replace("## 6. Arabic terminology (approved)", "## 6x. Terms") }, /could not be parsed/);
  expectFail({ [D]: t => t.replace(" Input Tax: ضريبة المدخلات. Output Tax: ضريبة المخرجات.", "") .replace(" Landed Cost: التكلفة الإجمالية للوصول.", "").replace(" Stock Movement: حركة المخزون.", "") }, /could not be parsed/);
  expectFail({ [D]: null }, /OWNER-DECISIONS-2026-12-02\.md: cannot be read/);
});

test("qa check: each required QA document must exist and be non-empty", () => {
  for (const f of qa.REQUIRED_DOCS) {
    expectFail({ [f]: null }, new RegExp(f.replace(/[.\\/]/g, "\\$&") + ": cannot be read"));
    expectFail({ [f]: "  \n" }, new RegExp(f.replace(/[.\\/]/g, "\\$&") + ": is empty"));
  }
});

test("qa check: a rule literal that is not parsed fails closed (check-qa itself, not only a test)", () => {
  expectFail({ [`${WEB}/src/qa/brandRules.ts`]: t => t.replace("/هسم/u", "/هسم/iu") }, /rule literals but \d+ were parsed/);
  expectFail({ [`${WEB}/src/qa/brandRules.ts`]: t => t.replace("pattern: /\\bH\\.A\\.S\\.M\\b/u", "pattern: new RegExp(\"H.A.S.M\")") }, /rule literals but \d+ were parsed/);
});

test("qa check: a tauri.conf.json without window titles and a third appName key fail closed", () => {
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": () => JSON.stringify({ app: { windows: [] } }) }, /window title/);
  expectFail({ "src/desktop/src-tauri/tauri.conf.json": () => JSON.stringify({ productName: "x" }) }, /window title/);
  expectFail({ [`${WEB}/src/messages.base.ts`]: t => t + `\nconst extra = {\n  appName: "HASM",\n};\n` }, /appName keys/);
});

test("qa check: the CLI exits 0 on the real tree (deterministic, no timing assertion)", () => {
  const r = require("child_process").spawnSync(process.execPath, [path.join(REAL, "tools/verify/check-qa.js")], { encoding: "utf8" });
  assert.strictEqual(r.status, 0, r.stderr);
});
