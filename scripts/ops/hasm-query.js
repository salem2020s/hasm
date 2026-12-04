#!/usr/bin/env node
"use strict";
// hasm-query: deterministic, READ-ONLY retrieval over HASM documentation.
// See docs/DOC-RETRIEVAL-TOOLS.md. Exit codes: 0 found, 1 not found / none match, 2 error (fail closed).
// No cache: every call parses the sources it needs and prints source/sha256/bytes so staleness is visible.
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");
const { execFileSync } = require("child_process");

const REPO = path.resolve(__dirname, "..", "..");
class HqError extends Error {}
const fail = (m) => { throw new HqError(m); };

// ---------- args ----------
function parseArgs(argv) {
  const pos = [], opt = {};
  const valued = new Set(["topic", "status", "limit", "root", "roadmap", "repo", "max-lines"]);
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a.startsWith("--")) {
      const k = a.slice(2);
      if (valued.has(k)) { if (i + 1 >= argv.length) fail(`option --${k} needs a value`); opt[k] = argv[++i]; }
      else opt[k] = true;
    } else pos.push(a);
  }
  return { pos, opt };
}

// ---------- sources ----------
function makeCtx(opt) {
  const root = path.resolve(opt.root || process.env.HASM_QUERY_ROOT || REPO);
  const roadmap = path.resolve(opt.roadmap || path.join(REPO, "tools", "roadmap"));
  const used = [];
  const rel = (p) => path.relative(REPO, p).startsWith("..") ? p : path.relative(REPO, p).split(path.sep).join("/");
  function read(abs) {
    let buf;
    try { buf = fs.readFileSync(abs); } catch (e) { fail(`cannot read source ${rel(abs)}: ${e.code || e.message}`); }
    if (!used.some((u) => u.abs === abs)) used.push({ abs, source: rel(abs), sha256: crypto.createHash("sha256").update(buf).digest("hex").slice(0, 12), bytes: buf.length });
    return buf.toString("utf8");
  }
  const doc = (name) => read(path.join(root, "docs", name));
  function roadmapData(name) {
    const abs = path.join(roadmap, name + ".js");
    read(abs); // records sha/bytes
    try { delete require.cache[require.resolve(abs)]; return require(abs); }
    catch (e) { fail(`cannot load roadmap data ${rel(abs)}: ${e.message}`); }
  }
  return { doc, roadmapData, sources: () => used.map(({ abs, ...r }) => r) };
}

// ---------- markdown table helpers ----------
// Cells split on '|' that is neither escaped (\|) nor inside a backtick code span (the real docs contain
// unescaped pipes inside code spans, e.g. `a.view|create`). An unbalanced backtick makes the row unparseable.
const splitRow = (line, where) => {
  const t = line.trimEnd();
  if (!t.startsWith("|") || !t.endsWith("|")) fail(`${where}: table row not enclosed in pipes`);
  const cells = [];
  let cur = "", code = false;
  for (let i = 1; i < t.length - 1 + 0; i++) {
    const ch = t[i];
    if (ch === "\\" && t[i + 1] === "|") { cur += "|"; i++; continue; }
    if (ch === "`") code = !code;
    if (ch === "|" && !code) { cells.push(cur.trim()); cur = ""; continue; }
    cur += ch;
  }
  if (code) fail(`${where}: unbalanced backtick in table row`);
  cells.push(cur.trim());
  return cells;
};
const isSep = (line) => /^\|\s*:?-{2,}/.test(line);
const clip = (s, n) => (s.length > n ? s.slice(0, n - 1).trimEnd() + "…" : s);
const oneLine = (s) => s.replace(/\s+/g, " ").trim();

