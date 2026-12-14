# Local SDK console: hasm_console_v07.py is a minimal modification of the owner's hasm_console_v06.py

Status: the owner's `hasm_console_v06.py` (Windows-local, preliminary validation completed by the owner) is the baseline and stays **untouched**. `scripts/ops/local-sdk/console/hasm_console_v07.py` is a copy with the **minimum** changes needed to make `--worker` the integration point of the Local SDK. There is no compat loader and no runtime import of v06: the baseline file `scripts/ops/local-sdk/console/baseline/hasm_console_v06.py` is a **test fixture only** (used to prove that v07 only differs in the documented hunks). The installer copies the owner's v06 to `hasm_console_v06.py.bak-<time>` (never modifies or deletes it) and installs v07 next to it; both run side by side.

**Diff size against v06** (`diff -u`): v06 220 lines, v07 438 lines; 243 lines added (about 150 of them are one block of helper functions placed before `pilot`), 25 lines removed or replaced; everything else is byte-identical (all v06 functions, slash commands `/status /cost /queue /clear /interrupt /exit`, the toolbar, the queue of at most 10, the interrupt semantics, the cost display and `--budget` stay as they were). `tests/console/test_console_v07.py::Static` enforces this (removed lines <= 40, added <= 260, more than 80 % of the v06 lines kept, the key v06 lines still present).

## What changed and why

