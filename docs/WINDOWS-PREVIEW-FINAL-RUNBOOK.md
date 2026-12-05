# HASM Windows internal preview: final build runbook (for the lead; run after the merge cutoff)

INTERNAL, UNSIGNED PREVIEW. Not the official 1.0 release, not Phase 4.5, no GitHub Release, never called 1.0. Companion of `docs/WINDOWS-PREVIEW-2026-12-05.md` (the document whose placeholders step 6 fills). Nothing here changes a workflow, a protected file or any code. Commands use `gh api` (REST) and read job logs, because artifact download is blocked by the agent proxy.

Notation: `FROZEN` is the full 40-character SHA of the frozen `main` tip; `PKG` is the run id of the final package run. Set them in the shell: `FROZEN=<sha>; PKG=<id>`. `R=repos/salem2020s/hasm`.

## 0. Measured durations (read with `gh api` on 2026-12-05) and recommended cutoff

| Step | Measured | Source |
|---|---|---|
| Backend push CI on main (the slowest gate) | 17 to 24 min (4 recent runs: 19, 17, 24, 19) | `backend.yml` push runs |
| Frontend push CI / verification | 3 to 5 min / under 3 min | `frontend.yml`, `verification.yml` |
| Package run (backend 1 min 17 s, desktop 4 min 58 s, assemble 13 s) | 6 min 0 s wall (run 14: 07:04:30 to 07:10:30 UTC); run 13: 6 min 35 s | `windows-test-package.yml` runs 14 and 13 |
| Hosted smoke incl. installer smoke | 2 min 9 s (run 47499447427) | job times 08:30:30 to 08:32:35 |
| Hosted upgrade rehearsal | 3 min 3 s (run 47493562794) | job times 07:20:45 to 07:23:43 |
| Queue and dispatch latency | not measured; allow 2 to 5 min per run | assumption |

Critical path after the freeze: main push CI 25 min (incl. queue) + package 6 + smoke and rehearsal in parallel 3 + log extraction 10 + fill the document 15 = about 60 min, plus the docs PR's independent review (about 45 to 60 min, see step 7) = about 2 h in total, plus one allowed redo of package, smoke and rehearsal (about 20 min).
**Recommended cutoff (Vienna): keep 17:30 (freeze). Latest acceptable: 18:00.** From 17:30 the chain ends about 19:30 with the review, leaving over 1 h of buffer before the 20:45 stop-new and the 21:00 drain; from 18:00 it ends about 20:00 and leaves room for one redo only. After 18:00 do not start the preview; report it as not built.
Time saver (allowed, optional): dispatch the package (step 2) right after the freeze check without waiting for the backend push run, because the build is independent of it; but nothing is published (step 7) unless the push runs of FROZEN are green, and if main moves the run is discarded.

## 1. Freeze check (no mutation)

1. No merge in progress and nothing queued: `gh pr list --repo salem2020s/hasm --state open --json number,title,isDraft,mergeStateStatus,autoMergeRequest --jq '.[]|select(.autoMergeRequest!=null)'` prints nothing (auto-merge is never enabled; if it prints a PR, stop and report).
2. Main tip: `FROZEN=$(gh api $R/commits/main --jq .sha); echo $FROZEN`. Record the time and the SHA; announce "main frozen at FROZEN, no further merges" to the agents (lead action).
3. Push runs of that SHA are all finished and green: `gh api "$R/actions/runs?head_sha=$FROZEN&event=push&per_page=50" --jq '.workflow_runs[]|"\(.name) \(.status) \(.conclusion)"'`. Required: the Backend run, Frontend, Verification (and every other push workflow listed) show `completed success`; the Backend run must be present (`backend.yml`, about 20 min). Any `in_progress`: wait with sparse checks every 5 to 10 min (no loop faster than that). Any `failure`: STOP (step 8, "main red"); do not build.
4. The tip contains what you expect: `git fetch origin && git log --oneline <preliminary-sha 23361ad3>..$FROZEN` (used again in step 6). Confirm no migration was added after company 0053 / system 0044: `git ls-tree --name-only $FROZEN src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/ | tail -1` and the same for `SystemDatabase/Migrations/`. A newer number means the doc's migration statements (sections 6a, 7, 6 "-ExpectedCompanyMax 53 -ExpectedSystemMax 44") must be updated to the new numbers.

