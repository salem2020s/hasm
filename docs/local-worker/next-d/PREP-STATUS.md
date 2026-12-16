# LB-MASTER-03-FULL preparation status (resumable; Cloud half-A work stopped by owner decision, 2026-12-16)

Branch `claude/lb-master-03-full-prep` (documents only; no code, no launch ref, nothing admitted, no PR). Handed to ChatGPT to continue. Provisional base `origin/feature/batch-1-2-cloud` @ `48e77c73e`. Nothing here touches LB-MASTER-02-FULL or its branches.

## DONE
- `docs/local-worker/next-d/RECON-A.md`: reconciliation of half A (T-SEC-005, T-LNX-001..006, T-QA-005..008, T-UI-002..006 and all other Local-capable inventory tasks) with evidence and classification, residue of the six checker prefixes, and the selected half-A slice list (commit: see `git log` of this branch, "wip(docs): LB-MASTER-03-FULL half A reconciliation").

## PARTIAL
- RECON-A.md section 4 names the selected slices (M3-QA-01..03, M3-DOC-01/02, M3-LNX-01..03, M3-UI-01..04) but their detailed specification (`SLICES-A.md`: file allow-lists, acceptance, tests, PG requirements) was NOT written. RECON-A.md references `SLICES-A.md`, `RECON-B.md`, `RECONCILIATION.md`, `CHECKER-EXTENSION.md` and `checker-extension.patch`: none of these exist yet.

## NOT STARTED
Assignment (LB-MASTER-03-FULL), admission manifest and validator run, TASK-LIST, FILE-SCOPE, DEPENDENCY-MAP, integrated RECONCILIATION, BLOCKERS-AND-DEPENDENCIES, COST-ESTIMATE, OWNER-LAUNCH (startup prompt), REVIEW-REQUEST, integration of half B (`origin/claude/lb-master-03-full-prep-b` did not exist when last fetched), checker-extension patch.

## Reconciliation facts verified (do not redo)
1. LB-MASTER-02-FULL is already delivered on `origin/local/lb-next` @ `5f15237460ae4ccb83bb3e3a6cec305f1f501d64` ("all 33 slices delivered, LOCAL EVIDENCE"; `docs/evidence/lb-next/FINAL.md`: 19 PG classes, 89 tests executed = expected, 0 skipped, 0 failed; unit 7920 passed). Not reviewed or integrated into the base: the final 03 base must be pinned after that review. Read only, nothing touched.
2. The real checker (`hasm_console_lb_next.py` from `chatgpt/console-v08`, copy at `/tmp/claude-0/s/831320790235/scratchpad/cons`, run via `/tmp/claude-0/s/831320790235/scratchpad/validate-continuation.py <consdir> <manifest> <base-ref> <assignment>`) hard-codes `NEXT_IDS = P-REC,P-RPT,P-RES,P-FXS,P-PUR,P-SAL,P-QA`, exact `.cs` paths only under six prefixes (`Recurring/`, `Reporting/Designer/`, `Inventory/Reservations/`, `Ledger/FxRates/`, `Purchasing/`, `Sales/`) plus the unit/integration test projects, all seven phases mandatory, QA phase = `tests/integration/.../Invariants/` new files only, `.md`/`.ts`/`.sh` paths refused, `capabilities` must be `[]`, existing evidence files cannot be edited (use a new evidence dir). Consequence: a package covering ageing/reports, Notification Center, print, admin, Linux scripts, E2E specs or UI cannot pass unmodified; it needs a minimal checker extension (lead/owner decision, launcher change) or must be split by mechanism: backend items into the six prefixes only where they genuinely belong, frontend through the LW-V4 mechanism (`docs/local-worker/v4/V4-PHASE-MANIFEST.json`, owner scope file).
3. After 02-FULL, no genuine production work is left in the six prefixes (RECON-A.md section 3): REC-03 and designer audit are Cloud, FXS-01/06 owner (OA-23), PUR-05 and SAL-05 blocked.
4. Already delivered or reserved elsewhere (exclude): T-LNX-001/002/004 static delivery (`4102b1465`, `deploy/linux/*`, `scripts/linux/*`, `Lw20/LinuxDeploymentFilesTests.cs`), T-QA-008 (`3e5a1aaa3`), T-UI-002 and T-UI-004 part (LW-V4-P1/P2, RESERVED-AT-PIN, `docs/COORDINATION.md`), `pages/Lw16`, `Lw26`, `Lw27` screens exist. T-SEC-005 has no Local residue (`SEC-005-STATUS.md`). T-LNX-003, T-LNX-006 Cloud/owner.
5. Selected-READY half A: T-QA-005 remainder (assistance-guide/Learning Mode real-backend scenario; e2e-019 covers preferences), T-QA-006 (21.9 browser scenario, 21.10 restore-path gap class; 21.8 paid path blocked), T-QA-007 drafts, T-LNX-005 staged drafts (blocked on UPD-002 apply), T-UI-005 purchasing and sales screens (backend endpoint files exist, route mapping unwired: Cloud; no page or api-client yet; specs DS-02, DS-03), T-UI-003 designer editors with SP-5/SP-6 fallbacks (SP-4..8 not in `packages/ui`).
6. Inventory rows T-LNX-001/002/004/QA-008/UI-00x are stale against source (see 4); the inventory is dated 2026-12-14.
7. Format references: next-c documents live on `origin/claude/lb-master-02-full-prep` (`docs/local-worker/next-c/*`), including a 46-entry manifest; copy their structure.

## Resume
Next steps in order: fetch half B if it exists; write SLICES-A.md; decide checker route (extension patch vs split mechanisms) with the lead; then the NOT STARTED list above.
