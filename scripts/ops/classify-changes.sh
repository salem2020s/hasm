#!/usr/bin/env bash
# Classify the files changed between a base and a ref into risk areas (deterministic, read-only, fails closed).
# Usage: scripts/ops/classify-changes.sh [ref=HEAD] [base=origin/main]
# Output: JSON {"files":N,"areas":{...},"security_sensitive":[...],"comprehensive_checks":bool}. Renames are counted under BOTH paths.
# comprehensive_checks is FALSE only when every changed file is documentation (UI changes always need the full UI PR gates, incl. the whole Playwright smoke suite);
# anything else, or any unclear case, is TRUE (CLAUDE.md "Change-aware testing": run the comprehensive checks when impact is unclear).
# Exit 2 on an unreadable ref/base or git failure (never reports "0 files" on error).
set -uo pipefail
top=$(git rev-parse --show-toplevel 2>/dev/null) && [ -n "$top" ] && cd "$top" || { echo '{"error":"not a git repository"}'; exit 2; }
REF="${1:-HEAD}"; BASE="${2:-origin/main}"
git rev-parse --verify --quiet "$REF^{commit}" >/dev/null || { echo '{"error":"bad ref"}'; exit 2; }
git rev-parse --verify --quiet "$BASE^{commit}" >/dev/null || { echo '{"error":"bad base"}'; exit 2; }
tmp=$(mktemp); trap 'rm -f "$tmp"' EXIT
git diff -z --name-status -M "$BASE...$REF" > "$tmp" || { echo '{"error":"git diff failed"}'; exit 2; }
python3 - "$tmp" <<'PY'
import sys,json,re
raw=open(sys.argv[1],"rb").read().split(b"\0")
raw=[x.decode("utf-8","surrogateescape") for x in raw if x]
files=set(); i=0
while i<len(raw):
    st=raw[i]; i+=1
    n=2 if st[0] in "RC" else 1
    files.update(raw[i:i+n]); i+=n
files=sorted(files)
areas={"docs":0,"frontend_screen":0,"frontend_shared":0,"backend":0,"migration":0,"accounting_inventory":0,"auth_rbac_licensing":0,"backup_installer":0,"ci_tooling":0,"agent_infra":0,"other":0}
sens=[]
S=[r"^CLAUDE\.md$",r"^\.github/",r"^tools/verify/",r"^tools/roadmap/",r"^docs/SRS\.md$",r"^\.claude/",r"^scripts/session/",r"^scripts/ops/"]
SCREEN=re.compile(r"^src/frontend/apps/web/src/(pages/|messages[^/]*\.ts$|[^/]*\.test\.tsx?$)|^src/frontend/e2e")
for f in files:
    if any(re.search(p,f) for p in S): sens.append(f)
    if f.startswith(".claude/"): areas["agent_infra"]+=1
    elif f=="CLAUDE.md" or f.startswith(".github/"): areas["ci_tooling"]+=1
    elif f.startswith("docs/") or f.endswith(".md"): areas["docs"]+=1
    elif "/Migrations/" in f or f.startswith("tools/schema/"): areas["migration"]+=1
    elif f.startswith("src/frontend/packages/") or f.endswith("app.css"): areas["frontend_shared"]+=1
    elif SCREEN.search(f): areas["frontend_screen"]+=1
    elif f.startswith("src/frontend/"): areas["frontend_shared"]+=1
    elif f.startswith("src/backend/") or f.startswith("tests/") :
        if re.search(r"(Ledger|Posting|Inventory|Costing|Commercial|Stock|Journal|Cash|Tax|Pricing|Purchas|Sales)",f): areas["accounting_inventory"]+=1
        elif re.search(r"(Auth|Rbac|Licen|Permission|Identity|Access|Security|Compan|Part)",f): areas["auth_rbac_licensing"]+=1
        elif re.search(r"(Backup|Restore|Installer|Deploy|Update)",f): areas["backup_installer"]+=1
        else: areas["backend"]+=1
    elif f.startswith(".github/") or f.startswith("tools/") or f.startswith("scripts/"): areas["ci_tooling"]+=1
    else: areas["other"]+=1
light=areas["docs"]
comp = len(files)==0 or light!=len(files)
print(json.dumps({"files":len(files),"areas":areas,"security_sensitive":sens,"comprehensive_checks":comp}))
PY
