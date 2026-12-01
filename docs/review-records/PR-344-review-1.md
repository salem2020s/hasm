# Independent review record

* **Pull request:** #344
* **Head SHA reviewed (full 40 characters):** 24c6cde51513b02bbb19f86e6ef642c18bc925eb
* **Reviewer context:** separate agent (independent adversarial reviewer subagent, Claude Opus model family, claude-opus-5-5), not the author's context; prompt: lead's review brief (owner wording of 2026-12-01, five verification points), read-only detached worktree, no push
* **Scope read:** FULL diff `git diff origin/main...24c6cde5` (origin/main 7949bf2f; 9 files: AUTONOMOUS-STATE.json, DECISIONS.md, INTEGRATION-STATUS.md, OWNER-DECISION-PACKAGE-PHASE-3.15.md, PHASE-3.13-D272-INVARIANT-DESIGN.md, PHASE-3.13-G7-DESIGN.md, PHASE-3.15.md, ROADMAP.md, tools/roadmap/phases.js); package sections 2-4 read in full against D-313; D-202, D-206, D-274 rows; PHASE-3.13-S3G-IMPLEMENTATION-PLAN.md BLOCKER section; grep for Q-P*/Q1/Q2/PW/OQ-3/G7/D-312/D-315 across docs and tools/roadmap
* **Checks run (commands and results):** `node tools/roadmap/generate.js` then `git status --short`: no change (ROADMAP.md is generator output); `node tools/verify/check-docs.js`: passed; `JSON.parse(docs/AUTONOMOUS-STATE.json)`: valid
* **Findings:** 0 Critical, 0 High, 7 Medium, 3 Low:
  * M-1 Medium, docs/PHASE-3.13-S3G-IMPLEMENTATION-PLAN.md:25-31 (not touched by the PR): BLOCKER section still states "G7 remains blocked on the owner answers above" and asks "Which mode is the default per flow" as an owner question; a live open G7 question remains, contradicting D-313/D-314. Add an ANSWERED/superseded marker pointing to D-313/D-314. Open.
  * M-2 Medium, docs/PHASE-3.13-G7-DESIGN.md:21 vs :23: G7a (BEFORE INSERT) requires "the audit event exists", while :23 says the approving transaction writes the audit event LAST; contradictory unless the FK-by-trigger check is deferred. Specify DEFERRED check or order. Open.
  * M-3 Medium, docs/PHASE-3.13-G7-DESIGN.md:19-22: G7a/G7b lock a "flow row" (FOR UPDATE / FOR SHARE) that the data model does not define (append-only version rows only; no row exists before the first version). Define a per-company flow anchor row (or the exact row locked) and state that G7a takes no document locks (D-271/D-274 lock order). Open.
  * M-4 Medium, docs/PHASE-3.13-G7-DESIGN.md:13,19: independence is only approver != submitter; D-206 and the mapping pattern require independence from creator/last editor/submitter. Draft creator/last editor must be recorded and excluded. Open.
  * M-5 Medium, docs/PHASE-3.13-G7-DESIGN.md:48 (AG-6): a startup check of the system-wide type registry against a per-company policy contradicts the per-company model (one company without a policy would block registration for all, or the check is meaningless); decision 1 (per-company refusal) already covers it. Reword. Open.
  * M-6 Medium, docs/DECISIONS.md:298 (D-313 FE-1): equates the owner's "proper invoice variance ... support" with package option P3-B, which the package (:60) says misstates inventory and profit. Record FE-1 as "to be designed and owner-approved; P3-B as described is not proper accounting", not as P3-B. Open.
  * M-7 Medium, docs/PHASE-3.13-G7-DESIGN.md:27-31: mode classification under the policy of stock-moving types other than delivery/receipt/invoice (sales and purchase returns, the P11-2 receipt-correction document) is undefined, e.g. receipt corrections in a direct-only company. Define before activation (add to AG list). Open.
  * L-1 Low, DECISIONS.md:298: P4-a1 meaning omits "who also holds the valuation permission"; c1 omits "per-line base-currency amount ... approved as in (a)"; P11-2 omits the LQ-8 refusal of value corrections after issue. Meanings otherwise match the package (P1-A, P3-A, P4-b1, P7-A, P8-B, P13 a-A/b-A/c-A, SC-Q1-A, SC-Q2-A, PW-A verified). Open.
  * L-2 Low, G7-DESIGN.md:19,30: acknowledgement text column missing from the data model; ContentHash coverage unspecified; "reconciliation empty ... after" unenforceable at approval. Open.
  * L-3 Low: D-312 is used nowhere (DECISIONS goes D-311 -> D-313); state whether reserved. D-315 reserved for CI: no collision. Open.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI on the head; owner wording taken from the brief, not the lead conversation; the design was not checked against SQL (none exists).
* **Verdict:** request changes

## Resolution (author, validated against reviewed head 24c6cde51513b02bbb19f86e6ef642c18bc925eb; fixes in the follow-up commit on the same branch)

* M-1 fixed: SUPERSEDED/ANSWERED marker (D-313, D-314) added to the BLOCKER section of `docs/PHASE-3.13-S3G-IMPLEMENTATION-PLAN.md`; no other live open-G7-question text found by grep.
* M-2 fixed: for the policy table the audit event is written before the policy row; the "audit last" rule applies to document approval; stated in G7a and the audit paragraph.
* M-3 fixed: immutable `CompanyFlowAnchor` table (one row per flow, no mode, not a default) is the lock target; G7a takes no document or line locks; lock order stated.
* M-4 fixed: approver differs from creator, last editor and submitter (D-206); columns added.
* M-5 fixed: AG-6 restated as a per-company activation check.
* M-6 fixed: FE-1 no longer adopts P3-B; a future proper design needs separate owner approval.
* M-7 fixed (routine, no owner item): returns and receipt corrections are source-bound, judged by their source's mode and approval-time policy, not by the current allowed set; counted as open documents for the change rule; AG-8 added.
* L-1 fixed: D-313 now states the valuation-permission condition, c1 specifics and the LQ-8 caveat of P11-2.
* L-2 fixed: AcknowledgementText column with CHECK, ContentHash coverage, reconciliation required at the time of the setting change.
* L-3: D-312 is on PR 343; no action.
* Also recorded: OWNER-2026-12-01-CI-AUTHORIZATION (D-313 and register).
