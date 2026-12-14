"""HASM Console v0.7-worker: v0.6 plus the delegated-worker integration (minimal change).

Same as v0.6 (--check, --pilot, no fixed application budget, no lead-lock access); additionally --worker --slot N
runs the same streaming session loop as a delegated worker of the Local SDK broker. Worker mode fails closed unless the broker reports
local_workers_enabled=true, a validated claimed reservation exists and the broker admitted this slot. No GitHub writes, root commands or session resume.
The SDK tool restrictions are application guards, not an OS security sandbox.
"""
import argparse
import asyncio
import importlib.metadata
import json
import math
import os
import fnmatch
import re
import shutil
import subprocess
import unicodedata
import sys
import time
from collections import deque
from pathlib import Path

VERSION = '0.7-worker'
ROOT = Path(r'C:\HASM\AgentSDK')
PROFILE = ROOT / 'HASM-LOCAL-DEVELOPMENT-PROFILE.md'
POLICY = ROOT / 'hasm_resource_policy.json'
CHECKPOINT_MINUTES = 25   # worker mode: automatic checkpoint interval (the verifier requires <= 30)


def parse_args(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    modes = p.add_mutually_exclusive_group(required=True)
    modes.add_argument('--check', action='store_true', help='Offline dependency/profile check; no API call')
    modes.add_argument('--pilot', action='store_true', help='Explicit isolated, tool-free streaming pilot')
    modes.add_argument('--worker', action='store_true', help='Delegated worker of the Local SDK broker (needs --slot and --reservation; fails closed)')
    modes.add_argument('--supervised', action='store_true', help='Owner-supervised worker in a clone prepared by scripts/ops/local-worker/setup.sh (needs --workdir)')
    modes.add_argument('--push', action='store_true', help='Fixed push of the supervised clone (the same checks as /push); needs --workdir; used by the guard for the exact model command `hasm-push`')
    p.add_argument('--workdir', default=None, help='Supervised mode: the clone (\\\\wsl.localhost\\<distro>\\... on Windows, a Linux path in WSL/Linux)')
    p.add_argument('--budget', type=float, default=None, help='Optional explicit SDK cap in USD; omitted by default')
    p.add_argument('--autocontinue', type=lambda v: float('inf') if v == 'unlimited' else int(v), default=0, help='Supervised mode: after a finished turn, queue the continuation prompt automatically (at most N times, 1..100000, or unlimited) so an unattended session proceeds to the next task; stops on ALL_TASKS_COMPLETE, two idle turns, an error or the budget cap')
    p.add_argument('--no-progress-turns', type=int, default=None, help='Supervised --autocontinue: stop after N consecutive turns (2..200, default 8; recovery turns included) without a git-visible change in the workdir')
    p.add_argument('--max-runtime-hours', type=float, default=None, help='Supervised --autocontinue: optional wall-clock limit; stops at the next turn boundary (default: none)')
    p.add_argument('--initial-prompt-file', default=None, help='Supervised mode: file whose text is queued INTERNALLY as the first prompt (exactly like typed input) once the session is ready; stdin stays the real terminal (never pipe the first message)')
    p.add_argument('--resume', action='store_true', help='Supervised mode: continue the SDK conversation saved in <workdir>/.local-worker/SESSION_ID by a previous console of this workspace (only after that console has exited)')
    p.add_argument('--slot', type=int, choices=(1, 2), default=None, help='Worker slot (1 or 2); one console window per agent')
    p.add_argument('--reservation', default=None, help='Worker mode: reservation JSON file staged by local-sdk-task fetch')
    a = p.parse_args(argv)
    if a.worker and (a.slot is None or not a.reservation):
        p.error('--worker requires --slot (1 or 2) and --reservation <file>')
    if not a.worker and (a.slot is not None or a.reservation):
        p.error('--slot and --reservation apply only to --worker')
    if (a.supervised or a.push) != bool(a.workdir): p.error('--supervised and --push require --workdir, and --workdir applies only to them')
    if a.push and (a.autocontinue or a.resume or a.initial_prompt_file or a.budget is not None or a.slot is not None or a.reservation): p.error('--push takes no other option')
    if a.autocontinue and (not a.supervised or not (0 < a.autocontinue <= 100000 or a.autocontinue == float('inf'))): p.error('--autocontinue applies only to --supervised and must be 1..100000 or unlimited')
    if (a.no_progress_turns is not None or a.max_runtime_hours is not None) and not a.autocontinue: p.error('--no-progress-turns and --max-runtime-hours apply only to --supervised --autocontinue')
    if a.no_progress_turns is not None and not 2 <= a.no_progress_turns <= 200: p.error('--no-progress-turns must be 2..200')
    if a.max_runtime_hours is not None and (not math.isfinite(a.max_runtime_hours) or a.max_runtime_hours <= 0): p.error('--max-runtime-hours must be finite and positive')
    if a.no_progress_turns is None: a.no_progress_turns = NO_PROGRESS_DEFAULT
    if (a.initial_prompt_file or a.resume) and not a.supervised: p.error('--initial-prompt-file and --resume apply only to --supervised')
    if a.budget is not None and (not math.isfinite(a.budget) or a.budget <= 0):
        p.error('--budget must be finite and positive')
    if a.budget is not None and not (a.pilot or a.worker or a.supervised):
        p.error('--budget applies only to --pilot, --worker or --supervised')
    return a


def preflight():
    versions = {}
    for name in ('claude-agent-sdk', 'prompt-toolkit'):
        try: versions[name] = importlib.metadata.version(name)
        except importlib.metadata.PackageNotFoundError: versions[name] = None
    profile_exists = PROFILE.is_file()
    revision_ok = False
    if profile_exists:
        revision_ok = PROFILE.read_text(encoding='utf-8-sig').startswith('# HASM local execution profile — revision 2,')
    result = {
        'version': VERSION,
        'python': sys.version.split()[0],
        'packages': versions,
        'profile': str(PROFILE),
        'profile_exists': profile_exists,
        'profile_revision_2': revision_ok,
        'api_key_present': bool(os.environ.get('ANTHROPIC_API_KEY')),
        'fixed_budget_usd': None,
        'delegated_worker_enabled': False,
        'lead_lock_access': False,
        'api_request_sent': False,
        'kit_policy_present': POLICY.is_file(),
        'broker_cli_present': bool(os.environ.get('HASM_SDK_TASK_CMD') or shutil.which('wsl.exe') or shutil.which('wsl')),
    }
    print(json.dumps(result, indent=2))
    # The key is not needed for this offline check.
    return 0 if all(versions.values()) and revision_ok else 1


def budget_kwargs(budget):
    # Omit the SDK option altogether unless the owner explicitly requests it.
    return {} if budget is None else {'max_budget_usd': budget}


def deny_tool(data, tool_use_id=None, context=None):
    return {'hookSpecificOutput': {'hookEventName': 'PreToolUse',
            'permissionDecision': 'deny', 'permissionDecisionReason': 'All tools denied in v0.6 preparation pilot'}}


# ---- v0.7: delegated-worker integration (all state lives in the broker; this console only calls the reviewed CLI with argv lists, JSON in/out, fail closed) ----
# Review NEW-H1: a worker has NO shell and NO git. It can only read inside the worktree and edit files that pass the verifier path check; commits, pushes and PostgreSQL runs
# are made by this console through the broker commands (local-sdk-task commit/checkpoint/pg-run), never by worker-controlled command lines.
WORKER_TOOLS = ['Read', 'Glob', 'Grep', 'Write', 'Edit']
READ_TOOLS, WRITE_TOOLS = ('Read', 'Glob', 'Grep'), ('Write', 'Edit')


def sdk_cmd(tool):
    # argv prefix of the WSL-side CLI; HASM_SDK_TASK_CMD (a JSON list) overrides it (tests)
    env = os.environ.get('HASM_SDK_TASK_CMD')
    if env: return json.loads(env)
    distro = 'Ubuntu-24.04'
    try: distro = json.loads(POLICY.read_text(encoding='utf-8-sig'))['wsl_distribution']
    except Exception: pass
    return ['wsl.exe', '-d', distro, '--exec', '/usr/bin/env', 'node', '/opt/hasm-sdk/current/scripts/ops/local-sdk/task/local-sdk-task.js']


def sdk_call(*args, timeout=120):
    env = {k: v for k, v in os.environ.items() if k != 'ANTHROPIC_API_KEY'}   # the key is never handed to a helper process
    r = subprocess.run(sdk_cmd('task') + list(args), capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=timeout, shell=False, env=env)
    lines = r.stdout.strip().splitlines()
    try: data = json.loads(lines[-1])
    except (ValueError, IndexError): raise RuntimeError(f'local-sdk-task {args[0] if args else ""}: no JSON answer (exit {r.returncode})')
    return r.returncode, data


def console_path(wsl_path):
    if sys.platform != 'win32': return wsl_path
    distro = 'Ubuntu-24.04'
    try: distro = json.loads(POLICY.read_text(encoding='utf-8-sig'))['wsl_distribution']
    except Exception: pass
    return '\\\\wsl.localhost\\' + distro + wsl_path.replace('/', '\\')


def worker_setup(args):
    """Fails closed (RuntimeError) unless: workers enabled in the broker, reservation valid and claimed (IN_PROGRESS) for this slot, slot admitted (registered)."""
    import base64
    agent = f'local-sdk-{args.slot}'
    raw = Path(args.reservation).read_bytes(); text = raw.decode('utf-16' if raw[:2] in (b'\xff\xfe', b'\xfe\xff') else 'utf-8-sig')   # PowerShell 5.1: UTF-8 BOM / UTF-16 BOM
    rsv = json.loads(text)
    b64 = base64.b64encode(text.encode('utf-8')).decode('ascii')
    rc, st = sdk_call('status')
    if rc != 0 or not st.get('ok') or st['status'].get('workers_enabled') is not True:
        raise RuntimeError('REFUSED: the broker does not report local_workers_enabled=true (activate the SDK first)')
    rc, v = sdk_call('validate', '--reservation-b64', b64)
    if rc != 0 or not v.get('ok'): raise RuntimeError(f'REFUSED: reservation invalid: {v.get("reasons")}')
    if rsv.get('worker_id') != agent: raise RuntimeError(f'REFUSED: the reservation belongs to {rsv.get("worker_id")}, not to slot {args.slot}')
    live = st['status']['reservations'].get(rsv['reservation_id'])
    if not live: raise RuntimeError('REFUSED: the broker does not know this reservation (the owner/lead must reserve it first)')
    if live['status'] == 'RESERVED':
        rc, c = sdk_call('claim', '--reservation-id', rsv['reservation_id'])
        if rc != 0 or not c.get('ok'): raise RuntimeError(f'REFUSED: claim failed: {c}')
    elif live['status'] != 'IN_PROGRESS': raise RuntimeError(f'REFUSED: reservation status is {live["status"]}')
    proc = subprocess.Popen(sdk_cmd('task') + ['session', '--agent', agent], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8', errors='replace', shell=False,
                            env={k: v for k, v in os.environ.items() if k != 'ANTHROPIC_API_KEY'})
    first = proc.stdout.readline()
    try: reg = json.loads(first)
    except ValueError: reg = {}
    if not reg.get('ok'):
        proc.kill(); raise RuntimeError(f'REFUSED: broker admission failed: {reg.get("reply") or first.strip()}')
    rc, b = sdk_call('brief', '--reservation-b64', b64, '--out', f'/tmp/hasm-brief-{agent}.md')
    if rc != 0 or not b.get('ok'): proc.kill(); raise RuntimeError(f'REFUSED: no brief: {b}')
    return {'agent': agent, 'rid': rsv['reservation_id'], 'rsv': rsv, 'b64': b64, 'file': args.reservation, 'cwd': console_path(rsv['worktree']), 'brief': b['text'],
            'trailer': b['trailer'], 'session': proc, 'closed': False}


def close_worker_session(w):
    # idempotent: closing the session's stdin makes it deregister from the broker (also after a fault or an interrupt); running tests are never touched
    if w['closed']: return
    w['closed'] = True
    try: w['session'].stdin.close(); w['session'].wait(timeout=30)
    except Exception: w['session'].kill()


HOOK_BUDGET_S = 8      # the decision (including the verifier call) must finish below the SDK hook timeout (10 s); on expiry the tool call is DENIED


def _unprintable(v): return any(unicodedata.category(ch) in ('Cc', 'Cf', 'Zl', 'Zp', 'Zs', 'Cs', 'Co', 'Cn') or ch.isspace() or ch == ',' for ch in str(v))   # L-4: controls, format, separators (incl. space), surrogate/private/unassigned, comma


def _bad_component(c):
    # Windows aliases of a protected name: trailing dots/spaces (".git."), alternate data streams (".git::$DATA"), 8.3 short names ("GIT~1"), case ("GIT"), wildcards
    base = c.rstrip('. ')
    return base.lower() == '.git' or c != c.rstrip('. ') or ':' in c or re.search(r'~\d', c) is not None or re.search(r'[*?<>|"]', c) is not None or base == '' and c != ''


def worker_decision(w, data):
    """PreToolUse policy. Returns (allowed, reason); any exception means DENY. Reads stay inside the worktree; writes must pass the verifier path check (allowed_files, forbidden, built-ins)."""
    try:
        return (_supervised_decision if w.get('supervised') else _worker_decision)(w, data)
    except Exception as exc:   # fail closed: a failing/slow verifier call, an unexpected input shape
        return False, f'decision failed closed ({type(exc).__name__})'


def _worker_decision(w, data):
    tool, inp = data.get('tool_name'), data.get('tool_input') or {}
    cwd = os.path.normpath(w['cwd'])
    def inside(p):
        p = str(p)
        if '\\' in p and sys.platform != 'win32': return None             # backslash paths (UNC, drive, Windows aliases) are not valid worktree paths here
        if p.startswith('~'): return None                                  # home expansion; UNC/drive/other-root paths fail the containment test below
        if re.match(r'^[A-Za-z]:', p) and sys.platform != 'win32': return None
        a = os.path.normpath(os.path.join(cwd, p))
        if not (a == cwd or a.startswith(cwd + os.sep)): return None
        rel = os.path.relpath(a, cwd).replace(os.sep, '/')
        if rel != '.' and any(_bad_component(c) for c in rel.split('/')): return None
        return rel
    def anchored(v):
        # an explicit directory prefix: the first path component is a literal (no wildcard) and there is a further component
        comps = str(v).split('/')
        return len(comps) > 1 and comps[0] not in ('', '.', '..') and '*' not in comps[0]
    def safe_pattern(v):
        # Glob/Grep glob, FAIL CLOSED: relative, no expansion forms, traversal, home, drive or stream; always under a literal directory prefix ('src/**/*.cs') so no wildcard
        # (first component, '**') can reach the worktree's '.git'; a component that can match '.git' ('.gi*', '.g?t', '.*') is refused; only a bare '*' under a prefix is tolerated.
        v = str(v)
        if _unprintable(v): return False   # R5-L1/L-4: the real tool splits a glob on whitespace and commas (and control characters): each part would be a separate pattern
        if re.search(r'[{}\[\]()!]', v) or '\\' in v or v.startswith('~') or ':' in v or v.startswith('/'): return False
        comps = v.split('/')
        if any(c == '..' or _bad_component(c.replace('*', 'x')) for c in comps): return False
        anc = anchored(v)
        if not anc: return False   # R5-L1: gitignore semantics match a slash-free pattern ('config', 'HEAD', '*.sample') at ANY depth, .git included: a literal directory prefix is always required
        recursive = False
        for c in comps:
            if c == '**': recursive = True; continue
            if '*' in c and fnmatch.fnmatchcase('.git', c.lower()):      # ('?' and classes never reach here: _bad_component refused them)
                if c != '*' or recursive: return False
        return True
    if tool in READ_TOOLS:
        for key in ('file_path', 'path'):
            v = inp.get(key)
            if v is not None and inside(v) is None: return False, f'{key} is outside the reservation worktree'
        pat = inp.get('pattern') if tool == 'Glob' else inp.get('glob')
        if pat is not None and not safe_pattern(pat): return False, 'pattern is not allowed (absolute, brace/class/extglob, traversal, home, drive, stream, or a wildcard that could reach .git)'
        for key in ('file_path', 'path'):
            if inp.get(key) is not None and (re.search(r'[*?]', str(inp[key])) or _unprintable(inp[key])): return False, f'{key} must not contain wildcards, whitespace, control characters or commas'
        if tool == 'Grep':
            # a Grep without a path (or rooted at the worktree without an anchored glob) would search the whole tree including .git
            if inp.get('path') is None: return False, 'Grep needs a path argument inside the worktree'
            if inside(inp['path']) == '.' and not (pat is not None and anchored(pat)): return False, 'Grep at the worktree root needs a glob under an explicit directory prefix (for example src/**)'
        return True, ''
    if tool in WRITE_TOOLS:
        p = inp.get('file_path')
        rel = inside(p) if p else None
        if rel is None or rel == '.': return False, 'path outside the reservation worktree'
        rc, d = sdk_call('path-check', '--reservation-b64', w['b64'], '--path', rel, timeout=HOOK_BUDGET_S - 1)
        return (True, '') if rc == 0 and d.get('allowed') else (False, f'verifier path check refused {rel}: {[r.get("code") for r in d.get("reasons", [])]}')
    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'

# ---- supervised mode (owner directive 2026-12-13; docs/LOCAL-WORKER-SUPERVISED.md). No broker, no reservation, no local_workers_enabled, no lead lock: the owner watches the
# session. The model gets Read/Glob/Grep (the worker containment rules plus a symlink check), Write/Edit only on the task allow-list, and Bash only for commands that pass the
# pattern guard below (bash_decision; everything else is refused with a hint to ask the owner for /run). Human slash commands: /test /run /commit /finish.
# Application guards, not an OS sandbox: code the model runs (node, python, dotnet test) runs as the owner's WSL user; finish.sh is the mechanical scope check at delivery.
# PROTECTED_RE is mirrored byte for byte by PROTECTED in scripts/ops/local-worker/finish.sh (grep -Ei; a test compares both strings)
PROTECTED_RE = re.compile(r'^(CLAUDE\.md|\.github(/|$)|tools/verify(/|$)|tools/schema(/|$)|\.claude(/|$)|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|\.gitattributes$|\.gitmodules$|src/backend/Hasm\.Infrastructure/(CompanyDatabase|SystemDatabase)/Migrations(/|$))|(^|/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(/|$)', re.I)
SAFE_REL = re.compile(r'[A-Za-z0-9_][A-Za-z0-9._/-]*')
COMMAND_KINDS = ('node-test', 'dotnet-build', 'dotnet-test', 'pg-test', 'push', 'offline-restore')   # implemented: node-test, pg-test (owner decision 2026-12-13) and push (fixed `git push origin HEAD:refs/heads/local/<task>`); the others refuse
PG_WRAPPER = 'scripts/test-pg/local-pg-test.sh'   # the ONE fixed entry for local PostgreSQL integration tests (unprivileged run-oneshot.sh, class-exact filter, strict TRX gate)
PG_CLASS_RE = re.compile(r'[A-Za-z][A-Za-z0-9_]{0,100}')
PG_EXPECT_RE = re.compile(r'[A-Za-z][A-Za-z0-9_]{0,100}=[1-9][0-9]{0,5}')
PG_BASH_ENV = {'BASH_MAX_TIMEOUT_MS': '1800000'}   # review M2: the SDK Bash tool caps `timeout` at 600000 ms unless BASH_MAX_TIMEOUT_MS is raised in the SDK process environment (honouring NOT VERIFIED)
PG_TIMEOUT_MS = 1800000   # a PostgreSQL run (build + cluster + tests) takes minutes; the generic 600 s Bash limit would cut it off


def pg_wrapper_args_error(args):
    """None when args are valid for the fixed PostgreSQL entry: [--list] or one or more --class <C>, optional --expect <C>=<N>, --workers 1|2|3|auto, --no-build. No other word is accepted."""
    if args == ['--list']: return None
    k, classes, seen = 0, 0, set()
    while k < len(args):
        x = args[k]
        if x == '--class' and k + 1 < len(args) and PG_CLASS_RE.fullmatch(args[k + 1]): classes += 1; k += 2; continue
        if x == '--expect' and k + 1 < len(args) and PG_EXPECT_RE.fullmatch(args[k + 1]): k += 2; continue
        if x == '--workers' and k + 1 < len(args) and args[k + 1] in ('1', '2', '3', 'auto') and x not in seen: seen.add(x); k += 2; continue
        if x == '--no-build' and x not in seen: seen.add(x); k += 1; continue
        return f'{PG_WRAPPER}: argument {x!r} is not allowed (only --list, or --class <Class> (repeatable), --expect <Class>=<N>, --workers 1|2|3|auto, --no-build)'
    return None if classes else f'{PG_WRAPPER} needs --class <Class> (or --list)'

IDENTITY = ('Claude Local', 'claude-local@hasm.invalid')


def allowed_write(s, rel):
    # mirrors finish.sh: `case "$p" in $g)` ('*' also crosses '/'); stricter: globs with classes/escapes never match; protected set, .git and .local-worker never writable
    if not rel or not SAFE_REL.fullmatch(rel) or '..' in rel.split('/') or PROTECTED_RE.search(rel): return False
    if any(c.lower().rstrip('. ') in ('.git', '.local-worker') for c in rel.split('/')): return False
    return any(re.search(r'[\[\]\\]', g) is None and fnmatch.fnmatchcase(rel, g) for g in s['allowed'])


def _supervised_decision(s, data):
    tool, inp = data.get('tool_name'), data.get('tool_input') or {}
    if tool == 'Bash':
        if set(inp) - {'command', 'description', 'timeout'}: return False, 'Bash options other than command/description/timeout are not allowed (no background, no sandbox override)'
        return bash_decision(s, inp.get('command'))
    if tool not in READ_TOOLS + WRITE_TOOLS: return False, f'tool {tool} is not allowed in supervised mode (no network, no MCP, no agents)'
    real_root = os.path.realpath(s['cwd'])
    for key in ('file_path', 'path'):
        v = inp.get(key)
        if v is None: continue
        r = os.path.realpath(os.path.join(s['cwd'], str(v)))   # symlinks are resolved: a link inside the clone that points outside is refused
        if not (r == real_root or r.startswith(real_root + os.sep)): return False, f'{key} resolves outside the supervised workdir'
    if tool in READ_TOOLS: return _worker_decision(s, data)   # the worker containment and pattern rules, unchanged
    p = inp.get('file_path')
    if p is not None and '..' in re.split(r'[\\/]', str(p)): return False, 'file_path must not contain .. components'
    ok, why = _worker_decision(s, {'tool_name': 'Read', 'tool_input': {'file_path': p}}) if p else (False, 'no file_path')
    if not ok: return False, why
    rel = os.path.relpath(os.path.normpath(os.path.join(s['cwd'], str(p))), os.path.normpath(s['cwd'])).replace(os.sep, '/')
    real = os.path.relpath(os.path.realpath(os.path.join(s['cwd'], str(p))), real_root).replace(os.sep, '/')   # review L4: a link inside the workdir to another workdir location
    if not allowed_write(s, real): return False, f'{rel} resolves to {real}, which is not on the task allow-list or is protected'
    return (True, '') if allowed_write(s, rel) else (False, f'{rel} is not on the task allow-list or is protected')


def kit_scope(cwd, task):
    """Review M2: the scope comes ONLY from the kit copy written by setup.sh outside the workdir (<root>/kit/tasks/<task>.base and .allowed); the workdir copy
    (.local-worker/BASE_SHA, allowed-paths.txt) must be identical, otherwise REFUSED. Model-run code under the same uid can still rewrite the kit copy (no OS boundary)."""
    kt, lw = Path(cwd).parent / 'kit' / 'tasks', Path(cwd) / '.local-worker'
    pairs = ((kt / f'{task}.base', lw / 'BASE_SHA'), (kt / f'{task}.allowed', lw / 'allowed-paths.txt'))
    for k, w in pairs:
        if not k.is_file() or k.is_symlink(): raise RuntimeError(f'REFUSED: kit scope copy {k.name} missing (prepare the clone with scripts/ops/local-worker/setup.sh)')
        if not w.is_file() or k.read_bytes() != w.read_bytes(): raise RuntimeError(f'REFUSED: .local-worker/{w.name} differs from the kit copy {k.name} (scope tampered)')
    base = pairs[0][0].read_text(encoding='utf-8').strip()
    return base, [g.strip() for g in pairs[1][0].read_text(encoding='utf-8').splitlines() if g.strip()]


def remote_config_error(cfg):
    """The clone must have exactly one remote `origin` whose push URL is its fetch URL: no other remote, no pushurl, no url rewriting (setup.sh leaves a plain origin)."""
    remotes = set(re.findall(r'^\s*\[remote\s+"([^"]*)"\s*\]', cfg, re.M | re.I))
    if remotes != {'origin'}: return f'the clone must have exactly one remote, origin (found: {sorted(remotes) or "none"})'
    if re.search(r'^\s*(pushurl|pushinsteadof|insteadof)\s*=|^\s*\[url\b', cfg, re.M | re.I): return 'the clone has a separate push URL or URL rewriting (not prepared by setup.sh)'
    if len(re.findall(r'^\s*url\s*=', cfg, re.M | re.I)) != 1: return 'origin must have exactly one url'
    if re.search(r'^\s*\[(include|includeif)\b|^\s*\[remote\.', cfg, re.M | re.I): return 'the clone config uses include sections or the legacy [remote.x] syntax'
    if re.search(r'^\s*(followtags|pushdefault|pushremote)\s*=|^\s*default\s*=\s*(?!\s|simple\b|current\b)', cfg, re.M | re.I): return 'the clone config changes push behaviour (followTags, pushDefault, pushRemote or push.default)'
    if 'no-push://' in cfg: return 'the clone still carries the obsolete no-push marker (re-run setup.sh)'
    return None


def supervised_setup(args, here=None):
    """Fails closed (RuntimeError) unless --workdir is a setup.sh clone on the native WSL filesystem: .local-worker files, branch local/<task>, no-push remote."""
    wd = str(args.workdir); distro = None
    if '..' in re.split(r'[\\/]', wd): raise RuntimeError('REFUSED: --workdir must not contain .. components')
    m = re.match(r'^\\\\(?:wsl\.localhost|wsl\$)\\([A-Za-z0-9._-]+)(\\.*)$', wd, re.I)
    if m: distro, linux = m.group(1), m.group(2).replace('\\', '/')
    elif sys.platform != 'win32' and wd.startswith('/'): linux = os.path.normpath(wd)
    else: raise RuntimeError('REFUSED: --workdir must be \\\\wsl.localhost\\<distro>\\... (Windows) or an absolute Linux path; never a drive path')
    if '..' in linux.split('/') or not re.fullmatch(r'/[A-Za-z0-9._/-]+', linux) or linux == '/mnt' or linux.startswith('/mnt/'):
        raise RuntimeError('REFUSED: --workdir must be on the native WSL filesystem (not /mnt, no traversal, no spaces)')
    cwd = wd if m else linux
    if m is None and os.path.realpath(cwd) != cwd: raise RuntimeError('REFUSED: --workdir must not be or contain a symlink')
    me = Path(__file__).resolve(); here = here or (me.parents[4] if len(me.parents) > 4 else me.parent)
    if str(me).startswith(os.path.realpath(cwd) + os.sep): raise RuntimeError('REFUSED: this console must not run from inside --workdir')
    if os.path.realpath(cwd) == os.path.realpath(str(here)): raise RuntimeError('REFUSED: --workdir is the repository checkout of this console')
    lw = Path(cwd) / '.local-worker'
    need = {n: lw / n for n in ('allowed-paths.txt', 'BASE_SHA', 'TASK.md', 'commands.json')}
    for n, f in need.items():
        if not f.is_file(): raise RuntimeError(f'REFUSED: .local-worker/{n} missing (prepare the clone with scripts/ops/local-worker/setup.sh)')
    if not (Path(cwd) / '.git').is_dir(): raise RuntimeError('REFUSED: --workdir is not a git clone')
    head = (Path(cwd) / '.git' / 'HEAD').read_text(encoding='utf-8').strip()
    hm = re.fullmatch(r'ref: refs/heads/local/([A-Za-z0-9][A-Za-z0-9._-]{0,48})', head)
    if not hm: raise RuntimeError(f'REFUSED: branch is not local/<task>: {head}')
    why = remote_config_error((Path(cwd) / '.git' / 'config').read_text(encoding='utf-8'))
    if why: raise RuntimeError('REFUSED: ' + why)
    base, allowed = kit_scope(cwd, hm.group(1))
    if not re.fullmatch(r'[0-9a-f]{40}', base): raise RuntimeError('REFUSED: the kit base is not a commit id')
    if not allowed: raise RuntimeError('REFUSED: empty allow-list')
    cmds = json.loads(need['commands.json'].read_text(encoding='utf-8-sig'))['commands']
    finish = lw / 'FINISH'
    return {'supervised': True, 'cwd': cwd, 'linux': linux, 'distro': distro, 'task': hm.group(1), 'base': base, 'allowed': allowed, 'commands': cmds,
            'brief': need['TASK.md'].read_text(encoding='utf-8-sig'), 'finish': finish.read_text(encoding='utf-8').strip() if finish.is_file() else None}


def _cmd_env(s, argv, clean):
    # argv array, no shell; inside WSL through `wsl.exe --exec` on Windows; env -C sets the workdir; the API key is never handed over
    pre = ['/usr/bin/env'] + (['-i'] if clean else []) + ['-C', s['linux']] + (['PATH=/usr/local/bin:/usr/bin:/bin'] if clean else [])
    cmd = (['wsl.exe', '-d', s['distro'], '--exec'] if s['distro'] else []) + pre + list(argv)
    return cmd, {k: v for k, v in os.environ.items() if k not in secret_env_names()}


def run_argv(s, argv, timeout, clean=False):
    cmd, env = _cmd_env(s, argv, clean)
    r = subprocess.run(cmd, capture_output=True, timeout=timeout, shell=False, env=env, stdin=subprocess.DEVNULL)
    return r.returncode, (r.stdout + r.stderr).decode('utf-8', 'replace')


def approved_argv(s, entry):
    """Returns the argv of an approved command entry or raises. Phase 1: kind node-test only, argv exactly ['node', '--test', <allowed, unprotected relative path>]."""
    kind = entry.get('kind')
    if kind not in COMMAND_KINDS: raise RuntimeError(f'unknown command kind {kind!r}')
    argv = entry.get('argv')
    if kind == 'pg-test':
        if not (isinstance(argv, list) and len(argv) >= 3 and all(isinstance(x, str) for x in argv) and argv[:2] == ['bash', PG_WRAPPER]): raise RuntimeError(f'pg-test argv must be bash {PG_WRAPPER} <arguments>')
        why = pg_wrapper_args_error(argv[2:])
        if why: raise RuntimeError(why)
        return argv
    if kind == 'push':
        if argv != ['git', 'push', 'origin', f'HEAD:refs/heads/local/{s["task"]}']: raise RuntimeError('push argv must be exactly git push origin HEAD:refs/heads/local/<task>')
        return argv
    if kind != 'node-test': raise RuntimeError(f'command kind {kind} is not implemented in phase 1')
    if not (isinstance(argv, list) and len(argv) == 3 and argv[:2] == ['node', '--test'] and isinstance(argv[2], str)): raise RuntimeError('node-test argv must be exactly node --test <path>')
    if not allowed_write(s, argv[2]): raise RuntimeError(f'test path {argv[2]!r} is not a safe path on the allow-list')
    return argv


def run_approved(s, entry_id, args=(), out_limit=8000):
    entry = next((e for e in s['commands'] if e.get('id') == entry_id), None)
    if entry is None or args: raise RuntimeError(f'no approved command {entry_id!r} (extra arguments are never accepted in phase 1)')
    argv = approved_argv(s, entry)
    if entry.get('kind') == 'push': ok, text = supervised_push(s); return (0 if ok else 1), text
    timeout = min(int(entry.get('timeout_s', 600)), 3600)
    try: rc, out = run_argv(s, argv, timeout)
    except subprocess.TimeoutExpired: rc, out = 124, f'TIMEOUT after {timeout}s'
    if len(out) > out_limit: out = '[... truncated ...]\n' + out[-out_limit:]
    return rc, f'$ {" ".join(argv)}\nexit={rc}\n{out}'


def git_argv(*a):
    return ['GIT_TERMINAL_PROMPT=0', 'GIT_CONFIG_NOSYSTEM=1', 'GIT_CONFIG_GLOBAL=/dev/null', 'git', '-c', 'credential.helper=', '-c', 'core.hooksPath=/dev/null', '-c', 'core.fsmonitor=false',
            '-c', 'user.name=' + IDENTITY[0], '-c', 'user.email=' + IDENTITY[1], '-c', 'commit.gpgsign=false'] + list(a)


def supervised_commit(s, note=''):
    """Stages ONLY allowed added/modified files (never `git add -A`); ANY other change refuses the whole commit. Returns (ok, text)."""
    rc, out = run_argv(s, git_argv('status', '--porcelain=v1', '-z', '--untracked-files=all'), 120, clean=True)
    if rc != 0: return False, f'git status failed: {out[-500:]}'
    items, bad, it = [], [], iter(out.split('\0'))
    for e in it:
        if not e: continue
        xy, p = e[:2], e[3:]
        if xy[0] in 'RC': next(it, None); bad.append(f'{xy} {p}'); continue
        if xy == '??' or (xy[0] in ' MA' and xy[1] in ' M' and xy != '  '):
            (items if allowed_write(s, p) else bad).append(p if allowed_write(s, p) else f'{xy} {p}')
        else: bad.append(f'{xy} {p}')
    if bad: return False, 'REFUSED (nothing committed): changes outside the allow-list, protected, deleted or renamed: ' + ', '.join(bad)
    if not items: return False, 'nothing to commit'
    first = re.sub(r'[^\x20-\x7e]', '', (note.strip().splitlines() or [''])[0])[:72].strip() or 'checkpoint'
    rc, out = run_argv(s, git_argv('add', '--', *items), 120, clean=True)
    if rc == 0: rc, out = run_argv(s, git_argv('commit', '--no-verify', '-q', '-m', f'local({s["task"]}): {first}'), 120, clean=True)
    if rc != 0: return False, f'git failed: {out[-500:]}'
    fin = s['finish'] or 'scripts/ops/local-worker/finish.sh'
    how = (f'wsl.exe -d {s["distro"]} --exec bash {fin} --dir {s["linux"]}' if s['distro'] else f'bash {fin} --dir {s["linux"]}')
    return True, f'committed {len(items)} file(s): {", ".join(items)}\nNext (owner): {how}'


PUSH_CMD = 'hasm-push'
PUSH_RE = re.compile(r'^Validated HEAD: ([0-9a-f]{40})[ \t]*$', re.M)


def push_env():
    """Review H1: the owner's global/system Git config (credential helpers incl. GCM, url.insteadOf) is neutralised; only the clone's own config (empty helper reset + the store file) applies."""
    return ['GIT_TERMINAL_PROMPT=0', 'GIT_CONFIG_NOSYSTEM=1', 'GIT_CONFIG_GLOBAL=/dev/null', 'XDG_CONFIG_HOME=/nonexistent-hasm-xdg']


def supervised_push(s, extra=(), timeout=300):
    """Thin wrapper around `git push origin HEAD:refs/heads/local/<task>` (no arguments accepted). Returns (ok, text). Refuses unless: branch is exactly local/<task>, tracked tree clean,
    base..HEAD passes the finish scope check (allowed_write: allow-list and protected set; only A/M of regular files), and docs/evidence/<task>/VALIDATION.md in HEAD names a `Validated HEAD:`
    commit that is an ancestor of HEAD with only docs/evidence/<task>/** changed after it."""
    if extra: return False, 'REFUSED: push takes no arguments (no refspec, tags, --force or deletes)'
    try: why = remote_config_error((Path(s['cwd']) / '.git' / 'config').read_text(encoding='utf-8'))
    except OSError as exc: why = f'cannot read the clone config: {exc}'
    if why: return False, 'REFUSED: ' + why
    task = s['task']; ref = f'local/{task}'
    def g(*a, t=120):
        rc, out = run_argv(s, git_argv(*a), t, clean=True); return rc, out
    rc, out = g('symbolic-ref', '--short', 'HEAD')
    if rc != 0 or out.strip() != ref: return False, f'REFUSED: the branch must be exactly {ref} (found {out.strip()!r})'
    rc, out = g('status', '--porcelain=v1', '--untracked-files=no')
    if rc != 0 or out.strip(): return False, 'REFUSED: tracked files are modified or staged; commit them first and validate the exact commit' if rc == 0 else f'git status failed: {out[-300:]}'
    rc, head = g('rev-parse', 'HEAD'); head = head.strip()
    if rc != 0 or not re.fullmatch(r'[0-9a-f]{40}', head): return False, 'REFUSED: cannot resolve HEAD'
    rc, out = run_argv(s, git_argv('diff', '--raw', '--no-abbrev', '--no-renames', '-z', s['base'], 'HEAD'), 120, clean=True)
    if rc != 0: return False, f'REFUSED: git diff failed: {out[-300:]}'
    parts = [x for x in out.split('\0') if x != '']; bad = []
    for k in range(0, len(parts) - 1, 2):
        m = re.fullmatch(r':(\d{6}) (\d{6}) [0-9a-f]{40} [0-9a-f]{40} ([A-Z])', parts[k]); path = parts[k + 1]
        if not m or m.group(3) not in 'AM' or m.group(2) not in ('100644', '100755') or not allowed_write(s, path): bad.append(path)
    if bad or len(parts) % 2: return False, 'REFUSED: changes outside the allow-list, protected, deleted, renamed or not regular files: ' + ', '.join(bad[:20])
    ev = f'docs/evidence/{task}/VALIDATION.md'
    rc, txt = g('show', f'HEAD:{ev}')
    if rc != 0: return False, f'REFUSED: {ev} is not in HEAD'
    found = PUSH_RE.findall(txt)
    if len(found) != 1: return False, f'REFUSED: {ev} must contain exactly one line "Validated HEAD: <40-hex>"'
    v = found[0]
    if g('cat-file', '-e', v + '^{commit}')[0] != 0 or g('merge-base', '--is-ancestor', v, 'HEAD')[0] != 0 or v == head: return False, 'REFUSED: the validated commit is not a proper ancestor of HEAD'
    rc, out = g('diff', '--name-only', '--no-renames', '-z', v, 'HEAD')
    after = [x for x in out.split('\0') if x]
    if rc != 0 or any(not x.startswith(f'docs/evidence/{task}/') for x in after): return False, 'REFUSED: files other than docs/evidence/' + task + '/** changed after the validated commit: ' + ', '.join(x for x in after if not x.startswith(f'docs/evidence/{task}/'))[:300]
    argv = push_env() + ['git', '-c', 'core.hooksPath=/dev/null', 'push', 'origin', f'HEAD:refs/heads/{ref}']
    try: rc, out = run_argv(s, argv, timeout)
    except subprocess.TimeoutExpired: return False, f'push TIMEOUT after {timeout}s'
    return rc == 0, f'$ git push origin HEAD:refs/heads/{ref}\nexit={rc}\n{out[-3000:]}' + (f'\npushed {head} (validated {v}) to {ref}' if rc == 0 else '')


SECRET_ENV = re.compile(r'(^ANTHROPIC_API_KEY$|TOKEN|KEY|SECRET|PASSW|CREDENTIAL|^GH_|^GITHUB_|^AWS_|^AZURE_|^NPM_CONFIG__AUTH|^NUGET_|^WSLENV$|^GIT_CONFIG_(COUNT|KEY_|VALUE_|PARAMETERS)|^GIT_ASKPASS$|^SSH_)', re.I)


def secret_env_names(environ=None):
    names = {n for n in (environ if environ is not None else os.environ) if SECRET_ENV.search(n)}
    return sorted(names | {'ANTHROPIC_API_KEY', 'GH_TOKEN', 'GITHUB_TOKEN', 'WSLENV'})


def bash_prefix(s):
    # prepended to every allowed Bash command (hook updatedInput): secrets unset in the tool shell, cwd forced to the workdir
    names = ' '.join(n for n in secret_env_names() if re.fullmatch(r'[A-Za-z_][A-Za-z0-9_]*', n))
    return f"unset {names} 2>/dev/null; cd -- '{s['linux']}' || exit 1; "


HARD_DENY_CMDS = {'curl', 'wget', 'ssh', 'scp', 'sftp', 'sudo', 'su', 'doas', 'pkexec', 'gh', 'nc', 'ncat', 'netcat', 'telnet', 'ftp', 'rsync', 'socat', 'git-credential', 'chown', 'chmod', 'mount', 'dd'}
HARD_DENY_RE = re.compile(r'(^|[\s;&|(`\'"=])(' + '|'.join(sorted(HARD_DENY_CMDS)) + r')(?=$|[\s;&|)`\'"])|(^|[\s\'"=:,])~|\$\{?HOME|(^|[\s\'"=:,<>])/(mnt|etc|root|proc|home|run|var|tmp)\b|(?<![A-Za-z0-9_-])\.(ssh|config|aws|gnupg)\b|\.git-credentials|'
                          r'\.git/config|\.git/hooks|\.local-worker|\bpython3?\b[^|;&]*\s-[A-Za-z]*c\b|\s-m\s*http|\bgit\b[^|;&]*\s(push|remote|config|fetch|pull|clone|credential|submodule|filter-branch)\b', re.I)
SECRET_PATH = ('.git', '.local-worker', '.ssh', '.config', '.git-credentials', '.aws', '.netrc', '.gnupg', '.docker', '.kube', '.npmrc', '.nuget')
BUILD_DIRS = ('bin', 'obj', 'node_modules', 'TestResults', 'coverage', 'dist', '.vite')


def hard_denied(cmd):
    return not isinstance(cmd, str) or HARD_DENY_RE.search(cmd) is not None or any(ord(c) < 32 and c not in '\t' for c in cmd)


def shell_words(cmd):
    """Conservative tokenizer: returns segments [{'argv': [...], 'glob': [...], 'redir': [(op, target)]}] split on single '|'. Raises ValueError on anything else
    (; & && || $ ` \\ ( ) { } ! # newline, here-documents, process substitution, unterminated quotes)."""
    segs, words, globs, redir = [], [], [], []
    cur, has, g, pend, i, n = '', False, False, None, 0, len(cmd)
    def flush():
        nonlocal cur, has, g, pend
        if not has: return
        if pend: redir.append((pend, cur)); pend = None
        else: words.append(cur); globs.append(g)
        cur, has, g = '', False, False
    while i < n:
        c = cmd[i]
        if c == "'":
            j = cmd.find("'", i + 1)
            if j < 0: raise ValueError('unterminated quote')
            cur += cmd[i + 1:j]; has = True; i = j + 1; continue
        if c == '"':
            j = cmd.find('"', i + 1)
            if j < 0: raise ValueError('unterminated quote')
            q = cmd[i + 1:j]
            if re.search(r'[$`\\!]', q): raise ValueError('$, backtick, backslash or ! inside double quotes')
            cur += q; has = True; i = j + 1; continue
        if c in ' \t': flush(); i += 1; continue
        if c == '|':
            if cmd[i + 1:i + 2] == '|': raise ValueError('|| is not allowed')
            flush()
            if pend or not words: raise ValueError('empty pipeline segment')
            segs.append({'argv': words, 'glob': globs, 'redir': redir}); words, globs, redir = [], [], []; i += 1; continue
        if c in '<>':
            fd = ''
            if has and not g and cur in ('1', '2') and cmd[i - 1] == cur: fd, cur, has = cur, '', False
            flush()
            if pend: raise ValueError('redirection without target')
            if cmd[i:i + 2] in ('<<', '<(', '>(', '<>', '>|'): raise ValueError('here-documents, process substitution and clobber are not allowed')
            op = fd + ('>>' if cmd[i:i + 2] == '>>' else c); i += len(op) - len(fd)
            if cmd[i:i + 2] in ('&1', '&2') and c == '>': redir.append((op + cmd[i:i + 2], None)); i += 2; continue
            pend = op; continue
        if c in ';&()`$\\{}!#\n\r' or ord(c) < 32 or unicodedata.category(c) in ('Cc', 'Cf', 'Zl', 'Zp', 'Co', 'Cs', 'Cn') or (c.isspace()): raise ValueError(f'character {c!r} is not allowed')
        if c == '~' and not has: raise ValueError('~ is not allowed')
        if c in '*?[]': g = True
        cur += c; has = True; i += 1
    flush()
    if pend: raise ValueError('redirection without target')
    if not words: raise ValueError('empty command')
    segs.append({'argv': words, 'glob': globs, 'redir': redir})
    return segs


def bad_word(w, glob=False):
    if w == '/dev/null': return None
    if re.search(r'(^|[=:,])[/~]', w) or re.match(r'^-[A-Za-z0-9]+/', w): return f'{w!r}: absolute or home paths are not allowed'
    comps = re.split(r'[/=:,]', w)
    if '..' in comps: return f'{w!r}: .. is not allowed'
    if any(c.lower().rstrip('. ') in SECRET_PATH for c in comps): return f'{w!r}: protected location'
    if glob and any(c.startswith('.') or c.startswith('[') for c in comps): return f'{w!r}: a wildcard that can reach hidden paths'
    return None


def _git_rule(s, a):
    sub = a[1] if len(a) > 1 else ''
    if sub in ('status', 'diff', 'log', 'show'):
        return None if not any(x.startswith(('--output', '--ext-diff', '--textconv', '-c', '--exec', '--git-dir', '--work-tree')) and x not in ('-c', '--cc') for x in a[2:]) else 'git option not allowed'
    if sub == 'add':
        paths = [x for x in a[2:] if x != '--']
        return None if paths and all(not x.startswith('-') and allowed_write(s, x) for x in paths) else 'git add takes only explicit paths on the task allow-list'
    if sub == 'commit':
        rest, k = a[2:], 0
        while k < len(rest):
            if rest[k] == '-m' and k + 1 < len(rest): k += 2; continue
            if rest[k] in ('-q', '--quiet'): k += 1; continue
            return 'git commit allows only -m <message> and -q'
        return None if '-m' in rest else 'git commit needs -m <message>'
    if sub == 'restore': return None if all(x in ('--staged', '--worktree', '--') or not x.startswith('-') for x in a[2:]) and len(a) > 2 else 'git restore [--staged] -- <paths> only'
    if sub == 'checkout': return None if len(a) > 3 and a[2] == '--' and not any(x.startswith('-') for x in a[3:]) else 'only git checkout -- <paths>'
    if sub == 'branch': return None if a[2:] == ['--show-current'] else 'only git branch --show-current'
    return f'git {sub} is not allowed (status, diff, log, show, add, commit, restore, checkout --, branch --show-current)'


def _cmd_rule(s, a):
    c = a[0]
    if c in ('ls', 'cat', 'head', 'tail', 'wc', 'grep', 'diff', 'pwd'): return None
    if c == 'rg': return None if not any(x.startswith(('--pre', '-z', '--search-zip')) for x in a) else 'rg --pre/--search-zip not allowed'
    if c == 'sort': return None if not any(x.startswith(('--compress', '-o', '--output')) for x in a) else 'sort output/compress options not allowed'
    if c == 'find': return None if not any(x in ('-exec', '-execdir', '-ok', '-okdir', '-delete') or x.startswith(('-fprint', '-fls')) for x in a) else 'find -exec/-delete/-fprint not allowed'
    if c == 'sed':
        opts = [x for x in a[1:] if x.startswith('-')]; scripts = [x for x in a[1:] if not x.startswith('-')][:1]
        if any(o not in ('-n', '-E', '-r') for o in opts): return 'sed: only -n/-E (never -i)'
        return None if scripts and re.fullmatch(r's/[^/]*/[^/]*/[gI0-9]*|[0-9]+(,[0-9]+)?p', scripts[0]) else 'sed: only s/a/b/[g] or N,Mp scripts'
    if c == 'node': return _node_rule(a)
    if c == 'npm':
        sub = a[1] if len(a) > 1 else ''
        if sub in ('test', 't', 'run', 'run-script'): return None
        if sub in ('ci', 'install', 'i') and '--offline' in a and not any(x.startswith(('--prefer-', '--registry', '--userconfig', '--globalconfig')) for x in a): return None   # review M1: precedence fixed
        return 'npm: only test, run <script>, ci/install --offline (ask the owner for /run otherwise)'
    if c == 'npx': return 'npx is not allowed (it can fetch and run packages); use npm test / npm run <script>'
    if c == 'dotnet': return _dotnet_rule(s, a)
    if c in ('python3', 'python'):
        if len(a) > 2 and a[1] == '-m' and a[2] in ('pytest', 'unittest'): return None
        return None if len(a) > 1 and not a[1].startswith('-') and a[1].endswith('.py') else 'python3: only <script.py> or -m pytest|unittest'
    if c == 'pytest': return None
    if c == 'bash': return pg_wrapper_args_error(a[2:]) if len(a) >= 2 and a[1] == PG_WRAPPER else f'bash: only {PG_WRAPPER} is allowed (the fixed local PostgreSQL test entry)'
    if c == 'git': return _git_rule(s, a)
    if c == 'mkdir': return None if all(x == '-p' or not x.startswith('-') for x in a[1:]) and len(a) > 1 else 'mkdir [-p] <dirs>'
    if c in ('cp', 'mv'):
        ps = [x for x in a[1:] if not x.startswith('-')]
        if any(x.startswith('-') and x not in ('-f', '-v', '-n', '-p') for x in a[1:]) or len(ps) < 2: return f'{c}: options -f -v -n -p only, source and target needed'
        if not allowed_write(s, ps[-1]) or (c == 'mv' and not all(allowed_write(s, x) for x in ps[:-1])): return f'{c}: the target (and for mv the sources) must be on the task allow-list'
        return None
    if c == 'rm':
        ps = [x for x in a[1:] if not x.startswith('-')]; rec = any(x.startswith('-') and 'r' in x.lower() for x in a[1:])
        if any(x.startswith('-') and x not in ('-f', '-r', '-rf', '-fr', '-R', '-v') for x in a[1:]) or not ps: return 'rm: options -f -r only, explicit paths needed'
        build = lambda x: any(p in BUILD_DIRS for p in x.strip('/').split('/'))
        return None if all(x not in ('.', '', '*') and (build(x) or (not rec and allowed_write(s, x))) for x in ps) else 'rm: only allowed files, or build output directories (bin, obj, node_modules, TestResults, ...)'
    return None if False else f'{c} is not on the auto-allow list'


NODE_DENY = ('-e', '--eval', '-p', '--print', '-r', '--require', '--import', '--loader', '--experimental-loader', '-i', '--interactive', '--inspect', '--env-file', '--test-reporter',
             '--test-reporter-destination', '--experimental', '--watch', '--openssl-config', '--icu-data-dir', '--snapshot', '--build-snapshot', '-C', '--conditions', '--input-type')
NODE_FLAGS = ('--test', '--test-only', '--no-warnings', '--trace-warnings', '--enable-source-maps', '--test-name-pattern', '--test-skip-pattern', '--test-concurrency', '--test-timeout')


def _node_rule(a):
    """Review M1: node <script> [args] or node --test [paths]; node options only from NODE_FLAGS (before the script), never an eval, loader, import, require, inspect, env-file or reporter."""
    if len(a) < 2: return 'node: a script or --test is required (no REPL)'
    script = False
    for x in a[1:]:
        if x.startswith('-') and any(x == d or x.startswith(d + '=') or (d.startswith('--') and x.startswith(d)) or (len(d) == 2 and x.startswith(d)) for d in NODE_DENY):
            return 'node: no eval/print/require/import/loader/inspect/env-file/reporter flags'
        if script: continue
        if x.startswith('-'):
            if x.split('=', 1)[0] not in NODE_FLAGS: return f'node: option {x.split("=", 1)[0]} is not allowed'
        elif '--test' not in a: script = True   # node stops parsing its own options at the script; later words are the script's arguments
    return None


DOTNET_FILTER = re.compile(r'[A-Za-z0-9_.,=~:-]{1,200}')


def _dotnet_rule(s, a):
    """Review M1: only dotnet --info|--version|--list-sdks or build|test --no-restore [-c Debug|Release] [--filter <safe>] [--no-build] [-v q|m|n] <one path in the workdir>;
    never -p:/-property:/-t:/-target:/-bl/-m:/--source/--runtime/--configfile/-logger or any other argument (MSBuild property and target injection)."""
    sub = a[1] if len(a) > 1 else ''
    if sub in ('--info', '--version', '--list-sdks') and len(a) == 2: return None
    if sub not in ('build', 'test'): return f'dotnet {sub}: ask the owner to run it with /run (only build/test --no-restore are auto-allowed)'
    rest, k, paths, seen = a[2:], 0, [], set()
    while k < len(rest):
        x = rest[k]
        if x in ('--no-restore', '--no-build') and x not in seen: seen.add(x); k += 1; continue
        if x == '-c' and k + 1 < len(rest) and rest[k + 1] in ('Debug', 'Release') and x not in seen: seen.add(x); k += 2; continue
        if x == '-v' and k + 1 < len(rest) and rest[k + 1] in ('q', 'm', 'n') and x not in seen: seen.add(x); k += 2; continue
        if x == '--filter' and sub == 'test' and k + 1 < len(rest) and DOTNET_FILTER.fullmatch(rest[k + 1]) and x not in seen: seen.add(x); k += 2; continue
        if x.startswith(('-', '/')) or not SAFE_REL.fullmatch(x) or ':' in x: return f'dotnet {sub}: argument {x!r} is not allowed (no -p:/-t:/-bl/--source/--runtime/--configfile; only -c, --filter, --no-build, -v and one path)'
        paths.append(x); k += 1
    if '--no-restore' not in seen: return f'dotnet {sub} needs --no-restore (restore uses the network: ask the owner to run /run dotnet restore)'
    if len(paths) != 1: return f'dotnet {sub}: exactly one project, solution or directory path in the workdir is required'
    real_root = os.path.realpath(s['cwd']); r = os.path.realpath(os.path.join(s['cwd'], paths[0]))
    if not r.startswith(real_root + os.sep): return f'dotnet {sub}: the path must resolve inside the workdir'
    return None


def bash_decision(s, cmd):
    """Supervised Bash guard, FAIL CLOSED: auto-allow only simple allow-listed commands; hard-deny network, privilege, secret and outside paths; anything else -> ask the owner (/run)."""
    if cmd == PUSH_CMD: return True, ''   # the ONE model-requestable push: exactly this word, no arguments; rewritten by the hook to `<python> <this console> --push --workdir <clone>`
    if not isinstance(cmd, str) or not cmd.strip(): return False, 'empty command'
    if hard_denied(cmd): return False, 'HARD-DENIED (network, privilege, credentials, git remote/config, or a path outside the workdir); not available even through /run'
    try: segs = shell_words(cmd)
    except ValueError as exc: return False, f'not a simple command ({exc}); ask the owner to run it with /run <command>'
    for seg in segs:
        a = seg['argv']
        if '/' in a[0] or '=' in a[0]: return False, 'the command must be a bare allow-listed name (no paths, no variable assignments)'
        skip = {k + 1 for k, x in enumerate(a) if a[0] == 'git' and x == '-m'}
        for k, (w, gl) in enumerate(zip(a, seg['glob'])):
            if k in skip: continue
            why = bad_word(w, gl)
            if why: return False, why
        for op, tgt in seg['redir']:
            if tgt is None: continue
            if op.endswith('<'):
                why = bad_word(tgt)
                if why: return False, why
            elif tgt != '/dev/null' and not allowed_write(s, tgt): return False, f'redirection target {tgt!r} must be /dev/null or on the task allow-list'
        why = _cmd_rule(s, a)
        if why: return False, why + '; ask the owner to run it with /run <command> if it is needed'
    return True, ''


def is_pg_wrapper_command(cmd):
    """Review L1: the long timeout applies only to ONE plain segment `bash <wrapper> <args>` written exactly (single spaces, no quotes, pipes or redirections)."""
    try: segs = shell_words(cmd)
    except ValueError: return False
    return len(segs) == 1 and not segs[0]['redir'] and segs[0]['argv'][:2] == ['bash', PG_WRAPPER] and cmd == ' '.join(segs[0]['argv'])


async def supervised_guard_async(s, data):
    out = await worker_guard_async(s, data)
    if out == {} and isinstance(data, dict) and data.get('tool_name') == 'Bash':
        inp = dict(data['tool_input']); orig = inp['command']
        if orig == PUSH_CMD: orig = f"'{sys.executable}' '{Path(__file__).resolve()}' --push --workdir '{s['linux']}'"
        inp['command'] = bash_prefix(s) + orig; inp['timeout'] = PG_TIMEOUT_MS if is_pg_wrapper_command(orig) else 600000
        return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'allow', 'updatedInput': inp}}
    return out


