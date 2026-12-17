# Final owner-side cleanup package for the 251 new retirement rows (Q-H4; preparation only)

Status: NOT AUTHORIZED until the owner decides; agents never delete or force-update a remote branch, never dry-run a deletion on the real repository, and never run these commands. Package 1 (345 rows after the 37-line exclusion) is a separate package and is not part of this file.
Every row below was re-checked on the day of issue: live head equals the listed head (0 moved, 0 gone of 251), every `int` row is an ancestor of the integration head 5af7bf42d (all 121 int rows) and every `hyg5` row is in the extra bundle, only open PR is #826 (unrelated), none is checked out in a worktree, name and 8-hex SHA quote checks applied (KEEP/OWNER-CONFIRM rows excluded), 48-quiet-hour rule applied (`quiet_hours` columns refreshed: the youngest extra READY row is 64 hours quiet, the youngest held RELEASE row 48 hours). Excluded and NOT in this package: every KEEP, OWNER-CONFIRM and DEFER-48H row, `local/q-l34-c1-shell`, `local/q-l36-ready-packages`, B3-HOLD, all review branches not fully integrated, q-l37/39/40, q-h4.

## Table (all sha256 values are pinned inside each part's own preflight; replace nothing but the two placeholders)
| Run order | Part | Rows | Mode | Bundle file in `<backups>` | sha256 |
|---|---|---|---|---|---|
| 1 | N1 | 17 | int | `hasm-integration-20261217T1839Z.bundle` | 558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c |
| 2 | N2 | 35 | int | `hasm-integration-20261217T1908Z.bundle` | d46914c0f658b76eacaf77e38c22f9fd3994951025a11ba350c77a36784120e8 |
| 3 | Held (groups H1, H2) | 69 | int | `hasm-integration-20261217T1839Z.bundle` | 558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c |
| 4 | Extra (groups X1-X3) | 130 | hyg5 | `hasm-extra-20261217T1327Z.bundle` | c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc |
| | Total | 251 | | | |

Placeholders: `<backups>` (folder holding the bundle files) and `<shared-clone>` (path of the shared Local clone, so the worktree guard sees the agent worktrees). Run order: parts 1 to 4, each as its own saved script (`bash retire.sh`, never pasted into an interactive shell), `DRY=1` (default) first and read the output (every row must print a `git push --dry-run` result or a `SKIP` reason), then `DRY=0`. A SKIP is safe: the row is left alone. Stop on any `BUNDLE NOT VERIFIED`, API or fetch failure. Each part's preflight is byte-identical to the independently reviewed one (only the part-specific bundle name and sha256 differ).
Recovery of any deleted branch: `git fetch <bundle> 'refs/remotes/origin/<branch>:refs/heads/<branch>'` then push it back (int mode branches are also fully contained in the integration history).

# Part 1: N1, merged `local/*` branches (17 rows, mode int)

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

# Part 2: N2, further merged `local/*` branches (35 rows, mode int)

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

# Part 3: held rows, release after backup (69 rows, mode int)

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