## 2. Dispatch the package

The workflow builds from the head of the dispatched ref at the moment it starts: it has no SHA input.
```
gh api -X POST $R/actions/workflows/windows-test-package.yml/dispatches -f ref=main
```
(HTTP 204, no body, no run id.) Find the run: `gh api "$R/actions/workflows/windows-test-package.yml/runs?event=workflow_dispatch&per_page=3" --jq '.workflow_runs[]|"\(.id) #\(.run_number) \(.status) \(.head_sha) \(.created_at)"'`; the newest one is `PKG`.
**Confirm `head_sha` equals `$FROZEN`.** If it differs, main moved: cancel the run (`gh api -X POST $R/actions/runs/$PKG/cancel`), go back to step 1 with the new tip (and tell the agents the freeze was broken), and discard anything built from the other SHA. Do not set `api_base_url` (empty = built-in `https://localhost:7241`, as in run 14).

## 3. Monitor (sparse)

`gh api $R/actions/runs/$PKG --jq '"\(.status) \(.conclusion)"'` after about 5 min, then every 2 to 3 min; jobs: `gh api $R/actions/runs/$PKG/jobs --jq '.jobs[]|"\(.id) \(.name) \(.status) \(.conclusion)"'`. Expected: `backend-package` (about 1 min 20 s), `desktop-package` (about 5 min, includes the installer smoke test of the workflow), then `assemble` (about 15 s). Failure: step 8.

## 4. Read the build identity from the job logs

Job logs: `gh api $R/actions/jobs/<job id>/logs` (a redirect to blob storage; it works through the proxy). Filter helper (strip the timestamp prefix and the workflow-command noise): `... | sed 's/^[0-9T:.Z-]* //' | grep -v '^.\[36'`.

| Placeholder | Where to read it | Example of the format (run 14, preliminary: NOT final) |
|---|---|---|
| Source commit | `gh api $R/actions/runs/$PKG --jq .head_sha` (must equal FROZEN) | 23361ad32c045b797e2dc1d4bc4984c0ff1daa2e |
| Run URL | `gh api $R/actions/runs/$PKG --jq .html_url` | https://github.com/salem2020s/hasm/actions/runs/47492166455 |
| Run number / version | `gh api $R/actions/runs/$PKG --jq .run_number`; version is `0.0.0-internal.<run_number>` | 14 -> 0.0.0-internal.14 |
| Build date (UTC) | `gh api $R/actions/runs/$PKG --jq .run_started_at` (date part; time of completion in `.updated_at`) | 2026-12-05 |
| Installer SHA-256 | `desktop-package` job log, line `installer <name> sha256 <hash> (Authenticode: NotSigned)` printed by `collect-package.ps1` (line 32) | 0b8992c7...d8ba |
| Backend zip SHA-256 | NOT printed by the build jobs (only artifact digests are). Read it from the hosted rehearsal or smoke preflight: line `[PASS] backend zip sha256 <hash>` (step 5), or from `backend-manifest.json` content via the same logs | 8773aaee...b907e |
| Artifact name | `HASM-WindowsTestPackage-UNSIGNED-INTERNAL_<FROZEN>` (`windows-test-package.yml` line 158) | |
| Artifact size and digest | `assemble` job log: `Final size is <bytes> bytes`, `SHA256 digest of uploaded artifact zip is <hash>`; `gh api $R/actions/runs/$PKG/artifacts --jq '.artifacts[]|"\(.name) \(.size_in_bytes) \(.digest) \(.expires_at)"'` | 112,721,294 bytes |
| File count | `assemble` log: `package SHA256SUMS.txt has 13 entries for commit <sha>` | 13 |
| Expiry | `expires_at` of the artifacts query (7 days after upload) | |

