"use strict";
// RM-2: structure and FREEZE of the design-fidelity geometry gate (geometry/visual gate of OWNER-2026-12-05-DESIGN-FIDELITY). Every known gap pinned in src/frontend/e2e-geometry/known-gaps.json must name a DF id, a pinned (measured) value, a source and an owner-register row that exists in
// docs/INTEGRATION-STATUS.md; the ui-geometry job must exist in ui-geometry.yml (it becomes a required check in the follow-up PR that edits required-checks.json). No pixel baselines are allowed to appear next to the specs.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("node:fs");
const path = require("node:path");
const root = path.resolve(__dirname, "../../..");
const read = f => fs.readFileSync(path.join(root, f), "utf8");
const gaps = JSON.parse(read("src/frontend/e2e-geometry/known-gaps.json"));
const SCREENS = ["journal", "accounts", "commercial", "settings"], VIEWPORTS = ["1920x1080", "1366x768", "960x600"], STATES = ["none", "calc", "combined"], LOCALES = ["ar", "en"];
const METRICS = ["bottom.w", "calc.b", "floatAriaDisabled", "content.w", "contentPct", "jrnRowsAboveFooter", "secBottomOverlap", "unroledFields", "roledFields", "jrnGridMinWidth", "jrnWrapScrolls", "bottom", "calcInBay", "secondary.w", "secondary.x", "wsMain.w", "calcWithinViewport", "actionsInViewport", "jrnLinesAboveBar"];

