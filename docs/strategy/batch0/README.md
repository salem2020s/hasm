# Batch 0: questions, answers and decisions (preparation folder)

Status: PREPARATION, documentation only. Prepared 2026-12-14 on `origin/main` `bdaf9a996e02c44a602d6ae9555453079d28e5a8` by a Claude Cloud agent for review by Claude Cloud (lead), ChatGPT and the Product Owner. Nothing in this folder is an owner decision, an authorization, an activation, a protected-file change or a professional sign-off. Approved decisions are cited, not reopened (D-619); where trackers contradict each other the register says so (findings 1-12 at the top of the register).

## 1. Files

| File | Purpose |
|---|---|
| [QUESTION-REGISTER.md](QUESTION-REGISTER.md) | The single source of truth: 223 questions with the owner's 13 fields, classification, status and (for APPROVED and PROPOSED entries) the answer text. |
| [ANSWER-REGISTER.md](ANSWER-REGISTER.md) | Generated-style index of the register (id, status, reconciled disposition, owner decision needed, class, blocks, batch tag, DP cross-reference, link) with status and disposition counts. It holds no answer text of its own. |
| [OWNER-DECISIONS-OUTSTANDING.md](OWNER-DECISIONS-OUTSTANDING.md) | The consolidated residual owner actions after the 2026-12-14 acceptance: what is accepted (do not re-ask), the genuine residual decisions D1-D9, future exact-artifact authorizations, outstanding external evidence and reported conflicts; the former sittings A-G only as an appendix mapping. |
| [reconciliation/](reconciliation/) | The reviewed reconciliation fragments R1-R3 and the independent reviews REVIEW-R1-R3.md and REVIEW-R2.md that produced the per-entry "Reconciled" lines. |
| [RESEARCH-PLAN.md](RESEARCH-PLAN.md) | Research packages RP-01..RP-12 for the 46 research and professional-validation entries: what, sources, who (ChatGPT, owner, specialist), and which workstreams wait. |

Companion documents: the batch definitions, task lists and dependency analysis are in [`../`](../README.md) ([BATCH-1-PLAN.md](../BATCH-1-PLAN.md), [BATCH-2-PLAN.md](../BATCH-2-PLAN.md), [REMAINING-WORK-INVENTORY.md](../REMAINING-WORK-INVENTORY.md), [DEPENDENCY-MAP.md](../DEPENDENCY-MAP.md)); contradictions found while reconciling the two sets are in [../RECONCILIATION-LOG.md](../RECONCILIATION-LOG.md).

## 2. Counts (main `bdaf9a99`)

- Questions: 223 (221 prepared plus Q-ADM-011 and Q-UI-005 added by the reconciliation, see ../RECONCILIATION-LOG.md). Original status: APPROVED 54, PROPOSED 144, OPEN 25 (history). Reconciled disposition after the 2026-12-14 owner acceptance: ACCEPTED-APPROVED 54, ACCEPTED-RECOMMENDED 79, ACCEPTED-CONDITIONAL 65, OPEN 25 (acceptance is of directions only; nothing is authorized or signed off). Batch: BATCH-1 150, BATCH-2 67, both 6.
- Product Owner decision or authorization needed (original field 11): 112 (61 ACCEPTED-CONDITIONAL, 32 ACCEPTED-RECOMMENDED, 19 OPEN after reconciliation); the residual owner actions are listed in OWNER-DECISIONS-OUTSTANDING.md.
- Class: PRODUCT-BEHAVIOUR 76, TECH 53, OWNER-AUTHORIZATION 39, ACCT-RESEARCH 27, LEGAL-REG-RESEARCH 12, COMMERCIAL 8, PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE 8.
- Blocks (all entries): implementation 90, activation 48, release 17, validation 16, none 52.
- Area: ACC 21, CDF 18, INV 16, CASH 14, PUR 13, FX 11, LIC 11, RPT 10, MIG 10, ADM 11, SAL 9, AR 9, SEC 9, QA 9, TAX 8, PRT 8, BKP 7, IDN 6, WIN 6, UPD 4, LNX 4, DSK 4, UI 5.
- Every DP-01..DP-25 of the 2026-12-14 owner package is absorbed by at least one entry (cross-reference in OWNER-DECISIONS-OUTSTANDING.md Appendix B).

## 3. How to review and answer (exact convention)

1. **Where an answer is recorded:** only in the register entry. The first line of every entry has the form
   `- **Status:** PROPOSED · **Class:** ... · **PO approval:** Y · **Blocks:** ... · **Batch:** ...`
2. **Owner answer:** change the word after `**Status:**` and add one line directly below that first line:
   - accept the recommendation: `**Status:** DECIDED` and `- **Decision:** OWNER 2026-MM-DD: accept PROPOSED answer.`
   - choose another option: `**Status:** DECIDED` and `- **Decision:** OWNER 2026-MM-DD: option <X>; <one sentence>.`
   - exact-hash authorization: `**Status:** AUTHORIZED` and `- **Decision:** OWNER 2026-MM-DD: I authorize exact bytes sha256 <hash> of <path> (<commit>).` (any byte change or renumbering voids it, as in the 2026-12-14 package)
   - defer: `**Status:** DEFERRED` and `- **Decision:** OWNER 2026-MM-DD: deferred until <milestone>; stays fail-closed.`
   - reject the premise or ask for more: `**Status:** RETURNED` and `- **Decision:** OWNER 2026-MM-DD: <what is missing>.`
   The owner may also answer in conversation with lines like `Q-SAL-003 accept; Q-ACC-011 option B; Q-WIN-001 authorize <hash>`; the lead then writes them into the entries with the same format and the date of the owner message.
