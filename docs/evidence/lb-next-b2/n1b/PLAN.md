# n1b P-REC plan (Batch 2)
Six pure, inert components under Hasm.Infrastructure/Recurring/{Cycle,History,Alerts,Policy,Preview,Template}, each with its own unit tests in tests/unit/Hasm.Infrastructure.Tests/Recurring. New files only; no store, clock, I/O or posting call.
B2-REC-1 snapshot (canonical JSON + SHA-256), -2 history projection, -3 alert builder, -4 eligibility/gate policy, -5 forecast, -6 template change planner.
