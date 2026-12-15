# cu1-codes-2 state (branch claude/cu1-codes-2, decision D-642; stacked on claude/perm-prereqs 6c1868982)
DONE: 23 catalogue-only codes (see D-642), 8 new PermissionAction members (Prepare, Accept, Run, Share, Flow, Settle, Stop, Skip), exclusion list Cu1Codes, classification entries, pin tests.
EDITED perm-prereqs-owned test pins (unavoidable, never lowered): PrivilegedAccessTests (two sets pins extended, "not created" lists reduced to the still-uncreated codes), ChequeReceivablesReadUnitTests (cheque resource no longer view-only), CashTransferUnitTests (print code), AccessModelTests (seed equality exclusion).
TESTS RUN: Hasm.Infrastructure.Tests 5963 passed 0 failed; Hasm.Api.Tests 448 passed. PostgreSQL facts NOT RUN. Hosted CI NOT VERIFIED.
