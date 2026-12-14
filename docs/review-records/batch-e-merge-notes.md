# Batch E merge notes (claude/batch-e, 2026-12-14)

Base origin/main 854c980d. Integration only; no new feature code. Merged with `--no-ff`. The branch was rebuilt once after the coordinator's update (freeze of the multi-agent initiative, new heads); nothing was pushed before.

## Code sources merged (Opus approve record at the exact head, copied to docs/review-records/)
1. claude/wire-expiry-correction 7681af93 (`wire-expiry-correction-review.md`). Clean.
2. claude/wire-4-1-s5a-notices 098ac5d2 (`wire-4-1-s5a-notices-review.md`). Conflict in the backend.yml registry line (both sides edited the same line): kept both entries.
3. claude/ct2-access-policy c5aa9c5c (`BRANCH-ct2-access-policy-review-2.md` approve at c5aa9c5c; `BRANCH-ct2-access-policy-review.md` is the earlier febdd039 request-changes review, kept as history). Conflict: registry header text only.
4. claude/console-terminal-flood 19b5f41a (`console-terminal-flood-review-2.md` approve; `-review.md` is the earlier 55521be5 request changes) and claude/console-cr-test b1d3b487 (`console-cr-test-review.md` approve). Clean; Local SDK console files only (scripts/ops/local-sdk).
5. claude/ct1-update-apply-db da70c082 (`CT-1-update-apply-db-review-2.md` approve; `-review.md` earlier 4bc5303b with findings H-1, M-2, M-3). Conflicts: docs/DECISIONS.md (kept both rows: D-596-IMPL and D-628 PROPOSED, no duplicate ids), src/backend/Hasm.Admin/Program.cs usage line (kept CT-2's extended approval-request-access kinds and CT-1's update-approval-request and extended update-apply options). errorCodes.test.ts merged automatically (CT-1 adds Updates/UpdateApproval.cs to the pinned ApprovalService list; CT-2 adds three error codes); vitest passes.

## Docs merged last
roadmap-reconciliation-2026-12-13 (e03871b9; also tools/roadmap/generate.js and phases.js, scripts/ops/roadmap-evidence-refresh.js, none protected), owner-evidence-pg-runner (253766ec; conflict VERIFICATION-BACKLOG V-59: kept the CT-2 "IMPLEMENTED" row, took V-60 and the other new rows), pre-assignment-audit (402c48d1; adds three docs/local-worker files, new files only), cloud-next-tasks (d01d80d8), accounting-m2b (d67b8781; design docs and SQL DRAFT under docs/owner-requests only, verified nothing under tools/schema or migrations), rm8-ready (531828e2). COORDINATION.md section (p) adds the Batch E, CT-2-F6 and Updates reservation rows.

## Not included
claude/local-multi-agent, multi-agent-followups, batch-f, PR 797, docs/lw-packages-2, docs/lw-next-packages, docs/lw-m12-package (frozen / running session, owner freeze), claude/ct2-lows (review running).

## Registry arithmetic (backend.yml EXPECTED, by script)
main 3316 (560 classes). Additions: EndpointConstraintMatrixPart2StockTests +1 (2 to 3), ExpiryCorrectionApiTests +3, SecurityNoticeApiTests +4, AccessPolicyApprovalDatabaseTests +24, UpdateDatabaseOpsTests +4. 3316+36 = 3352, 564 classes, header set to 3352 in a separate `protected(registry)` commit. No class lower than main or any source (script-checked), no duplicate class keys.

## Consistency
Matrix constants (141 probed, shares [..,1]) changed only by the expiry branch. The 3 new error codes (messages.errors.ts, errorCodes.test.ts) come only from CT-2.
