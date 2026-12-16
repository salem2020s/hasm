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

VERSION = '0.11-lb-next-full-m3-compat'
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
    p.add_argument('--workdir', default=None, help='Supervised mode: the clone (\\\\wsl.localhost\\<distro>\\... on Windows, a Linux path in WSL/Linux)')
    p.add_argument('--budget', type=float, default=None, help='Optional explicit SDK cap in USD; omitted by default')
    p.add_argument('--autocontinue', type=lambda v: float('inf') if v == 'unlimited' else int(v), default=0, help='Supervised mode: after a finished turn, queue the continuation prompt automatically (at most N times, 1..100000, or unlimited) so an unattended session proceeds to the next task; stops on ALL_TASKS_COMPLETE, two idle turns, an error or the budget cap')
    p.add_argument('--start', action='store_true', help='V4: start the pinned full-phase assignment immediately, without an owner prompt')
    p.add_argument('--phase-check', action='store_true', help='Validate pinned phase manifest and installed scope offline; no SDK call')
    p.add_argument('--wait-existing', action='store_true', help='V3 supervised: enter dependency wait on already recorded blockers, without submitting an initial API prompt')
    p.add_argument('--readiness', action='store_true', help='Supervised mode: print the read-only environment readiness and resume state of --workdir, then exit (no API call, nothing installed or downloaded)')
    p.add_argument('--no-progress-turns', type=int, default=None, help='Supervised --autocontinue: stop after N consecutive turns (2..200, default 8; recovery turns included) without a git-visible change in the workdir')
    p.add_argument('--max-runtime-hours', type=float, default=None, help='Supervised --autocontinue: optional wall-clock limit; stops at the next turn boundary (default: none)')
    p.add_argument('--slot', type=int, choices=(1, 2), default=None, help='Worker slot (1 or 2); one console window per agent')
    p.add_argument('--reservation', default=None, help='Worker mode: reservation JSON file staged by local-sdk-task fetch')
    a = p.parse_args(argv)
    if a.worker and (a.slot is None or not a.reservation):
        p.error('--worker requires --slot (1 or 2) and --reservation <file>')
    if not a.worker and (a.slot is not None or a.reservation):
        p.error('--slot and --reservation apply only to --worker')
    if a.start and (not a.supervised or not a.autocontinue or a.readiness or a.wait_existing or a.phase_check): p.error('--start requires supervised autocontinue, without other startup modes')
    if a.phase_check and (not a.supervised or a.readiness or a.wait_existing or a.start): p.error('--phase-check requires supervised mode and no other startup mode')
    if a.wait_existing and (not a.supervised or not a.autocontinue or a.readiness): p.error('--wait-existing requires supervised autocontinue (not --readiness)')
    if a.readiness and not a.supervised: p.error('--readiness applies only to --supervised')
    if a.supervised != bool(a.workdir): p.error('--supervised requires --workdir, and --workdir applies only to --supervised')
    if a.autocontinue and (not a.supervised or not (0 < a.autocontinue <= 100000 or a.autocontinue == float('inf'))): p.error('--autocontinue applies only to --supervised and must be 1..100000 or unlimited')
    if (a.no_progress_turns is not None or a.max_runtime_hours is not None) and not a.autocontinue: p.error('--no-progress-turns and --max-runtime-hours apply only to --supervised --autocontinue')
    if a.no_progress_turns is not None and not 2 <= a.no_progress_turns <= 200: p.error('--no-progress-turns must be 2..200')
    if a.max_runtime_hours is not None and (not math.isfinite(a.max_runtime_hours) or a.max_runtime_hours <= 0): p.error('--max-runtime-hours must be finite and positive')
    if a.no_progress_turns is None: a.no_progress_turns = NO_PROGRESS_DEFAULT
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
COMMAND_KINDS = ('node-test', 'dotnet-build', 'dotnet-test', 'pg-test', 'offline-restore')   # implemented: node-test and pg-test (owner decision 2026-12-13); the others refuse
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
    if s.get('task') == M3_TASK:
        if not m3_path_ok(rel): return False
        folded=s.get('m3_base_folded')
        if folded is None: folded={p.casefold() for p in s.get('base_paths',set())}
        if rel.casefold() in folded: return False
        return rel in s['allowed'] or (rel.startswith(M3_EVIDENCE) and M3_EVIDENCE+'**' in s['allowed'])
    if s.get('task') == 'lb-next':
        if rel in s.get('base_paths',set()) and rel not in s['phase_manifest']['edit_existing']: return False
        if rel.endswith('.cs') and not re.fullmatch(r'[A-Za-z0-9_./-]+\.cs',rel): return False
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
    if 'no-push://disabled-for-local-worker' not in (Path(cwd) / '.git' / 'config').read_text(encoding='utf-8'): raise RuntimeError('REFUSED: the clone has a push path (not prepared by setup.sh)')
    base, allowed = kit_scope(cwd, hm.group(1))
    if not re.fullmatch(r'[0-9a-f]{40}', base): raise RuntimeError('REFUSED: the kit base is not a commit id')
    if not allowed: raise RuntimeError('REFUSED: empty allow-list')
    cmds = json.loads(need['commands.json'].read_text(encoding='utf-8-sig'))['commands']
    finish = lw / 'FINISH'
    s = {'supervised': True, 'cwd': cwd, 'linux': linux, 'distro': distro, 'task': hm.group(1), 'base': base, 'allowed': allowed, 'commands': cmds,
            'brief': need['TASK.md'].read_text(encoding='utf-8-sig'), 'finish': finish.read_text(encoding='utf-8').strip() if finish.is_file() else None}
    s['phase_manifest'] = load_phase_manifest(s)
    rc, names = run_argv(s,git_argv('ls-tree','-r','--name-only',s['base']),60,clean=True)
    if rc: raise RuntimeError('cannot read pinned file inventory')
    s['base_paths'] = set(names.splitlines())
    if 'real-backend-e2e' in s['phase_manifest']['capabilities']: e2e_runner(s)
    actual=set(s['base_paths'])
    if not set(s['phase_manifest']['edit_existing']).issubset(actual): raise RuntimeError('existing edit list contains absent files')
    if any(p in actual and p not in s['phase_manifest']['edit_existing'] for p in s['allowed'] if p!=task_evidence(s['task'])+'**'): raise RuntimeError('new-only path already exists in base')
    if s['task']==M3_TASK:
        s['m3_base_folded']={p.casefold() for p in actual}
        why=m3_base_error(actual)
        if why: raise RuntimeError(why)
        rc,push=run_argv(s,git_argv('remote','get-url','--push','origin'),60,clean=True)
        if rc or push.strip()!='no-push://disabled-for-local-worker': raise RuntimeError('push guard mismatch')
    return s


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
    if kind != 'node-test': raise RuntimeError(f'command kind {kind} is not implemented in phase 1')
    if not (isinstance(argv, list) and len(argv) == 3 and argv[:2] == ['node', '--test'] and isinstance(argv[2], str)): raise RuntimeError('node-test argv must be exactly node --test <path>')
    if not allowed_write(s, argv[2]): raise RuntimeError(f'test path {argv[2]!r} is not a safe path on the allow-list')
    return argv


def run_approved(s, entry_id, args=(), out_limit=8000):
    entry = next((e for e in s['commands'] if e.get('id') == entry_id), None)
    if entry is None or args: raise RuntimeError(f'no approved command {entry_id!r} (extra arguments are never accepted in phase 1)')
    argv = approved_argv(s, entry)
    timeout = min(int(entry.get('timeout_s', 600)), 3600)
    try: rc, out = run_argv(s, argv, timeout)
    except subprocess.TimeoutExpired: rc, out = 124, f'TIMEOUT after {timeout}s'
    if len(out) > out_limit: out = '[... truncated ...]\n' + out[-out_limit:]
    return rc, f'$ {" ".join(argv)}\nexit={rc}\n{out}'