def run_owner(s, cmd, out_limit=8000):
    # /run: the owner's explicit approval of one command; still refuses the hard-deny set; bash -c inside the workdir, secrets scrubbed, 600 s timeout
    if hard_denied(cmd): raise RuntimeError('HARD-DENIED even for /run (network, privilege, credentials, git remote/config, outside paths)')
    try: rc, out = run_argv(s, ['bash', '--noprofile', '--norc', '-c', cmd], 600)
    except subprocess.TimeoutExpired: rc, out = 124, 'TIMEOUT after 600s'
    if len(out) > out_limit: out = '[... truncated ...]\n' + out[-out_limit:]
    return rc, f'$ {cmd}\nexit={rc}\n{out}'


def supervised_finish(s):
    try: base, allowed = kit_scope(s['cwd'], s['task'])
    except RuntimeError as exc: return False, str(exc)
    if (base, allowed) != (s['base'], s['allowed']): return False, 'REFUSED: the kit scope changed during the session'
    fin = s['finish'] or 'scripts/ops/local-worker/finish.sh'
    rc, out = run_argv(s, ['bash', fin, '--dir', s['linux']], 600)
    return rc == 0, out


def supervised_system_prompt(s):
    return ('Supervised HASM Local worker (the owner watches this session). Tool restrictions are application guards, not a sandbox. You can read inside the workdir and '
            'write ONLY these allowed paths: ' + ', '.join(s['allowed']) + '. Bash runs only simple allow-listed commands (node, npm test/run, dotnet build/test --no-restore, '
            'python3 -m pytest, git status/diff/log/show/add/commit, ls, cat, grep, find, ...) in the workdir; PostgreSQL integration tests only through the fixed entry `bash scripts/test-pg/local-pg-test.sh --class <Class> [--expect <Class>=<N>]` (class-exact, strict: any skipped or failed test fails; analyse the printed failures, fix, rerun; `--list` shows the classes); no network, no credentials. To publish your validated work run exactly the word `hasm-push` (Bash, no arguments; it refuses unless docs/evidence/<task>/VALIDATION.md records `Validated HEAD: <40-hex>` of an ancestor commit and only that evidence folder changed after it); raw git push stays denied. If a needed command is refused, '
            'ask the owner to run it with /run. Never read or print secrets. Never claim a test passed unless you saw its output.\n\n' + s['brief'])
