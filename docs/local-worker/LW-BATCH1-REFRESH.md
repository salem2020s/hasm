# LW-BATCH1: refresh the unpublished Local branch onto Cloud's newer integration base (existing mechanisms only)

Status: documentation only. Nothing here is executed by an agent on the owner's machine, activated or authorized; the OWNER runs the lines. No new tool, script, permission or environment is introduced: it uses `git`, `install`, `cmp` and the unchanged `setup.sh` outputs, `finish.sh` and the supervised console. Verification marks: VERIFIED-FROM-SOURCE = read in the named file and line; SCRATCH-RUN = executed on Linux with the real `setup.sh`, `finish.sh` and `hasm_console_v07.py` (`supervised_setup`) against a scratch clone and a local bare "origin" (2026-12-15, Cloud VM, uid root); UNTESTED = not run on the owner's WSL/Windows machine. Everything is UNTESTED on `HASM-Worker`. The bash blocks of steps 1-7 and the rollback were additionally executed verbatim through `bash -lc` (the exact payload of the wrapper lines) with `HOME` pointing at the scratch root.

## 1. Facts from the source

| Fact | Source |
|---|---|
| The base lives in THREE places: `<root>/kit/tasks/LW-BATCH1.base` (0444, outside the clone, the authoritative copy), `<clone>/.local-worker/BASE_SHA` (untracked, hidden by `.git/info/exclude`), and Local's branch history. Allow-list: `kit/tasks/LW-BATCH1.allowed` and `.local-worker/allowed-paths.txt`. | `setup.sh:46-51` |
| `finish.sh` reads base and allow-list ONLY from the kit copy; REFUSED if the clone copy differs (`cmp -s`): "the clone's .local-worker/BASE_SHA differs from the kit copy (scope tampered)". | `finish.sh:32-34` |
| `finish.sh` also needs: clean tree (`:38`), HEAD != BASE (`:39`), BASE an ancestor of HEAD (`:40`), NO merge commit in `BASE..HEAD` (`:41`), author and committer of every commit in `BASE..HEAD` equal to `Claude Local <claude-local@hasm.invalid>` (`:42`), every path of `git diff BASE HEAD` added or modified and inside the allow-list (`:50-65`). The scope is `BASE..HEAD`, so the new base is simply excluded from the checks (a merge commit AS the base is fine). | `finish.sh` |
| The console (`supervised_setup`) refuses at START if the same two pairs differ ("REFUSED: .local-worker/BASE_SHA differs from the kit copy ... (scope tampered)"), if the kit base is not 40-hex, if the allow-list is empty, and if `.git/config` does NOT contain `no-push://disabled-for-local-worker`. During a session it re-reads the kit copy and refuses on any change ("the kit scope changed during the session"), so the console MUST be stopped for the refresh. | `hasm_console_v07.py:313-322, 346-349, 722-724` |
| The base is NOT used by the console for anything else (no BASE in the model's allowed commands; `git rev-parse HEAD`, `status`, `log`, `diff` only). The allow-list is independent of the base. | grep of the console and `submit.sh` |
| `setup.sh` copies the brief from inside the clone at setup time only (`.local-worker/TASK.md`); nothing re-reads it from the repository, so a refresh does not alter Local's brief. | `setup.sh:52` |
| There is no dry-run mode in `finish.sh`: its checks run first and it then writes a bundle into `--transfer`. Use `--transfer <scratch dir>` to run the checks and delete the bundle. | `finish.sh:18, 67-71` |
| `kit-refresh-export.sh` refreshes only `finish.sh` and `binary-policy.js` in the kit (LW-M12 specific defaults); it does not touch `.base` or the branch and is not needed here. | `kit-refresh-export.sh` |

## 2. Findings that change the procedure

1. **Merge is impossible, rebase is required.** `ASSIGNMENT-LW-BATCH1.md` section 0 says "merge `origin/main` into the Local branch, never rebase", but `finish.sh:41` refuses merge commits in `BASE..HEAD`. The only existing mechanism that works is to REBASE Local's UNPUBLISHED commits onto a new base commit and move the base marker (this document). A rebase is acceptable only while nothing has been pushed (`git ls-remote origin refs/heads/local/LW-BATCH1` empty); a published branch would need a force push (not available to the owner's token under the ruleset) or Cloud deleting the remote branch. The base line of the assignment text is superseded by this document for this one refresh (a Cloud documentation decision; this file changes no rule).
2. **`fe7d4499` alone is NOT a valid new base.** `c0f0b6fa` (`origin/docs/lw-batch1-master`) is not an ancestor of `origin/feature/batch-1-2-cloud`; the integration branch carries OLDER copies of `ASSIGNMENT-LW-BATCH1.md` and `LOCAL-STARTUP-PROMPT-BATCH1.md` and does not contain `ASSIGNMENT-LW-M15.md` and `LW-BATCH1-LAUNCH.md` (`git diff c0f0b6fa fe7d4499 --stat -- docs/local-worker`: 4 files, 88 insertions, 410 deletions). The new base must therefore be a CLOUD-MADE MERGE COMMIT of `origin/feature/batch-1-2-cloud` and `origin/docs/lw-batch1-master`, pushed to GitHub. The merge is conflict-free (SCRATCH-RUN: `git merge-tree --write-tree`, tree `5323a206b153`; the two sides share no changed path against their merge-base `e1da1789`) and its `docs/local-worker` equals `c0f0b6fa`'s (empty `git diff --stat`). Cloud creates it (the owner never needs to) and gives the SHA; call it `<NEW>`; example name of the pushed branch: `docs/lw-batch1-base2` (Cloud may choose another).
3. **`<NEW>` must be on origin and reachable by name.** Local's clone can only fetch (`setup.sh` leaves the fetch URL, the push URL is disabled); fetching needs a branch or tag name on GitHub pointing at `<NEW>` (a bare SHA fetch works only if GitHub allows reachable SHAs; use the branch). Cloud's intake also needs `<NEW>` on origin, otherwise it cannot compute `<NEW>..origin/local/LW-BATCH1` (no Cloud intake script exists in `scripts/ops` today; intake is the review of the pushed branch).
4. **File collisions: none.** Local's allow-list (76 globs, section 1 of `LW-BATCH1-LAUNCH.md`, taken verbatim) matches 0 of the 5,644 files tracked at `fe7d4499` and 0 of the 5,646 at the merged base, and 0 of the 149 paths that differ between `c0f0b6fa` and `fe7d4499` (SCRATCH-RUN with `fnmatch.fnmatchcase`, the semantics of the console and `finish.sh`). So a rebase conflict can occur only if Local has created a file that now exists in `<NEW>` (add/add) at a path that Cloud added after `c0f0b6fa`; for the current allow-list that set is empty, and step 4 below checks Local's actual added paths. `docs/api-contracts/lw-*.md` and the `Lw<N>` test folders do not exist at either commit. A commit that edits an existing file cannot pass `finish.sh` (it allows A and M but the globs match no existing path), so no content conflicts are possible.
5. **Restore the no-push marker before restarting the console.** The owner push line of `LW-BATCH1-LAUNCH.md` section 4 replaces the push URL with the GitHub URL; the console then REFUSES to start ("the clone has a push path (not prepared by setup.sh)", `:346`). SCRATCH-RUN confirmed. After every push run the restore line in step 9 (it is missing from the launch document; the smallest fix is that one line, no code change).
6. The commits are rewritten (new SHAs) but identities are kept: `git rebase` keeps the author and the committer comes from the clone's own `user.name/user.email` (the fixed `Claude Local` identity set by `setup.sh:42-43`), so `finish.sh:42` passes (SCRATCH-RUN).