def git_argv(*a):
    return ['GIT_TERMINAL_PROMPT=0', 'GIT_CONFIG_NOSYSTEM=1', 'git', '-c', 'credential.helper=', '-c', 'core.hooksPath=/dev/null', '-c', 'core.fsmonitor=false',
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


COMMIT_MSG_RE = re.compile(r"""^git commit(?: -q| --quiet| -m (?:'[^'\x00-\x1f]*'|"[^"$`\\!\x00-\x1f]*"))+$""")
COMMIT_MSG_ARG = re.compile(r"""-m (?:'[^'\x00-\x1f]*'|"[^"$`\\!\x00-\x1f]*")""")


def hard_denied(cmd):
    """A plain `git commit [-q] -m '<text>' ...` (the whole command, quoted messages only, nothing else) has its message text removed before the pattern test: the text is inert data, and words such as
    push, config or remote in a commit message (the checkpoint trailer is `PUSH-REQUEST: ...`) must not be mistaken for a git subcommand. Every other command is tested unchanged."""
    if isinstance(cmd, str) and COMMIT_MSG_RE.fullmatch(cmd): cmd_t = COMMIT_MSG_ARG.sub('-m M', cmd)
    else: cmd_t = cmd
    return not isinstance(cmd, str) or HARD_DENY_RE.search(cmd_t) is not None or any(ord(c) < 32 and c not in '\t' for c in cmd)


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
    if sub == 'rev-parse': return None if a[2:] in (['HEAD'], ['--short', 'HEAD'], ['--verify', 'HEAD'], ['--abbrev-ref', 'HEAD']) else 'only git rev-parse HEAD (or --short / --verify / --abbrev-ref HEAD)'
    if sub == 'restore': return None if all(x in ('--staged', '--worktree', '--') or not x.startswith('-') for x in a[2:]) and len(a) > 2 else 'git restore [--staged] -- <paths> only'
    if sub == 'checkout': return None if len(a) > 3 and a[2] == '--' and not any(x.startswith('-') for x in a[3:]) else 'only git checkout -- <paths>'
    if sub == 'branch': return None if a[2:] == ['--show-current'] else 'only git branch --show-current'
    return f'git {sub} is not allowed (status, diff, log, show, add, commit, rev-parse HEAD, restore, checkout --, branch --show-current)'


def _cmd_rule(s, a):
    c = a[0]
    if s.get('task')==M3_TASK and c in ('npm','npx'): return 'MASTER-03 backend-only scope'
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
        if sub == '--prefix':   # the frontend lives in src/frontend: exactly this prefix and fixed offline-safe forms (no network: ci only with --offline; scripts are those of the repository's package.json)
            rest = a[3:] if a[2:3] == ['src/frontend'] else None
            if rest in (['test'], ['run', 'typecheck'], ['run', 'build'], ['run', 'test'], ['ci', '--offline']): return None
            if rest in (['run', 'qa:screens'], ['run', 'test:geometry']) and 'frontend-browser' in s.get('phase_manifest', {}).get('capabilities', []): return None
            return 'npm --prefix src/frontend: only test, run typecheck|build|test, ci --offline (ask the owner for /run otherwise)'
        if sub in ('test', 't', 'run', 'run-script'): return None
        if sub in ('ci', 'install', 'i') and '--offline' in a and not any(x.startswith(('--prefer-', '--registry', '--userconfig', '--globalconfig')) for x in a): return None   # review M1: precedence fixed
        return 'npm: only test, run <script>, ci/install --offline (ask the owner for /run otherwise)'
    if c == 'npx': return 'npx is not allowed (it can fetch and run packages); use npm test / npm run <script>'
    if c == 'dotnet': return _dotnet_rule(s, a)
    if c in ('python3', 'python'):
        if len(a) > 2 and a[1] == '-m' and a[2] in ('pytest', 'unittest'): return None
        return None if len(a) > 1 and not a[1].startswith('-') and a[1].endswith('.py') else 'python3: only <script.py> or -m pytest|unittest'
    if c == 'pytest': return None
    if c == 'bash':
        if len(a) >= 2 and a[1] == PG_WRAPPER: return pg_wrapper_args_error(a[2:])
        if a in (['bash', 'scripts/linux/tests/test-linux-package.sh'], ['bash', 'scripts/linux/tests/V3-health-smoke-test.sh']) and 'linux-fixtures' in s.get('phase_manifest', {}).get('capabilities', []): return None
        return f'bash: only {PG_WRAPPER} or explicitly preapproved exact fixture commands are allowed'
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


DOTNET_FILTER = re.compile(r'[A-Za-z0-9_.,=~:-]{1,200}(?:\|[A-Za-z0-9_.,=~:-]{1,200}){0,7}')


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
    if s.get('task') in ('lb-next',M3_TASK) and sub == 'test':
        allowed_projects = ('tests/unit/Hasm.Infrastructure.Tests','tests/integration/Hasm.Api.Tests')
        if not any(r in (os.path.join(real_root,p),os.path.join(real_root,p,p.rsplit('/',1)[1]+'.csproj')) for p in allowed_projects): return 'LB: dotnet test only for unit and API projects; PostgreSQL only via fixed wrapper'
    return None


E2E_ALIAS = re.compile(r'hasm-e2e (smoke|v4|all)')
E2E_KIT = 'run-local-v4-e2e.sh'


def e2e_alias(s, cmd):
    """Only these three exact virtual commands; no arbitrary invocation, args or path."""
    m = E2E_ALIAS.fullmatch(cmd) if isinstance(cmd,str) else None
    if not m or s.get('task') != 'LW-V4' or 'real-backend-e2e' not in s.get('phase_manifest',{}).get('capabilities',[]):
        return None
    return m.group(1)


def e2e_runner(s):
    """An owner-installed file outside the repo. Refuse missing, symlink or changed bytes."""
    p=Path(s['cwd']).parent/'kit'/E2E_KIT
    receipt=p.with_suffix('.sha256')
    if p.is_symlink() or receipt.is_symlink() or not p.is_file() or not receipt.is_file() or p.stat().st_size>131072:
        raise RuntimeError('owner-installed E2E runner/receipt missing or invalid')
    import hashlib
    actual=hashlib.sha256(p.read_bytes()).hexdigest()
    if receipt.read_text(encoding='ascii').strip().lower()!=actual:
        raise RuntimeError('E2E runner hash mismatch')
    return str(p)


def bash_decision(s, cmd):
    """Supervised Bash guard, FAIL CLOSED: auto-allow only simple allow-listed commands; hard-deny network, privilege, secret and outside paths; anything else -> ask the owner (/run)."""
    if not isinstance(cmd, str) or not cmd.strip(): return False, 'empty command'
    if e2e_alias(s,cmd):
        try: e2e_runner(s); return True,''
        except Exception as exc: return False,str(exc)
    if hard_denied(cmd): return False, 'HARD-DENIED (network, privilege, credentials, git remote/config, or a path outside the workdir); not available even through /run'
    try: segs = shell_words(cmd)
    except ValueError as exc: return False, f'not a simple command ({exc}); ask the owner to run it with /run <command>'
    for seg in segs:
        a = seg['argv']
        if a[0] == 'bash' and len(a) >= 2 and a[1] in ('scripts/linux/tests/test-linux-package.sh', 'scripts/linux/tests/V3-health-smoke-test.sh') and (len(segs) != 1 or seg['redir'] or cmd != ' '.join(a)):
            return False, 'preapproved fixture must be exactly one literal command, without redirection or extra arguments'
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
        suite=e2e_alias(s,orig)
        if suite:
            import shlex
            try: runner=e2e_runner(s)
            except Exception as exc:
                return {'hookSpecificOutput': {'hookEventName':'PreToolUse','permissionDecision':'deny','permissionDecisionReason':str(exc)}}
            # Fixed command, clean environment, no model-controlled path or extra arguments.
            argv=['/usr/bin/env','-i','HOME=/home/salem','USER=salem','LOGNAME=salem','PATH=/usr/local/bin:/usr/bin:/bin','LANG=C.UTF-8','TZ=UTC','/bin/bash','--noprofile','--norc',runner,'LW-V4',suite]
            inp['command']=shlex.join(argv)
            inp['timeout']=PG_TIMEOUT_MS
        else:
            inp['command'] = bash_prefix(s) + orig
            inp['timeout'] = PG_TIMEOUT_MS if is_pg_wrapper_command(orig) or orig in ('npm --prefix src/frontend run qa:screens', 'npm --prefix src/frontend run test:geometry', 'npm --prefix src/frontend run test', 'npm --prefix src/frontend run build') else 600000
        return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'allow', 'updatedInput': inp}}
    return out


def run_owner(s, cmd, out_limit=8000):
    # /run: the owner's explicit approval of one command; still refuses the hard-deny set; bash -c inside the workdir, secrets scrubbed, 600 s timeout
    if hard_denied(cmd): raise RuntimeError('HARD-DENIED even for /run (network, privilege, credentials, git remote/config, outside paths)')
    try: rc, out = run_argv(s, ['bash', '--noprofile', '--norc', '-c', cmd], 600)
    except subprocess.TimeoutExpired: rc, out = 124, 'TIMEOUT after 600s'
    if len(out) > out_limit: out = '[... truncated ...]\n' + out[-out_limit:]
    return rc, f'$ {cmd}\nexit={rc}\n{out}'


def readiness_report(s):
    """Read-only environment readiness of the supervised workdir: [(item, 'VERIFIED' | 'UNTESTED' | 'MISSING', detail)]. VERIFIED = a command ran or a file was seen right now; UNTESTED = nothing proves
    it works without running something that would install, download or modify (never done here). Runs only version queries and file existence tests; never installs or downloads anything."""
    out = []
    def ver(name, argv, extra=''):
        try: rc, txt = run_argv(s, argv, 30, clean=True)
        except Exception as exc: out.append((name, 'MISSING', f'{type(exc).__name__}')); return
        first = (txt.strip().splitlines() or [''])[0][:80]
        out.append((name, 'VERIFIED' if rc == 0 else 'MISSING', (first or f'exit {rc}') + extra))
    ver('.NET SDK (dotnet --version)', ['dotnet', '--version'])
    ver('node', ['node', '--version']); ver('npm', ['npm', '--version'])
    root = Path(s['cwd'])
    def has(rel): return (root / rel).exists()
    assets = [str(p.relative_to(root)) for p in list((root / 'src' / 'backend').glob('*/obj/project.assets.json'))[:200]] if (root / 'src' / 'backend').is_dir() else []
    out.append(('NuGet restore state (src/backend/*/obj/project.assets.json)', 'VERIFIED' if assets else 'MISSING', f'{len(assets)} project(s) with assets file; a complete offline restore is UNTESTED until a --no-restore build runs'))
    out.append(('frontend node_modules (src/frontend/node_modules)', 'VERIFIED' if has('src/frontend/node_modules') else 'MISSING', 'present; a working install is UNTESTED until npm --prefix src/frontend run typecheck runs' if has('src/frontend/node_modules') else 'absent: the owner must prefetch (npm ci in src/frontend); this console never installs'))
    out.append(('PostgreSQL wrapper (scripts/test-pg/local-pg-test.sh)', 'VERIFIED' if has(PG_WRAPPER) else 'MISSING', 'file present; a reachable PostgreSQL cluster and the class run are UNTESTED here (`bash scripts/test-pg/local-pg-test.sh --list` is the first check)' if has(PG_WRAPPER) else 'absent in this clone'))
    envs = [n for n in sorted(os.environ) if n.startswith(('HASM_LOCALPG', 'HASM_ISO', 'PGHOST', 'PGPORT'))]
    out.append(('PostgreSQL env (HASM_LOCALPG*/HASM_ISO*/PG*)', 'VERIFIED' if envs else 'UNTESTED', (', '.join(envs) if envs else 'none set in the console environment; the wrapper uses its own defaults (loopback 5433) - not tested here')))
    out.append(('Python', 'VERIFIED', sys.version.split()[0] + ' ' + sys.executable))
    try: out.append(('claude-agent-sdk', 'VERIFIED', importlib.metadata.version('claude-agent-sdk')))
    except importlib.metadata.PackageNotFoundError: out.append(('claude-agent-sdk', 'MISSING', 'not installed in this Python'))
    out.append(('ANTHROPIC_API_KEY in the console environment', 'VERIFIED' if os.environ.get('ANTHROPIC_API_KEY') else 'MISSING', 'set (value never shown)' if os.environ.get('ANTHROPIC_API_KEY') else 'not set'))
    return out


