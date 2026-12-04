#!/usr/bin/env bash
# One-shot compact session state (read-only): lock owner, main and its push runs, every open PR, disk.
# Usage: scripts/ops/session-brief.sh <session-id> [owner/repo]
# Any section that cannot be collected prints "ERROR: ..." and the script exits 2 (an empty section never means "nothing").
set -uo pipefail
top=$(git rev-parse --show-toplevel 2>/dev/null) && [ -n "$top" ] && cd "$top" || { echo "ERROR: not a git repository"; exit 2; }
SID="${1:-}"; REPO="${2:-salem2020s/hasm}"; rc=0
[ -n "$SID" ] || { echo "usage: session-brief.sh <session-id> [owner/repo]"; exit 2; }
[[ "$REPO" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || { echo "ERROR: bad repo"; exit 2; }
echo "== lock"; scripts/session/session-lock.sh verify-owner --session "$SID" --for assign 2>&1 | head -1 || rc=2
echo "== main"
gh api "repos/$REPO/commits/main" --jq '.sha[0:8]+" "+.commit.message[0:70]' 2>&1 | head -1
[ "${PIPESTATUS[0]}" = 0 ] || { echo "ERROR: cannot read main"; rc=2; }
echo "== main runs"
out=$(gh api "repos/$REPO/actions/runs?branch=main&per_page=6" --jq '.workflow_runs[]|[.name,.status,.conclusion,.head_sha[0:8]]|@tsv' 2>&1) && printf '%s\n' "$out" || { echo "ERROR: cannot read main runs"; rc=2; }
echo "== open PRs"
nums=$(gh api "repos/$REPO/pulls?state=open&per_page=100" --jq '.[].number' 2>&1) || { echo "ERROR: cannot list open PRs"; rc=2; nums=""; }
[ "$(printf '%s\n' "$nums" | grep -c .)" -ge 100 ] && echo "WARNING: 100 open PRs listed; more may exist"
for n in $nums; do scripts/ops/pr-status.sh "$n" "$REPO" 2>&1 | head -1; done
echo "== disk"; df -h / | tail -1
exit $rc
