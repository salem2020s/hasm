# SessionStart hook compatibility test (evidence, 2026-12-04)

Question: does a command hook for `SessionStart` in the project `.claude/settings.json` fire in this cloud environment, how much output is injected, how long does it take, and what happens when the hook fails or hangs? This records evidence only. NO hook is added to `.claude/settings.json` on `main` by this change; the test ran in a throw-away worktree (local scratch branch, never pushed).

Method: Claude Code 2.1.336, `claude -p "<prompt>" --model haiku --output-format stream-json --verbose --max-turns 1 < /dev/null`, cwd = the scratch worktree, settings `{"hooks":{"SessionStart":[{"hooks":[{"type":"command","command":"bash \"$CLAUDE_PROJECT_DIR/.claude/hooks/ctx.sh\""}]}]}}`. The hook printed `HASM-HOOK-MARKER-7431 ...` (plus filler and an end marker for size tests); the model was asked to quote the marker from its context. The stream contains `hook_started` / `hook_response` system events (hook name `SessionStart:startup`, `stdout`, `stderr`, `exit_code`, `outcome`).

## Results

| Test | Result |
|---|---|
| Hook fires | YES: `hook_started` and `hook_response` (`SessionStart:startup`), exit 0, outcome success; the model quoted the marker; the input-token count (`cache_creation_input_tokens`) is the primary evidence of injection |
| Overhead | hook itself about 20 ms (started to response); total run 2.0-2.7 s with the hook against 2.1-2.4 s without (noise level); a hook sleeping 3 s adds about 3 s |
| Size: 100 B, 2 KB, 5 KB, 8 KB, 9.9 KB | injected inline in full: `cache_creation_input_tokens` 9,243 / 11,142 / 14,140 / 17,138 / 19,039 (grows with the text; low-entropy filler tokenizes at about 1 token per character). The model quoted the END marker in these runs, but a model answer is weak evidence (an independent re-run saw it answer NONE for injected 8 KB output in 2 of 3 runs): the token counts are the evidence |
| Size: 10,042 B, 60 KB and 300 KB | only a truncated preview is injected inline: tokens stay flat at 11,269 / 11,275 / 11,274 (about 2.2k above the 100 B run) for 10 KB, 60 KB and 300 KB. The full output is persisted to a file under `~/.claude/projects/.../tool-results/hook-*-stdout.txt` that the model must `Read` or `grep` (it did, in a second turn). Practical cap: keep hook output under 10,000 characters, ideally a few hundred |
| Hook exits 1 (stdout partial + stderr) | session NOT blocked, run succeeds; `exit_code 1, outcome error`; its stdout is NOT injected (model answered NONE; tokens equal the no-output baseline per the independent re-run) |
| Hook exits 2 | same as exit 1 for SessionStart: not blocked, not injected |
| Hook script missing | `exit_code 127, outcome error`, session continues, nothing injected |
| Hook hangs (`sleep 300`) with `"timeout": 5` | cancelled after about 5 s (`outcome cancelled`), session continues; total 9.2 s |
| Hook hangs with NO `timeout` | the session did NOT start within 100 s (killed by the outer `timeout 100`, exit 124): the default timeout is far too long |

## Conclusions

- Injection is judged by token deltas first and the model's answer second. It works in this environment (headless) and failure of the hook never blocked the session, but a failing hook silently injects nothing, so a hook must not be the only place a rule lives.
- If ever proposed: always set a short `"timeout"` (for example 10), keep output under about 2 KB (inline injection is complete up to about 10,000 characters; above that only a truncated preview of about 2.2k tokens is injected), make the script read-only, offline and deterministic, exit 0 on every handled error and print a one-line warning instead, and never print secrets. A hook that runs `git fetch` or `gh` needs its own timeouts.
- Safe to propose as a SMALL, timeout-bounded, read-only hook (for example printing the branch, the `hasm-query handoff` summary and the owner-open count). Not safe to propose without `timeout`.

## NOT VERIFIED

- Interactive (TUI) sessions, the workspace-trust dialog for project hooks, and the `resume`, `clear` and `compact` SessionStart sources: only `startup` in headless mode was tested.
- Whether a cloud session started by the platform (not by `claude -p`) loads project hooks identically.
- The JSON `hookSpecificOutput.additionalContext` form was not tested (plain stdout was).
- Real-world token cost with natural text (the filler was low-entropy and tokenizes differently).
