#!/bin/bash
# HASM disk guard (owner policy 2026-11-30, docs/SESSION-ROTATION.md section 11). Usage:
#   scripts/session/disk-guard.sh check                 print usage; exit 0 if used < 80 % and free >= 15 GB, 1 otherwise
#   scripts/session/disk-guard.sh clean [--worktrees]   safe cleanup (see below)
#   scripts/session/disk-guard.sh ensure [min_gb]       check -> clean when used >= 80 % or free < min_gb (default 15) -> re-check;
#                                                       exit 2 when still short (then: safe handover, SESSION-ROTATION section 11)
# Safe cleanup removes ONLY regenerable verify-test temporary copies:
#   * /tmp directories whose NAME matches hasm-(docs2|docs|bypass|bypass2|cli|guard|prt|prt2|reg|report|scan|sg|shard|trx)-XXXXXX
#     (created by tools/verify/tests; the largest are hasm-docs2-*, about 4.5 GB each) AND that are older than 60 minutes AND
#     contain neither postmaster.pid nor .hasm-disposable-test-cluster.
#   * with --worktrees: GIT-IGNORED bin, obj, node_modules, dist inside .claude/worktrees/agent-* (ONLY when the lead has no running agent).
# It NEVER touches: /tmp/hasm-test, /tmp/hasm-pgw-*, /tmp/hasm-pg1-*, /tmp/hasm-e2e-*, /tmp/hasm-iso-capacity (live clusters, locks, secrets:
# those belong to new-/destroy-test-cluster.sh and run-isolated.sh --recover), result folders (test evidence), sources, uncommitted changes,
# git objects, worktrees, ~/.nuget, SDKs, databases, keys or credentials.
set -u
THRESH=80
cmd=${1:-check}; shift || true
ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
used() { df -P / | awk 'NR==2{gsub("%","",$5); print $5}'; }
free_gb() { df -P -BM / | awk 'NR==2{gsub("M","",$4); printf "%d", $4/1024}'; }   # floor, never rounds up
num() { case "$1" in ''|*[!0-9]*) return 1;; *) return 0;; esac; }
report() { echo "disk: used $(used)% free $(free_gb) GB"; }
short() { # 0 = short (or unreadable: fail closed)
  local u f min=$1; u=$(used); f=$(free_gb)
  num "$u" && num "$f" || return 0
  [ "$u" -ge $THRESH ] || [ "$f" -lt "$min" ]
}
clean() {
  local wt=0; [ "${1:-}" = "--worktrees" ] && wt=1
  find /tmp -maxdepth 1 -type d -mmin +60 -regextype posix-extended \
    -regex '/tmp/hasm-(docs2|docs|bypass|bypass2|cli|guard|prt|prt2|reg|report|scan|sg|shard|trx)-[A-Za-z0-9]{6}' -print0 2>/dev/null |
  while IFS= read -r -d '' d; do
    [ -L "$d" ] && continue
    [ -e "$d/postmaster.pid" ] || [ -e "$d/.hasm-disposable-test-cluster" ] && continue
    rm -rf -- "$d"
  done
  if [ $wt = 1 ]; then
    for w in "$ROOT"/.claude/worktrees/agent-*; do
      [ -d "$w" ] || continue
      find "$w" -type d \( -name bin -o -name obj -o -name node_modules -o -name dist \) -prune -print0 2>/dev/null |
      while IFS= read -r -d '' d; do
        # only paths git ignores (never tracked content)
        git -C "$w" check-ignore -q -- "$d" 2>/dev/null && rm -rf -- "$d"
      done
    done
  fi
}
case "$cmd" in
  check) report; short 15 && exit 1; exit 0 ;;
  clean) report; clean "${1:-}"; report ;;
  ensure)
    min=${1:-15}; num "$min" || { echo "disk: min_gb must be a number"; exit 64; }
    report
    if short "$min"; then clean; report; fi
    if short "$min"; then echo "disk: still short after safe cleanup (need < $THRESH% used and >= $min GB free): hand over to a fresh session (SESSION-ROTATION section 11)"; exit 2; fi ;;
  *) echo "usage: disk-guard.sh check|clean [--worktrees]|ensure [min_gb]"; exit 64 ;;
esac
