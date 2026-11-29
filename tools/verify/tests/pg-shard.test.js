"use strict";
// Tests of the registry-driven PostgreSQL sharding tool (B1) and of the ci-guard rule that sanctions exactly one shard-filter form.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const sh = require("../pg-shard.js");
const guard = require("../ci-guard.js");

const real = sh.loadRegistry(path.join(__dirname, "../../../.github/workflows/backend.yml"));
const P = sh.PREFIX;
const small = { AlphaTests: 10, BetaTests: 5, CashAccountTests: 3, CashAccountAccessTests: 2, GammaTests: 1 };
const smallYaml = `jobs:\n  x:\n    steps:\n      - env:\n          R: |\n            EXPECTED = {\n                ${Object.entries(small).map(([k, v]) => `"${k}": ${v}`).join(", ")},\n            }\n        run: true\n`;
const tr = (cls, n, outcome = "Passed") => Array.from({ length: n }, (_, i) => `<UnitTestResult testName="${P}${cls}.M${i}" outcome="${outcome}" />`).join("");
const trx = (...p) => `<TestRun><Results>${p.join("")}</Results></TestRun>`;
const shardTrx = (reg, i, n, extra = "") => trx(...sh.shardClasses(reg, i, n).map(c => tr(c, reg[c])), i === 1 ? tr("SafetyGateTests", 2) : "", extra);

test("partition: every class exactly once for N=1..8, real registry, deterministic, balanced within the largest class", () => {
  const total = Object.values(real).reduce((a, b) => a + b, 0), biggest = Math.max(...Object.values(real));
  for (let n = 1; n <= 8; n++) {
    const a = sh.assign(real, n), flat = a.flat();
    assert.strictEqual(flat.length, Object.keys(real).length); assert.deepStrictEqual([...new Set(flat)].sort(), Object.keys(real).sort());
    assert.deepStrictEqual(sh.assign(real, n), a);
    const loads = a.map(cs => cs.reduce((s, c) => s + real[c], 0));
    assert.ok(Math.max(...loads) - Math.min(...loads) <= biggest, `n=${n} loads ${loads}`); assert.strictEqual(loads.reduce((x, y) => x + y, 0), total);
  }
});
test("partition: adding a class never loses one; invalid shard arguments are refused", () => {
  const more = { ...real, ZzzNewTests: 3 }; assert.ok(sh.assign(more, 4).flat().includes("ZzzNewTests")); assert.strictEqual(sh.assign(more, 4).flat().length, Object.keys(more).length);
  for (const [i, n] of [[0, 4], [5, 4], [1, 0], [1, 33], [1.5, 4], [NaN, 4]]) assert.throws(() => sh.shardClasses(real, i, n));
  assert.throws(() => sh.filterFor({ AlphaTests: 1 }, 2, 2), /no class/);
});
test("filter: class-exact (trailing dot), shard 1 adds SafetyGateTests, no prefix collision, filter selects the same classes as the list", () => {
  const f = sh.filterFor(small, 1, 1).split("|");
  assert.ok(f.includes(`FullyQualifiedName~${P}CashAccountTests.`) && f.includes(`FullyQualifiedName~${P}CashAccountAccessTests.`) && f.includes(`FullyQualifiedName~${P}SafetyGateTests.`));
  assert.ok(f.every(x => x.endsWith(".")));
  const two = [1, 2].map(i => sh.filterFor(small, i, 2)); assert.ok(!two[1].includes("SafetyGateTests"));
  const sel = i => sh.filterFor(real, i, 4).split("|").map(x => x.slice(`FullyQualifiedName~${P}`.length, -1)).filter(c => c !== "SafetyGateTests").sort();
  for (let i = 1; i <= 4; i++) assert.deepStrictEqual(sel(i), sh.shardClasses(real, i, 4));
});
test("check-shard: exact counts pass; a missing, extra, foreign, outside, skipped or failed test fails", () => {
  assert.deepStrictEqual(sh.checkShard(shardTrx(small, 2, 2), small, 2, 2), []);
  assert.deepStrictEqual(sh.checkShard(shardTrx(small, 1, 2), small, 1, 2), []);
  const mine = sh.shardClasses(small, 2, 2)[0], other = sh.shardClasses(small, 1, 2)[0];
  assert.ok(sh.checkShard(trx(...sh.shardClasses(small, 2, 2).map(c => tr(c, c === mine ? small[c] - 1 : small[c]))), small, 2, 2).some(p => /expected/.test(p)));
  assert.ok(sh.checkShard(trx(...sh.shardClasses(small, 2, 2).map(c => tr(c, c === mine ? small[c] + 1 : small[c]))), small, 2, 2).some(p => /expected/.test(p)));
  assert.ok(sh.checkShard(shardTrx(small, 2, 2, tr(other, 1)), small, 2, 2).some(p => /not assigned/.test(p)));
  assert.ok(sh.checkShard(shardTrx(small, 2, 2, `<UnitTestResult testName="Other.Ns.X.M" outcome="Passed" />`), small, 2, 2).some(p => /outside/.test(p)));
  for (const o of ["NotExecuted", "Failed", "Skipped"]) assert.ok(sh.checkShard(trx(...sh.shardClasses(small, 2, 2).map((c, k) => tr(c, small[c], k ? "Passed" : o))), small, 2, 2).some(p => /not Passed/.test(p)));
  assert.ok(sh.checkShard(trx(...sh.shardClasses(small, 1, 2).map(c => tr(c, small[c]))), small, 1, 2).some(p => /SafetyGateTests/.test(p)));   // shard 1 must run the safety gate tests
});

