# R-REG exact final diff for the owner's authorization (PR #707, D-543)

Status: prepared for the owner's exact-diff authorization and owner-applied `ci-change-approved` label. NOTHING is authorized yet; no agent applies the label. Independent final-head review follows. The head SHA is the PR head (this document is part of it; the numbers below exclude this file).

## 1. Files changed against `origin/main` (additions / deletions, excluding this document)
| File | + | - | Protected |
|---|---|---|---|
| `tools/verify/ci-guard.js` | 57 | 1 | yes |
| `tools/verify/tests/registry-bookkeeping.test.js` | 167 | 0 | yes (`tools/verify/**`) |
| `CLAUDE.md` (one bullet under "Development efficiency ... CI strategy") | 1 | 0 | yes |
| `docs/CLAUDE-OPERATIONS-REFERENCE.md` (new section 7) | 7 | 0 | yes |
| `docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md` (section 7 added, B and D clarified) | 5 | 2 | no |
No workflow, `required-checks.json`, CODEOWNERS or allow-list file is changed. The CLAUDE.md bullet and operations-reference section 7 are the text quoted in `git diff origin/main -- CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md` (additions only, no deletion).

## 2. Nature of the change
`registryBookkeeping` is a positive classification and a report line. It never returns a finding and `run()` is unchanged: every existing rule (lowered count, removed class, decreased total, duplicate or unparseable entry, header versus sum, golden template, protected-file flag) stays byte for byte. The only behaviour change in the CLI is one informational stdout line when the guard has no findings and the edit is bookkeeping. Since the last review one tightening was added: an added class with a count below 1 is not classified as bookkeeping.

## 3. What the guard accepts and rejects (classification), with the proving test (all in `tools/verify/tests/registry-bookkeeping.test.js`)
| Case | Result | Test |
|---|---|---|
| new class + raised count + header equal to the registry sum | bookkeeping, reported; `run()` has no finding | "a registry-only edit (new class, raised count, header) is classified ..." |
| same on a copy of the real backend.yml | bookkeeping | "a synthetic bookkeeping edit of a copy of the REAL backend.yml ..." |
| added comment line inside the registry block next to an added class | bookkeeping | "an ADDED comment line next to an added class is accepted ..." |
| comment re-worded / removed / comment-only addition | not bookkeeping | same test; "adversarial: a comment-only addition ..." |
| header not equal to the registry sum | not bookkeeping | "an added class with a header that differs ..." |
| header-only raise (no class, no count) | not bookkeeping | "adversarial: a comment-only addition, a header-only raise ..." |
| lowered count; removed class | not bookkeeping AND a finding from the existing rule | "a lowered count and a removed class ..." |
| lowered count combined with a raised count (sum unchanged) | not bookkeeping AND a finding | "adversarial: a lowered count combined with a raised count ..." |
| duplicate key (against existing class or repeated line) | not bookkeeping AND a finding | "adversarial: a duplicate key ..." |
| added class with count 0 | not bookkeeping | "adversarial: a class added with count 0 ..." |
| reordered entries; changed carrier text; non-ASCII | not bookkeeping | "reordered entries, a changed carrier text and non-ASCII ..." |
| comment smuggling: `# runs-on: ...` text inside the block is inert (literal block scalar; everything outside the block proven identical); closing the block, a comment or `continue-on-error` outside the block | inside: bookkeeping (inert data); outside or block-closing: not bookkeeping | "adversarial: comment smuggling ..." |
| whitespace tricks: trailing space, tab, tab indent, short indent, NBSP, blank added line | not bookkeeping | "adversarial: whitespace tricks ..."; blank line in the comment-only test |
| registry edit combined with another hunk (command, runner, name, `needs:`) | not bookkeeping; no new finding (option (ii)) | "a hunk outside the registry ..."; "adversarial: a valid registry edit combined with another workflow change ..." |
| registry-looking line outside the block | not bookkeeping | "a registry-looking line placed outside the registry block ..." |
| line-ending rewrite | not bookkeeping | "a whole-file line-ending rewrite ..." |
| unrelated edit | not bookkeeping | "an unrelated edit outside the registry ..." |
| owner flag set | `run()` clean (label path unchanged) | "with the owner flag set ..." |
| CLI prints the line only when there are no findings | as stated | "the CLI prints the classification only when ..." |

Known, accepted limit: comment text inside the registry block is not content-checked (any `# ...` text of printable ASCII). It is inert data of the literal block and everything outside the block is pinned by the golden template and the rules above. ci-guard checks nothing about discovery or execution; that evidence comes from the Backend workflow run (pg-shard discover, check-shard, verify) on the same head.

## 4. Verification executed at the final head
- `node --test tools/verify/tests/*.test.js`: 235 tests, 234 pass, 0 fail, 1 skipped (the skip pre-exists on main; not introduced here).
- `CI_CHANGE_APPROVED=1 node tools/verify/ci-guard.js --base origin/main`: no weakening found (the flag is needed because the PR changes protected files).
- `node tools/verify/check-qa.js`: OK.
- Hosted CI on the head: see the PR.

