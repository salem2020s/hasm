# Q-H4 owner deletion package N2: further merged `local/*` branches (preparation only)

Status: NOT AUTHORIZED until the owner decides; agents never execute any deletion. Mode `int`.

Evidence: `LOCAL-BRANCH-REVIEW-2.tsv` (integration 0b5307b372aaca877d233cb3603b764616593e4a). Excluded: `local/q-l37-*`, `local/q-l39-*`, `local/q-l40-*`, `local/q-h4-*`, worktree branches, non-integration branches, review branches not fully integrated, and (deferred, open follow-ups) `local/q-l34-c1-shell` and `local/q-l36-ready-packages`. Integration bundle `hasm-integration-20261217T1908Z.bundle`, sha256 `d46914c0f658b76eacaf77e38c22f9fd3994951025a11ba350c77a36784120e8`. Same quote statement as N1 (52 of 52 N1/N2 rows quoted, all fully contained in integration). Several rows are only hours old: the expected-head lease refuses any branch that moves after this list.

## What the owner replaces (nothing else may be edited)
* `<backups>`: the folder that holds the bundle file `hasm-integration-20261217T1908Z.bundle`. The file name and the pinned sha256 below are already correct for this package.
* `<shared-clone>`: the path of the shared Local clone that contains the agent worktrees. The script must run there: the worktree guard (`git worktree list`) sees only the worktrees of the clone where it runs, and any other clone would not see them.
* Save the preflight and the group block as ONE file and run `bash retire.sh` (never paste into an interactive shell: it uses `exit`). Run `DRY=1` (default) first, then `DRY=0`.
* The pinned sha256 is the integrity guard of the bundle: `git bundle verify` checks the bundle structure and prerequisites but does not check the pack contents against a trusted hash. Never replace the sha256 value.

## Preflight (stops on any failure)
```bash
set -u
BK="<backups>"                                                   # REPLACE: the folder that holds the bundle files
SHARED="<shared-clone>"                                          # REPLACE: path of the shared Local clone (the one with the agent worktrees)
cd "$SHARED" || { echo "shared clone not found"; exit 1; }     # the worktree guard sees only worktrees of THIS clone
INTB=$BK/hasm-integration-20261217T1908Z.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$INTB" d46914c0f658b76eacaf77e38c22f9fd3994951025a11ba350c77a36784120e8   # the pinned sha256 is the integrity guard; `git bundle verify` alone does not check the pack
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

## Group N2-1 (35 rows; mode int)
```bash
retire local/q-h1-recover-rp05 1c2ad5e005f9682150bbd8c3b1f01b1ae5dab54d int
retire local/q-h1-recover-rp11 6c2f41502b37385072871483b3d50922fd93ae4b int
retire local/q-h1-recover-rp12 8786efcf29dfe95addeae087700aa332a789d45e int
retire local/q-h2-consolidation e7a9f338c74ac6c315b77b88f12952b75d5a7583 int
retire local/q-h3-retirement 5c66b625e00e8609c154091fd96070270efc1014 int
retire local/q-l1-acceptance-pg d6219665f066977562364408059b8c28cd984434 int
retire local/q-l11-ops-adapters 6c1f66debb773ef7571fbb8e5f9cfd84b542efb1 int
retire local/q-l12-admin-guides b971b881c60da7f37f85307931a8e01bdfa438a2 int
retire local/q-l14-fix-dotseg 3542f0255f00e213e7bd0865603ec18c1634c14b int
retire local/q-l14-frontend-completion 97b9603e09e38db979b8906ad82119b42285a14b int
retire local/q-l14-held-ui-mod 6e08d8c45293c485e90e99ada78bab9549d1c752 int
retire local/q-l15-discovery-e2e c8d2692439f71e13ce5510c3ddbc5b4bc497685a int
retire local/q-l16-desktop-drafts 6acf48d7e2c8852b3d34e66abe54579525c4691f int
retire local/q-l17-backend-wiring fdbb973a8f1aac053f38b99058746639a65c8c99 int
retire local/q-l17-pin-restore d5fefb9406859f07ba29d96d0b837e4ce78fd85f int
retire local/q-l19-c2-recon 76441c3c802e384b44e11342c3e19247339ca84e int
retire local/q-l2-recurring-requeue d5445c754100593fd77902b9cae7837d93006d4b int
retire local/q-l20-install-transaction a257debe1f6f8f8b388d761e461652bf111e7ddc int
retire local/q-l21-grni-guard a80f6258dbeb4956060a7f54888f70508b495222 int
retire local/q-l23-c2-backend 49a2cb728a26a740d344de9adccdf350e62465d4 int
retire local/q-l24-q-l7-wiring 3a0dacfe19bd1315fc2a222f6359f64b74344c45 int
retire local/q-l25-drafts-engine 99b450de9b4f4b3e8aee01c54dcf31c7819f32f9 int
retire local/q-l26-entity-lookup bdb659ec95393978a1bd5e3044757ca3c13e2c57 int
retire local/q-l27-audit-findings 65fc51bcbaa7be0af13a12b3950aa0bd0b21b7cc int
retire local/q-l28-c2-client 7afc7c3cb284080ff50faf279d73694f794c683d int
retire local/q-l29-review-lows 2c130664cfb4f881a24a2cd1cefbbe3f1c14b094 int
retire local/q-l3-linux-validation ef249e1c3c7b9d26032f2d3b76d1cfe0fc4fbbf7 int
retire local/q-l31-c2-lows 478756b5343195beddc0b8c5608cafe6decb1118 int
retire local/q-l35-package-reconciliation e1480e6f54fa210066987589e1ae24e990bdbbd8 int
retire local/q-l38-web-baseline efd8f68f7e29d5e7d4eab9315b63aec397603dc5 int
retire local/q-l4-windows-tauri f8f89990788cbae9486cb0320b1dcd9dcc6de591 int
retire local/q-l5-offline-drafts 6900fdb5d57cc6f80f65837a84685a7abcf0e828 int
retire local/q-l6-e2e-followup 7a95be31e599b824df0a0e4f0798ed9f4a5b82c9 int
retire local/q-l7-lows-hardening c2d58f35b550a52575d5a45e59ac36c747b2410d int
retire local/q-l8-installer-os-slice a6a968f2a4622ddd22eb11ae1ecc64ca029ced31 int
```

