# Owner request: Claude Local capacity of four concurrent agents (protected text; NOT applied)

Status: prepared patch only. Nothing in this branch edits `CLAUDE.md` or `docs/LOCAL-WORKER-ALLOCATION.md`. Apply only on the owner's EXACT approval of the hashes below.

- Base: origin/main `152851e2` (contains the owner-authorized Local PostgreSQL patch of PR #795); the patch applies with `git apply --check` on it and touches only `CLAUDE.md` and `docs/LOCAL-WORKER-ALLOCATION.md`. If `main` changes either file again, the patch is regenerated, never edited by hand.
- Patch: `docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.patch`, sha256 `76929247a6ada52d3deedb44674b6c04cdb8f2e19c58cacaa5ca83be69bc10bf`.
- Resulting `CLAUDE.md` sha256 `ff51b221ec9a8cefbde3fb228e44c588efc0d26df5924b53f3680d71aa1ec89e`; resulting `docs/LOCAL-WORKER-ALLOCATION.md` sha256 `6349995e22f27cf3844a70ae23de5bc445b6b745fbea8de3201226f2a3b90732`.
- Content: (1) one appended bullet in the "Claude Local permanent allocation" section of `CLAUDE.md`: up to four Local agents, refusal on overlap with active agents, legacy agents and section (l), Cloud-owned shared registration files in no package, one global heavy-build mutex, no budget/duration/turn caps, Cloud keeps allocation/review/merge; (2) ONE new item 8 appended to the policy list of the allocation document (no existing item is renumbered; the earlier duplicate "4" is gone).
- PostgreSQL, stated explicitly: the owner-approved procedure (fixed entry `scripts/test-pg/local-pg-test.sh`, strict TRX gate, Local writes and runs) is UNCHANGED. The patch states only the real concurrency behaviour: concurrent agents are serialized by that entry's own machine-wide lock and port-5433 refusal (`run-oneshot.sh`), so a second run is refused and retried, not queued. It claims no wrapper of the core. No wording of #795 is weakened.
- No gate, security boundary or cap of Cloud is changed.
