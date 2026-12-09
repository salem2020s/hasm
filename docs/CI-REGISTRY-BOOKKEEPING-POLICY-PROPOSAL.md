# Proposal: standing authorization for routine PostgreSQL test-registry bookkeeping (for the owner's SEPARATE approval)

Status: PROPOSAL, docs only. The owner decided on 2026-12-09 (register `OWNER-2026-12-09-REGISTRY-BOOKKEEPING-DIRECTION`, D-526) to approve the DIRECTION of a narrowly scoped standing authorization and asked for the exact enforceable policy and the necessary protected-file changes to be prepared for a separate approval. Until the owner approves THIS proposal and the protected changes are implemented and merged, the existing rules stay: each registry edit needs the owner's recorded instruction in the conversation, and the `ci-change-approved` label requirement for protected files is unchanged. Nothing in this file changes a gate.

## 1. What is authorized (once approved)
Routine bookkeeping in the PostgreSQL expected-count registry of `.github/workflows/backend.yml`, and nothing else:
1. add a registry line for a newly implemented PostgreSQL test class;
2. raise a verified per-class count when tests were added to an existing class;
3. recompute the registry header total (the title of the registry carrier step) to equal the sum of the registry.
Not covered: any other line of any workflow, shard filters or shard count, `pg-shard.js` usage, required checks, workflow triggers or permissions, runner or execution settings, test exclusions or skips, lowering or removing a count or class, renaming a class to hide a removal.

## 2. State today (verified in `tools/verify/ci-guard.js` and `tools/verify/pg-shard.js`, 2026-12-09)
- `ci-guard.js` rule 1 already refuses: a class removed from the registry, a lowered count, a decreased total, a repeated key, an unparseable registry; line 205 refuses a registry carrier title that differs from the registry sum.
- `pg-shard.js` (the `postgres-integration` aggregate and the whole-assembly discovery check) already fails the run when the discovered tests per class differ from the registry (`total executed N, registry M`), so a count that does not match actual discovery and execution cannot pass CI.
- `backend.yml` is NOT in the `PROTECTED` list of `ci-guard.js` (`.github/required-checks.json`, secret allow list, `verification.yml`, `merge-gate.yml`, CODEOWNERS, `tools/verify/**`, rulesets, `*-selfhosted.yml`), so changing it has never needed the `ci-change-approved` label. The block agents met on 2026-12-09 comes from the agent permission layer, not from the repository gate. A repository-level rule is therefore needed to make the bookkeeping edit auditable and bounded.

## 3. Proposed enforceable policy (protected-file changes: for the owner's approval)
A. New `ci-guard.js` rule R-REG ("backend.yml diff scope"): compute the diff of `.github/workflows/backend.yml` against the base; unless the owner approval flag (`CI_CHANGE_APPROVED=1`) is set, every changed hunk must lie inside the registry region, and every changed line must be (a) a registry entry line (`"ClassName": N,` pairs in the `EXPECTED = {...}` block), (b) a comment line inside that block, or (c) the registry carrier step `name:` line. Any other change in `backend.yml` without the flag is a finding. With the flag set the rule is skipped, so the label path is unchanged. The rule is additive: it relaxes nothing.
B. Additive-only semantics stay exactly as today: no removed class, no lowered count, no decreased total, no duplicate key, header equals sum (existing rules); new classes and raised counts are accepted only through (A).
C. Evidence rule (documentation plus a review-record checklist item, enforced by the independent reviewer): the PR description states the class, old and new count, the new header total, the script-computed sum (comments ignored) and that discovery in the hosted `pg-shard` run matches; the independent review confirms the same. A registry edit that is not accompanied by the matching tests in the same PR is refused by review.
D. Tests (`tools/verify/tests/`): mutation cases for R-REG: a registry-only diff passes; a hunk outside the registry fails; an edit of a shard filter, a trigger, a `needs:` or a required-check name fails; a flag-set run passes; lowered count and removed class still fail.
E. Documentation: one sentence in `CLAUDE.md` (Development efficiency section, "CI changes") and in `docs/CLAUDE-OPERATIONS-REFERENCE.md` stating the standing authorization and its exact limits, plus an agent-permission note in `.claude/` settings if the owner wants the permission layer to allow edits of that file under this rule (a harness setting, owner decision).

## 4. Protected files the implementation PR changes (each needs the owner's explicit instruction and the label)
`tools/verify/ci-guard.js`, `tools/verify/tests/*` (new cases), `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`. No workflow, required check, shard filter or manifest change. The PR is independently reviewed (Opus: security-gate change), exact-head CI green, and merges only under the owner's explicit approval of this proposal and the label.

## 5. Rollout and safety
1. Owner approves this proposal (separate message). 2. Implementation PR as above, with mutation tests. 3. After merge the standing authorization is effective for Claude-authored PRs; the independent reviewer checks section 3 C on every such PR. 4. Revocation: the owner can withdraw it at any time; the guard rule stays (it only narrows what a non-flagged PR may change).

## 6. Open points for the owner
- Whether the agent permission layer should additionally allow agents to edit `backend.yml` (harness setting) or whether the lead keeps applying registry edits itself under the guard rule.
- Whether codex/ChatGPT-authored PRs are included (recommended: yes, same rule, same review).
