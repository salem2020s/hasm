# Workflow metrics (Local-First Phase-Based workflow vs per-task-PR baseline)

Baseline (per-task PR workflow, 2026-12-10, source: docs/RESTART-HANDOFF.md of that day): 40 PRs merged to main in one day (`git log --first-parent --merges --since=2026-12-10T00:00Z`), each with its own hosted CI cycle, independent review record and merge-main/registry churn. Remote CI runs per PR, waiting time and token use per merged unit: NOT MEASURED for the baseline; fill from `gh api repos/salem2020s/hasm/actions/runs` and session records when first available.

| Phase | Functionality delivered | Local test duration | Remote CI runs | Waiting time | PRs | Tokens (approx.) | Notes |
|---|---|---|---|---|---|---|---|