AUTOCONTINUE_PROMPT = ('Continue with the next eligible task in .local-worker/TASK.md (build, test, fix defects, update documentation, commit each deliverable). If a task is blocked on an owner decision or a missing dependency, '
                       'record it in the evidence NEEDS file and continue with the next task. When every task is complete or blocked, finish the metrics file and end your final message with the single line ALL_TASKS_COMPLETE.')


def recoverable_result(subtype, supervised, auto_left):
    """The SDK ended the turn only because it used its turn allowance (error_max_turns): the workspace and the conversation are intact, so an unattended supervised session continues (each recovery uses one auto-continue). Every other error stays fatal."""
    return bool(supervised) and auto_left > 0 and subtype == 'error_max_turns'


RECOVER_PROMPT = ('The previous turn ended because the SDK turn allowance for one turn was used up, not because of an error. Your workspace and commits are intact. Check `git status` and `git log --oneline -5`, then continue exactly where you stopped '
                  'with the current task of .local-worker/TASK.md (commit finished work first). Same rules; end your final message with the single line ALL_TASKS_COMPLETE when everything is complete or blocked.')


def autocontinue_decision(left, text, tools_used, idle):
    """(continue, reason, new_idle): unattended continuation policy. Stops on the completion marker, after two consecutive turns without any tool use, or when the allowance is used up."""
    if 'ALL_TASKS_COMPLETE' in str(text): return False, 'ALL_TASKS_COMPLETE', 0
    idle = 0 if tools_used else idle + 1
    if idle >= 2: return False, 'two idle turns in a row', idle
    if left <= 0: return False, 'autocontinue allowance used up', idle
    return True, 'continue', idle


