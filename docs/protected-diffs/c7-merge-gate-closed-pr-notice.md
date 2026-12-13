# C7 (redesign): merge-gate ends green with a notice when the live pull request state is closed or merged

Status: PREPARED, NOT APPLIED. Protected files (`tools/verify/**`): needs the recorded explicit owner instruction and the `ci-change-approved` label.
Patch: `docs/protected-diffs/c7-merge-gate-closed-pr-notice.patch`, sha256 `1bb796062f5bcfa5b0a53fb24e2602fcb1c25690e44f957585b33416a8271330`; `git apply --check` against origin/main cb05e469: OK. Files: `tools/verify/verify-head.js`, `tools/verify/tests/verify-head.test.js`. The workflow, `ci-guard.js` and `docs/CI-GATE-HARDENING.md` are NOT changed (the gate job stays unconditional with no `if`; the guard's "no condition" rule is untouched; no doc statement becomes false).

## Rejected design (kept as a short note)
Job-level `if: github.event.pull_request.state == 'open'` plus a ci-guard allowance was rejected by the independent review (473d8489): High, the exact-string allowance lets a YAML continuation line (`&& false`) disable the gate while guard and test still pass; Medium, the event payload can be stale (close, label, reopen race, skipped run cancels the real one via the concurrency group). The old patch files were removed.

## Change
New exported `gateLiveState(prObj)` in verify-head.js, used ONLY in merge-gate mode (`--require-trusted-checkout`, the flag the workflow already passes), on the pull request object that the existing code already reads live with `gh api repos/<repo>/pulls/<n>` at run time (never the event payload):
- state exactly `"closed"` (merged is closed with merged=true): print `NOTICE: pull request is closed|merged ...` and exit 0.
- state exactly `"open"`: nothing changes, the same trusted-checkout check and the same full gate follow (byte-for-byte the previous behaviour for open PRs, a reopened PR reads open and is verified in full).
- any other, missing or non-string state, a non-object: failure (exit 1, "expected open or closed (fail closed)"). An API error stays the existing failure ("could not verify the checkout of the verification tool", exit 1).
Without `--require-trusted-checkout` (agent/manual use of verify-head, `--input`, `--main-push`) nothing changes: a closed PR is still refused with "is closed, not open", so the merge command checks of the lead cannot be satisfied by a closed PR.

## Analysis
- Open PR: identical code path after the new classification; `verify-head` evaluate/collect untouched.
- No skipped status exists: the job runs and is green or red (the old "skipped counts as passing" concern and the guard rule are untouched).
- Closed/merged: a green merge-gate on a closed PR is irrelevant to merging. If it is reopened, the `reopened` event runs a new gate whose live read says open and verifies fully; a stale run that reads closed at its own run time cannot turn an open PR green because the state is read live at that moment, so the stale-payload race of the rejected design does not exist. Residual (NOT VERIFIED): a run that read closed just before a reopen leaves a green run of the same name on the head next to the new pending run; how a ruleset resolves two same-named runs, and the concurrency order (cancel-in-progress cancels the older run; a cancelled required run blocks), is unverified, and the window is a few seconds for a writer.
- Trust: closed PR exits 0 before the trusted-checkout check; nothing is verified or trusted in that case, so there is no trust decision to bypass.
- GitHub API returns `state` open or closed only; `merged` is only used for the message.

## Shared head SHA (verifier finding, Medium, fixed)
A NOTICE exit 0 attaches to the head SHA, and a closed PR A and an open PR B can share a head. Before the notice, \`sharedHeadProblem\` reads \`repos/<repo>/commits/<head>/pulls\` (all pages, same gh helper): ANY open PR with this head (REGARDLESS of its base), any listed state other than exactly \`open\` or \`closed\` (OPEN, draft, merged, null, missing), a failed read, a malformed or non-array listing, or an entry lacking state/base/head.sha => exit 1 (fail closed, no notice). Closed A alone (or only closed/other-head/other-base siblings) => notice, exit 0.

## Hardening round (owner-approved; Low dispositions)
- Any base: an open PR with this head blocks the notice whatever base it targets (the same-base condition is dropped).
- States: only exactly \`open\` and \`closed\` are readable; every other state value or an entry lacking base/head fields (fork-like) => exit 1.
- API failures: list read error, rate-limit object, malformed or truncated JSON, non-array, malformed page => exit 1 (tested). PR object read error => exit 1 (existing path).
- Concurrent state changes (tested with a stateful fake gh): PR object closed but the listing shows an open PR => exit 1; PR object open at read => the listing is never consulted and the full unchanged verification path runs; open at the first read and closed at the second => never a green and never a notice (the later collect read refuses a closed PR; the unit test "a pull request that is not open is refused" covers that evaluation). A flip after the listing remains the reopen-lag Low below.
- Tests: 238 tests, 237 pass, 0 fail, 1 pre-existing skip; verify-head.test.js alone 48 pass.
- Note: a fake gh cannot reproduce hosted pagination limits; the truncated-pagination case is covered as truncated or malformed JSON only (NOT VERIFIED on hosted).

## Limits of the notice
- A NOTICE is NO evidence that the gate ran from a trusted checkout: it exits before the trusted-checkout comparison, by design (nothing is verified). It must never be read as a verification result.
- Residual Low (reopen lag): a run that read closed just before a reopen leaves a green run on the head next to the new pending run of the reopened event; the sibling check above does not help if the reopen lands after the listing. Ruleset resolution of the two runs is NOT VERIFIED.

## Tests (verify-head.test.js, +3 tests; nothing removed)
`node --test tools/verify/tests/*.test.js`: 238 tests, 237 pass, 0 fail, 1 skipped (the same pre-existing intentional skip); verify-head.test.js alone: 48 pass.
- sharedHeadProblem unit mutants (open sibling with the same head blocks; closed/other-head/other-base siblings do not; null, non-array, malformed entries, incomplete listing all fail closed)
- gateLiveState unit incl. mutations: exact state matching (CLOSED, "closed ", merged, all, null, boolean, array, missing, non-object all fail).
- CLI with a fake `gh` on PATH: closed and merged (alone on the head) exit 0 with NOTICE; closed A plus open B on the same head exit 1; listing API error or malformed JSON exit 1; open reaches the unchanged trusted-checkout refusal (exit 1, no NOTICE); unknown/null/missing state exit 1; API error exit 1 without NOTICE; without the gate flag a closed PR never exits 0 with a notice.
- `CI_CHANGE_APPROVED=1 ci-guard.js --base origin/main`: no weakening found (without the flag it lists the two protected files, as designed).

## NOT VERIFIED
- Behaviour on hosted GitHub Actions with the real `gh` (closed PR late label, merged PR); to be observed after the protected PR merges: label a merged PR, expect green with the notice.
- Ruleset evaluation of two same-named runs in the close/label/reopen race (see above).
- That the live ruleset requires `merge-gate` (proposed ruleset only; application is a separate owner step).
- Independent review of this redesign (the earlier review applied to the rejected design).
