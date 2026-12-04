#!/usr/bin/env python3
"""Lossless-restructuring check for CLAUDE.md (read-only).
Usage: claude-md-coverage.py <old-CLAUDE.md> <new-CLAUDE.md> <reference.md>
Every non-empty line of the OLD file must appear verbatim (whitespace-normalised) in the NEW file or in the reference file.
Lines that appear in neither are listed as CHANGED: each one must be justified by the independent review (they are the only
places where wording changed). Exit 0 = nothing changed, 1 = some lines changed (list printed), 2 = usage/IO error."""
import sys,re
def norm(t): return re.sub(r"\s+"," ",t).strip()
try:
    old,new,ref=[open(p,encoding="utf-8").read() for p in sys.argv[1:4]]
except Exception as e:
    print("ERROR: %s"%e); sys.exit(2)
hay=norm(new)+" "+norm(ref)
lines=[l for l in old.split("\n") if l.strip()]
changed=[l for l in lines if norm(l) not in hay]
print("old lines: %d, changed (not found verbatim): %d"%(len(lines),len(changed)))
for l in changed: print("CHANGED: "+l[:160])
sys.exit(1 if changed else 0)