def resume_report(s):
    """Lines describing what a restart of this console finds in the workdir (read-only): STOP_REASON, STATE.md/NEEDS.md, the uncommitted-change count and the last commit."""
    lines = []; lw = Path(s['cwd']) / '.local-worker'; ev = Path(s['cwd']) / 'docs' / 'evidence' / str(s['task']).lower()
    try:
        if (lw / 'STOP_REASON').is_file(): lines.append('previous stop: ' + (lw / 'STOP_REASON').read_bytes()[:400].decode('utf-8', 'replace').strip()[:200])
        if (lw / 'PENDING_OWNER_MESSAGES.txt').is_file(): lines.append('unprocessed owner messages from the last stop: .local-worker/PENDING_OWNER_MESSAGES.txt (paste them again)')
        for n in ('STATE.md', 'NEEDS.md'): lines.append(f'docs/evidence/{ev.name}/{n}: ' + ('present' if (ev / n).is_file() else 'absent'))
        rc, txt = run_argv(s, git_argv('status', '--porcelain=v1', '--untracked-files=all'), 60, clean=True)
        if rc == 0: lines.append(f'uncommitted changes: {len([l for l in txt.splitlines() if l.strip()])} path(s) (kept as they are; the model reconciles them first per the startup prompt)')
        rc, txt = run_argv(s, git_argv('log', '-1', '--format=%H %s'), 60, clean=True)
        if rc == 0: lines.append('last commit: ' + txt.strip()[:160])
    except Exception as exc: lines.append(f'resume state unreadable ({type(exc).__name__})')
    return lines


def print_readiness(s):
    print('[Readiness (read-only; nothing is installed or downloaded)]')
    for item, st, detail in readiness_report(s): print(f'  {st:9} {item}: {detail}')
    for l in resume_report(s): print('  resume: ' + l)


def supervised_finish(s):
    try: base, allowed = kit_scope(s['cwd'], s['task'])
    except RuntimeError as exc: return False, str(exc)
    if (base, allowed) != (s['base'], s['allowed']): return False, 'REFUSED: the kit scope changed during the session'
    if s['task']==M3_TASK:
        why=m3_delivery_error(s)
        if why: return False,'REFUSED: '+why
    fin = s['finish'] or 'scripts/ops/local-worker/finish.sh'
    rc, out = run_argv(s, ['bash', fin, '--dir', s['linux']], 600)
    return rc == 0, out


SYSTEM_PROMPT_INLINE_MAX = 48 * 1024   # a prompt up to this size stays inline (the SDK passes it as ONE argv entry; MAX_ARG_STRLEN is 128 KiB on Linux); a larger one is delivered through --system-prompt-file (never truncated, never on the command line)
SYSTEM_PROMPT_FILE_MAX = 2 * 1024 * 1024
SYSTEM_PROMPT_FILE = 'SYSTEM_PROMPT.txt'   # console-written, in the workdir's .local-worker (never git-visible, never a model-writable path)


def supervised_prompt_text(s):
    """The complete system prompt: rules + allow-list + the WHOLE brief (never truncated). Raises RuntimeError with a clear message when the brief is empty."""
    brief = s['brief']
    if not brief.strip(): raise RuntimeError('REFUSED: .local-worker/TASK.md is empty')
    return ('Supervised HASM Local worker (the owner watches this session). Tool restrictions are application guards, not a sandbox. You can read inside the workdir and '
            'write ONLY these allowed paths: ' + ', '.join(s['allowed']) + '. Bash runs only simple allow-listed commands (node, npm test/run, npm --prefix src/frontend run typecheck|build|test, dotnet build/test --no-restore, '
            'python3 -m pytest, git status/diff/log/show/add/commit, git rev-parse HEAD, ls, cat, grep, find, ...) in the workdir, ONE command per call (no &&, ;, pipes into other tools, command substitution or newlines: issue separate calls; use the Grep tool for complex patterns); '
            'record exact commit SHAs with `git rev-parse HEAD` or `git log -1 --format=%H`; give a multi-line commit message as several -m options (`git commit -m "subject" -m "body line"`); '
            'PostgreSQL integration tests only through the fixed entry `bash scripts/test-pg/local-pg-test.sh --class <Class> [--expect <Class>=<N>]` (class-exact, strict: any skipped or failed test fails; analyse the printed failures, fix, rerun; `--list` shows the classes); no network, no credentials, no push. If a needed command is refused, '
            'ask the owner to run it with /run (the owner may approve it while you work: it then runs between your turns and its output reaches you as the next message). Never read or print secrets. Never claim a test passed unless you saw its output. '
            'Completion: only when EVERY authorized parent is DONE or DELIVERED-VALIDATED and final evidence exists may your last line be ALL_TASKS_COMPLETE. BLOCKED and BLOCKED-PARTIAL are NOT completion. When all remaining work genuinely depends on external inputs, record the exact blocker per parent, evidence and next action, then end with WAITING_DEPENDENCIES on its own last line. Do not invent busywork or repeatedly reclassify unchanged tasks. '
            'never use either marker as the last line of a checkpoint, quote or example.\n\n' + brief + '\n\nLB-NEXT OWNER RUNTIME POLICY: Execute only the phases in the approved pinned manifest, not every candidate in the assignment. Backend only. Work continuously through independent slices, commit each green slice, use only exact approved paths. For each phase maintain PLAN.md and PROGRESS.md inside ' + task_evidence(s.get('task','lb-next')) + '. Maintain consolidated STATE.md with exactly one row per admitted phase: | phase ID | status | evidence or N-number references |. For any external blocker FIRST write a unique NEEDS.md row: | N-1 | exact blocker | evidence path | Cloud or Owner | next action |, THEN cite its ID in the third cell of the blocked STATE.md row, for example | ' + ('P-B-1' if s.get('task')==M3_TASK else 'P-REC') + ' | BLOCKED-PARTIAL | N-1; commit and tests |. REQUEST and OQ names alone are not valid N-IDs. FINAL.md and METRICS.md contain real results; DELIVERED-VALIDATED means all LOCAL-owned acceptance work is implemented, tested and committed; list separate Cloud-owned wiring/review/activation requests without falsely claiming deployment. Cloud-only follow-up is not a local blocker unless it prevents a LOCAL-owned acceptance test. Never count activation as complete. Finish all executable work before WAITING_DEPENDENCIES. Never create dummy blockers. No local git push/fetch/merge/rebase, new agents, UI, npm, E2E, migration or protected-file changes. PostgreSQL only via fixed wrapper. Exact admitted manifest: ' + json.dumps(s.get('phase_manifest', {}), ensure_ascii=False) + '. All task scope, approvals, security and accounting restrictions remain binding.')


def supervised_system_prompt(s):
    """Back-compatible: the inline prompt text (use supervised_prompt_option for the SDK option, which picks inline or file delivery)."""
    return supervised_prompt_text(s)


def supervised_prompt_option(s, sdk_types=None):
    """(option value for ClaudeAgentOptions.system_prompt, how). A prompt that fits one argv entry stays inline (str). A larger one is written by the console to
    <workdir>/.local-worker/SYSTEM_PROMPT.txt and delivered as {'type': 'file', 'path': ...} (the CLI's --system-prompt-file): complete, not on the command line. Fails loudly (RuntimeError)
    when the file cannot be written, the SDK has no file option, or the prompt is absurdly large; it never truncates."""
    text = supervised_prompt_text(s); n = len(text.encode('utf-8'))
    if n <= SYSTEM_PROMPT_INLINE_MAX: return text, f'inline ({n} bytes)'
    if n > SYSTEM_PROMPT_FILE_MAX: raise RuntimeError(f'REFUSED: the assignment plus rules is {n} bytes (> {SYSTEM_PROMPT_FILE_MAX}); split the assignment into milestone files')
    if sdk_types is None:
        try: import claude_agent_sdk.types as sdk_types
        except ImportError: sdk_types = None
    if sdk_types is None or not hasattr(sdk_types, 'SystemPromptFile'):
        raise RuntimeError(f'REFUSED: the assignment ({n} bytes) is too large for the command line and this claude-agent-sdk has no system-prompt file option: upgrade claude-agent-sdk in the worker venv (pip install -U claude-agent-sdk, an owner step); TASK.md is NOT truncated')
    if not write_lw_file(s, SYSTEM_PROMPT_FILE, text): raise RuntimeError(f'REFUSED: could not write .local-worker/{SYSTEM_PROMPT_FILE} (symlink or special file in the way); the assignment ({n} bytes) cannot be delivered')
    return {'type': 'file', 'path': os.path.join(s['cwd'], '.local-worker', SYSTEM_PROMPT_FILE)}, f'file ({n} bytes, --system-prompt-file; not on the command line)'


COMPLETION_MARKER = 'ALL_TASKS_COMPLETE'
AUTOCONTINUE_PROMPT = ('Continue with the next eligible task in .local-worker/TASK.md (build, test, fix defects, update documentation, commit each deliverable). If a task is blocked on an owner decision or a missing dependency, '
                       'record it in the evidence NEEDS file and continue with the next task. A checkpoint, a finished milestone, a blocked item or one empty step is NOT completion. When every authorized phase and its internal milestones have been examined '
                       'and the final records are written, report WAITING_DEPENDENCIES if ANY phase remains BLOCKED or BLOCKED-PARTIAL; only all DONE/DELIVERED-VALIDATED phases can end with ALL_TASKS_COMPLETE. Examine independent children before declaring a blocker; no repetitive classification.')
MARKER_REJECT_PREFIX = 'Your last message ended with the completion marker, but the progress records do not support whole-assignment completion: '