## 3. Procedure (owner; console stopped; about 5 minutes)

Preconditions: Cloud gave `<NEW>` (40-hex, the merge commit) and `<NEWBRANCH>` (the GitHub branch name that points at it, for example `docs/lw-batch1-base2`) and confirmed `git ls-remote origin refs/heads/<NEWBRANCH>` prints `<NEW>`; the console is stopped (`/exit`, the window closed); NOTHING has been pushed to `local/LW-BATCH1` (step 1 checks). Local's work is committed (step 1 refuses a dirty tree: in the console say "commit everything now" BEFORE stopping it; uncommitted files are never carried over by this procedure).

PowerShell side (once per window), then the wrapper form of every step:

```
$u = (Get-Content C:\HASM\wsl\linux-user.txt -TotalCount 1).Trim()
```

Every step below is a block of bash lines for the WSL clone, followed by its single PowerShell line. The PowerShell line runs the bash block inside the `HASM-Worker` distro through `bash -lc` with the variables inline. The bash blocks use `D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks`, `NEW=<NEW>`, `NB=<NEWBRANCH>`; replace the two placeholders in BOTH forms.

**Step 1. Preflight (read only).** SCRATCH-RUN (as a script). A `REFUSED` or a non-empty `ls-remote` means stop.
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; cd $D && [ "$(git rev-parse --abbrev-ref HEAD)" = local/LW-BATCH1 ] && [ -z "$(git status --porcelain)" ] && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && cmp $K/LW-BATCH1.allowed .local-worker/allowed-paths.txt && [ -z "$(git rev-list --merges $(cat $K/LW-BATCH1.base)..HEAD)" ] && echo "LOCAL OLD=$(cat $K/LW-BATCH1.base) HEAD=$(git rev-parse HEAD) commits=$(git rev-list --count $(cat $K/LW-BATCH1.base)..HEAD)" && echo "REMOTE (must be empty): $(git -c credential.helper= ls-remote origin refs/heads/local/LW-BATCH1)"
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; cd $D && [ "$(git rev-parse --abbrev-ref HEAD)" = local/LW-BATCH1 ] && [ -z "$(git status --porcelain)" ] && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && cmp $K/LW-BATCH1.allowed .local-worker/allowed-paths.txt && [ -z "$(git rev-list --merges $(cat $K/LW-BATCH1.base)..HEAD)" ] && echo "LOCAL OLD=$(cat $K/LW-BATCH1.base) HEAD=$(git rev-parse HEAD) commits=$(git rev-list --count $(cat $K/LW-BATCH1.base)..HEAD)" && echo "REMOTE (must be empty): $(git -c credential.helper= ls-remote origin refs/heads/local/LW-BATCH1)"'
```

**Step 2. Backups (rollback material).** SCRATCH-RUN (the bundle holds the whole repository history, about 165 MB in the scratch clone; the owner may delete it after Cloud's review). Branch, a full bundle and a copy of the kit scope files (all outside the model's allow-list, nothing deleted).
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; B=~/hasm-local/backup-refresh; mkdir -p $B && cd $D && git branch backup/LW-BATCH1-pre-refresh && git bundle create $B/LW-BATCH1-pre-refresh.bundle --all && cp -p $K/LW-BATCH1.* $B/ && cp -p .local-worker/BASE_SHA $B/clone-BASE_SHA && git rev-parse HEAD > $B/old-head.txt && ls -l $B
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; B=~/hasm-local/backup-refresh; mkdir -p $B && cd $D && git branch backup/LW-BATCH1-pre-refresh && git bundle create $B/LW-BATCH1-pre-refresh.bundle --all && cp -p $K/LW-BATCH1.* $B/ && cp -p .local-worker/BASE_SHA $B/clone-BASE_SHA && git rev-parse HEAD > $B/old-head.txt && ls -l $B'
```

