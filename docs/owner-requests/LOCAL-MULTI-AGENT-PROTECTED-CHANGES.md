# Owner request: Claude Local capacity of four concurrent agents (protected text; NOT applied)

Status: prepared patch only. Nothing in this branch edits `CLAUDE.md` or `docs/LOCAL-WORKER-ALLOCATION.md`. Apply only on the owner's EXACT approval of the hashes below.

- Base: origin/main `1ecefbaabbb1f54b8cfb86bb6c4c6c86b56180c1`, which already contains the owner-authorized Local PostgreSQL patch (PR #795, branch `claude/local-pg-runner`, head `fcc3cbb0`): the patch is built on top of that wording and applies with `git apply --check` on it. If `main` changes either file again, the patch is regenerated, never edited by hand.
- Patch: `docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.patch`, sha256 `7591d1a3102b9bd9258add9737e92bfb3ca7be1d1175c7ab2127426f3393287f`.
- Resulting `CLAUDE.md` sha256 `55b0e64eb4927777e3d4f0fd8a5f2790a224b048856b1c8c2cd00a3c9364dd17`; resulting `docs/LOCAL-WORKER-ALLOCATION.md` sha256 `3b06df8a7f51f7336d3e818c9d6df60767d3d76dd373c7896118fe65ead051ae`.
- Content: (1) one appended bullet in the "Claude Local permanent allocation" section of `CLAUDE.md`: up to four Local agents, refusal on overlap with active agents, legacy agents and section (l), Cloud-owned shared registration files in no package, one global heavy-build mutex, no budget/duration/turn caps, Cloud keeps allocation/review/merge; (2) ONE new item 8 appended to the policy list of the allocation document (no existing item is renumbered; the earlier duplicate "4" is gone).
- PostgreSQL, stated explicitly: the owner-approved procedure (fixed entry `scripts/test-pg/local-pg-test.sh`, strict TRX gate, Local writes and runs) is UNCHANGED. The only addition is that with several agents each run is also wrapped in the core's PostgreSQL mutex so that one runs at a time until a measured evaluation is accepted by the lead. No wording of #795 is weakened.
- No gate, security boundary or cap of Cloud is changed.