def marker_is_final(text):
    """The completion marker counts only as the EXCLUSIVE last non-empty line of the turn's last message; a mention anywhere else (explanation, quote, example, checkpoint report) never does."""
    lines = [l.strip() for l in str(text).splitlines() if l.strip()]
    return bool(lines) and lines[-1] == COMPLETION_MARKER


STATE_STATUSES = ('NOT-STARTED', 'IN-PROGRESS', 'BLOCKED-PARTIAL', 'BLOCKED', 'DELIVERED-VALIDATED', 'DONE')


WAITING_MARKER = 'WAITING_DEPENDENCIES'
V3_MANIFEST = 'docs/local-worker/v3/V3-CONTINUOUS-WORK.md'


def final_signal(text):
    lines = [l.strip() for l in str(text).splitlines() if l.strip()]
    return lines[-1] if lines and lines[-1] in (COMPLETION_MARKER, WAITING_MARKER) else None


NEXT_MANIFEST = 'docs/local-worker/next/LB-NEXT-ADMISSION.json'
NEXT_ASSIGNMENT = 'docs/local-worker/next/LB-NEXT-ASSIGNMENT.md'
NEXT_EVIDENCE = 'docs/evidence/lb-next/'
NEXT_IDS = ('P-REC','P-RPT','P-RES','P-FXS','P-PUR','P-SAL','P-QA')
# Fixed outer bounds are deliberately narrower than the project. Every actual
# source/test path must ALSO be explicitly listed in the admitted manifest.
NEXT_SOURCE_PREFIXES = (
 'src/backend/Hasm.Infrastructure/Recurring/',
 'src/backend/Hasm.Infrastructure/Reporting/Designer/',
 'src/backend/Hasm.Infrastructure/Inventory/Reservations/',
 'src/backend/Hasm.Infrastructure/Ledger/FxRates/',
 'src/backend/Hasm.Infrastructure/Purchasing/',
 'src/backend/Hasm.Infrastructure/Sales/',
 'tests/unit/Hasm.Infrastructure.Tests/',
 'tests/integration/Hasm.Database.IntegrationTests/',
)
NEXT_FIELDS = {'version','task','status','assignment_sha256','scope','edit_existing','phases','capabilities','lead_reservation_record'}
NEXT_PHASE_FIELDS = {'id','title','acceptance','paths','requirements','admission_evidence'}

# One additional fixed package; not a generic launcher or broad source envelope.
# The historical LB-NEXT profile, commands and evidence layout remain unchanged.
M3_TASK = 'lb-master-03-full'
M3_SOURCE_BASE = 'b83fc1f6c8d79fff322954a01633900af378f6b1'
M3_MANIFEST = 'docs/local-worker/packages/lb-master-03-full/ADMISSION.json'
M3_ASSIGNMENT = 'docs/local-worker/packages/lb-master-03-full/ASSIGNMENT.md'
M3_EVIDENCE = 'docs/evidence/lb-master-03-full/'
M3_PHASE_PATHS = {
    'P-B-1': (
        'src/backend/Hasm.Infrastructure/Reporting/ReceivablesReportDefinitions.cs',
        'src/backend/Hasm.Infrastructure/Reporting/StockReportDefinitions.cs',
        'src/backend/Hasm.Infrastructure/Reporting/ChequeAndAggregationReportDefinitions.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ReportData/ExtraReportDefinitionsTests.cs',
    ),
    'P-B-2': (
        'src/backend/Hasm.Infrastructure/Reporting/ReportDiscoveryService.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ReportData/ReportDiscoveryServiceTests.cs',
        'tests/integration/Hasm.Database.IntegrationTests/Reporting/ReportDiscoveryPgTests.cs',
    ),
    'P-B-3': (
        'src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintSampleData.cs',
        'src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintPreviewService.cs',
        'tests/unit/Hasm.Infrastructure.Tests/PrintPreviewServiceTests.cs',
    ),
    'P-B-4': (
        'src/backend/Hasm.Infrastructure/PrintTemplates/CommercialSources/ChequePrintSource.cs',
        'tests/unit/Hasm.Infrastructure.Tests/ChequePrintSourceTests.cs',
        'tests/integration/Hasm.Database.IntegrationTests/ChequePrintSourcePgTests.cs',
    ),
    'P-B-6': (
        'src/backend/Hasm.Infrastructure/Alerts/OperationalAlertEvaluator.cs',
        'tests/unit/Hasm.Infrastructure.Tests/OperationalAlertEvaluatorTests.cs',
        'src/backend/Hasm.Infrastructure/Alerts/OperationalAlertSnapshots.cs',
        'tests/unit/Hasm.Infrastructure.Tests/OperationalAlertSnapshotsTests.cs',
    ),
}
M3_PATHS = frozenset(p for paths in M3_PHASE_PATHS.values() for p in paths)

def task_evidence(task):
    return M3_EVIDENCE if task==M3_TASK else NEXT_EVIDENCE

def m3_path_ok(p):
    if not isinstance(p,str) or not SAFE_REL.fullmatch(p) or '..' in p or PROTECTED_RE.search(p): return False
    if any(not x or x.startswith('.') or x.endswith('.') or re.fullmatch(r'(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\..*)?',x,re.I) for x in p.split('/')): return False
    return p in M3_PATHS or (p.startswith(M3_EVIDENCE) and p.endswith(('.md','.json','.txt')))

def m3_manifest_error(m):
    if not isinstance(m,dict) or set(m)!=NEXT_FIELDS: return 'incorrect manifest fields'
    if type(m['version']) is not int or m['version']!=1 or m['task']!=M3_TASK or m['status']!='APPROVED_FOR_LAUNCH': return 'not admitted for launch'
    if m['capabilities']!=[] or m['edit_existing']!=[]: return 'MASTER-03 new-only backend scope required'
    if not isinstance(m['assignment_sha256'],str) or not re.fullmatch(r'[0-9a-f]{64}',m['assignment_sha256']): return 'invalid assignment hash'
    if not isinstance(m['lead_reservation_record'],str) or not m['lead_reservation_record'].strip(): return 'lead reservation missing'
    scope=m['scope']
    if not isinstance(scope,list) or any(not isinstance(p,str) for p in scope) or len(scope)!=len(M3_PATHS)+1 or set(scope)!=M3_PATHS|{M3_EVIDENCE+'**'}: return 'MASTER-03 requires exact 17 paths and evidence scope'
    if not isinstance(m['phases'],list) or len(m['phases'])!=len(M3_PHASE_PATHS): return 'MASTER-03 requires all five phases'
    seen=set()
    for p in m['phases']:
        if not isinstance(p,dict) or set(p)!=NEXT_PHASE_FIELDS: return 'invalid phase fields'
        i=p['id']
        if not isinstance(i,str) or i not in M3_PHASE_PATHS or i in seen: return 'invalid or duplicate phase'
        seen.add(i)
        if not isinstance(p['title'],str) or not p['title'].strip(): return 'missing phase title'
        for k in ('acceptance','requirements','admission_evidence','paths'):
            if not isinstance(p[k],list) or not p[k] or any(not isinstance(x,str) or not x.strip() for x in p[k]): return 'missing '+k+' for '+i
        if len(p['paths'])!=len(M3_PHASE_PATHS[i]) or set(p['paths'])!=set(M3_PHASE_PATHS[i]): return 'wrong exact phase paths: '+i
    return None

def m3_base_error(paths):
    folded={p.casefold() for p in paths}
    for p in M3_PATHS:
        q=p.casefold(); parts=q.split('/')
        if any('/'.join(parts[:i]) in folded for i in range(1,len(parts)+1)) or any(x.startswith(q+'/') for x in folded): return 'new-only path collision: '+p
    evidence=M3_EVIDENCE.casefold()
    if any(x.startswith(evidence) or x==evidence.rstrip('/') for x in folded): return 'evidence root exists in base'
    if any(x in folded for x in ('docs','docs/evidence')): return 'evidence ancestor is a file'
    return None

def m3_unique_pairs(pairs):
    out={}
    for k,v in pairs:
        if k in out: raise ValueError('duplicate JSON key: '+k)
        out[k]=v
    return out

def m3_raw_changes(s, *args):
    rc,out=run_argv(s,git_argv(*args),120,clean=True)
    if rc: raise RuntimeError('cannot read exact git changes')
    if not out: return []
    if not out.endswith('\0'): raise RuntimeError('invalid raw git changes')
    fields=out[:-1].split('\0')
    if len(fields)%2: raise RuntimeError('invalid raw git changes')
    changes=[]
    for meta,path in zip(fields[::2],fields[1::2]):
        match=re.fullmatch(r':(000000|100644) 100644 [0-9a-f]{40} [0-9a-f]{40} ([AM])',meta)
        if not match: raise RuntimeError('unsafe mode or history change: '+path)
        old,status=match.groups()
        if (status=='A')!=(old=='000000'): raise RuntimeError('inconsistent history change: '+path)
        changes.append((status,path))
    return changes

def m3_pin_error(s):
    # The approved code base remains byte-for-byte unchanged. Only the two
    # final owner/lead admission documents may be added in a single pin commit.
    rc,parents=run_argv(s,git_argv('rev-list','--parents','-n','1',s['base']),60,clean=True)
    if rc or parents.split()!=[s['base'],M3_SOURCE_BASE]: return 'MASTER-03 pin must directly follow the reviewed code base'
    changes=m3_raw_changes(s,'diff','--raw','--no-abbrev','--no-renames','-z',M3_SOURCE_BASE,s['base'])
    if len(changes)!=2 or set(changes)!={('A',M3_ASSIGNMENT),('A',M3_MANIFEST)}: return 'MASTER-03 pin may add only admission and assignment'
    return None

