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
    p.add_argument('--workdir', default=None, help='Supervised mode: the clone (\\\\wsl.localhost\\<distro>\\... on Windows, a Linux path in WSL/Linux)')
    p.add_argument('--budget', type=float, default=None, help='Optional explicit SDK cap in USD; omitted by default')
    p.add_argument('--slot', type=int, choices=(1, 2), default=None, help='Worker slot (1 or 2); one console window per agent')
    p.add_argument('--reservation', default=None, help='Worker mode: reservation JSON file staged by local-sdk-task fetch')
    a = p.parse_args(argv)
    if a.worker and (a.slot is None or not a.reservation):
        p.error('--worker requires --slot (1 or 2) and --reservation <file>')
    if not a.worker and (a.slot is not None or a.reservation):
        p.error('--slot and --reservation apply only to --worker')
    if a.supervised != bool(a.workdir): p.error('--supervised requires --workdir, and --workdir applies only to --supervised')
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
# session. The model gets Read/Glob/Grep (the worker containment rules plus a symlink check) and Write/Edit only on the task allow-list; NO shell, git or network. Tests and
# commits are HUMAN slash commands (/test, /commit) running fixed argv arrays (no shell) inside WSL. Application guards, not an OS sandbox; every decision fails closed.
PROTECTED_RE = re.compile(r'^(CLAUDE\.md|\.github/|tools/verify/|\.claude/|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|\.gitattributes$|src/backend/Hasm\.Infrastructure/Migrations|tools/schema/)|(^|/)migrations(/|$)', re.I)
SAFE_REL = re.compile(r'[A-Za-z0-9_][A-Za-z0-9._/-]*')
COMMAND_KINDS = ('node-test', 'dotnet-build', 'dotnet-test', 'pg-test', 'offline-restore')   # phase 1 implements only node-test; the others refuse
IDENTITY = ('Claude Local', 'claude-local@hasm.invalid')


def allowed_write(s, rel):
    # mirrors finish.sh: `case "$p" in $g)` ('*' also crosses '/'); stricter: globs with classes/escapes never match; protected set, .git and .local-worker never writable
    if not rel or not SAFE_REL.fullmatch(rel) or '..' in rel.split('/') or PROTECTED_RE.search(rel): return False
    if any(c.lower().rstrip('. ') in ('.git', '.local-worker') for c in rel.split('/')): return False
    return any(re.search(r'[\[\]\\]', g) is None and fnmatch.fnmatchcase(rel, g) for g in s['allowed'])


def _supervised_decision(s, data):
    tool, inp = data.get('tool_name'), data.get('tool_input') or {}
    if tool not in READ_TOOLS + WRITE_TOOLS: return False, f'tool {tool} is not allowed in supervised mode (no shell, no git, no network, no MCP)'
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
    return (True, '') if allowed_write(s, rel) else (False, f'{rel} is not on the task allow-list or is protected')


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
    here = here or Path(__file__).resolve().parents[4]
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
    base = need['BASE_SHA'].read_text(encoding='utf-8').strip()
    if not re.fullmatch(r'[0-9a-f]{40}', base): raise RuntimeError('REFUSED: .local-worker/BASE_SHA is not a commit id')
    allowed = [g.strip() for g in need['allowed-paths.txt'].read_text(encoding='utf-8').splitlines() if g.strip()]
    if not allowed: raise RuntimeError('REFUSED: empty allow-list')
    cmds = json.loads(need['commands.json'].read_text(encoding='utf-8-sig'))['commands']
    finish = lw / 'FINISH'
    return {'supervised': True, 'cwd': cwd, 'linux': linux, 'distro': distro, 'task': hm.group(1), 'base': base, 'allowed': allowed, 'commands': cmds,
            'brief': need['TASK.md'].read_text(encoding='utf-8-sig'), 'finish': finish.read_text(encoding='utf-8').strip() if finish.is_file() else None}


def run_argv(s, argv, timeout, clean=False):
    # argv array, no shell; inside WSL through `wsl.exe --exec` on Windows; env -C sets the workdir; the API key is never handed over
    pre = ['/usr/bin/env'] + (['-i'] if clean else []) + ['-C', s['linux']] + (['PATH=/usr/local/bin:/usr/bin:/bin'] if clean else [])
    cmd = (['wsl.exe', '-d', s['distro'], '--exec'] if s['distro'] else []) + pre + list(argv)
    env = {k: v for k, v in os.environ.items() if k not in ('ANTHROPIC_API_KEY', 'WSLENV')}
    r = subprocess.run(cmd, capture_output=True, timeout=timeout, shell=False, env=env, stdin=subprocess.DEVNULL)
    return r.returncode, (r.stdout + r.stderr).decode('utf-8', 'replace')


def approved_argv(s, entry):
    """Returns the argv of an approved command entry or raises. Phase 1: kind node-test only, argv exactly ['node', '--test', <allowed, unprotected relative path>]."""
    kind = entry.get('kind')
    if kind not in COMMAND_KINDS: raise RuntimeError(f'unknown command kind {kind!r}')
    if kind != 'node-test': raise RuntimeError(f'command kind {kind} is not implemented in phase 1')
    argv = entry.get('argv')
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


