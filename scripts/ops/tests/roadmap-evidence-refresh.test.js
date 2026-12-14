"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const { resolveSlice, refresh, isAffected, driftOf, render } = require("../roadmap-evidence-refresh.js");

function sh(repo, ...a) { return execFileSync("git", ["-C", repo, ...a], { encoding: "utf8" }).trim(); }
function write(repo, rel, text) {
  const f = path.join(repo, rel);
  fs.mkdirSync(path.dirname(f), { recursive: true });
  fs.writeFileSync(f, text);
}
function commit(repo, msg) { sh(repo, "add", "-A"); sh(repo, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", msg); return sh(repo, "rev-parse", "HEAD"); }

function makeRepo() {
  const repo = fs.mkdtempSync(path.join(os.tmpdir(), "rev-"));
  sh(repo, "init", "-q", "-b", "main");
  write(repo, "src/backend/Hasm.Infrastructure/Foo/Engine.cs", "public class FooEngine {}\n");
  write(repo, "src/backend/Hasm.Infrastructure/Bar/Service.cs", "public class BarService {}\n");
  write(repo, "src/backend/Hasm.Api/Program.cs", "var x = 1;\n");
  write(repo, "tests/FooEngineTests.cs", "public class FooEngineTests {}\n");
  const base = commit(repo, "base");
  return { repo, base };
}

const evidence = () => ({
  phases: {
    "9.9": [
      { id: "foo", class: "UNWIRED", symbols: ["FooEngine"], tests: ["FooEngineTests"], wiring: "either", count: 1 },
      { id: "bar", class: "UNWIRED", symbols: ["BarService"], wiring: "api", count: 1 },
      { id: "baz", class: "NOT_IMPLEMENTED", planned: ["BazThing"], watch: ["src/backend/Hasm.Infrastructure/Baz/"], count: 3 },
      { id: "other", class: "COMPLETE", paths: ["docs/unrelated.md"], count: 1 },
    ],
  },
});

test("resolveSlice classifies unwired, partial, not implemented and complete", () => {
  const { repo } = makeRepo();
  const ref = "HEAD";
  const foo = resolveSlice(repo, ref, evidence().phases["9.9"][0]);
  assert.strictEqual(foo.candidate, "UNWIRED");
  assert.strictEqual(foo.missing, 0);
  const partial = resolveSlice(repo, ref, { id: "p", class: "PARTIAL", symbols: ["FooEngine", "Nope"], wiring: "none" });
  assert.strictEqual(partial.candidate, "PARTIAL");
  const none = resolveSlice(repo, ref, { id: "n", class: "COMPLETE", symbols: ["Nope"], wiring: "none" });
  assert.strictEqual(none.candidate, "NOT_IMPLEMENTED");
  const ok = resolveSlice(repo, ref, { id: "c", class: "COMPLETE", symbols: ["BarService"], wiring: "none" });
  assert.strictEqual(ok.candidate, "COMPLETE");
});

test("only slices whose evidence changed are re-checked; unrelated changes re-check nothing", () => {
  const { repo, base } = makeRepo();
  write(repo, "docs/note.md", "unrelated\n");
  commit(repo, "docs only");
  const res = refresh({ repo, base, ref: "HEAD", evidence: evidence() });
  assert.strictEqual(res.affected.length, 0);
  assert.strictEqual(res.unaffected, 6); // 1 + 1 + 3 + 1 slices
  assert.ok(render(res).includes("nothing to re-check"));
});

test("wiring in Hasm.Api re-checks wired slices and detects the class change (UNWIRED to COMPLETE)", () => {
  const { repo, base } = makeRepo();
  write(repo, "src/backend/Hasm.Api/Program.cs", "var x = new BarService();\n");
  commit(repo, "wire bar");
  const res = refresh({ repo, base, ref: "HEAD", evidence: evidence() });
  const ids = res.affected.map((r) => r.id).sort();
  assert.deepStrictEqual(ids, ["bar", "foo"]); // wired slices only; baz/other untouched
  const bar = res.affected.find((r) => r.id === "bar");
  assert.strictEqual(bar.candidate, "COMPLETE");
  assert.strictEqual(bar.drift, true);
  const foo = res.affected.find((r) => r.id === "foo");
  assert.strictEqual(foo.drift, false); // FooEngine still not referenced from Api
  assert.strictEqual(res.drift.length, 1);
});

test("a planned name appearing, or a change under a watch prefix, is flagged for a human", () => {
  const { repo, base } = makeRepo();
  write(repo, "src/backend/Hasm.Infrastructure/Baz/Thing.cs", "public class BazThing {}\n");
  commit(repo, "baz appears");
  const res = refresh({ repo, base, ref: "HEAD", evidence: evidence() });
  const baz = res.affected.find((r) => r.id === "baz");
  assert.ok(baz, "baz re-checked");
  assert.strictEqual(baz.candidate, "REVIEW_PLANNED_PRESENT");
  assert.strictEqual(baz.drift, true);
  assert.deepStrictEqual(baz.plannedPresent, ["BazThing"]);
  assert.ok(baz.watchChanged.some((c) => c.endsWith("Thing.cs")));
});

test("evidence file edits and deletions trigger a re-check of that slice", () => {
  const { repo, base } = makeRepo();
  fs.rmSync(path.join(repo, "src/backend/Hasm.Infrastructure/Foo/Engine.cs"));
  commit(repo, "remove engine");
  const ev = evidence();
  ev.phases["9.9"][0].evidenceFiles = ["src/backend/Hasm.Infrastructure/Foo/Engine.cs"];
  assert.strictEqual(isAffected(ev.phases["9.9"][0], ["src/backend/Hasm.Infrastructure/Foo/Engine.cs"]), true);
  const res = refresh({ repo, base, ref: "HEAD", evidence: ev });
  const foo = res.affected.find((r) => r.id === "foo");
  assert.ok(foo);
  assert.strictEqual(foo.candidate, "PARTIAL"); // test class still present, symbol gone
  assert.strictEqual(foo.drift, true);
});

test("phase filter and driftOf rules", () => {
  const { repo, base } = makeRepo();
  write(repo, "src/backend/Hasm.Api/Program.cs", "var x = new BarService();\n");
  commit(repo, "wire bar");
  const res = refresh({ repo, base, ref: "HEAD", evidence: evidence(), phases: ["1.1"] });
  assert.strictEqual(res.affected.length, 0);
  assert.strictEqual(driftOf("INACTIVE", "COMPLETE"), false);
  assert.strictEqual(driftOf("MIXED", "PARTIAL"), false);
  assert.strictEqual(driftOf("UNWIRED", "COMPLETE"), true);
  assert.strictEqual(driftOf("COMPLETE", "NOT_IMPLEMENTED"), true);
});

test("the committed docs/roadmap-evidence.json is well formed and its slice counts add up", () => {
  const ev = JSON.parse(fs.readFileSync(path.join(__dirname, "..", "..", "..", "docs", "roadmap-evidence.json"), "utf8"));
  const verified = ev.stamp.verifiedPhases;
  assert.strictEqual(verified.length, 14);
  let total = 0;
  for (const ph of verified) {
    assert.ok(Array.isArray(ev.phases[ph]) && ev.phases[ph].length > 0, `phase ${ph} present`);
    for (const s of ev.phases[ph]) {
      assert.ok(ev.schema.classes.includes(s.class), `${ph} ${s.id} class`);
      total += s.count || 1;
    }
  }
  assert.strictEqual(total, 219);
});
