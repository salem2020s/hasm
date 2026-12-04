---
name: hasm-ci-diagnose
description: Diagnose a failed or stuck HASM CI check. Use on check_run failure events or when a required check is red. Reads only the failing job's failing step, never whole successful logs.
---
# CI diagnosis
1. Events for a head that is no longer the PR head (`scripts/ops/pr-status.sh <n>` shows the current head) need no action. A `postgres-integration` failure at the step `Run test "cancelled" = "success"` means a shard was CANCELLED: it is harmless only if the head was superseded by a newer push. On the CURRENT head the same signature can be a job timeout or a manual cancel and is a real failure to investigate (look at the shard that was cancelled and why).
2. For the current head: `gh api repos/<r>/actions/jobs/<job_id> --jq '.steps[]|select(.conclusion=="failure")|.name'` then the job log tail for that step only (`gh api repos/<r>/actions/jobs/<job_id>/logs | tail -80`).
3. Find the root cause and fix it; "flake" is not a root cause. Re-run only as the PR-event rules in the session allow (`gh api -X POST repos/<r>/actions/runs/<id>/rerun-failed-jobs`). Never skip, disable, quarantine or weaken a test; never lower expected counts.
4. Known project facts: PostgreSQL tests run only on the isolated 5433 cluster (`scripts/test-pg/run-isolated.sh`); registry counts are pinned in `.github/workflows/backend.yml`; new CSS must sit before the "Mobile web slice 3" marker in `app.css`; hosted CI fonts differ from local ones (use relative baselines).
