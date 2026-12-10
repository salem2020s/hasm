"use strict";
// R-REG (owner decision DP-02): classification of routine registry bookkeeping edits of backend.yml. The classification never adds a finding; it documents which edits are routine.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const guard = require("../ci-guard.js");

const dirs = [];
test.after(() => { for (const d of dirs) fs.rmSync(d, { recursive: true, force: true }); });
const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const WF = ".github/workflows/backend.yml";
const BACKEND = `name: Backend
jobs:
  backend-build-test:
    runs-on: ubuntu-latest
    steps:
      - run: dotnet test
  postgres-integration:
    runs-on: ubuntu-latest
    steps:
      - if: \${{ steps.reuse.outputs.reuse != 'true' }}
        name: Registry of the expected PostgreSQL test counts (15 tests, checked per class by the gates above)
        # note about the registry
        env:
          EXPECTED_REGISTRY: |
            EXPECTED = {
                "AlphaTests": 10, "BetaTests": 5,
                # a comment
            }
`;
/** Creates a repo whose base has BACKEND and whose head has edit(BACKEND); returns the root. */
function repoWith(edit, baseText = BACKEND) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-rreg-")); dirs.push(root);
  git(root, "init", "-q", "-b", "main");
  fs.mkdirSync(path.join(root, ".github/workflows"), { recursive: true });
  fs.writeFileSync(path.join(root, WF), baseText);
  fs.writeFileSync(path.join(root, ".github/required-checks.json"), JSON.stringify({ checks: [{ name: "backend-build-test", paths: ["**"] }] }));
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base");
  git(root, "checkout", "-q", "-b", "pr");
  fs.writeFileSync(path.join(root, WF), edit(baseText));
  git(root, "add", "-A"); git(root, "commit", "-q", "--allow-empty", "-m", "change");
  return root;
}
const addClass = t => t.replace('"BetaTests": 5,', '"BetaTests": 5, "GammaTests": 3,').replace("(15 tests", "(18 tests");

test("a registry-only edit (new class, raised count, header) is classified as bookkeeping and reported", () => {
  const root = repoWith(t => addClass(t).replace('"AlphaTests": 10', '"AlphaTests": 12').replace("(18 tests", "(20 tests"));
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, true, r.reasons.join(";"));
  assert.deepStrictEqual(r.classesAdded, ["GammaTests"]); assert.deepStrictEqual(r.countsRaised, ["AlphaTests"]);
  assert.strictEqual(r.headerFrom, 15); assert.strictEqual(r.headerTo, 20);
  assert.match(r.summary, /1 classes added, 1 counts raised, header 15->20.*NOT checked by ci-guard/);
  assert.deepStrictEqual(guard.run(root, "main", {}), []);   // today's behaviour: no finding and no flag needed
});
test("an ADDED comment line next to an added class is accepted; a comment-only, re-worded or removed comment is not", () => {
  const withNote = repoWith(t => addClass(t).replace("                # a comment", "                # a comment\n                # GammaTests: new class"));
  assert.strictEqual(guard.registryBookkeeping(withNote, "main").bookkeeping, true);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => t.replace("# a comment", "# a different comment")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace("                # a comment\n", "")), "main").bookkeeping, false);
});
test("reordered entries, a changed carrier text and non-ASCII characters are not bookkeeping", () => {
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace('"AlphaTests": 10, "BetaTests": 5,', '"BetaTests": 5, "AlphaTests": 10,')), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace("checked per class by the gates above", "checked per class")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace("# a comment", "# a\u00a0comment")), "main").bookkeeping, false);
});
test("the CLI prints the classification only when the guard has no findings, and the line says discovery is NOT checked", () => {
  const ok = repoWith(addClass);
  const out = execFileSync("node", [path.join(__dirname, "../ci-guard.js"), "--base", "main", "--root", ok], { encoding: "utf8" });
  assert.match(out, /registry bookkeeping edit: 1 classes added.*NOT checked by ci-guard.*Backend workflow/);
  const bad = repoWith(t => addClass(t).replace("# a comment", "# a\u00a0comment"));
  const r = require("child_process").spawnSync("node", [path.join(__dirname, "../ci-guard.js"), "--base", "main", "--root", bad], { encoding: "utf8" });
  assert.doesNotMatch(r.stdout, /registry bookkeeping edit/);
});
test("a synthetic bookkeeping edit of a copy of the REAL backend.yml is classified", () => {
  const real = fs.readFileSync(path.join(__dirname, "../../../", WF), "utf8");
  const n = Number(/\((\d+) tests, checked per class/.exec(real)[1]);
  const root = repoWith(t => t, real);
  const first = /^( +EXPECTED = \{\n)( +)("[A-Za-z0-9_]+": )(\d+)/m.exec(real);
  const edited = real.replace(first[0], `${first[1]}${first[2]}"SyntheticBookkeepingTests": 2,\n${first[2]}${first[3]}${Number(first[4]) + 1}`).replace(`(${n} tests`, `(${n + 3} tests`);
  fs.writeFileSync(path.join(root, WF), edited);
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, true, r.reasons.join(";"));
  assert.deepStrictEqual(r.classesAdded, ["SyntheticBookkeepingTests"]); assert.strictEqual(r.countsRaised.length, 1);
  assert.strictEqual(r.headerFrom, n); assert.strictEqual(r.headerTo, n + 3);
});
test("an added class with a header that differs from the registry sum is not bookkeeping", () => {
  const root = repoWith(t => t.replace('"BetaTests": 5,', '"BetaTests": 5, "GammaTests": 3,'));
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, false); assert.match(r.reasons[0], /carrier title says 15, the registry totals 18/);
});
test("a hunk outside the registry (even next to a valid registry edit) is not bookkeeping, and gets no new finding", () => {
  const root = repoWith(t => addClass(t).replace("dotnet test", "dotnet test --verbosity minimal"));
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, false); assert.match(r.reasons[0], /outside the registry block/);
  assert.deepStrictEqual(guard.run(root, "main", {}), []);   // option (ii): no new restriction on other edits
});
test("a registry-looking line placed outside the registry block is not bookkeeping", () => {
  const root = repoWith(t => t.replace("      - run: dotnet test\n", '      - run: dotnet test\n              "Fake": 1,\n'));
  assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, false);
});
test("a whole-file line-ending rewrite is not bookkeeping", () => {
  const root = repoWith(t => addClass(t).replace(/\n/g, "\r\n"));
  assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, false);
});
test("a lowered count and a removed class are not bookkeeping and still fail through the existing rule", () => {
  const lowered = repoWith(t => t.replace('"AlphaTests": 10', '"AlphaTests": 9').replace("(15 tests", "(14 tests"));
  assert.strictEqual(guard.registryBookkeeping(lowered, "main").bookkeeping, false);
  assert.ok(guard.run(lowered, "main", {}).some(f => /was lowered from 10 to 9/.test(f)));
  const removed = repoWith(t => t.replace('"BetaTests": 5,', "").replace("(15 tests", "(10 tests"));
  assert.strictEqual(guard.registryBookkeeping(removed, "main").bookkeeping, false);
  assert.ok(guard.run(removed, "main", {}).some(f => /BetaTests.*was removed/.test(f)));
});
test("an unrelated edit outside the registry is not bookkeeping", () => {
  const root = repoWith(t => t + "# trailing note\n");
  assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, false);
});
test("with the owner flag set a registry edit still passes (label path unchanged)", () => {
  const root = repoWith(addClass);
  assert.deepStrictEqual(guard.run(root, "main", { CI_CHANGE_APPROVED: "1" }), []);
});

