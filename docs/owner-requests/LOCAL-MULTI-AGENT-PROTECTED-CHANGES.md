# Owner request: Claude Local capacity of four concurrent agents (protected text; NOT applied)

Status: prepared patch only. Nothing in this branch edits `CLAUDE.md` or `docs/LOCAL-WORKER-ALLOCATION.md`. Apply only on the owner's EXACT approval of the hashes below.

- Base: origin/main `65bcf3e65f4e05f0dd6e728644b40e32f2e13f89` (the patch applies with `git apply --check` on it).
- Patch: `docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.patch`, sha256 `e47c098617a36a0661066455e9cae5ef2e90c73f036fe491d396f740401c7382`.
- Resulting `CLAUDE.md` sha256 `57c2d25777b337581c951efd3304a0bd93acae14dcf04f69a5ebaa10d57d6e34`; resulting `docs/LOCAL-WORKER-ALLOCATION.md` sha256 `ddd7cafa2cee81f0088b2f49a57895191db1ef047fe62fe86eb70c23b14e44ef`.
- Content: one appended bullet in the "Claude Local permanent allocation" section of `CLAUDE.md` (up to four Local agents, overlap refusal, serialized heavy builds and PostgreSQL until a measured evaluation, no budget/duration/turn caps, Cloud keeps allocation/review/merge) and one policy item in the allocation document. No gate, security boundary or cap of Cloud is changed.
- Recompute the hashes if `main` changed those two files since the base; the patch is then regenerated, never edited by hand.