NO_PROGRESS_DEFAULT = 8   # PR-779 review L7: consecutive turns (recovery and tool-using turns included) with an unchanged progress marker before auto-continue stops


def _sha(b): import hashlib; return hashlib.sha256(b.encode('utf-8', 'replace') if isinstance(b, str) else b).hexdigest()[:16]


DIFF_HASH_CAP = 64 * 1024 * 1024   # bytes of `git diff` hashed per turn (streamed; never held in memory)


def stream_hash(s, argv, timeout, cap=DIFF_HASH_CAP):
    """(rc, short sha256) of the stdout of an argv command (env -i, scrubbed, no shell, stderr discarded), streamed in 64 KiB chunks; at most cap bytes are hashed, then the
    process is stopped and the digest marks the cut (rc 0). A timeout kills the process (rc != 0, so no marker)."""
    import hashlib, threading
    cmd, env = _cmd_env(s, argv, True)
    p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, stdin=subprocess.DEVNULL, shell=False, env=env)
    timer = threading.Timer(timeout, p.kill); timer.start(); h, n, cut = hashlib.sha256(), 0, False
    try:
        while not cut:
            b = p.stdout.read(65536)
            if not b: break
            take = b[:cap - n]; h.update(take); n += len(take); cut = n >= cap
        if cut: p.kill(); h.update(b'|capped')
        rc = p.wait()
    finally:
        timer.cancel(); p.stdout.close()
    return (0 if cut else rc), h.hexdigest()[:16]


