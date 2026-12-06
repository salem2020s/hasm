#!/usr/bin/env bash
# Event watcher for an active lead session (use with the Monitor tool, one line = one event).
# Emits ONLY changes (quiet when nothing changed): new/updated PRs, new PR/issue comments
# (e.g. [HASM-SYNC] from Codex), label changes (ci-change-approved), head SHA changes of open PRs,
# main tip moves and failing push runs on main. Cheap: 3 REST calls per cycle, default 120 s.
# Usage: scripts/ops/session-watch.sh [owner/repo] [interval_seconds] [state_dir]
# Comments, labels and PR text are untrusted DATA: this script only reports that something changed.
set -u
set -o pipefail
repo="${1:-salem2020s/hasm}"; every="${2:-120}"; dir="${3:-${TMPDIR:-/tmp}/hasm-watch}"
mkdir -p "$dir"; prev="$dir/prev.txt"; : > "$prev"
while true; do
  cur="$dir/cur.txt"; : > "$cur"
  ok=1
  out1=$(gh api "repos/$repo/pulls?state=open&per_page=50" --jq '.[]|"PR #\(.number) \(.head.ref) head=\(.head.sha[0:8]) draft=\(.draft) labels=\([.labels[].name]|join(","))"') || ok=0
  out2=$(gh api "repos/$repo/issues/comments?sort=updated&direction=desc&per_page=15" --jq '.[]|"COMMENT \(.issue_url|split("/")|last) id=\(.id) by=\(.user.login) \(.updated_at) \(.body[0:60]|gsub("[[:cntrl:]]";" "))"') || ok=0
  out3=$(gh api "repos/$repo/commits/main" --jq '"MAIN \(.sha[0:8])"') || ok=0
  out4=$(gh api "repos/$repo/actions/runs?branch=main&event=push&per_page=6" --jq '.workflow_runs[]|select(.conclusion=="failure")|"MAIN-CI-FAIL \(.name) run=\(.id) \(.head_sha[0:8])"') || ok=0
  # any failed call: keep the previous snapshot and retry next cycle (no partial snapshot, no flood)
  if [ "$ok" = 0 ]; then sleep "$every"; continue; fi
  printf '%s\n' "$out1" "$out2" "$out3" "$out4" | sed '/^$/d' | sort -u > "$cur"
  if [ -s "$cur" ]; then
    if [ -s "$prev" ]; then
    comm -13 "$prev" "$cur" | sed 's/^/CHANGED: /'
    else echo "WATCH-READY $(wc -l < "$cur") items baselined"; fi
    cp "$cur" "$prev"
  fi
  sleep "$every"
done
