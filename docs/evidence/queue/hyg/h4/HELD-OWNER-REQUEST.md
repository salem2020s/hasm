# Q-H4 held rows: release request (preparation only)

Status: NOT AUTHORIZED until the owner decides. Mode `int` (every head is an ancestor of the integration head).

Evidence: `HELD-RECHECK.tsv` (266 rows, re-checked with the branch-NAME quote check including names written as `origin/<branch>` and followed by punctuation, and with 8-hex SHA prefixes). Verdicts: RELEASE-AFTER-BACKUP 69; the others stay KEEP / OWNER-CONFIRM / DEFER-48H (exact eligibility time per row). Rule: named or quoted in an authority-type document (owner, authorization, migration, decision, status, coordination, licensing, review records): KEEP; quoted elsewhere: OWNER-CONFIRM; younger than 48 quiet hours: DEFER-48H. `claude/stage-persistence-review` and `claude/stage-persistence-delta-review` are KEEP (named in the 0085 migration review records). Backup: `hasm-integration-20261217T1839Z.bundle`, sha256 `558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c`.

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

