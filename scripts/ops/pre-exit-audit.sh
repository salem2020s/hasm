#!/usr/bin/env bash
# Pre-exit audit (docs/SESSION-CONTINUITY.md): READ-ONLY. Run it before ANY voluntary end of a lead turn or session.
# Collects the facts with gh api (REST GET only) and git, then lets scripts/ops/pre-exit-audit.js decide.
# Usage: scripts/ops/pre-exit-audit.sh --agents <running subagent count> [--cap 4] [--owner-pending id1,id2] [--repo owner/repo]
#          [--constraint quota|safety|owner|platform|schedule --evidence "<concrete fact>" [--lock-phase DRAIN]]
#          [--record --class A|B|C|D --reason "<text>"]      (writes docs/session-exits/<date>.md in the current repo)
#          [--branch-days 3]  only branches with a commit newer than N days are listed (older ones are stale history, not the current queue)
#          [--data <dir>]  offline mode: skip collection, evaluate an existing data directory (tests)
# Exit 0 EXIT_ALLOWED, 10 EXIT_BLOCKED (actionable items listed), 11 EXIT_BLOCKED (evidence unreadable, fail closed).
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="salem2020s/hasm"; DAYS=3; DATA=""; PASS=(); RECORD=0; AGENTS=""
while [ $# -gt 0 ]; do case "$1" in
  --repo) REPO="$2"; shift 2;; --branch-days) DAYS="$2"; shift 2;; --data) DATA="$2"; shift 2;; --record) RECORD=1; shift;;
  --agents) AGENTS="$2"; PASS+=(--agents "$2"); shift 2;;
  --cap|--owner-pending|--constraint|--evidence|--lock-phase|--class|--reason) PASS+=("$1" "$2"); shift 2;;
  *) echo "unknown option $1" >&2; exit 2;; esac; done
[ -n "$AGENTS" ] || { echo "--agents <count of running subagents> is required (the shell cannot list them: run ListAgents first)" >&2; exit 2; }
[ "$RECORD" = 1 ] && PASS+=(--record "$PWD/docs/session-exits")
if [ -z "$DATA" ]; then
  DATA=$(mktemp -d "${TMPDIR:-/tmp}/pre-exit-audit.XXXXXX"); trap 'rm -rf "$DATA"' EXIT
  GH="${HASM_GH:-gh}"
  git fetch -q origin 2>/dev/null || true
  # open PRs and the check runs of each exact head (failure of any call leaves the file absent: the evaluator fails closed)
  if $GH api "repos/$REPO/pulls?state=open&per_page=100" --jq '[.[]|{number,draft,title,head:{sha:.head.sha,ref:.head.ref}}]' > "$DATA/pulls.json" 2>/dev/null; then
    for n in $(python3 -c 'import json,sys;print(" ".join("%s:%s" % (p["number"], p["head"]["sha"]) for p in json.load(open(sys.argv[1]))))' "$DATA/pulls.json"); do
      num="${n%%:*}"; sha="${n##*:}"
      $GH api "repos/$REPO/commits/$sha/check-runs?per_page=100" --jq '{check_runs:[.check_runs[]|{name,status,conclusion}]}' > "$DATA/checks-$sha.json" 2>/dev/null || rm -f "$DATA/checks-$sha.json"
      # review record mentioning the exact head (short or full SHA) on the PR branch
      ref=$(python3 -c 'import json,sys;print([p["head"]["ref"] for p in json.load(open(sys.argv[1])) if p["number"]==int(sys.argv[2])][0])' "$DATA/pulls.json" "$num")
      recs=$(git grep -l -e "${sha:0:8}" "origin/$ref" -- docs/review-records 2>/dev/null | sed 's/^[^:]*://' | python3 -c 'import sys,json;print(json.dumps([l.strip() for l in sys.stdin if l.strip()]))')
      printf '{"records":%s}\n' "${recs:-[]}" > "$DATA/review-$num.json"
      # exact-head required-check gate from main's copy of the tool (never the PR's copy)
      tmp=$(mktemp -d); git archive origin/main tools/verify .github/required-checks.json 2>/dev/null | tar -x -C "$tmp" 2>/dev/null
      (cd "$tmp" && node tools/verify/verify-head.js --pr "$num" --expect-sha "$sha" >/dev/null 2>&1); printf '{"exit":%s}\n' "$?" > "$DATA/verify-$num.json"; rm -rf "$tmp"
    done
  fi
  $GH api "repos/$REPO/actions/runs?branch=main&event=push&per_page=10" --jq '{workflow_runs:[.workflow_runs[]|{name,conclusion,head_sha}]}' > "$DATA/main-runs.json" 2>/dev/null || rm -f "$DATA/main-runs.json"
  # only the NEWEST completed run per workflow name counts (an older failure that a later run fixed is not actionable)
  [ -s "$DATA/main-runs.json" ] && python3 - "$DATA/main-runs.json" <<'PY'