**Step 3. Fetch the new base (the only network step; fetch URL only).** SCRATCH-RUN (against a local origin; the HTTPS fetch from `HASM-Worker` is UNTESTED). Must print `OK <NEW>`.
```
D=~/hasm-local/LW-BATCH1; NEW=<NEW>; NB=<NEWBRANCH>; cd $D && GIT_TERMINAL_PROMPT=0 git -c credential.helper= fetch origin "$NB" && [ "$(git rev-parse FETCH_HEAD)" = "$NEW" ] && git cat-file -e "$NEW^{commit}" && echo "OK $NEW"
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; NEW=<NEW>; NB=<NEWBRANCH>; cd $D && GIT_TERMINAL_PROMPT=0 git -c credential.helper= fetch origin "$NB" && [ "$(git rev-parse FETCH_HEAD)" = "$NEW" ] && git cat-file -e "$NEW^{commit}" && echo "OK $NEW"'
```

**Step 4. Collision pre-check (read only).** SCRATCH-RUN. Lists every file Local ADDED that already exists in `<NEW>` (must print only `collisions=0`) and checks that the allow-list matches nothing in `<NEW>`'s tree.
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; OLD=$(cat $K/LW-BATCH1.base); cd $D && c=0; while IFS= read -r p; do git cat-file -e "$NEW:$p" 2>/dev/null && { echo "COLLISION $p"; c=$((c+1)); }; done < <(git diff --name-only --diff-filter=A $OLD HEAD); echo "collisions=$c"; m=0; while IFS= read -r p; do while IFS= read -r g; do case "$p" in $g) echo "ALLOW-LIST MATCHES EXISTING FILE: $p ($g)"; m=$((m+1));; esac; done < $K/LW-BATCH1.allowed; done < <(git ls-tree -r --name-only $NEW); echo "allowlist-vs-newbase matches=$m"
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; OLD=$(cat $K/LW-BATCH1.base); cd $D && c=0; while IFS= read -r p; do git cat-file -e "$NEW:$p" 2>/dev/null && { echo "COLLISION $p"; c=$((c+1)); }; done < <(git diff --name-only --diff-filter=A $OLD HEAD); echo "collisions=$c"; m=0; while IFS= read -r p; do while IFS= read -r g; do case "$p" in $g) echo "ALLOW-LIST MATCHES EXISTING FILE: $p ($g)"; m=$((m+1));; esac; done < $K/LW-BATCH1.allowed; done < <(git ls-tree -r --name-only $NEW); echo "allowlist-vs-newbase matches=$m"'
```
(The second loop runs about 5,600 x 76 `case` tests in bash: roughly a minute. The count `m` must be 0; a non-zero value means a package would silently be unable to create that file: tell Cloud before continuing.)

**Step 5. Rebase onto the new base (the only history change).** SCRATCH-RUN (3 commits, no conflicts). It replays ONLY `OLD..HEAD` (the explicit upstream is mandatory: `<NEW>` does not contain `OLD`, so a plain `git rebase <NEW>` would replay Cloud's documentation commits too). On any conflict run `git rebase --abort` (restores the old state exactly) and report to Cloud; on success it prints the new log.
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; OLD=$(cat $K/LW-BATCH1.base); cd $D && git rebase --onto $NEW $OLD && git merge-base --is-ancestor $NEW HEAD && [ -z "$(git rev-list --merges $NEW..HEAD)" ] && echo "REBASED: $(git rev-list --count $NEW..HEAD) commits on $NEW" && git log --oneline $NEW..HEAD | head -5 && git log --format='%an <%ae> | %cn <%ce>' $NEW..HEAD | sort -u
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; OLD=$(cat $K/LW-BATCH1.base); cd $D && git rebase --onto $NEW $OLD && git merge-base --is-ancestor $NEW HEAD && [ -z "$(git rev-list --merges $NEW..HEAD)" ] && echo "REBASED: $(git rev-list --count $NEW..HEAD) commits on $NEW" && git log --oneline $NEW..HEAD | head -5 && git log --format="%an <%ae> | %cn <%ce>" $NEW..HEAD | sort -u'
```
The last line must show exactly `Claude Local <claude-local@hasm.invalid> | Claude Local <claude-local@hasm.invalid>`.

