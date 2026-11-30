#!/bin/bash
# HASM disk guard (owner policy 2026-11-30). Usage:
#   scripts/session/disk-guard.sh check                 print usage; exit 0 if used < 80 %, 1 otherwise
#   scripts/session/disk-guard.sh clean [--worktrees]   safe cleanup (see below)
#   scripts/session/disk-guard.sh ensure [min_gb]       check -> clean when used >= 80 % or free < min_gb (default 15) -> re-check;
#                                                       exit 2 when still short (then: safe handover, docs/SESSION-ROTATION.md section 11)
# Safe cleanup removes ONLY regenerable data:
#   * /tmp/hasm-* temp directories older than 15 minutes (created by tools/verify/tests and the isolated test runners; the largest
#     are /tmp/hasm-docs2-*, about 4.5 GB each, one per verify-test run);
#   * with --worktrees: bin, obj, node_modules, dist inside .claude/worktrees/agent-* (build output; ONLY when the lead has no running agent).
# It never touches: sources, uncommitted changes, git objects, worktrees themselves, ~/.nuget, SDKs, databases, keys or credentials.
set -u
THRESH=80
cmd=${1:-check}; shift || true
used() { df -P / | awk 'NR==2{gsub("%","",$5); print $5}'; }
free_gb() { df -P -BG / | awk 'NR==2{gsub("G","",$4); print $4}'; }
report() { echo "disk: used $(used)% free $(free_gb) GB"; }
clean() {
  local wt=0; [ "${1:-}" = "--worktrees" ] && wt=1
  # skip anything a running verify test or runner may use (modified in the last 15 minutes)
  find /tmp -maxdepth 1 -type d -name 'hasm-*' -mmin +15 -exec rm -rf {} + 2>/dev/null
  if [ $wt = 1 ]; then
    for d in /home/user/hasm/.claude/worktrees/agent-*; do
      [ -d "$d" ] && find "$d" -type d \( -name bin -o -name obj -o -name node_modules -o -name dist \) -prune -exec rm -rf {} + 2>/dev/null
    done
  fi
}
case "$cmd" in
  check) report; [ "$(used)" -lt $THRESH ] ;;
  clean) report; clean "${1:-}"; report ;;
  ensure)
    min=${1:-15}; report
    if [ "$(used)" -ge $THRESH ] || [ "$(free_gb)" -lt "$min" ]; then clean; report; fi
    if [ "$(used)" -ge $THRESH ] || [ "$(free_gb)" -lt "$min" ]; then
      echo "disk: still short after safe cleanup (need <$THRESH% used and >= $min GB free): hand over to a fresh session"; exit 2
    fi ;;
  *) echo "usage: disk-guard.sh check|clean [--worktrees]|ensure [min_gb]"; exit 64 ;;
esac
