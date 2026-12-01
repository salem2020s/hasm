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
  for (let i = 1; i <= n; i++) { const t = shardTrx(reg, i, n); fs.writeFileSync(path.join(d, `shard-${i}.trx`), t); fs.writeFileSync(path.join(d, `shard-${i}.json`), JSON.stringify(sh.summarise(t, i, n, runId, sha, "1"))); }
  mutate(d); return d;
}
const V = (d, reg = small, n = 2, runId = "7", sha = "a".repeat(40), attempt = "1") => sh.verifyAll(d, reg, n, runId, sha, attempt);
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
  assert.ok(V(dirOf(small, 2), small, 2, "7", "a".repeat(40), "2").some(p => /attempt/.test(p)));            // a re-run attempt never reuses another attempt's results
  assert.ok(V(dirOf(small, 2), small, 3).some(p => /missing/.test(p)));       // N larger than the shards that exist
});
test("aggregator: recomputed from the TRX, a summary that disagrees, a class in two shards, a class in none or a count mismatch fail", () => {
  assert.ok(V(dirOf(small, 2, { mutate: d => { const f = path.join(d, "shard-2.json"), j = JSON.parse(fs.readFileSync(f)); j.classes[Object.keys(j.classes)[0]] += 1; fs.writeFileSync(f, JSON.stringify(j)); } })).some(p => /disagrees/.test(p)));
  const dup = dirOf(small, 2, { mutate: d => { const t = fs.readFileSync(path.join(d, "shard-2.trx"), "utf8") + tr(sh.shardClasses(small, 1, 2)[0], small[sh.shardClasses(small, 1, 2)[0]]); fs.writeFileSync(path.join(d, "shard-2.trx"), t); fs.writeFileSync(path.join(d, "shard-2.json"), JSON.stringify(sh.summarise(t, 2, 2, "7", "a".repeat(40), "1"))); } });
  assert.ok(V(dup).some(p => /executed in shards 1 and 2/.test(p)));
  const none = dirOf(small, 2, { mutate: d => { const c = sh.shardClasses(small, 2, 2)[0]; const t = trx(...sh.shardClasses(small, 2, 2).filter(x => x !== c).map(x => tr(x, small[x]))); fs.writeFileSync(path.join(d, "shard-2.trx"), t); fs.writeFileSync(path.join(d, "shard-2.json"), JSON.stringify(sh.summarise(t, 2, 2, "7", "a".repeat(40), "1"))); } });
  const p = V(none); assert.ok(p.some(x => /executed in no shard/.test(x)) && p.some(x => /expected/.test(x)) && p.some(x => /total executed/.test(x)), p.join(" | "));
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
  // --registry is refused when GITHUB_ACTIONS=true (that is the rule under test elsewhere), so the child process must not inherit it from the hosted runner.
  const env = { ...process.env }; delete env.GITHUB_ACTIONS;
  assert.strictEqual(execFileSync("node", [path.join(__dirname, "../pg-shard.js"), "filter", "--shard", "1", "--of", "2", "--registry", f], { encoding: "utf8", env }), (() => { sh.setWeights(sh.loadWeights(sh.WEIGHTS_FILE)); try { return sh.filterFor(small, 1, 2); } finally { sh.setWeights({}); } })());   // the CLI always applies the committed weights
  assert.throws(() => execFileSync("node", [path.join(__dirname, "../pg-shard.js"), "filter", "--shard", "3", "--of", "2", "--registry", f], { stdio: "pipe", env }));
  assert.throws(() => execFileSync("node", [path.join(__dirname, "../pg-shard.js"), "filter", "--shard", "1", "--of", "2", "--registry", f], { stdio: "pipe", env: { ...env, GITHUB_ACTIONS: "true" } }), /./);   // refused in CI
});

