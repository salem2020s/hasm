# Q-H4 owner deletion package N1: merged `local/*` branches (preparation only)

Status: NOT AUTHORIZED until the owner decides; agents never execute any deletion. Mode `int`: each head is an ancestor of the integration head, so the commit stays reachable on integration after deletion.

Evidence: `LOCAL-BRANCH-REVIEW-2.tsv`. Integration bundle `hasm-integration-20261217T1839Z.bundle` (`refs/remotes/origin/feature/batch-1-2-cloud` at 29362729ca510c42d7545bb371dc7405be8d5203), sha256 `558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c`. Deferred out of this package (open follow-ups): `local/q-l34-c1-shell`, `local/q-l36-ready-packages`. Quotes: 52 of the 52 N1/N2 rows are named or quoted in documents, but every commit is fully contained in integration, so only the branch name is lost.

## What the owner replaces (nothing else may be edited)
* `<backups>`: the folder that holds the bundle file `hasm-integration-20261217T1839Z.bundle`. The file name and the pinned sha256 below are already correct for this package.
* `<shared-clone>`: the path of the shared Local clone that contains the agent worktrees. The script must run there: the worktree guard (`git worktree list`) sees only the worktrees of the clone where it runs, and any other clone would not see them.
* Save the preflight and the group block as ONE file and run `bash retire.sh` (never paste into an interactive shell: it uses `exit`). Run `DRY=1` (default) first, then `DRY=0`.
* The pinned sha256 is the integrity guard of the bundle: `git bundle verify` checks the bundle structure and prerequisites but does not check the pack contents against a trusted hash. Never replace the sha256 value.

## Preflight (stops on any failure)
```bash
set -u
BK="<backups>"                                                   # REPLACE: the folder that holds the bundle files
SHARED="<shared-clone>"                                          # REPLACE: path of the shared Local clone (the one with the agent worktrees)
cd "$SHARED" || { echo "shared clone not found"; exit 1; }     # the worktree guard sees only worktrees of THIS clone
INTB=$BK/hasm-integration-20261217T1839Z.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$INTB" 558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c   # the pinned sha256 is the integrity guard; `git bundle verify` alone does not check the pack
git fetch origin '+refs/heads/*:refs/remotes/origin/*' || { echo "git fetch FAILED"; exit 1; }   # needed for the ancestry checks
# --- open pull requests: head AND base refs of ALL open PRs; any API or parsing problem stops the script
API="${API:-https://api.github.com}"
TMP=$(mktemp -d)
refs_of() { grep -oE '"ref": *"[^"]+"' | sed -E 's/^"ref": *"(.*)"$/\1/'; }
FIXTURE='[{"number": 1, "head": {"label": "x:fixture/head", "ref": "fixture/head"}, "base": {"label": "x:main", "ref": "fixture/base"}, "merge_commit_sha": null}]'
[ "$(printf '%s' "$FIXTURE" | refs_of | sort | tr '\n' ' ')" = "fixture/base fixture/head " ] || { echo "SELF-TEST of the PR parser FAILED"; exit 1; }
OPENREFS=""; page=1; total=0
while :; do
  code=$(curl -sS -o "$TMP/p.json" -w '%{http_code}' -H 'Accept: application/vnd.github+json' "$API/repos/salem2020s/hasm/pulls?state=open&per_page=100&page=$page") || { echo "curl FAILED"; exit 1; }
  [ "$code" = 200 ] || { echo "GitHub API answered HTTP $code: STOP"; exit 1; }
  body=$(tr -d ' \t\r\n' < "$TMP/p.json")
  case "$body" in '[]') break ;; '['*']') ;; *) echo "response is not a JSON array: STOP"; exit 1 ;; esac
  n_refs=$(refs_of < "$TMP/p.json" | wc -l); n_pr=$(grep -o '"merge_commit_sha"' "$TMP/p.json" | wc -l)
  [ "$n_pr" -gt 0 ] && [ "$n_refs" -eq $((2 * n_pr)) ] || { echo "PR parse mismatch (refs=$n_refs prs=$n_pr): STOP"; exit 1; }
  OPENREFS="$OPENREFS
$(refs_of < "$TMP/p.json")"; total=$((total + n_pr)); page=$((page + 1))
  [ "$page" -le 50 ] || { echo "more than 50 pages: STOP"; exit 1; }
done
OPENREFS=$(printf '%s\n' "$OPENREFS" | sed '/^$/d' | sort -u)
echo "open PRs: $total (head and base refs: $(printf '%s\n' "$OPENREFS" | sed '/^$/d' | wc -l))"
DRY="${DRY:-1}"                                                  # 1 = git push --dry-run only; DRY=0 for the real run
retire() {   # retire <branch> <expected-head> <main|int|hyg5>
  b=$1; sha=$2; mode=$3
  [ "$(git ls-remote origin refs/heads/$b | cut -f1)" = "$sha" ] || { echo "SKIP $b (head moved or gone)"; return; }
  printf '%s\n' "$OPENREFS" | grep -qxF "$b" && { echo "SKIP $b (open PR uses it)"; return; }
  git worktree list --porcelain | grep -qE "^(branch refs/heads/$b|HEAD $sha)\$" && { echo "SKIP $b (checked out or detached at this head in THIS clone)"; return; }
  case $mode in
    main) git merge-base --is-ancestor "$sha" origin/main || { echo "SKIP $b (not in main)"; return; } ;;
    int)  git merge-base --is-ancestor "$sha" origin/feature/batch-1-2-cloud || { echo "SKIP $b (not in integration)"; return; } ;;
    hyg5) git bundle list-heads "$HYG5" | grep -qxF "$sha refs/remotes/origin/$b" || { echo "SKIP $b (not in HYG5 bundle)"; return; } ;;
  esac
  if [ "$DRY" = 1 ]; then git push --dry-run --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; else git push --force-with-lease=refs/heads/$b:$sha origin :refs/heads/$b; fi
}
```