def progress_marker(s, timeout=60, diff_cap=DIFF_HASH_CAP):
    """Git-only progress marker of the supervised workdir, or None when git fails (None NEVER counts as progress). argv arrays through run_argv (no shell, env -i,
    secrets scrubbed, the same git_argv options as /commit): HEAD, a hash of `status --porcelain=v1 -z`, a hash of the full diff against HEAD (an edit of an already
    modified or staged file changes it; this is a superset of `diff --numstat`), plus the count of files under docs/evidence. Re-editing an UNTRACKED file is not
    visible (git-only by design). Never raises."""
    try:
        parts = []
        for argv in (('rev-parse', '--verify', '-q', 'HEAD'), ('status', '--porcelain=v1', '-z', '--untracked-files=all')):
            rc, out = run_argv(s, git_argv(*argv), timeout, clean=True)
            if rc != 0: return None
            parts.append(out.strip() if argv[0] == 'rev-parse' else _sha(out))
        if not re.fullmatch(r'[0-9a-f]{40,64}', parts[0]): return None
        rc, dh = stream_hash(s, git_argv('diff', 'HEAD', '--no-ext-diff', '--no-textconv', '--no-color', '--binary'), timeout, diff_cap)
        if rc != 0: return None
        parts.append(dh)
        docs = os.path.join(s['cwd'], 'docs'); ev = os.path.join(docs, 'evidence')
        parts.append(str(sum(len(f) for _, _, f in os.walk(ev)) if os.path.isdir(ev) and not os.path.islink(docs) and not os.path.islink(ev) else 0))
        return '|'.join(parts)
    except Exception:
        return None