function dirOf(reg, n, { runId = "7", sha = "a".repeat(40), mutate = () => {} } = {}) {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-shard-"));
  for (let i = 1; i <= n; i++) { const t = shardTrx(reg, i, n); fs.writeFileSync(path.join(d, `shard-${i}.trx`), t); fs.writeFileSync(path.join(d, `shard-${i}.json`), JSON.stringify(sh.summarise(t, i, n, runId, sha))); }
  mutate(d); return d;
}
const V = (d, reg = small, n = 2, runId = "7", sha = "a".repeat(40)) => sh.verifyAll(d, reg, n, runId, sha);
test("aggregator: a complete consistent set passes (small and real registry)", () => {
  assert.deepStrictEqual(V(dirOf(small, 2)), []);
  assert.deepStrictEqual(V(dirOf(real, 4), real, 4), []);
});
test("aggregator: a missing shard, missing TRX, wrong shard number, mixed of, other run id or SHA fail", () => {
  assert.ok(V(dirOf(small, 2, { mutate: d => fs.rmSync(path.join(d, "shard-2.json")) })).some(p => /missing/.test(p)));
  assert.ok(V(dirOf(small, 2, { mutate: d => fs.rmSync(path.join(d, "shard-2.trx")) })).some(p => /missing/.test(p)));
  assert.ok(V(dirOf(small, 2, { mutate: d => { const f = path.join(d, "shard-2.json"), j = JSON.parse(fs.readFileSync(f)); j.shard = 1; fs.writeFileSync(f, JSON.stringify(j)); } })).some(p => /summary says/.test(p)));
  assert.ok(V(dirOf(small, 2, { mutate: d => { const f = path.join(d, "shard-2.json"), j = JSON.parse(fs.readFileSync(f)); j.of = 3; fs.writeFileSync(f, JSON.stringify(j)); } })).some(p => /summary says/.test(p)));
  assert.ok(V(dirOf(small, 2), small, 2, "8").some(p => /run id/.test(p)));
  assert.ok(V(dirOf(small, 2), small, 2, "7", "b".repeat(40)).some(p => /SHA/.test(p)));
  assert.ok(V(dirOf(small, 2), small, 3).some(p => /missing/.test(p)));       // N larger than the shards that exist
});
test("aggregator: recomputed from the TRX, a summary that disagrees, a class in two shards, a class in none or a count mismatch fail", () => {
  assert.ok(V(dirOf(small, 2, { mutate: d => { const f = path.join(d, "shard-2.json"), j = JSON.parse(fs.readFileSync(f)); j.classes[Object.keys(j.classes)[0]] += 1; fs.writeFileSync(f, JSON.stringify(j)); } })).some(p => /disagrees/.test(p)));
  const dup = dirOf(small, 2, { mutate: d => { const t = fs.readFileSync(path.join(d, "shard-2.trx"), "utf8") + tr(sh.shardClasses(small, 1, 2)[0], small[sh.shardClasses(small, 1, 2)[0]]); fs.writeFileSync(path.join(d, "shard-2.trx"), t); fs.writeFileSync(path.join(d, "shard-2.json"), JSON.stringify(sh.summarise(t, 2, 2, "7", "a".repeat(40)))); } });
  assert.ok(V(dup).some(p => /executed in shards|not assigned/.test(p)));
  const none = dirOf(small, 2, { mutate: d => { const c = sh.shardClasses(small, 2, 2)[0]; const t = trx(...sh.shardClasses(small, 2, 2).filter(x => x !== c).map(x => tr(x, small[x]))); fs.writeFileSync(path.join(d, "shard-2.trx"), t); fs.writeFileSync(path.join(d, "shard-2.json"), JSON.stringify(sh.summarise(t, 2, 2, "7", "a".repeat(40)))); } });
  const p = V(none); assert.ok(p.some(x => /executed in no shard/.test(x)) && p.some(x => /expected/.test(x)), p.join(" | "));
  assert.ok(V(dirOf(small, 2), { ...small, DeltaTests: 4 }).some(x => /DeltaTests/.test(x)));                  // a registered class that no shard ran
});