## Group H1 (50 rows; mode int)
```bash
retire claude/c0-adm001-prep b2e5ec18ae0254174d7964e35224ebaf8ddb6805 int
retire claude/c1-lwm14-wiring 9bf0626b543edc1373eae62978d8d8f662b6a53d int
retire claude/chain-anchor-check 8af69f11975bcb1284a2e67014532c8037b574cf int
retire claude/cheque-b-delta-review 6d11067cf40c81a9a1982501ab2d914bc40d4298 int
retire claude/cheque-b-delta3-review 5c2fe1cea5c613cd6fefd0412ff977d1064b758e int
retire claude/cheque-identity-0083-options 0f23074ecd30cf9e2646f2bd861460dc83a71120 int
retire claude/company-0081-0086-review 6442b2bbcc55b821d197bbad2b9b28a8a93411f7 int
retire claude/company-pgtests-delta-review 8ce1021cadc7549fd8b4e677b02d99f897cef867 int
retire claude/company-pgtests-review 10d8b479db9f724932cf8d8fb62a5ffb662a8f51 int
retire claude/cw56-review d6563da6a84327c80105674b9e696aa6282f0908 int
retire claude/design-recon-workbench ee8c46e1ac6c7c9ff3f5f5a23eb4e568e33325e1 int
retire claude/dp02-unreg7-verification a8d0f25e1655a43667d1f1972e4760a8b51e0439 int
retire claude/dp02-unregistered-classes af24e4fe37cc5c3d76edc12f14a1cfce5708f07a int
retire claude/ds16-fixes 3e769ccf872dba1849986abb2d7d55a991d9652d int
retire claude/e2e-fixture-mfa-review aeccadef45e599490da20e736891465255131f29 int
retire claude/e2e-fixture-review 6a64ea05f8b9d6387c8d5a83eb60007b12c14895 int
retire claude/errc-review 3a228649defb328fff2107dcad84d68955e4e9a4 int
retire claude/fix-migration-upgrade-tests 8c4a88ab1fdfc80c251d37836eb638268dc17921 int
retire claude/fix-stdtemplate-print 49e1ade3e9415ef2a3343a436e419af74d7dbbbe int
retire claude/fx-reconcile-review 8873e10f83ae627772b12c24974a9cd16e3f71d3 int
retire claude/lb-corrections-delta-review 64ed6b25dc7b0e8a850776762fcc9316079e50de int
retire claude/lb-launch-package-review f3108564cf11a2e10504a37bca87afe6f0ac1dc7 int
retire claude/lb1-corrections-delta-review 77abd616ed7391ffed54635d0d47b6657084e6d3 int
retire claude/lb1-corrections-delta2-review 1d3ce534e365f5c1e5340f5b36c455284bbcd805 int
retire claude/lb2-cloud-requests-review 01001f86a7eb4f9825820aa75e0fa6232cbd646c int
retire claude/lb3-delivery-review e240bd9ad78328d66036c82200a550ebd342583d int
retire claude/lead-docs-cu b9a90c0bef8396aa45df5a458cb43495d3a6f05b int
retire claude/lead-docs-launch b49ad1a444cc73712f44f21f6af394b93e309901 int
retire claude/local-backend-phases 3ee53cf171454b78d2a82164ac07347e88b310c9 int
retire claude/local-refresh-proc 1ef08443ec8e2b48d82f0b5cdd908cdcc05a4bbe int
retire claude/local-v2-fixes-review 20e25eb510af98a362038d95d85aa955d47b46f6 int
retire claude/local-v2-intake-opus 2711f03312851599703ef17c1bd29feacc2fd8c2 int
retire claude/local-v2-integration-review 5f71a1546628ffddc370a02899c9208abba16d34 int
retire claude/local-v2-lows2-delta 48a39fe85e3fb095cca33f6664bc03fc41282bae int
retire claude/local-v2-lows2-review 5f190ed805fe996f2c48e2155679dd1cb4e4b560 int
retire claude/local-v3-9ac1-review 045ca3354cadc122a204eb371348f12730566315 int
retire claude/local-v3-d481-review 3f4342fcec3eb8b81e91e518ce3a49782cb953c7 int
retire claude/local-v3-initial-review 75ee6a131ec0a34beef72d746bf3d81cfc349046 int
retire claude/lw-reconcile 743882221c7b5fbea93f3fc7bb715112bb805115 int
retire claude/lw-unlock-package cd5112c9065f97863bf5465ac805c6c9f7794596 int
retire claude/n4-failure-diagnosis bbd9803bfcf54123568d550cee1d4e47368d2f91 int
retire claude/n4-lookup-review 235431d785d107a68d97f7d71afe2eab206f6d57 int
retire claude/n4-patch-confirm 5a01f0a363c856f556fd38d8e9f205742458f87f int
retire claude/n4b-review 345df5765c2908ab84ad9acf00b520b7d18e2aa9 int
retire claude/owner-decisions-1215 d310101cfb78a4c89e9b4ab0b6ea8eb434a8ac16 int
retire claude/owner-package-2 07697b179c7af7fa447dff83f33e19ed0bc411db int
retire claude/owner-pkg-r3 3d49e03fccc3a410e84f0e625f36ce39f6c72ec5 int
retire claude/owner-pkg-r4 8caafcc21f015c7f2ef02e12a9d4c97b52afb0c1 int
retire claude/progress-bookkeeping-1530 be12b0343f81b69717f5f7386da4f66554b9d6ad int
retire claude/qa008 3e5a1aaa307cfe79771fe955e8e3d84b0933b744 int
```

