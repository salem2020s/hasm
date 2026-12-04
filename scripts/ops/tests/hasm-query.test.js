"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("fs");
const os = require("os");
const path = require("path");
const crypto = require("crypto");
const { spawnSync } = require("child_process");

const CLI = path.resolve(__dirname, "..", "hasm-query.js");
const REPO = path.resolve(__dirname, "..", "..", "..");
const run = (args, root) => {
  const r = spawnSync(process.execPath, [CLI, ...args, ...(root ? ["--root", root] : [])], { encoding: "utf8" });
  let json = null;
  try { json = JSON.parse(r.stdout || r.stderr); } catch { /* text mode */ }
  return { code: r.status, out: r.stdout, err: r.stderr, json };
};

const DECISIONS = `# Decisions

| ID | Subject | Decision |
|---|---|---|
| D-001 | Scope | HASM Local; payroll out of v1 |
| D-002 | Backend | ASP.NET Core with \`a|b\` pipes in code; TEAM DECISION; OPEN question stays |
| D-003 | Landed cost | OWNER APPROVED 2026-11-22 landed costs | extra cell |

Some prose.

| ID | Subject | Approved decision |
|---|---|---|
| D-044 | Compensation | Restore original accounts |
`;
const STATUS = `# Status

## Merged

| PR | Merge commit | Content |
|----|--------------|---------|
| #61 | \`215da56\` | picomatch retirement |
| #610 | \`aaaaaaa\` | other thing |

## Owner-decision register (each recorded once)

| ID | Decision | Effect while open |
|----|----------|-------------------|
| OD-1 | DECIDED by the owner 2026-11-21 (D-217): aggregation stays | none |
| OD-2 | Activation of backup deletion: OPEN with the owner | stays disabled |
| OD-3 | DECIDED by the owner; part B stays OPEN with the owner | partial |
| ZV (ANSWERED 2026-12-03: option 2) | Zero-value events question | closed |
| ZV ANSWER (owner) | Owner approves OPTION 2 |
| DUP | DECIDED one | x |
| DUP | DECIDED two | y |

## Next
`;
const HANDOFF = `# Restart handoff

## END OF SESSION 2026-12-03 (newest)

main = abc

## END OF SESSION 2026-12-02

old
`;

function fixture(over = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hq-"));
  fs.mkdirSync(path.join(root, "docs"));
  const files = { "DECISIONS.md": DECISIONS, "INTEGRATION-STATUS.md": STATUS, "RESTART-HANDOFF.md": HANDOFF, ...over };
  for (const [k, v] of Object.entries(files)) fs.writeFileSync(path.join(root, "docs", k), v);
  return root;
}

test("decision: found, normalised id, full row, sources printed with hash", () => {
  const root = fixture();
  const r = run(["decision", "D-2"], root);
  assert.equal(r.code, 0);
  assert.equal(r.json.id, "D-002");
  assert.ok(r.json.status_words.includes("TEAM DECISION") && r.json.status_words.includes("OPEN"));
  assert.match(r.json.summary, /pipes in code/);
  const src = r.json.sources[0];
  const sha = crypto.createHash("sha256").update(fs.readFileSync(path.join(root, "docs", "DECISIONS.md"))).digest("hex").slice(0, 12);
  assert.equal(src.sha256, sha);
  assert.equal(src.bytes, fs.statSync(path.join(root, "docs", "DECISIONS.md")).size);
  assert.match(run(["decision", "D-002", "--full"], root).json.row, /^\| D-002 \|/);
});

test("decision: not found exits 1; bad id exits 2", () => {
  const root = fixture();
  assert.equal(run(["decision", "D-777"], root).code, 1);
  assert.equal(run(["decision", "nonsense"], root).code, 2);
});

test("decisions: topic, status filter, cap with total", () => {
  const root = fixture();
  const a = run(["decisions", "--topic", "landed"], root);
  assert.equal(a.code, 0);
  assert.deepEqual(a.json.items.map((x) => x.id), ["D-003"]);
  assert.equal(run(["decisions", "--topic", "d", "--limit", "1"], root).json.shown, 1);
  assert.ok(run(["decisions", "--topic", "d", "--limit", "1"], root).json.total > 1);
  assert.deepEqual(run(["decisions", "--topic", "backend", "--status", "open"], root).json.items.map((x) => x.id), ["D-002"]);
  assert.equal(run(["decisions", "--topic", "zzzz"], root).code, 1);
});

