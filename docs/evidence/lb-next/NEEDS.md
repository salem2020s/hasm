# NEEDS (LB-MASTER-01)

| id | exact blocker | evidence path | owner | next action |
|---|---|---|---|---|
| N-1 | Development base is a PRE-AUTHORIZATION CANDIDATE (commit 1255ff80f "never merged until the owner authorizes by hash"); migrations 0076-0082 are not authorized/installed, so every SQL store and every real-PostgreSQL task (M-REC-01/02/05(PG part)/07(PG part), M-RPT-01/02, M-RES-01/02/03/04(SQL part)/06, M-FX-01/02/04(SQL part), M-PUR-01/02, M-QA-01..05) cannot be built or proven on PostgreSQL | docs/evidence/lb-next/PLAN.md | Owner/Cloud | Authorize the development base by hash, then re-admit; Local will implement the SQL stores and invariant classes |
| N-2 | Durable cycle-snapshot / draft linkage (M-REC-06): no column or table in 0073/0079 records the snapshot hash a cycle was first generated from; the in-memory registry is not durable | docs/evidence/lb-next/n1/REQUEST-cycle-snapshot-persistence.md | Cloud | Provide persistence (or confirm the claim row can carry the hash) and an IRecurringSnapshotRegistry adapter |