The per-file `SHA256SUMS.txt` lines are not printed by the assemble job. The two hashes the owner needs (installer and backend zip) come from the logs above; the owner verifies the extracted files with `SHA256SUMS.txt` (section 3 of the preview document). Cross-check the installer hash: it must be identical in the `desktop-package` log and in the rehearsal/smoke preflight lines.

**Retention: 7 days.** The artifacts expire at `expires_at` (for a run today, about 7 days later). The owner has no access from this environment: tell the owner the exact expiry and ask them to download from the run page (`<RUN-URL>`, Artifacts section) within the window. If the owner cannot, the lead re-dispatches (step 2) and the hashes change: the document must be refilled from the new run. Never reuse hashes of a different run.

## 5. Hosted smoke and upgrade rehearsal (run in parallel once `PKG` succeeded)

Both read the package artifact of `PKG` (artifact download inside Actions works; only this environment is blocked). The upgrade scripts exercised are those of the dispatched ref's head (record that it equals FROZEN).
```
gh api -X POST $R/actions/workflows/windows-test-smoke.yml/dispatches -f ref=main -f 'inputs[package_run_id]='$PKG -f 'inputs[run_installer_smoke]=true'
gh api -X POST $R/actions/workflows/windows-upgrade-rehearsal.yml/dispatches -f ref=main -f 'inputs[old_package_run_id]=46500916061' -f 'inputs[new_package_run_id]='$PKG
```
Run 13 is `46500916061` (commit `0a5ddfc7`); its artifacts expire 2026-12-07 about 19:58 to 20:04 UTC (`gh api $R/actions/runs/46500916061/artifacts --jq '.artifacts[]|"\(.expired) \(.expires_at)"'` must say `false`). If it is expired the rehearsal cannot run: report "rehearsal NOT RUN, old package expired".
Find each run (`...workflows/<file>/runs?event=workflow_dispatch&per_page=2`), confirm its `head_sha` equals FROZEN, monitor every 2 to 3 min (expected 2 to 4 min each, no more than 25 min).

Extract the evidence like sections 6a and 6b:
```
J=$(gh api $R/actions/runs/<run id>/jobs --jq '.jobs[0].id')
gh api $R/actions/jobs/$J/logs | sed 's/^[0-9T:.Z-]* //' | grep -E '^\[(PASS|FAIL|NOT RUN|NOT VERIFIED|WARN)\]|journal highest|restore verification|Applied migration|Migrated \(applied|audit-verify .* exit|^verified:|^seeded:' | grep -v '^.\[36' | awk '!s[$0]++'
```
Record each PASS line, every NOT RUN and NOT VERIFIED line, the migration list applied (rehearsal: `Applied migration(s): 0044` and `Migrated (applied 0048 ... 0053)`, journals before and after), the PostgreSQL version of the runner, and the installer smoke lines (`install`, `launch`, `uninstall`, `nothing-else-deleted`). Honest limits stay as written in 6a/6b (hosted runner, Administrator account, not a clean Windows 11; elevated deferred flow and DevTools page content not covered). A FAIL: step 8.

## 6. Fill the preview document (`docs/WINDOWS-PREVIEW-2026-12-05.md`, branch `docs/windows-preview-2026-12-05`)