// DECISIONS.md: rows `| D-nnn | <subject> | <decision> |` under a `| ID | ... |` table header. The real file has
// unescaped pipes inside prose and code spans (`ar`|`en`) and some rows with a 4th cell, so the cell split is NOT reliable:
// the row body is everything between the id cell and the closing pipe; `title` is the text before the first ' | ' (approximate),
// `summary` comes from the whole body. A row that does not start '| D-n | ' or does not end with '|', a duplicate id, a D-row
// before any '| ID |' header, or a file with no header/rows exits 2.
const STATUS_WORDS = ["OPEN", "DECIDED", "APPROVED", "SUPERSEDED", "AMENDED", "TEAM DECISION", "OWNER APPROVED", "OWNER DECISION", "OWNER INSTRUCTION", "INERT", "DORMANT", "PROPOSED", "RESOLVED", "ANSWERED"];
function parseDecisions(ctx) {
  const lines = ctx.doc("DECISIONS.md").split(/\r?\n/);
  const rows = new Map();
  let sawHeader = false;
  lines.forEach((line, i) => {
    const where = `docs/DECISIONS.md:${i + 1}`;
    if (/^\|\s*ID\s*\|/.test(line)) { sawHeader = true; return; }
    if (!/^\|\s*D-\d+\b/.test(line)) return;
    const m = /^\|\s*(D-\d+)\s*\|\s*(.*?)\s*\|\s*$/.exec(line);
    if (!m || !m[2]) fail(`${where}: decision row not in the form '| D-nnn | body |'`);
    if (!sawHeader) fail(`${where}: decision row before any '| ID |' table header`);
    const id = m[1], body = m[2];
    if (rows.has(id)) fail(`${where}: duplicate decision id ${id} (first at line ${rows.get(id).line})`);
    const k = body.indexOf(" | ");
    const title = k < 0 ? clip(body, 160) : body.slice(0, k), text = k < 0 ? body : body.slice(k + 3);
    const head = body.slice(0, 700);
    rows.set(id, { id, title, text, body, line: i + 1, status_words: STATUS_WORDS.filter((w) => new RegExp(`\\b${w}\\b`).test(head)), raw: line });
  });
  if (!sawHeader) fail("docs/DECISIONS.md: no '| ID |' table header recognised");
  if (rows.size === 0) fail("docs/DECISIONS.md: no decision rows recognised");
  return rows;
}

