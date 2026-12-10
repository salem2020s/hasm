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
      - name: Registry of the expected PostgreSQL test counts (15 tests, checked per class by the gates above)
        run: |
          python3 - <<'PY'
          EXPECTED = {
              "AlphaTests": 10, "BetaTests": 5,
              # a comment
          }
          PY
`;
/** Creates a repo whose base has BACKEND and whose head has edit(BACKEND); returns the root. */
function repoWith(edit) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-rreg-")); dirs.push(root);
  git(root, "init", "-q", "-b", "main");
  fs.mkdirSync(path.join(root, ".github/workflows"), { recursive: true });
  fs.writeFileSync(path.join(root, WF), BACKEND);
  fs.writeFileSync(path.join(root, ".github/required-checks.json"), JSON.stringify({ checks: [{ name: "backend-build-test", paths: ["**"] }] }));
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base");
  git(root, "checkout", "-q", "-b", "pr");
  fs.writeFileSync(path.join(root, WF), edit(BACKEND));
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change");
  return root;
}
const addClass = t => t.replace('"BetaTests": 5,', '"BetaTests": 5, "GammaTests": 3,').replace("(15 tests", "(18 tests");

test("a registry-only edit (new class, raised count, header) is classified as bookkeeping and reported", () => {
  const root = repoWith(t => addClass(t).replace('"AlphaTests": 10', '"AlphaTests": 12').replace("(18 tests", "(20 tests"));
  const r = guard.registryBookkeeping(root, "main");
  assert.strictEqual(r.bookkeeping, true, r.reasons.join(";"));
  assert.deepStrictEqual(r.classesAdded, ["GammaTests"]); assert.deepStrictEqual(r.countsRaised, ["AlphaTests"]);
  assert.strictEqual(r.headerFrom, 15); assert.strictEqual(r.headerTo, 20);
  assert.match(r.summary, /1 classes added, 1 counts raised, header 15->20.*verified by pg-shard in the same run/);
  assert.deepStrictEqual(guard.run(root, "main", {}), []);   // today's behaviour: no finding and no flag needed
});
test("a comment inside the registry block is bookkeeping too", () => {
  const root = repoWith(t => t.replace("# a comment", "# a different comment"));
  assert.strictEqual(guard.registryBookkeeping(root, "main").bookkeeping, true);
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