// ---- adversarial cases (final-head review preparation, D-543) ----
const G = '"GammaTests": 3,';
test("adversarial: a duplicate key (new class repeating an existing one, or repeated on a new line) is not bookkeeping and is a finding", () => {
  for (const edit of [t => t.replace('"BetaTests": 5,', '"BetaTests": 5, "AlphaTests": 3,').replace("(15 tests", "(18 tests"), t => t.replace('"BetaTests": 5,', '"BetaTests": 5,\n                "BetaTests": 3,').replace("(15 tests", "(18 tests")]) {
    const root = repoWith(edit);
    assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, false);
    assert.ok(guard.run(root, "main", {}).length > 0);
  }
});
test("adversarial: a class added with count 0 is not bookkeeping", () => {
  const root = repoWith(t => t.replace('"BetaTests": 5,', '"BetaTests": 5, "GammaTests": 0,'));
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, false); assert.match(r.reasons[0], /count below 1/);
});
test("adversarial: a comment-only addition, a header-only raise and a blank added line are not bookkeeping", () => {
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => t.replace("                # a comment", "                # a comment\n                # extra")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => t.replace("(15 tests", "(18 tests")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace(G, G + "\n")), "main").bookkeeping, false);
});
test("adversarial: comment smuggling stays inert text inside the registry block; closing the block, a comment or a workflow key outside it are not accepted", () => {
  const smuggled = repoWith(t => addClass(t).replace(G, G + " # runs-on: self-hosted\n                # continue-on-error: true"));
  assert.strictEqual(guard.registryBookkeeping(smuggled, "main").bookkeeping, true);   // text inside the literal block scalar, not YAML structure
  const outside = t => t.split("\n").filter(l => !/^ {14,}/.test(l)).join("\n").replace(/\(\d+ tests/, "(N tests");
  assert.strictEqual(outside(fs.readFileSync(path.join(smuggled, WF), "utf8")), outside(BACKEND));   // everything outside the block is identical
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace(G, G + "\n            }\n            EXPECTED2 = {")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace("        env:", "        # x\n        env:")), "main").bookkeeping, false);
  assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace("        env:", "        continue-on-error: true\n        env:")), "main").bookkeeping, false);
});
test("adversarial: whitespace tricks (trailing space, tab, tab indent, short indent, NBSP) are not bookkeeping", () => {
  for (const edit of [t => addClass(t).replace(G, G + " "), t => addClass(t).replace(G, G + "\t"), t => addClass(t).replace('"BetaTests": 5,', '"BetaTests": 5,\n\t\t\t\t\t\t\t\t"DeltaTests": 1,'), t => addClass(t).replace('"BetaTests": 5,', '"BetaTests": 5,\n  "DeltaTests": 1,'), t => addClass(t).replace(G, G + " ")]) {
    assert.strictEqual(guard.registryBookkeeping(repoWith(edit), "main").bookkeeping, false);
  }
});
test("adversarial: a valid registry edit combined with another workflow change (runner, name, needs) is not bookkeeping", () => {
  for (const [from, to] of [["runs-on: ubuntu-latest\n    steps:\n      - run: dotnet test", "runs-on: self-hosted\n    steps:\n      - run: dotnet test"], ["name: Backend", "name: Backend2"], ["  postgres-integration:\n", "  postgres-integration:\n    needs: []\n"]]) {
    assert.strictEqual(guard.registryBookkeeping(repoWith(t => addClass(t).replace(from, to)), "main").bookkeeping, false, from);
  }
});
test("adversarial: a lowered count combined with a raised count and an unchanged sum is not bookkeeping and is a finding", () => {
  const root = repoWith(t => t.replace('"AlphaTests": 10, "BetaTests": 5,', '"AlphaTests": 12, "BetaTests": 3,'));
  assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, false);
  assert.ok(guard.run(root, "main", {}).some(f => /was lowered from 5 to 3/.test(f)));
});