// INTEGRATION-STATUS.md: section '## Owner-decision register', table `| ID | Decision | Effect while open |`.
const CLOSED_RE = /^(DECIDED|RESOLVED|ANSWERED|APPROVED|AUTHORIZED|CLOSED|RECONCILED|RECORDED|INFORMATION|DEPENDENCY|DONE|UNBLOCKED|OWNER INVARIANT|OWNER INSTRUCTION|Owner approves)\b/;
const PARTIAL_RE = /\b(?:marked OPEN|remains? OPEN|stays? OPEN|still OPEN|is OPEN|OPEN with the owner)\b/;
function parseOwner(ctx) {
  const lines = ctx.doc("INTEGRATION-STATUS.md").split(/\r?\n/);
  const h = lines.findIndex((l) => /^##\s+Owner-decision register/.test(l));
  if (h < 0) fail("docs/INTEGRATION-STATUS.md: section '## Owner-decision register' not found");
  let i = h + 1;
  while (i < lines.length && lines[i].trim() === "") i++;
  const hdr = lines[i] && lines[i].startsWith("|") ? splitRow(lines[i], `docs/INTEGRATION-STATUS.md:${i + 1}`) : [];
  if (hdr.join("|") !== "ID|Decision|Effect while open") fail(`docs/INTEGRATION-STATUS.md:${i + 1}: owner register header not recognised (expected '| ID | Decision | Effect while open |')`);
  if (!lines[i + 1] || !isSep(lines[i + 1])) fail(`docs/INTEGRATION-STATUS.md:${i + 2}: owner register separator row missing`);
  const rows = [];
  for (let j = i + 2; j < lines.length && lines[j].startsWith("|"); j++) {
    const where = `docs/INTEGRATION-STATUS.md:${j + 1}`;
    const c = splitRow(lines[j], where);
    if (c.length < 2 || c.length > 3) fail(`${where}: owner register row has ${c.length} cells, expected 2 or 3`);
    const key = c[0], token = key.split(/\s+/)[0];
    const closedByKey = /\b(ANSWERED|DECIDED|RESOLVED)\b/.test(key);
    const closed = closedByKey || CLOSED_RE.test(c[1]);
    rows.push({ key, token, decision: c[1], effect: c[2] === undefined ? null : c[2], line: j + 1,
      state: closed ? "closed" : "open", partially_open: closed && PARTIAL_RE.test(c[1]) });
  }
  if (rows.length === 0) fail("docs/INTEGRATION-STATUS.md: owner register has no rows");
  return rows;
}

// ---------- roadmap data ----------
const REQ_STATUS = { M: "MERGED", P: "PARTIAL", N: "NOT STARTED", R: "IN REVIEW", X: "NOT MANDATORY (R1)", C: "CONSTRAINT" }; // checked against tools/roadmap/generate.js in tests
const isMerged = (p) => typeof p.state === "string" && /^MERGED\b/.test(p.state);
function phaseFacts(P, p, full, ownerRows) {
  const byId = new Map(P.map((x) => [x.id, x]));
  const prereqs = p.pre.map((id) => { const q = byId.get(id); return { id, in_roadmap_data: !!q, state: q ? (q.state || null) : null, complete: q ? isMerged(q) : null }; });
  const incomplete = prereqs.filter((q) => q.complete === false).map((q) => q.id);
  const unknown = prereqs.filter((q) => q.complete === null).map((q) => q.id);
  const idRe = new RegExp(`(?<![\\w.])${p.id.replace(/\./g, "\\.")}(?![\\w.]*\\w)`);
  const out = {
    id: p.id, title: p.title, risk: p.risk, mig: p.mig, prereqs: p.pre,
    state: p.state || null, state_machine_readable: !!p.state,
    complete: isMerged(p), prereq_detail: prereqs,
    ready_by_roadmap_data: !isMerged(p) && incomplete.length === 0,
    blocked_by_prereqs: incomplete,
    unverifiable_prereqs: unknown,
    notes: full ? p.notes : clip(oneLine(p.notes || ""), 300),
  };
  if (full) { out.deliver = p.deliver; out.accept = p.accept; out.tests = p.tests; out.srs = p.srs; }
  if (ownerRows) out.owner_open_mentions = ownerRows.filter((r) => r.state === "open" && idRe.test(r.key + " " + r.decision)).map((r) => r.token);
  return out;
}
const STATE_WARNING = (P) => `phases.js records a machine-readable state for ${P.filter((p) => p.state).length} of ${P.length} phases only (state is set via S(...) lines, vocabulary: free text starting 'MERGED'); ready/blocked are derived from that data alone and do NOT reflect docs/ROADMAP.md prose, INTEGRATION-STATUS.md or GitHub. Phases without state are reported as not complete, never guessed; prerequisites absent from phases.js are listed as unverifiable.`;

// ---------- commands ----------
const need = (cond, msg) => { if (!cond) fail(msg); };
const cap = (opt, d) => { const n = opt.limit === undefined ? d : Number(opt.limit); need(Number.isInteger(n) && n > 0, "--limit must be a positive integer"); return n; };
const words = (s) => oneLine(s).toLowerCase().split(" ").filter(Boolean);
const matchAll = (hay, ws) => { const h = hay.toLowerCase(); return ws.every((w) => h.includes(w)); };

const commands = {
  decision(ctx, { pos, opt }) {
    need(pos.length === 1 && /^D-\d+$/i.test(pos[0]), "usage: decision <D-id> [--full]");
    const id = "D-" + pos[0].slice(2).padStart(3, "0");
    const row = parseDecisions(ctx).get(id) || parseDecisions(ctx).get(pos[0].toUpperCase());
    if (!row) return { found: false, id: pos[0] };
    const data = { found: true, id: row.id, title: opt.full ? row.title : clip(row.title, 160), summary: opt.full ? row.body : clip(row.text, 300), status_words: row.status_words, line: row.line };
    if (opt.full) data.row = row.raw;
    return { data, lines: [`${row.id} | ${data.title}`, data.summary] };
  },
  decisions(ctx, { opt }) {
    need(typeof opt.topic === "string" && opt.topic.trim(), "usage: decisions --topic <text> [--status <word>] [--limit n]");
    const ws = words(opt.topic), st = opt.status ? String(opt.status).toUpperCase() : null, n = cap(opt, 20);
    const hits = [...parseDecisions(ctx).values()].filter((r) => matchAll(r.body, ws) && (!st || r.status_words.includes(st)));
    const items = hits.slice(0, n).map((r) => ({ id: r.id, title: clip(r.title, 120), summary: clip(oneLine(r.text), 160), status_words: r.status_words }));
    return { found: hits.length > 0, data: { found: hits.length > 0, total: hits.length, shown: items.length, items }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `${x.id} | ${x.title} | ${x.summary}`)] };
  },
  "owner-open"(ctx, { opt }) {
    const rows = parseOwner(ctx), open = rows.filter((r) => r.state === "open"), part = rows.filter((r) => r.partially_open);
    const m = (r) => ({ id: r.token, key: clip(r.key, 80), ask: clip(oneLine(r.decision), 200), line: r.line });
    return { found: open.length > 0, data: { found: open.length > 0, register_rows: rows.length, open_count: open.length, open: open.map(m), partially_open_count: part.length, partially_open_heuristic: part.map((r) => ({ id: r.token, line: r.line })), note: "state is classified from the first words of each row (closed: DECIDED/RESOLVED/ANSWERED/APPROVED/AUTHORIZED/...); partially_open lists closed rows whose text also says OPEN; confirm with `owner <id>`" },
      lines: [`open ${open.length} of ${rows.length}`, ...open.map((r) => `${r.token} | ${clip(oneLine(r.decision), 200)}`), `partially_open (heuristic): ${part.map((r) => r.token).join(", ") || "none"}`] };
  },
  owner(ctx, { pos, opt }) {
    need(pos.length === 1, "usage: owner <id> [--full] [--all]");
    const rows = parseOwner(ctx), q = pos[0];
    const tiers = [(r) => r.key === q, (r) => r.token === q, (r) => r.key.toLowerCase() === q.toLowerCase() || r.token.toLowerCase() === q.toLowerCase(), (r) => r.key.toLowerCase().startsWith(q.toLowerCase())];
    let hits = [];
    for (const t of tiers) { hits = rows.filter(t); if (hits.length) break; }
    if (!hits.length) return { found: false, id: q };
    if (hits.length > 1 && !opt.all) fail(`ambiguous owner id '${q}': ${hits.length} rows (${hits.map((r) => `line ${r.line}: ${clip(r.key, 50)}`).join("; ")}); use --all or the full id`);
    const items = hits.map((r) => ({ id: r.token, key: clip(r.key, 120), state: r.state, partially_open: r.partially_open, decision: opt.full ? r.decision : clip(r.decision, 600), effect: r.effect === null ? null : opt.full ? r.effect : clip(r.effect, 300), line: r.line }));
    return { data: { found: true, items }, lines: items.map((x) => `${x.id} [${x.state}] ${x.decision}\n  effect: ${x.effect}`) };
  },
  phase(ctx, { pos, opt }) {
    need(pos.length === 1, "usage: phase <id> [--full]");
    const P = ctx.roadmapData("phases"), p = P.find((x) => x.id === pos[0]);
    if (!p) return { found: false, id: pos[0] };
    const f = phaseFacts(P, p, opt.full, parseOwner(ctx));
    f.warning = STATE_WARNING(P);
    return { data: { found: true, ...f }, lines: [`${f.id} ${f.title} | risk ${f.risk} | pre ${f.prereqs.join(",") || "-"} | state ${f.state || "(none in phases.js)"} | ready_by_roadmap_data ${f.ready_by_roadmap_data} | blocked_by ${f.blocked_by_prereqs.join(",") || "-"}`] };
  },
  phases(ctx, { opt }) {
    const P = ctx.roadmapData("phases"), st = opt.status ? String(opt.status).toLowerCase() : "all", n = cap(opt, 60);
    const sel = { all: () => true, merged: (f) => f.complete, unstated: (f) => !f.state_machine_readable, ready: (f) => f.ready_by_roadmap_data, blocked: (f) => !f.complete && f.blocked_by_prereqs.length > 0 };
    need(sel[st], "--status must be one of: all, merged, unstated, ready, blocked");
    const ownerRows = parseOwner(ctx);
    const all = P.map((p) => phaseFacts(P, p, false, ownerRows)).filter(sel[st]);
    const items = all.slice(0, n).map((f) => ({ id: f.id, title: clip(f.title, 70), risk: f.risk, state: f.state ? clip(f.state, 60) : null, prereqs: f.prereqs, blocked_by_prereqs: f.blocked_by_prereqs, unverifiable_prereqs: f.unverifiable_prereqs, owner_open_mentions: f.owner_open_mentions }));
    return { found: all.length > 0, data: { found: all.length > 0, status: st, total: all.length, shown: items.length, items, warning: STATE_WARNING(P) }, lines: [`status ${st}: total ${all.length}`, ...items.map((x) => `${x.id} ${x.title} | pre ${x.prereqs.join(",") || "-"} | blocked_by ${x.blocked_by_prereqs.join(",") || "-"}`)] };
  },
  status(ctx, { pos, opt }) {
    need(pos.length >= 1, "usage: status <pr-number|keyword> [--limit n]");
    const q = pos.join(" ").replace(/^#/, ""), n = cap(opt, 10), isNum = /^\d+$/.test(q);
    const prRe = isNum ? new RegExp(`(?:PR\\s*#?\\s*|#|\\|\\s*)${q}(?!\\d)`, "i") : null, kw = isNum ? null : words(q);
    const lines = ctx.doc("INTEGRATION-STATUS.md").split(/\r?\n/);
    let sec = "";
    const hits = [];
    lines.forEach((l, i) => {
      if (/^#{1,3}\s/.test(l)) sec = l.replace(/^#+\s*/, "");
      if (!l.trim()) return;
      if (isNum ? prRe.test(l) : matchAll(l, kw)) hits.push({ line: i + 1, section: clip(sec, 60), text: clip(oneLine(l), 300) });
    });
    const items = hits.slice(0, n);
    return { found: hits.length > 0, data: { found: hits.length > 0, query: q, total: hits.length, shown: items.length, items }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `L${x.line} [${x.section}] ${x.text}`)] };
  },
  handoff(ctx, { opt }) {
    const text = ctx.doc("RESTART-HANDOFF.md"), lines = text.split(/\r?\n/);
    const title = lines.find((l) => /^#\s/.test(l));
    if (!title) fail("docs/RESTART-HANDOFF.md: no '# ' title line recognised");
    const secs = lines.map((l, i) => [l, i]).filter(([l]) => /^##\s/.test(l));
    // The file keeps the NEWEST session section first ('## END OF SESSION <date>'); fall back to the first '##' section.
    const newest = secs.find(([l]) => /^##\s+END OF SESSION/.test(l)) || secs[0];
    const handover = lines.filter((l) => /^\*\*HANDOVER/.test(l)).slice(0, 3).map((l) => clip(oneLine(l), 700));
    const maxLines = Number(opt["max-lines"] || 8);
    let lastSection = null;
    if (newest) { const [h, i] = newest; lastSection = { heading: h.replace(/^##\s*/, ""), line: i + 1, key_lines: lines.slice(i + 1).filter((l) => l.trim()).slice(0, maxLines).map((l) => clip(oneLine(l), 200)) }; }
    const owner = parseOwner(ctx);
    const data = { found: true, title: title.replace(/^#\s*/, ""), handover_lines: handover, sections: secs.map(([h]) => clip(h.replace(/^##\s*/, ""), 90)), newest_section: lastSection, owner_open_count: owner.filter((r) => r.state === "open").length };
    if (opt.prs) data.open_prs = openPrs(opt.repo || "salem2020s/hasm");
    return { data, lines: [data.title, ...handover, `owner_open_count ${data.owner_open_count}`, `sections: ${data.sections.length}; newest: ${lastSection && lastSection.heading}`, ...(data.open_prs && data.open_prs.items ? data.open_prs.items.map((p) => `PR ${p.number} ${p.draft ? "draft" : "ready"} ${p.head_sha} ${p.title}`) : [])] };
  },
  requirements(ctx, { pos, opt }) {
    need(pos.length >= 1, "usage: requirements <topic words> [--limit n]");
    const ws = words(pos.join(" ")), n = cap(opt, 25), R = ctx.roadmapData("requirements");
    const hits = R.filter((r) => matchAll(r.join(" "), ws));
    const items = hits.slice(0, n).map((r) => ({ id: r[0], title: clip(r[1], 140), phases: r[2], status: REQ_STATUS[r[3]] || r[3] }));
    return { found: hits.length > 0, data: { found: hits.length > 0, total: hits.length, shown: items.length, items, note: "status is the roadmap requirement vocabulary (M/P/N/R/X/C) from tools/roadmap/requirements.js" }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `${x.id} | ${x.title} | phases ${x.phases.join(",")} | ${x.status}`)] };
  },
};
commands.ready = (ctx, a) => commands.phases(ctx, { ...a, opt: { ...a.opt, status: "ready" } });
commands.blocked = (ctx, a) => commands.phases(ctx, { ...a, opt: { ...a.opt, status: "blocked" } });

function openPrs(repo) {
  try {
    const out = execFileSync("gh", ["api", `repos/${repo}/pulls?state=open&per_page=50`], { encoding: "utf8", timeout: 20000, stdio: ["ignore", "pipe", "ignore"] });
    const arr = JSON.parse(out);
    return { source: `gh api repos/${repo}/pulls`, items: arr.map((p) => ({ number: p.number, title: clip(p.title, 80), draft: !!p.draft, head_ref: p.head.ref, head_sha: p.head.sha.slice(0, 12) })) };
  } catch (e) { return { unavailable: true, reason: "gh api failed or gh not installed" }; }
}

// ---------- main ----------
function main(argv) {
  const { pos, opt } = parseArgs(argv);
  const cmd = pos.shift();
  const emit = (obj, text) => process.stdout.write(opt.text && text ? text.join("\n") + "\n" : JSON.stringify(obj) + "\n");
  if (!cmd || !commands[cmd]) {
    process.stderr.write(JSON.stringify({ error: `unknown or missing subcommand; one of: ${Object.keys(commands).join(", ")}` }) + "\n");
    return 2;
  }
  const ctx = makeCtx(opt);
  try {
    const r = commands[cmd](ctx, { pos, opt });
    const data = r.data || r;
    const found = r.found !== undefined ? r.found : data.found !== false;
    const out = { cmd, ...data, found, sources: ctx.sources() };
    const text = r.lines ? [...r.lines, ...ctx.sources().map((s) => `source ${s.source} sha256:${s.sha256} bytes:${s.bytes}`)] : null;
    emit(out, text);
    return found ? 0 : 1;
  } catch (e) {
    if (!(e instanceof HqError)) throw e;
    process.stderr.write(JSON.stringify({ cmd, error: e.message, sources: ctx.sources() }) + "\n");
    return 2;
  }
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { main, parseDecisions, parseOwner, splitRow };