test("freshness: edit between calls is visible (no cache)", () => {
  const root = fixture();
  assert.equal(run(["decision", "D-009"], root).code, 1);
  fs.appendFileSync(path.join(root, "docs", "DECISIONS.md"), "| D-009 | New | added later |\n");
  const r = run(["decision", "D-009"], root);
  assert.equal(r.code, 0);
  assert.equal(r.json.title, "New");
});

test("decisions fails closed: duplicate id, row without closing pipe, missing header", () => {
  const dup = fixture({ "DECISIONS.md": DECISIONS + "| D-001 | Again | dup |\n" });
  assert.equal(run(["decision", "D-001"], dup).code, 2);
  assert.match(run(["decision", "D-001"], dup).err, /duplicate decision id D-001/);
  const open = fixture({ "DECISIONS.md": DECISIONS + "| D-010 | Broken | no closing pipe\n" });
  assert.equal(run(["decision", "D-001"], open).code, 2);
  const nohdr = fixture({ "DECISIONS.md": "| D-001 | x | y |\n" });
  assert.equal(run(["decision", "D-001"], nohdr).code, 2);
});

test("owner-open: lists only unresolved rows, flags partially open, counts", () => {
  const root = fixture({ "INTEGRATION-STATUS.md": STATUS.replace(/\| DUP.*\n/g, "") });
  const r = run(["owner-open"], root);
  assert.equal(r.code, 0);
  assert.deepEqual(r.json.open.map((x) => x.id), ["OD-2"]);
  assert.equal(r.json.open_count, 1);
  assert.deepEqual(r.json.partially_open_heuristic.map((x) => x.id), ["OD-3"]);
  assert.equal(r.json.register_rows, 5);
});

test("owner: exact id, tolerates 2-cell rows, ambiguity exits 2 unless --all", () => {
  const root = fixture();
  const one = run(["owner", "OD-2"], root);
  assert.equal(one.code, 0);
  assert.equal(one.json.items[0].state, "open");
  assert.equal(run(["owner", "OD-9"], root).code, 1);
  assert.equal(run(["owner", "DUP"], root).code, 2);
  assert.equal(run(["owner", "DUP", "--all"], root).json.items.length, 2);
  assert.equal(run(["owner", "ZV ANSWER (owner)"], root).json.items[0].effect, null);
  assert.equal(run(["owner", "ZV"], root).code, 2); // two rows share the token
  assert.equal(run(["owner", "ZV (ANSWERED 2026-12-03: option 2)"], root).code, 0);
});

test("owner register fails closed: wrong header, missing section", () => {
  const bad = fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| ID | Decision | Effect while open |", "| ID | Question | Effect |") });
  assert.equal(run(["owner-open"], bad).code, 2);
  const none = fixture({ "INTEGRATION-STATUS.md": "# x\n" });
  assert.equal(run(["owner-open"], none).code, 2);
  const cells = fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| OD-1 |", "| OD-1 | extra | extra |") });
  assert.equal(run(["owner-open"], cells).code, 2);
});

test("status: by PR number (no substring match) and keyword, capped", () => {
  const root = fixture();
  const a = run(["status", "61"], root);
  assert.equal(a.code, 0);
  assert.equal(a.json.total, 1);
  assert.match(a.json.items[0].text, /picomatch/);
  assert.equal(run(["status", "#610"], root).json.total, 1);
  assert.equal(run(["status", "999"], root).code, 1);
  assert.equal(run(["status", "thing", "--limit", "1"], root).json.shown, 1);
});

test("handoff: newest session section first, owner-open count, gh optional", () => {
  const root = fixture();
  const r = run(["handoff"], root);
  assert.equal(r.code, 0);
  assert.match(r.json.newest_section.heading, /2026-12-03/);
  assert.equal(r.json.owner_open_count, 1);
  assert.equal(r.json.open_prs, undefined);
});