def progress_step(prev, marker, stalled, limit):
    """(new_prev, new_stalled, stop). Progress only when both markers are known and differ; an unknown marker (git failure) counts as NO progress and keeps prev."""
    progress = marker is not None and prev is not None and marker != prev
    stalled = 0 if progress else stalled + 1
    stop = stalled >= limit
    return (marker if marker is not None else prev), stalled, stop


def runtime_exceeded(t0, hours, now):
    return hours is not None and now - t0 >= hours * 3600


def record_stop(s, reason):
    """Writes the stop reason to <workdir>/.local-worker/STOP_REASON (console-side, never a model tool; .local-worker is excluded from git). Refuses a symlinked directory or file."""
    try:
        lw = os.path.join(s['cwd'], '.local-worker')
        if os.path.islink(lw) or os.path.realpath(lw) != os.path.join(os.path.realpath(s['cwd']), '.local-worker'): return False
        import stat
        fd = os.open(os.path.join(lw, 'STOP_REASON'), os.O_WRONLY | os.O_CREAT | getattr(os, 'O_NOFOLLOW', 0) | getattr(os, 'O_NDELAY', 0), 0o644)   # O_NDELAY: a FIFO never waits for a reader
        try:
            st = os.fstat(fd)
            if not stat.S_ISREG(st.st_mode) or st.st_nlink != 1: return False   # no FIFO, device or hard link to another file
            os.ftruncate(fd, 0); os.write(fd, f'{time.strftime("%Y-%m-%dT%H:%M:%S%z")} {reason}\n'.encode('utf-8'))
        finally:
            os.close(fd)
        return True
    except OSError:
        return False


def _one_line(v, n=140):
    t = ' '.join(str(v).split())
    return t if len(t) <= n else t[:n - 3] + '...'


def describe_tool_use(b, tools_allowed):
    """Display line for a tool request. In the tool-free pilot every tool request is unexpected; in worker/supervised mode a request is normal (the PreToolUse guard decides), so it is shown as a request, never as a denial."""
    name = getattr(b, 'name', '?')
    if not tools_allowed: return f'[Unexpected tool request denied: {name}]'
    inp = getattr(b, 'input', None) or {}
    what = inp.get('command') or inp.get('file_path') or inp.get('pattern') or inp.get('path') or ''
    return f'[tool request: {name}{(" " + _one_line(what)) if what else ""}]'


def describe_tool_result(b):
    """Display line for a tool result: only an error result is shown (a guard denial arrives as an error result carrying the guard's reason); a successful result stays silent."""
    if not getattr(b, 'is_error', False): return ''
    c = getattr(b, 'content', '')
    if isinstance(c, list): c = ' '.join(str(x.get('text', '')) if isinstance(x, dict) else str(x) for x in c)
    return f'[tool refused or failed: {_one_line(c)}]'


# ---- interactive launch helpers: initial prompt without a pipe, session id for --resume, collapsed repeated refusals ----
MAX_INITIAL_PROMPT = 32768
SESSION_ID_RE = re.compile(r'[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}')   # the SDK session id is a UUID; anything else (leading dash, option-like text) is refused on save and on read

def read_initial_prompt(path):
    """Text of --initial-prompt-file (a regular file opened WITHOUT following a symlink, bounded read of at most 32 KiB, UTF-8), control sequences removed per line, newlines kept. Raises RuntimeError (fail closed). A line starting with / is sent to the model as plain text, never run as a console command."""
    try:
        flags = os.O_RDONLY | getattr(os, 'O_NOFOLLOW', 0) | getattr(os, 'O_NDELAY', 0)   # no symlink; a FIFO never waits for a writer
        fd = os.open(path, flags)
        try:
            import stat
            if not stat.S_ISREG(os.fstat(fd).st_mode): raise RuntimeError('REFUSED: --initial-prompt-file must be a regular file (no symlink)')
            with os.fdopen(fd, 'rb', closefd=False) as f: raw = f.read(MAX_INITIAL_PROMPT + 1)
        finally: os.close(fd)
    except OSError as exc: raise RuntimeError(f'REFUSED: --initial-prompt-file unreadable or a symlink: {exc.__class__.__name__}')
    if len(raw) > MAX_INITIAL_PROMPT: raise RuntimeError(f'REFUSED: --initial-prompt-file is larger than {MAX_INITIAL_PROMPT} bytes')
    lines = []
    for ln in re.split(r'\r\n|\n|\r', raw.decode('utf-8', 'replace')):
        st = ControlStripper(); t = st.feed(ln); st.finish(); lines.append(t.replace('\r', ''))
    text = '\n'.join(lines).strip()
    if not text: raise RuntimeError('REFUSED: --initial-prompt-file is empty')
    return text

def _session_file(s): return os.path.join(s['cwd'], '.local-worker', 'SESSION_ID')

def save_session_id(s, sid):
    """Console-side record of the SDK session id (never a model tool; .local-worker is excluded from git). Refuses a symlinked directory or file. Returns bool."""
    try:
        if not SESSION_ID_RE.fullmatch(str(sid)): return False
        lw = os.path.join(s['cwd'], '.local-worker')
        if os.path.islink(lw) or os.path.realpath(lw) != os.path.join(os.path.realpath(s['cwd']), '.local-worker'): return False
        fd = os.open(_session_file(s), os.O_WRONLY | os.O_CREAT | os.O_TRUNC | getattr(os, 'O_NOFOLLOW', 0), 0o600)
        with os.fdopen(fd, 'w') as f: f.write(str(sid) + '\n')
        return True
    except OSError: return False

def load_session_id(s):
    try:
        f = _session_file(s)
        if os.path.islink(f): return None
        v = open(f).read().strip()
        return v if SESSION_ID_RE.fullmatch(v) else None
    except OSError: return None

class RepeatCollapser:
    """Consecutive identical display lines (e.g. the same guard refusal) are printed once; the rest are counted and one summary line is printed when the run ends. Display only: every denial stays effective and audited at the guard."""
    def __init__(self): self.prev = None; self.n = 0
    def flush(self):
        if self.n: print(f'[previous line repeated {self.n} more time{"s" if self.n != 1 else ""}]')
        self.prev = None; self.n = 0
    def show(self, line):
        if line == self.prev: self.n += 1; return
        self.flush(); print(line); self.prev = line


# ---- terminal-control hygiene (flood fix): escape sequences are never user input -------------------------------------
STDIN_FD = 0
def _stdin_is_tty():
    try: return os.isatty(STDIN_FD)
    except OSError: return False

