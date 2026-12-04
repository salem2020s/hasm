#!/usr/bin/env bash
# Compact, read-only status of one PR at its EXACT head SHA (REST only).
# INFORMATIONAL: this is NOT the merge gate. The gate is tools/verify/verify-head.js (+ the independent review).
# Usage: scripts/ops/pr-status.sh <pr-number> [owner/repo]
# Output: one JSON object on stdout. Exit 0 = nothing pending/failing in the latest runs; 1 = something pending/failing/missing;
# 2 = evidence could not be collected (fail closed). Full logs: `gh api repos/R/commits/<sha>/check-runs?per_page=100`.
set -u
PR="${1:?pr number}"; REPO="${2:-salem2020s/hasm}"
pr=$(gh api "repos/$REPO/pulls/$PR" 2>/dev/null) || { echo '{"error":"cannot read PR"}'; exit 2; }
sha=$(printf '%s' "$pr" | python3 -c 'import sys,json;print(json.load(sys.stdin)["head"]["sha"])') || exit 2
runs=$(gh api --paginate "repos/$REPO/commits/$sha/check-runs?per_page=100" 2>/dev/null) || { echo '{"error":"cannot read check-runs","head":"'"$sha"'"}'; exit 2; }
main=$(gh api "repos/$REPO/commits/main" --jq .sha 2>/dev/null) || main=""
cmp=""
[ -n "$main" ] && cmp=$(gh api "repos/$REPO/compare/$main...$sha" --jq .behind_by 2>/dev/null)
PRJ="$pr" RUNS="$runs" MAIN="$main" BEHIND="$cmp" python3 - <<'PY'
import json,os,sys
pr=json.loads(os.environ["PRJ"])
# --paginate concatenates JSON objects; parse them all
dec=json.JSONDecoder(); s=os.environ["RUNS"].strip(); i=0; cr=[]
while i<len(s):
    o,j=dec.raw_decode(s,i); cr+=o.get("check_runs",[]); i=j
    while i<len(s) and s[i].isspace(): i+=1
bad=[];pend=[];skipped=0;ok=0
for c in cr:
    if c["status"]!="completed": pend.append(c["name"])
    elif c["conclusion"]=="success": ok+=1
    elif c["conclusion"]=="skipped": skipped+=1
    else: bad.append("%s:%s"%(c["name"],c["conclusion"]))
behind=os.environ["BEHIND"]
out={"pr":pr["number"],"head":pr["head"]["sha"],"draft":pr["draft"],"state":pr["state"],
 "mergeable_state":pr.get("mergeable_state"),"main":os.environ["MAIN"][:8],
 "behind_main":(int(behind) if behind.isdigit() else None),
 "checks":{"total":len(cr),"success":ok,"skipped":skipped,"pending":sorted(set(pend)),"failed":sorted(set(bad))},
 "note":"informational; merge gate = tools/verify/verify-head.js + independent review"}
print(json.dumps(out))
sys.exit(1 if (pend or bad or len(cr)==0) else 0)
PY
