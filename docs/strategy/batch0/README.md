# Batch 0: questions, answers and decisions (preparation folder)

Status: PREPARATION, documentation only. Prepared 2026-12-14 on `origin/main` `bdaf9a996e02c44a602d6ae9555453079d28e5a8` by a Claude Cloud agent for review by Claude Cloud (lead), ChatGPT and the Product Owner. Nothing in this folder is an owner decision, an authorization, an activation, a protected-file change or a professional sign-off. Approved decisions are cited, not reopened (D-619); where trackers contradict each other the register says so (findings 1-12 at the top of the register).

## 1. Files

| File | Purpose |
|---|---|
| [QUESTION-REGISTER.md](QUESTION-REGISTER.md) | The single source of truth: 223 questions with the owner's 13 fields, classification, status and (for APPROVED and PROPOSED entries) the answer text. |
| [ANSWER-REGISTER.md](ANSWER-REGISTER.md) | Generated-style index of the register (id, status, owner decision needed, class, blocks, batch tag, DP cross-reference, link) with status counts. It holds no answer text of its own. |
| [OWNER-DECISIONS-OUTSTANDING.md](OWNER-DECISIONS-OUTSTANDING.md) | The 112 entries that need the Product Owner, grouped into sittings A-G (DP ids of the 2026-12-14 package reused), with a blocker view and the list of items that can safely wait. |
| [RESEARCH-PLAN.md](RESEARCH-PLAN.md) | Research packages RP-01..RP-12 for the 46 research and professional-validation entries: what, sources, who (ChatGPT, owner, specialist), and which workstreams wait. |

Companion documents: the batch definitions, task lists and dependency analysis are in [`../`](../README.md) ([BATCH-1-PLAN.md](../BATCH-1-PLAN.md), [BATCH-2-PLAN.md](../BATCH-2-PLAN.md), [REMAINING-WORK-INVENTORY.md](../REMAINING-WORK-INVENTORY.md), [DEPENDENCY-MAP.md](../DEPENDENCY-MAP.md)); contradictions found while reconciling the two sets are in [../RECONCILIATION-LOG.md](../RECONCILIATION-LOG.md).

## 2. Counts (main `bdaf9a99`)

- Questions: 223 (221 prepared plus Q-ADM-011 and Q-UI-005 added by the reconciliation, see ../RECONCILIATION-LOG.md). Status: APPROVED 54, PROPOSED 144, OPEN 25. Batch: BATCH-1 150, BATCH-2 67, both 6.
- Product Owner decision or authorization needed: 112 (all of them PROPOSED or OPEN).
- Class: PRODUCT-BEHAVIOUR 76, TECH 53, OWNER-AUTHORIZATION 39, ACCT-RESEARCH 27, LEGAL-REG-RESEARCH 12, COMMERCIAL 8, PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE 8.
- Blocks (all entries): implementation 90, activation 48, release 17, validation 16, none 52.
- Area: ACC 21, CDF 18, INV 16, CASH 14, PUR 13, FX 11, LIC 11, RPT 10, MIG 10, ADM 11, SAL 9, AR 9, SEC 9, QA 9, TAX 8, PRT 8, BKP 7, IDN 6, WIN 6, UPD 4, LNX 4, DSK 4, UI 5.
- Every DP-01..DP-25 of the 2026-12-14 owner package is absorbed by at least one entry (cross-reference in OWNER-DECISIONS-OUTSTANDING.md section 4).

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

1. Findings 1-12 at the top of the register (one confirmation line, section 3 of OWNER-DECISIONS-OUTSTANDING.md).
2. Sitting A (permissions and presets) and Sitting B (accounting and business policy): largest unblock, no SQL bytes needed.
3. Start Sitting F items now as calendar items (specialist, sources, signing certificate, hosting, reference environment).
4. Sittings C, D and G when the lead presents generated bytes, review records and migration numbers (Q-ADM-010 first).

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
