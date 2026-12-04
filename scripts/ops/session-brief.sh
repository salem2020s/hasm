#!/usr/bin/env bash
# One-shot compact session state (read-only): lock, main, open PRs (head + check summary), disk. Replaces repeated manual probes.
# Usage: scripts/ops/session-brief.sh <session-id> [owner/repo]
set -u
SID="${1:?session id}"; REPO="${2:-salem2020s/hasm}"
echo "== lock"; scripts/session/session-lock.sh verify-owner --session "$SID" --for assign 2>&1 | head -1
echo "== main"; gh api "repos/$REPO/commits/main" --jq '.sha[0:8]+" "+.commit.message[0:70]' 2>&1 | head -1
echo "== main runs"; gh api "repos/$REPO/actions/runs?branch=main&per_page=6" --jq '.workflow_runs[]|[.name,.status,.conclusion,.head_sha[0:8]]|@tsv' 2>&1 | head -6
echo "== open PRs"
for n in $(gh api "repos/$REPO/pulls?state=open&per_page=50" --jq '.[].number' 2>/dev/null); do scripts/ops/pr-status.sh "$n" "$REPO" 2>&1 | head -1; done
echo "== disk"; df -h / | tail -1
