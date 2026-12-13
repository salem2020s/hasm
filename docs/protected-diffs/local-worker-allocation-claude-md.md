# Protected change request: CLAUDE.md section "Claude Local permanent allocation" (owner directive 2026-12-13)

`CLAUDE.md` is a protected file: it changes only on the owner's explicit, recorded instruction covering exactly this text. Status: PREPARED, NOT APPLIED. The operating policy is already in force through `docs/LOCAL-WORKER-ALLOCATION.md` (not protected) and `docs/COORDINATION.md` section (l). The patch appends one section at the end of `CLAUDE.md` (append-only, no existing line changed); `local-worker-allocation-claude-md.patch` applies with `git apply`.

Text to append:

## Claude Local permanent allocation (owner directive 2026-12-13; adds to, never weakens, every rule above; operational text: `docs/LOCAL-WORKER-ALLOCATION.md`)
- Claude Local is a permanent development worker. Substantial roadmap phases are RESERVED for it first (register: `docs/COORDINATION.md` section (l)); Cloud and Codex take the remainder. Local implements reserved phases end to end (production code, tests, documentation, defect correction), decomposes them into its own internal task list and proceeds phase by phase without owner intervention; a blocked phase is documented and the next authorized phase starts. No application-level API budget cap and no arbitrary duration limit.
- Claude Cloud keeps exclusive project leadership: allocation, priorities, independent review (Opus for security, accounting and architecture), validation, approval and merging. Local never merges, approves, pushes or decides scope; its output is untrusted until reviewed and passes every mandatory gate.
- Local never touches protected files and gates, migrations and schema generators (it writes migration requests; Cloud drafts, reviews and obtains the owner's exact-hash authorization), owner-reserved decisions, accounting policy outside the approved SRS, decision register and accounting references, credentials, or the network; PostgreSQL tests are written by Local and registered and run by Cloud.
