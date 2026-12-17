# Owner authorization request: session continuity policy text (protected files)

Status: REQUEST, NOT APPLIED. Authorize by quoting the exact hash below; any change to the patch changes the hash and needs a new authorization.

- Patch: `docs/owner-requests/SESSION-CONTINUITY-PROTECTED-CHANGES.patch`
- sha256: `e20ddd96aa185b299d82780360e74577bab113b462ea2d8561c43e9aa18c22ce`
- Verified: `git apply --check` clean against `origin/main` 854c980d (fetched before regeneration; main had not moved).
- Basis: owner directive 2026-12-14 and the owner correction of the same day; analysis in `docs/SESSION-CONTINUITY.md`.

## Exactly what changes (text only; no code, workflow, gate or required-check change)
1. `CLAUDE.md`: ONE new section appended at the end, "Permanent session continuity policy" (6 bullets), no existing sentence edited:
   - mandatory `scripts/ops/pre-exit-audit.sh` before any voluntary end, exit only on `EXIT_ALLOWED`;
   - waiting for CI, a completed batch or a single owner-blocked task is not a valid reason to end; ONE pending owner approval or authorization never permits ending while any unrelated eligible work exists, and owner-blocked items count as non-blocking for exit only when NO eligible independent work remains, then only with the recorded constraint class `owner`;
   - agents: at most FIVE Cloud agents in total INCLUDING the lead (the lead plus at most FOUR subagents), as in the standing operating instructions (C-2); the owner may temporarily lower the operating limit for cost reasons (recorded in `docs/INTEGRATION-STATUS.md`), the lead then uses the lower limit but the continuity rules apply identically; no stale "three subagents" and no unexplained "owner-set cap";
   - CI awaited with `wait-ci.sh` under Monitor plus `subscribe_pr_activity`, never by ending the turn; genuine exits only; every exit recorded in `docs/session-exits/<date>.md`.
2. `docs/SESSION-ROTATION.md`: ONE new section appended, numbered **22** (20 and 21 already exist): exit procedure, an explicit agent-limit item (same wording as above), reason classes A to D, constraint and owner-pending rules, CI-wait pattern, exit record, and the external routine marked DISABLED (owner decision 2026-12-14).

## Not changed
`.github/**`, `tools/verify/**`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, any other agent-count statement, any gate, test count or merge rule. The audit (now with `--owner-pending`, tests added: 14) and wait scripts are ordinary non-protected files.

## Optional routine
The "HASM continuity watchdog" routine is DISABLED by owner decision 2026-12-14: documented only as a design record; no recommendation to create or enable it.