def supervised_system_prompt(s):
    return ('Supervised HASM Local worker (the owner watches this session). Tool restrictions are application guards, not a sandbox. You can read inside the workdir and '
            'write ONLY these allowed paths: ' + ', '.join(s['allowed']) + '. No shell, no git, no network. Never read or write secrets. The owner runs the approved tests with '
            '/test and commits with /commit; never claim a test passed unless its /test output shows it.\n\n' + s['brief'])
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
    if not os.environ.get('ANTHROPIC_API_KEY'):
        raise RuntimeError('ANTHROPIC_API_KEY missing')
    wctx = worker_setup(args) if args.worker else None   # fails closed; registers this slot with the broker
    sctx = supervised_setup(args) if getattr(args, 'supervised', False) else None   # fails closed; no broker, no lock
    cwd = ROOT / 'streaming-pilot-v06' if wctx is None else Path(wctx['cwd'])
    if sctx is not None: cwd = Path(sctx['cwd'])
    elif wctx is None: cwd.mkdir(parents=True, exist_ok=True)
    tools = [] if wctx is None and sctx is None else WORKER_TOOLS
    async def guard(data, tool_use_id, context):
        if sctx is not None: return await worker_guard_async(sctx, data)
        return deny_tool(data, tool_use_id, context) if wctx is None else await worker_guard_async(wctx, data)
    options = ClaudeAgentOptions(
        model='sonnet', cwd=str(cwd), tools=tools, allowed_tools=tools, setting_sources=[],
        permission_mode='default', max_turns=60 if tools else 4,
        hooks={'PreToolUse': [HookMatcher(hooks=[guard], timeout=10)]},
        system_prompt=supervised_system_prompt(sctx) if sctx is not None else 'Isolated console pilot. No tools, project files, agents or project tasks. Answer briefly unless asked for a long test response.' if wctx is None else worker_system_prompt(wctx),
        **budget_kwargs(args.budget))
    pending = deque()
    wake, closing, fault = asyncio.Event(), asyncio.Event(), asyncio.Event()
    terminal = PromptSession()
    busy = interrupting = False
    sent = results = 0
    session = cost = started = None
    paused = False; tokens = 0; last_ckpt = None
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
            nonlocal busy, interrupting, started, sent, results, session, cost, last, tokens
            while not closing.is_set() and not fault.is_set():
                await wake.wait(); wake.clear()
                while pending and not closing.is_set() and not fault.is_set() and not paused:
                    if args.budget is not None and cost is not None and cost >= args.budget:
                        pending.clear(); fault.set(); print('[Requested cap reached; no further prompts]'); return
                    prompt = pending.popleft()
                    busy = True; started = time.monotonic(); got_result = False
                    try:
                        await client.query(prompt)
                        sent += 1
                        print(f'[Message {sent} submitted]')
                        async for msg in client.receive_response():
                            if isinstance(msg, AssistantMessage):
                                for b in msg.content:
                                    if isinstance(b, TextBlock): print(b.text)
                                    elif isinstance(b, ToolUseBlock): print(f'[Unexpected tool request denied: {b.name}]')
                            elif isinstance(msg, ResultMessage):
                                if session is not None and msg.session_id != session:
                                    raise RuntimeError('Unexpected SDK session ID')
                                session, cost = msg.session_id, msg.total_cost_usd
                                tokens += usage_tokens(msg)
                                results += 1; got_result = True; last = msg.subtype
                                print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')
                                if msg.is_error:
                                    if interrupting and msg.subtype == 'error_during_execution':
                                        last = 'INTERRUPTED (owner request)'
                                        print('[Requested interruption ended; session available for recovery test]')
                                    else:
                                        fault.set(); pending.clear()
                                if args.budget is not None and cost is not None and cost >= args.budget:
                                    fault.set(); pending.clear(); print('[Requested cap reached; no further prompts]')
                        if not got_result:
                            raise RuntimeError('Response ended without result; stop and inspect session')
                    except Exception as exc:
                        fault.set(); pending.clear(); print(f'[Worker error: {exc}]')
                    finally:
                        busy = False; interrupting = False
                        if wctx is not None and fault.is_set(): close_worker_session(wctx)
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
        print('/status /cost /queue /clear /interrupt /exit' + (' /test [id] /commit [message]' if sctx is not None else '' if wctx is None else ' /pause /resume /pg <shard>'))
        try:
            with patch_stdout():
                while True:
                    try:
                        line = (await terminal.prompt_async(prompt_label, bottom_toolbar=toolbar, refresh_interval=0.5)).strip()
                    except KeyboardInterrupt:
                        print('[Input cancelled; use /interrupt or /exit explicitly]'); continue
                    except EOFError:
                        if busy or pending:
                            print('[Work still pending; use /clear and wait for result]'); continue
                        break
                    if not line: continue
                    if line == '/exit':
                        if busy or pending:
                            print('[Exit refused while busy or queued; /clear removes queued prompts]'); continue
                        break
                    if line == '/status':
                        print(f'{status()} | session={session} | sent={sent} | results={results} | last={last} | ' + ('delegated worker disabled' if wctx is None else f'slot={args.slot} reservation={wctx["rid"]} paused={paused}'))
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
                    if sctx is not None and (line == '/test' or line.startswith('/test ') or line == '/commit' or line.startswith('/commit ')):
                        if busy: print('[Refused while the model is working; wait for its result]'); continue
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
    try: return asyncio.run(pilot(a))
    except (KeyboardInterrupt, EOFError):
        print('Stopped. No lead lock access.'); return 130
    except Exception as exc:
        print(f'ERROR: {exc}', file=sys.stderr); return 1


if __name__ == '__main__': sys.exit(main())