class ControlStripper:
    """Stateful, split-safe filter that discards terminal control sequences (CSI incl. cursor-position replies, device
    attributes, focus and bracketed-paste markers; OSC/DCS/APC/PM/SOS strings; other ESC pairs; C0/C1 controls except TAB/LF/CR)
    and keeps the printable text. Purely local: no I/O, no SDK. One stripper serves ONE line: finish() drops an unterminated
    sequence (counted) and a sequence never spans a line. An over-long sequence is dropped whole until its terminator or the end of the line."""
    def __init__(self): self.state = 'n'; self.dropped = 0; self.cuts = []; self.emitted = 0
    def _cut(self, out): self.dropped += 1; self.cuts.append(self.emitted + len(out))
    def feed(self, text):
        out = []
        for ch in text:
            o = ord(ch)
            if self.state == 'n':
                if ch == '\x1b': self.state = 'e'
                elif o == 0x9b: self.state = 'c'
                elif o in (0x90, 0x9d, 0x9e, 0x9f, 0x98): self.state = 's'
                elif ch in '\t\n\r' or (o >= 0x20 and o != 0x7f and not 0x80 <= o <= 0x9f): out.append(ch)
                else: self._cut(out)
            elif self.state == 'e':
                if ch == '[': self.state = 'c'
                elif ch in ']PX^_': self.state = 's'
                elif 0x20 <= o <= 0x2f: self.state = 'i'
                else: self.state = 'n'; self._cut(out)
            elif self.state == 'c':
                if 0x40 <= o <= 0x7e: self.state = 'n'; self._cut(out)
            elif self.state == 'i':
                if not 0x20 <= o <= 0x2f: self.state = 'n'; self._cut(out)
            elif self.state == 's':
                if ch == '\x07' or o == 0x9c: self.state = 'n'; self._cut(out)
                elif ch == '\x1b': self.state = 'x'
            elif self.state == 'x':
                if ch == '\\': self.state = 'n'; self._cut(out)
                else: self.state = 'e' if ch != '\x1b' else 'x'
        self.emitted += len(out)
        return ''.join(out)
    def finish(self):
        if self.state != 'n': self.state = 'n'; self._cut([])

_ORPHAN_CPR = re.compile(r'(?:\[?\d{1,4};\d{1,4}R)+')
def finish_line(st, text):
    """(cleaned text, ignored count) for one line already fed to its stripper. A slash command whose token was altered by
    removing control bytes inside it (/fin<ESC[A>ish) is refused (empty) and counted, never executed."""
    st.finish(); delta = st.dropped
    text = text.replace('\r', '')
    if text.strip().startswith('/') and any(0 < c < len(text) and not text[c - 1].isspace() and not text[c].isspace() for c in st.cuts): return '', delta + 1
    text = text.strip()
    if _ORPHAN_CPR.fullmatch(text): return '', delta + 1
    return text, delta
def clean_line_info(raw):
    st = ControlStripper(); return finish_line(st, st.feed(raw))
def clean_line(raw): return clean_line_info(raw)[0]

class PipeTerminal:
    """Non-TTY input: plain line reader, no prompt_toolkit rendering, so no cursor-position queries and no spinning on EOF.
    Same prompt_async interface as PromptSession. Lines are split FIRST, then each line is sanitised independently (split-safe
    within a line only); EOF is sticky; `ignored` counts every dropped sequence, refused command and over-long line."""
    MAX_LINE = 65536
    def __init__(self, fd=None):
        self.fd = STDIN_FD if fd is None else fd; self.q = None; self.eof = False; self.started = False; self.ignored = 0
        self.st = ControlStripper(); self.cur = ''; self.discard = False
    def _start(self):
        import codecs, threading
        loop = asyncio.get_running_loop(); self.q = asyncio.Queue(); dec = codecs.getincrementaldecoder('utf-8')('replace')
        def put(x): loop.call_soon_threadsafe(self.q.put_nowait, x)
        def run():
            while True:
                try: chunk = os.read(self.fd, 4096)
                except OSError: chunk = b''
                if not chunk:
                    for line in self.buf_feed(dec.decode(b'', True) + '\n'): put(line)
                    put(None); return
                for line in self.buf_feed(dec.decode(chunk)): put(line)
        threading.Thread(target=run, daemon=True).start(); self.started = True
    def _end(self):
        st, text, over = self.st, self.cur, self.discard
        self.st = ControlStripper(); self.cur = ''; self.discard = False
        if over: return None
        text, d = finish_line(st, text); self.ignored += d
        return text or None
    def buf_feed(self, text):
        lines = []; parts = re.split(r'\r\n|\n|\r', text)
        for i, part in enumerate(parts):
            if not self.discard:
                self.cur += self.st.feed(part)
                if len(self.cur) > self.MAX_LINE: self.discard = True; self.cur = ''; self.ignored += 1
            if i < len(parts) - 1:
                line = self._end()
                if line: lines.append(line)
        return lines
    async def prompt_async(self, label=None, bottom_toolbar=None, refresh_interval=None):
        if self.eof: raise EOFError
        if not self.started: self._start()
        x = await self.q.get()
        if x is None: self.eof = True; raise EOFError
        return x
# ---- end supervised mode


def worker_guard(w, data):
    ok, why = worker_decision(w, data)
    if ok: return {}
    return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': why}}


async def worker_guard_async(w, data):
    # never blocks the event loop and never waits longer than HOOK_BUDGET_S; a timeout DENIES (fail closed)
    loop = asyncio.get_running_loop()
    try: return await asyncio.wait_for(loop.run_in_executor(None, worker_guard, w, data), timeout=HOOK_BUDGET_S)
    except Exception: return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': 'the policy decision timed out (fail closed)'}}


def worker_system_prompt(w):
    return ('Delegated worker of the HASM Local SDK. Tool restrictions are application guards, not a sandbox. Work only inside the reservation worktree. You have no shell and no git: edit files only; '
            'the console commits your allowed changes with this trailer, built by the broker: ' + w['trailer'] + '\n\n' + w['brief'])


def usage_tokens(msg):
    u = getattr(msg, 'usage', None)
    if isinstance(u, dict): return int(u.get('input_tokens', 0) or 0) + int(u.get('output_tokens', 0) or 0)
    return 0


def worker_checkpoint(w, tokens, cost, final=False):
    # verifier check-diff + fence check, push of the reservation branch only, broker checkpoint with cumulative cost facts; the [LOCAL-SYNC] text is written to a file for the owner
    rc0, c0 = sdk_call('commit', '--reservation-b64', w['b64'], '--message', 'final' if final else 'checkpoint')   # the broker stages ONLY verifier-allowed paths and adds the fencing trailer
    if rc0 != 0 and c0.get('refused'): return False, {'ok': False, 'error': f'commit refused: {c0.get("refused")}', 'sync_text': ''}
    rc, d = sdk_call('checkpoint', '--reservation-b64', w['b64'], '--push', '--cost-tokens', str(int(tokens)), '--cost-usd', str(float(cost or 0)), '--tests', 'final checkpoint' if final else 'periodic checkpoint')
    try:
        out = ROOT / 'sync'; out.mkdir(parents=True, exist_ok=True)
        (out / f'{w["rid"]}-{int(time.time())}.txt').write_text(d.get('sync_text', ''), encoding='utf-8')
    except OSError: pass
    return rc == 0 and d.get('ok'), d