test("the harness covers exactly the screens, viewports and states the gap entries may use", () => {
  const h = read("src/frontend/e2e-geometry/harness.ts");
  assert.deepStrictEqual([...h.matchAll(/^  (\w+): \{ hash:/gm)].map(m => m[1]), SCREENS);
  assert.ok(h.includes('["none", "calc", "combined"]'));
  const registry = read("docs/INTEGRATION-STATUS.md");
  assert.ok(registry.includes(gaps.register), `register row ${gaps.register} is not in docs/INTEGRATION-STATUS.md`);
});

test("every known-gaps.json entry has a DF id, a title, a source, an existing register row and pinned cases", () => {
  assert.ok(Array.isArray(gaps.gaps) && gaps.gaps.length >= 6, "the remaining DF-01, DF-02, DF-03, DF-05, DF-06 gaps and the clipping are all listed");
  const registry = read("docs/INTEGRATION-STATUS.md"), ids = new Set();
  for (const g of gaps.gaps) {
    assert.match(g.id, /^DF-0[1-9]-[a-z0-9-]+$/, `id ${g.id}`);
    assert.ok(!ids.has(g.id), `duplicate id ${g.id}`); ids.add(g.id);
    assert.match(g.df, /^DF-0[1-9]$/, `${g.id}: df`);
    assert.ok(g.id.startsWith(g.df + "-"), `${g.id}: id must start with its DF id`);
    assert.ok(typeof g.title === "string" && g.title.length > 20, `${g.id}: title`);
    assert.ok(typeof g.source === "string" && /(\.md|\.tsx?|\.css)/.test(g.source), `${g.id}: source must cite a file`);
    assert.ok(typeof g.register === "string" && registry.includes(g.register), `${g.id}: register row ${g.register} must exist in docs/INTEGRATION-STATUS.md`);
    assert.ok(Array.isArray(g.cases) && g.cases.length > 0, `${g.id}: cases`);
    for (const c of g.cases) {
      assert.ok(Array.isArray(c.screens) && c.screens.length > 0 && c.screens.every(s => SCREENS.includes(s)), `${g.id}: screens`);
      assert.ok(VIEWPORTS.includes(c.viewport), `${g.id}: viewport ${c.viewport}`);
      assert.ok(STATES.includes(c.state), `${g.id}: state ${c.state}`);
      assert.ok(c.locale === undefined || LOCALES.includes(c.locale), `${g.id}: locale`);
      assert.ok(METRICS.includes(c.metric), `${g.id}: metric ${c.metric}`);
      assert.ok("expected" in c, `${g.id}: a pinned expected value is required (null is a value)`);
      assert.ok(c.expected === null || ["number", "string", "boolean"].includes(typeof c.expected), `${g.id}: expected type`);
      if (typeof c.expected === "number") assert.ok(c.tolerance === undefined || (typeof c.tolerance === "number" && c.tolerance >= 0 && c.tolerance <= 2), `${g.id}: tolerance is the +-2 platform tolerance at most`);
      else assert.ok(c.tolerance === undefined, `${g.id}: tolerance only for numbers`);
    }
  }
  for (const df of ["DF-01", "DF-02", "DF-03", "DF-05", "DF-06"]) assert.ok(gaps.gaps.some(g => g.df === df), `${df} must be pinned while open`);
  assert.ok(!gaps.gaps.some(g => g.df === "DF-04"), "DF-04 is closed by permanent exact journal assertions in geometry.spec.ts");
});

test("ui-geometry is a required check for the frontend paths, produced by ui-geometry.yml, and no pixel baselines exist", () => {
  const m = JSON.parse(read(".github/required-checks.json")), c = m.checks.find(x => x.name === "ui-geometry");
  assert.ok(c, "ui-geometry is listed");
  assert.deepStrictEqual([...c.paths].sort(), ["src/frontend/**", "assets/branding/**", ".github/workflows/ui-geometry.yml"].sort(), "the frontend paths plus its own workflow");
  assert.deepStrictEqual(c.workflows, [".github/workflows/ui-geometry.yml"]);
  const wf = read(".github/workflows/ui-geometry.yml");
  assert.match(wf, /^  ui-geometry:\n/m);
  const job = wf.slice(wf.indexOf("  ui-geometry:\n"));
  assert.ok(job.includes("if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}"), "gated by the runner mode like every hosted job (ci-migration.test.js)");
  assert.match(job, /npm run test:geometry/);
  assert.match(read("tools/verify/check-docs.js"), /"ui-geometry": "ui-geometry\.yml"/);
  const specs = fs.readdirSync(path.join(root, "src/frontend/e2e-geometry"));
  assert.ok(!specs.some(f => /\.(png|jpe?g)$/i.test(f)) && !fs.existsSync(path.join(root, "src/frontend/e2e-geometry/geometry.spec.ts-snapshots")), "no pixel baselines");
  assert.ok(!/toHaveScreenshot|toMatchSnapshot/.test(read("src/frontend/e2e-geometry/geometry.spec.ts")), "no screenshot comparison");
  assert.ok(!/test\.fail\(/.test(read("src/frontend/e2e-geometry/geometry.spec.ts")), "a gap is a pinned value, never a bare test.fail()");
});

// M-1: a PR may replace a pin by the target assertion of its acceptance table only together with a change of THIS protected file; deleting a case, widening a tolerance or shrinking coverage turns it red.
const FROZEN = [
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|1920x1080|calc|bottom|null|-",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|1366x768|calc|bottom|null|-",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|960x600|calc|bottom|null|-",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|960x600|calc|calcInBay|true|-",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|960x600|calc|secondary.w|320|2",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|ar|960x600|calc|secondary.x|0|2",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|en|960x600|calc|secondary.x|640|2",
  "DF-01-no-side-dock|journal+accounts+commercial+settings|*|960x600|calc|wsMain.w|578|2",
  "DF-01-calculator-clipped|journal+accounts+commercial+settings|en|1920x1080|calc|calcWithinViewport|true|-",
  "DF-01-calculator-clipped|journal+accounts+commercial+settings|ar|1920x1080|calc|calcWithinViewport|true|-",
  "DF-01-calculator-clipped|journal+accounts+commercial+settings|en|1366x768|calc|calcWithinViewport|true|-",
  "DF-01-calculator-clipped|journal+accounts+commercial+settings|ar|1366x768|calc|calcWithinViewport|true|-",
  "DF-01-calculator-clipped|journal+accounts+commercial+settings|*|960x600|calc|calcWithinViewport|true|-",
  "DF-02-float-unavailable|journal+accounts+commercial+settings|*|1366x768|calc|floatAriaDisabled|false|-",
  "DF-02-float-unavailable|journal+accounts+commercial+settings|*|960x600|calc|floatAriaDisabled|false|-",
  "DF-03-content-cap|journal+accounts+commercial|*|1920x1080|none|content.w|1680|2",
  "DF-03-content-cap|journal+accounts+commercial|*|1920x1080|none|contentPct|100|0.3",
  "DF-05-unroled-fields|accounts|*|1920x1080|none|unroledFields|0|-",
  "DF-05-unroled-fields|accounts|*|1920x1080|none|roledFields|4|-",
  "DF-05-unroled-fields|commercial|*|1920x1080|none|unroledFields|0|-",
  "DF-05-unroled-fields|commercial|*|1920x1080|none|roledFields|3|-",
  "DF-06-journal-grid-minimum|journal|*|960x600|none|jrnGridMinWidth|\"0px\"|-",
  "DF-06-journal-grid-minimum|journal|*|960x600|none|jrnWrapScrolls|false|-"
];
const caseKey = (g, c) => [g.id, c.screens.join("+"), c.locale || "*", c.viewport, c.state, c.metric, JSON.stringify(c.expected), c.tolerance === undefined ? "-" : c.tolerance].join("|");

test("the pinned case list is frozen exactly (no case deleted, added, re-valued or given a wider tolerance)", () => {
  assert.deepStrictEqual(gaps.gaps.flatMap(g => g.cases.map(c => caseKey(g, c))), FROZEN);
});

test("the geometry coverage is frozen: locales, viewports, screens, states and exactly 24 tests", () => {
  const h = read("src/frontend/e2e-geometry/harness.ts"), spec = read("src/frontend/e2e-geometry/geometry.spec.ts");
  assert.ok(h.includes('export const LOCALES: Locale[] = ["ar", "en"];'), "locales");
  assert.ok(h.includes('export const WORKSPACE_VIEWPORTS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;'), "viewports");
  assert.ok(!/e2e-qa/.test(h.replace(/^\s*(\/\/|\/?\*).*$/gm, "").replace(/\/\*\*[\s\S]*?\*\//g, "")), "the harness imports nothing from the unprotected e2e-qa harness (own pinned makeDeterministic copy)");
  assert.ok(h.includes('export const STATES = ["none", "calc", "combined"] as const;'), "states");
  assert.strictEqual(LOCALES.length * VIEWPORTS.length * SCREENS.length, 24);
  assert.ok(spec.includes("for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) for (const screen of Object.keys(SCREENS) as Screen[]) {"), "one test per locale, viewport and screen");
  assert.ok(spec.includes("for (const state of STATES) {"), "every state is measured");
  assert.ok(!/test\.(skip|fixme|only)\b|\.skip\(|retries/.test(spec), "no skipped test");
});

// M-3: the gate cannot be weakened without touching THIS protected file: the files that define what runs and what is asserted are pinned by SHA-256 (LF-normalised), and so is the exact test:geometry script.
// A slice that fixes a gap changes known-gaps.json and geometry.spec.ts (and so these hashes) in the same PR: that is the intended, reviewed protected-file change. The CI job additionally checks the EXECUTED count (check-run.cjs).
const PINNED = {
  "src/frontend/e2e-geometry/geometry.spec.ts": "80e11561edfd40595262474bf7918906d578a41053bbcae38ca44a0c22aed7e3",
  "src/frontend/e2e-geometry/harness.ts": "ba4d67f352fa9ecca0100ec8dabcd16d8413d5acf8be40d1b58620d19d681788",
  "src/frontend/e2e-geometry/global-setup.ts": "71d0f7ab5413aa2f3ad4b4d7b48ffb15f80ff8d50888bc7191b4a0704858708d",
  "src/frontend/e2e-geometry/check-run.cjs": "a72ed2be7d1a978d11bbfbf09d3249e514a8252cf5b02f851da6dde98dcacb58",
  "src/frontend/e2e-geometry/check-tab-strip-run.cjs": "3289a4a25e2c3cba1abb3412764e41cc4b33323e77d73744afa51c6562e95327",
  "src/frontend/e2e-geometry/known-gaps.json": "0b224eb0bf27d37ff55cf6f9d648d89cafd351b945f4d9fb8cb3f8a95c66d208",
  "src/frontend/e2e-geometry/tsconfig.json": "a67e3eba4ab298af16ba34a911de96401d927cb4afaeeadb0009d4f1484536e7",
  "src/frontend/e2e-qa/tabStrip.spec.ts": "4196a510f11c318eb5fd17138e8ab98a4e8be3b9ee204626975995f784acd921",
  "src/frontend/playwright.qa.config.ts": "c42c0b6c2840278ed449fb991793df931fedb674b9991e32559ae04cab1ac0be",
  "src/frontend/playwright.geometry.config.ts": "650a47198899293143280946fb0282853c3b5cbf6b476e18f9b83887813a8ee1",
  ".github/workflows/ui-geometry.yml": "ba2771eb4fbaec9574e8d923db4147b47340dd4a845e647d3c6446213fb68ac5"
};
const sha = f => require("node:crypto").createHash("sha256").update(read(f).replace(/\r\n/g, "\n")).digest("hex");

test("the files that define the geometry run are pinned by SHA-256", () => {
  for (const [f, want] of Object.entries(PINNED)) assert.strictEqual(sha(f), want, `${f} changed: a gate change needs this protected test (and the owner flag) to be updated in the same PR`);
});

test("the test:geometry script is exactly the unfiltered Playwright run (no --grep, no || true)", () => {
  const pkg = JSON.parse(read("src/frontend/package.json"));
  assert.strictEqual(pkg.scripts["test:geometry"], "playwright test -c playwright.geometry.config.ts");
});

test("the CI job runs the pinned script with the JSON reporter and then checks the executed count, without continue-on-error or || true", () => {
  const wf = read(".github/workflows/ui-geometry.yml");
  assert.ok(wf.includes("- run: npm run test:geometry -- --reporter=list,json"));
  assert.ok(wf.includes('- run: node e2e-geometry/check-run.cjs "${{ runner.temp }}/ui-geometry-report.json"'));
  assert.ok(!/continue-on-error|\|\|\s*true/.test(wf.replace(/^\s*#.*$/gm, "")), "no continue-on-error or || true");
  assert.ok(read("src/frontend/e2e-geometry/check-run.cjs").includes("tests.length !== 24"));
});

// M-3 round 2 (A): npm lifecycle hooks and npm/Node options must not be able to rewrite the pinned files at run time.
const listFiles = (dir, name, out = []) => { for (const e of fs.readdirSync(dir, { withFileTypes: true })) { if (e.name === "node_modules" || e.name === ".git") continue; const f = path.join(dir, e.name); if (e.isDirectory()) listFiles(f, name, out); else if (e.name === name) out.push(f); } return out; };
const LIFECYCLE = ["prepare", "prepublish", "prepublishOnly", "prepack", "postpack", "preinstall", "install", "postinstall", "preuninstall", "postuninstall", "postprepare", "preprepare", "dependencies"];

test("no npm lifecycle hook or run-time rewriting option exists in any frontend package.json or .npmrc", () => {
  const pkgs = listFiles(path.join(root, "src/frontend"), "package.json");
  assert.ok(pkgs.length >= 3, "frontend package.json files found");
  for (const f of pkgs) {
    const scripts = JSON.parse(fs.readFileSync(f, "utf8")).scripts || {};
    for (const k of Object.keys(scripts)) {
      assert.ok(!LIFECYCLE.includes(k), `${f}: lifecycle script ${k}`);
      const m = k.match(/^(pre|post)(.+)$/);
      assert.ok(!(m && m[2] in scripts), `${f}: ${k} is an npm hook of the script ${m && m[2]}`);
    }
  }
  const rcs = [...listFiles(path.join(root, "src/frontend"), ".npmrc"), ...["src/.npmrc", ".npmrc"].map(x => path.join(root, x)).filter(fs.existsSync)];
  for (const f of rcs) assert.ok(!/node-options|ignore-scripts|script-shell|^\s*(require|import)\b/mi.test(fs.readFileSync(f, "utf8")), `${f}: npm option that changes what runs`);
});

// M-3 round 2 (B): the only unpinned module the gate imports that can touch the page is e2e/mockApi.ts (it changes with other features, so it is not hash-pinned): it may only install the /api route handler and, in desktop mode, the Tauri stub.
test("e2e/mockApi.ts has no page injection, script/style/content calls, extra routes or extra imports", () => {
  const t = read("src/frontend/e2e/mockApi.ts");
  for (const bad of ["addStyleTag", "addScriptTag", "setContent", "exposeFunction", "exposeBinding", "addLocatorHandler", "page.evaluate", ".evaluate(", ".evaluateHandle", "page.on(", "context(", "page.mouse", "page.keyboard", "dispatchEvent", "innerHTML", "document.", "require(", "import(", "process.getBuiltinModule("])
    assert.ok(!t.includes(bad), `mockApi.ts must not use ${bad}`);
  assert.deepStrictEqual(t.split("\n").filter(l => /^import\b/.test(l)), ['import type { Page, Route } from "@playwright/test";']);
  const inits = t.split("\n").filter(l => l.includes("page.addInitScript("));
  assert.strictEqual(inits.length, 1);
  assert.ok(inits[0].includes('this.mode === "desktop"') && inits[0].includes("__TAURI_INTERNALS__"), "the one init script is the desktop Tauri stub");
  const routes = t.split("\n").filter(l => /^\s*(await\s+)?page\.route\(/.test(l));
  assert.strictEqual(routes.length, 1);
  assert.ok(routes[0].includes("page.route(`${API}/**`"), "the only route is the /api handler");
});

// M-4: run-time configuration bypasses.
test("the geometry run uses its own tsconfig without path aliases, and the job re-verifies the pins and a clean tree around the build and the tests", () => {
  const cfg = read("src/frontend/playwright.geometry.config.ts"), ts = JSON.parse(read("src/frontend/e2e-geometry/tsconfig.json"));
  assert.ok(cfg.includes('tsconfig: "./e2e-geometry/tsconfig.json"'));
  assert.ok(!("paths" in (ts.compilerOptions || {})) && !("baseUrl" in (ts.compilerOptions || {})) && !ts.extends && !ts.references, "no paths, baseUrl, extends or references");
  const wf = read(".github/workflows/ui-geometry.yml"), steps = wf.split("\n").filter(l => /^      - run:/.test(l)).map(l => l.trim());
  const pin = "- run: node --test tools/verify/tests/known-gaps.test.js", clean = '- run: test -z "$(git status --porcelain)" || { git status --porcelain; exit 1; }';
  const at = x => steps.reduce((a, l, i) => (l === x ? [...a, i] : a), []);
  const iBuild = steps.indexOf("- run: npm run build"), iTest = steps.indexOf("- run: npm run test:geometry -- --reporter=list,json"), iCount = steps.findIndex(l => l.startsWith("- run: node e2e-geometry/check-run.cjs"));
  assert.ok(iBuild > 0 && iTest > iBuild && iCount > iTest, "build, then tests, then the executed count");
  for (const [lo, hi] of [[-1, iBuild], [iBuild, iTest], [iTest, iCount]]) {
    assert.ok(at(pin).some(i => i > lo && i < hi), `a pin re-verification between steps ${lo} and ${hi}`);
    assert.ok(at(clean).some(i => i > lo && i < hi), `a clean-tree check between steps ${lo} and ${hi}`);
  }
});

// M-5: the config file itself is loaded before the pinned tsconfig applies, so a tsconfig/jsconfig found by walking up from src/frontend (or anywhere in the frontend tree) could alias @playwright/test. Only the known files are allowed, and none may use paths/baseUrl.
const TSCONFIGS = ["src/frontend/apps/web/tsconfig.json", "src/frontend/e2e-geometry/tsconfig.json", "src/frontend/packages/api-client/tsconfig.json", "src/frontend/packages/ui/tsconfig.json", "src/frontend/tsconfig.base.json", "src/frontend/tsconfig.e2e.json"];

test("no unknown tsconfig/jsconfig exists in the frontend tree, src/ or the repository root, and none uses paths or baseUrl", () => {
  const found = [...listFiles(path.join(root, "src/frontend"), "tsconfig.json"), ...listFiles(path.join(root, "src/frontend"), "tsconfig.base.json"), ...listFiles(path.join(root, "src/frontend"), "tsconfig.e2e.json")];
  const all = new Set(found.map(f => path.relative(root, f).split(path.sep).join("/")));
  for (const dir of ["src/frontend", "src", "."]) for (const e of fs.readdirSync(path.join(root, dir))) if (/^(ts|js)config.*\.json$/i.test(e)) all.add(path.posix.join(dir, e).replace(/^\.\//, ""));
  for (const dir of ["src/frontend"]) for (const f of listFiles(path.join(root, dir), "jsconfig.json")) all.add(path.relative(root, f).split(path.sep).join("/"));
  assert.deepStrictEqual([...all].sort(), TSCONFIGS, "an unexpected or missing tsconfig/jsconfig (a new one can alias modules, including @playwright/test while the config loads)");
  for (const f of TSCONFIGS) { const c = (JSON.parse(read(f)).compilerOptions) || {}; assert.ok(!("paths" in c) && !("baseUrl" in c), `${f}: paths/baseUrl`); }
});

test("check-run.cjs verifies the executed spec file and the exact 24 titles", () => {
  const { TITLES } = require(path.join(root, "src/frontend/e2e-geometry/check-run.cjs"));
  const want = []; for (const l of ["ar", "en"]) for (const v of ["1920x1080", "1366x768", "960x600"]) for (const sc of ["journal", "accounts", "commercial", "settings"]) want.push(`geometry ${l} ${v} ${sc}`);
  assert.deepStrictEqual(TITLES, want);
  assert.ok(read("src/frontend/e2e-geometry/check-run.cjs").includes('f !== "geometry.spec.ts"'));
});

test("the separate tab-strip workflow step requires its exact first-pass report", () => {
  const wf = read(".github/workflows/ui-geometry.yml");
  const originalCount = wf.indexOf('- run: node e2e-geometry/check-run.cjs');
  const step = wf.split("      - name: Verify the 12 tab-strip cases\n")[1]?.split("\n      - if:")[0];
  assert.ok(originalCount >= 0 && wf.indexOf("      - name: Verify the 12 tab-strip cases") > originalCount);
  assert.ok(step?.includes("time npx --no-install playwright test -c playwright.qa.config.ts e2e-qa/tabStrip.spec.ts --reporter=list,json"));
  assert.ok(step.includes('node e2e-geometry/check-tab-strip-run.cjs "$PLAYWRIGHT_JSON_OUTPUT_NAME"'));
  assert.ok(step.includes("node --test ../../tools/verify/tests/known-gaps.test.js"));
  assert.ok(step.includes('test -z "$(git status --porcelain)"'));
  assert.ok(step.includes("/ui-tab-strip-report.json"));
});

test("the separate tab-strip checker rejects missing, duplicate, skipped, retried and unexpected results", () => {
  const { verify } = require(path.join(root, "src/frontend/e2e-geometry/check-tab-strip-run.cjs"));
  const file = "tabStrip.spec.ts";
  const report = {
    stats: { expected: 12, skipped: 0, unexpected: 0, flaky: 0 },
    suites: [{ title: file, file, suites: ["ar", "en"].flatMap(locale =>
      ["1920x1080", "1366x768", "960x600"].map(viewport => ({
        title: `tab strip ${locale} ${viewport}`,
        specs: [
          "170 px strip: End reaches the last tab with its label visible; ring inside; selection and input kept across resize; one roving stop",
          "a long single label wraps inside a 160 px strip instead of being clipped",
        ].map(title => ({ file, title, tests: [{ expectedStatus: "passed", status: "expected", results: [{ status: "passed", retry: 0 }] }] })),
      }))) }],
  };
  assert.doesNotThrow(() => verify(report));
  // Alter one condition per report so redundant checks cannot hide a weakened guard.
  for (const [name, mutate] of Object.entries({
    "missing top-level suite": r => { r.suites = []; },
    "extra top-level suite": r => { r.suites.push({ title: file, file, suites: [] }); },
    "missing entire viewport suite": r => { r.suites[0].suites.pop(); },
    "duplicate viewport suite": r => { r.suites[0].suites.push(r.suites[0].suites[0]); },
    "wrong top-level suite file": r => { r.suites[0].file = "other.spec.ts"; },
    "wrong top-level suite title": r => { r.suites[0].title = "other.spec.ts"; },
    "wrong spec file": r => { r.suites[0].suites[0].specs[0].file = "other.spec.ts"; },
    "missing spec with unchanged statistics": r => { r.suites[0].suites[0].specs.pop(); },
    "extra spec with unchanged statistics": r => { r.suites[0].suites[0].specs.push(structuredClone(r.suites[0].suites[0].specs[0])); },
    "wrong expected count with complete suite": r => { r.stats.expected = 13; },
    "multiple tests in a spec": r => { r.suites[0].suites[0].specs[0].tests.push(structuredClone(r.suites[0].suites[0].specs[0].tests[0])); },
    "nonzero skipped count": r => { r.stats.skipped = 1; },
    "nonzero flaky count": r => { r.stats.flaky = 1; },
    "nonzero failed count": r => { r.stats.unexpected = 1; },
    "failed result": r => { r.suites[0].suites[0].specs[0].tests[0].results[0].status = "failed"; },
    "single result with nonzero retry index": r => { r.suites[0].suites[0].specs[0].tests[0].results[0].retry = 1; },
    "multiple passed results with zero retry indexes": r => { r.suites[0].suites[0].specs[0].tests[0].results.push({ status: "passed", retry: 0 }); },
  })) {
    const changed = structuredClone(report);
    mutate(changed);
    assert.throws(() => verify(changed), name);
  }
});

// L-1 (PR 614 review; owner decision D-485(3)): the tab-strip spec and the QA Playwright config its CI step uses are pinned above. Each one-line weakening is applied to a temp copy and must change the hash.
const shaOf = text => require("node:crypto").createHash("sha256").update(text.replace(/\r\n/g, "\n")).digest("hex");
const mutate = (file, from, to) => {
  const dir = fs.mkdtempSync(path.join(require("node:os").tmpdir(), "l1-pin-"));
  try {
    const original = read(file);
    assert.ok(original.includes(from), `mutation anchor present in ${file}`);
    const copy = path.join(dir, path.basename(file));
    fs.writeFileSync(copy, original.replace(from, to));
    return shaOf(fs.readFileSync(copy, "utf8"));
  } finally { fs.rmSync(dir, { recursive: true, force: true }); }
};

test("the tab-strip spec and its QA config are pinned and unmutated copies hash to the pin", () => {
  for (const f of ["src/frontend/e2e-qa/tabStrip.spec.ts", "src/frontend/playwright.qa.config.ts"]) {
    assert.ok(PINNED[f], `${f} is pinned`);
    assert.strictEqual(shaOf(read(f)), PINNED[f]);
  }
});

test("mutation: weakening one assertion of the tab-strip spec is detected by the pin", () => {
  const f = "src/frontend/e2e-qa/tabStrip.spec.ts";
  assert.notStrictEqual(mutate(f, "expect(count).toBeGreaterThan(2);", "expect(count).toBeGreaterThan(0);"), PINNED[f]);
  assert.notStrictEqual(mutate(f, ".toBe(true);", ".toBe(false);"), PINNED[f]);
});

test("mutation: weakening the QA config (retries, workers, timeout) is detected by the pin", () => {
  const f = "src/frontend/playwright.qa.config.ts";
  assert.notStrictEqual(mutate(f, "retries: 0,", "retries: 2,"), PINNED[f]);
  assert.notStrictEqual(mutate(f, "forbidOnly: !!process.env.CI,", "forbidOnly: false,"), PINNED[f]);
});
