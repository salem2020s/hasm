#!/usr/bin/env bash
# Token-free wait for the hosted checks of ONE exact PR head (docs/SESSION-CONTINUITY.md). Use under the Monitor tool:
#   Monitor(command="scripts/ops/wait-ci.sh <pr> <head-sha>", timeout_ms=1800000)
# Prints NOTHING while waiting and exactly ONE final line, then exits:
#   CI-COMPLETE pr=<n> sha=<8> result=success|failure checks=<n> failed=<names>        exit 0 (success) / 1 (failure)
#   CI-HEAD-MOVED pr=<n> expected=<8> actual=<8>                                       exit 3 (re-arm on the new head)
#   CI-WAIT-TIMEOUT pr=<n> sha=<8> pending=<n>                                         exit 4 (bounded; re-arm if still pending)
#   CI-EVIDENCE-UNREADABLE pr=<n>                                                      exit 5 after 5 consecutive API failures
# Usage: wait-ci.sh <pr> <sha> [--interval 300] [--timeout 1700] [--grace 300] [--repo owner/repo]
# A head with zero check runs is "pending" until --grace seconds passed since the start, then it completes as failure=none-started.
# Completion here is informational (all runs finished); the MERGE gate stays tools/verify/verify-head.js on main's copy.
set -uo pipefail
PR="${1:-}"; SHA="${2:-}"; shift 2 2>/dev/null || true
INTERVAL=300; TIMEOUT=1700; GRACE=300; REPO="salem2020s/hasm"
while [ $# -gt 0 ]; do case "$1" in --interval) INTERVAL="$2"; shift 2;; --timeout) TIMEOUT="$2"; shift 2;; --grace) GRACE="$2"; shift 2;; --repo) REPO="$2"; shift 2;; *) echo "unknown option $1" >&2; exit 2;; esac; done
[[ "$PR" =~ ^[0-9]+$ && "$SHA" =~ ^[0-9a-f]{40}$ ]] || { echo "usage: wait-ci.sh <pr> <40-hex sha> [options]" >&2; exit 2; }
GH="${HASM_GH:-gh}"; start=$(date +%s); fails=0
while true; do
  head=$($GH api "repos/$REPO/pulls/$PR" --jq .head.sha 2>/dev/null); rc1=$?
  runs=$($GH api "repos/$REPO/commits/$SHA/check-runs?per_page=100" --jq '[.check_runs[]|{name,status,conclusion}]' 2>/dev/null); rc2=$?
  if [ $rc1 -ne 0 ] || [ $rc2 -ne 0 ]; then
    fails=$((fails+1)); [ $fails -ge 5 ] && { echo "CI-EVIDENCE-UNREADABLE pr=$PR"; exit 5; }
  else
    fails=0
    [ "$head" != "$SHA" ] && { echo "CI-HEAD-MOVED pr=$PR expected=${SHA:0:8} actual=${head:0:8}"; exit 3; }
    res=$(RUNS="$runs" python3 -c '
import json,os
r=json.loads(os.environ["RUNS"]); pend=[x for x in r if x["status"]!="completed"]
bad=[x["name"] for x in r if x["status"]=="completed" and x["conclusion"] not in ("success","skipped","neutral")]
print(len(r),len(pend),",".join(bad) or "none")')
    read -r total pend bad <<<"$res"
    now=$(date +%s)
    if [ "$total" -eq 0 ] && [ $((now-start)) -ge "$GRACE" ] && [ "$GRACE" -ge 0 ]; then echo "CI-COMPLETE pr=$PR sha=${SHA:0:8} result=failure checks=0 failed=none-started"; exit 1; fi
    if [ "$total" -gt 0 ] && [ "$pend" -eq 0 ]; then
      if [ "$bad" = none ]; then echo "CI-COMPLETE pr=$PR sha=${SHA:0:8} result=success checks=$total failed=none"; exit 0; fi
      echo "CI-COMPLETE pr=$PR sha=${SHA:0:8} result=failure checks=$total failed=$bad"; exit 1
    fi
    [ $((now-start)) -ge "$TIMEOUT" ] && { echo "CI-WAIT-TIMEOUT pr=$PR sha=${SHA:0:8} pending=$pend"; exit 4; }
  fi
  sleep "$INTERVAL"
done
