# CI optimization proposal: record-only heads and PostgreSQL sharding (design, NOT implemented)

Status: PROPOSAL for owner decision. This PR changes no workflow, no protected file and no test; it merges nothing by itself. Numbers come from `docs/CI-BASELINE.md` (2026-11-29, `main` at `3a0b5a3`); code facts were read on `origin/main` `b3262ee`. Proposals are not approved requirements.

## 1. Problem (measured, from CI-BASELINE.md)

* Backend PR CI median 28.0 min; `postgres-integration` is 96-99% of it (job 27.0 min, test step 25.3 min). On a `main` push the same job runs again (about 30 min, median wall-clock 40.5 min with concurrency waiting).
* 37 of 100 Backend PR runs were triggered by a `docs(review)` head: 834 of 2277 Backend PR wall-minutes (36.6%), plus the Frontend, E2E, Desktop and Picomatch reruns that the same push triggers (path filters look at the whole PR diff, not at the new commit).
* Why record commits are structural: `check-review-record.js` binds a record to a 40-character reviewed SHA, and a commit cannot contain its own hash. The record therefore always lands in a later commit, so every independently reviewed PR gets at least one record-only head.

## 2. What the code does today (facts that constrain the design)

* `verify-head.js evaluate()`: for every manifest check whose `paths` match a file of the whole PR, the check runs of `name`, created by GitHub Actions (app id 15368), with `head_sha === headSha` must be completed/success; `skipped` never counts (a name skipped everywhere is refused); runs of an older SHA never count. Always-on checks have `paths: ["**"]`. Only the check-run list of the exact head is fetched.
* `check-review-record.js validate(text, headSha)`: the record's `Head SHA reviewed` must equal (prefix-match) the head it is given. It is not wired into any workflow; it is run by the merging agent. It cannot prove independence.
* Workflows: Backend, Frontend, Desktop, Picomatch, E2E use `pull_request` + `paths` (whole-PR diff, 3-dot) and run on every `synchronize`; concurrency `cancel-in-progress` for PRs cancels the previous head's run when a newer head is pushed, so an unfinished earlier head is never validated.
* `ci-guard.js` (judged by the BASE copy of the guard on PRs): WEAKENERS (unconditional, see 4.2) include `dotnet test ... --filter`; protected files (`PROTECTED`, `tools/verify/**`, every `*-selfhosted.yml`) need `CI_CHANGE_APPROVED=1` (label `ci-change-approved`); job-level `name:` additions and removal of a required job id are findings; registry counts may only rise.

## 3. Part A: record-only heads

### 3.1 Options evaluated

| | A1: `verify-head` accepts the heavy checks of an ancestor when ancestor..head is record-only | A2: workflow skips heavy jobs for record-only deltas |
|---|---|---|
| Decision authority | one deterministic function in protected `tools/verify` run from `main`'s copy | each of 5 workflows, running the PR's own workflow text |
| False green | none by construction: the merge decision stays in `verify-head`; GitHub statuses are not changed | a job-level `if` skip reports `skipped`, which GitHub required-status rules (if a ruleset is ever enabled; not verifiable today) treat as passing: a wrong skip decision is a false green. Also a naive `github.event.before` base is unsafe: with `cancel-in-progress` the previous head may be an unvalidated, cancelled code commit, so "delta since `before` is record-only" does not mean "validated" |
| Alone, merges the PR | yes | no: `verify-head` refuses skipped (it requires A1 anyway) |
| Saves runner minutes | no (the useless heavy run on the record head still starts) | yes |
| Saves merge latency | yes (about 28 min per record head) | yes |