async def pilot(args):
    from prompt_toolkit import PromptSession
    from prompt_toolkit.patch_stdout import patch_stdout
    from claude_agent_sdk import (ClaudeSDKClient, ClaudeAgentOptions, HookMatcher,
                                  AssistantMessage, TextBlock, ToolUseBlock, ResultMessage)
    try:
        from claude_agent_sdk import UserMessage, ToolResultBlock
    except ImportError:   # older SDK: tool results are not displayed, tool requests still are
        UserMessage = ToolResultBlock = None
    if not os.environ.get('ANTHROPIC_API_KEY'):
        raise RuntimeError('ANTHROPIC_API_KEY missing')
    if not _stdin_is_tty(): os.environ.setdefault('PROMPT_TOOLKIT_NO_CPR', '1')   # never send ESC[6n when input is not a terminal
    wctx = worker_setup(args) if args.worker else None   # fails closed; registers this slot with the broker
    sctx = supervised_setup(args) if getattr(args, 'supervised', False) else None   # fails closed; no broker, no lock
    cwd = ROOT / 'streaming-pilot-v06' if wctx is None else Path(wctx['cwd'])
    if sctx is not None: cwd = Path(sctx['cwd'])
    elif wctx is None: cwd.mkdir(parents=True, exist_ok=True)
    tools = WORKER_TOOLS + ['Bash'] if sctx is not None else [] if wctx is None else WORKER_TOOLS
    async def guard(data, tool_use_id, context):
        if sctx is not None: return await supervised_guard_async(sctx, data)
        return deny_tool(data, tool_use_id, context) if wctx is None else await worker_guard_async(wctx, data)
    resume_id = None
    if getattr(args, 'resume', False):
        resume_id = load_session_id(sctx)
        if not resume_id: raise RuntimeError('REFUSED: --resume found no saved session id in <workdir>/.local-worker/SESSION_ID (start a normal console first)')
    initial = read_initial_prompt(args.initial_prompt_file) if getattr(args, 'initial_prompt_file', None) else None
    options = ClaudeAgentOptions(
        model='sonnet', cwd=str(cwd), **({'resume': resume_id} if resume_id else {}), tools=tools, allowed_tools=tools, setting_sources=[],
        permission_mode='default', max_turns=(150 if sctx is not None else 60) if tools else 4, env=dict(PG_BASH_ENV) if sctx is not None else {},
        hooks={'PreToolUse': [HookMatcher(hooks=[guard], timeout=10)]},
        system_prompt=supervised_system_prompt(sctx) if sctx is not None else 'Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.' if wctx is None else worker_system_prompt(wctx),
        **budget_kwargs(args.budget))
    pending = deque()
    wake, closing, fault = asyncio.Event(), asyncio.Event(), asyncio.Event()
    tty_input = _stdin_is_tty()
    terminal = PromptSession() if tty_input else PipeTerminal()
    ignored = 0; last_notice = 0.0; collapse = RepeatCollapser()
    busy = interrupting = False
    sent = results = 0
    session = cost = started = None
    paused = False; tokens = 0; last_ckpt = None
    auto_left = getattr(args, 'autocontinue', 0) or 0; idle_turns = 0; turn_text = []; turn_tools = 0
    np_on = auto_on = sctx is not None and bool(auto_left); np_prev = progress_marker(sctx) if np_on else None; np_stalled = 0; t_run = time.monotonic()   # review L7: git-visible progress guard
    last = 'READY'
    budget_label = 'none' if args.budget is None else f'${args.budget:.2f} requested'

    def status():
        if fault.is_set(): return 'ERROR / STOPPED'
        if interrupting: return 'INTERRUPTING'
        if busy: return 'WORKING'
        if closing.is_set(): return 'CLOSING'
        if last.startswith('INTERRUPTED'): return 'IDLE / INTERRUPTED'
        return 'IDLE'

    def toolbar():
        elapsed = int(time.monotonic() - started) if busy and started is not None else 0
        amount = 'unknown' if cost is None else f'${cost:.4f}'
        slot = f' | SUPERVISED {sctx["task"]}' if sctx is not None else '' if wctx is None else f' | Slot {args.slot} {wctx["rid"]} {"PAUSED" if paused else "RUNNING"} ckpt={last_ckpt or "-"}'
        return f' {status()} | {elapsed}s | Queue: {len(pending)} | Results: {results}/{sent} | Last reported: {amount} | Cap: {budget_label}{slot} '

    def prompt_label():
        color = 'ansired' if fault.is_set() else 'ansiyellow' if busy else 'ansigreen'
        return [(color, 'HASM > ')]

    async with ClaudeSDKClient(options=options) as client:
        async def worker():
            nonlocal busy, interrupting, started, sent, results, session, cost, last, tokens, auto_left, idle_turns, turn_text, turn_tools, np_prev, np_stalled, auto_on
            while not closing.is_set() and not fault.is_set():
                await wake.wait(); wake.clear()
                while pending and not closing.is_set() and not fault.is_set() and not paused:
                    if args.budget is not None and cost is not None and cost >= args.budget:
                        pending.clear(); fault.set(); print('[Requested cap reached; no further prompts]'); return
                    prompt = pending.popleft()
                    busy = True; started = time.monotonic(); got_result = False
                    try:
                        turn_text = []; turn_tools = 0
                        await client.query(prompt)
                        sent += 1
                        print(f'[Message {sent} submitted]')
                        async for msg in client.receive_response():
                            if isinstance(msg, AssistantMessage):
                                for b in msg.content:
                                    if isinstance(b, TextBlock): collapse.flush(); print(b.text); turn_text.append(b.text)
                                    elif isinstance(b, ToolUseBlock): turn_tools += 1; collapse.show(describe_tool_use(b, tools_allowed=(wctx is not None or sctx is not None)))
                            elif UserMessage is not None and isinstance(msg, UserMessage) and isinstance(msg.content, list):
                                for b in msg.content:
                                    if isinstance(b, ToolResultBlock) and (line := describe_tool_result(b)): collapse.show(line)
                            elif isinstance(msg, ResultMessage):
                                collapse.flush()
                                if session is not None and msg.session_id != session:
                                    raise RuntimeError('Unexpected SDK session ID')
                                session, cost = msg.session_id, msg.total_cost_usd
                                if sctx is not None: save_session_id(sctx, session)
                                tokens += usage_tokens(msg)
                                results += 1; got_result = True; last = msg.subtype
                                print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')
                                if recoverable_result(msg.subtype, sctx is not None, auto_left):
                                    auto_left -= 1; last = 'TURN LIMIT (recovering)'
                                    pending.append(RECOVER_PROMPT); print(f'[Turn limit reached, recovering automatically: {auto_left} auto-continues left]')
                                elif msg.is_error:
                                    if interrupting and msg.subtype == 'error_during_execution':
                                        last = 'INTERRUPTED (owner request)'
                                        print('[Requested interruption ended; session available for recovery test]')
                                    else:
                                        fault.set(); pending.clear()
                                if args.budget is not None and cost is not None and cost >= args.budget:
                                    fault.set(); pending.clear(); print('[Requested cap reached; no further prompts]')
                                if auto_on and not msg.is_error and not fault.is_set() and not pending and not paused:   # review: also when the allowance reached 0
                                    go, why, idle_turns = autocontinue_decision(auto_left, ' '.join(turn_text), turn_tools, idle_turns)
                                    if go: auto_left -= 1; pending.append(AUTOCONTINUE_PROMPT); print(f'[Auto-continue: {auto_left} left]')
                                    else: auto_left = 0; auto_on = False; print(f'[Auto-continue stopped: {why}]'); record_stop(sctx, why)
                                if np_on and not fault.is_set():   # after EVERY completed or recovered turn; an unknown marker (git failure) is no progress
                                    np_prev, np_stalled, np_stop = progress_step(np_prev, await asyncio.get_running_loop().run_in_executor(None, progress_marker, sctx), np_stalled, args.no_progress_turns)
                                    why = f'no progress in {args.no_progress_turns} turns' if np_stop else 'maximum runtime reached' if runtime_exceeded(t_run, args.max_runtime_hours, time.monotonic()) else None
                                    if why and pending and pending[-1] in (RECOVER_PROMPT, AUTOCONTINUE_PROMPT):
                                        pending.pop(); auto_left = 0; auto_on = False; print(f'[Auto-continue stopped: {why}]'); record_stop(sctx, why)
                        if not got_result:
                            raise RuntimeError('Response ended without result; stop and inspect session')
                    except Exception as exc:
                        fault.set(); pending.clear(); print(f'[Worker error: {exc}]')
                    finally:
                        busy = False; interrupting = False; collapse.flush()
                        if wctx is not None and fault.is_set(): close_worker_session(wctx)
                        if np_on and fault.is_set(): record_stop(sctx, f'stopped on an error or the budget cap (last result: {last})')
                    if fault.is_set(): return

        task = asyncio.create_task(worker())
        async def checkpoints():
            nonlocal last_ckpt
            while True:
                await asyncio.sleep(CHECKPOINT_MINUTES * 60)
                ok, d = await asyncio.get_running_loop().run_in_executor(None, worker_checkpoint, wctx, tokens, cost)
                last_ckpt = time.strftime('%H:%M:%S') if ok else last_ckpt
                print(f'[Checkpoint {"accepted" if ok else "REFUSED"}: {d.get("error") or d.get("verdict", {}).get("reasons") or ""}]')
        ckpt_task = asyncio.create_task(checkpoints()) if wctx is not None else None
        if sctx is not None: print(f'HASM {VERSION} | SUPERVISED {sctx["task"]} | {sctx["cwd"]} | allowed: {", ".join(sctx["allowed"])} | no broker, no lead-lock access')
        elif wctx is None: print(f'HASM {VERSION} | ISOLATED PILOT | no lead-lock access | delegated worker disabled')
        else: print(f'HASM {VERSION} | WORKER slot {args.slot} | reservation {wctx["rid"]} | admitted by the broker | no lead-lock access')
        print('/status /cost /queue /clear /interrupt /exit' + (' /test [id] /run <command> /commit [message] /push /finish' if sctx is not None else '' if wctx is None else ' /pause /resume /pg <shard>'))
        if resume_id: print(f'[Resuming the saved SDK session {resume_id}; continue by typing]')
        if initial is not None:
            pending.append(initial); wake.set(); print(f'[Initial prompt queued from file ({len(initial)} characters); the terminal stays interactive: /status /queue and further prompts are accepted while it works]')
        try:
            with patch_stdout():
                while True:
                    try:
                        raw = await terminal.prompt_async(prompt_label, bottom_toolbar=toolbar, refresh_interval=0.5)
                    except KeyboardInterrupt:
                        print('[Input cancelled; use /interrupt or /exit explicitly]'); continue
                    except EOFError:
                        if busy or pending:
                            if time.monotonic() - last_notice > 30: print('[Work still pending; use /clear and wait for result]' if tty_input else '[Input closed; waiting for the pending work to finish]'); last_notice = time.monotonic()
                            if tty_input: await asyncio.sleep(0.25); continue
                            while (busy or pending) and not fault.is_set() and not closing.is_set() and not (paused and not busy): await asyncio.sleep(0.25)   # no tty: wait on the work, never re-prompt
                            if paused and pending and not busy: print(f'[Input closed while paused; {len(pending)} queued prompt(s) were NOT run]')
                        break
                    line, dropped_now = clean_line_info(raw); ignored += dropped_now   # terminal replies and escape sequences are dropped here, before the empty check and before any queue or SDK path
                    if not line: continue
                    if line == '/exit':
                        if busy or pending:
                            print('[Exit refused while busy or queued; /clear removes queued prompts]'); continue
                        break
                    if line == '/status':
                        print(f'{status()} | session={session} | sent={sent} | results={results} | last={last} | ' + (f'ignored_terminal_input={ignored + getattr(terminal, "ignored", 0)} | ' if ignored + getattr(terminal, 'ignored', 0) else '') + ('delegated worker disabled' if wctx is None else f'slot={args.slot} reservation={wctx["rid"]} paused={paused}'))
                        if wctx is not None:
                            try: print(json.dumps(sdk_call('status')[1].get('status')))
                            except Exception as exc: print(f'[Broker status unavailable: {exc}]')
                        continue
                    if line.startswith('/pg ') and wctx is not None:
                        shard = line[4:].strip()
                        if not re.fullmatch(r'[A-Za-z0-9._-]{1,64}', shard): print('[Invalid shard name]'); continue
                        print(f'[PostgreSQL shard {shard} requested through the broker; waiting for the result]')
                        try:
                            rc, d = await asyncio.get_running_loop().run_in_executor(None, lambda: sdk_call('pg-run', '--reservation-id', wctx['rid'], '--shard', shard, '--wait', '3600', timeout=3700))
                            print(f'[PG RESULT {shard} | exit={d.get("result", {}).get("exit", "pending")} | ok={d.get("ok")}]')
                        except Exception as exc: print(f'[PG error: {exc}]')
                        continue
                    if line in ('/pause', '/resume') and wctx is not None:
                        paused = line == '/pause'
                        try: sdk_call('pause' if paused else 'resume')
                        except Exception as exc: print(f'[Broker {line[1:]} error: {exc}]')
                        if not paused: wake.set()
                        print(f'[{"Paused: queued prompts are held, the running turn finishes" if paused else "Resumed"}]'); continue
                    if sctx is not None and line.split(' ')[0] in ('/test', '/commit', '/run', '/finish', '/push'):
                        if busy: print('[Refused while the model is working; wait for its result]'); continue
                        if line == '/finish':
                            ok, text = await asyncio.get_running_loop().run_in_executor(None, supervised_finish, sctx); print(f'[FINISH {"done" if ok else "REFUSED"}]\n{text}'); continue
                        if line.split(' ')[0] == '/push':
                            ok, text = await asyncio.get_running_loop().run_in_executor(None, supervised_push, sctx, line.split()[1:]); print(f'[PUSH {"done" if ok else "REFUSED"}]\n{text}'); continue
                        if line.startswith('/run '):
                            try: rc, text = await asyncio.get_running_loop().run_in_executor(None, run_owner, sctx, line[5:])
                            except Exception as exc: print(f'[RUN refused: {exc}]'); continue
                            print(text); pending.append(f'Output of the owner-run command:\n{text}'); wake.set(); continue
                        if line.startswith('/commit'):
                            ok, text = await asyncio.get_running_loop().run_in_executor(None, supervised_commit, sctx, line[7:]); print(f'[COMMIT {"done" if ok else "not done"}] {text}'); continue
                        ids = line[5:].split() or [e.get('id') for e in sctx['commands']]
                        for eid in ids:
                            try: rc, text = await asyncio.get_running_loop().run_in_executor(None, run_approved, sctx, eid)
                            except Exception as exc: print(f'[TEST {eid} refused: {exc}]'); continue
                            print(text); pending.append(f'Output of the owner-run approved command {eid}:\n{text}'); wake.set()
                        continue
                    if line == '/cost': print(f'Last SDK reported cost: {cost}; cap: {budget_label}; not a guaranteed spend limit'); continue
                    if line == '/queue': print(f'Locally queued: {len(pending)}; active: {busy}'); continue
                    if line == '/clear': pending.clear(); print('[Local queue cleared]'); continue
                    if line == '/interrupt':
                        if not busy: print('[No active response]'); continue
                        if interrupting: print('[Interrupt already requested]'); continue
                        pending.clear(); interrupting = True
                        try: await client.interrupt(); print('[Interrupt requested; waiting for result]')
                        except Exception as exc: fault.set(); print(f'[Interrupt error: {exc}]')
                        continue
                    if line.startswith('/'): print('[Unknown command]'); continue
                    if fault.is_set() or task.done(): print('[Worker stopped; no new prompts]'); continue
                    if len(pending) >= 10: print('[Local queue full]'); continue
                    pending.append(line); wake.set(); print(f'[Accepted locally; queued: {len(pending)}]')
        finally:
            closing.set(); wake.set()
            if busy:
                try: await client.interrupt()
                except Exception as exc: print(f'[Shutdown interrupt error: {exc}]')
            task.cancel()
            if ckpt_task is not None: ckpt_task.cancel()
            await asyncio.gather(task, *( [ckpt_task] if ckpt_task is not None else [] ), return_exceptions=True)
            if wctx is not None:
                try: worker_checkpoint(wctx, tokens, cost, final=True)
                except Exception as exc: print(f'[Final checkpoint error: {exc}]')
                close_worker_session(wctx)
    print('Closed. No lead lock acquired, modified or released.')
    return 1 if fault.is_set() else 0


def main(argv=None):
    a = parse_args(argv)
    if a.check: return preflight()
    if a.push:
        try: s = supervised_setup(a)
        except Exception as exc: print(f'ERROR: {exc}', file=sys.stderr); return 1
        ok, text = supervised_push(s); print(text); return 0 if ok else 1
    try: return asyncio.run(pilot(a))
    except (KeyboardInterrupt, EOFError):
        print('Stopped. No lead lock access.'); return 130
    except Exception as exc:
        print(f'ERROR: {exc}', file=sys.stderr); return 1


if __name__ == '__main__': sys.exit(main())
