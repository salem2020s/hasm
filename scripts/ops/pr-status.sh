#!/usr/bin/env bash
# Compact, read-only status of one PR at its EXACT head SHA (REST GET only).
# INFORMATIONAL ONLY: this is NOT the merge gate and cannot detect a REQUIRED check that is missing.
# The gate is tools/verify/verify-head.js plus the independent review (CLAUDE.md "Autonomous merge policy").
# Usage: scripts/ops/pr-status.sh <pr-number> [owner/repo]
# Output: one JSON object on stdout.
# Exit 0 = every check completed success/skipped, at least one success, head contains main, main readable.
# Exit 1 = something pending, failed, behind main, or no successful check at all.
# Exit 2 = evidence could not be collected or parsed (fail closed). Full logs: gh api repos/R/commits/<sha>/check-runs?per_page=100
set -uo pipefail
PR="${1:-}"; REPO="${2:-salem2020s/hasm}"
[[ "$PR" =~ ^[0-9]+$ ]] || { echo '{"error":"pr must be a number"}'; exit 2; }
[[ "$REPO" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || { echo '{"error":"bad repo"}'; exit 2; }
pr=$(gh api "repos/$REPO/pulls/$PR" 2>/dev/null) || { echo '{"error":"cannot read PR"}'; exit 2; }
sha=$(printf '%s' "$pr" | python3 -c 'import sys,json;print(json.load(sys.stdin)["head"]["sha"])' 2>/dev/null) || { echo '{"error":"cannot parse PR"}'; exit 2; }
runs=$(gh api --paginate "repos/$REPO/commits/$sha/check-runs?per_page=100" 2>/dev/null) || { echo '{"error":"cannot read check-runs","head":"'"$sha"'"}'; exit 2; }
main=$(gh api "repos/$REPO/commits/main" --jq .sha 2>/dev/null) || main=""
behind=""
[ -n "$main" ] && behind=$(gh api "repos/$REPO/compare/$main...$sha" --jq .behind_by 2>/dev/null)
PRJ="$pr" RUNS="$runs" MAIN="$main" BEHIND="$behind" python3 - <<'PY'
import json,os,sys
try:
    pr=json.loads(os.environ["PRJ"])
    dec=json.JSONDecoder(); s=os.environ["RUNS"].strip(); i=0; cr=[]
    while i<len(s):
        o,j=dec.raw_decode(s,i); cr+=o["check_runs"]; i=j
        while i<len(s) and s[i].isspace(): i+=1
except Exception as e:
    print(json.dumps({"error":"unparseable response: %s"%type(e).__name__})); sys.exit(2)
bad=[];pend=[];skipped=0;ok=0
for c in cr:
    if c["status"]!="completed": pend.append(c["name"])
    elif c["conclusion"]=="success": ok+=1
    elif c["conclusion"]=="skipped": skipped+=1
    else: bad.append("%s:%s"%(c["name"],c["conclusion"]))
b=os.environ["BEHIND"]; main=os.environ["MAIN"]
behind=int(b) if b.isdigit() else None
out={"pr":pr["number"],"head":pr["head"]["sha"],"draft":pr["draft"],"state":pr["state"],
 "mergeable_state":pr.get("mergeable_state"),"main":main[:8],"behind_main":behind,
 "checks":{"total":len(cr),"success":ok,"skipped":skipped,"pending":sorted(set(pend)),"failed":sorted(set(bad))},
 "note":"informational; merge gate = tools/verify/verify-head.js + independent review"}
print(json.dumps(out))
if not main or behind is None: sys.exit(2)
sys.exit(1 if (pend or bad or ok==0 or behind>0) else 0)
PY