import json,sys
p=sys.argv[1]; d=json.load(open(p)); seen=set(); out=[]
for r in d["workflow_runs"]:
    if r["conclusion"] is None: continue
    if r["name"] in seen: continue
    seen.add(r["name"]); out.append(r)
json.dump({"workflow_runs":out},open(p,"w"))
PY
  # branches ahead of main without an open PR (claude/*, docs/*, feature/*, batch/*, local/*); the lock branch is never work
  prheads=$(python3 -c 'import json,sys;print("\n".join(p["head"]["ref"] for p in json.load(open(sys.argv[1]))))' "$DATA/pulls.json" 2>/dev/null || true)
  : > "$DATA/b.tsv"
  for ref in $(git for-each-ref --format='%(refname:strip=3)' 'refs/remotes/origin/claude/*' 'refs/remotes/origin/docs/*' 'refs/remotes/origin/feature/*' 'refs/remotes/origin/batch/*' 'refs/remotes/origin/local/*'); do
    [ "$ref" = "feature/session-coordination" ] && continue
    # patch-equivalent commits not yet in main (git cherry) and the age of the newest commit; stale branches are not the current queue
    ahead=$(git cherry origin/main "origin/$ref" 2>/dev/null | grep -c '^+' || true)
    age=$(( ( $(date +%s) - $(git log -1 --format=%ct "origin/$ref" 2>/dev/null || echo 0) ) / 86400 ))
    [ "$age" -gt "$DAYS" ] && ahead=0
    haspr=false; printf '%s\n' "$prheads" | grep -qx "$ref" && haspr=true
    printf '%s\t%s\t%s\n' "$ref" "$ahead" "$haspr" >> "$DATA/b.tsv"
  done
  python3 -c 'import json,sys;print(json.dumps([{"name":a,"ahead":int(b),"hasPr":c=="true"} for a,b,c in (l.rstrip("\n").split("\t") for l in open(sys.argv[1]) if l.strip())]))' "$DATA/b.tsv" > "$DATA/branches.json"
  (cd "$(git rev-parse --show-toplevel)" && node scripts/ops/hasm-query.js ready) > "$DATA/ready.json" 2>/dev/null || rm -f "$DATA/ready.json"
  # unwired inventory (present only when merged): table rows that name no owner/blocked marker are eligible
  inv=$(git ls-tree -r --name-only origin/main 2>/dev/null | grep -E '^docs/UNWIRED-INVENTORY-.*\.md$' | sort | tail -1)
  if [ -n "$inv" ]; then git show "origin/main:$inv" | python3 -c '
import json,re,sys
rows=[l.strip() for l in sys.stdin if l.startswith("|") and not re.match(r"^\|[\s:-]+\|",l) and not re.search(r"owner|blocked|migration|authoriz|NOT ",l,re.I)][1:]
print(json.dumps({"rows":[r[:160] for r in rows]}))' > "$DATA/unwired.json"; fi
fi
exec node "$HERE/pre-exit-audit.js" --data "$DATA" "${PASS[@]}"