| # | Change | Reason |
|---|---|---|
| 1 | `VERSION = '0.7-worker'`, docstring | identifies the build; documents that worker mode fails closed |
| 2 | `--worker` is no longer a hard refusal. It needs `--slot 1|2` and `--reservation <file>`; `--slot`/`--reservation` are refused without `--worker`; `--budget` is also accepted with `--worker` (still optional, finite and positive) | the integration point; two agents = two console windows (`--slot 1` and `--slot 2`), each registered with the broker, which enforces `maximum_local_agents` |
| 3 | `worker_setup()` (new, before `pilot`): calls `local-sdk-task` with argv lists and JSON in/out and **fails closed** (RuntimeError, exit 1, no SDK client is ever created) unless the broker reports `local_workers_enabled=true`, the reservation validates, belongs to this slot, is claimed (`IN_PROGRESS`, claimed here if still `RESERVED`) and the broker admitted the slot (a WSL-side `local-sdk-task session` process registers PID + start time and deregisters when the console closes its stdin) | owner requirement: no worker without activation, a validated claimed reservation and admission |
| 4 | In `pilot`: `cwd` = the reservation worktree; `tools`/`allowed_tools` = the worker allow-list **`Read Glob Grep Write Edit` only (no Bash, no git, no WebFetch, no MCP)**; `max_turns` 60 instead of 4; the system prompt carries the brief and the fencing trailer information | the worker runs the SAME v06 streaming loop |
| 5 | PreToolUse hook: v06's deny-all hook is replaced **only in worker mode** by `worker_guard`: Read/Glob/Grep must stay inside the worktree (never `.git` or its Windows aliases `.git.`, `.git::$DATA`, `GIT~1`; no `..`, no `~`, no UNC or drive path; Glob/Grep patterns must be relative and free of brace, character-class and extglob syntax; the same alias rules apply to every path input), Write/Edit must pass the verifier path check (`local-sdk-task path-check` against the broker's ROOT-HELD copy of the reservation: allowed_files, forbidden, built-in protected paths, traversal, Windows aliases), every other tool, shell and git included, is denied. The decision runs in a worker thread bounded by `HOOK_BUDGET_S` (8 s, below the SDK hook timeout of 10 s) so the verifier call never blocks the event loop, and ANY failure or timeout DENIES (fail closed). The SDK restrictions are application guards, not an OS sandbox | review NEW-H1: arbitrary git options (`--output`, `-F`, `--no-index`, repo-config execution) let a worker reach the owner's Windows account (= WSL root); a worker therefore gets no command line at all Glob/Grep patterns whose wildcard components can MATCH `.git` (`.gi*`, `.g?t`, `.*`, `**/*`) are denied (a static check equivalent to path-checking every possible result; a bare `*`/`**` that only lists names stays allowed). |
| 6 | Automatic checkpoint every `CHECKPOINT_MINUTES` = 25 (verifier limit 30) and a final checkpoint on exit: the console first calls `local-sdk-task commit` (stages ONLY verifier-allowed paths, fixed argv, neutralised git config/env after a repo-config allow-list check, message and fencing trailer built by the broker), then `local-sdk-task checkpoint` (verifier diff and fence checks, pushes ONLY the reservation branch, records the cumulative SDK cost in the checkpoint facts); the `[LOCAL-SYNC]` text goes to `C:\HASM\AgentSDK\sync\` for the owner to post | owner requirement; cost is only reported, there is no cap |
| 7 | Deregistration: `close_worker_session` runs on exit, on interrupt and immediately on a fault (idempotent) | frees the broker slot; running tests are never killed |
| 8 | New slash commands `/pause` and `/resume` (worker mode only): hold or release the queued prompts of this slot and call the broker `pause`/`resume` (stop/resume admitting). The running turn finishes. `/status` additionally prints slot, reservation id, pause flag and the broker status JSON; the toolbar shows a segment `Slot N <reservation> RUNNING or PAUSED ckpt=<time>` | monitoring; the owner can also run `Status-HasmLocalSdk.ps1` |
| 8b | New `/pg <shard>` (worker mode only): runs one PostgreSQL shard through the broker (`local-sdk-task pg-run`, the root-side drain executes the boundary) | the worker has no shell, so tests are requested by the console |
| 9 | `--check` keeps every field and adds only `kit_policy_present` and `broker_cli_present` | parity (tested against the v06 output) |

## Supervised mode: fixed PostgreSQL entry (owner decision 2026-12-13)
`PG_WRAPPER`, `pg_wrapper_args_error`, a `bash` rule in `_cmd_rule` (only `bash scripts/test-pg/local-pg-test.sh` with `--list` or `--class`/`--expect`/`--workers`/`--no-build`), the implemented `pg-test` kind in `approved_argv`, and a 1800 s Bash timeout for that one command in `supervised_guard_async`. No other `bash` form is allowed; see `docs/LOCAL-PG-RUNNER-DESIGN.md`. The unified diff below is the v06 to v07 worker change and is not regenerated for the supervised additions (they are covered by `scripts/ops/local-sdk/tests/console/test_console_v07.py`).

## Not changed (parity with v06)
`--check` mode and its fields, `--pilot`, the prompt (green idle, yellow busy, red fault), the toolbar refresh, the queue limit, `/status /cost /queue /clear /interrupt /exit` semantics, exit refusal while busy or queued, Ctrl-C cancels input only, EOF handling, the session-id consistency check, fault handling, `[RESULT n | subtype | error=... | reported cost=...]`, optional explicit `--budget`, no session resume, and the **absence of any lead-lock access**: `tests/console/test_console_v07.py::Static::test_no_lock_state_access_in_v07` greps v07 for session-lock / lead-lock state access (the v06 wording "no lead-lock access" is retained as text only).

## NOT VERIFIED
v06 behaviour parity on the owner's Windows terminal (prompt_toolkit rendering, `wsl.exe` interop, Windows path to `\\wsl.localhost\<distro>\...` worktree mapping for the SDK `cwd`, the real Claude Agent SDK and API) is verified only by the fake-SDK tests and the diff against the baseline fixture. The owner confirms it on the machine with `Test-HasmLocalSdkWindows.ps1` and a first supervised session.

## Unified diff (v06 -> v07)
```diff
--- scripts/ops/local-sdk/console/baseline/hasm_console_v06.py	2026-12-12 22:43:06.716490612 +0000
+++ scripts/ops/local-sdk/console/hasm_console_v07.py	2026-12-13 01:08:13.138195918 +0000
@@ -1,9 +1,8 @@
-"""HASM Console v0.6-preflight: no fixed application budget, no lead-lock access.
+"""HASM Console v0.7-worker: v0.6 plus the delegated-worker integration (minimal change).
 