const list = (...cls) => "Test run for x.dll\nThe following Tests are available:\n" + cls.flatMap(([c, n, ns = P]) => Array.from({ length: n }, (_, i) => `    ${ns}${c}.Method${i}(a: 1.5)`)).join("\n") + "\n";
test("discovery: passes only when the class set equals the registry plus SafetyGateTests and no class lists more methods than registered", () => {
  const ok = list(...Object.entries(small), ["SafetyGateTests", 3]);
  assert.deepStrictEqual(sh.discover(ok, small), []);
  assert.ok(sh.discover(list(...Object.entries(small), ["SafetyGateTests", 1], ["NewUnregisteredTests", 2]), small).some(p => /not in the registry/.test(p)));
  assert.ok(sh.discover(list(...Object.entries(small), ["SafetyGateTests", 1], ["EvilTests", 1, "Hasm.Other."]), small).some(p => /outside/.test(p)));
  assert.ok(sh.discover(list(...Object.entries(small).filter(([c]) => c !== "GammaTests"), ["SafetyGateTests", 1]), small).some(p => /registered but not discovered/.test(p)));
  assert.ok(sh.discover(list(...Object.entries({ ...small, AlphaTests: 11 }), ["SafetyGateTests", 1]), small).some(p => /AlphaTests: discovered 11 test methods, more than the registry 10/.test(p)));
  assert.ok(sh.discover(list(...Object.entries(small)), small).some(p => /SafetyGateTests: not discovered/.test(p)));
  assert.deepStrictEqual(sh.discover(list(...Object.entries({ ...small, AlphaTests: 7 }), ["SafetyGateTests", 1]), small), []);   // a theory is listed once: fewer than the registry is normal
  assert.ok(sh.discover("", small).length && sh.discover("garbage\n", small).length);
});
test("registry loading fails closed on a duplicate key, an unparseable entry, a missing block and a registered SafetyGateTests", () => {
  const w = t => { const f = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hasm-reg-")), "b.yml"); fs.writeFileSync(f, t); return f; };
  assert.throws(() => sh.loadRegistry(w("nothing\n")), /could not be found/);
  assert.throws(() => sh.loadRegistry(w(smallYaml.replace('"GammaTests": 1', '"GammaTests": 1, "AlphaTests": 2'))), /duplicate/);
  assert.throws(() => sh.loadRegistry(w(smallYaml.replace('"GammaTests": 1', '"GammaTests": one'))), /unparseable/);
  assert.throws(() => sh.loadRegistry(w(smallYaml.replace('"GammaTests": 1', '"SafetyGateTests": 1'))), /SafetyGateTests/);
});
test("CLI: filter prints the same text as the library; a bad argument exits 1", () => {
  const f = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hasm-cli-")), "b.yml"); fs.writeFileSync(f, smallYaml);
  assert.strictEqual(execFileSync("node", [path.join(__dirname, "../pg-shard.js"), "filter", "--shard", "1", "--of", "2", "--registry", f], { encoding: "utf8" }), sh.filterFor(small, 1, 2));
  assert.throws(() => execFileSync("node", [path.join(__dirname, "../pg-shard.js"), "filter", "--shard", "3", "--of", "2", "--registry", f], { stdio: "pipe" }));
});

// ---- ci-guard: exactly one sanctioned form ----
const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const write = (root, f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };
const BASE = `name: Backend
jobs:
  pg-shard:
    runs-on: ubuntu-latest
    steps:
      - run: >
          dotnet test tests/x
          --no-build
          @@FILTER@@
  postgres-integration:
    needs: pg-shard
    steps:
      - run: |
          EXPECTED = {
              "AlphaTests": 10,
          }
`;
const SANCTIONED = '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4)"';
function wfRepo(text, { tool = true, baseText = BASE.replace("@@FILTER@@", "") } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-sg-"));
  git(root, "init", "-q", "-b", "main");
  write(root, ".github/workflows/backend.yml", baseText); write(root, ".github/required-checks.json", JSON.stringify({ checks: [{ name: "postgres-integration", paths: ["**"] }] })); write(root, "tools/verify/ci-guard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base"); git(root, "checkout", "-q", "-b", "pr");
  write(root, ".github/workflows/backend.yml", text); if (tool) write(root, "tools/verify/pg-shard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change"); return root;
}
const run = (r, env = { CI_CHANGE_APPROVED: "1" }) => guard.run(r, "main", env);
test("guard: the sanctioned shard filter in backend.yml passes (with the tool present and the aggregator depending on pg-shard)", () => {
  const f = run(wfRepo(BASE.replace("@@FILTER@@", SANCTIONED))); assert.deepStrictEqual(f.filter(x => /backend\.yml/.test(x)), [], f.join("\n"));
});
test("guard: a plain --filter, a modified selection command or a changed argument list still fails", () => {
  for (const bad of ['--filter "Category=Fast"', '--filter "$(node tools/verify/pg-shard.js filter --shard 1 --of 4)"', '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4 | head -1)"',
    '--filter "$(node tools/verify/pg-shard.js classes --shard ${{ matrix.shard }} --of 4)"', '--filter "$(node tools/verify/other.js filter --shard ${{ matrix.shard }} --of 4)"', '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4) && Category=Fast"',
    "--filter 'FullyQualifiedName~A'", `${SANCTIONED} --filter Category=Fast`, `${SANCTIONED} ${SANCTIONED.replace("--of 4", "--of 4; true")}`]) {
    const f = run(wfRepo(BASE.replace("@@FILTER@@", bad))); assert.ok(f.some(x => /added dotnet test with --filter/.test(x)), `${bad}: ${f.join(" | ")}`);
  }
});
test("guard: the sanctioned form is accepted only in backend.yml, and not when the tool or the aggregator dependency is missing", () => {
  const other = wfRepo(BASE.replace("@@FILTER@@", ""), { baseText: BASE.replace("@@FILTER@@", "") });
  write(other, ".github/workflows/frontend.yml", BASE.replace("@@FILTER@@", SANCTIONED)); git(other, "add", "-A"); git(other, "commit", "-q", "-m", "fe");
  assert.ok(run(other).some(x => /frontend\.yml: added dotnet test with --filter/.test(x)));
  assert.ok(run(wfRepo(BASE.replace("@@FILTER@@", SANCTIONED), { tool: false })).some(x => /pg-shard\.js does not exist/.test(x)));
  assert.ok(run(wfRepo(BASE.replace("@@FILTER@@", SANCTIONED).replace("    needs: pg-shard\n", ""))).some(x => /does not depend on pg-shard/.test(x)));
  assert.ok(run(wfRepo(BASE.replace("@@FILTER@@", SANCTIONED).replace("needs: pg-shard", "needs: backend-build"))).some(x => /does not depend on pg-shard/.test(x)));
});
test("guard: sanctioning does not relax the other weakeners, the registry or the protected-file rule", () => {
  const w = t => run(wfRepo(t));
  assert.ok(w(BASE.replace("@@FILTER@@", SANCTIONED + " || true")).some(x => /ignores failure/.test(x)));
  assert.ok(w(BASE.replace("@@FILTER@@", SANCTIONED).replace("    runs-on: ubuntu-latest\n    steps:\n      - run: >", "    runs-on: ubuntu-latest\n    continue-on-error: true\n    steps:\n      - run: >")).some(x => /continue-on-error/.test(x)));
  assert.ok(w(BASE.replace("@@FILTER@@", SANCTIONED).replace('"AlphaTests": 10', '"AlphaTests": 9')).some(x => /lowered/.test(x)));
  assert.ok(run(wfRepo(BASE.replace("@@FILTER@@", SANCTIONED)), {}).some(x => /protected verification files changed without the owner approval flag/.test(x)));   // pg-shard.js lives in tools/verify (protected)
});