3. **Lead (TECH entries, PO approval N):** `**Status:** DECIDED` with `- **Decision:** LEAD (D-048) 2026-MM-DD: ...`, and the decision is recorded once in `docs/DECISIONS.md`.
4. **ChatGPT / research results:** never change Status. Add evidence to the entry's Evidence line as `VERIFIED(docs/sources/<file>)` and keep PENDING-EVIDENCE wording until the specialist or owner decides (RESEARCH-PLAN.md, delivery convention).
5. **After any edit:** regenerate ANSWER-REGISTER.md from the register (same columns; DECIDED, AUTHORIZED, DEFERRED, RETURNED join the status counts) and carry each owner decision once into `docs/DECISIONS.md` and the owner-decision register of `docs/INTEGRATION-STATUS.md` in the same PR. Those two files are NOT edited by this folder's preparation.
6. **Never:** re-ask an APPROVED entry, change an id, or treat a PROPOSED answer as decided.

## 4. Recommended order of review

1. Findings 1-12 at the top of the register (one confirmation line, section 1 of OWNER-DECISIONS-OUTSTANDING.md).
2. Residual decisions D1-D9 of OWNER-DECISIONS-OUTSTANDING.md section 2, each at the milestone stated there.
3. Start the long-lead external items (specialist, sources, signing certificate, hosting, reference environment; D8, D9) now as calendar items.
4. Exact-artifact authorizations (section 3 there) only when the lead presents generated bytes, review records and migration numbers (Q-ADM-010 first); never earlier.

## 5. Scope and limits of this preparation

- Sources read: progress audit 2026-12-14 (sections 5, 7, 8, 14, 15, 20), the 2026-12-14 owner package ([docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md](../../owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md)), SRS (full), ROADMAP OD/T table, DECISIONS (index plus the rows cited), the 2026-12-10 FINAL package, the 2026-12-11 consolidated decisions, the 2026-12-13 owner report, VERIFICATION-BACKLOG, RELEASE1-ACCEPTANCE, REPORTING-REQUIREMENTS, ACCOUNTING-STANDARDS-AND-REFERENCES (index and cited entries), ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS, phase documents 3.8C, 3.8D revaluation, 3.14 gap audit, 3.15 CP4a, 3.16, 3.17, 3.18, 3.19, 3.27 M2b, 4.1, 4.2 (plan, architecture section 13, D-569 audit), 4.3 CP-9A requests, 4.4, 4.5 (early-preview plan, E4 layout), 4.6, 4.7, LW-M3/LW-M12 NEEDS, LW-M15 package (branch, not used as a plan), and targeted source code (`PermissionCatalog.cs`, `ChequeStateMachine.cs`, `PasswordPolicy.cs`, designer and print layout files).
- NOT read in full (UNVERIFIED where an entry relies on them): `docs/ESC-1-ESC-2-ACCOUNTING-DESIGN.md`, `docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md`, `docs/LICENSING-AZURE-OPTIONS.md` beyond section 8, review records under `docs/review-records/`, the PHASE-3.7C transfer design, the PA-2 validation report.
- No build, test or PostgreSQL run was executed (documentation only). The Batch field is mapped as described in section 6.

## 6. Batch field: mapping rule (applied 2026-12-14)

The Batch field of every entry is `BATCH-1`, `BATCH-2` or `both`, followed by the workstream tag `[WS-x]` that was there before. BATCH-1 and BATCH-2 are the task sets of [BATCH-1-PLAN.md](../BATCH-1-PLAN.md) and [BATCH-2-PLAN.md](../BATCH-2-PLAN.md) (proposed Local and proposed Cloud, see [../ASSIGNMENT-RECOMMENDATION.md](../ASSIGNMENT-RECOMMENDATION.md)). Rule, in this order:

1. **Direct:** the batch(es) of the tasks that reference the question id in their Batch-0 column (121 entries). One batch gives that batch; tasks in both batches give `both`.
2. **Area:** if no task references the question, the batch of the tasks of the same area prefix (Q-FIN-nnn: tasks T-FIN-nnn) when all tasks of that area are in one batch (78 entries).
3. **Workstream:** otherwise the dominant batch of the questions with the same `WS-x` tag that were mapped directly (24 entries).

The mapping decides nothing: a question marked BATCH-2 may still block a BATCH-1 task through its own Dependencies line, and answered or APPROVED questions carry a batch only for navigation. Status values are unchanged by the mapping.

## 7. Reconciliation of the 2026-12-14 owner acceptance

Every register entry carries one "Reconciled" line (disposition, blocks, needed-at milestone, responsible party, binding conditions, evidence to close), derived from [reconciliation/](reconciliation/) after the independent reviews. New findings, each reported once: R1 (Q-ACC-008 default, Q-PRT-005 label default, Q-ACC-004 option B scope), R2 (Q-S9 tracked-item sales versus SRS 9.1; Q-CDF-010 versus SRS 12 bullet 2 and D-024; migration 0071 premises for Q-CASH-004/005/006; D-206 citation; Q-CASH-013 split), R3 (Q-SEC-008 versus D-627; Q-SEC-005 versus D-279 (4); migration number allocation). See OWNER-DECISIONS-OUTSTANDING.md section 5 and ../RECONCILIATION-LOG.md section D. The acceptance is recorded as D-633 and owner row `OWNER-2026-12-14-BATCH0-ACCEPTANCE`.
