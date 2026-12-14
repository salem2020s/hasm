# Interactive launch of the Local worker console (defect fix, 2026-12-14)

## Defect
The launcher printed `[Accepted locally; queued: 1]` followed at once by `[Input closed; waiting for the pending work to finish]`; the owner could not type during execution and saw no HASM prompt.

## Root cause (confirmed by reading and by reproduction under a real pty)
The launcher injected the first task with `wsl.exe ... --exec bash -c 'echo <b64> | base64 -d | bash'` whose script was `(printf '%s\n' '<first message>'; cat) | python hasm_console_v07.py ...`. Two faults:
1. bash reads its SCRIPT from stdin (the `base64 -d` pipe). The inner `cat` inherits that stdin, which is already at EOF, so `cat` ends immediately: the console receives the first line, then EOF. The owner's terminal is never connected to the console.
2. Even with a working `cat`, the console's stdin would be a pipe: `_stdin_is_tty()` is false, so it uses `PipeTerminal` (no prompt, no line editing, no toolbar) and on EOF prints `Input closed` and stops reading (the protection added by PR #800 for genuine pipes).
Reproduced: `scripts/ops/local-sdk/tests/console/test_console_interactive_launch.py::test_old_pipe_launch_shape_reproduces_the_defect` runs the old shape under `pty.fork` and observes the message.

## Design
- `hasm_console_v07.py --supervised ... --initial-prompt-file <file>`: the console reads the file (opened without following a symlink, regular file, bounded read of at most 32 KiB, control sequences removed per line, newlines kept, fail closed) and queues it as the first prompt once the session is ready. The text is sent to the model as plain text: a line starting with `/` in the file is NOT executed as a console command (only typed input at the prompt is). stdin stays the owner's tty.
- The launchers (template and the LW-M13 standalone variant) remove any existing file or symlink at `~/hasm-local/kit/first-message-<package>.txt`, create it exclusively with the first message (before the console install and its hash check) and `exec` python directly: `wsl.exe -d HASM-Worker --cd <ws> --exec <py> <console> --supervised --workdir <ws> --autocontinue unlimited --initial-prompt-file <file>`, no pipe or redirection. Windows Terminal/conhost gives wsl.exe a pty when stdin/stdout are not redirected.
- Repeated identical tool lines (e.g. the same guard refusal three times) print once followed by `[previous line repeated N more times]`. Display only: every denial stays effective and is decided and audited by the guard as before.
- The launcher installs the console of the pinned worktree/ref into the kit (hash-checked) before launch, because an already prepared worker does not repeat the workspace step.
- Genuine pipes and a real tty EOF (Ctrl-D) behave as before (#800 protections unchanged; PROTECTED sets untouched).

## Recovery of a session (`--resume`)
The console saves the SDK session id (accepted and read back only in UUID form) to `<workdir>/.local-worker/SESSION_ID` after every result. `--resume` (launcher switch `-Resume`) starts a fresh console that continues that conversation (`ClaudeAgentOptions(resume=<id>)`; the conversation log lives in the distro's `~/.claude`, which must be intact). It works only AFTER the previous console has exited (closed terminal, crash). Attaching a second console to a RUNNING session is not feasible: the SDK client is a child process of the first console with no attach channel, and two writers on one session would corrupt it. A running console that merely lost its window cannot be re-attached; end it (it stops at its next turn boundary or via the key limit) and use `-Resume`. NOT VERIFIED with the real SDK (the tests use a fake SDK).

## What the owner can test and when
- Not while LW-M13 runs: launching (`-Launch`) calls `Verify-Isolation`, which does `wsl.exe --terminate HASM-Worker` and would kill the running worker. The launcher's `Assert-WorkerIdle` refuses first and terminates nothing, but do not try it.
- After the LW-M13 checkpoint (console exited): run the pinned launch line; expect the HASM prompt, the first message submitted, `/status` accepted while working.
- Anytime without a worker: none of this needs the worker distro; Linux evidence only (below). A safe Windows check that avoids the terminate step does not exist for the launcher itself.

## Evidence (Linux, fake SDK, real prompt_toolkit, real pty)
`scripts/ops/local-sdk/tests/console/test_console_interactive_launch.py` (needs `pip install prompt_toolkit`; the pty tests skip otherwise): initial prompt then typed `/status` and an extra prompt during work, `/queue`, SIGWINCH resize, unlimited auto-continue, idle period, Ctrl-D with pending work (no `Input closed`), Ctrl-D idle (clean exit 0), `/exit`, resume, genuine pipe unchanged. Not verified: Windows PowerShell execution, wsl.exe pty pass-through, the real Claude SDK.
