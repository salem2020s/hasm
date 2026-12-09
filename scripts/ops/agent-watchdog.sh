#!/usr/bin/env bash
# Subagent progress watchdog (owner rule 2026-12-09). Usage (run under Monitor, one per active subagent):
#   agent-watchdog.sh <agent-id> <watch-dir> [interval-seconds=300] [max-checks=12]
# Every interval it samples measurable progress: the newest mtime under <watch-dir> (artifacts, logs, test
# output; node_modules/.git excluded), the file count there, and the agent transcript mtime. It prints
# "PROGRESS ..." only when something changed, and "STALL ..." (with the process list) when nothing changed
# for a full interval. A STALL means: investigate NOW (ps, newest log, what it waits for), then recover or
# reassign (SendMessage with the diagnosis, or a new agent on the same worktree) preserving completed work.
set -u
id="${1:?agent id}"; dir="${2:?watch dir}"; every="${3:-300}"; max="${4:-12}"
tr=$(ls /root/.claude/projects/*/*/subagents/agent-"$id".jsonl /root/.claude/projects/*/subagents/agent-"$id".jsonl 2>/dev/null | head -1)
sample() {
  local a n t
  a=$(find "$dir" -path '*/node_modules' -prune -o -path '*/.git' -prune -o -type f -printf '%T@\n' 2>/dev/null | sort -n | tail -1)
  n=$(find "$dir" -path '*/node_modules' -prune -o -path '*/.git' -prune -o -type f -print 2>/dev/null | wc -l)
  t=$([ -n "$tr" ] && stat -c %Y "$tr" 2>/dev/null || echo 0)
  echo "${a:-0}|$n|$t"
}
prev=$(sample)
for _ in $(seq 1 "$max"); do
  sleep "$every"
  cur=$(sample)
  if [ "$cur" = "$prev" ]; then
    echo "STALL agent=$id no change in ${every}s (artifacts|files|transcript=$cur)"
    ps -eo pid,etime,args | grep -E 'playwright|vitest|vite|dotnet|npm|chrome' | grep -v grep | cut -c1-160 | head -8
  else
    echo "PROGRESS agent=$id $prev -> $cur"
  fi
  prev=$cur
done
echo "WATCHDOG-END agent=$id"
