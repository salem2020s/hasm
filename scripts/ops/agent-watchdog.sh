#!/usr/bin/env bash
# Subagent progress watchdog (owner rule 2026-12-09). Run one per active subagent under Monitor:
#   agent-watchdog.sh <agent-id> <worktree-or-watch-dir> [interval-seconds=300] [max-checks=12]
# READ-ONLY: it never kills, signals or edits anything. Every interval it samples
#   (a) artifacts: newest file mtime and file count under <dir> (node_modules, .git excluded);
#   (b) the agent transcript mtime (its tool calls and replies);
#   (c) CPU ticks (utime+stime) of processes whose cwd is under <dir> (builds, tests, browsers, servers).
# Output per interval:
#   PROGRESS  artifacts or transcript changed.
#   BUSY      nothing new on disk but the worktree's processes consumed CPU: a healthy long build/test; keep waiting,
#             re-check next interval (a BUSY run still has a ceiling: investigate if it exceeds the task's own timeout).
#   STALL     no artifact, transcript or CPU change for a full interval: INVESTIGATE NOW (never auto-terminate).
# Investigation and recovery rules (binding, CLAUDE.md "Subagent progress watchdog"): see what the processes wait on
# (ps, newest log, network/port, lock); SendMessage the agent with the diagnosis first; kill only the stuck PIDs of THAT
# agent (never by process name); before reassigning, stop the old agent (TaskStop) so ONE writer owns the worktree and
# branch, check ListAgents/docs/COORDINATION.md so no duplicate agent and no reserved file or branch is touched; keep every
# completed artifact and commit, never restart finished steps, never rewrite history.
set -u
id="${1:?agent id}"; dir="${2:?watch dir}"; every="${3:-300}"; max="${4:-12}"
dir=$(readlink -f "$dir" 2>/dev/null || echo "$dir")
tr=$(ls /root/.claude/projects/*/*/subagents/agent-"$id".jsonl /root/.claude/projects/*/subagents/agent-"$id".jsonl 2>/dev/null | head -1)
cpu_ticks() {  # sum utime+stime of processes whose cwd is under $dir
  local sum=0 p c u
  for p in /proc/[0-9]*; do
    c=$(readlink "$p/cwd" 2>/dev/null) || continue
    case "$c" in "$dir"|"$dir"/*) u=$(awk '{print $14+$15}' "$p/stat" 2>/dev/null) || continue; sum=$((sum+${u:-0}));; esac
  done
  echo "$sum"
}
disk_sample() {
  local a n t
  a=$(find "$dir" \( -name node_modules -o -name .git \) -prune -o -type f -printf '%T@\n' 2>/dev/null | sort -n | tail -1)
  n=$(find "$dir" \( -name node_modules -o -name .git \) -prune -o -type f -print 2>/dev/null | wc -l)
  t=$([ -n "$tr" ] && stat -c %Y "$tr" 2>/dev/null || echo 0)
  echo "${a:-0}|$n|$t"
}
procs() { for p in /proc/[0-9]*; do c=$(readlink "$p/cwd" 2>/dev/null) || continue; case "$c" in "$dir"|"$dir"/*) echo "pid=${p#/proc/} cpu=$(awk '{print $14+$15}' "$p/stat" 2>/dev/null) $(tr '\0' ' ' < "$p/cmdline" 2>/dev/null | cut -c1-120)";; esac; done | head -10; }
pd=$(disk_sample); pc=$(cpu_ticks)
for _ in $(seq 1 "$max"); do
  sleep "$every"
  cd_=$(disk_sample); cc=$(cpu_ticks)
  if [ "$cd_" != "$pd" ]; then echo "PROGRESS agent=$id artifacts|files|transcript $pd -> $cd_"
  elif [ "$cc" -gt $((pc + ${WATCHDOG_CPU_TICKS:-50})) ]; then echo "BUSY agent=$id no new artifact but worktree processes used $((cc-pc)) CPU ticks (healthy long run; keep waiting)"
  else echo "STALL agent=$id no artifact, transcript or CPU change in ${every}s: INVESTIGATE NOW (no auto-kill)"; procs; fi
  pd=$cd_; pc=$cc
done
echo "WATCHDOG-END agent=$id (max checks reached: re-arm the watchdog if the agent still runs)"
