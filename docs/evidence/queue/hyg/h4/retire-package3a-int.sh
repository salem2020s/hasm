set -u
BK="<backups>"; DL="<downloads>"
FULL=$BK/hasm-full-20261217T1327Z.bundle; INTB=$BK/hasm-integration-20261217T1327Z.bundle; HYG5=$DL/hyg5-unreachable-heads.bundle
chk() { [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ] && git bundle verify "$1" >/dev/null 2>&1 && echo "OK $1" || { echo "BUNDLE NOT VERIFIED: $1"; exit 1; }; }
chk "$FULL" acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42
chk "$INTB" fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b
chk "$HYG5" 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f
chk "$BK/hasm-residual-20261217T2213Z.bundle" 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c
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
retire claude/company-chain-review aaa6d7d9bd6168158b5d46f9fa4a0bb44101450e int
retire claude/console-reliability 936e1fcac78c01b7d1dbfac3c356435499a0e0dc int
retire claude/local-broker-b0 c0e69fa6c9b9983e0199fe5ca6771a14793f6c67 int
retire claude/local-v2-lows 307c410eeec317e08658d9c259335884018d490a int
retire claude/local-v2-lows2 87f2a9df6a8e334ad7a74c669ced5bbf0b4dac41 int
retire claude/mig-company-pgtests f82cf5a0a2f8393b55a7576f366086c2281ce16f int
retire claude/mig-s6-review6 62d5dbbc6b6b9ef92db93c689b5554b535d9b6f3 int
retire claude/n4-repin-and-lows 1ad8c42634191f754b1f7f13f70793d331fa5709 int
retire claude/r8-package-review a95ff75f9ca42ce02ec79fbb8590660c0808a2b4 int
retire claude/review-lows-followup 3c77f45c1b28ef22abda9ca67b90b887bad0e1fd int
retire claude/ui-datatable-rowfocus-review 75929426d34ca26b6fc3ab5ad96fcb6d7dd09f48 int
retire claude/win-007 085741bfd3c7a2937ebf363a6b4efc0b428cd293 int
retire docs/rm8-ready 531828e2307904e77849e35fab0907362bd08a31 int
retire feature/3.13-nc-local bb491cc583653510b29786fab8f4b38ee54800be int
retire feature/phase-3-13-s4d3-5h-effect cd8c3b585e7982c964ac06b0bb4e89a75af39bd6 int
retire feature/phase-3-8c-s1b fc564f3f684c2bdddcafd7d6c356fbc30855de53 int