def m3_content_error(path,source):
    """Conservative source tripwire, not a C# parser or semantic security proof.
    Independent intake must still review every commit for policy, DI, activation,
    obfuscation, generated code and secrets."""
    if not path.endswith('.cs'): return None
    if not isinstance(source,str) or '\ufffd' in source or '\0' in source: return 'unreadable C# content'
    if re.search(r'\b(?:partial|ModuleInitializer(?:Attribute)?)\b|\[\s*(?:assembly|module)\s*:|\\[uU][0-9a-fA-F]',source): return 'forbidden C# declaration or escape'
    if path.startswith('src/'):
        expected='Hasm.Infrastructure.'+path.split('/')[3]
    elif path.startswith('tests/unit/'):
        expected='Hasm.Infrastructure.Tests'
    else:
        expected='Hasm.Database.IntegrationTests'
    namespaces=re.findall(r'\bnamespace\s+([A-Za-z_][A-Za-z0-9_.]*)\s*[;{]',source)
    if not namespaces or any(n!=expected and not n.startswith(expected+'.') for n in namespaces): return 'namespace outside reserved module or missing explicit namespace'
    return None

def m3_history_error(s):
    rc,merges=run_argv(s,git_argv('rev-list','--merges',s['base']+'..HEAD'),120,clean=True)
    if rc or merges.strip(): return 'nonlinear or unverifiable delivery'
    rc,history=run_argv(s,git_argv('rev-list','--reverse',s['base']+'..HEAD'),120,clean=True)
    commits=history.splitlines()
    if rc or not commits or any(not re.fullmatch(r'[0-9a-f]{40}',h) for h in commits): return 'invalid delivery history'
    files={}; names={}
    for head in commits:
        rc,identity=run_argv(s,git_argv('show','-s','--format=%an <%ae>%n%cn <%ce>',head),60,clean=True)
        if rc or identity.splitlines()!=['Claude Local <claude-local@hasm.invalid>']*2: return 'invalid delivery identity'
        for status,p in m3_raw_changes(s,'diff-tree','--no-commit-id','--raw','--no-abbrev','--no-renames','-r','-z',head):
            if not allowed_write(s,p): return 'unauthorized historical path: '+p
            parts=p.split('/')
            for i in range(1,len(parts)+1):
                name='/'.join(parts[:i]); key=name.casefold()
                if key in names and names[key]!=name: return 'case-colliding historical path: '+name
                names[key]=name
            if (status=='A')!=(p not in files): return 'non-new or invalid historical change: '+p
            if any('/'.join(parts[:i]) in files for i in range(1,len(parts))) or any(x.startswith(p+'/') for x in files): return 'historical file/ancestor collision: '+p
            files[p]=True
            if p.endswith('.cs'):
                rc,source=run_argv(s,git_argv('show',head+':'+p),60,clean=True)
                why=m3_content_error(p,source)
                if rc or why: return 'C# history rejected: '+p+' ('+(why or 'unreadable')+')'
    return None

def m3_delivery_error(s):
    try:
        if kit_scope(s['cwd'],s['task'])!=(s['base'],s['allowed']): return 'owner scope changed'
        if load_phase_manifest(s)!=s['phase_manifest']: return 'phase manifest changed'
        rc,branch=run_argv(s,git_argv('symbolic-ref','--quiet','HEAD'),60,clean=True)
        if rc or branch.strip()!='refs/heads/local/'+M3_TASK: return 'wrong delivery branch'
        rc,push=run_argv(s,git_argv('remote','get-url','--push','origin'),60,clean=True)
        if rc or push.strip()!='no-push://disabled-for-local-worker': return 'push guard mismatch'
        return m3_history_error(s)
    except Exception as exc:
        return 'delivery history unverifiable: '+str(exc)

def manifest_error(m):
    if not isinstance(m,dict) or set(m)!=NEXT_FIELDS: return 'incorrect manifest fields'
    if m['version']!=1 or m['task']!='lb-next' or m['status']!='APPROVED_FOR_LAUNCH': return 'not admitted for launch'
    if m['capabilities']!=[]: return 'backend-only capability set required'
    if not isinstance(m['assignment_sha256'],str) or not re.fullmatch(r'[0-9a-f]{64}',m['assignment_sha256']): return 'invalid assignment hash'
    if not isinstance(m['lead_reservation_record'],str) or not m['lead_reservation_record'].strip(): return 'lead reservation missing'
    for k in ('scope','edit_existing'):
        v=m[k]
        if not isinstance(v,list) or any(not isinstance(p,str) for p in v) or len(set(v))!=len(v): return 'invalid '+k
    scope=m['scope']
    if not scope or len(scope)>1000 or NEXT_EVIDENCE+'**' not in scope: return 'invalid scope size or evidence path'
    def safe_path(p):
        return p==NEXT_EVIDENCE+'**' or (SAFE_REL.fullmatch(p) and '..' not in p and not PROTECTED_RE.search(p)
          and p.startswith(NEXT_SOURCE_PREFIXES) and p.endswith('.cs')
          and not re.search(r'(?:^|/)(?:Program|PermissionCatalog|PrivilegedAccess|CompanyRuntimePrivileges|SystemRuntimePrivileges|[A-Za-z0-9_]*Setup|[A-Za-z0-9_]*Gate|[A-Za-z0-9_]*Foundation)\.cs$',p,re.I))
    if any(not safe_path(p) for p in scope): return 'unsafe or non-exact path'
    if not set(m['edit_existing']).issubset(set(scope)-{NEXT_EVIDENCE+'**'}): return 'existing edits outside exact scope'
    if not isinstance(m['phases'],list) or not m['phases']: return 'no admitted phases'
    ids=[]; seen=set()
    for p in m['phases']:
        if not isinstance(p,dict) or set(p)!=NEXT_PHASE_FIELDS: return 'invalid phase fields'
        if p['id'] not in NEXT_IDS or p['id'] in ids: return 'unknown or duplicate phase'
        ids.append(p['id'])
        if not isinstance(p['title'],str) or not p['title'].strip(): return 'missing phase title'
        for k in ('acceptance','requirements','admission_evidence','paths'):
            if not isinstance(p[k],list) or not p[k] or any(not isinstance(v,str) or not v.strip() for v in p[k]): return 'missing '+k+' for '+p['id']
        paths=set(p['paths'])
        if len(paths)!=len(p['paths']) or not paths.issubset(set(scope)-{NEXT_EVIDENCE+'**'}) or paths.intersection(seen): return 'phase path overlap or outside scope'
        if p['id']=='P-QA' and any(not x.startswith('tests/integration/Hasm.Database.IntegrationTests/Invariants/') for x in paths): return 'QA phase is new invariant tests only'
        if p['id']=='P-QA' and paths.intersection(m['edit_existing']): return 'QA phase is new-only'
        prefixes={'P-REC':NEXT_SOURCE_PREFIXES[0],'P-RPT':NEXT_SOURCE_PREFIXES[1],'P-RES':NEXT_SOURCE_PREFIXES[2],
                  'P-FXS':NEXT_SOURCE_PREFIXES[3],'P-PUR':NEXT_SOURCE_PREFIXES[4],'P-SAL':NEXT_SOURCE_PREFIXES[5]}
        if p['id']!='P-QA':
            src=[x for x in paths if x.startswith('src/')]
            if not src or any(not x.startswith(prefixes[p['id']]) for x in src): return 'phase must include production paths in its own module'
            if not any(x.startswith('tests/') for x in paths): return 'phase must include test paths'
        seen.update(paths)
    if seen!=set(scope)-{NEXT_EVIDENCE+'**'}: return 'unallocated scope'
    if set(ids)!=set(NEXT_IDS): return 'full LB-NEXT package required; missing phases: '+','.join(sorted(set(NEXT_IDS)-set(ids)))
    return None

def load_phase_manifest(s):
    if s['task'] not in ('lb-next',M3_TASK): raise RuntimeError('wrong task')
    is_m3=s['task']==M3_TASK
    rc, head=run_argv(s,git_argv('rev-parse','HEAD'),60,clean=True)
    if rc or not re.fullmatch(r'[0-9a-f]{40}',head.strip()): raise RuntimeError('cannot verify worker HEAD')
    rc,_=run_argv(s,git_argv('merge-base','--is-ancestor',s['base'],head.strip()),60,clean=True)
    if rc: raise RuntimeError('approved base is not an ancestor')
    if is_m3:
        why=m3_pin_error(s)
        if why: raise RuntimeError(why)
    rc,raw=run_argv(s,git_argv('show',s['base']+':'+(M3_MANIFEST if is_m3 else NEXT_MANIFEST)),60,clean=True)
    if rc or len(raw)>262144: raise RuntimeError('final pinned admission missing')
    try: m=json.loads(raw,object_pairs_hook=m3_unique_pairs) if is_m3 else json.loads(raw)
    except ValueError as exc: raise RuntimeError('invalid admission JSON') from exc
    why=m3_manifest_error(m) if is_m3 else manifest_error(m)
    if why: raise RuntimeError('admission refused: '+why)
    if s['allowed']!=m['scope']: raise RuntimeError('kit scope differs from pinned admission')
    rc,raw=run_argv(s,git_argv('show',s['base']+':'+(M3_ASSIGNMENT if is_m3 else NEXT_ASSIGNMENT)),60,clean=True)
    if rc or len(raw)>262144: raise RuntimeError('pinned assignment missing')
    import hashlib
    if hashlib.sha256(raw.encode('utf-8')).hexdigest()!=m['assignment_sha256'] or s['brief'].strip()!=raw.strip(): raise RuntimeError('assignment hash or brief mismatch')
    return m