## 5. Full diff of `tools/verify/ci-guard.js` against `origin/main`
```diff
diff --git a/tools/verify/ci-guard.js b/tools/verify/ci-guard.js
index 083e9beb..c76ad080 100644
--- a/tools/verify/ci-guard.js
+++ b/tools/verify/ci-guard.js
@@ -6,6 +6,7 @@
 //  * the number of test attributes/cases (PostgreSQL/xUnit, frontend, Playwright) decreases, or skipped/ignored/focused tests are added;
 //  * the ONE sanctioned selection form `--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of N)"` is exempt in backend.yml only (it needs tools/verify/pg-shard.js and a postgres-integration job that depends on pg-shard); every other --filter is a finding;
 //  * protected verification files (this guard, the check manifest, the secret allow list, the verification workflow, CODEOWNERS) change without the owner approval flag (env CI_CHANGE_APPROVED=1, set from an owner label).
+//  * R-REG (informational, never a finding; owner decision DP-02): a diff of backend.yml made only of registry entry lines, comments inside the registry block and the carrier title is reported as a registry bookkeeping edit (registryBookkeeping).
 // Limits (documented, not hidden): without a GitHub ruleset that requires these checks nothing enforces them at merge time; label approval is not bound to a commit.
 // Usage: node tools/verify/ci-guard.js --base <git ref> [--root <dir>]   Exit 0 = clean, 1 = findings.
 "use strict";