## Group H2 (19 rows; mode int)
```bash
retire claude/resv-resolution-delta 5969e94854af4fd0e6bcc50f000e383bfc761f5a int
retire claude/resv-resolution-review 3049e47fbfb518bb200fb987fa96ae1b2819d896 int
retire claude/resv-sqlstore-review 2e805cbc7cd23fda2569ac1cccae56108b872621 int
retire claude/retention-0086-delta-review 8d9ca258abefe744494135b1953c8029f2c9916f int
retire claude/review-lows-followup-review bfcbe76517490c1be6e81e48318a1efa66af6703 int
retire claude/s6-delta7-review 75e4d03b273ecc55112434ad6f2f165a5b43c4dc int
retire claude/s6-delta8-draft 15c877b2dd7b8c86a35e81813c11872a29368b97 int
retire claude/s6-delta8-review e8b57266f223a0146aed51bf614d6cec02cd7c8e int
retire claude/sec005 cd8a56696d4c7287e9ea178a2dff49fd7b8491ad int
retire claude/stage-persistence-delta2-review fc5c2db31069aae3c520817e8f238236f247fda6 int
retire claude/stage-persistence-delta3-review 7827a0c94d2f84de49293b055f1414a6d8787f3c int
retire claude/stale-docs 12081bdd8c049f966eeed10a0f2602f2a5019e1b int
retire claude/startup-consolidation 2d4cf2b11ffd61bfc7692bab2d1990f8a866c43e int
retire claude/t-ar-003-statement-source 220bc36e42f286cc55eea484fb312ed0f0567874 int
retire claude/trr-review e2a539e0c31e01f2af4320b31f7c5f635ae354a0 int
retire claude/v3-dependency-matrix 5679fe84b6a226e7b7ed00da1a9339e72d9db78b int
retire claude/v3-matrix-r2 0117f17ed77e39738515998d9829c664f1aa4c34 int
retire claude/v4-design-authority 902cff1553c4d91132df8c9a6bce17a45d7a4923 int
retire claude/v4-endpoint-readiness 9da3954c3faa90065687af912976f319c1493fb3 int
```

# Part 4: extra rows, READY set (130 rows, mode hyg5 against the extra bundle)

## What the owner replaces (nothing else may be edited)
* `<backups>`: the folder that holds the bundle file `hasm-extra-20261217T1327Z.bundle`. The file name and the pinned sha256 below are already correct for this package.
* `<shared-clone>`: the path of the shared Local clone that contains the agent worktrees. The script must run there: the worktree guard (`git worktree list`) sees only the worktrees of the clone where it runs, and any other clone would not see them.
* The variable is called `HYG5` inside the shared `retire` function (mode `hyg5`); here it points at the EXTRA bundle.
* Save the preflight and the group block as ONE file and run `bash retire.sh` (never paste into an interactive shell: it uses `exit`). Run `DRY=1` (default) first, then `DRY=0`.
* The pinned sha256 is the integrity guard of the bundle: `git bundle verify` checks the bundle structure and prerequisites but does not check the pack contents against a trusted hash. Never replace the sha256 value.