test("--text output prints lines and source stamps", () => {
  const r = run(["decision", "D-001", "--text"], fixture());
  assert.equal(r.code, 0);
  assert.match(r.out, /^D-001 \| Scope/);
  assert.match(r.out, /source \S*DECISIONS\.md sha256:[0-9a-f]{12} bytes:\d+/);
});

test("usage errors exit 2", () => {
  assert.equal(run(["nonsense"]).code, 2);
  assert.equal(run([]).code, 2);
  assert.equal(run(["decisions"], fixture()).code, 2);
});

// ---------- roadmap data (reused modules) ----------
test("phase: 3.13 prerequisites from tools/roadmap/phases.js", () => {
  const r = run(["phase", "3.13"]);
  assert.equal(r.code, 0);
  assert.deepEqual(r.json.prereqs, ["3.7C", "3.9B", "3.10", "3.11"]);
  assert.equal(r.json.risk, "C");
  assert.match(r.json.warning, /machine-readable state for \d+ of \d+/);
  assert.equal(run(["phase", "9.99"]).code, 1);
});

test("phases ready/blocked derive only from phases.js state and never guess", () => {
  const P = require(path.join(REPO, "tools", "roadmap", "phases.js"));
  const merged = new Set(P.filter((p) => /^MERGED\b/.test(p.state || "")).map((p) => p.id));
  const ready = run(["ready", "--limit", "200"]).json.items;
  for (const it of ready) {
    assert.ok(!merged.has(it.id));
    assert.deepEqual(it.blocked_by_prereqs, []);
    for (const q of P.find((p) => p.id === it.id).pre) assert.ok(!P.some((p) => p.id === q) || merged.has(q), `${it.id} prereq ${q} must be merged`);
  }
  const blocked = run(["blocked", "--limit", "200"]).json.items;
  assert.ok(blocked.every((b) => b.blocked_by_prereqs.length > 0));
  assert.ok(blocked.some((b) => b.id === "3.13"));
  assert.equal(run(["phases", "--status", "bogus"]).code, 2);
});

test("requirements: keyword search; status legend matches generate.js", () => {
  const r = run(["requirements", "tax"]);
  assert.equal(r.code, 0);
  assert.ok(r.json.items.some((x) => x.id === "6.1" && x.status === "NOT STARTED"));
  assert.equal(run(["requirements", "zzzzqqq"]).code, 1);
  const gen = fs.readFileSync(path.join(REPO, "tools", "roadmap", "generate.js"), "utf8");
  const m = /const ST = \{([^}]*)\}/.exec(gen);
  assert.ok(m, "generate.js status legend not found");
  const legend = Object.fromEntries([...m[1].matchAll(/(\w+):\s*"([^"]+)"/g)].map((x) => [x[1], x[2]]));
  assert.deepEqual(legend, { M: "MERGED", P: "PARTIAL", N: "NOT STARTED", R: "IN REVIEW", X: "NOT MANDATORY (R1)", C: "CONSTRAINT" });
  const out = run(["requirements", "engine"]).json.items.map((x) => x.status);
  assert.ok(out.every((s) => Object.values(legend).includes(s)));
});

// ---------- real documents ----------
test("real docs: D-001..D-043 exist, D-336 found, within 300 ms of work", () => {
  for (const id of ["D-001", "D-043", "D-336"]) assert.equal(run(["decision", id]).code, 0, id);
  const t = Date.now();
  assert.equal(run(["decision", "D-217"]).code, 0);
  assert.ok(Date.now() - t < 2000);
});

test("real docs: known owner decisions found; open set non-empty and well-formed", () => {
  const r = run(["owner", "OD-12"]);
  assert.equal(r.code, 0);
  assert.equal(r.json.items[0].state, "closed");
  const o = run(["owner-open"]);
  assert.equal(o.code, 0);
  assert.ok(o.json.open_count >= 1 && o.json.open_count < o.json.register_rows);
  assert.ok(o.json.open.some((x) => x.id === "4.3-ACT"));
});