-This is a preparation build, not an activated delegated worker. It supports a
-local dependency check and the tool-free streaming pilot inherited from v0.5.1.
-Worker mode fails closed until an approved, verifiable delegation contract is
-implemented. No GitHub writes, repository tools, root commands or session resume.
+Same as v0.6 (--check, --pilot, no fixed application budget, no lead-lock access); additionally --worker --slot N
+runs the same streaming session loop as a delegated worker of the Local SDK broker. Worker mode fails closed unless the broker reports
+local_workers_enabled=true, a validated claimed reservation exists and the broker admitted this slot. No GitHub writes, root commands or session resume.
 The SDK tool restrictions are application guards, not an OS security sandbox.
 """
 import argparse
@@ -12,14 +11,20 @@
 import json
 import math
 import os
+import fnmatch
+import re
+import shutil
+import subprocess
 import sys
 import time
 from collections import deque
 from pathlib import Path
 
-VERSION = '0.6-preflight'
+VERSION = '0.7-worker'
 ROOT = Path(r'C:\HASM\AgentSDK')
 PROFILE = ROOT / 'HASM-LOCAL-DEVELOPMENT-PROFILE.md'
+POLICY = ROOT / 'hasm_resource_policy.json'
+CHECKPOINT_MINUTES = 25   # worker mode: automatic checkpoint interval (the verifier requires <= 30)
 
 
 def parse_args(argv=None):
@@ -27,13 +32,19 @@
     modes = p.add_mutually_exclusive_group(required=True)
     modes.add_argument('--check', action='store_true', help='Offline dependency/profile check; no API call')
     modes.add_argument('--pilot', action='store_true', help='Explicit isolated, tool-free streaming pilot')
-    modes.add_argument('--worker', action='store_true', help='Not activated; always refuses in this build')
+    modes.add_argument('--worker', action='store_true', help='Delegated worker of the Local SDK broker (needs --slot and --reservation; fails closed)')
     p.add_argument('--budget', type=float, default=None, help='Optional explicit SDK cap in USD; omitted by default')
+    p.add_argument('--slot', type=int, choices=(1, 2), default=None, help='Worker slot (1 or 2); one console window per agent')
+    p.add_argument('--reservation', default=None, help='Worker mode: reservation JSON file staged by local-sdk-task fetch')
     a = p.parse_args(argv)
+    if a.worker and (a.slot is None or not a.reservation):
+        p.error('--worker requires --slot (1 or 2) and --reservation <file>')
+    if not a.worker and (a.slot is not None or a.reservation):
+        p.error('--slot and --reservation apply only to --worker')
     if a.budget is not None and (not math.isfinite(a.budget) or a.budget <= 0):
         p.error('--budget must be finite and positive')
-    if a.budget is not None and not a.pilot:
-        p.error('--budget applies only to --pilot in this build')
+    if a.budget is not None and not (a.pilot or a.worker):
+        p.error('--budget applies only to --pilot or --worker')
     return a
 
 
@@ -58,6 +69,8 @@
         'delegated_worker_enabled': False,
         'lead_lock_access': False,
         'api_request_sent': False,
+        'kit_policy_present': POLICY.is_file(),
+        'broker_cli_present': bool(os.environ.get('HASM_SDK_TASK_CMD') or shutil.which('wsl.exe') or shutil.which('wsl')),
     }
     print(json.dumps(result, indent=2))
     # The key is not needed for this offline check.
@@ -74,6 +87,176 @@
             'permissionDecision': 'deny', 'permissionDecisionReason': 'All tools denied in v0.6 preparation pilot'}}
 
 
+# ---- v0.7: delegated-worker integration (all state lives in the broker; this console only calls the reviewed CLI with argv lists, JSON in/out, fail closed) ----
+# Review NEW-H1: a worker has NO shell and NO git. It can only read inside the worktree and edit files that pass the verifier path check; commits, pushes and PostgreSQL runs
+# are made by this console through the broker commands (local-sdk-task commit/checkpoint/pg-run), never by worker-controlled command lines.
+WORKER_TOOLS = ['Read', 'Glob', 'Grep', 'Write', 'Edit']
+READ_TOOLS, WRITE_TOOLS = ('Read', 'Glob', 'Grep'), ('Write', 'Edit')
+
+
+def sdk_cmd(tool):
+    # argv prefix of the WSL-side CLI; HASM_SDK_TASK_CMD (a JSON list) overrides it (tests)
+    env = os.environ.get('HASM_SDK_TASK_CMD')
+    if env: return json.loads(env)
+    distro = 'Ubuntu-24.04'
+    try: distro = json.loads(POLICY.read_text(encoding='utf-8-sig'))['wsl_distribution']
+    except Exception: pass
+    return ['wsl.exe', '-d', distro, '--exec', '/usr/bin/env', 'node', '/opt/hasm-sdk/current/scripts/ops/local-sdk/task/local-sdk-task.js']
+
+
+def sdk_call(*args, timeout=120):
+    env = {k: v for k, v in os.environ.items() if k != 'ANTHROPIC_API_KEY'}   # the key is never handed to a helper process
+    r = subprocess.run(sdk_cmd('task') + list(args), capture_output=True, text=True, timeout=timeout, shell=False, env=env)
+    lines = r.stdout.strip().splitlines()
+    try: data = json.loads(lines[-1])
+    except (ValueError, IndexError): raise RuntimeError(f'local-sdk-task {args[0] if args else ""}: no JSON answer (exit {r.returncode})')
+    return r.returncode, data
+
+
+def console_path(wsl_path):
+    if sys.platform != 'win32': return wsl_path
+    distro = 'Ubuntu-24.04'
+    try: distro = json.loads(POLICY.read_text(encoding='utf-8-sig'))['wsl_distribution']
+    except Exception: pass
+    return '\\\\wsl.localhost\\' + distro + wsl_path.replace('/', '\\')
+
+
+def worker_setup(args):
+    """Fails closed (RuntimeError) unless: workers enabled in the broker, reservation valid and claimed (IN_PROGRESS) for this slot, slot admitted (registered)."""
+    import base64
+    agent = f'local-sdk-{args.slot}'
+    text = Path(args.reservation).read_text(encoding='utf-8')
+    rsv = json.loads(text)
+    b64 = base64.b64encode(text.encode('utf-8')).decode('ascii')
+    rc, st = sdk_call('status')
+    if rc != 0 or not st.get('ok') or st['status'].get('workers_enabled') is not True:
+        raise RuntimeError('REFUSED: the broker does not report local_workers_enabled=true (activate the SDK first)')
+    rc, v = sdk_call('validate', '--reservation-b64', b64)
+    if rc != 0 or not v.get('ok'): raise RuntimeError(f'REFUSED: reservation invalid: {v.get("reasons")}')
+    if rsv.get('worker_id') != agent: raise RuntimeError(f'REFUSED: the reservation belongs to {rsv.get("worker_id")}, not to slot {args.slot}')
+    live = st['status']['reservations'].get(rsv['reservation_id'])
+    if not live: raise RuntimeError('REFUSED: the broker does not know this reservation (the owner/lead must reserve it first)')
+    if live['status'] == 'RESERVED':
+        rc, c = sdk_call('claim', '--reservation-id', rsv['reservation_id'])
+        if rc != 0 or not c.get('ok'): raise RuntimeError(f'REFUSED: claim failed: {c}')
+    elif live['status'] != 'IN_PROGRESS': raise RuntimeError(f'REFUSED: reservation status is {live["status"]}')
+    proc = subprocess.Popen(sdk_cmd('task') + ['session', '--agent', agent], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, shell=False,
+                            env={k: v for k, v in os.environ.items() if k != 'ANTHROPIC_API_KEY'})
+    first = proc.stdout.readline()
+    try: reg = json.loads(first)
+    except ValueError: reg = {}
+    if not reg.get('ok'):
+        proc.kill(); raise RuntimeError(f'REFUSED: broker admission failed: {reg.get("reply") or first.strip()}')
+    rc, b = sdk_call('brief', '--reservation-b64', b64, '--out', f'/tmp/hasm-brief-{agent}.md')
+    if rc != 0 or not b.get('ok'): proc.kill(); raise RuntimeError(f'REFUSED: no brief: {b}')
+    return {'agent': agent, 'rid': rsv['reservation_id'], 'rsv': rsv, 'b64': b64, 'file': args.reservation, 'cwd': console_path(rsv['worktree']), 'brief': b['text'],
+            'trailer': b['trailer'], 'session': proc, 'closed': False}
+
+
+def close_worker_session(w):
+    # idempotent: closing the session's stdin makes it deregister from the broker (also after a fault or an interrupt); running tests are never touched
+    if w['closed']: return
+    w['closed'] = True
+    try: w['session'].stdin.close(); w['session'].wait(timeout=30)
+    except Exception: w['session'].kill()
+
+
+HOOK_BUDGET_S = 8      # the decision (including the verifier call) must finish below the SDK hook timeout (10 s); on expiry the tool call is DENIED
+
+
+def _bad_component(c):
+    # Windows aliases of a protected name: trailing dots/spaces (".git."), alternate data streams (".git::$DATA"), 8.3 short names ("GIT~1"), case ("GIT"), wildcards
+    base = c.rstrip('. ')
+    return base.lower() == '.git' or c != c.rstrip('. ') or ':' in c or re.search(r'~\d', c) is not None or re.search(r'[*?<>|"]', c) is not None or base == '' and c != ''
+
+
+def worker_decision(w, data):
+    """PreToolUse policy. Returns (allowed, reason); any exception means DENY. Reads stay inside the worktree; writes must pass the verifier path check (allowed_files, forbidden, built-ins)."""
+    try:
+        return _worker_decision(w, data)
+    except Exception as exc:   # fail closed: a failing/slow verifier call, an unexpected input shape
+        return False, f'decision failed closed ({type(exc).__name__})'
+
+
+def _worker_decision(w, data):
+    tool, inp = data.get('tool_name'), data.get('tool_input') or {}
+    cwd = os.path.normpath(w['cwd'])
+    def inside(p):
+        p = str(p)
+        if '\\' in p and sys.platform != 'win32': return None             # backslash paths (UNC, drive, Windows aliases) are not valid worktree paths here
+        if p.startswith('~'): return None                                  # home expansion; UNC/drive/other-root paths fail the containment test below
+        if re.match(r'^[A-Za-z]:', p) and sys.platform != 'win32': return None
+        a = os.path.normpath(os.path.join(cwd, p))
+        if not (a == cwd or a.startswith(cwd + os.sep)): return None
+        rel = os.path.relpath(a, cwd).replace(os.sep, '/')
+        if rel != '.' and any(_bad_component(c) for c in rel.split('/')): return None
+        return rel
+    def safe_pattern(v):
+        # Glob/Grep glob: relative, no brace/char-class/extglob expansion, no traversal, no home, no drive, no stream
+        v = str(v)
+        if re.search(r'[{}\[\]()!]', v) or '\\' in v or v.startswith('~') or ':' in v or v.startswith('/'): return False
+        comps = v.split('/')
+        if any(c == '..' or _bad_component(c.replace('*', 'x')) for c in comps): return False
+        # a wildcard component that can MATCH the protected name '.git' (".gi*", ".g?t", ".*") would enumerate it: refused, except a bare '*' / '**' (which only lists its name);
+        # '**' followed by any component that can match '.git' ("**/*") would walk into it: refused. Equivalent to path-checking every possible result of the expansion.
+        recursive = False
+        for c in comps:
+            if c == '**': recursive = True; continue
+            if re.search(r'[*?]', c) and fnmatch.fnmatchcase('.git', c.lower()):
+                if c != '*' or recursive: return False
+        return True
+    if tool in READ_TOOLS:
+        for key in ('file_path', 'path'):
+            v = inp.get(key)
+            if v is not None and inside(v) is None: return False, f'{key} is outside the reservation worktree'
+        pat = inp.get('pattern') if tool == 'Glob' else inp.get('glob')
+        if pat is not None and not safe_pattern(pat): return False, 'pattern is not allowed (absolute, brace/class/extglob, traversal, home, drive or stream)'
+        return True, ''
+    if tool in WRITE_TOOLS:
+        p = inp.get('file_path')
+        rel = inside(p) if p else None
+        if rel is None or rel == '.': return False, 'path outside the reservation worktree'
+        rc, d = sdk_call('path-check', '--reservation-b64', w['b64'], '--path', rel, timeout=HOOK_BUDGET_S - 1)
+        return (True, '') if rc == 0 and d.get('allowed') else (False, f'verifier path check refused {rel}: {[r.get("code") for r in d.get("reasons", [])]}')
+    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'
+
+
+def worker_guard(w, data):
+    ok, why = worker_decision(w, data)
+    if ok: return {}
+    return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': why}}
+
+
+async def worker_guard_async(w, data):
+    # never blocks the event loop and never waits longer than HOOK_BUDGET_S; a timeout DENIES (fail closed)
+    loop = asyncio.get_running_loop()
+    try: return await asyncio.wait_for(loop.run_in_executor(None, worker_guard, w, data), timeout=HOOK_BUDGET_S)
+    except Exception: return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': 'the policy decision timed out (fail closed)'}}
+
+
+def worker_system_prompt(w):
+    return ('Delegated worker of the HASM Local SDK. Tool restrictions are application guards, not a sandbox. Work only inside the reservation worktree. You have no shell and no git: edit files only; '
+            'the console commits your allowed changes with this trailer, built by the broker: ' + w['trailer'] + '\n\n' + w['brief'])
+
+
+def usage_tokens(msg):
+    u = getattr(msg, 'usage', None)
+    if isinstance(u, dict): return int(u.get('input_tokens', 0) or 0) + int(u.get('output_tokens', 0) or 0)
+    return 0
+
+
+def worker_checkpoint(w, tokens, cost, final=False):
+    # verifier check-diff + fence check, push of the reservation branch only, broker checkpoint with cumulative cost facts; the [LOCAL-SYNC] text is written to a file for the owner
+    rc0, c0 = sdk_call('commit', '--reservation-b64', w['b64'], '--message', 'final' if final else 'checkpoint')   # the broker stages ONLY verifier-allowed paths and adds the fencing trailer
+    if rc0 != 0 and c0.get('refused'): return False, {'ok': False, 'error': f'commit refused: {c0.get("refused")}', 'sync_text': ''}
+    rc, d = sdk_call('checkpoint', '--reservation-b64', w['b64'], '--push', '--cost-tokens', str(int(tokens)), '--cost-usd', str(float(cost or 0)), '--tests', 'final checkpoint' if final else 'periodic checkpoint')
+    try:
+        out = ROOT / 'sync'; out.mkdir(parents=True, exist_ok=True)
+        (out / f'{w["rid"]}-{int(time.time())}.txt').write_text(d.get('sync_text', ''), encoding='utf-8')
+    except OSError: pass
+    return rc == 0 and d.get('ok'), d
+
+
 async def pilot(args):
     from prompt_toolkit import PromptSession
     from prompt_toolkit.patch_stdout import patch_stdout
@@ -81,15 +264,16 @@
                                   AssistantMessage, TextBlock, ToolUseBlock, ResultMessage)
     if not os.environ.get('ANTHROPIC_API_KEY'):
         raise RuntimeError('ANTHROPIC_API_KEY missing')
-    cwd = ROOT / 'streaming-pilot-v06'
-    cwd.mkdir(parents=True, exist_ok=True)
+    wctx = worker_setup(args) if args.worker else None   # fails closed; registers this slot with the broker
+    cwd = ROOT / 'streaming-pilot-v06' if wctx is None else Path(wctx['cwd'])
+    if wctx is None: cwd.mkdir(parents=True, exist_ok=True)
     async def guard(data, tool_use_id, context):
-        return deny_tool(data, tool_use_id, context)
+        return deny_tool(data, tool_use_id, context) if wctx is None else await worker_guard_async(wctx, data)
     options = ClaudeAgentOptions(
-        model='sonnet', cwd=str(cwd), tools=[], allowed_tools=[], setting_sources=[],
-        permission_mode='default', max_turns=4,
+        model='sonnet', cwd=str(cwd), tools=[] if wctx is None else WORKER_TOOLS, allowed_tools=[] if wctx is None else WORKER_TOOLS, setting_sources=[],
+        permission_mode='default', max_turns=4 if wctx is None else 60,
         hooks={'PreToolUse': [HookMatcher(hooks=[guard], timeout=10)]},
-        system_prompt='Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.',
+        system_prompt='Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.' if wctx is None else worker_system_prompt(wctx),
         **budget_kwargs(args.budget))
     pending = deque()
     wake, closing, fault = asyncio.Event(), asyncio.Event(), asyncio.Event()
@@ -97,6 +281,7 @@
     busy = interrupting = False
     sent = results = 0
     session = cost = started = None
+    paused = False; tokens = 0; last_ckpt = None
     last = 'READY'
     budget_label = 'none' if args.budget is None else f'${args.budget:.2f} requested'
 
@@ -111,7 +296,8 @@
     def toolbar():
         elapsed = int(time.monotonic() - started) if busy and started is not None else 0
         amount = 'unknown' if cost is None else f'${cost:.4f}'
-        return f' {status()} | {elapsed}s | Queue: {len(pending)} | Results: {results}/{sent} | Last reported: {amount} | Cap: {budget_label} '
+        slot = '' if wctx is None else f' | Slot {args.slot} {wctx["rid"]} {"PAUSED" if paused else "RUNNING"} ckpt={last_ckpt or "-"}'
+        return f' {status()} | {elapsed}s | Queue: {len(pending)} | Results: {results}/{sent} | Last reported: {amount} | Cap: {budget_label}{slot} '
 
     def prompt_label():
         color = 'ansired' if fault.is_set() else 'ansiyellow' if busy else 'ansigreen'
@@ -119,10 +305,10 @@
 
     async with ClaudeSDKClient(options=options) as client:
         async def worker():
-            nonlocal busy, interrupting, started, sent, results, session, cost, last
+            nonlocal busy, interrupting, started, sent, results, session, cost, last, tokens
             while not closing.is_set() and not fault.is_set():
                 await wake.wait(); wake.clear()
-                while pending and not closing.is_set() and not fault.is_set():
+                while pending and not closing.is_set() and not fault.is_set() and not paused:
                     if args.budget is not None and cost is not None and cost >= args.budget:
                         pending.clear(); fault.set(); print('[Requested cap reached; no further prompts]'); return
                     prompt = pending.popleft()
@@ -140,6 +326,7 @@
                                 if session is not None and msg.session_id != session:
                                     raise RuntimeError('Unexpected SDK session ID')
                                 session, cost = msg.session_id, msg.total_cost_usd
+                                tokens += usage_tokens(msg)
                                 results += 1; got_result = True; last = msg.subtype
                                 print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')
                                 if msg.is_error:
@@ -156,11 +343,21 @@
                         fault.set(); pending.clear(); print(f'[Worker error: {exc}]')
                     finally:
                         busy = False; interrupting = False
+                        if wctx is not None and fault.is_set(): close_worker_session(wctx)
                     if fault.is_set(): return
 
         task = asyncio.create_task(worker())
-        print(f'HASM {VERSION} | ISOLATED PILOT | no lead-lock access | delegated worker disabled')
-        print('/status /cost /queue /clear /interrupt /exit')
+        async def checkpoints():
+            nonlocal last_ckpt
+            while True:
+                await asyncio.sleep(CHECKPOINT_MINUTES * 60)
+                ok, d = await asyncio.get_running_loop().run_in_executor(None, worker_checkpoint, wctx, tokens, cost)
+                last_ckpt = time.strftime('%H:%M:%S') if ok else last_ckpt
+                print(f'[Checkpoint {"accepted" if ok else "REFUSED"}: {d.get("error") or d.get("verdict", {}).get("reasons") or ""}]')
+        ckpt_task = asyncio.create_task(checkpoints()) if wctx is not None else None
+        if wctx is None: print(f'HASM {VERSION} | ISOLATED PILOT | no lead-lock access | delegated worker disabled')
+        else: print(f'HASM {VERSION} | WORKER slot {args.slot} | reservation {wctx["rid"]} | admitted by the broker | no lead-lock access')
+        print('/status /cost /queue /clear /interrupt /exit' + ('' if wctx is None else ' /pause /resume /pg <shard>'))
         try:
             with patch_stdout():
                 while True:
@@ -178,7 +375,26 @@
                             print('[Exit refused while busy or queued; /clear removes queued prompts]'); continue
                         break
                     if line == '/status':
-                        print(f'{status()} | session={session} | sent={sent} | results={results} | last={last} | delegated worker disabled'); continue
+                        print(f'{status()} | session={session} | sent={sent} | results={results} | last={last} | ' + ('delegated worker disabled' if wctx is None else f'slot={args.slot} reservation={wctx["rid"]} paused={paused}'))
+                        if wctx is not None:
+                            try: print(json.dumps(sdk_call('status')[1].get('status')))
+                            except Exception as exc: print(f'[Broker status unavailable: {exc}]')
+                        continue
+                    if line.startswith('/pg ') and wctx is not None:
+                        shard = line[4:].strip()
+                        if not re.fullmatch(r'[A-Za-z0-9._-]{1,64}', shard): print('[Invalid shard name]'); continue
+                        print(f'[PostgreSQL shard {shard} requested through the broker; waiting for the result]')
+                        try:
+                            rc, d = await asyncio.get_running_loop().run_in_executor(None, lambda: sdk_call('pg-run', '--reservation-id', wctx['rid'], '--shard', shard, '--wait', '3600', timeout=3700))
+                            print(f'[PG RESULT {shard} | exit={d.get("result", {}).get("exit", "pending")} | ok={d.get("ok")}]')
+                        except Exception as exc: print(f'[PG error: {exc}]')
+                        continue
+                    if line in ('/pause', '/resume') and wctx is not None:
+                        paused = line == '/pause'
+                        try: sdk_call('pause' if paused else 'resume')
+                        except Exception as exc: print(f'[Broker {line[1:]} error: {exc}]')
+                        if not paused: wake.set()
+                        print(f'[{"Paused: queued prompts are held, the running turn finishes" if paused else "Resumed"}]'); continue
                     if line == '/cost': print(f'Last SDK reported cost: {cost}; cap: {budget_label}; not a guaranteed spend limit'); continue
                     if line == '/queue': print(f'Locally queued: {len(pending)}; active: {busy}'); continue
                     if line == '/clear': pending.clear(); print('[Local queue cleared]'); continue
@@ -199,16 +415,18 @@
                 try: await client.interrupt()
                 except Exception as exc: print(f'[Shutdown interrupt error: {exc}]')
             task.cancel()
-            await asyncio.gather(task, return_exceptions=True)
+            if ckpt_task is not None: ckpt_task.cancel()
+            await asyncio.gather(task, *( [ckpt_task] if ckpt_task is not None else [] ), return_exceptions=True)
+            if wctx is not None:
+                try: worker_checkpoint(wctx, tokens, cost, final=True)
+                except Exception as exc: print(f'[Final checkpoint error: {exc}]')
+                close_worker_session(wctx)
     print('Closed. No lead lock acquired, modified or released.')
     return 1 if fault.is_set() else 0
 
 
 def main(argv=None):
     a = parse_args(argv)
-    if a.worker:
-        print('BLOCKED: delegated worker authorization not implemented/activated. Do not use the legacy --live mode concurrently.', file=sys.stderr)
-        return 2
     if a.check: return preflight()
     try: return asyncio.run(pilot(a))
     except (KeyboardInterrupt, EOFError):
```