def phase_state_decision(expected, state_text, needs_text, final_text, metrics_text):
    """Structural check only. Independent review proves implementation and acceptance."""
    rows = {}
    blockers = set(re.findall(r'(?m)^\s*\|\s*(N-[0-9]{1,6})\s*\|',needs_text))
    for line in state_text.splitlines():
        if not line.lstrip().startswith('|'): continue
        cells = [c.strip().strip('\x60*_ ') for c in line.strip().strip('|').split('|')]
        if not cells or not cells[0].startswith('P-'): continue
        tid = cells[0]
        if len(cells)<3 or not cells[2] or cells[1] not in STATE_STATUSES or tid in rows:
            return 'INVALID','invalid or duplicate phase row: '+tid
        if cells[1] in ('BLOCKED','BLOCKED-PARTIAL'):
            refs = set(re.findall(r'\bN-[0-9]{1,6}\b',cells[2]))
            if not refs or not refs.issubset(blockers):
                return 'INVALID','missing N-ID for '+tid+'; first write | N-1 | exact blocker | evidence path | Cloud or Owner | next action | in NEEDS.md, then cite N-1 in the third STATE.md cell'
        rows[tid]=cells[1]
    if set(expected)!=set(rows) or not expected or len(expected)!=len(set(expected)):
        return 'INVALID','phase coverage mismatch: missing='+','.join(sorted(set(expected)-set(rows)))+'; extra='+','.join(sorted(set(rows)-set(expected)))
    opened=[k for k,v in rows.items() if v in ('NOT-STARTED','IN-PROGRESS')]
    if opened: return 'INVALID','unfinished executable phases: '+','.join(opened)
    if not final_text.strip() or not metrics_text.strip():
        return 'INVALID','FINAL.md and METRICS.md required'
    blocked=[k for k,v in rows.items() if v in ('BLOCKED','BLOCKED-PARTIAL')]
    if blocked: return 'WAITING','external blockers recorded for '+','.join(blocked)+'; independent verification required'
    return 'COMPLETE','all authorized phases positively terminal; independent review still required'


def completion_state(s):
    try:
        if kit_scope(s['cwd'],s['task']) != (s['base'],s['allowed']):
            return 'INVALID','owner scope changed; restart required'
        manifest=load_phase_manifest(s)
        if manifest!=s['phase_manifest']:
            return 'INVALID','phase manifest changed'
        rc, dirty=run_argv(s,git_argv('status','--porcelain','--untracked-files=all'),60,clean=True)
        if rc or dirty.strip(): return 'INVALID','commit authorized work before waiting or completion'
        if s['task']==M3_TASK:
            why=m3_delivery_error(s)
            if why: return 'INVALID',why
        ev=Path(s['cwd'])/task_evidence(s['task'])
        def read(name):
            p=ev/name
            if p.is_symlink() or not p.is_file() or p.stat().st_size>2*1024*1024: return ''
            return p.read_text(encoding='utf-8')
        return phase_state_decision([p['id'] for p in manifest['phases']],read('STATE.md'),read('NEEDS.md'),read('FINAL.md'),read('METRICS.md'))
    except Exception as exc:
        return 'INVALID','phase records unreadable ('+type(exc).__name__+')'


def completion_check(s):
    state, why = completion_state(s)
    return state == 'COMPLETE', why


def resume_signal_path(s):
    return Path(s['cwd']).parent / 'kit' / 'tasks' / (s['task'] + '.resume.json')


def read_resume_signal(s):
    """Owner-written local event only. No network, shell, or authority changes."""
    try:
        p = resume_signal_path(s)
        if p.is_symlink() or not p.is_file() or p.stat().st_size > 16384:
            return None
        raw = p.read_bytes()
        if len(raw) > 16384:
            return None
        return raw
    except OSError:
        return None


def validate_resume_signal(s, raw):
    """An event can wake a worker on the SAME owner-approved scope, not grant rights."""
    try:
        event = json.loads(raw)
        if set(event) != {'nonce', 'base', 'head', 'resolved'}:
            return False, 'invalid event fields'
        if not isinstance(event['nonce'], str) or not re.fullmatch(r'[A-Za-z0-9._-]{8,100}', event['nonce']):
            return False, 'invalid nonce'
        if event['base'] != s['base'] or kit_scope(s['cwd'], s['task']) != (s['base'], s['allowed']):
            return False, 'base/scope changed; owner-controlled refresh and restart required'
        if not isinstance(event['head'], str) or not re.fullmatch(r'[0-9a-f]{40}', event['head']):
            return False, 'invalid head'
        ids = event['resolved']
        if not isinstance(ids, list) or not ids or len(ids) > 100 or any(not isinstance(i, str) or not re.fullmatch(r'N-[0-9]{1,6}', i) for i in ids):
            return False, 'invalid dependency IDs'
        for argv, wanted in [(('rev-parse', 'HEAD'), event['head']), (('branch', '--show-current'), 'local/' + s['task']), (('remote', 'get-url', '--push', 'origin'), 'no-push://disabled-for-local-worker'), (('status', '--porcelain'), '')]:
            rc, out = run_argv(s, git_argv(*argv), 60, clean=True)
            if rc or out.strip() != wanted:
                return False, 'workspace HEAD, branch, push guard or cleanliness check failed'
        return True, ', '.join(ids)
    except Exception as exc:
        return False, 'invalid resume event (' + type(exc).__name__ + ')'


def marker_reject_prompt(why):
    return (MARKER_REJECT_PREFIX + why + '. Re-read STATE.md, NEEDS.md and the assignment, update the records to the true state, then continue with the next dependency-ready milestone or alternate. '
            'A checkpoint, a finished milestone, a temporarily blocked item or an exhausted step is not whole-assignment completion; end with WAITING_DEPENDENCIES if only externally blocked work remains; ALL_TASKS_COMPLETE requires all parents DONE or DELIVERED-VALIDATED and final evidence.')


def is_auto_prompt(p):
    return p in (RECOVER_PROMPT, M3_RECOVER_PROMPT, AUTOCONTINUE_PROMPT) or str(p).startswith(MARKER_REJECT_PREFIX)


def enqueue_owner(pending, text):
    """An owner message or owner-run output goes BEFORE any queued automatic prompt (recovery, auto-continue, marker rejection), so those can never postpone it."""
    for i, p in enumerate(pending):
        if is_auto_prompt(p): pending.insert(i, text); return
    pending.append(text)


def recoverable_result(subtype, supervised, auto_left):
    """The SDK ended the turn only because it used its turn allowance (error_max_turns): the workspace and the conversation are intact, so an unattended supervised session continues from the workspace, git and
    STATE.md (each recovery uses one auto-continue; the no-progress and runtime guards still apply). Every other error (authentication, usage or credit exhaustion, budget limit, execution failure, owner interrupt) stays fatal."""
    return bool(supervised) and auto_left > 0 and subtype == 'error_max_turns'


RECOVER_PROMPT = ('The previous turn ended because the SDK turn allowance for one turn was used up, not because of an error. Your workspace and commits are intact. Check `git status` and `git log --oneline -5`, read '
                  'docs/evidence/lb-next/STATE.md, then continue exactly where you stopped with the current task of .local-worker/TASK.md (commit finished work first). Same rules. A checkpoint or finished milestone is not completion; '
                  'end with WAITING_DEPENDENCIES if only externally blocked work remains; ALL_TASKS_COMPLETE requires all parents DONE or DELIVERED-VALIDATED and FINAL.md/METRICS.md.')

M3_RECOVER_PROMPT = RECOVER_PROMPT.replace(NEXT_EVIDENCE,M3_EVIDENCE)


def autocontinue_decision(left, text, tools_used, idle, verify=None):
    """(continue, reason, new_idle): unattended continuation policy. Stops on a VALID completion marker (exclusive last line; with `verify` = (ok, why) from completion_check a marker the progress records
    contradict is rejected: continue with reason 'completion marker rejected: ...'), after two consecutive turns without any tool use, or when the allowance is used up."""
    if marker_is_final(text):
        if verify is None or verify[0]: return False, COMPLETION_MARKER, 0
        if left <= 0: return False, 'completion marker rejected and the allowance is used up: ' + verify[1], 0
        return True, 'completion marker rejected: ' + verify[1], 0
    idle = 0 if tools_used else idle + 1
    if idle >= 2: return False, 'two idle turns in a row', idle
    if left <= 0: return False, 'autocontinue allowance used up', idle
    return True, 'continue', idle


MARKER_REJECT_LIMIT = 3   # consecutive rejected markers before the session stops (no uncontrolled loop on top of the no-progress guard)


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


def write_lw_file(s, name, text):
    """Console-side write of <workdir>/.local-worker/<name> (never a model tool; .local-worker is excluded from git). Refuses a symlinked directory or file, a FIFO/device and a hard link. True on success."""
    try:
        lw = os.path.join(s['cwd'], '.local-worker')
        if os.path.islink(lw) or os.path.realpath(lw) != os.path.join(os.path.realpath(s['cwd']), '.local-worker'): return False
        import stat
        fd = os.open(os.path.join(lw, name), os.O_WRONLY | os.O_CREAT | getattr(os, 'O_NOFOLLOW', 0) | getattr(os, 'O_NDELAY', 0), 0o644)   # O_NDELAY: a FIFO never waits for a reader
        try:
            st = os.fstat(fd)
            if not stat.S_ISREG(st.st_mode) or st.st_nlink != 1: return False   # no FIFO, device or hard link to another file
            os.ftruncate(fd, 0); data = text.encode('utf-8'); view = memoryview(data)
            while view: view = view[os.write(fd, view):]
        finally:
            os.close(fd)
        return True
    except OSError:
        return False


def append_lw_file(s, name, text):
    """Appends to <workdir>/.local-worker/<name> through write_lw_file (same symlink/FIFO/hard-link refusals); an unreadable or oversized existing file is not appended to (False)."""
    try:
        f = os.path.join(s['cwd'], '.local-worker', name); old = ''
        if os.path.lexists(f):
            if os.path.islink(f) or os.path.getsize(f) > 1024 * 1024: return False
            with open(f, 'rb') as h: old = h.read().decode('utf-8', 'replace')
        return write_lw_file(s, name, old + text)
    except OSError: return False


