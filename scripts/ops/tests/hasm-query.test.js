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
| RV | DECIDED by the owner; item Q4 still OPEN | x |
| HX | DECIDED by the owner. HISTORY (superseded): OPEN with the owner | x |
| 9.1-Q1..Q3, Q7 | DECIDED range | x |
| CS | DECIDED with \`a|b\` pipes in a code span | x |
| EF | DECIDED by the owner | Open owner items remain until O-4 |
| LC | DECIDED by the owner; an open owner item O-9 remains | x |
| X1-X8 | DECIDED range | x |
| DUP | DECIDED one | x |
| DUP2 | DECIDED two | y |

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
  assert.ok(r.json.status_keywords_first_700_chars.includes("TEAM DECISION") && r.json.status_keywords_first_700_chars.includes("OPEN"));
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

test("decisions: topic, cap with total; no --status filter", () => {
  const root = fixture();
  const a = run(["decisions", "--topic", "landed"], root);
  assert.equal(a.code, 0);
  assert.deepEqual(a.json.items.map((x) => x.id), ["D-003"]);
  assert.equal(run(["decisions", "--topic", "d", "--limit", "1"], root).json.shown, 1);
  assert.ok(run(["decisions", "--topic", "d", "--limit", "1"], root).json.total > 1);
  assert.equal(run(["decisions", "--topic", "zzzz"], root).code, 1);
  assert.equal(run(["decisions", "--topic", "d", "--status", "open"], root).code, 2);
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

test("parser regressions: decision row before any header, pipes in code spans of D-rows", () => {
  assert.equal(run(["decision", "D-001"], fixture({ "DECISIONS.md": "| D-001 | x | y |\n\n| ID | S | D |\n|---|---|---|\n| D-002 | a | b |\n" })).code, 2);
  const r = run(["decision", "D-002", "--full"], fixture());
  assert.match(r.json.row, /`a\|b`/);
});

test("owner-open: tiers open / needs_review / closed; HISTORY tails ignored; exact counts", () => {
  const root = fixture({ "INTEGRATION-STATUS.md": STATUS.replace(/\| DUP.*\n/g, "") });
  const r = run(["owner-open"], root);
  assert.equal(r.code, 0);
  assert.deepEqual(r.json.open.map((x) => x.id), ["OD-2"]);
  assert.deepEqual(r.json.needs_review.map((x) => x.id).sort(), ["EF", "LC", "OD-3", "RV"]); // Effect cell and lower-case 'open owner item' count
  assert.match(r.json.needs_review.find((x) => x.id === "RV").excerpt, /still OPEN/);
  assert.equal(r.json.counts.open + r.json.counts.needs_review + r.json.counts.closed, r.json.register_rows);
  assert.equal(run(["owner", "HX"], root).json.items[0].tier, "closed");
  assert.ok(run(["owner-open", "--text"], root).out.includes("REVIEW RV"));
});

test("owner: exact id, 2-cell rows, ranges and lists resolve, ambiguity exits 2 unless --all", () => {
  const root = fixture();
  assert.equal(run(["owner", "OD-2"], root).json.items[0].tier, "open");
  assert.equal(run(["owner", "OD-9"], root).code, 1);
  assert.equal(run(["owner", "ZV ANSWER (owner)"], root).json.items[0].effect, null);
  assert.equal(run(["owner", "ZV"], root).code, 2); // two rows share the token
  assert.equal(run(["owner", "ZV", "--all"], root).json.items.length, 2);
  for (const q of ["9.1-Q2", "9.1-Q7", "9.1-Q3,"]) assert.equal(run(["owner", q], root).json.items[0].key, "9.1-Q1..Q3, Q7", q);
  assert.equal(run(["owner", "9.1-Q4"], root).code, 1);
  assert.equal(run(["owner", "X3"], root).json.items[0].key, "X1-X8"); // dash range
  assert.equal(run(["owner", "X9"], root).code, 1);
  assert.equal(run(["owner", "CS"], root).json.items[0].tier, "closed"); // pipes inside a code span stay in the cell
});

test("owner register fails closed: header, section, cell count, blank line inside, duplicate key", () => {
  const bad = fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| ID | Decision | Effect while open |", "| ID | Question | Effect |") });
  assert.equal(run(["owner-open"], bad).code, 2);
  assert.equal(run(["owner-open"], fixture({ "INTEGRATION-STATUS.md": "# x\n" })).code, 2);
  assert.equal(run(["owner-open"], fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| OD-1 |", "| OD-1 | extra | extra |") })).code, 2);
  const blank = fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| OD-2 |", "\n| OD-2 |") });
  const r = run(["owner-open"], blank);
  assert.equal(r.code, 2);
  assert.match(r.err, /after a break/);
  assert.match(run(["owner-open"], fixture({ "INTEGRATION-STATUS.md": STATUS.replace("| DUP2 |", "| DUP |") })).err, /duplicate owner register id/);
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

test("handoff: newest session section chosen by date, tier counts, gh optional", () => {
  const swapped = fixture({ "RESTART-HANDOFF.md": "# H\n\n## END OF SESSION 2026-11-01 (older)\n\nold\n\n## END OF SESSION 2026-12-03\n\nnewer, listed last\n" });
  const r = run(["handoff"], swapped);
  assert.equal(r.code, 0);
  assert.match(r.json.newest_section.heading, /2026-12-03/);
  assert.ok(r.json.owner_counts.open >= 1);
  assert.equal(r.json.open_prs, undefined);
  assert.equal(run(["handoff", "--max-lines", "x"], swapped).code, 2);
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
test("phase: 3.13 prerequisites from tools/roadmap/phases.js; unknown is never reported as done or not done", () => {
  const r = run(["phase", "3.13"]);
  assert.equal(r.code, 0);
  assert.deepEqual(r.json.prereqs, ["3.7C", "3.9B", "3.10", "3.11"]);
  assert.equal(r.json.risk, "C");
  assert.match(r.json.warning, /UNKNOWN/);
  for (const q of r.json.prereq_detail) assert.ok(q.complete === true || q.complete === null);
  assert.equal(r.json.ready_by_roadmap_data, undefined);
  assert.match(run(["phase", "3.13", "--text"]).out, /WARNING/);
  assert.equal(run(["phase", "9.99"]).code, 1);
});

test("ready/blocked refuse (exit 2) while roadmap state data is incomplete; --text warns", () => {
  const P = require(path.join(REPO, "tools", "roadmap", "phases.js"));
  const complete = P.every((p) => p.state) && P.every((p) => p.pre.every((q) => P.some((x) => x.id === q)));
  if (!complete) for (const c of [["ready"], ["blocked"], ["phases", "--status", "ready"]]) {
    const r = run(c);
    assert.equal(r.code, 2, c.join(" "));
    assert.match(r.err, /status data incomplete/);
  }
  assert.equal(run(["phases", "--status", "bogus"]).code, 2);
  const m = run(["phases", "--status", "merged", "--text"]);
  assert.equal(m.code, 0);
  assert.match(m.out, /WARNING/);
});

test("ready/blocked derive only from complete data (fixture roadmap inside the repo)", () => {
  const dir = fs.mkdtempSync(path.join(REPO, "scripts", "ops", "tests", ".hq-roadmap-"));
  try {
    const file = path.join(dir, "phases.js");
    fs.writeFileSync(file, `module.exports=[{id:"A",title:"a",pre:[],risk:"L",mig:"none",notes:"",state:"MERGED (PR #1)"},{id:"B",title:"b",pre:["A"],risk:"L",mig:"none",notes:"",state:"IN PROGRESS"},{id:"C",title:"c",pre:["B"],risk:"L",mig:"none",notes:"",state:"NOT STARTED"}];`);
    const root = fixture();
    const args = (c) => [...c, "--roadmap", dir];
    assert.deepEqual(run(args(["ready"]), root).json.items.map((x) => x.id), ["B"]);
    assert.deepEqual(run(args(["blocked"]), root).json.items.map((x) => x.id), ["C"]);
    fs.writeFileSync(file, fs.readFileSync(file, "utf8").replace('pre:["B"]', 'pre:["B","ZZ"]'));
    assert.equal(run(args(["ready"]), root).code, 2); // unknown prerequisite never counts as done
  } finally { fs.rmSync(dir, { recursive: true, force: true }); }
});

test("option and unexpected errors exit 2, never 1; --roadmap outside the repo is refused", () => {
  assert.equal(run(["decisions", "--topic"]).code, 2);
  assert.equal(run(["decisions", "--topic", "x", "--limit", "abc"]).code, 2);
  assert.equal(run(["decision", "D-1", "--bogus"]).code, 2);
  const dir = fs.mkdtempSync(path.join(REPO, "scripts", "ops", "tests", ".hq-roadmap-"));
  try {
    fs.writeFileSync(path.join(dir, "phases.js"), "module.exports=[{id:'A',title:'a'}];");
    const r = run(["phase", "A", "--roadmap", dir]);
    assert.equal(r.code, 2);
    assert.match(r.err, /unexpected error/);
  } finally { fs.rmSync(dir, { recursive: true, force: true }); }
});

test("--roadmap must resolve inside the repository (valid outside data, symlinked dir and symlinked file are refused)", () => {
  const outside = fs.mkdtempSync(path.join(os.tmpdir(), "hq-out-"));
  const inside = fs.mkdtempSync(path.join(REPO, "scripts", "ops", "tests", ".hq-roadmap-"));
  try {
    const valid = `module.exports=[{id:"A",title:"a",pre:[],risk:"L",mig:"none",notes:"",state:"MERGED"}];`;
    fs.writeFileSync(path.join(outside, "phases.js"), valid);
    assert.equal(run(["phase", "A", "--roadmap", outside]).code, 2); // would succeed if the check were removed
    fs.symlinkSync(outside, path.join(inside, "linkdir"));
    assert.equal(run(["phase", "A", "--roadmap", path.join(inside, "linkdir")]).code, 2);
    fs.symlinkSync(path.join(outside, "phases.js"), path.join(inside, "phases.js"));
    const r = run(["phase", "A", "--roadmap", inside]);
    assert.equal(r.code, 2);
    assert.match(r.err, /outside the repository/);
    fs.rmSync(path.join(inside, "phases.js"));
    fs.writeFileSync(path.join(inside, "phases.js"), valid);
    assert.equal(run(["phase", "A", "--roadmap", inside]).code, 0); // same data inside the repository is accepted
  } finally { fs.rmSync(outside, { recursive: true, force: true }); fs.rmSync(inside, { recursive: true, force: true }); }
});

test("requirements: keyword search with a staleness warning; status legend matches generate.js", () => {
  const r = run(["requirements", "tax"]);
  assert.equal(r.code, 0);
  assert.match(r.json.warning, /UNVERIFIED/);
  assert.ok(r.json.items.length > 0 && r.json.items.every((x) => typeof x.id === "string" && x.phases.length > 0));
  assert.match(run(["requirements", "tax", "--text"]).out, /WARNING/);
  assert.equal(run(["requirements", "zzzzqqq"]).code, 1);
  const gen = fs.readFileSync(path.join(REPO, "tools", "roadmap", "generate.js"), "utf8");
  const m = /const ST = \{([^}]*)\}/.exec(gen);
  assert.ok(m, "generate.js status legend not found");
  const legend = Object.fromEntries([...m[1].matchAll(/(\w+):\s*"([^"]+)"/g)].map((x) => [x[1], x[2]]));
  assert.deepEqual(legend, { M: "MERGED", P: "PARTIAL", N: "NOT STARTED", R: "IN REVIEW", X: "NOT MANDATORY (R1)", C: "CONSTRAINT" });
  assert.ok(run(["requirements", "engine"]).json.items.every((x) => Object.values(legend).includes(x.roadmap_status_unverified)));
});

// ---------- real documents (structure, not volatile values) ----------
test("real docs: D-001, D-043, D-336 resolve; a lookup is fast", () => {
  for (const id of ["D-001", "D-043", "D-336"]) assert.equal(run(["decision", id]).code, 0, id);
  const t = Date.now();
  assert.equal(run(["decision", "D-217"]).code, 0);
  assert.ok(Date.now() - t < 2000, "one lookup (process start included) should finish well under 2 s");
});

test("real docs: register is well-formed, tiers add up, no row with a current OPEN/BLOCKED marker is closed", () => {
  const o = run(["owner-open"]);
  assert.equal(o.code, 0);
  assert.equal(o.json.counts.open + o.json.counts.needs_review + o.json.counts.closed, o.json.register_rows);
  assert.ok(o.json.register_rows >= 90);
  // independent re-check straight from the document: any row whose current text (HISTORY tails cut) has a marker must not be closed
  const lines = fs.readFileSync(path.join(REPO, "docs", "INTEGRATION-STATUS.md"), "utf8").split(/\r?\n/);
  const h = lines.findIndex((l) => /^##\s+Owner-decision register/.test(l));
  const rows = [];
  for (let i = h + 4; i < lines.length && lines[i].startsWith("|"); i++) rows.push(lines[i]);
  assert.equal(rows.length, o.json.register_rows);
  const flagged = new Set([...o.json.open, ...o.json.needs_review].map((x) => x.line));
  rows.forEach((row, k) => {
    const cur = row.split(/HISTORY\s*\(|Earlier text kept for the record/)[0];
    if (/\bOPEN\b|\bBLOCKED\b|\bopen owner (item|question|decision)/i.test(cur)) assert.ok(flagged.has(h + 4 + k + 1), `register line ${h + 5 + k} has a marker but is reported closed`);
  });
  assert.equal(run(["owner", "3.13-Q3"]).code, 0); // range members resolve
});

test("ready/blocked on the real roadmap data: started classification derived from state text", () => {
  const P = require(path.join(REPO, "tools", "roadmap", "phases.js"));
  const r = run(["ready"]);
  assert.equal(r.code, 0);
  const byId = new Map(P.map((p) => [p.id, p]));
  assert.ok(r.json.items.length > 0);
  for (const it of r.json.items) assert.equal(it.started, !/^(Not started|Blocked)\b/i.test(byId.get(it.id).state), it.id);
  const notStarted = r.json.items.filter((x) => !x.started).map((x) => x.id);
  assert.equal(r.json.items.find((x) => x.id === "3.13").started, true);
  const txt = run(["ready", "--text"]).out;
  assert.ok(txt.indexOf("ready, not started:") < txt.indexOf("ready, in progress (open remainder):"));
  const sec = (a, b) => txt.slice(txt.indexOf(a), txt.indexOf(b));
  for (const id of notStarted) assert.match(sec("ready, not started:", "ready, in progress"), new RegExp(`${id.replace(".", "\\.")} `));
  assert.doesNotMatch(sec("ready, not started:", "ready, in progress"), /3\.13 /);
  assert.match(txt.slice(txt.indexOf("ready, in progress")), /3\.13 /);
  assert.doesNotMatch(r.json.warning, /refused until every phase has a state/);
});
