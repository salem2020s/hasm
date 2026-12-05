"use strict";
// RM-2: structure of the design-fidelity geometry gate. Every known gap pinned in src/frontend/e2e-geometry/known-gaps.json must name a DF id, a pinned (measured) value, a source and an owner-register row that exists in
// docs/INTEGRATION-STATUS.md; the ui-geometry check must be required for the frontend paths and produced by ui-geometry.yml. No pixel baselines are allowed to appear next to the specs.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("node:fs");
const path = require("node:path");
const root = path.resolve(__dirname, "../../..");
const read = f => fs.readFileSync(path.join(root, f), "utf8");
const gaps = JSON.parse(read("src/frontend/e2e-geometry/known-gaps.json"));
const SCREENS = ["journal", "accounts", "commercial", "settings"], VIEWPORTS = ["1920x1080", "1366x768", "960x600"], STATES = ["none", "calc", "combined"], LOCALES = ["ar", "en"];
const METRICS = ["bottom.w", "secondary", "calc.b", "floatAriaDisabled", "content.w", "contentPct", "jrnRowsAboveFooter", "secBottomOverlap", "unroledFields", "jrnGridMinWidth", "jrnWrapScrolls"];

test("the harness covers exactly the screens, viewports and states the gap entries may use", () => {
  const h = read("src/frontend/e2e-geometry/harness.ts");
  assert.deepStrictEqual([...h.matchAll(/^  (\w+): \{ hash:/gm)].map(m => m[1]), SCREENS);
  assert.ok(h.includes('["none", "calc", "combined"]'));
  const registry = read("docs/INTEGRATION-STATUS.md");
  assert.ok(registry.includes(gaps.register), `register row ${gaps.register} is not in docs/INTEGRATION-STATUS.md`);
});

test("every known-gaps.json entry has a DF id, a title, a source, an existing register row and pinned cases", () => {
  assert.ok(Array.isArray(gaps.gaps) && gaps.gaps.length >= 7, "the initial gaps DF-01..DF-06 and the clipping are all listed");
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
  for (const df of ["DF-01", "DF-02", "DF-03", "DF-04", "DF-05", "DF-06"]) assert.ok(gaps.gaps.some(g => g.df === df), `${df} must be pinned while open`);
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
