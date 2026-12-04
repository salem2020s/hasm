---
name: hasm-next-task
description: Pick the next independent, unblocked HASM task and fill free agent slots. Use whenever an agent finishes, a PR opens, or capacity is free. Applies the owner rule to use idle slots on safe independent work without inventing tasks.
---
# Next task and agent capacity
Rules live in `CLAUDE.md` (agent limit, no idle waiting, owner-only decisions) and `docs/SESSION-ROTATION.md`. The current (possibly temporary) cap and its end are in the owner-decision register of `docs/INTEGRATION-STATUS.md` and in the conversation.

0. STANDING ALLOCATION (owner 2026-12-04, `docs/SESSION-ROTATION.md` section 13): one lead, TWO product implementation agents, ONE shared independent Opus reviewer, at most four in total including the lead. Enforce it PROACTIVELY, never on the owner's question. Run this procedure (one `ListAgents`, no polling) after EVERY agent completion, review completion, PR merge, dependency resolution and each heartbeat: an implementation agent that finished is given its next independent unblocked task IMMEDIATELY (use steps 2-4; start from the ranked candidate list of the last search and re-check what a merge unblocked, e.g. slices that waited on a just-merged PR); the reviewer may stay idle only when no review is pending; an implementation agent may stay idle only if no meaningful independent task exists, and then the blocker table is recorded in the session notes. Never create artificial work.
1. Count running agents (`ListAgents`) plus the lead against the current cap. Free slot => continue, otherwise do not start more.
2. Candidates in order: (a) mandatory independent reviews and fixes of open PRs; (b) accounting critical path of `docs/ROADMAP.md`; (c) Revision 4/5 tracker rows (`docs/QA/design-enhancement/revision-*-tracker/`); (d) docs/design work that is read-only.
3. Skip anything that needs an OPEN owner decision (grep the owner-decision register), touches protected files without authorization, or conflicts with an open PR (check changed files with `scripts/ops/classify-changes.sh <ref>` and `gh api pulls/N/files`).
4. If no safe task exists, record the blocking dependency in the session notes; never create artificial work.
5. Frontend briefs MUST include the UI preflight of `.claude/agents/hasm-implementer.md` ("UI preflight") so approved requirements are not rediscovered in review.
6. Brief agents with: goal, files to read, what is ruled out, `verify-owner --for finish` before pushing, commit footer, Draft PR via REST, report format. Models per CLAUDE.md: Sonnet for implementation and routine work; Opus selectively for critical accounting, security and architectural reviews (independent review of critical changes is never dropped).