Recommendation: A1 is mandatory and sufficient for the gate; A2 is an optional cost layer (A2') that may only follow A1, is fail-open (any error means "run everything"), and can never create a green that `verify-head` would accept. Safest first step: A1 alone.

### 3.2 A1 exact semantics

1. Compute today's exact-head result. If it passes, nothing changes.
2. Otherwise split the manifest: ALWAYS-ON checks (`paths` contains `**`: docs-traceability, ci-guard, secret-scan, dependency-scan, guard-selftest; about 0.8 min) and HEAVY checks (all others). The always-on checks must be green on the EXACT head, so a record file is still scanned for secrets and traceability on the head being merged. Any problem there means refusal.
3. Candidate bases: the commits of the PR (`GET pulls/{n}/commits`, first-parent chain, nearest to head first, at most 30; a PR with 250+ commits is refused). `main` commits and non-PR commits are never candidates.
4. For each candidate C, read `git diff --raw -z --no-renames --no-abbrev C head` (local git in the checkout that already runs the tool, after `git fetch origin pull/<n>/head`; the compare API has no file modes). The delta is record-only only if EVERY entry is status `A` or `M` of a regular file (mode 100644 before and after) whose path matches `^docs/review-records/[^/]+\.md$`. Any other status (deleted, type change), mode (symlink, executable), nested directory, extension, look-alike directory, rename (with `--no-renames` a rename is D plus A, so a rename into or out of the record path always contains a non-record entry), a merge that brought `main` changes (tree diff includes them), an empty or unparseable output, or a git error: STOP the walk and refuse (fail closed). Identical trees (empty delta) are record-only.
5. If the delta is record-only, evaluate the HEAVY checks on C with the same function as today (success only, GitHub Actions only, count satisfied, skipped never counts). If green: accept, and print `heavy checks taken from <C> (delta record-only)`. If not green (failed, pending, cancelled, skipped, missing) continue to the next older candidate; a non-record delta ends the walk.
6. `--expect-sha` and `gh pr merge --match-head-commit` stay bound to the exact head: only the source of the heavy results changes.

Edge cases: a record edited to hide a change (a `.md` under the record path cannot change a build, a test or the registry; the only readers of that path are docs-traceability and secret-scan, both exact-head; a code change always has a non-record path and is refused); base moved (unchanged status quo: C's checks ran on the merge ref at C's run time; the existing rule "merge `main` into the PR and repeat the exact-head gates" still applies, and a merge-of-main commit has a non-record tree delta so it requires full checks on its own SHA); force-push (the candidate list comes from the current PR commits, a rewritten history simply has other SHAs; rewriting is already forbidden by policy); CI re-run attempts (the latest check run per name is what the API lists; unchanged behaviour); a record that is deleted (refused; the merge gate needs the record to exist); several record commits in a row (walk back, each delta record-only).

### 3.3 Review-record validity on a record-only head

Define "code identity" = the tree of the commit with `docs/review-records/**` removed. A1 makes it checkable: add `--head <sha>` to `check-review-record.js`: the record's reviewed SHA R may differ from the head only when the R..head delta passes the same `isRecordOnlyDelta` rule, otherwise the existing exact match applies. So the record keeps binding the reviewed code: a later record-only head still verifies against R, and any code commit after R makes the record invalid again (a new review is required, exactly as today). The shared rule lives in one new module `tools/verify/record-delta.js` used by both tools.

### 3.4 Diff outline (all protected, owner approval needed)

* new `tools/verify/record-delta.js` (`isRecordOnlyDelta`, `parseRaw`; see Appendix);
* `tools/verify/verify-head.js`: `evaluateWithRecordDelta` (Appendix), fetch layer for candidates and raw diffs, `--input` gains `candidates`, output line states the source SHA;
* `tools/verify/check-review-record.js`: optional `--head`;
* `tools/verify/tests/record-delta.test.js` (cases in 3.6);
* `CLAUDE.md`: the Autonomous merge policy gate 2 ("exact head SHA ... any new commit ... repeats every gate") gets a precise exception: "a head whose delta from a fully validated PR commit touches only `docs/review-records/**` regular files needs the always-on checks on the exact head and the heavy checks on that commit (verify-head rule)". Without this edit the new behaviour contradicts the written policy.
* No change to `required-checks.json` or any workflow.

### 3.5 Optional A2' (cost layer, phase 2, decide after A1 has run for a while)

In Backend, Frontend, Desktop, E2E and Picomatch add a first job `delta` (about 15 s, `checks: read` permission) that runs the same `record-delta.js` against the PR commit list and the check-runs API and outputs `record_only=true` only when the nearest validated ancestor's heavy checks are green; heavy jobs get `needs: delta` and `if: ... && needs.delta.outputs.record_only != 'true'` (job ids and check names unchanged; no `name:` added, so ci-guard stays quiet). Any error or doubt outputs `false`; a label `force-full-ci` outputs `false`. Net: record-only pushes cost about 1.4 runner-min instead of about 40 (baseline section 7), non-record pushes pay about 15-20 s per workflow. Saving estimate: up to the 36.6% of Backend PR minutes plus the sibling reruns (not measured separately). Risks: skipped reports success to a future ruleset (mitigation: the `delta` job re-derives from the API, fail-open); the `delta` script comes from the PR checkout (a PR that edits `tools/verify/**` is protected and not record-only, so it always runs full). Approval: never-self-merged class (skips jobs) plus explicit owner instruction.

### 3.6 Test plan for A1 (unit tests in `tools/verify/tests/record-delta.test.js`, no network)

Exact head green (no fallback); record-only delta accepted from parent; mixed record and code refused; code only refused; rename into records, rename out of records; deleted record; modified existing record accepted; symlink (120000) and executable mode; subdirectory, `.txt`, look-alike `docs/review-records-x/`, `..` path; always-on check red or missing on head with green parent; parent heavy failure, cancelled, skipped, foreign app id; chain of two record commits (skipped middle, green older); non-record commit inside the chain stops the walk; unreadable or malformed raw diff; merge-of-main tree delta; `--expect-sha` mismatch; candidate equal to head; `parseRaw` with real `git diff -z` output (integration test using a temporary git repo: commit A, record commit B, assert `parseRaw` + rule; then rename/delete/symlink commits); `check-review-record --head` accepts R when R..head is record-only and rejects after a code commit. A prototype of 12 of these ran green locally (`node --test`, 12/12 pass; the git-repo integration test is NOT written yet).

Rollback: revert the PR; behaviour returns to exact-head only (no data or workflow state involved). Residual risk: independence of a review record is not verifiable by tools before or after this change.

## 4. Part B: sharding the PostgreSQL suite

### 4.1 Design

* Registry stays the single source: the `EXPECTED = { ... }` block in `backend.yml` (unchanged text, counts only rise).
* New `tools/verify/pg-shard.js` (protected directory) reads the registry with `parseRegistry`, sorts classes by (count descending, name), assigns them to N shards by greedy longest-processing-time (deterministic, count as the time proxy; per-class durations from the TRX `duration` attribute can later feed an optional weights file), and prints either the filter expression for shard i or the class list. Filter form: `FullyQualifiedName~Hasm.Database.IntegrationTests.<Class>.` OR-ed (the trailing dot makes the match class-exact; `SafetyGateTests` is excluded from the registry today and must be assigned to shard 1 explicitly because the TRX check ignores it). Nothing is hand-written.
* `backend.yml`: job `pg-shard` (matrix `shard: [1,2,3,4]`, `fail-fast: false`, same service container, role setup and build as today, `needs: []`) runs `dotnet test ... --filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of 4)"`, then `node tools/verify/pg-trx-check.js ... --shard i/4`, which checks exact counts for exactly that shard's classes (an unregistered class, a class of another shard, a missing class or a non-Passed outcome fails) and writes a small `shard-i.json` (shard, of, classes with counts) uploaded as an artifact. No job-level `name:` is added (matrix default names `pg-shard (1)`...).
* Aggregator keeps the job id `postgres-integration` (so `required-checks.json` and verify-head are untouched): `needs: pg-shard`, `if: always() && vars.HASM_RUNNER_MODE != 'self-hosted'`, about 30 s: fails unless `needs.pg-shard.result == 'success'` (a failed, cancelled or skipped shard fails it), then downloads `shard-*.json` and runs `pg-shard.js verify`, which requires exactly shards 1..N present once each with the same `of`, the classes partitioned exactly (union equals the registry, no class twice, no class missing), and the summed counts equal to the registry total. The step title count ("Verify all N PostgreSQL tests ...") moves to the aggregator and keeps counting the registry total.
* The self-hosted twin `backend-selfhosted.yml` is not touched (guarded file; it has its own, already different registry and is skipped on hosted runs).

### 4.2 The ci-guard approval requirement (read from the code)

`WEAKENERS` includes `dotnet\s+test[\s\S]{0,400}?--filter`, and the finding is raised when occurrences INCREASE versus the base, unconditionally: `CI_CHANGE_APPROVED` is consulted only for (a) decreasing test inventories and (b) protected files. There is no approval flag or file that overrides a WEAKENER, and `backend.yml` is not protected. Consequences:

1. Adding `--filter` to `backend.yml` fails `ci-guard` even with the label `ci-change-approved`.
2. The sanctioned route is to change `tools/verify/ci-guard.js` (protected: label plus the owner's explicit instruction) so that exactly one sanctioned form is exempt: `--filter "$(node tools/verify/pg-shard.js filter --shard ... --of ...)"` (every other `--filter` stays a finding), plus a guard rule that the registry-derived selection tool exists and `postgres-integration` still depends on every shard.
3. On a PR the BASE copy of the guard judges the change, so the guard change and the `backend.yml` change must be TWO sequential PRs: B1 (guard + `pg-shard.js` + tests, merged with owner approval) then B2 (`backend.yml`), judged by the new guard.
4. Do not hide the filter (for example in a `.runsettings` file): that evades a guard and is a workaround.

### 4.3 Estimated gain and cost (from the single-sample baseline: 27.0 min job, setup about 1.7 min: checkout 4 s, container 13 s, restore 16 s, build 61 s, role setup; test 25.3 min)

| Shards | Wall-clock (setup + test/N x 1.15 imbalance + aggregator) | Total runner minutes |
|---|---|---|
| 1 (today) | about 27 | about 27 |
| 3 | about 12 to 14 | about 32 (+5) |
| 4 | about 10 to 12 | about 34 (+7) |

Total compute is roughly the same to slightly higher (about +20% at 4 shards: each shard repeats about 1.7 min of setup plus the 0.5 min aggregator); wall-clock halves or better. The same gain applies to every `main` push and shortens the `main` concurrency queue. Not measured: per-class durations, test-internal parallelism, and whether tests are CPU-bound enough to scale linearly; the first sharded run reports the real per-shard times, and N is a one-line change. Recommendation: N=4.

### 4.4 Test plan and risks

Unit tests (`tools/verify/tests/pg-shard.test.js`): partition covers every class exactly once for N=1..8; deterministic output; adding a class changes only the assignment, never loses it; filter strings are class-exact (no prefix collision between `CashAccountTests` and `CashAccountAccessTests`); aggregator refuses a missing shard, a duplicated shard, a class on two shards, a class on none, a count mismatch, a mixed `of`; `pg-trx-check --shard` refuses another shard's class and a non-Passed outcome; ci-guard tests: the sanctioned form passes, a plain `--filter` or a modified selection command is still a finding. Then one real CI run compared with the baseline (class counts per shard sum to 1968).
Risks: imbalance (fixable by weights); every shard has an isolated disposable cluster (own service container), so no cross-shard interference; a class that needs another class's side effects would fail visibly (not expected: each test creates disposable databases); hosted concurrency limits; aggregator `if: always()` must not turn a skipped matrix into success (guarded by the `result` check).
Rollback: revert B2 (single job again); B1 is inert without B2.

## 5. Part C: listed, not designed

* Merge the self-hosted twins into the hosted workflows with a runner-mode matrix (removes 4-5 skipped runs per push; guarded files plus `required-checks.json` semantics; low benefit).
* Picomatch dedupe (frontend `npm test` and Windows installer build repeat Frontend/Desktop work; removing a required job or test is never-self-merged).
* Path filter on the `main` push (8 of 24 Backend `main` pushes were docs-only). HELD until merge-ref equivalence is shown. Evidence that would demonstrate it: (1) a PR-time check `merge-result` that merges the PR head into the CURRENT `main` tip, runs the same required checks, records both SHAs in its output, and is re-run (or re-demanded by `verify-head`) whenever `main` moves, so the tested tree is the tree that merging produces; (2) for at least 20 consecutive merges the tree hash of the tested merge result equals the tree of the resulting `main` commit; (3) zero cases where `main` push failed after a green `merge-result`, or each such case explained as flaky infrastructure; (4) the up-to-date-before-merge rule or a merge queue is verifiably active (not verifiable with current tools). Only then may `main` push CI be reduced to build verification plus smoke; until then CLAUDE.md keeps every `main` check.

## 6. Owner approvals needed (consolidated)

1. A1: explicit instruction for a PR changing protected `tools/verify/**` (`verify-head.js`, `check-review-record.js`, new `record-delta.js`, tests) with label `ci-change-approved`, and for the matching `CLAUDE.md` gate-2 edit; independent full-diff review; not self-merged.
2. B1: explicit instruction for the PR changing protected `tools/verify/ci-guard.js` (sanctioned shard filter form) and adding `pg-shard.js`/`pg-trx-check.js --shard` with label `ci-change-approved`.
3. B2: owner confirmation for restructuring the required `postgres-integration` job (`backend.yml`, not protected, but never-self-merged class when jobs are skipped or restructured), after B1 is merged.
4. A2' (optional, later): explicit instruction (skips jobs in five workflows).
5. Part C items: nothing now.

## 7. Recommended order

A1 (gate, no runtime change) in parallel with B1; then B2; observe; then decide A2'. The two parts are independent.

## Appendix: A1 prototype (patch text only; not in the repository; the 12 listed unit tests passed locally)

`tools/verify/record-delta.js` (new):

```js
"use strict";
// Prototype (appendix of docs/CI-OPTIMIZATION-PROPOSAL.md). Pure functions; the fetch layer supplies entries from `git diff --raw -z --no-renames --no-abbrev <C> <head>`.
const RECORD = /^docs\/review-records\/[^/]+\.md$/;
/** entries: [{status, path, oldMode, newMode}] or anything else (unreadable). True only when EVERY entry is an added/modified regular .md file directly under docs/review-records/. */
function isRecordOnlyDelta(entries) {
  if (!Array.isArray(entries)) return false;
  return entries.every(e => e && (e.status === "A" || e.status === "M") && RECORD.test(e.path || "") && e.newMode === "100644" && (e.status === "A" || e.oldMode === "100644"));
}
/** Parses `git diff --raw -z --no-renames` output; returns null on any malformed input (fail closed). */
function parseRaw(z) {
  const parts = String(z).split("\0"); if (parts.pop() !== "") return null; const out = [];
  for (let i = 0; i < parts.length; i += 2) {
    const m = /^:(\d{6}) (\d{6}) [0-9a-f]{40} [0-9a-f]{40} ([A-Z])$/.exec(parts[i]); if (!m || parts[i + 1] === undefined) return null;
    out.push({ oldMode: m[1], newMode: m[2], status: m[3], path: parts[i + 1] });
  }
  return out;
}
module.exports = { isRecordOnlyDelta, parseRaw, RECORD };
```

`tools/verify/verify-head.js` (addition after `evaluate`, exported):

```js
// added to tools/verify/verify-head.js (after evaluate)
const { isRecordOnlyDelta } = require("./record-delta.js");
/** candidates: PR commits, nearest first, each {sha, entries} = raw diff <sha>..head. Cheap always-on checks (manifest paths containing "**") must be green on the EXACT head;
 *  path-filtered (heavy) checks may be taken from the nearest ancestor whose delta to the head is record-only. Any non-record delta, merge-induced change or unreadable diff stops the walk (fail closed). */
function evaluateWithRecordDelta(inp) {
  const exact = evaluate(inp);
  if (exact.length === 0) return { problems: [], via: null };
  const split = f => ({ checks: inp.manifest.checks.filter(c => f(c.paths.includes("**"))) });
  if (evaluate({ ...inp, manifest: split(a => a) }).length) return { problems: exact, via: null };
  const heavy = split(a => !a);
  for (const c of inp.candidates || []) {
    if (c.sha === inp.headSha) continue;
    if (!isRecordOnlyDelta(c.entries)) break;
    if (evaluate({ ...inp, headSha: c.sha, expectSha: null, manifest: heavy }).length === 0) return { problems: [], via: c.sha };
  }
  return { problems: exact, via: null };
}
```

Tests (excerpt of the prototype `rd.test.js`; the first lines load the patch text for the prototype run and become a plain `require` in the real file):

```js
const base = { headSha: H, files: ["src/a.cs", "docs/review-records/PR-1.md"], manifest };
const ok = (checkRuns, candidates, extra = {}) => evaluateWithRecordDelta({ ...base, checkRuns, candidates, ...extra });
const cheap = [run("secret-scan", H)], heavyP = run("postgres-integration", P);

test("exact head green: no fallback", () => assert.strictEqual(ok([run("postgres-integration", H), ...cheap], []).via, null));
test("record-only delta: heavy accepted from the parent, cheap on head", () => { const r = ok([...cheap, heavyP], [{ sha: P, entries: [rec()] }]); assert.deepStrictEqual([r.problems.length, r.via], [0, P]); });
test("code in the delta (mixed with a record) fails", () => assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [rec(), { status: "M", path: "src/a.cs", oldMode: "100644", newMode: "100644" }] }]).problems.length));
test("rename into records (D src + A record) and out of records fail", () => {
  assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [{ status: "D", path: "src/a.cs", oldMode: "100644", newMode: "000000" }, rec()] }]).problems.length);
  assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [{ status: "D", path: "docs/review-records/PR-1.md", oldMode: "100644", newMode: "000000" }, { status: "A", path: "src/b.cs", oldMode: "000000", newMode: "100644" }] }]).problems.length);
});
test("a deleted record, a symlink, a subdirectory, a non-md file and a look-alike directory fail", () => {
  for (const e of [{ status: "D", path: "docs/review-records/PR-1.md", oldMode: "100644", newMode: "000000" }, { ...rec(), newMode: "120000" }, rec("docs/review-records/x/y.md"), rec("docs/review-records/a.txt"), rec("docs/review-records-x/a.md"), rec("docs/review-records/../src/a.md"), { ...rec("docs/review-records/PR-1.md", "M"), oldMode: "120000" }])
    assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [e] }]).problems.length, JSON.stringify(e));
});
test("modifying an existing record is allowed", () => assert.strictEqual(ok([...cheap, heavyP], [{ sha: P, entries: [rec("docs/review-records/PR-1.md", "M")] }]).via, P));
test("a failing, cancelled, skipped or foreign-app heavy check on the parent is not accepted", () => {
  for (const r of [run("postgres-integration", P, "failure"), run("postgres-integration", P, "cancelled"), run("postgres-integration", P, "skipped"), { ...heavyP, appId: 1 }])
    assert.ok(ok([...cheap, r], [{ sha: P, entries: [rec()] }]).problems.length);
});
test("a missing or red always-on check on the exact head fails even with a green parent", () => {
  assert.ok(ok([heavyP], [{ sha: P, entries: [rec()] }]).problems.length);
  assert.ok(ok([run("secret-scan", H, "failure"), heavyP], [{ sha: P, entries: [rec()] }]).problems.length);
});
test("a chain of record commits walks back to the validated ancestor; a code commit in the chain stops the walk", () => {
  const runs = [...cheap, run("postgres-integration", P, "skipped"), run("postgres-integration", Q)];
  assert.strictEqual(ok(runs, [{ sha: P, entries: [rec()] }, { sha: Q, entries: [rec(), rec("docs/review-records/PR-2.md")] }]).via, Q);
  assert.ok(ok(runs, [{ sha: P, entries: [rec()] }, { sha: Q, entries: [rec(), { status: "M", path: "src/a.cs", oldMode: "100644", newMode: "100644" }] }]).problems.length);
});
test("an unreadable or malformed diff and a merge that brought main changes fail closed", () => {
  assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: null }]).problems.length);
  assert.strictEqual(parseRaw(":100644 100644 xx yy M\0a\0"), null);
  assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [rec(), { status: "M", path: "src/from-main.cs", oldMode: "100644", newMode: "100644" }] }]).problems.length);
});
test("expect-sha mismatch and a candidate equal to the head are refused", () => {
  assert.ok(ok([...cheap, heavyP], [{ sha: P, entries: [rec()] }], { expectSha: "c".repeat(40) }).problems.length);
  assert.ok(ok([...cheap, run("postgres-integration", H, "failure")], [{ sha: H, entries: [] }]).problems.length);
});
test("parseRaw reads git -z --raw output", () => {
  const z = ":000000 100644 " + "0".repeat(40) + " " + "1".repeat(40) + " A\0docs/review-records/PR-1.md\0";
  assert.ok(isRecordOnlyDelta(parseRaw(z))); assert.strictEqual(isRecordOnlyDelta(parseRaw("")), true);
});
```