1. Replace the placeholders of section 1: `<SOURCE-COMMIT-SHA: fill in>` (every occurrence: `grep -n 'SOURCE-COMMIT-SHA' docs/WINDOWS-PREVIEW-2026-12-05.md`), `<RUN-URL: fill in>`, `<BUILD-DATE: fill in>`, `<VERSION: fill in>` and the version rule line (run number), `<INSTALLER-SHA256: fill in>`, `<BACKEND-ZIP-SHA256: fill in>`, `<SMOKE-RUN-URL-FINAL...>`, `<REHEARSAL-RUN-URL-FINAL...>`. Replace the rehearsal and smoke sections 6a and 6b by the final-run results (keep the preliminary runs only as a one-line "earlier evidence" note, never as the baseline). Remove or mark the preliminary example hashes.
2. Re-check sections 8.1 and 8.2 against the frozen commit: `git log --oneline 23361ad3..$FROZEN` and `gh api "search/issues?q=repo:salem2020s/hasm+is:pr+is:merged+merged:>2026-12-05T07:00:00Z" --jq '.items[]|"\(.number) \(.title)"'`; for each PR merged after the preliminary build classify it (reachable, inert, permission-gated) from code, as in section 8: re-read `Hasm.Api/Company/CommercialEndpoints.cs` registrations, `PhysicalTrackProductionGateTests`, `PermissionCatalog.cs` line with `.Except(`, `ClearingEnabled` registration. Update the "later merges (#475, #500, #501, #504) are not in it" sentence with the actual list.
3. Re-check the migration facts of step 1.4 and the statements "no new runtime prerequisite" (diff of `src/backend/Hasm.Api/Program.cs`, `Hasm.Admin/Program.cs`, `scripts/windows-preview/**`, `.github/workflows/windows-*.yml` between `23361ad3` and FROZEN: `git diff --stat 23361ad3 $FROZEN -- <paths>`).
4. `verify-owner --for finish`, commit, push the branch. The lead states in the report that the numbers come from the logs of the named runs.

## 7. Publish

* Deliver the preview as: the artifact link (`<RUN-URL>`) and the filled preview document, in the lead's final report to the owner, with hashes and the expiry date. No GitHub Release, no tag, no upload elsewhere, never called 1.0 or an official release.
* The document reaches `main` only through a documentation-only PR. That PR needs an independent review (a separate agent, full diff, recorded in `docs/review-records/`) and the exact-head checks (`node tools/verify/verify-head.js --pr <n> --expect-sha <sha>` from main's copy); review cost: one reviewer agent session (about 45 to 60 min of wall time, one of the 3 allowed agents). If the budget or time does not allow it before the 21:00 drain, deliver the artifact link and the document from the branch `docs/windows-preview-2026-12-05` (pushed, no PR) in the report and say so; do not merge without the gates.
* The report to the owner lists: version, FROZEN SHA, run URL, artifact name and expiry, both hashes, smoke and rehearsal results (PASS and NOT RUN), and the known limits (unsigned, not a clean Windows 11, permissions gap of section 8.2).

## 8. Failure branches

| Situation | Action |
|---|---|
| Main moved after the freeze (run `head_sha` differs, or a later push) | Cancel; re-freeze (step 1); redo from step 2. Nothing built from another SHA is published. |
| A push run of FROZEN is red | STOP. Do not build. Fix main first (CLAUDE.md "Main CI failure"); a repair merge changes the SHA: new freeze. |
| Package run fails | Read the failed step: `gh api $R/actions/runs/$PKG/jobs --jq '.jobs[]|select(.conclusion=="failure")|{name,steps:[.steps[]|select(.conclusion=="failure").name]}'` and its log. If transient (runner, network, npm/cargo download), re-dispatch once (step 2; same SHA required). If deterministic, report to the owner with the log excerpt; no workaround, no weakened check. |
| Smoke fails | Read the failing `[FAIL]` line and step; one re-dispatch if the cause looks transient (runner), otherwise report the failure in the preview document ("hosted smoke FAILED: <line>") and tell the owner; the package may still be handed over only if the lead decides so explicitly and the document says so. |
| Rehearsal fails or old package expired | Same: one re-dispatch for transient causes; else document "upgrade rehearsal NOT RUN / FAILED" and keep the upgrade section's "NOT VERIFIED" wording. Never claim an upgrade proof without the final-run PASS lines. |
| Dispatch denied (HTTP 403/404/422) | Do not retry with other credentials or settings. Ask the owner to run `gh workflow run windows-test-package.yml --ref main` themselves (or "Run workflow" in the Actions tab, branch `main`), then continue from step 2 with the run id they report; the head_sha check still applies. |
| Artifact download not possible for the owner | Re-dispatch within 7 days; refill the document; or the owner downloads from the run page in a browser. |
| Time: after 18:00 Vienna | Do not start; report "final preview not built", with the preliminary run 14 evidence labelled preliminary. |
