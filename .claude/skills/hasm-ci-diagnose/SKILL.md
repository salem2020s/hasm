---
name: hasm-ci-diagnose
description: Diagnose a failed or stuck HASM CI check. Use on check_run failure events or when a required check is red. Reads only the failing job's failing step, never whole successful logs.
---
# CI diagnosis
1. Ignore events for a head that is no longer the PR head (`scripts/ops/pr-status.sh <n>` shows the current head). A `postgres-integration` failure whose failing step is `Run test "cancelled" = "success"` belongs to a superseded head.
2. For the current head: `gh api repos/<r>/actions/jobs/<job_id> --jq '.steps[]|select(.conclusion=="failure")|.name'` then the job log tail for that step only (`gh api repos/<r>/actions/jobs/<job_id>/logs | tail -80`).
3. Find the root cause and fix it; a job gets at most one re-run (`gh api -X POST .../actions/runs/<id>/rerun-failed-jobs`), "flake" is not a root cause. Never skip, disable, quarantine or weaken a test; never lower expected counts.
4. Known project facts: PostgreSQL tests run only on the isolated 5433 cluster (`scripts/test-pg/run-isolated.sh`); registry counts are pinned in `.github/workflows/backend.yml`; new CSS must sit before the "Mobile web slice 3" marker in `app.css`; hosted CI fonts differ from local ones (use relative baselines).