test("verify refuses missing or malformed run id, SHA and attempt (the binding cannot be disabled by omission)", () => {
  const d = dirOf(small, 2);
  for (const [r, h, at] of [[null, "a".repeat(40), "1"], ["7", null, "1"], ["7", "a".repeat(40), null], ["x", "a".repeat(40), "1"], ["7", "abc", "1"], ["7", "A".repeat(40), "1"], ["7", "a".repeat(40), "0x"]])
    assert.ok(sh.verifyAll(d, small, 2, r, h, at).some(p => /requires a numeric/.test(p)), JSON.stringify([r, h, at]));
});
test("CLI arguments are strict: repeated, unknown, missing, positional and non-numeric options, --registry in CI", () => {
  const ok = ["--shard", "1", "--of", "4"];
  assert.deepStrictEqual(sh.parseArgs("filter", ok), { "--shard": "1", "--of": "4" });
  const bad = [["filter", [...ok, "--of", "32"]], ["filter", ["--of", "32", "--of", "4", "--shard", "1"]], ["filter", [...ok, "--registry", "evil.yml"], { GITHUB_ACTIONS: "true" }], ["filter", [...ok, "--other", "x"]], ["filter", ["--shard", "1"]],
    ["filter", ["--shard", "1 --of 32", "--of", "4"]], ["filter", ["--shard", "0", "--of", "4"]], ["filter", ["--shard", "1", "--of", "4", "extra"]], ["filter", ["--shard", "1", "--of"]], ["bogus", []], ["discover", ["--list", "x", "--of", "4"]],
    ["verify", ["--dir", "d", "--of", "4", "--run-id", "7", "--attempt", "1", "--sha", "abc"]]];
  for (const [c, a, env] of bad) assert.throws(() => sh.parseArgs(c, a, env || {}), Error, `${c} ${a.join(" ")}`);
  assert.deepStrictEqual(sh.parseArgs("filter", [...ok, "--registry", "f.yml"], {}), { "--shard": "1", "--of": "4", "--registry": "f.yml" });   // allowed outside CI (tests, local use)
});

// ---- ci-guard: exactly one sanctioned form inside a strictly structured shard/aggregator pair ----
const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const write = (root, f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };
const SANCTIONED = '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4)"';
const OLD = `name: Backend
jobs:
  postgres-integration:
    steps:
      - run: |
          EXPECTED = {
              "AlphaTests": 10,
          }
`;
const CS = '--shard ${{ matrix.shard }} --of 4 --trx "$RUNNER_TEMP/trx/p.trx" --out s.json --run-id ${{ github.run_id }} --attempt ${{ github.run_attempt }} --sha ${{ github.sha }}';
const VS = 'verify --dir d --of 4 --run-id ${{ github.run_id }} --attempt ${{ github.run_attempt }} --sha ${{ github.sha }}';
const RES = 'test "${{ needs.pg-shard.result }}" = "success"';
const GOOD = `name: Backend
jobs:
  pg-shard:
    if: \${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}
    strategy:
      fail-fast: false
      matrix:
        shard: [1, 2, 3, 4]
    steps:
      - run: node tools/verify/pg-shard.js filter --shard \${{ matrix.shard }} --of 4 > /dev/null
      - run: >
          dotnet test tests/x
          --no-build
          ${SANCTIONED}
      - run: node tools/verify/pg-shard.js check-shard ${CS}
  postgres-integration:
    needs: pg-shard
    if: \${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}
    steps:
      - run: ${RES}
      - run: node tools/verify/pg-shard.js ${VS}
      - run: node tools/verify/pg-shard.js discover --list l.txt
      - env:
          R: |
            EXPECTED = {
                "AlphaTests": 10,
            }
        run: "true"
`;
function wfRepo(text, { tool = true, baseText = OLD } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-sg-"));
  git(root, "init", "-q", "-b", "main");
  write(root, ".github/workflows/backend.yml", baseText); write(root, ".github/required-checks.json", JSON.stringify({ checks: [{ name: "postgres-integration", paths: ["**"] }] })); write(root, "tools/verify/ci-guard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base"); git(root, "checkout", "-q", "-b", "pr");
  write(root, ".github/workflows/backend.yml", text); if (tool) write(root, "tools/verify/pg-shard.js", "//\n");
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change"); return root;
}
const run = (r, env = { CI_CHANGE_APPROVED: "1" }) => guard.run(r, "main", env);
const hits = (text, re, opts) => run(wfRepo(text, opts)).filter(x => re.test(x));
const mut = (from, to) => { assert.ok(GOOD.includes(from), from); return GOOD.replace(from, to); };

