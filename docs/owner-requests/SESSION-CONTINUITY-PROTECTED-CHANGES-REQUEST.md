# Owner authorization request: session continuity policy text (protected files)

Status: REQUEST, NOT APPLIED. Authorize by quoting the exact hash below; any change to the patch changes the hash and needs a new authorization.

- Patch: `docs/owner-requests/SESSION-CONTINUITY-PROTECTED-CHANGES.patch`
- sha256: `62fa39505c989d8cadaacb1ed4b26f508e922599bdec3217bd868c769bc96ca3`
- Verified: `git apply --check` clean against `origin/main` 854c980d.
- Basis: owner directive 2026-12-14; analysis and evidence in `docs/SESSION-CONTINUITY.md`.

## Exactly what changes (text only; no code, workflow, gate or required-check change)
1. `CLAUDE.md`: ONE new section appended at the end, "Permanent session continuity policy" (7 bullets): mandatory `scripts/ops/pre-exit-audit.sh` before any voluntary end and ending only on `EXIT_ALLOWED`; waiting for CI, a completed batch or one owner-blocked task is not a valid reason to end while eligible work exists; up to five Cloud agents including the lead, currently capped by the owner-set cap, slot reassigned at once; CI awaited with `wait-ci.sh` under Monitor plus `subscribe_pr_activity`, never by ending the turn; genuine exits only (quota or platform, rotation drain, safety or owner constraint, owner instruction); every exit recorded in `docs/session-exits/<date>.md` with the complete handover. No existing sentence is edited or removed.
2. `docs/SESSION-ROTATION.md`: ONE new section appended, numbered **22** (sections 20 and 21 already exist on `main`, so the number 20 named in the directive is taken): the exit procedure, reason classes A to D, constraint rules, the CI-wait pattern, the exit record and the optional external routine pointer. No existing text is edited.

## Not changed
`.github/**`, `tools/verify/**`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, any gate, test count or merge rule. The audit and wait scripts are ordinary non-protected files in the same branch (`scripts/ops/`).

## Also needing an owner action (not part of the patch)
The optional second scheduled routine "HASM continuity watchdog" (prompt text in `docs/SESSION-CONTINUITY.md` section 4.4) is created by the owner in claude.ai if wanted; it costs API credit per run (default recommendation: disabled until needed, then 5 runs per day between 07:00 and 21:00 Vienna).