@@ -459,6 +460,60 @@ const countMatches = (text, res) => res.reduce((n, re) => n + ((text.match(re) |
 function pathFilters(text) { return [...norm(text).matchAll(/paths\s*:\s*\[([^\]]*)\]/g)].flatMap(m => m[1].split(",").map(s => s.trim().replace(/^["']|["']$/g, "")).filter(Boolean)); }
 const jobLevelNames = text => (norm(text).match(/^    name\s*:/gm) || []).length;
 
+// ---- R-REG (owner decision DP-02, 2026-12-10; docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md option (ii)) ----
+// A POSITIVE classification, not a restriction: it documents and tests what a routine registry bookkeeping edit of backend.yml looks like. It never produces a finding; every rule above and below stays byte for byte.
+// An edit is "registry bookkeeping" only when the whole diff of backend.yml (base against the working tree, zero context lines; in CI the tree is the merge ref and the base is origin/main, so this equals base...HEAD, and on a stale
+// local base the result can only become false) consists of registry entry lines, ADDED comment lines inside the EXPECTED block and the registry carrier step title, every changed line sits at its exact position (old lines inside
+// the old block, new lines inside the new block), at least one class is added or one count raised, nothing is removed, lowered, reordered or re-worded, only printable ASCII is present, the carrier text is the base's and the carrier title equals the registry sum.
+// A whole-file rewrite or line-ending change is one large diff and is therefore not bookkeeping. ci-guard checks NOTHING about discovery or execution: the added or raised count must be verified in the Backend workflow run on the same head (pg-shard discover: class set and upper bound; check-shard and verify: exact TRX count).
+const REG_LINE = /^ {14,}(?:# .*|"[A-Za-z0-9_]+": \d+(?:, "[A-Za-z0-9_]+": \d+)*,?(?: # .*)?)$/;
+const REG_CARRIER = /^( +(?:- )?name: Registry of the expected PostgreSQL test counts \()(\d+)( tests, checked per class by the gates above\))$/;
+function registryRegion(text) {
+  const lines = text.split("\n"); const s = lines.findIndex(l => /^\s*EXPECTED\s*=\s*\{\s*$/.test(l)); if (s < 0) return null;
+  const e = lines.findIndex((l, i) => i > s && /^\s*\}\s*$/.test(l)); if (e < 0) return null;
+  const c = lines.map((l, i) => (REG_CARRIER.test(l) ? i + 1 : -1)).filter(i => i > 0);
+  return { first: s + 2, last: e, carrier: c.length === 1 ? c[0] : null, carrierCount: c.length === 1 ? Number(REG_CARRIER.exec(lines[c[0] - 1])[2]) : null };   // 1-based, entries are first..last
+}
+/** { bookkeeping, reasons, classesAdded, countsRaised, headerFrom, headerTo, summary } for backend.yml against <base>; bookkeeping is false for no change, any other kind of change or any inconsistency. */
+function registryBookkeeping(root, base) {
+  const res = { bookkeeping: false, reasons: [], classesAdded: [], countsRaised: [], headerFrom: null, headerTo: null, summary: "" };
+  const no = r => { res.reasons.push(r); return res; };
+  const oldText = showBase(root, base, BACKEND_WF); const p = path.join(root, BACKEND_WF);
+  if (oldText === null || !fs.existsSync(p)) return no("backend.yml missing on the base or in the tree");
+  const newText = fs.readFileSync(p, "utf8");
+  if (oldText === newText) return no("backend.yml is unchanged");
+  if (/\r/.test(oldText + newText)) return no("a carriage return is present (whole-file or line-ending rewrite)");
+  if (badChars(oldText) || badChars(newText)) return no("a character other than printable ASCII is present");
+  const bo = parseRegistry(oldText), bn = parseRegistry(newText), ro = registryRegion(oldText), rn = registryRegion(newText);
+  if (!bo || !bn || !ro || !rn || bn.errors.length || bo.errors.length) return no("the registry block of the base or of the head could not be read");
+  let diff; try { diff = git(root, ["diff", "--no-renames", "--no-color", "-U0", base, "--", BACKEND_WF]); } catch { return no("the diff could not be computed"); }
+  let oldNo = 0, newNo = 0, changed = 0;
+  for (const l of diff.split("\n")) {
+    const h = /^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@/.exec(l);
+    if (h) { oldNo = Number(h[1]); newNo = Number(h[2]); continue; }
+    if (!/^[-+]/.test(l) || /^(?:\+\+\+|---) /.test(l)) { if (/^(?:new file|deleted file|old mode|new mode|similarity|rename|Binary)/.test(l)) return no(`unexpected diff header: ${l.slice(0, 40)}`); continue; }
+    const body = l.slice(1); changed++;
+    const r = l[0] === "-" ? ro : rn; const at = l[0] === "-" ? oldNo++ : newNo++;
+    const inBlock = at >= r.first && at <= r.last;
+    if (inBlock && l[0] === "-" && /^\s*#/.test(body)) return no("a registry comment line was removed or re-worded (only added comment lines are accepted)");
+    if (inBlock ? !REG_LINE.test(body) : !(REG_CARRIER.test(body) && at === r.carrier)) return no(`a changed line is outside the registry block or not a registry line: ${JSON.stringify(body.slice(0, 60))}`);
+  }
+  if (!changed) return no("no changed lines");
+  for (const [k, v] of Object.entries(bo.map)) { if (!(k in bn.map)) return no(`class ${k} was removed`); if (bn.map[k] < v) return no(`count of ${k} was lowered`); if (bn.map[k] > v) res.countsRaised.push(k); }
+  res.classesAdded = Object.keys(bn.map).filter(k => !(k in bo.map));
+  if (!res.classesAdded.length && !res.countsRaised.length) return no("no class was added and no count was raised");
+  if (res.classesAdded.some(k => !(bn.map[k] > 0))) return no("an added class has a count below 1 (a class without tests is not bookkeeping)");
+  const newOrder = Object.keys(bn.map).filter(k => k in bo.map); if (Object.keys(bo.map).some((k, i) => newOrder[i] !== k)) return no("existing registry entries were reordered");
+  const carrierOf = t => REG_CARRIER.exec(t.split("\n").find(l => REG_CARRIER.test(l)) || ""); const po = carrierOf(oldText), pn = carrierOf(newText);
+  if ((po && po[1] + po[3]) !== (pn && pn[1] + pn[3])) return no("the carrier step title text changed beyond the count");
+  const sum = o => Object.values(o).reduce((a, b) => a + b, 0);
+  res.headerFrom = ro.carrierCount; res.headerTo = rn.carrierCount;
+  if (rn.carrier !== null && rn.carrierCount !== sum(bn.map)) return no(`the registry carrier title says ${rn.carrierCount}, the registry totals ${sum(bn.map)}`);
+  res.bookkeeping = true;
+  res.summary = `registry bookkeeping edit: ${res.classesAdded.length} classes added, ${res.countsRaised.length} counts raised, header ${res.headerFrom === null ? "n/a" : res.headerFrom}->${res.headerTo === null ? "n/a" : res.headerTo}, registry total ${sum(bo.map)}->${sum(bn.map)}, discovery and execution are NOT checked by ci-guard: verify the Backend workflow (pg-shard discover, check-shard, verify) on the same head`;
+  return res;
+}
+
 function run(root, base, env = process.env) {
   const findings = [];
   const changed = [...new Set(git(root, ["diff", "--no-renames", "--name-only", `${base}...HEAD`]).split("\n").concat(git(root, ["diff", "--no-renames", "--name-only"]).split("\n")).filter(Boolean))];
@@ -537,13 +592,14 @@ function run(root, base, env = process.env) {
   return findings;
 }
 
-module.exports = { concurrencyFindings, mergeGateFindings, GATE_WF, pgJobsTemplate, GOLDEN_FILE, run, parseRegistry, jobNames, stripComment, pathFilters };
+module.exports = { registryBookkeeping, concurrencyFindings, mergeGateFindings, GATE_WF, pgJobsTemplate, GOLDEN_FILE, run, parseRegistry, jobNames, stripComment, pathFilters };
 
 if (require.main === module) {
   const a = process.argv.slice(2); const get = k => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : null; };
   const base = get("--base"); const root = path.resolve(get("--root") || ".");
   if (!base) { console.error("usage: ci-guard.js --base <ref> [--root <dir>]"); process.exit(2); }
   const findings = run(root, base);
+  try { if (!findings.length) { const rb = registryBookkeeping(root, base); if (rb.bookkeeping) console.log("CI guard: " + rb.summary); } } catch { /* informational only */ }
   if (findings.length) { console.error("CI GUARD FAILED:\n - " + findings.join("\n - ")); process.exit(1); }
   console.log("CI guard: no weakening of verification found against " + base);
 }
```
