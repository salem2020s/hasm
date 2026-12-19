# Owner request: protected edits for the one mandatory startup procedure (DRAFT, NOT APPLIED)
Date 2026-12-15. Audit: `docs/strategy/startup/STARTUP-AUDIT-2026-12-15.md`. Both patches are drafts for a protected change; applying them needs the owner's explicit instruction naming exactly these two files and hashes (CLAUDE.md "Never self-merged"). Nothing is applied by this request.

| Patch | Target (exact path) | SHA-256 of the patch file | `git apply --check` against the base file |
|---|---|---|---|
| `docs/owner-requests/STARTUP-CLAUDE-MD.patch.draft` | `CLAUDE.md` | see `sha256sum` below (recompute before authorizing) | OK at base a55697c8e |
| `docs/owner-requests/STARTUP-SESSION-ROTATION.patch.draft` | `docs/SESSION-ROTATION.md` | see below | OK at base a55697c8e |

SHA-256 (computed 2026-12-15):
- STARTUP-CLAUDE-MD.patch.draft: `0583818345620e723e38e32e99c86be89503eb44aecadcf4881c93e057e39130`
- STARTUP-SESSION-ROTATION.patch.draft: `2270c325393402f1679134069102ddba0f18173cb147b97b6b545b04dfc80f15`

## Rationale
Five generations of agent-count sections ("at most 3", "up to FOUR", "minimum of five", "strict maximum of five", "maximum of eight") each claim to supersede the previous; D-589 (C-2) already states the only current rule. The patch deletes the three superseded sections, rewrites the two superseded bullets to point to the current rule, carries the non-count guardrails (scheduling and cost, resources, never stop the whole session, no artificial work) into the current section, and adds one bullet pointing to the `hasm-session-resume` skill as the one mandatory startup checklist. SESSION-ROTATION: pointer from section 14 to the skill, corrected stale caps, and new section 22 recording session-cron facts (crons session-only, 30-day expiry, 30-minute Monitor cap, external scheduler disabled).

## Unchanged
Every gate, protected-file rule, review requirement, database-safety and PostgreSQL policy, merge policy, model rule, Local SDK and Codex provisions, the five-agent cap (restated, not changed), the 20:45/21:00 schedule bounds, the lock and heartbeat rules. No count is raised or lowered. Historical decision rows are untouched.

## Apply procedure (after authorization, by the lead)
`git apply --check` then `git apply` each patch on a branch from current `main`; run `node tools/verify/check-docs.js`; verify hashes match this request first; any context drift voids the hashes and requires regeneration.