def record_stop(s, reason):
    """Writes the stop reason to <workdir>/.local-worker/STOP_REASON (console-side, never a model tool)."""
    return write_lw_file(s, 'STOP_REASON', f'{time.strftime("%Y-%m-%dT%H:%M:%S%z")} {reason}\n')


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
    if sctx is None or sctx['task'] not in ('lb-next',M3_TASK): raise RuntimeError('LB-NEXT console requires an approved dedicated supervised workspace')
    if sctx is not None: cwd = Path(sctx['cwd'])
    if sctx is not None: print_readiness(sctx)
    elif wctx is None: cwd.mkdir(parents=True, exist_ok=True)
    tools = WORKER_TOOLS + ['Bash'] if sctx is not None else [] if wctx is None else WORKER_TOOLS
    async def guard(data, tool_use_id, context):
        if sctx is not None: return await supervised_guard_async(sctx, data)
        return deny_tool(data, tool_use_id, context) if wctx is None else await worker_guard_async(wctx, data)
    sys_prompt, sys_how = supervised_prompt_option(sctx) if sctx is not None else (None, '')   # fails loudly BEFORE the SDK starts
    if sctx is not None: print(f'[System prompt delivery: {sys_how}]')
    options = ClaudeAgentOptions(
        model='sonnet', cwd=str(cwd), tools=tools, allowed_tools=tools, setting_sources=[],
        permission_mode='default', max_turns=(150 if sctx is not None else 60) if tools else 4, env=dict(PG_BASH_ENV) if sctx is not None else {},
        hooks={'PreToolUse': [HookMatcher(hooks=[guard], timeout=10)]},
        system_prompt=sys_prompt if sctx is not None else 'Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.' if wctx is None else worker_system_prompt(wctx),
        **budget_kwargs(args.budget))
    pending = deque()
    wake, closing, fault = asyncio.Event(), asyncio.Event(), asyncio.Event()
    tty_input = _stdin_is_tty()
    terminal = PromptSession() if tty_input else PipeTerminal()
    ignored = 0; last_notice = 0.0
    busy = interrupting = False
    sent = results = 0
    session = cost = started = None
    paused = False; tokens = 0; last_ckpt = None
    auto_left = getattr(args, 'autocontinue', 0) or 0; idle_turns = 0; turn_text = []; turn_tools = 0; marker_rejects = 0
    running_deferred = False
    deferred_runs = deque()   # owner-approved /run commands typed while the model works: executed at the next turn boundary
    np_on = auto_on = sctx is not None and bool(auto_left); np_prev = progress_marker(sctx) if np_on else None; np_stalled = 0; t_run = time.monotonic()   # review L7: git-visible progress guard
    last = 'READY'
    waiting = False
    if args.wait_existing:
        initial_state, initial_detail = completion_state(sctx)
        if initial_state != 'WAITING': raise RuntimeError('--wait-existing refused: ' + initial_detail)
        waiting = True; auto_on = False
        print('[WAITING_DEPENDENCIES: ' + initial_detail + '; no initial API query]')
        record_stop(sctx, WAITING_MARKER + ': ' + initial_detail)
    signal_seen = read_resume_signal(sctx) if sctx is not None else None
    budget_label = 'none' if args.budget is None else f'${args.budget:.2f} requested'

    def status():
        if fault.is_set(): return 'ERROR / STOPPED'
        if interrupting: return 'INTERRUPTING'
        if busy: return 'WORKING'
        if closing.is_set(): return 'CLOSING'
        if last.startswith('INTERRUPTED'): return 'IDLE / INTERRUPTED'
        if waiting: return 'WAITING_DEPENDENCIES'
        if last == COMPLETION_MARKER: return 'COMPLETE / REVIEW PENDING'
        if sctx is not None and args.autocontinue and not auto_on: return 'PAUSED / ACTION REQUIRED'
        return 'IDLE'

    def toolbar():
        elapsed = int(time.monotonic() - started) if busy and started is not None else 0
        amount = 'unknown' if cost is None else f'${cost:.4f}'
        slot = f' | SUPERVISED {sctx["task"]}' if sctx is not None else '' if wctx is None else f' | Slot {args.slot} {wctx["rid"]} {"PAUSED" if paused else "RUNNING"} ckpt={last_ckpt or "-"}'
        return f' {status()} | {elapsed}s | Queue: {len(pending)} | Results: {results}/{sent} | Last reported: {amount} | Cap: {budget_label}{slot} '

    def prompt_label():
        color = 'ansired' if fault.is_set() or status() == 'PAUSED / ACTION REQUIRED' else 'ansiyellow' if busy else 'ansicyan' if waiting else 'ansigreen'
        return [(color, 'HASM > ')]

    def drop_pending_on_fault():
        """A fatal stop never loses owner instructions: the not-yet-processed owner messages are written to .local-worker/PENDING_OWNER_MESSAGES.txt and shown; automatic prompts are discarded."""
        owner = [p for p in pending if not is_auto_prompt(p)]; runs = list(deferred_runs)
        if (owner or runs) and sctx is not None:
            body = f'=== {time.strftime("%Y-%m-%dT%H:%M:%S%z")} unprocessed at a fatal stop ===\n' + '\n\n---\n\n'.join(owner + [f'(approved /run, not executed) /run {c}' for c in runs]) + '\n\n'
            ok = append_lw_file(sctx, 'PENDING_OWNER_MESSAGES.txt', body)
            print(f'[{len(owner)} queued owner message(s) and {len(runs)} approved /run command(s) were NOT processed; {"appended to .local-worker/PENDING_OWNER_MESSAGES.txt" if ok else "could not be saved"}; paste/re-issue them after the restart]')
            for p in owner: print('  > ' + _one_line(p, 200))
            for c in runs: print('  > /run ' + _one_line(c, 200))
        pending.clear(); deferred_runs.clear()

    async def run_deferred():
        nonlocal running_deferred
        running_deferred = True
        try: await _run_deferred()
        finally: running_deferred = False

    async def _run_deferred():
        while deferred_runs and not fault.is_set() and not closing.is_set():
            cmd = deferred_runs.popleft()
            try: rc, text = await asyncio.get_running_loop().run_in_executor(None, run_owner, sctx, cmd)
            except Exception as exc: text = f'$ {cmd}\n[RUN refused: {exc}]'
            print(text); enqueue_owner(pending, f'Output of the owner-run command (approved while you were working; it ran at a turn boundary, nothing else was running):\n{text}')

    async with ClaudeSDKClient(options=options) as client:
        async def worker():
            nonlocal busy, interrupting, started, sent, results, session, cost, last, tokens, auto_left, idle_turns, turn_text, turn_tools, np_prev, np_stalled, auto_on, marker_rejects, waiting, signal_seen
            while not closing.is_set() and not fault.is_set():
                await wake.wait(); wake.clear()
                while pending and not closing.is_set() and not fault.is_set() and not paused:
                    if args.budget is not None and cost is not None and cost >= args.budget:
                        drop_pending_on_fault(); fault.set(); print('[Requested cap reached; no further prompts]'); return
                    prompt = pending.popleft()
                    if sctx is not None:
                        try: scope_ok = kit_scope(sctx['cwd'],sctx['task']) == (sctx['base'],sctx['allowed'])
                        except Exception: scope_ok = False
                        if not scope_ok:
                            pending.appendleft(prompt); drop_pending_on_fault(); fault.set(); print('[Owner scope changed: restart required]'); return
                    if waiting:
                        try: same_scope = kit_scope(sctx['cwd'], sctx['task']) == (sctx['base'], sctx['allowed'])
                        except Exception: same_scope = False
                        if not same_scope:
                            pending.appendleft(prompt); drop_pending_on_fault(); fault.set(); print('[Scope changed; close and restart with the owner-approved base]'); return
                        waiting = False
                        if auto_left > 0 and not runtime_exceeded(t_run, args.max_runtime_hours, time.monotonic()):
                            auto_on = True; idle_turns = 0; marker_rejects = 0; np_stalled = 0
                            np_prev = await asyncio.get_running_loop().run_in_executor(None, progress_marker, sctx)
                        print('[Resuming from dependency wait on owner input; unchanged scope and existing limits apply]')
                    busy = True; started = time.monotonic(); got_result = False
                    try:
                        turn_text = []; turn_tools = 0
                        await client.query(prompt)
                        sent += 1
                        print(f'[Message {sent} submitted]')
                        async for msg in client.receive_response():
                            if isinstance(msg, AssistantMessage):
                                for b in msg.content:
                                    if isinstance(b, TextBlock): print(b.text); turn_text.append(b.text)
                                    elif isinstance(b, ToolUseBlock): turn_tools += 1; print(describe_tool_use(b, tools_allowed=(wctx is not None or sctx is not None)))
                            elif UserMessage is not None and isinstance(msg, UserMessage) and isinstance(msg.content, list):
                                for b in msg.content:
                                    if isinstance(b, ToolResultBlock) and (line := describe_tool_result(b)): print(line)
                            elif isinstance(msg, ResultMessage):
                                if session is not None and msg.session_id != session:
                                    raise RuntimeError('Unexpected SDK session ID')
                                session, cost = msg.session_id, msg.total_cost_usd
                                tokens += usage_tokens(msg)
                                results += 1; got_result = True; last = msg.subtype
                                print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')
                                if recoverable_result(msg.subtype, sctx is not None, auto_left):
                                    auto_left -= 1; last = 'TURN LIMIT (recovering)'
                                    pending.append(M3_RECOVER_PROMPT if sctx is not None and sctx['task']==M3_TASK else RECOVER_PROMPT); print(f'[Turn limit reached, recovering automatically: {auto_left} auto-continues left]')
                                elif msg.is_error:
                                    if interrupting and msg.subtype == 'error_during_execution':
                                        last = 'INTERRUPTED (owner request)'
                                        print('[Requested interruption ended; session available for recovery test]')
                                    else:
                                        drop_pending_on_fault(); fault.set()
                                if args.budget is not None and cost is not None and cost >= args.budget:
                                    drop_pending_on_fault(); fault.set(); print('[Requested cap reached; no further prompts]')
                                if auto_on and not msg.is_error and not fault.is_set() and not pending and not paused:   # review: also when the allowance reached 0
                                    last_msg = turn_text[-1] if turn_text else ''
                                    signal = final_signal(last_msg)
                                    state, detail = await asyncio.get_running_loop().run_in_executor(None, completion_state, sctx) if signal else ('', '')
                                    if state == 'WAITING':
                                        waiting = True; auto_on = False; idle_turns = 0; marker_rejects = 0
                                        print('[WAITING_DEPENDENCIES: ' + detail + '; no further API requests until owner input or a new approved resume event]')
                                        record_stop(sctx, WAITING_MARKER + ': ' + detail)
                                        go, why = False, WAITING_MARKER
                                    elif signal:
                                        if state == 'COMPLETE' and signal == COMPLETION_MARKER:
                                            last = COMPLETION_MARKER; go, why, idle_turns = False, COMPLETION_MARKER, 0
                                        else:
                                            if state == 'COMPLETE': detail = 'all parents are positively terminal; use the completion marker, not dependency wait'
                                            go, why, idle_turns = autocontinue_decision(auto_left, COMPLETION_MARKER, turn_tools, idle_turns, verify=(False, detail))
                                    else:
                                        go, why, idle_turns = autocontinue_decision(auto_left, last_msg, turn_tools, idle_turns)
                                    rejected = why.startswith('completion marker rejected')
                                    marker_rejects = marker_rejects + 1 if rejected else 0
                                    if go and rejected and marker_rejects >= MARKER_REJECT_LIMIT: go, why = False, f'completion marker rejected {marker_rejects} times in a row: ' + why
                                    if go and rejected: auto_left -= 1; pending.append(marker_reject_prompt(why.split(': ', 1)[1])); print(f'[Completion marker rejected ({why.split(": ", 1)[1]}); continuing: {auto_left} left]')
                                    elif go: auto_left -= 1; pending.append(AUTOCONTINUE_PROMPT); print(f'[Auto-continue: {auto_left} left]')
                                    elif not waiting: auto_left = 0; auto_on = False; print(f'[Auto-continue stopped: {why}]'); record_stop(sctx, why)
                                if np_on and not fault.is_set():   # after EVERY completed or recovered turn; an unknown marker (git failure) is no progress
                                    np_prev, np_stalled, np_stop = progress_step(np_prev, await asyncio.get_running_loop().run_in_executor(None, progress_marker, sctx), np_stalled, args.no_progress_turns)
                                    why = f'no progress in {args.no_progress_turns} turns' if np_stop else 'maximum runtime reached' if runtime_exceeded(t_run, args.max_runtime_hours, time.monotonic()) else None
                                    if why and pending and is_auto_prompt(pending[-1]):
                                        pending.pop(); auto_left = 0; auto_on = False; print(f'[Auto-continue stopped: {why}]'); record_stop(sctx, why)
                        if not got_result:
                            raise RuntimeError('Response ended without result; stop and inspect session')
                        if deferred_runs and not fault.is_set(): await run_deferred()
                    except Exception as exc:
                        drop_pending_on_fault(); fault.set(); print(f'[Worker error: {exc}]')
                    finally:
                        busy = False; interrupting = False
                        if wctx is not None and fault.is_set(): close_worker_session(wctx)
                        if np_on and fault.is_set(): record_stop(sctx, f'stopped on an error or the budget cap (last result: {last})')
                    if fault.is_set(): return

        task = asyncio.create_task(worker())
        async def dependency_watch():
            nonlocal signal_seen
            while not closing.is_set() and not fault.is_set():
                await asyncio.sleep(10)
                if not waiting or busy or pending or paused or auto_left <= 0:
                    continue
                if runtime_exceeded(t_run, args.max_runtime_hours, time.monotonic()):
                    continue
                raw = read_resume_signal(sctx)
                if raw is None or raw == signal_seen:
                    continue
                ok, detail = await asyncio.get_running_loop().run_in_executor(None, validate_resume_signal, sctx, raw)
                if not ok:
                    signal_seen = raw
                    print('[Resume event refused: ' + detail + ']'); continue
                if not waiting or busy or pending or closing.is_set() or fault.is_set():
                    continue
                signal_seen = raw
                enqueue_owner(pending, 'Owner reports dependency changes: ' + detail + '. Verify actual source and approved scope before acting. Reopen only newly executable child tasks; do not repeat delivered work. This event grants no new permission or approval. Continue actual implementation and tests. If no eligible work exists, record evidence and end with WAITING_DEPENDENCIES.')
                wake.set()
                print('[New dependency event accepted: ' + detail + ']')
        watch_task = asyncio.create_task(dependency_watch()) if sctx is not None and (auto_on or waiting) else None
        if args.start:
            pending.append('Start or resume the pinned multi-phase assignment now. Before production work read existing STATE.md, NEEDS.md, PLAN.md, git log/status and any preserved unfinished edits. Initialize evidence only if absent; never overwrite existing progress or restart completed work. Maintain exactly one STATE.md row for every admitted phase and record genuine blockers only. Read actual source, create or reconcile PLAN.md, then implement the next ready production feature with its tests and documentation. Continue across milestones autonomously. Use the approved test capabilities directly. Do not stop after planning or a checkpoint. Preserve every approval gate; record genuine external blockers only.')
            wake.set()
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
        print('/status /cost /queue /clear /interrupt /exit' + (' /test [id] /run <command> /commit [message] /finish' if sctx is not None else '' if wctx is None else ' /pause /resume /pg <shard>'))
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
                        if busy or pending or deferred_runs:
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
                    if sctx is not None and line.split(' ')[0] in ('/test', '/commit', '/run', '/finish'):
                        if busy and line.startswith('/run '):
                            cmd = line[5:]
                            if hard_denied(cmd): print('[RUN refused: HARD-DENIED even for /run (network, privilege, credentials, git remote/config, outside paths)]'); continue
                            if len(deferred_runs) >= 5: print('[RUN queue full (5)]'); continue
                            deferred_runs.append(cmd); print(f'[RUN approved and queued: it runs at the next turn boundary, never while the model works; queued runs: {len(deferred_runs)}]'); continue
                        if busy: print('[Refused while the model is working; wait for its result (only /run is queued to the next turn boundary)]'); continue
                        if line == '/finish':
                            ok, text = await asyncio.get_running_loop().run_in_executor(None, supervised_finish, sctx); print(f'[FINISH {"done" if ok else "REFUSED"}]\n{text}'); continue
                        if line.startswith('/run '):
                            try: rc, text = await asyncio.get_running_loop().run_in_executor(None, run_owner, sctx, line[5:])
                            except Exception as exc: print(f'[RUN refused: {exc}]'); continue
                            print(text); enqueue_owner(pending, f'Output of the owner-run command:\n{text}'); wake.set(); continue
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
                    if line == '/clear' and deferred_runs: print('[Dropped queued /run command(s), re-issue if needed: ' + '; '.join(_one_line(c, 80) for c in deferred_runs) + ']'); deferred_runs.clear()
                    if line == '/clear': pending.clear(); print('[Local queue cleared]'); continue
                    if line == '/interrupt':
                        if not busy: print('[No active response]'); continue
                        if running_deferred: print('[An approved /run command is executing at the turn boundary; no model turn is active, nothing to interrupt]'); continue
                        if interrupting: print('[Interrupt already requested]'); continue
                        if deferred_runs: print('[Dropped queued /run command(s), re-issue if needed: ' + '; '.join(_one_line(c, 80) for c in deferred_runs) + ']')
                        pending.clear(); deferred_runs.clear(); interrupting = True
                        try: await client.interrupt(); print('[Interrupt requested; waiting for result]')
                        except Exception as exc: fault.set(); print(f'[Interrupt error: {exc}]')
                        continue
                    if line.startswith('/'): print('[Unknown command]'); continue
                    if fault.is_set() or task.done(): print('[Worker stopped; no new prompts]'); continue
                    if len(pending) >= 10: print('[Local queue full]'); continue
                    enqueue_owner(pending, line); wake.set(); print(f'[Accepted locally; queued: {len(pending)}]')
        finally:
            closing.set(); wake.set()
            if busy:
                try: await client.interrupt()
                except Exception as exc: print(f'[Shutdown interrupt error: {exc}]')
            task.cancel()
            if ckpt_task is not None: ckpt_task.cancel()
            if watch_task is not None: watch_task.cancel()
            await asyncio.gather(task, *([ckpt_task] if ckpt_task is not None else []), *([watch_task] if watch_task is not None else []), return_exceptions=True)
            if wctx is not None:
                try: worker_checkpoint(wctx, tokens, cost, final=True)
                except Exception as exc: print(f'[Final checkpoint error: {exc}]')
                close_worker_session(wctx)
    print('Closed. No lead lock acquired, modified or released.')
    return 1 if fault.is_set() else 0