## Group N1-1 (17 rows; mode int)
```bash
retire local/LW-46 4f7442cda09f1a5156a4caa55fe5f4ec837972f1 int
retire local/LW-47 1d1002133b62bb0b6318f2b861220a9d89732e78 int
retire local/LW-BATCH1-v2-final 19d63e7c5711bd21f139f4db2b0feba40883044e int
retire local/LW-M1 5e1b2518f7fb48cab368187e758435adcf7c2f83 int
retire local/LW-M12 f3badbb6f0d9ab85b9469a47c7b45cc2f71fc231 int
retire local/LW-M13 6f11d60642d78ebaa3c967c757773a8ea5af89d3 int
retire local/LW-M14 b0daaab89e43310ad1b0a9fa81655c3cbc4a7b92 int
retire local/LW-M2 4b60818eb813441ee3c5fcf79ba427b60073d6ad int
retire local/LW-M3 b207218fe05d70a563e4c791073028a072f28146 int
retire local/LW-M6 761a6341ebe5a349216adea3a612c103ac57d15e int
retire local/lb-launch 3a9ee7f01521c1ef096f66258133485b8319a067 int
retire local/lb-master-03-full a6ff814d4c91a927dd26a3c530841c21f5204cb1 int
retire local/lb-next 5f15237460ae4ccb83bb3e3a6cec305f1f501d64 int
retire local/q-l22-install-os-ports 45f794f3731c1c6add1c9bda6c452465cedd3217 int
retire local/q-l30-install-atomic ba96255934b8355653c5df715e9637ca06a5bc42 int
retire local/q-l32-install-rollback 7fadd9cc4a1c1e7485521ab95ff94766a84ac111 int
retire local/q-l33-install-lows 9de41dbdab026c89b43f7c68d47abb6b27ba1b67 int
```

