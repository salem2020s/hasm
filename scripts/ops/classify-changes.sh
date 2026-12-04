#!/usr/bin/env bash
# Classify the files changed between origin/main and a ref into risk areas (deterministic, read-only).
# Usage: scripts/ops/classify-changes.sh [ref=HEAD] [base=origin/main]
# Output: JSON {"areas":{...counts...},"protected":[...],"comprehensive_checks":true|false}. Renames count under BOTH paths.
# comprehensive_checks=true when CLAUDE.md "Change-aware testing" says run everything (accounting/posting, inventory costing,
# migrations, auth/RBAC/licensing, backup/restore, installer/deployment, shared components, protected CI files).
set -eu
REF="${1:-HEAD}"; BASE="${2:-origin/main}"
files=$(git diff --name-status -M "$BASE...$REF" | awk '{for(i=2;i<=NF;i++) print $i}' | sort -u)
python3 - "$files" <<'PY'
import sys,json,re
files=[f for f in sys.argv[1].split("\n") if f]
areas={"docs":0,"frontend":0,"frontend_shared":0,"backend":0,"migration":0,"accounting_inventory":0,"auth_rbac_licensing":0,"backup_installer":0,"ci":0,"other":0}
prot=[]
P=[r"^CLAUDE\.md$",r"^\.github/",r"^tools/verify/",r"^tools/roadmap/",r"^docs/SRS\.md$"]
for f in files:
    if any(re.search(p,f) for p in P): prot.append(f)
    if f.startswith("docs/"): areas["docs"]+=1
    elif "/Migrations/" in f or f.startswith("tools/schema/"): areas["migration"]+=1
    elif f.startswith("src/frontend/packages/"): areas["frontend_shared"]+=1
    elif f.startswith("src/frontend/"): areas["frontend"]+=1
    elif re.search(r"(Ledger|Posting|Inventory|Costing|Commercial|Stock|Journal)",f) and f.startswith("src/backend/"): areas["accounting_inventory"]+=1
    elif re.search(r"(Auth|Rbac|Licen|Permission|Identity)",f) and f.startswith("src/backend/"): areas["auth_rbac_licensing"]+=1
    elif re.search(r"(Backup|Restore|Installer|Deploy|Update)",f): areas["backup_installer"]+=1
    elif f.startswith("src/backend/"): areas["backend"]+=1
    elif f.startswith(".github/") or f.startswith("tools/") or f.startswith("scripts/"): areas["ci"]+=1
    else: areas["other"]+=1
comp=any(areas[k] for k in ("migration","accounting_inventory","auth_rbac_licensing","backup_installer","frontend_shared","ci")) or bool(prot)
print(json.dumps({"files":len(files),"areas":areas,"protected":prot,"comprehensive_checks":comp}))
PY