test("guard: the sanctioned form inside the complete structure passes", () => {
  const f = run(wfRepo(GOOD)); assert.deepStrictEqual(f.filter(x => /backend\.yml/.test(x)), [], f.join("\n"));
});
test("guard: a plain --filter and every modified selection command still fail", () => {
  for (const bad of ['--filter "Category=Fast"', '--filter "$(node tools/verify/pg-shard.js filter --shard 1 --of 4)"', '--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4 | head -1)"',
    '--filter "$(node tools/verify/pg-shard.js classes --shard ${{ matrix.shard }} --of 4)"', '--filter "$(node tools/verify/other.js filter --shard ${{ matrix.shard }} --of 4)"', "--filter 'FullyQualifiedName~A'",
    `${SANCTIONED}"&FullyQualifiedName~Nope"`,                    // glued text after the closing quote
    `${SANCTIONED}$EXTRA`,                                        // glued shell variable
    `${SANCTIONED}x`, `x${SANCTIONED}`, `${SANCTIONED} --filter Category=Fast`, `${SANCTIONED} ${SANCTIONED}`,
    "-p:VSTestTestCaseFilter=Category=Fast", "--settings ci.runsettings"]) {
    const f = run(wfRepo(GOOD.replace(SANCTIONED, bad))); assert.ok(f.some(x => /added (dotnet test with --filter|a test case filter|dotnet test with a settings)|exactly one sanctioned/.test(x)), `${bad}: ${f.join(" | ")}`);
  }
});
test("guard: a dotnet test continued over many lines before --filter, or far away, is still caught", () => {
  const far = "dotnet test tests/x\n" + "          --no-build\n".repeat(60) + "          --filter Category=Fast";
  assert.ok(run(wfRepo(OLD.replace("      - run: |", `      - run: >\n          ${far}\n      - run: |`))).some(x => /added dotnet test with --filter/.test(x)));
});
test("guard: matrix tampering is refused (embedded --of, embedded --registry, [1] with --of 4, gaps, include, extra keys, non-literal)", () => {
  for (const m of ['["1 --of 32", 2, 3, 4]', '["1 --registry evil.yml", 2, 3, 4]', "[1]", "[1, 2, 3]", "[1, 2, 3, 4, 5]", "[2, 1, 3, 4]", "[1, 2, 3, 3]", "${{ fromJSON(vars.SHARDS) }}", "[1, 2, 3, 4, 4]"])
    assert.ok(hits(mut("shard: [1, 2, 3, 4]", `shard: ${m}`), /matrix must be exactly/).length, m);
  assert.ok(hits(mut("        shard: [1, 2, 3, 4]\n", "        shard: [1, 2, 3, 4]\n        include:\n          - shard: 9\n"), /matrix must be exactly|include or exclude/).length);
  assert.ok(hits(mut("        shard: [1, 2, 3, 4]\n", "        shard: [1, 2, 3, 4]\n        extra: [a]\n"), /matrix must be exactly/).length);
  assert.ok(hits(GOOD.replace("      fail-fast: false\n      matrix:\n        shard: [1, 2, 3, 4]\n", "      fail-fast: false\n"), /no literal matrix/).length);
});
const VSLINE = `      - run: node tools/verify/pg-shard.js ${VS}\n`, DISCLINE = "      - run: node tools/verify/pg-shard.js discover --list l.txt\n", RESLINE = `      - run: ${RES}\n`, CSLINE = `      - run: node tools/verify/pg-shard.js check-shard ${CS}\n`;
test("guard: --of must equal the matrix length everywhere (filter, check-shard, verify)", () => {
  assert.ok(hits(GOOD.replace('--of 4)"', '--of 3)"'), /matrix must be exactly/).length);
  assert.ok(hits(mut(CSLINE, CSLINE.replace("--of 4", "--of 3")), /"check-shard" must have exactly the canonical/).length);
  assert.ok(hits(mut(VSLINE, VSLINE.replace("--of 4", "--of 3")), /"pg-shard\.js verify" must have exactly the canonical/).length);
});
test("guard: every gate must be its own canonical single-line step (reviewer variants of M3)", () => {
  const V = "node tools/verify/pg-shard.js " + VS;
  const cases = [
    [VSLINE, `      - run: ${V} | tee v.log\n`, /pg-shard\.js verify" must have exactly/],
    [VSLINE, `      - run: echo "${V}"\n`, /pg-shard\.js verify" must have exactly/],
    [VSLINE, `      - run: |\n          set +e\n          ${V}\n          exit 0\n`, /must have exactly|set \+e|exit 0/],
    [VSLINE, `      - run: test -f nope && ${V}\n`, /pg-shard\.js verify" must have exactly/],
    [VSLINE, `      - run: |\n          if false; then ${V}; fi\n`, /must have exactly/],
    [VSLINE, `      - shell: bash {0}\n        run: ${V}\n`, /shell: key/],
    [VSLINE, `      - run: ${V.replace("--of 4", "--of 3")}; echo --of 4\n`, /must have exactly/],
    [VSLINE, `      - run: ${V.replace("--of 4", "--of 4; echo ok")}\n`, /must have exactly/],
    [RESLINE, "      - run: echo needs.pg-shard.result == success\n", /needs\.pg-shard\.result" must have exactly/],
    [RESLINE, `      - run: ${RES} || true\n`, /needs\.pg-shard\.result" must have exactly/],
    [RESLINE, "", /gate step "needs\.pg-shard\.result" is missing/],
    [VSLINE, "", /gate step "pg-shard\.js verify" is missing/],
    [DISCLINE, "      - run: echo discover\n", /must have exactly|is missing/],
    [DISCLINE, "", /gate step "pg-shard\.js discover" is missing/],
    [DISCLINE, DISCLINE + DISCLINE, /more than one step/],
    [VSLINE, `      - env:\n          GITHUB_ACTIONS: 'false'\n          ARGS: --registry evil.yml\n        run: ${V}\n`, /GITHUB_ACTIONS|--registry|may only have/],
    [VSLINE, `      - name: v\n        if: always()\n        run: ${V}\n`, /step-level if|may only have/],
    [VSLINE, `      - name: v\n        continue-on-error: true\n        run: ${V}\n`, /continue-on-error|may only have/],
    [VSLINE, `      - run: ${V}\n      - run: sed -i s/x/y/ tools/verify/pg-shard.js\n`, /not a gate step/],
    [VSLINE, `      - run: ${V.replace("--run-id ${{ github.run_id }}", "--run-id 1")}\n`, /must have exactly/],
    [VSLINE, `      - run: ${V.replace("--sha ${{ github.sha }}", "--sha $SHA")}\n`, /must have exactly/],
  ];
  for (const [from, to, re] of cases) assert.ok(hits(mut(from, to), re).length, `${to.slice(0, 90)} => ${run(wfRepo(mut(from, to))).join(" | ").slice(0, 300)}`);
});
test("guard: set +e, GITHUB_ACTIONS and exit 0 are refused in the shard and aggregator jobs even outside the gate steps", () => {
  assert.ok(hits(mut(DISCLINE, DISCLINE + "      - run: set +e\n"), /set \+e is not allowed/).length);
  assert.ok(hits(mut(DISCLINE, DISCLINE + "      - env:\n          GITHUB_ACTIONS: 'false'\n        run: echo hi\n"), /GITHUB_ACTIONS is not allowed/).length);
  assert.ok(hits(mut(DISCLINE, DISCLINE + "      - run: exit 0\n"), /exit 0 is not allowed/).length);
});
test("guard: the shard job gate (check-shard) must be canonical and unmodified (pipe, echo, wrong N, extra keys)", () => {
  for (const to of [`      - run: node tools/verify/pg-shard.js check-shard ${CS} | tee c.log\n`, `      - run: echo "node tools/verify/pg-shard.js check-shard ${CS}"\n`, "      - run: echo check-shard\n", `      - run: node tools/verify/pg-shard.js check-shard ${CS} || echo x\n`, `      - run: node tools/verify/pg-shard.js check-shard ${CS.replace("${{ matrix.shard }}", "1")}\n`])
    assert.ok(hits(mut(CSLINE, to), /check-shard" must have exactly|"check-shard" is missing|gate "check-shard"/).length, to);
  assert.ok(hits(mut(CSLINE, ""), /"check-shard" is missing/).length);
});
test("guard: the aggregator must need exactly pg-shard (exact ids)", () => {
  for (const n of ["needs: pg-shard-dummy", "needs: [pg-shard-dummy]", "needs: [pg-shard, other]", "needs: [pg-shard-x, pg-shard]", "needs: other"])
    assert.ok(hits(mut("    needs: pg-shard\n", `    ${n}\n`), /must need exactly pg-shard/).length, n);
  assert.ok(hits(mut("    needs: pg-shard\n", "    needs:\n      - pg-shard\n      - pg-shard-dummy\n"), /must need exactly pg-shard/).length);
  assert.ok(hits(mut("    needs: pg-shard\n", ""), /must need exactly pg-shard/).length);
  assert.deepStrictEqual(hits(mut("    needs: pg-shard\n", "    needs: [pg-shard]\n"), /must need|exactly|canonical/), []);
});
test("guard: the aggregator may not use || (rule verified alone), continue-on-error, a changed job-level if", () => {
  const extra = "      - run: echo cleanup || echo ignored\n";                         // not in WEAKENERS (only || true, || exit 0, || :): only the aggregator rule can catch it
  const f = run(wfRepo(mut(DISCLINE, DISCLINE + extra)));
  assert.deepStrictEqual(f.filter(x => /backend\.yml/.test(x)), [`.github/workflows/backend.yml: job postgres-integration must not use ||`]);
  assert.ok(hits(mut("    if: ${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}", "    if: ${{ github.event_name == 'push' }}"), /job-level if must be exactly/).length);
  assert.ok(hits(mut("    if: ${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}\n", ""), /job-level if must be exactly/).length);
  assert.ok(hits(mut("    if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}\n    strategy", "    if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}\n    continue-on-error: true\n    strategy"), /continue-on-error/).length);
  assert.ok(hits(mut("    if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}\n    strategy", "    if: ${{ always() }}\n    strategy"), /job-level if must be exactly/).length);
});
test("guard: test case filters are weakeners (rule verified alone): VSTestTestCaseFilter, RunConfiguration.TestCaseFilter", () => {
  for (const bad of ["-p:VSTestTestCaseFilter=Category=Fast", "-- RunConfiguration.TestCaseFilter=Category=Fast"]) {
    const f = run(wfRepo(GOOD.replace("          --no-build\n", `          --no-build ${bad}\n`))).filter(x => /backend\.yml/.test(x));
    assert.deepStrictEqual(f, [".github/workflows/backend.yml: added a test case filter property or runsettings key (VSTestTestCaseFilter, RunConfiguration.TestCaseFilter)"], bad);
  }
});
test("guard: the sanctioned form only inside job pg-shard (not in another job, not in the aggregator, not twice, not in other workflows); the tool must exist", () => {
  assert.ok(hits(GOOD.replace("  postgres-integration:\n    needs: pg-shard\n", `  other:\n    steps:\n      - run: dotnet test tests/x ${SANCTIONED}\n  postgres-integration:\n    needs: pg-shard\n`), /exactly one sanctioned|only inside job pg-shard/).length);
  assert.ok(hits(mut(DISCLINE, `      - run: dotnet test tests/y ${SANCTIONED}\n` + DISCLINE), /exactly one sanctioned/).length);
  const other = wfRepo(GOOD); write(other, ".github/workflows/frontend.yml", GOOD); git(other, "add", "-A"); git(other, "commit", "-q", "-m", "fe");
  assert.ok(run(other).some(x => /frontend\.yml: added dotnet test with --filter/.test(x)));
  assert.ok(hits(GOOD.replace("  pg-shard:\n", "  pg-shard-dummy:\n"), /job pg-shard is missing|must/).length);
  assert.ok(run(wfRepo(GOOD, { tool: false })).some(x => /pg-shard\.js does not exist/.test(x)));
});
test("guard: sanctioning does not relax the other weakeners, the registry or the protected-file rule", () => {
  const w = t => run(wfRepo(t));
  assert.ok(w(GOOD.replace(SANCTIONED, SANCTIONED + " || true")).some(x => /ignores failure/.test(x)));
  assert.ok(w(GOOD.replace('"AlphaTests": 10', '"AlphaTests": 9')).some(x => /lowered/.test(x)));
  assert.ok(run(wfRepo(GOOD), {}).some(x => /protected verification files changed without the owner approval flag/.test(x)));
});
test("guard: a workflow that does not use pg-shard at all is not subject to the structure rule", () => {
  assert.deepStrictEqual(run(wfRepo(OLD)).filter(x => /backend\.yml/.test(x)), []);
});

const b2Dirs = [];
const tmpDirB2 = prefix => { const d = fs.mkdtempSync(path.join(os.tmpdir(), prefix)); b2Dirs.push(d); return d; };
test.after(() => { for (const d of b2Dirs.splice(0)) fs.rmSync(d, { recursive: true, force: true }); });
// ---- H-1 (summary directory), measured weights (D-315) and the empty-filter gate ----
test("check-shard creates the summary directory (the first hosted run failed with ENOENT after green tests)", () => {
  const d = tmpDirB2("hasm-cs-"); const reg = path.join(d, "b.yml"); fs.writeFileSync(reg, 'EXPECTED = {\n    "AlphaTests": 1,\n}\n');
  const trx = path.join(d, "r.trx");
  fs.writeFileSync(trx, '<TestRun><Results><UnitTestResult testName="Hasm.Database.IntegrationTests.AlphaTests.A" outcome="Passed"/><UnitTestResult testName="Hasm.Database.IntegrationTests.SafetyGateTests.S" outcome="Passed"/></Results></TestRun>');
  const out = path.join(d, "not", "yet", "there", "summary.json");
  execFileSync(process.execPath, [path.join(__dirname, "..", "pg-shard.js"), "check-shard", "--shard", "1", "--of", "1", "--trx", trx, "--out", out, "--run-id", "1", "--attempt", "1", "--sha", "a".repeat(40), "--registry", reg], { env: { PATH: process.env.PATH } });
  assert.strictEqual(JSON.parse(fs.readFileSync(out, "utf8")).shard, 1);
});
test("weights: every class stays in exactly one shard; measured weights balance far better than counts; unknown classes get a conservative default", () => {
  const reg = { A: 100, B: 100, C: 100, D: 100, E: 5, F: 5 };
  const w = { A: 400, B: 10, C: 10, D: 10, E: 1, F: 1 };      // A is 40 times slower per test than B to D
  try {
    sh.setWeights({});
    const byCount = sh.assign(reg, 2);
    sh.setWeights(w);
    const by = sh.assign(reg, 2); const all = by.flat().sort();
    assert.deepStrictEqual(all, Object.keys(reg).sort());                                  // partition: each class exactly once
    const load = s => s.reduce((a, c) => a + w[c], 0);
    assert.ok(Math.max(...by.map(load)) <= Math.max(...byCount.map(load)));              // never worse than count-based
    assert.deepStrictEqual(sh.assign(reg, 2), by);                                        // deterministic
    // a new class without a weight: default = count x the 75th percentile of measured seconds per test, never zero
    const def = sh.weightsFor({ ...reg, NewTests: 50 }, w);
    assert.ok(def.NewTests > 0 && def.A === 400 && Math.abs(def.NewTests - 50 * 0.2) < 1e-9);
    const withNew = sh.assign({ ...reg, NewTests: 50 }, 3).flat().sort();
    assert.deepStrictEqual(withNew, [...Object.keys(reg), "NewTests"].sort());
  } finally { sh.setWeights({}); }
});
test("weights file: the committed table is valid, positive and only names registered classes or none", () => {
  const w = sh.loadWeights(sh.WEIGHTS_FILE);
  assert.ok(Object.keys(w).length > 100);
  const stale = Object.keys(w).filter(c => !(c in real));
  assert.deepStrictEqual(stale, [], "weights of classes that no longer exist");
  const d = tmpDirB2("hasm-w-"); const f = path.join(d, "w.json");
  for (const bad of ['{"seconds":{"A":0}}', '{"seconds":{"A":-1}}', '{"seconds":{"A":"1"}}', '{"seconds":{"A B":1}}', '{"seconds":[]}', "{}"]) { fs.writeFileSync(f, bad); assert.throws(() => sh.loadWeights(f), Error, bad); }
});
test("the committed weights keep the real registry within 1.3x of the ideal four-way split and every class in exactly one shard", () => {
  try {
    sh.setWeights(sh.loadWeights(sh.WEIGHTS_FILE));
    const parts = sh.assign(real, 4); const w = sh.weightsFor(real);
    assert.deepStrictEqual(parts.flat().sort(), Object.keys(real).sort());
    const loads = parts.map(s => s.reduce((a, c) => a + w[c], 0));
    assert.ok(Math.max(...loads) / Math.min(...loads) <= 1.3, JSON.stringify(loads));
  } finally { sh.setWeights({}); }
});
test("guard: the empty-filter gate is mandatory, canonical and unmodified", () => {
  const line = GOOD.split("\n").find(l => /filter --shard .* > \/dev\/null/.test(l)) + "\n";
  assert.ok(line.length > 20);
  assert.ok(hits(mut(line, ""), /gate step "> \/dev\/null" is missing/).length);
  for (const to of [line.replace("> /dev/null", "> /dev/null || true"), line.replace("--of 4", "--of 3"), line.replace("filter", "classes"), "      - run: echo '> /dev/null'\n"])
    assert.ok(hits(mut(line, to), /must have exactly the canonical|is missing|matrix must be/).length, to);
});
