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
const VALUED = new Set(["topic", "status", "limit", "root", "roadmap", "repo", "max-lines"]);
const FLAGS = new Set(["text", "full", "all", "prs"]);
function parseArgs(argv) {
  const pos = [], opt = {};
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a.startsWith("--")) {
      const k = a.slice(2);
      if (VALUED.has(k)) { if (i + 1 >= argv.length) fail(`option --${k} needs a value`); opt[k] = argv[++i]; }
      else if (FLAGS.has(k)) opt[k] = true;
      else fail(`unknown option --${k}`);
    } else pos.push(a);
  }
  return { pos, opt };
}

// ---------- sources ----------
function makeCtx(opt) {
  const root = path.resolve(opt.root || process.env.HASM_QUERY_ROOT || REPO);
  const roadmap = path.resolve(opt.roadmap || path.join(REPO, "tools", "roadmap"));
  const inRepo = (p) => { let r; try { r = path.relative(fs.realpathSync(REPO), fs.realpathSync(p)); } catch (e) { fail(`cannot resolve ${p}: ${e.code || e.message}`); } return !(r.startsWith("..") || path.isAbsolute(r)); };
  if (!inRepo(roadmap)) fail("--roadmap must be a directory inside the repository after resolving symlinks (its JavaScript is loaded with require)");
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
    if (!inRepo(abs)) fail(`roadmap data file ${rel(abs)} resolves outside the repository`);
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
// Tiers (never a false 'closed'): closed = the row starts with a closing word AND its CURRENT text (before a 'HISTORY (' or
// 'Earlier text kept for the record' tail) has no OPEN/BLOCKED marker; needs_review = starts closed but current text still has such a
// marker (excerpt returned); open = does not start with a closing word.
const CLOSED_RE = /^(DECIDED|RESOLVED|ANSWERED|APPROVED|AUTHORIZED|CLOSED|RECONCILED|RECORDED|INFORMATION|DEPENDENCY|DONE|UNBLOCKED|OWNER INVARIANT|OWNER INSTRUCTION|Owner approves)\b/;
const HISTORY_RE = /HISTORY\s*\(|Earlier text kept for the record/;
const MARKER_RE = /\bOPEN\b|\bBLOCKED\b|\bopen owner (?:item|question|decision)s?\b/i;
function currentText(t) { const m = HISTORY_RE.exec(t); return m ? t.slice(0, m.index) : t; }
function excerpt(t) {
  const wins = [];
  for (const m of t.matchAll(new RegExp(MARKER_RE.source, "gi"))) {
    const lo = Math.max(0, m.index - 90), hi = Math.min(t.length, m.index + 90);
    if (wins.length && lo <= wins[wins.length - 1][1]) wins[wins.length - 1][1] = hi; else wins.push([lo, hi]);
    if (wins.length >= 6) break;
  }
  return clip(wins.map(([lo, hi]) => oneLine(t.slice(lo, hi))).join(" … "), 900);
}
// ids covered by a key: 'A-Q1..Q5' -> A-Q1..A-Q5; '3.13-Q2, Q3' -> 3.13-Q2, 3.13-Q3; plain tokens as they are
function expandIds(key) {
  const head = key.split("(")[0].trim();
  const toks = head.split(/[,\s]+/).filter(Boolean);
  const out = new Set();
  let prefix = "";
  toks.forEach((t, idx) => {
    const dash = /^([A-Za-z]+)(\d+)-(?:\1)?(\d+)$/.exec(t);
    if (dash) { const lo = +dash[2], hi = +dash[3]; if (hi >= lo && hi - lo < 100) for (let n = lo; n <= hi; n++) out.add(dash[1] + n); }
    const r = /^(.*?)(\d+)\.\.(?:.*?)(\d+)$/.exec(t);
    if (r) { const lo = +r[2], hi = +r[3]; if (hi >= lo && hi - lo < 100) for (let n = lo; n <= hi; n++) out.add(r[1] + n); prefix = r[1].replace(/[A-Za-z]*$/, ""); return; }
    if (idx === 0) { out.add(t); prefix = t.replace(/[A-Za-z]*\d+$/, ""); return; }
    if (/^[A-Za-z]+\d+$/.test(t) && prefix) out.add(prefix + t); else out.add(t);
  });
  return [...out];
}
function parseOwner(ctx) {
  const lines = ctx.doc("INTEGRATION-STATUS.md").split(/\r?\n/);
  const h = lines.findIndex((l) => /^##\s+Owner-decision register/.test(l));
  if (h < 0) fail("docs/INTEGRATION-STATUS.md: section '## Owner-decision register' not found");
  let end = lines.findIndex((l, i) => i > h && /^##\s/.test(l));
  if (end < 0) end = lines.length;
  let i = h + 1;
  while (i < end && lines[i].trim() === "") i++;
  const hdr = lines[i] && lines[i].startsWith("|") ? splitRow(lines[i], `docs/INTEGRATION-STATUS.md:${i + 1}`) : [];
  if (hdr.join("|") !== "ID|Decision|Effect while open") fail(`docs/INTEGRATION-STATUS.md:${i + 1}: owner register header not recognised (expected '| ID | Decision | Effect while open |')`);
  if (!lines[i + 1] || !isSep(lines[i + 1])) fail(`docs/INTEGRATION-STATUS.md:${i + 2}: owner register separator row missing`);
  const rows = [], seen = new Map();
  let j = i + 2;
  for (; j < end && lines[j].startsWith("|"); j++) {
    const where = `docs/INTEGRATION-STATUS.md:${j + 1}`;
    const c = splitRow(lines[j], where);
    if (c.length < 2 || c.length > 3) fail(`${where}: owner register row has ${c.length} cells, expected 2 or 3`);
    const key = c[0], token = key.split(/\s+/)[0].replace(/[,;]+$/, "");
    if (seen.has(key)) fail(`${where}: duplicate owner register id '${clip(key, 60)}' (first at line ${seen.get(key)})`);
    seen.set(key, j + 1);
    const startsClosed = /\b(ANSWERED|DECIDED|RESOLVED)\b/.test(key) || CLOSED_RE.test(c[1]);
    const cur = currentText(c[1]) + (c[2] ? " ¶ " + currentText(c[2]) : ""); // whole row (Decision and Effect cells), HISTORY tails excluded
    const marked = MARKER_RE.test(cur);
    const tier = !startsClosed ? "open" : marked ? "needs_review" : "closed";
    rows.push({ key, token, ids: expandIds(key), decision: c[1], effect: c[2] === undefined ? null : c[2], line: j + 1, tier, marker_excerpt: tier === "needs_review" ? excerpt(cur) : null });
  }
  for (let k = j; k < end; k++) if (lines[k].startsWith("|")) fail(`docs/INTEGRATION-STATUS.md:${k + 1}: table row after a break inside the owner register (blank or prose line inside the table?)`);
  if (rows.length === 0) fail("docs/INTEGRATION-STATUS.md: owner register has no rows");
  return rows;
}
const tierCounts = (rows) => ({ open: rows.filter((r) => r.tier === "open").length, needs_review: rows.filter((r) => r.tier === "needs_review").length, closed: rows.filter((r) => r.tier === "closed").length });

// ---------- roadmap data ----------
// requirements.js statuses (M/P/N/R/X/C) are hand-maintained and lag merged work; always returned with a warning.
const REQ_STATUS = { M: "MERGED", P: "PARTIAL", N: "NOT STARTED", R: "IN REVIEW", X: "NOT MANDATORY (R1)", C: "CONSTRAINT" }; // checked against tools/roadmap/generate.js in tests
const REQ_WARNING = "requirements.js statuses are hand-maintained and lag merged work (for example the tax engine, merged, can still read NOT STARTED); treat status as UNVERIFIED and confirm in docs/ROADMAP.md, docs/INTEGRATION-STATUS.md and GitHub.";
const isMerged = (p) => typeof p.state === "string" && /^MERGED\b/.test(p.state);
const stateCoverage = (P) => `${P.filter((p) => p.state).length} of ${P.length}`;
const isStarted = (state) => typeof state === "string" && !/^(Not started|Blocked)\b/i.test(state);
const STATE_WARNING = (P) => P.every((p) => p.state)
  ? `phases.js carries a state for ${stateCoverage(P)} phases (free text, set by S(...) lines); only states starting 'MERGED' count as complete (any other phase is never reported as done: completion UNKNOWN until merged). A ready phase may be 'not started' or 'in progress (open remainder)'; check the state text before starting work.`
  : `phases.js carries a machine-readable state for ${stateCoverage(P)} phases only (free text starting 'MERGED', set by S(...) lines), so completion of the others is UNKNOWN, not 'not done'. ready/blocked are refused until every phase has a state and every prerequisite is in the data.`;
function phaseFacts(P, p, full, ownerRows) {
  const byId = new Map(P.map((x) => [x.id, x]));
  // complete: true only for a MERGED state; null (unknown) otherwise. Never false, never inferred.
  const prereqs = p.pre.map((id) => { const q = byId.get(id); return { id, in_roadmap_data: !!q, state: q ? (q.state || null) : null, complete: q && isMerged(q) ? true : null }; });
  const idRe = new RegExp(`(?<![\\w.])${p.id.replace(/\./g, "\\.")}(?![\\w.]*\\w)`);
  const out = {
    id: p.id, title: p.title, risk: p.risk, mig: p.mig, prereqs: p.pre,
    state: p.state || null, complete: isMerged(p) ? true : null,
    prereq_detail: prereqs, prereqs_not_known_complete: prereqs.filter((q) => q.complete !== true).map((q) => q.id),
    notes: full ? p.notes : clip(oneLine(p.notes || ""), 300),
  };
  if (full) { out.deliver = p.deliver; out.accept = p.accept; out.tests = p.tests; out.srs = p.srs; }
  if (ownerRows) out.owner_open_mentions = ownerRows.filter((r) => r.tier !== "closed" && idRe.test(r.key + " " + currentText(r.decision))).map((r) => ({ id: r.token, tier: r.tier }));
  return out;
}
// Derives ready/blocked only from COMPLETE data; otherwise refuses (exit 2).
function readyBlocked(P, which) {
  const missing = P.filter((p) => !p.state).length, absent = new Set();
  P.forEach((p) => p.pre.forEach((q) => { if (!P.some((x) => x.id === q)) absent.add(q); }));
  if (missing || absent.size) fail(`status data incomplete: ${missing} of ${P.length} phases have no state in tools/roadmap/phases.js and ${absent.size} prerequisite(s) are absent from it (${[...absent].join(", ") || "none"}); '${which}' would be a guess, so it is refused. ${STATE_WARNING(P)}`);
  const complete = new Set(P.filter(isMerged).map((p) => p.id));
  return P.filter((p) => !complete.has(p.id)).map((p) => ({ p, unmet: p.pre.filter((q) => !complete.has(q)) })).filter((x) => (which === "ready" ? x.unmet.length === 0 : x.unmet.length > 0));
}

// ---------- commands ----------
const need = (cond, msg) => { if (!cond) fail(msg); };
const cap = (opt, d) => { const n = opt.limit === undefined ? d : Number(opt.limit); need(Number.isInteger(n) && n > 0, "--limit must be a positive integer"); return n; };
const words = (s) => oneLine(s).toLowerCase().split(" ").filter(Boolean);
const matchAll = (hay, ws) => { const h = hay.toLowerCase(); return ws.every((w) => h.includes(w)); };

const commands = {
  decision(ctx, { pos, opt }) {
    need(pos.length === 1 && /^D-\d+$/i.test(pos[0]), "usage: decision <D-id> [--full]");
    const all = parseDecisions(ctx);
    const row = all.get("D-" + pos[0].slice(2).padStart(3, "0")) || all.get(pos[0].toUpperCase());
    if (!row) return { found: false, id: pos[0] };
    const data = { found: true, id: row.id, title: opt.full ? row.title : clip(row.title, 160), summary: opt.full ? row.body : clip(row.text, 300), status_keywords_first_700_chars: row.status_words, line: row.line };
    if (opt.full) data.row = row.raw;
    return { data, lines: [`${row.id} | ${data.title}`, data.summary] };
  },
  decisions(ctx, { opt }) {
    need(opt.status === undefined, "decisions has no --status filter (DECISIONS.md has no status field); use --topic words");
    need(typeof opt.topic === "string" && opt.topic.trim(), "usage: decisions --topic <words> [--limit n]");
    const ws = words(opt.topic), n = cap(opt, 20);
    const hits = [...parseDecisions(ctx).values()].filter((r) => matchAll(r.body, ws));
    const items = hits.slice(0, n).map((r) => ({ id: r.id, title: clip(r.title, 120), summary: clip(oneLine(r.text), 160) }));
    return { found: hits.length > 0, data: { found: hits.length > 0, total: hits.length, shown: items.length, items }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `${x.id} | ${x.title} | ${x.summary}`)] };
  },
  "owner-open"(ctx) {
    const rows = parseOwner(ctx), t = tierCounts(rows);
    const open = rows.filter((r) => r.tier === "open"), rev = rows.filter((r) => r.tier === "needs_review");
    const o = (r) => ({ id: r.token, key: clip(r.key, 80), ask: clip(oneLine(currentText(r.decision)), 200), line: r.line });
    const v = (r) => ({ id: r.token, key: clip(r.key, 80), excerpt: r.marker_excerpt, line: r.line });
    const found = open.length + rev.length > 0;
    return { found, data: { found, register_rows: rows.length, counts: t, open: open.map(o), needs_review: rev.map(v), note: "open = row does not start with a closing word; needs_review = row starts closed but its CURRENT text (before any HISTORY tail) still contains OPEN/BLOCKED (excerpt given: a human must read the row, it may be an open item or a historical remark); closed = no marker. Confirm with `owner <id>`." },
      lines: [`open ${t.open}, needs_review ${t.needs_review}, closed ${t.closed} of ${rows.length}`, ...open.map((r) => `OPEN ${r.token} | ${clip(oneLine(currentText(r.decision)), 200)}`), ...rev.map((r) => `REVIEW ${r.token} | ${r.marker_excerpt}`)] };
  },
  owner(ctx, { pos, opt }) {
    need(pos.length === 1, "usage: owner <id> [--full] [--all]");
    const rows = parseOwner(ctx), q = pos[0].replace(/[,;]+$/, ""), lq = q.toLowerCase();
    const tiers = [(r) => r.key === q, (r) => r.token === q, (r) => r.key.toLowerCase() === lq || r.token.toLowerCase() === lq, (r) => r.ids.some((x) => x.toLowerCase() === lq), (r) => r.key.toLowerCase().startsWith(lq)];
    let hits = [];
    for (const t of tiers) { hits = rows.filter(t); if (hits.length) break; }
    if (!hits.length) return { found: false, id: q };
    if (hits.length > 1 && !opt.all) fail(`ambiguous owner id '${q}': ${hits.length} rows (${hits.map((r) => `line ${r.line}: ${clip(r.key, 50)}`).join("; ")}); use --all or the full id`);
    const items = hits.map((r) => ({ id: r.token, key: clip(r.key, 120), tier: r.tier, marker_excerpt: r.marker_excerpt, decision: opt.full ? r.decision : clip(r.decision, 600), effect: r.effect === null ? null : opt.full ? r.effect : clip(r.effect, 300), line: r.line }));
    return { data: { found: true, items }, lines: items.map((x) => `${x.id} [${x.tier}] ${x.decision}\n  effect: ${x.effect}${x.marker_excerpt ? "\n  marker: " + x.marker_excerpt : ""}`) };
  },
  phase(ctx, { pos, opt }) {
    need(pos.length === 1, "usage: phase <id> [--full]");
    const P = ctx.roadmapData("phases"), p = P.find((x) => x.id === pos[0]);
    if (!p) return { found: false, id: pos[0] };
    const f = phaseFacts(P, p, opt.full, parseOwner(ctx));
    return { data: { found: true, ...f, warning: STATE_WARNING(P) }, lines: [`${f.id} ${f.title} | risk ${f.risk} | pre ${f.prereqs.join(",") || "-"} | state ${f.state || "(none in phases.js: UNKNOWN)"} | prereqs not known complete: ${f.prereqs_not_known_complete.join(",") || "-"}`, `owner mentions: ${f.owner_open_mentions.map((m) => m.id + "[" + m.tier + "]").join(", ") || "none"}`, "WARNING " + STATE_WARNING(P)] };
  },
  phases(ctx, { opt }) {
    const P = ctx.roadmapData("phases"), st = opt.status ? String(opt.status).toLowerCase() : "all", n = cap(opt, 60);
    need(opt.status === undefined || typeof opt.status === "string", "--status needs a value");
    let sel;
    if (st === "ready" || st === "blocked") {
      const rb = readyBlocked(P, st).map((x) => x.p.id);
      sel = (f) => rb.includes(f.id);
    } else sel = { all: () => true, merged: (f) => f.complete === true, unstated: (f) => f.state === null }[st];
    need(sel, "--status must be one of: all, merged, unstated, ready, blocked");
    const ownerRows = parseOwner(ctx);
    const all = P.map((p) => phaseFacts(P, p, false, ownerRows)).filter(sel);
    const items = all.slice(0, n).map((f) => ({ id: f.id, title: clip(f.title, 70), risk: f.risk, state: f.state ? clip(f.state, 60) : null, started: isStarted(f.state), prereqs: f.prereqs, prereqs_not_known_complete: f.prereqs_not_known_complete, owner_open_mentions: f.owner_open_mentions }));
    const fmt = (xs) => xs.map((x) => `${x.id} ${x.title} | pre ${x.prereqs.join(",") || "-"} | ${x.started ? "started" : "not started"}`);
    const warning = STATE_WARNING(P);
    return { found: all.length > 0, data: { found: all.length > 0, status: st, total: all.length, shown: items.length, items, warning }, lines: [`status ${st}: total ${all.length}`, ...(st === "ready" ? ["ready, not started:", ...fmt(items.filter((x) => !x.started)), "ready, in progress (open remainder):", ...fmt(items.filter((x) => x.started))] : fmt(items)), "WARNING " + warning] };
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
    const warning = "text search over INTEGRATION-STATUS.md, which can lag GitHub; absence here does not mean a PR does not exist";
    return { found: hits.length > 0, data: { found: hits.length > 0, query: q, total: hits.length, shown: items.length, items, warning }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `L${x.line} [${x.section}] ${x.text}`), "WARNING " + warning] };
  },
  handoff(ctx, { opt }) {
    const lines = ctx.doc("RESTART-HANDOFF.md").split(/\r?\n/);
    const title = lines.find((l) => /^#\s/.test(l));
    if (!title) fail("docs/RESTART-HANDOFF.md: no '# ' title line recognised");
    const secs = lines.map((l, i) => [l, i]).filter(([l]) => /^##\s/.test(l));
    // newest dated '## END OF SESSION YYYY-MM-DD' section by date comparison (not by position); fall back to the first '##'
    const dated = secs.map(([l, i]) => [/^##\s+END OF SESSION (\d{4}-\d{2}-\d{2})/.exec(l), l, i]).filter(([m]) => m).sort((x, y) => (x[0][1] < y[0][1] ? 1 : x[0][1] > y[0][1] ? -1 : x[2] - y[2]));
    const newest = dated.length ? [dated[0][1], dated[0][2]] : secs[0];
    const maxLines = opt["max-lines"] === undefined ? 8 : Number(opt["max-lines"]);
    need(Number.isInteger(maxLines) && maxLines > 0, "--max-lines must be a positive integer");
    let newestSection = null;
    if (newest) { const [h, i] = newest; newestSection = { heading: h.replace(/^##\s*/, ""), line: i + 1, key_lines: lines.slice(i + 1).filter((l) => l.trim()).slice(0, maxLines).map((l) => clip(oneLine(l), 200)) }; }
    const rows = parseOwner(ctx), t = tierCounts(rows);
    const data = { found: true, title: title.replace(/^#\s*/, ""), sections: secs.map(([h]) => clip(h.replace(/^##\s*/, ""), 90)), newest_section: newestSection, owner_counts: t };
    if (opt.prs) data.open_prs = openPrs(opt.repo || "salem2020s/hasm");
    return { data, lines: [data.title, `newest: ${newestSection && newestSection.heading}`, ...(newestSection ? newestSection.key_lines : []), `owner: open ${t.open}, needs_review ${t.needs_review}, closed ${t.closed}`, ...(data.open_prs && data.open_prs.items ? data.open_prs.items.map((p) => `PR ${p.number} ${p.draft ? "draft" : "ready"} ${p.head_sha} ${p.title}`) : [])] };
  },
  requirements(ctx, { pos, opt }) {
    need(pos.length >= 1, "usage: requirements <topic words> [--limit n]");
    const ws = words(pos.join(" ")), n = cap(opt, 25), R = ctx.roadmapData("requirements");
    const hits = R.filter((r) => matchAll(r.join(" "), ws));
    const items = hits.slice(0, n).map((r) => ({ id: r[0], title: clip(r[1], 140), phases: r[2], roadmap_status_unverified: REQ_STATUS[r[3]] || r[3] }));
    return { found: hits.length > 0, data: { found: hits.length > 0, total: hits.length, shown: items.length, items, warning: REQ_WARNING }, lines: [`total ${hits.length}, shown ${items.length}`, ...items.map((x) => `${x.id} | ${x.title} | phases ${x.phases.join(",")} | ${x.roadmap_status_unverified} (unverified)`), "WARNING " + REQ_WARNING] };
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
  let opt = {}, ctx = null;
  try {
    const parsed = parseArgs(argv);
    opt = parsed.opt;
    const cmd = parsed.pos.shift();
    if (!cmd || !Object.prototype.hasOwnProperty.call(commands, cmd)) fail(`unknown or missing subcommand; one of: ${Object.keys(commands).join(", ")}`);
    ctx = makeCtx(opt);
    const r = commands[cmd](ctx, { pos: parsed.pos, opt });
    const data = r.data || r;
    const found = r.found !== undefined ? r.found : data.found !== false;
    const out = { cmd, ...data, found, sources: ctx.sources() };
    const text = r.lines ? [...r.lines, ...ctx.sources().map((s) => `source ${s.source} sha256:${s.sha256} bytes:${s.bytes}`)] : null;
    process.stdout.write(opt.text && text ? text.join("\n") + "\n" : JSON.stringify(out) + "\n");
    return found ? 0 : 1;
  } catch (e) {
    const msg = e instanceof HqError ? e.message : `unexpected error: ${e && e.message}`;
    process.stderr.write(JSON.stringify({ error: msg, sources: ctx ? ctx.sources() : [] }) + "\n");
    return 2;
  }
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { main, parseDecisions, parseOwner, splitRow };