def main(argv=None):
    a = parse_args(argv)
    if a.check: return preflight()
    if a.phase_check:
        try:
            s=supervised_setup(a)
            print(json.dumps({'task':s['task'],'base':s['base'],'allowed_entries':len(s['allowed']),'phase_manifest':s['phase_manifest']},ensure_ascii=False,indent=2)); return 0
        except Exception as exc: print(f'ERROR: {exc}',file=sys.stderr); return 1
    if a.readiness:
        try: print_readiness(supervised_setup(a)); return 0
        except Exception as exc: print(f'ERROR: {exc}', file=sys.stderr); return 1
    try:
        if a.supervised:
            import fcntl
            s=supervised_setup(a)
            lock=Path(s['cwd']).parent/'kit'/'tasks'/'lb-next.session.lock'
            if lock.is_symlink(): raise RuntimeError('session lock is a symlink')
            with lock.open('a') as fd:
                try: fcntl.flock(fd,fcntl.LOCK_EX|fcntl.LOCK_NB)
                except BlockingIOError: raise RuntimeError('LB-NEXT session already running; refusing duplicate launch')
                state,detail=completion_state(s)
                if a.start and state=='COMPLETE':
                    print('ALL_TASKS_COMPLETE / REVIEW PENDING: '+detail); return 0
                return asyncio.run(pilot(a))
        return asyncio.run(pilot(a))
    except (KeyboardInterrupt, EOFError):
        print('Stopped. No lead lock access.'); return 130
    except Exception as exc:
        print(f'ERROR: {exc}', file=sys.stderr); return 1


if __name__ == '__main__': sys.exit(main())
