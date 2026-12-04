# SessionStart hook compatibility test (evidence, 2026-12-04)

Question: does a command hook for `SessionStart` in the project `.claude/settings.json` fire in this cloud environment, how much output is injected, how long does it take, and what happens when the hook fails or hangs? This records evidence only. NO hook is added to `.claude/settings.json` on `main` by this change; the test ran in a throw-away worktree (local scratch branch, never pushed).

Method: Claude Code 2.1.336, `claude -p "<prompt>" --model haiku --output-format stream-json --verbose --max-turns 1 < /dev/null`, cwd = the scratch worktree, settings `{"hooks":{"SessionStart":[{"hooks":[{"type":"command","command":"bash \"$CLAUDE_PROJECT_DIR/.claude/hooks/ctx.sh\""}]}]}}`. The hook printed `HASM-HOOK-MARKER-7431 ...` (plus filler and an end marker for size tests); the model was asked to quote the marker from its context. The stream contains `hook_started` / `hook_response` system events (hook name `SessionStart:startup`, `stdout`, `stderr`, `exit_code`, `outcome`).

## Results

| Test | Result |
|---|---|
| Hook fires | YES: `hook_started` and `hook_response` (`SessionStart:startup`), exit 0, outcome success; the model quoted the marker, so plain stdout IS injected into the context |
| Overhead | hook itself about 20 ms (started to response); total run 2.0-2.7 s with the hook against 2.1-2.4 s without (noise level); a hook sleeping 3 s adds about 3 s |
| Size: 100 B, 2 KB, 5 KB, 8 KB, 9.9 KB | injected inline in full (the model quoted the END marker at the very end); input tokens grow with the text (about 9.2k cache-creation tokens baseline, 19.0k with 9.9 KB of low-entropy filler) |
| Size: 10,042 B and 300,042 B | NOT injected inline: the output is persisted to a file under `~/.claude/projects/.../tool-results/hook-*-stdout.txt` and the model had to `Read` or `grep` it (in 1 turn it could not answer). Practical cap: keep hook output under 10,000 characters, ideally a few hundred |
| Hook exits 1 (stdout partial + stderr) | session NOT blocked, run succeeds; `exit_code 1, outcome error`; its stdout is NOT injected (model answered NONE) |
| Hook exits 2 | same as exit 1 for SessionStart: not blocked, not injected |
| Hook script missing | `exit_code 127, outcome error`, session continues, nothing injected |
| Hook hangs (`sleep 300`) with `"timeout": 5` | cancelled after about 5 s (`outcome cancelled`), session continues; total 9.2 s |
| Hook hangs with NO `timeout` | the session did NOT start within 100 s (killed by the outer `timeout 100`, exit 124): the default timeout is far too long |

## Conclusions

- It works in this environment (headless) and failure of the hook never blocked the session, but a failing hook silently injects nothing, so a hook must not be the only place a rule lives.
- If ever proposed: always set a short `"timeout"` (for example 10), keep output under about 2 KB (the hard inline limit is about 10,000 characters), make the script read-only, offline and deterministic, exit 0 on every handled error and print a one-line warning instead, and never print secrets. A hook that runs `git fetch` or `gh` needs its own timeouts.
- Safe to propose as a SMALL, timeout-bounded, read-only hook (for example printing the branch, the `hasm-query handoff` summary and the owner-open count). Not safe to propose without `timeout`.

## NOT VERIFIED

- Interactive (TUI) sessions, the workspace-trust dialog for project hooks, and the `resume`, `clear` and `compact` SessionStart sources: only `startup` in headless mode was tested.
- Whether a cloud session started by the platform (not by `claude -p`) loads project hooks identically.
- The JSON `hookSpecificOutput.additionalContext` form was not tested (plain stdout was).
- Real-world token cost with natural text (the filler was low-entropy and tokenizes differently).