## Preflight (stops on any failure)
```bash
set -u
BK="<backups>"                                                   # REPLACE: the folder that holds the bundle files
SHARED="<shared-clone>"                                          # REPLACE: path of the shared Local clone (the one with the agent worktrees)
cd "$SHARED" || { echo "shared clone not found"; exit 1; }     # the worktree guard sees only worktrees of THIS clone
HYG5=$BK/hasm-extra-20261217T1327Z.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$HYG5" c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc   # the pinned sha256 is the integrity guard; `git bundle verify` alone does not check the pack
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


## Group X1 (50 rows; mode hyg5)
```bash
retire docs/assist-628 3ed48614e51b9d1f95abcd8509af2427294cabf7 hyg5
retire docs/coord-rm7c-3-2026-12-09 021684c765c4789d326ffce5e089163c89153f46 hyg5
retire docs/handover-2026-12-01 4c5f4eabc3aa6b5867d3f0906c263ef9323897a1 hyg5
retire docs/handover-2026-12-11-final 70c4c120104649212dc9286b12dafff10855559f hyg5
retire docs/handover-local-sdk f58243542531e09d20b742b1295de5a394c2f386 hyg5
retire docs/handover-local-sdk-2 e922a4fd7e0f516b3122e69de977b370105371bc hyg5
retire docs/progress-2026-12-12 849611264503017106a7707dc09e61b2604f175b hyg5
retire docs/review-3.20-0074-rev2 4b2d378543b37048e330147f3ec95633f24d05bf hyg5
retire docs/review-3.27-m2 e21dd3cf4970ad019feb6f50619015f24716571b hyg5
retire docs/review-312-rev6 fc07a8c8c187628e83e6d91cd792f96a8e861927 hyg5
retire docs/review-315-owner-dec 834c805237282af27342e481886da69b8041c15a hyg5
retire docs/review-327-d578 0438c2c6544411e1ab299fd4b99bb68ce388f411 hyg5
retire docs/review-327-m1 cc8f37cba02da2be562bac0883fbbf7a39216f4c hyg5
retire docs/review-4.2-hsts2 f50913b5c90ac0d4786597c6c086acb647ae850f hyg5
retire docs/review-42-l2 26658a43d12cc6d7fbdef942397bf3119a156ae1 hyg5
retire docs/review-46-s7 367a92816a3d5331c3a97150b08c024a794fa19e hyg5
retire docs/review-46-s7-lows 7868262f6d05751f8d810364c598c2e7ca15acd6 hyg5
retire docs/review-52-followups 7ca6370d8db40a68925221e51930d474747815c2 hyg5
retire docs/review-754-local-sdk-policy 2607f2515675fef6c1822a0374c3c94361fdb065 hyg5
retire docs/review-approval-read-lows a9719ba1659336a12d9b3cc975b541b739a850c6 hyg5
retire docs/review-batch-8-9-10 694eca7150039df1a810a9c50d4e4c29a1ccb1a1 hyg5
retire docs/review-batch-8-9-integrated df609bf40dead0a4d667401dc6ab73d558f77250 hyg5
retire docs/review-batch10 20274c04050372ca725990318e09b2a28ba79e4c hyg5
retire docs/review-batch2 3d7324a23fe7ea2a4124f10eb0156764122109f4 hyg5
retire docs/review-batch46 81287a8bae367b2a8def371ff28575f214008e4f hyg5
retire docs/review-batch9 add4a9b42bac5ba11607e39a2190c4d45f6959c5 hyg5
retire docs/review-cloud-pg-lows 939fe56de358efa02d10ea1724e43f138298c592 hyg5
retire docs/review-cloud-pg-validate ae9c3998ac3e5ccdb77d27c88187d6520b57a643 hyg5
retire docs/review-cloud-pg-validate-merge 191b2d1d4f0e7ea1874753e480c82e605c8b502b hyg5
retire docs/review-codex-approval-read 875184ceed36dbc0d64adb93b0c7ee40eb488d4a hyg5
retire docs/review-docs-prs fb332327dd9aa7673e00aaa6fea852660db703b5 hyg5
retire docs/review-e3 fb2f7b2d34b6598b84daa0eb3be6a1d2890bbc5a hyg5
retire docs/review-local-sdk-broker 7c4a25dcd297b8066d23abf435b50d5c9300a753 hyg5
retire docs/review-local-sdk-followups 3f1448c62032fc0029abc8a01a671c6499c9a9ed hyg5
retire docs/review-local-sdk-kit 6e227223e3a4bfb7d65ae415d84c0fe0524fe3ad hyg5
retire docs/review-local-sdk-lows2 a3414863d711c4d085f3388fcf69bba3ff5fe6fe hyg5
retire docs/review-local-sdk-verifier 0dd2fd825f61071c8629eafd49d3700375aa648a hyg5
retire docs/review-ls-bundle 7cadf5372ddc5352f76b0499099bd4efee3f8d58 hyg5
retire docs/review-ls-bundle-delta 559c92e917ce5e0c68416e0af03b321a48f69442 hyg5
retire docs/review-lw46 3f2a1cd766e032447d81eed18dce53d906f064c6 hyg5
retire docs/review-lw47 0257b7d6eed0deeda1008478a7114dc2cdf1bdd0 hyg5
retire docs/review-merge-768-772 073215fc264ffb0fdeca970fb6214981fc0b1fc0 hyg5
retire docs/review-merge-773-772 4a5bad67e84508e0161d9918a7e0509dae7fb46b hyg5
retire docs/review-mig-delta 723b7cbccb762cbd99945dc1fd61271ad73f1f4d hyg5
retire docs/review-mig-integration 08861a72b7331c2953f3bedf6a771c8056b76ed9 hyg5
retire docs/review-mig-option-a 7f9ab9bd678e2fbdc2a1613266322c6ce747cd99 hyg5
retire docs/review-nc-d1 0060b9a066eaacb544a9c75801ba8b1c48a80374 hyg5
retire docs/review-nc-s1s3 f10e777d0d192af01fb2be2d2bf958632c62772f hyg5
retire docs/review-noprog-merge b99f3bd8440e2d5daa7d1283236cdaedd8d11b0c hyg5
retire docs/review-pr682 98d15aa3b314a8185dfacaaf66611afb4c1d5d28 hyg5
```

## Group X2 (50 rows; mode hyg5)
```bash
retire docs/review-pr688 115892470bb5fda4c5dcfce75ea696a6a73897f8 hyg5
retire docs/review-pr690 06588e2b48c733f3a704ad868977c7dec3694209 hyg5
retire docs/review-pr751 5dc636ff97f31d6c3089fc8f2631abd8faeed7ec hyg5
retire docs/review-pr751-2 71aad38e974d82a224703fb61f69f6f4d5920ffd hyg5
retire docs/review-pr762-merge-only b044df4049e4196617731267a9a574586721a18b hyg5
retire docs/review-pr763 91c86329062bf6ee118e00c230ed279169bca420 hyg5
retire docs/review-pr768-merge-only 602af3c027f4f5125f7263f89c09b176b971d27a hyg5
retire docs/review-pr770 710d2e47b29492d0d2225d79afed7bfd22a4da1e hyg5
retire docs/review-pr770-delta 8b9246fa301f23d87b129cdfea2561eb380e9fd7 hyg5
retire docs/review-pr770-merge-only a2b3094aafd984070dd06e9166e30ad21512ac08 hyg5
retire docs/review-pr770-merge-only-2 50daa36dc0edf794ac1c720a4deb3d69b6423819 hyg5
retire docs/review-pr771 02d4e436b99efa25777a0bcd5484368506a3f2e0 hyg5
retire docs/review-pr772-merge-only 89e56ecda05f737c177ba50a08e32d2131ef328c hyg5
retire docs/review-pr773 f09293fa8c4cc002f930c8326d2eae0324eb2f1d hyg5
retire docs/review-pr773-merge-only-3 966055cd7e95a8603d706aa9dbe534a6cf0114c4 hyg5
retire docs/review-pr773-merge-only-4 c8e4a5503fa8b17101ecfcf865f48ba2f721f2bc hyg5
retire docs/review-pr777 ff4568ad99d3813a3144a1892b2c2443ee4fb0d7 hyg5
retire docs/review-pr778 6f7373574e1945eccce1f229f595096142a241ca hyg5
retire docs/review-pr779 662ff737dda0b2b6b0066dec0499295e8f375f7d hyg5
retire docs/review-pr781 77f9a4f7c905e16328013e46fde2a24d42f1d100 hyg5
retire docs/review-pr783 f6bd75ee5a07986e8bc1daeab01dbacb853c53c2 hyg5
retire docs/review-progress-2026-12-13 edadbd1c2e502eb1d87a84c78cf5c0adba16de99 hyg5
retire docs/review-tooling-batch-2 931dbde66e50b66bf134967fa743a6375e42b783 hyg5
retire docs/review-ui-mod-wave1 7c1f4983ea142088609fb328d76604ec8b8705de hyg5
retire docs/review-ui-wave2 c266b0c443a15369eeaab481a55dd73ae27da70b hyg5
retire docs/review-ui-wave2-followups df7a529bf18aa08645ae2bc185d7329f799f9f32 hyg5
retire docs/review-v19-v21 89b4e076065c84636a6633a16add0033733ba96c hyg5
retire docs/review-v20-fix3 7666475fe97ab91b3373d61a7d89768c442a914d hyg5
retire docs/review-wave3-2 f7522f8f14c24f392b5902b064ac4109bef95106 hyg5
retire docs/review-wave3-design e0914ba62ed0dde2f804d123ce8bd2c2211a5edd hyg5
retire docs/3.13-readiness b93e619e26b53f0c2c34b253093255a69b63c3ac hyg5
retire docs/3.18-readiness 24817689c632b4be89441c21c1b20f8d3a62a0ac hyg5
retire docs/batch-baseline 9a3d5cb8258be964ee24521b489c646a9b8fdc61 hyg5
retire docs/handover-2026-12-13b bc94ec5721e31bd2a5dc6f89b3e8af841d017d7c hyg5
retire docs/p0-1-evidence e2f636754b5c23ef40084703d32f9a096d185f27 hyg5
retire docs/review-0055-r2 f119d89436cc8cb8f392c36b2921dd29139d2939 hyg5
retire docs/review-0055-r3 ddabea437b460782f51ba3e623cdab84b27939db hyg5
retire docs/review-ar002 82e7bb63f3eb74bc2b709b7554f65db016277db5 hyg5
retire docs/review-batch-c5-lows ecf2e0cd96d8493abf9a7f03a2128f1daa53390b hyg5
retire docs/review-batch-int-1 a48fbc6b32b338498bfd891945416d86bc01114e hyg5
retire docs/review-batch-int-1d af9cd52cd974a7a6d6f54e7a3de7c81a10374340 hyg5
retire docs/review-batch-int-2 080b3143ec37e802c3dc0a4d28de72e5dcc0c837 hyg5
retire docs/review-batch-int-2d a5bce856673e595164916fda84aaa6ebbe45957a hyg5
retire docs/review-binary-policy 9ba749106e9c3348a35d678b3756134460901609 hyg5
retire docs/review-broker-b3 ba6137e90791f7c0683604111c29e9715c7647ff hyg5
retire docs/review-broker-b4 cdc74c0399c2e724c70ad3c87f05a901dbcf2fff hyg5
retire docs/review-c1b fa4af58ea8c08bfa5e6c393a908b58edcff12f4f hyg5
retire docs/review-c1b-r2 2448e43eeafcb66e43a49efa239f23339470b935 hyg5
retire docs/review-c1b-r3 4bb7bec5cba100dbbd55226c4d4cd1f5e85b998b hyg5
retire docs/review-c5 ad1c97b341590fea209ff8587fba03588e4f7a33 hyg5
```

## Group X3 (30 rows; mode hyg5)
```bash
retire docs/review-codex-file-import-fixture 56bec7a4d7b65ff025b3e1ad925996f47cfeeb75 hyg5
retire docs/review-console-reliability edf3f9dac6ab566640dbf33774b8fab8c43b52e6 hyg5
retire docs/review-ct2-lows a46696b4bdcf624f135b087c6cdec0fe148105e8 hyg5
retire docs/review-ct2-lows-merge 88951bc42a6912592e34de6a98b38e4a3622d151 hyg5
retire docs/review-handover-final c661de558344d2c88cf709076714b8427e436bdd hyg5
retire docs/review-idn 7ba6a2026a5b04cf26b00aec83bc676bc946afa0 hyg5
retire docs/review-local-direct-push a26882fe16d6177e836262fa019982e76f6f00a1 hyg5
retire docs/review-lows4647 5dbb329d03eb1a18a78db8103c636feed8aa066e hyg5
retire docs/review-lows4647-delta 7d7689bb25006cbfc730eef3da4b0b58cd3999a9 hyg5
retire docs/review-lwm1 85e5cbb34ad0e783d493222c81b85a8adf57dc7a hyg5
retire docs/review-lwm1-integration2 a2476d3521dea8a76307ef4da5433377ff5683db hyg5
retire docs/review-lwm2 9df2c5d0d418e86dafd66fb4f3f2c4e6139afd29 hyg5
retire docs/review-migrations-0072-0075 1ab36e7d5193954ad698b5827e47396f2dad6c0f hyg5
retire docs/review-multi-agent2 077bc5723669ab50f756763f4a21c0c09fe9d55c hyg5
retire docs/review-multi-agent3 aedd283da5cb41148f795cd039b235c019890678 hyg5
retire docs/review-multi-agent4 9928a89ecb2b09daa487d174f81c8712d5520b07 hyg5
retire docs/review-pg-gate-recursive 9e9e6d231c771a0ada8d040d2af8d53ef5291dfa hyg5
retire docs/review-pg-runner3 719f29b8ebc222687ca1ab7b855ca760d220a83f hyg5
retire docs/review-pr775-0f3eb656 2d27f1db9fda303dfa43a4ca1f0586ed28c2596a hyg5
retire docs/review-pr788 71b4779fffba3e442bce8132a5a3292ead97516c hyg5
retire docs/review-pr790-efcee52 0b4bcd3460ed11daa8a3e3d7033b63ae058b6e9a hyg5
retire docs/review-pr792-0d4093a5 8d2070bb7ef3b90cd55e26463948889cdc1b6898 hyg5
retire docs/review-pr795-fcc3cbb0 b9461d41be636358d8cf6be141c0cb6bea1b68b2 hyg5
retire docs/review-pr799 6a7f6d1d440a497a4d21294738df47316d903283 hyg5
retire docs/review-sec005 f8cb8a0f5b507f63956a11c01df0a94b25aefb2e hyg5
retire docs/review-sec005-r2 455b4c59366b45c59fcc95e5e75051eb6bb299d3 hyg5
retire docs/review-shutdown-handover ac88ae3d807cb734a6eb068aae4ca8fa4c1b9e53 hyg5
retire docs/review-sp13 f4e76cc98ea33008141846766a53e8923ff13609 hyg5
retire docs/review-ui-f1-f6 5608953337eab2898d09629578ffb217099ea2cf hyg5
retire docs/review-ui-f1-f6-2 f5ee40ad9d8b38f0665133cdd4ba85f85677a440 hyg5
```