**Step 6. Move the base marker (clone copy first, then the 0444 kit copy).** SCRATCH-RUN (as root; `install` replaces the read-only file by creating a new one, which a non-root owner of the directory can also do: UNTESTED as a normal user). The allow-list files are NOT touched.
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; cd $D && printf '%s\n' "$NEW" > .local-worker/BASE_SHA && install -m 0444 .local-worker/BASE_SHA $K/LW-BATCH1.base && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && cmp $K/LW-BATCH1.allowed .local-worker/allowed-paths.txt && echo "BASE=$(cat $K/LW-BATCH1.base) allowlist-lines=$(grep -vc '^[[:space:]]*$' $K/LW-BATCH1.allowed)"
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; NEW=<NEW>; cd $D && printf "%s\n" "$NEW" > .local-worker/BASE_SHA && install -m 0444 .local-worker/BASE_SHA $K/LW-BATCH1.base && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && cmp $K/LW-BATCH1.allowed .local-worker/allowed-paths.txt && echo "BASE=$(cat $K/LW-BATCH1.base) allowlist-lines=$(grep -vc "^[[:space:]]*\$" $K/LW-BATCH1.allowed)"'
```
Expected `allowlist-lines=76`.

**Step 7. Verify with `finish.sh` (it is the dry check: scope, protected set, binary policy, linear history, identity; it writes only a bundle into a scratch folder, deleted right after).** SCRATCH-RUN: before step 6 it prints `REFUSED: merge commits are not allowed (linear history only)`, after it prints `binary policy ok` and `EXPORTED bundle=... base=<NEW>`.
```
D=~/hasm-local/LW-BATCH1; T=~/hasm-local/refresh-check; bash ~/hasm-local/kit/finish.sh --dir $D --transfer $T | head -3; rm -rf $T
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; T=~/hasm-local/refresh-check; bash ~/hasm-local/kit/finish.sh --dir $D --transfer $T | head -3; rm -rf $T'
```
(The pipe to `head` may cut the printed owner hints; the first `binary policy ok` and `EXPORTED ... base=<NEW>` lines must be visible. `finish.sh` needs `node` in the distro, as for every `/finish`.)

**Step 8. Console start check (read only; the real console start performs the same `supervised_setup`).** SCRATCH-RUN (printed `OK base <NEW> allowed 76`). Alternatively just start the console with the unchanged start line of `setup.sh`/`LW-BATCH1-LAUNCH.md` section 2 (`--supervised --workdir ... --autocontinue unlimited`) and watch the first lines: it must print the header `SUPERVISED LW-BATCH1 ... allowed: ...` without `REFUSED`.
```
D=~/hasm-local/LW-BATCH1; ~/hasm-local/.venv/bin/python -I -c "import importlib.util,types,sys; sp=importlib.util.spec_from_file_location('m','$HOME/hasm-local/kit/hasm_console_v07.py'); m=importlib.util.module_from_spec(sp); sys.modules['m']=m; sp.loader.exec_module(m); s=m.supervised_setup(types.SimpleNamespace(workdir='$D')); print('OK base',s['base'],'allowed',len(s['allowed']))"
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; ~/hasm-local/.venv/bin/python -I -c "import importlib.util,types,sys; sp=importlib.util.spec_from_file_location(\"m\",\"$HOME/hasm-local/kit/hasm_console_v07.py\"); m=importlib.util.module_from_spec(sp); sys.modules[\"m\"]=m; sp.loader.exec_module(m); s=m.supervised_setup(types.SimpleNamespace(workdir=\"$D\")); print(\"OK base\",s[\"base\"],\"allowed\",len(s[\"allowed\"]))"'
```
(The scratch run used system `python3` with the same code; the venv interpreter on the owner's distro is UNTESTED. Do not use `--readiness` instead: it does not run the scope check.)

**Step 9. First (owner-assisted) push so Cloud can read `STATE.md`, `NEEDS.md` and the milestone requests.** SCRATCH-RUN of the push mechanics against a local origin; the GitHub user, token and `local/**` ruleset (`docs/LOCAL-WORKER-DIRECT-PUSH.md`) are NOT recorded as done and the push to GitHub is UNTESTED. Run it from a second WSL terminal or the same wrapper; the token is typed at the prompt (an interactive `-t` terminal is needed, so use the WSL terminal, not `--exec` with redirected input). First line once per clone (re-enables the push URL), second line each push, third line RESTORES the no-push marker (mandatory before the console is started again: finding 5 above):
```
git -C ~/hasm-local/LW-BATCH1 remote set-url --push origin https://github.com/salem2020s/hasm.git
git -C ~/hasm-local/LW-BATCH1 -c credential.helper= push origin HEAD:refs/heads/local/LW-BATCH1
git -C ~/hasm-local/LW-BATCH1 remote set-url --push origin no-push://disabled-for-local-worker
```
PowerShell, interactive (one line per bash line; `wsl.exe` without `--exec bash -lc` capturing stdin):
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'git -C ~/hasm-local/LW-BATCH1 remote set-url --push origin https://github.com/salem2020s/hasm.git'
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'git -C ~/hasm-local/LW-BATCH1 -c credential.helper= push origin HEAD:refs/heads/local/LW-BATCH1'
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'git -C ~/hasm-local/LW-BATCH1 remote set-url --push origin no-push://disabled-for-local-worker'
```
Then Cloud (not the owner) verifies: `git ls-remote origin refs/heads/local/LW-BATCH1` equals the local `git rev-parse HEAD`, and `git merge-base origin/local/LW-BATCH1 origin/<NEWBRANCH>` equals `<NEW>`. Do steps 5 and 6 BEFORE the first push: after a push the branch is published and a later rebase would be a force push.

**Step 9b. Restore (NEW, required because the new base adds a project).** The new base contains `tests/support/Hasm.D214TestComposition`, referenced by `Hasm.Infrastructure.Tests` and `Hasm.Database.IntegrationTests`. Local builds with `--no-restore`, so without a restore the test projects fail with `NETSDK1004: Assets file ... Hasm.D214TestComposition ... not found` (observed by the lead on the merged head). The helper adds no NuGet package; restoring the solution generates its assets file. Run once, after step 6 and before the console restart (the owner, as for NEEDS N-1):
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'cd ~/hasm-local/LW-BATCH1 && dotnet restore src/backend/Hasm.slnx 2>&1 | tail -4'
```
Expected: `Restored .../Hasm.D214TestComposition.csproj`. Network is needed only for packages not already in the NuGet cache.

**Step 10. Restart.** Start the console with the unchanged line of `LW-BATCH1-LAUNCH.md` section 2 on the same clone, paste the same startup prompt (section 5 of the launch file: resume from `STATE.md`). The assignment's `ASSIGNMENT-LW-BATCH1.md` section 0 text about merging `origin/main` is superseded for this refresh by this file; tell Local in the first message: "Your base was moved to `<NEW>` (rebase of your unpublished commits, see `docs/local-worker/LW-BATCH1-REFRESH.md`); your commit SHAs changed, content is identical; `git log` and `STATE.md` are the truth; never rebase or merge yourself." Local's `STATE.md` rows that quote old SHAs should be corrected by Local in its next state update (the SHAs of its commits changed; the content did not).

## 4. Rollback (SCRATCH-RUN: `reset --hard` to the backup branch restored the old three commits)

Before any push, and only with the console stopped:
```
D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; B=~/hasm-local/backup-refresh; cd $D && { git rebase --abort 2>/dev/null; true; } && git reset --hard backup/LW-BATCH1-pre-refresh && cp -p $B/clone-BASE_SHA .local-worker/BASE_SHA && install -m 0444 $B/LW-BATCH1.base $K/LW-BATCH1.base && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && git rev-parse HEAD && cat $B/old-head.txt
```
```
wsl.exe -d HASM-Worker -u $u --exec bash -lc 'D=~/hasm-local/LW-BATCH1; K=~/hasm-local/kit/tasks; B=~/hasm-local/backup-refresh; cd $D && { git rebase --abort 2>/dev/null; true; } && git reset --hard backup/LW-BATCH1-pre-refresh && cp -p $B/clone-BASE_SHA .local-worker/BASE_SHA && install -m 0444 $B/LW-BATCH1.base $K/LW-BATCH1.base && cmp $K/LW-BATCH1.base .local-worker/BASE_SHA && git rev-parse HEAD && cat $B/old-head.txt'
```
The two printed SHAs must be equal. The complete clone can also be restored from `~/hasm-local/backup-refresh/LW-BATCH1-pre-refresh.bundle` (`git clone <bundle>`). A new base created this way never removes anything: the backup branch, the bundle and the scope copies stay until the owner deletes them after Cloud's review.

## 5. If a step fails

| Symptom | Meaning | Action |
|---|---|---|
| Step 1 prints a non-empty REMOTE | the branch was already pushed | do not rebase; Cloud decides (fold `origin/local/LW-BATCH1` as is, or ask the owner to delete the remote branch) |
| Step 3 `couldn't find remote ref` or SHA mismatch | `<NEWBRANCH>` not pushed or points elsewhere | ask Cloud; nothing was changed |
| Step 4 COLLISION or matches > 0 | Cloud added a file at a path Local created or may create | stop; send the lines to Cloud (the allow-list or the files must be reconciled; an allow-list change needs a new `setup.sh` run) |
| Step 5 conflict | a path exists on both sides | `git rebase --abort`, send `git status` to Cloud |
| Step 7 `REFUSED: merge commits ...` after step 6 | step 5 not completed or the rebase used the wrong upstream | check `git log --oneline --graph -8`; rollback |
| Console `REFUSED: .local-worker/BASE_SHA differs ...` | step 6 not complete or only one copy changed | repeat step 6 |
| Console `REFUSED: the clone has a push path` | the marker was not restored after a push | step 9 third line |

## 6. NOT VERIFIED

HTTPS fetch and the token push from `HASM-Worker`; `install` over the 0444 file as the distro's normal user; the venv Python for the step 8 check; the behaviour of GitHub with respect to the `local/**` ruleset and a first push of a branch whose base is a merge commit; that Cloud's later intake and any tool that recomputes scope from the pushed branch (none exists in `scripts/ops` today) accept the new base; the real Claude Agent SDK session after the refresh. The merged base commit itself is created by Cloud (the scratch run used a stand-in merge commit with the same tree).
