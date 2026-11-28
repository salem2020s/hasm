# Continuous autonomous development policy (owner instruction, 2026-11-28)

Recorded from the owner's message of 2026-11-28 to the sole active lead session. It adds to, and never weakens, CLAUDE.md (protected, unchanged by this document), the Autonomous merge policy, D-048 and the owner-decision register of docs/INTEGRATION-STATUS.md. Where this text and CLAUDE.md differ, the stricter rule applies. It is not a decision ID: the owner's wording is in the conversation of that date; this file is the durable summary.

## 1. Decide, record, continue
- An open question is checked first against the approved SRS, architecture, decision register and implementation contracts; an existing decision is applied, not re-asked, and approved decisions are not reopened without concrete evidence of a contradiction or serious risk.
- If none answers it, the lead evaluates the options by established accounting and software-engineering practice, picks the one that preserves correctness, security, consistency, maintainability and auditability, records rationale and alternatives (docs/DECISIONS.md, TEAM decision under D-048), and continues.
- Routine accounting implementation choices (FIFO, moving weighted average, deterministic rounding, journal balancing and posting atomicity, periods, reversals and corrections, cost centres, multi-currency precision, approval segregation) follow double-entry practice and the approved requirements: conservative, deterministic, auditable, corrections only through authorized reversal.

## 2. Boundaries that stay with the owner
- Never silently modify posted history; never introduce an unapproved valuation method; never silently expense or capitalize an ambiguous amount; never weaken segregation of duties, reconciliation or database safeguards; never invent a jurisdiction-wide tax or legal rule (configurable, documented behaviour only, unsupported postings stay unavailable).
- A decision that would materially change an approved accounting policy, a legal obligation, a security trust boundary or a production activation requirement is recorded as a TEAM PROPOSAL or PROVISIONAL DESIGN DECISION (never as owner-approved), the affected activation or posting path stays disabled, and the safe independent parts continue. Such items are collected into ONE consolidated owner-review package (question, recommendation, accounting or security rationale, consequences of alternatives, effect on production activation), not asked one by one and not asked twice.

## 3. A blocked feature is not a blocked project
Record the exact blocker and its scope, continue every safe independent slice, move to the next dependency-ready item of docs/ROADMAP.md, and revisit when the prerequisite exists. Agents are not left idle because a review, CI run or owner decision is pending.

## 4. Pull requests
The lead may implement approved scope, open focused short-lived PRs, resolve ordinary conflicts, coordinate migration numbers, fix failures, obtain independent reviews, apply findings and merge eligible PRs only when every gate holds on the exact head: exact-head green hosted CI, valid independent full-diff review record, no Critical or High defect, mergeable, protected-file rules, migration safety. Tests, permissions, audit evidence and validation are never weakened to pass. Security-critical PRs stay Draft while the required independent review is unavailable (PR 238, PR 234). No long-lived integration branch like PR 48.

## 5. Scheduling and usage
- Maintain a dependency-aware queue; after each task verify, review, merge, update minimal state and select the next safe task without a new owner prompt. Prefer finished vertical slices; no speculative work outside Release 1 scope.
- Sonnet lead, normally one subagent (two temporarily when useful), Opus only for difficult independent security or accounting reviews, short focused agents, targeted local tests, full verification at the gates. No second independent lead session, no automatic paid usage; continuing means continuing while the session and allowance last.

## 6. Handoff and reporting
GitHub is the source of truth: docs/RESTART-HANDOFF.md is refreshed at meaningful milestones and before a planned transition or expected exhaustion (main commit, open PRs and remaining work, CI and review results, decisions and provisional proposals, activation prerequisites, next tasks). Owner reports are concise milestone summaries; nothing important lives only in a scratchpad.

## 7. Pull request lifecycle (owner instruction, 2026-11-28)
- Every open PR has an owner (Lead unless a subagent is named), a recorded blocker and an explicit next action in the "PR lifecycle record" of docs/RESTART-HANDOFF.md, which is the single authoritative record (no extra tracking files, no docs-only PR per small update; refresh at milestones and before handoffs).
- Check the open list at the start of a session and after each merge, not by polling. Watch: failing or stale CI, conflicts, awaiting review, migration numbers colliding with newer main, no progress for days, PRs blocking dependent work.
- Aging triggers evaluation only: 24 h identify whether it needs action or legitimately waits; 48 h resolve avoidable blockers, stale CI and conflicts; 72 h focused lifecycle review: complete, safely defer with a documented prerequisite, or close as superseded. Never merge or close because of age; never close a PR with unique work or review evidence; do not re-review a deferred PR whose blocker is unchanged.
- New work: small, short-lived, independently reviewable PRs; merge reviewed inert slices promptly and keep activation separate; migrations follow real dependencies and expected merge order; do not renumber or merge main into a PR that cannot progress (renumber once, right before its review and merge).
- Security-sensitive PRs (238, 234) stay Draft until an independent security reviewer is available, then are prioritized before further migration-bearing PRs; no manufactured approval.
- When choosing the next task, weigh both release progress and which open PR gets costlier to integrate if delayed; every PR ends merged, deferred with a documented prerequisite, or closed as superseded.
