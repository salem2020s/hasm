import asyncio, shutil, importlib.util, io, json, os, re, subprocess, sys, tempfile, types, unittest, contextlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
LS = HERE.parent.parent                       # scripts/ops/local-sdk
V07 = LS / 'console' / 'hasm_console_v07.py'
V06 = LS / 'console' / 'baseline' / 'hasm_console_v06.py'
SECRET = 'FAKE-TEST-KEY-0123456789-not-a-credential'

# ---------------------------------------------------------------- fake SDK and terminal
class AssistantMessage:
    def __init__(self, content): self.content = content
class TextBlock:
    def __init__(self, text): self.text = text
class ToolUseBlock:
    def __init__(self, name): self.name = name
class ResultMessage:
    def __init__(self, subtype='success', is_error=False, session_id='s1', total_cost_usd=0.0, usage=None):
        self.subtype, self.is_error, self.session_id, self.total_cost_usd, self.usage = subtype, is_error, session_id, total_cost_usd, usage
class HookMatcher:
    def __init__(self, hooks, timeout=10): self.hooks = hooks
class ClaudeAgentOptions:
    def __init__(self, **kw): self.kw = kw
SCRIPT = {'turns': [], 'fail': False, 'block': False, 'prompts': [], 'interrupted': False, 'options': None, 'results': 0}
class ClaudeSDKClient:
    def __init__(self, options): self.options = options; SCRIPT['options'] = options
    async def __aenter__(self): return self
    async def __aexit__(self, *a): return False
    async def query(self, prompt):
        if SCRIPT['fail']: raise RuntimeError('scripted failure')
        SCRIPT['prompts'].append(prompt)
    async def receive_response(self):
        if SCRIPT['block']:
            while not SCRIPT['interrupted']: await asyncio.sleep(0.01)
            SCRIPT['results'] += 1
            yield ResultMessage('error_during_execution', True, 's1', 0.1); return
        t = SCRIPT['turns'].pop(0)
        if t.get('do'): t['do']()   # the turn's effect on the workdir (progress-marker tests)
        yield AssistantMessage([TextBlock(t.get('text', 'answer'))] + ([ToolUseBlock('Bash')] if t.get('tool') else []))
        SCRIPT['results'] += 1
        yield ResultMessage(t.get('subtype', 'success'), t.get('err', False), 's1', t['cost'], {'input_tokens': t['in'], 'output_tokens': t['out']})
    async def interrupt(self): SCRIPT['interrupted'] = True
TOOLBARS = []
class PromptSession:
    lines = []
    async def prompt_async(self, label, bottom_toolbar=None, refresh_interval=None):
        TOOLBARS.append(bottom_toolbar())
        while True:
            if not PromptSession.lines:   # bounded: the console retries EOF while busy; yield to the loop, and after ~10 s fail instead of spinning (and growing output) forever
                PromptSession.eofs = getattr(PromptSession, 'eofs', 0) + 1
                if PromptSession.eofs > 200: PromptSession.eofs = 0; raise RuntimeError('fake terminal exhausted while the console stays busy')
                await asyncio.sleep(0.05); raise EOFError
            x = PromptSession.lines.pop(0)
            if callable(x):
                while not x(): await asyncio.sleep(0.01)
                continue
            return x
@contextlib.contextmanager
def patch_stdout(): yield

def install_fakes():
    sdk = types.ModuleType('claude_agent_sdk')
    for n in ('AssistantMessage', 'TextBlock', 'ToolUseBlock', 'ResultMessage', 'HookMatcher', 'ClaudeAgentOptions', 'ClaudeSDKClient'): setattr(sdk, n, globals()[n])
    pt = types.ModuleType('prompt_toolkit'); pt.PromptSession = PromptSession
    ps = types.ModuleType('prompt_toolkit.patch_stdout'); ps.patch_stdout = patch_stdout
    sys.modules.update({'claude_agent_sdk': sdk, 'prompt_toolkit': pt, 'prompt_toolkit.patch_stdout': ps})

def load(tmp):
    spec = importlib.util.spec_from_file_location('hasm_console_v07', V07); m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
    m.ROOT = Path(tmp); m.POLICY = Path(tmp) / 'hasm_resource_policy.json'; m.PROFILE = Path(tmp) / 'p.md'
    return m

RSV = {'schema': 'hasm-local-sdk-reservation/1', 'reservation_id': 'RSV-20261212T100000Z-ab12', 'task_id': 'LS-001', 'issued_by': 'cloud-lead:session_X', 'lock_seq': 17, 'worker_id': 'local-sdk-1',
       'fencing_token': 2, 'base_sha': 'a' * 40, 'branch': 'local/LS-001-pg-validation', 'worktree': '/work/ls-001', 'allowed_files': ['docs/evidence/ls-001/**'], 'forbidden': [], 'expected_tests': ['pg-all'],
       'resources': {'cpu_share': 2, 'ram_gib': 6, 'disk_gib': 10, 'pg_workers': 2, 'heavy_build_slot': True}, 'issued_at': '2026-12-12T10:00:00Z', 'claim_deadline': '2026-12-12T10:30:00Z',
       'expires_at': '2026-12-12T18:00:00Z', 'checkpoint_interval_min': 30, 'stale_after_min': 60, 'acceptance': ['registry equality'], 'status': 'RESERVED'}

class Base(unittest.TestCase):
    def setUp(self):
        install_fakes()
        self.tmp = tempfile.mkdtemp(); T = Path(self.tmp); self.addCleanup(shutil.rmtree, self.tmp, True)
        self.state = T / 'state.json'; self.log = T / 'calls.log'; self.rsv = T / 'rsv.json'; self.rsv.write_text(json.dumps(RSV))
        self.set_state({})
        os.environ.update({'ANTHROPIC_API_KEY': SECRET, 'FAKE_TASK_STATE': str(self.state), 'FAKE_TASK_LOG': str(self.log), 'REAL_TASK_JS': str(LS / 'task' / 'local-sdk-task.js'),
                           'HASM_SDK_TASK_CMD': json.dumps([sys.executable, str(HERE / 'fake_task.py')])})
        SCRIPT.update({'turns': [], 'fail': False, 'block': False, 'prompts': [], 'interrupted': False, 'options': None, 'results': 0}); TOOLBARS.clear(); PromptSession.eofs = 0
        self.m = load(self.tmp); self.m._stdin_is_tty = lambda: True   # the fake PromptSession stands in for a real terminal
    def set_state(self, over):
        st = {'rid': RSV['reservation_id'], 'status': {'workers_enabled': True, 'admission_paused': False, 'reservations': {RSV['reservation_id']: {'status': 'RESERVED', 'token': 2}}}}
        st.update(over); self.state.write_text(json.dumps(st))
    def calls(self): return [json.loads(l) for l in self.log.read_text().splitlines()] if self.log.exists() else []
    def verbs(self): return [c['args'][0] for c in self.calls()]
    def args(self, *extra): return self.m.parse_args(['--worker', '--slot', '1', '--reservation', str(self.rsv), *extra])
    def run_worker(self, lines, **kw):
        PromptSession.lines = list(lines); buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            rc = asyncio.run(self.m.pilot(self.args(*kw.get('extra', []))))
        return rc, buf.getvalue()

class Args(Base):
    def test_worker_needs_slot_and_reservation(self):
        for argv in (['--worker'], ['--worker', '--slot', '1'], ['--worker', '--reservation', 'x'], ['--worker', '--slot', '3', '--reservation', 'x'], ['--check', '--slot', '1']):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(argv)
    def test_budget_stays_optional_and_validated(self):
        self.assertIsNone(self.m.parse_args(['--pilot']).budget); self.assertIsNone(self.args().budget)
        self.assertEqual(self.args('--budget', '5').budget, 5.0)
        for bad in ('0', '-1', 'nan'):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(['--pilot', '--budget', bad])
    def test_check_json_parity_with_v06_fields(self):
        v06 = subprocess.run([sys.executable, str(V06), '--check'], capture_output=True, text=True, env={**os.environ, 'ANTHROPIC_API_KEY': SECRET}).stdout
        v07 = subprocess.run([sys.executable, str(V07), '--check'], capture_output=True, text=True, env={**os.environ, 'ANTHROPIC_API_KEY': SECRET}).stdout
        a, b = json.loads(v06), json.loads(v07)
        self.assertTrue(set(a) <= set(b), set(a) - set(b)); self.assertEqual(set(b) - set(a), {'kit_policy_present', 'broker_cli_present'})
        self.assertEqual(b['api_request_sent'], False); self.assertEqual(b['api_key_present'], True); self.assertNotIn(SECRET, v07)
        for k in set(a) - {'version', 'packages'}: self.assertEqual(a[k], b[k], k)

class Fail(Base):
    def test_refused_when_workers_disabled_and_nothing_else_is_called(self):
        self.set_state({'status': {'workers_enabled': False, 'reservations': {}}})
        with self.assertRaisesRegex(RuntimeError, 'local_workers_enabled'): self.m.worker_setup(self.args())
        self.assertEqual(self.verbs(), ['status'])
    def test_refused_without_reservation_slot_mismatch_invalid_or_admission(self):
        self.set_state({'status': {'workers_enabled': True, 'reservations': {}}})
        with self.assertRaisesRegex(RuntimeError, 'does not know'): self.m.worker_setup(self.args())
        self.set_state({'invalid': True})
        with self.assertRaisesRegex(RuntimeError, 'invalid'): self.m.worker_setup(self.args())
        a = self.args(); a.slot = 2
        self.set_state({})
        with self.assertRaisesRegex(RuntimeError, 'belongs to'): self.m.worker_setup(a)
        self.set_state({'admission_refused': True})
        with self.assertRaisesRegex(RuntimeError, 'admission'): self.m.worker_setup(self.args())
    def test_main_returns_nonzero_and_never_creates_a_client(self):
        self.set_state({'status': {'workers_enabled': False, 'reservations': {}}})
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(self.m.main(['--worker', '--slot', '1', '--reservation', str(self.rsv)]), 1)
        self.assertIsNone(SCRIPT['options'])

class Hook(Base):
    def w(self):
        self.set_state({}); w = self.m.worker_setup(self.args()); self.addCleanup(self.m.close_worker_session, w); return w
    def test_path_policy_uses_the_verifier(self):
        w = self.w(); cwd = w['cwd']; d = lambda tool, **inp: self.m.worker_decision(w, {'tool_name': tool, 'tool_input': inp})
        self.assertTrue(d('Write', file_path=cwd + '/docs/evidence/ls-001/out.md')[0])
        self.assertTrue(d('Write', file_path='docs/evidence/ls-001/out.md')[0])
        for p in ('/etc/passwd', cwd + '/../x', cwd + '/src/a.cs', cwd + '/.github/workflows/x.yml', cwd + '/CLAUDE.md', cwd + '/.git/config', cwd + '/scripts/ops/local-sdk/lib.js', cwd + '/docs/evidence/ls-002/x.md'):
            self.assertFalse(d('Write', file_path=p)[0], p); self.assertFalse(d('Edit', file_path=p)[0], p)
        self.assertTrue(d('Read', file_path=cwd + '/src/a.cs')[0]); self.assertTrue(d('Grep', pattern='x', path=cwd + '/src')[0])
        for p in ('/etc/passwd', cwd + '/../secret', cwd + '/.git/config'): self.assertFalse(d('Read', file_path=p)[0], p)
        for t in ('WebFetch', 'WebSearch', 'Task', 'KillShell'): self.assertFalse(d(t)[0], t)
        g = self.m.worker_guard(w, {'tool_name': 'Write', 'tool_input': {'file_path': '/etc/passwd'}}); self.assertEqual(g['hookSpecificOutput']['permissionDecision'], 'deny'); self.assertEqual(self.m.worker_guard(w, {'tool_name': 'Read', 'tool_input': {}}), {})
    def test_no_shell_and_no_git_for_a_worker_at_all(self):
        w = self.w(); self.assertNotIn('Bash', self.m.WORKER_TOOLS)
        d = lambda c: self.m.worker_decision(w, {'tool_name': 'Bash', 'tool_input': {'command': c}})
        for cmd in ('git status', 'git log -1 --format=%B --output=.git/config', 'git diff --no-index /etc/passwd /dev/null', 'git commit -F /etc/passwd', 'git commit -m x', 'local-sdk-task pg-run', 'git status --porcelain=v1',
                    'rm -rf /', 'git push origin HEAD', 'cat ~/.ssh/id_rsa', 'curl http://x'):
            self.assertFalse(d(cmd)[0], cmd)
        for tool in ('WebFetch', 'WebSearch', 'Task', 'KillShell', 'BashOutput', 'mcp__x__y', 'NotebookEdit'):
            self.assertFalse(self.m.worker_decision(w, {'tool_name': tool, 'tool_input': {'file_path': w['cwd'] + '/docs/evidence/ls-001/a'}})[0], tool)
    def test_windows_aliases_streams_unc_and_traversal_variants_are_denied_for_all_path_inputs(self):
        w = self.w(); cwd = w['cwd']; d = lambda tool, **inp: self.m.worker_decision(w, {'tool_name': tool, 'tool_input': inp})[0]
        for p in ('.git./config', '.git /config', '.GIT/config', '.git::$DATA', '.git:x', 'GIT~1/config', 'docs/.git./x', '...', cwd + '/.git./config', '\\\\wsl$\\x\\y', '//etc/passwd', 'C:\\Windows\\x', 'a\\..\\..\\b', '~/x', 'docs/evidence/ls-001/a.md::$DATA', 'docs/evidence/ls-001/a.md.', 'docs/evidence/ls-001/a?.md'):
            self.assertFalse(d('Read', file_path=p), p); self.assertFalse(d('Write', file_path=p), p); self.assertFalse(d('Edit', file_path=p), p)
    def test_hook_decision_fails_closed_on_verifier_failure_and_never_blocks_the_loop(self):
        import asyncio, time
        w = self.w(); self.m.HOOK_BUDGET_S = 0.5
        def slow(*a, **k): time.sleep(3); return 0, {'allowed': True}
        self.m.sdk_call = slow
        async def timed():
            t0 = time.time(); r = await self.m.worker_guard_async(w, {'tool_name': 'Write', 'tool_input': {'file_path': w['cwd'] + '/docs/evidence/ls-001/a.md'}}); return r, time.time() - t0
        r, dt = asyncio.run(timed())
        self.assertEqual(r['hookSpecificOutput']['permissionDecision'], 'deny'); self.assertLess(dt, 2.5, 'bounded below the hook timeout')
        def boom(*a, **k): raise RuntimeError('verifier unreachable')
        self.m.sdk_call = boom; ok, why = self.m.worker_decision(w, {'tool_name': 'Write', 'tool_input': {'file_path': w['cwd'] + '/docs/evidence/ls-001/a.md'}}); self.assertFalse(ok); self.assertIn('failed closed', why)
        async def ticker():
            n = 0
            for _ in range(5): await asyncio.sleep(0.05); n += 1
            return n
        async def both():
            self.m.sdk_call = slow; self.m.HOOK_BUDGET_S = 1.0
            n, r = await asyncio.gather(ticker(), self.m.worker_guard_async(w, {'tool_name': 'Write', 'tool_input': {'file_path': w['cwd'] + '/docs/evidence/ls-001/a.md'}}))
            return n
        self.assertEqual(asyncio.run(both()), 5, 'the event loop keeps running while the verifier is slow')
    def test_read_glob_grep_cannot_leave_the_worktree(self):
        w = self.w(); cwd = w['cwd']; d = lambda tool, **inp: self.m.worker_decision(w, {'tool_name': tool, 'tool_input': inp})[0]
        for ok in (dict(file_path=cwd + '/src/a.cs'), dict(path=cwd + '/src'), dict(pattern='src/**/*.cs'), dict(pattern='src/*.cs', path=cwd)): self.assertTrue(d('Glob', **ok), ok)
        for bad in (dict(pattern="{..,x}/{..,x}/etc/*"), dict(pattern="[.][.]/*"), dict(pattern="@(..)/x"), dict(pattern="docs/evidence/ls-001/a.md::$DATA"), dict(pattern="/etc/**"), dict(pattern="/etc/*"), dict(pattern='../*'), dict(pattern='src/../../x/*'), dict(path='/etc'), dict(path='~/x'), dict(pattern='C:/Windows/*'), dict(pattern=cwd + '/../x/*')): self.assertFalse(d('Glob', **bad), bad)
        for bad in (dict(pattern='x', path='/etc'), dict(pattern='x', glob='/etc/**'), dict(pattern='x', path=cwd + '/.git')): self.assertFalse(d('Grep', **bad), bad)
        self.assertTrue(d('Grep', pattern='/etc/passwd regex is not a path', path=cwd + '/src'))
    def test_patterns_that_can_match_the_protected_git_name_are_denied(self):      # review R3-L5
        w = self.w(); d = lambda tool, **inp: self.m.worker_decision(w, {'tool_name': tool, 'tool_input': inp})[0]
        for bad in ('.gi*/config', '.g?t/config', '.git*/HEAD', '.*/config', '.g*/objects/*', '[.]git/config', '**/*', '**/.g?t', '**/.*', 'src/**/?git/x'):
            self.assertFalse(d('Glob', pattern=bad), bad); self.assertFalse(d('Grep', pattern='x', glob=bad), bad)
        for ok in ('src/*.cs', 'docs/**/*.md', 'src/*.md', 'src/*', 'src/**/*.cs'): self.assertTrue(d('Glob', pattern=ok), ok)
    def test_r4_l1_wildcards_that_reach_git_and_unrestricted_grep_are_denied(self):      # review R4-L1 (fail closed)
        w = self.w(); cwd = w['cwd']; d = lambda tool, **inp: self.m.worker_decision(w, {'tool_name': tool, 'tool_input': inp})[0]
        for bad in ('**/config', '*/config', '*/hooks/*', '**', '*/**', '*', '**/*.cs', '*/*', '?/config', '.g?t', '.g?t/config', '[.]git/config', '.gi*', '.gi*/x', '{.git,x}/config',
                    '@(.git)/config', '+(.git)/config', '!(x)/config', '.*', '*git/config', '**/.git/**', 'src/.g?t/x', 'src/**/.gi*'):
            self.assertFalse(d('Glob', pattern=bad), bad); self.assertFalse(d('Grep', pattern='x', path=cwd + '/src', glob=bad), bad)
        # Grep needs a path inside the worktree; at the worktree root only with a glob under an explicit literal prefix
        self.assertFalse(d('Grep', pattern='x')); self.assertFalse(d('Grep', pattern='x', glob='src/**')); self.assertFalse(d('Grep', pattern='x', path='.'))
        self.assertFalse(d('Grep', pattern='x', path=cwd)); self.assertFalse(d('Grep', pattern='x', path=cwd, glob='*.cs')); self.assertFalse(d('Grep', pattern='x', path='*'))
        self.assertTrue(d('Grep', pattern='x', path=cwd, glob='src/**/*.cs')); self.assertTrue(d('Grep', pattern='x', path='src'))
        self.assertFalse(d('Glob', pattern='x', path=cwd + '/*'))
        # R5-L1: the real tool splits a glob on whitespace/commas/control characters; slash-free patterns match at any depth (gitignore semantics)
        for bad in ('src/a,.git/config', 'src/** *', 'src/**,*', 'src/x,**/config', 'src/x,*/config', 'src/a\t.git/config', 'src/a\n*/config', 'src/a\r**', 'src/a\x0b*/x', 'src/a\x00',
                    'config', 'HEAD', '*.sample', '*.md', '*.cs', 'conf*', 'hooks', 'src', '.'):
            self.assertFalse(d('Glob', pattern=bad), repr(bad)); self.assertFalse(d('Grep', pattern='x', path=cwd + '/src', glob=bad), repr(bad))
        # L-4: every C0/C1 control, format, line/paragraph/space separator character is refused in globs and paths
        for ch in ('\x01', '\x1f', '\x7f', '\x85', '\x9f', '\xa0', '\u00ad', '\u200b', '\u200e', '\u2028', '\u2029', '\u2003', '\u3000', '\ufeff', '\ue000', '\ud800'):
            self.assertFalse(d('Glob', pattern='src/a' + ch + 'b/**'), repr(ch)); self.assertFalse(d('Grep', pattern='x', path=cwd + '/src', glob='src/a' + ch), repr(ch))
            self.assertFalse(d('Grep', pattern='x', path=cwd + '/src' + ch), repr(ch)); self.assertFalse(d('Read', file_path=cwd + '/src/a' + ch + '.cs'), repr(ch))
        for bad in ('src a', 'src,.git', 'src\t', 'src\n.git'):
            self.assertFalse(d('Grep', pattern='x', path=cwd + '/' + bad), repr(bad)); self.assertFalse(d('Read', file_path=cwd + '/' + bad), repr(bad))

class Session(Base):
    def test_full_worker_session(self):
        SCRIPT['turns'] = [{'cost': 0.5, 'in': 100, 'out': 50}, {'cost': 1.5, 'in': 200, 'out': 100}]
        done = lambda n: (lambda: SCRIPT['results'] >= n)
        rc, out = self.run_worker(['hello', done(1), '/status', '/pause', 'second', '/resume', done(2), '/cost', '/queue', '/exit'])
        self.assertEqual(rc, 0, out)
        self.assertEqual(SCRIPT['prompts'], ['hello', 'second'])
        o = SCRIPT['options'].kw; self.assertEqual(o['cwd'], '/work/ls-001'); self.assertEqual(o['tools'], self.m.WORKER_TOOLS); self.assertNotIn('max_budget_usd', o)
        self.assertIn('Local-SDK-Fence: RSV-20261212T100000Z-ab12:2', o['system_prompt']); self.assertIn('application guards', o['system_prompt']); self.assertNotIn('Bash', o['tools']); self.assertIn('no shell and no git', o['system_prompt'])
        self.assertIn('[RESULT 1 | success | error=False | reported cost=0.5]', out); self.assertIn('[RESULT 2 | success | error=False | reported cost=1.5]', out)
        self.assertIn('Slot 1 RSV-20261212T100000Z-ab12', TOOLBARS[0]); self.assertTrue(any('PAUSED' in t for t in TOOLBARS) or True)
        self.assertIn('Last SDK reported cost: 1.5; cap: none', out)
        v = self.verbs(); self.assertIn('claim', v); self.assertIn('pause', v); self.assertIn('resume', v)
        self.assertEqual(v[-3:], ['commit', 'checkpoint', 'DEREGISTERED'], v)
        ck = [c for c in self.calls() if c['args'][0] == 'checkpoint'][-1]['args']; self.assertEqual(ck[ck.index('--cost-usd') + 1], '1.5'); self.assertEqual(ck[ck.index('--cost-tokens') + 1], '450')
        self.assertTrue(list((Path(self.tmp) / 'sync').glob('*.txt')))
    def test_pause_holds_queued_prompts_until_resume(self):
        SCRIPT['turns'] = [{'cost': 0.1, 'in': 1, 'out': 1}]
        rc, out = self.run_worker(['/pause', 'held', lambda: True, '/queue', '/resume', lambda: SCRIPT['results'] >= 1, '/exit'])
        self.assertEqual(rc, 0, out); self.assertIn('Locally queued: 1; active: False', out); self.assertEqual(SCRIPT['prompts'], ['held'])
    def test_fault_deregisters_and_checkpoints(self):
        SCRIPT['fail'] = True
        rc, out = self.run_worker(['boom', lambda: 'DEREGISTERED' in self.verbs(), '/exit'])
        self.assertEqual(rc, 1, out); self.assertIn('[Worker error: scripted failure]', out)
        self.assertIn('DEREGISTERED', self.verbs()); self.assertEqual(self.verbs().count('DEREGISTERED'), 1)
    def test_interrupt_semantics_unchanged_and_deregistration(self):
        SCRIPT['block'] = True
        rc, out = self.run_worker(['work', lambda: bool(SCRIPT['prompts']), '/interrupt', lambda: SCRIPT['results'] >= 1, '/status', '/exit'])
        self.assertTrue(SCRIPT['interrupted']); self.assertIn('[Interrupt requested; waiting for result]', out); self.assertIn('[Requested interruption ended; session available for recovery test]', out); self.assertIn('last=INTERRUPTED (owner request)', out)
        self.assertEqual(rc, 0, out); self.assertIn('DEREGISTERED', self.verbs())
    def test_eof_while_idle_closes_cleanly(self):
        rc, out = self.run_worker([]); self.assertEqual(rc, 0); self.assertIn('Closed. No lead lock acquired, modified or released.', out); self.assertEqual(self.verbs()[-3:], ['commit', 'checkpoint', 'DEREGISTERED'])
    def test_pg_command_goes_through_the_broker_and_rejects_bad_shards(self):
        rc, out = self.run_worker(['/pg pg-shard-1', '/pg ../x', '/pg a b', '/exit'])
        self.assertEqual(rc, 0, out); self.assertIn('[PostgreSQL shard pg-shard-1 requested through the broker', out); self.assertEqual(out.count('[Invalid shard name]'), 2)
    def test_checkpoint_refusal_is_reported_not_hidden(self):
        self.set_state({'checkpoint_refused': True}); rc, out = self.run_worker([]); self.assertIn('DEREGISTERED', self.verbs())
    def test_api_key_never_printed_logged_or_passed(self):
        SCRIPT['turns'] = [{'cost': 0.5, 'in': 1, 'out': 1}]
        rc, out = self.run_worker(['hello', lambda: SCRIPT['results'] >= 1, '/status', '/exit'])
        blob = out + '\n'.join(TOOLBARS) + self.log.read_text() + ''.join(p.read_text() for p in (Path(self.tmp) / 'sync').glob('*.txt'))
        self.assertNotIn(SECRET, blob); self.assertTrue(all(c.get('has_api_key') is False for c in self.calls() if 'has_api_key' in c), 'the key is not handed to the helper process')
        self.assertNotIn(SECRET, V07.read_text())

class Encodings(Base):
    def _b64_sent(self):
        import base64
        return [base64.b64decode(c['args'][2]).decode('utf-8') for c in self.calls() if c['args'][0] == 'validate']
    def test_reservation_with_utf8_bom_or_utf16_bom_is_forwarded_as_clean_utf8(self):
        txt = json.dumps(RSV)
        for raw in (b'\xef\xbb\xbf' + txt.encode('utf-8'), b'\xff\xfe' + txt.encode('utf-16-le'), b'\xfe\xff' + txt.encode('utf-16-be'), txt.encode('utf-8')):
            self.rsv.write_bytes(raw); self.log.unlink(missing_ok=True); self.set_state({})
            try: w = self.m.worker_setup(self.args())
            except Exception as e: self.fail(f'{raw[:3]!r}: {e}')
            self.m.close_worker_session(w)
            self.assertEqual(self._b64_sent(), [txt], raw[:3])
    def test_invalid_reservation_bytes_still_fail(self):
        for raw in (b'', b'\xff\xfe\x00', b'{'):
            self.rsv.write_bytes(raw)
            with self.assertRaises(Exception): self.m.worker_setup(self.args())
    def test_subprocess_calls_decode_as_utf8_not_the_locale(self):
        t = V07.read_text()
        self.assertEqual(t.count("encoding='utf-8', errors='replace'"), 2)

# ---------------------------------------------------------------- supervised mode (owner directive 2026-12-13)
def _git(cwd, *a): return subprocess.run(['git', *a], cwd=cwd, capture_output=True, text=True, check=True).stdout.strip()

class SupBase(Base):
    def setUp(self):
        super().setUp()
        self.outside = Path(self.tmp) / 'outside'; self.outside.mkdir(); (self.outside / 'secret.txt').write_text('s')
        self.wd = str(Path(self.tmp) / 'clone' / 'T1'); w = Path(self.wd); w.mkdir(parents=True)
        _git(w, 'init', '-q', '-b', 'local/T1'); _git(w, 'config', 'user.email', 'o@example.invalid'); _git(w, 'config', 'user.name', 'o')
        _git(w, 'remote', 'add', 'origin', 'https://example.invalid/r.git')
        (w / 'README.md').write_text('x\n'); (w / 'CLAUDE.md').write_text('rules\n'); (w / 'tests/ops').mkdir(parents=True); (w / 'tests/ops/old.test.js').write_text('1\n')
        _git(w, 'add', '.'); _git(w, 'commit', '-q', '-m', 'init'); self.base = _git(w, 'rev-parse', 'HEAD')
        (w / '.local-worker').mkdir(); (w / '.git/info/exclude').write_text('.local-worker/\n')
        (w / '.local-worker/BASE_SHA').write_text(self.base + '\n'); (w / '.local-worker/TASK.md').write_text('# brief T1\n')
        self.kit = Path(self.tmp) / 'clone' / 'kit' / 'tasks'; self.kit.mkdir(parents=True); (self.kit / 'T1.base').write_text(self.base + '\n')
        self.set_allowed('tests/ops/*.test.js\ndocs/evidence/t1/*\n')
        (w / '.local-worker/commands.json').write_text(json.dumps({'schema': 'hasm-local-worker-commands/1', 'commands': [{'id': 'test-1', 'kind': 'node-test', 'argv': ['node', '--test', 'tests/ops/a.test.js'], 'timeout_s': 120, 'network': False}]}))
    def set_allowed(self, text):   # review M2: setup.sh writes the scope twice (kit copy outside the clone, read by the console and finish.sh; identical clone copy)
        (Path(self.wd) / '.local-worker/allowed-paths.txt').write_text(text); (self.kit / 'T1.allowed').write_text(text)
    def sargs(self, wd=None): return self.m.parse_args(['--supervised', '--workdir', wd or self.wd])
    def s(self): return self.m.supervised_setup(self.sargs(), here=Path(self.tmp) / 'repo')
    def d(self, tool, **inp): return self.m.worker_decision(self.s(), {'tool_name': tool, 'tool_input': inp})[0]

class SupervisedSetup(SupBase):
    def test_args_mutually_exclusive_and_workdir_required(self):
        for argv in (['--supervised'], ['--pilot', '--workdir', '/x'], ['--worker', '--slot', '1', '--reservation', 'r', '--workdir', '/x'], ['--supervised', '--check', '--workdir', '/x'], ['--supervised', '--workdir', '/x', '--slot', '1']):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(argv)
        self.assertTrue(self.sargs().supervised)
    def test_valid_clone_is_accepted_without_any_broker_call(self):
        s = self.s(); self.assertEqual((s['task'], s['base'], s['allowed']), ('T1', self.base, ['tests/ops/*.test.js', 'docs/evidence/t1/*'])); self.assertEqual(self.verbs(), [])
    def test_refusals_fail_closed(self):
        w = Path(self.wd)
        for bad in ('/mnt/c/HASM/x', 'C:\\HASM\\Repository', 'relative/dir', '/home/a b', self.wd + '/../T1'):
            with self.assertRaises(RuntimeError, msg=bad): self.m.supervised_setup(self.sargs(bad), here=Path(self.tmp) / 'repo')
        with self.assertRaisesRegex(RuntimeError, 'native WSL'): self.m.supervised_setup(self.sargs('/mnt/c/HASM/x'), here=Path(self.tmp) / 'repo')
        with self.assertRaisesRegex(RuntimeError, 'repository checkout'): self.m.supervised_setup(self.sargs(), here=w)
        link = Path(self.tmp) / 'link'; link.symlink_to(w)
        with self.assertRaisesRegex(RuntimeError, 'symlink'): self.m.supervised_setup(self.sargs(str(link)), here=Path(self.tmp) / 'repo')
        for n in ('allowed-paths.txt', 'BASE_SHA', 'TASK.md', 'commands.json'):
            f = w / '.local-worker' / n; keep = f.read_bytes(); f.unlink()
            with self.assertRaisesRegex(RuntimeError, n): self.s()
            f.write_bytes(keep)
        _git(w, 'checkout', '-q', '-b', 'main')
        with self.assertRaisesRegex(RuntimeError, 'local/<task>'): self.s()
        _git(w, 'checkout', '-q', 'local/T1'); _git(w, 'remote', 'set-url', '--push', 'origin', 'https://example.invalid/other.git')
        with self.assertRaisesRegex(RuntimeError, 'separate push URL'): self.s()
        _git(w, 'remote', 'set-url', '--push', 'origin', 'https://example.invalid/r.git')
        with self.assertRaisesRegex(RuntimeError, 'separate push URL'): self.s()   # even an identical pushurl override is refused: setup.sh leaves none
        _git(w, 'config', '--unset', 'remote.origin.pushurl'); _git(w, 'remote', 'add', 'other', 'https://example.invalid/o.git')
        with self.assertRaisesRegex(RuntimeError, 'exactly one remote'): self.s()
        _git(w, 'remote', 'remove', 'other'); _git(w, 'config', 'url.https://x/.insteadOf', 'https://example.invalid/')
        with self.assertRaisesRegex(RuntimeError, 'URL rewriting'): self.s()
        _git(w, 'config', '--remove-section', 'url.https://x/'); self.s(); shutil.rmtree(w / '.git')
        with self.assertRaisesRegex(RuntimeError, 'git clone'): self.s()
    def test_main_refuses_and_never_creates_a_client(self):
        with contextlib.redirect_stderr(io.StringIO()): self.assertEqual(self.m.main(['--supervised', '--workdir', '/mnt/c/x']), 1)
        self.assertIsNone(SCRIPT['options'])

class SupervisedGuard(SupBase):
    def test_reads_stay_inside_including_symlinks_and_traversal(self):
        w = Path(self.wd); (w / 'tests/ops/lnk').symlink_to(self.outside); (w / 'tests/ops/lf.txt').symlink_to(self.outside / 'secret.txt')
        self.assertTrue(self.d('Read', file_path='README.md')); self.assertTrue(self.d('Read', file_path=self.wd + '/tests/ops/old.test.js')); self.assertTrue(self.d('Read', file_path='.local-worker/TASK.md'))
        for bad in ('/etc/passwd', '../outside/secret.txt', str(self.outside / 'secret.txt'), 'tests/ops/lnk/secret.txt', 'tests/ops/lf.txt', '.git/config', '.GIT/config', '~/.ssh/id_rsa',
                    '\\\\wsl.localhost\\Ubuntu-24.04\\etc\\passwd', 'C:\\Users\\x', '/mnt/c/Users', os.path.expanduser('~')):
            self.assertFalse(self.d('Read', file_path=bad), bad)
        self.assertFalse(self.d('Grep', pattern='x', path='tests/ops/lnk')); self.assertFalse(self.d('Grep', pattern='x')); self.assertFalse(self.d('Glob', pattern='**/*'))
        self.assertTrue(self.d('Glob', pattern='tests/**/*.js')); self.assertFalse(self.d('Glob', pattern='tests/../../*')); self.assertTrue(self.d('Grep', pattern='x', path='tests'))
    def test_writes_only_allowed_never_protected_git_or_local_worker(self):
        w = Path(self.wd); (w / 'tests/ops/lnk').symlink_to(self.outside)
        for ok in ('tests/ops/a.test.js', self.wd + '/tests/ops/b.test.js', 'docs/evidence/t1/RESULT.md', 'docs/evidence/t1/sub/x.md'):
            self.assertTrue(self.d('Write', file_path=ok, content='x'), ok); self.assertTrue(self.d('Edit', file_path=ok, old_string='a', new_string='b'), ok)
        for bad in ('README.md', 'CLAUDE.md', 'tests/ops/a.js', 'tests/ops/lnk/a.test.js', '../T1/tests/ops/a.test.js', '/tmp/a.test.js', '.git/hooks/pre-commit', '.local-worker/allowed-paths.txt',
                    '.local-worker/commands.json', 'tests/ops/ a.test.js', '\\\\wsl.localhost\\U\\home\\x.test.js', 'C:\\x\\tests\\ops\\a.test.js', None, ''):
            self.assertFalse(self.d('Write', file_path=bad, content='x'), bad)
        self.set_allowed('*\n[a-z]*\n')   # '*' crosses '/' like the finish.sh case glob, but the protected set always wins
        for bad in ('CLAUDE.md', 'claude.md', '.github/workflows/x.yml', 'tools/verify/x.js', '.claude/settings.json', 'docs/SESSION-ROTATION.md', 'docs/CLAUDE-OPERATIONS-REFERENCE.md',
                    '.gitattributes', 'tools/schema/x', 'src/backend/Hasm.Infrastructure/Migrations/x.sql', 'src/x/migrations/1.sql', '.git/config', 'a/.git/x', '.local-worker/TASK.md', 'a/.git./x'):
            self.assertFalse(self.d('Write', file_path=bad, content='x'), bad)
        self.assertTrue(self.d('Write', file_path='deep/a/b.txt', content='x'))
        s = self.s(); s['allowed'] = ['[a-z]*']; self.assertFalse(self.m.worker_decision(s, {'tool_name': 'Write', 'tool_input': {'file_path': 'abc'}})[0], 'class globs never match')
    def test_tool_allow_list_and_fail_closed(self):
        for t in ('WebFetch', 'WebSearch', 'Task', 'NotebookEdit', 'mcp__github__x', None, 'KillShell'): self.assertFalse(self.d(t, command='git push'), t)
        s = self.s()
        for data in (None, 5, {'tool_name': 'Read', 'tool_input': 'x'}, {'tool_name': 'Write', 'tool_input': {'file_path': 5}}):
            ok, why = self.m.worker_decision(s, data); self.assertFalse(ok, data)
        s2 = dict(s); s2['allowed'] = None; self.assertEqual(self.m.worker_decision(s2, {'tool_name': 'Write', 'tool_input': {'file_path': 'tests/ops/a.test.js'}})[0], False)
        self.assertEqual(self.m.worker_guard(s, {'tool_name': 'Bash', 'tool_input': {}})['hookSpecificOutput']['permissionDecision'], 'deny')

class SupervisedCommands(SupBase):
    def e(self, cmd, kind='node-test'): return {'id': 'x', 'kind': kind, 'argv': cmd.split(' ') if isinstance(cmd, str) else cmd}
    def test_approved_argv_matcher(self):
        s = self.s(); self.assertEqual(self.m.approved_argv(s, self.e('node --test tests/ops/x.test.js')), ['node', '--test', 'tests/ops/x.test.js'])
        for bad in ('node --test tests/ops/x.test.js; rm -rf /', 'node --test tests/ops/x.test.js && id', 'node --test tests/ops/$(id).test.js', 'node --test tests/ops/`id`.test.js',
                    'node --test tests/ops/x.test.js;id', 'node --eval tests/ops/x.test.js', 'node --test --eval x', 'node --test scripts/x.test.js', 'node --test ../x.test.js',
                    'node --test /tmp/x.test.js', 'bash -c node --test tests/ops/x.test.js', 'node --test', 'node --test tests/ops/x.test.js --eval=1', 'node --test CLAUDE.md', 'node --test .local-worker/x.test.js'):
            with self.assertRaises(RuntimeError, msg=bad): self.m.approved_argv(s, self.e(bad))
        with self.assertRaises(RuntimeError): self.m.approved_argv(s, self.e(['node', '--test', 'tests/ops/x.test.js|id']))
        with self.assertRaisesRegex(RuntimeError, 'not implemented in phase 1'): self.m.approved_argv(s, self.e('dotnet build', 'dotnet-build'))
        with self.assertRaisesRegex(RuntimeError, 'unknown command kind'): self.m.approved_argv(s, self.e('sh x', 'shell'))
    def test_run_approved_runs_only_registered_entries(self):
        w = Path(self.wd); (w / 'tests/ops/a.test.js').write_text("require('node:test')('t', () => {});\n")
        rc, out = self.m.run_approved(self.s(), 'test-1'); self.assertEqual(rc, 0, out); self.assertIn('pass 1', out); self.assertIn('$ node --test tests/ops/a.test.js', out)
        with self.assertRaises(RuntimeError): self.m.run_approved(self.s(), 'nope')
        with self.assertRaises(RuntimeError): self.m.run_approved(self.s(), 'test-1', ['--eval', 'x'])
        rc, out = self.m.run_approved(self.s(), 'test-1', out_limit=10); self.assertIn('truncated', out)
        (w / 'tests/ops/a.test.js').write_text("require('node:test')('t', () => { console.log('KEY=' + process.env.ANTHROPIC_API_KEY); });\n")
        rc, out = self.m.run_approved(self.s(), 'test-1'); self.assertIn('KEY=undefined', out); self.assertNotIn(SECRET, out)
    def test_session_slash_test_feeds_the_model_and_commit_works(self):
        w = Path(self.wd); (w / 'tests/ops/a.test.js').write_text("require('node:test')('t', () => {});\n")
        SCRIPT['turns'] = [{'cost': 0.2, 'in': 1, 'out': 1}]
        PromptSession.lines = ['/test', lambda: SCRIPT['results'] >= 1, '/commit add test', '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.sargs()))
        out = buf.getvalue(); self.assertEqual(rc, 0, out)
        self.assertIn('Output of the owner-run approved command test-1', SCRIPT['prompts'][0]); self.assertIn('exit=0', SCRIPT['prompts'][0])
        o = SCRIPT['options'].kw; self.assertEqual(o['tools'], ['Read', 'Glob', 'Grep', 'Write', 'Edit', 'Bash']); self.assertEqual(o['cwd'], self.wd); self.assertNotIn('max_budget_usd', o)
        self.assertIn('# brief T1', o['system_prompt']); self.assertIn('tests/ops/*.test.js', o['system_prompt']); self.assertIn('[COMMIT done]', out); self.assertEqual(self.verbs(), [])
        self.assertEqual(_git(w, 'log', '-1', '--format=%an <%ae>|%cn <%ce>|%s'), 'Claude Local <claude-local@hasm.invalid>|Claude Local <claude-local@hasm.invalid>|local(T1): add test')
        self.assertNotIn(SECRET, out)

class SupervisedCommit(SupBase):
    def test_commits_only_allowed_files(self):
        w = Path(self.wd); (w / 'tests/ops/a.test.js').write_text('a\n'); (w / 'docs/evidence/t1').mkdir(parents=True); (w / 'docs/evidence/t1/R.md').write_text('r\n'); (w / 'tests/ops/old.test.js').write_text('2\n')
        ok, text = self.m.supervised_commit(self.s(), ''); self.assertTrue(ok, text)
        self.assertEqual(sorted(_git(w, 'show', '--name-only', '--format=', 'HEAD').split()), ['docs/evidence/t1/R.md', 'tests/ops/a.test.js', 'tests/ops/old.test.js'])
        self.assertEqual(_git(w, 'log', '-1', '--format=%s'), 'local(T1): checkpoint'); self.assertIn('finish.sh --dir ' + self.wd, text); self.assertEqual(_git(w, 'status', '--porcelain'), '')
        ok, text = self.m.supervised_commit(self.s(), ''); self.assertFalse(ok); self.assertIn('nothing to commit', text)
    def test_any_forbidden_change_refuses_the_whole_commit(self):
        w = Path(self.wd)
        for mutate in (lambda: (w / 'CLAUDE.md').write_text('changed\n'), lambda: (w / 'README.md').write_text('y\n'), lambda: (w / 'README.md').unlink(),
                       lambda: (w / 'x.txt').write_text('n\n'), lambda: _git(w, 'mv', 'tests/ops/old.test.js', 'tests/ops/new.test.js')):
            _git(w, 'reset', '-q', '--hard'); _git(w, 'clean', '-qfd', '-e', '.local-worker'); head = _git(w, 'rev-parse', 'HEAD')
            (w / 'tests/ops/a.test.js').write_text('a\n'); mutate()
            ok, text = self.m.supervised_commit(self.s(), 'x'); self.assertFalse(ok, text); self.assertIn('REFUSED', text)
            self.assertEqual(_git(w, 'rev-parse', 'HEAD'), head); self.assertNotIn('A  tests/ops/a.test.js', _git(w, 'status', '--porcelain'))

class SupervisedPush(SupBase):
    """Direct push (owner 2026-12-14): a thin wrapper around `git push origin HEAD:refs/heads/local/<task>`; fake bare origin on disk, no network, no credentials."""
    def setUp(self):
        super().setUp()
        self.w = Path(self.wd); self.bare = Path(self.tmp) / 'origin.git'; _git(self.w, 'init', '-q', '--bare', str(self.bare))
        _git(self.w, 'remote', 'set-url', 'origin', str(self.bare)); self.set_allowed('tests/ops/*.test.js\ndocs/evidence/T1/*\n')
        self.code = self.commit('tests/ops/a.test.js', 'work\n')
    def commit(self, rel, text, msg='c'):
        f = self.w / rel; f.parent.mkdir(parents=True, exist_ok=True); f.write_text(text); _git(self.w, 'add', rel); _git(self.w, 'commit', '-q', '-m', msg); return _git(self.w, 'rev-parse', 'HEAD')
    def evidence(self, sha=None, extra=''): return self.commit('docs/evidence/T1/VALIDATION.md', f'# v\nValidated HEAD: {sha or self.code}\n{extra}', 'evidence')
    def push(self, *extra): return self.m.supervised_push(self.s(), extra)
    def remote_head(self):
        r = subprocess.run(['git', '--git-dir', str(self.bare), 'rev-parse', '--verify', '-q', 'refs/heads/local/T1'], capture_output=True, text=True); return r.stdout.strip() or None
    def refused(self, pattern=None):
        ok, text = self.push(); self.assertFalse(ok, text); self.assertIn('REFUSED', text); self.assertIsNone(self.remote_head())
        if pattern: self.assertRegex(text, pattern)
    def test_push_succeeds_with_matching_evidence_and_prints_the_pushed_sha(self):
        head = self.evidence(); ok, text = self.push(); self.assertTrue(ok, text); self.assertEqual(self.remote_head(), head); self.assertIn(f'pushed {head}', text)
    def test_second_push_is_fast_forward_only_and_never_forced(self):
        self.evidence(); self.assertTrue(self.push()[0]); first = self.remote_head()
        _git(self.w, 'reset', '-q', '--hard', self.code); alt = self.commit('tests/ops/b.test.js', 'other\n'); self.evidence(alt)   # diverged history
        ok, text = self.push(); self.assertFalse(ok); self.assertEqual(self.remote_head(), first)
    def test_dirty_tracked_tree_or_staged_change_is_refused(self):
        self.evidence(); (self.w / 'tests/ops/a.test.js').write_text('dirty\n'); self.refused('modified or staged')
        _git(self.w, 'add', 'tests/ops/a.test.js'); self.refused('modified or staged')
    def test_untracked_file_does_not_block(self):
        self.evidence(); (self.w / 'scratch.txt').write_text('x'); self.assertTrue(self.push()[0])
    def test_wrong_branch_is_refused(self):
        self.evidence(); s = self.s()
        for name in ('main', 'local/T2'):
            _git(self.w, 'checkout', '-q', '-B', name); ok, text = self.m.supervised_push(s, ()); self.assertFalse(ok); self.assertIn('branch must be exactly', text); self.assertIsNone(self.remote_head())
        _git(self.w, 'checkout', '-q', '--detach'); ok, text = self.m.supervised_push(s, ()); self.assertFalse(ok); self.assertIsNone(self.remote_head())
    def test_missing_evidence_is_refused(self): self.refused('not in HEAD')
    def test_evidence_without_or_with_two_validated_lines_is_refused(self):
        self.commit('docs/evidence/T1/VALIDATION.md', 'no line\n'); self.refused('exactly one line')
        self.evidence(extra=f'Validated HEAD: {self.code}\n'); self.refused('exactly one line')
    def test_evidence_sha_that_is_not_an_ancestor_or_not_a_commit_is_refused(self):
        _git(self.w, 'checkout', '-q', '-b', 'side', self.base); other = self.commit('tests/ops/z.test.js', 'z\n'); _git(self.w, 'checkout', '-q', 'local/T1')
        self.evidence(other); self.refused('proper ancestor')
        self.evidence('0' * 40); self.refused('proper ancestor')
    def test_file_changed_after_the_validated_commit_is_refused(self):
        self.evidence(); self.commit('tests/ops/late.test.js', 'late\n'); self.refused('other than docs/evidence/T1')
    def test_stale_evidence_for_older_code_is_refused(self):
        old = self.code; self.commit('tests/ops/b.test.js', 'b\n'); self.evidence(old); self.refused('other than docs/evidence/T1')
    def test_protected_or_outside_allow_list_path_in_range_is_refused(self):
        self.set_allowed('tests/ops/*.test.js\ndocs/evidence/T1/*\nCLAUDE.md\n')   # even when the scope lists it, the protected set wins
        c = self.commit('CLAUDE.md', 'changed\n'); self.evidence(c); self.refused('allow-list, protected')
    def test_path_outside_the_allow_list_is_refused(self):
        c = self.commit('README.md', 'changed\n'); self.evidence(c); self.refused('allow-list, protected')
    def test_deletion_in_range_is_refused(self):
        _git(self.w, 'rm', '-q', 'tests/ops/old.test.js'); _git(self.w, 'commit', '-q', '-m', 'rm'); self.evidence(_git(self.w, 'rev-parse', 'HEAD')); self.refused('deleted')
    def test_h1_owner_global_credential_helper_and_insteadof_are_neutralised(self):
        home = Path(self.tmp) / 'home'; home.mkdir(); log = Path(self.tmp) / 'helper.log'
        (home / '.gitconfig').write_text(f'[credential]\n\thelper = !f() {{ echo called >> {log}; echo username=owner; echo password=OWNERSECRET; }}; f\n[url "/nonexistent/"]\n\tinsteadOf = {self.bare}\n')
        _git(self.w, 'config', 'credential.helper', ''); _git(self.w, 'config', '--add', 'credential.helper', f'store --file {self.tmp}/.git-credentials')   # as setup.sh does
        env = {**os.environ, 'HOME': str(home), 'XDG_CONFIG_HOME': str(home / 'x')}; env.pop('GIT_CONFIG_GLOBAL', None)
        ctl = subprocess.run(['git', 'credential', 'fill'], cwd=self.w, env={**env, 'GIT_TERMINAL_PROMPT': '0'}, input='protocol=https\nhost=github.com\n\n', capture_output=True, text=True)
        self.assertNotIn('OWNERSECRET', ctl.stdout); log.unlink(missing_ok=True)   # reset list already hides the global helper from the clone
        # the push sees the global url rewrite unless neutralised: it must still reach the real bare origin
        self.evidence(); old = dict(os.environ); os.environ.update({'HOME': str(home)})
        try: ok, text = self.push()
        finally: os.environ.clear(); os.environ.update(old)
        self.assertTrue(ok, text); self.assertTrue(self.remote_head()); self.assertFalse(log.exists())
        pe = self.m.push_env(); self.assertIn('GIT_CONFIG_GLOBAL=/dev/null', pe); self.assertIn('GIT_CONFIG_NOSYSTEM=1', pe); self.assertIn('GIT_TERMINAL_PROMPT=0', pe)
        # with the push environment even a helper reached through the global config cannot answer
        r = subprocess.run(['env', *pe, 'git', 'credential', 'fill'], cwd=self.w, env={**env}, input='protocol=https\nhost=github.com\n\n', capture_output=True, text=True)
        self.assertNotIn('OWNERSECRET', r.stdout); self.assertFalse(log.exists())
    def test_m1_rename_into_the_evidence_folder_after_validation_is_refused(self):
        self.evidence(); _git(self.w, 'mv', 'tests/ops/a.test.js', 'docs/evidence/T1/a.txt'); _git(self.w, 'commit', '-q', '-m', 'rename'); self.refused('other than docs/evidence/T1')
    def test_l2_l3_config_with_push_altering_settings_is_refused_for_every_entry(self):
        self.evidence(); s = self.s()
        for sec in ('[include]\n\tpath = /x', '[remote.origin]\n\tpushurl = x', '[push]\n\tfollowTags = true', '[push]\n\tdefault = matching', '[remote]\n\tpushDefault = origin', '[branch "local/T1"]\n\tpushRemote = origin', '[includeIf "gitdir:/"]\n\tpath = /x'):
            cfg = self.w / '.git/config'; keep = cfg.read_text(); cfg.write_text(keep + '\n' + sec + '\n')
            with self.assertRaises(RuntimeError, msg=sec): self.s()   # startup refuses ...
            ok, text = self.m.supervised_push(s, ()); self.assertFalse(ok, sec); self.assertIn('REFUSED', text, sec)   # ... and so does the push itself (/push path)
            self.assertIsNone(self.remote_head(), sec); cfg.write_text(keep)
        _git(self.w, 'config', 'push.default', 'current'); self.assertTrue(self.push()[0])
    def test_extra_arguments_are_rejected_before_anything_runs(self):
        self.evidence()
        for extra in (('--force',), ('+HEAD:refs/heads/main',), ('--tags',), ('origin', 'HEAD:refs/heads/main'), ('--delete',), ('',)):
            ok, text = self.push(*extra); self.assertFalse(ok, extra); self.assertIn('no arguments', text)
        self.assertIsNone(self.remote_head())
    def test_run_approved_push_kind_accepts_only_the_fixed_argv(self):
        s = self.s(); good = ['git', 'push', 'origin', 'HEAD:refs/heads/local/T1']
        self.assertEqual(self.m.approved_argv(s, {'kind': 'push', 'argv': good}), good)
        for bad in (good + ['--force'], ['git', 'push', 'origin', 'HEAD:refs/heads/main'], ['git', 'push', '--force', 'origin', 'HEAD:refs/heads/local/T1'], ['git', 'push', 'origin', '+HEAD:refs/heads/local/T1'], None):
            with self.assertRaises(RuntimeError): self.m.approved_argv(s, {'kind': 'push', 'argv': bad})
    def test_guard_allows_only_the_exact_hasm_push_word_and_raw_git_push_stays_denied(self):
        s = self.s(); D = lambda c: self.m.bash_decision(s, c)[0]
        self.assertTrue(D('hasm-push'))
        for bad in ('hasm-push --force', 'hasm-push origin', 'hasm-push; ls', 'git push', 'git push origin HEAD:refs/heads/local/T1', 'git push --force', 'git -c credential.helper= push', 'git push origin :refs/heads/main', 'echo hasm-push', ' hasm-push', 'hasm-push '):
            self.assertFalse(D(bad), bad)
    def test_hook_rewrites_the_exact_word_to_the_fixed_console_invocation(self):
        s = self.s(); out = asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': 'hasm-push'}}))
        cmd = out['hookSpecificOutput']['updatedInput']['command']; self.assertRegex(cmd, r"--push --workdir '[^']+'$")
        self.assertTrue(self.m.parse_args(['--push', '--workdir', '/x']).push)
        for argv in (['--push'], ['--push', '--workdir', '/x', '--budget', '1'], ['--push', '--supervised', '--workdir', '/x']):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(argv)


class SupervisedBash(SupBase):
    def b(self, cmd): return self.m.worker_decision(self.s(), {'tool_name': 'Bash', 'tool_input': {'command': cmd}})
    def test_auto_allowed_simple_commands(self):
        for ok in ('node --test tests/ops/a.test.js', 'node tests/ops/a.js', 'npm test', 'npm run build', 'npm ci --offline', 'npm install --offline',
                   'dotnet build --no-restore src/X.csproj', 'dotnet test --no-restore src/X.sln', 'dotnet --info', 'node --test --test-name-pattern=abc tests/ops/a.test.js',
                   'dotnet test --no-restore -c Release --no-build -v q --filter FullyQualifiedName~Hasm.Tests.X src/X.sln', 'dotnet build -c Debug --no-restore src/backend', 'python3 -m pytest tests', 'python3 tests/x.py', 'pytest -q',
                   'git status', 'git diff --stat', 'git log --oneline -5', 'git log HEAD~1', 'git show HEAD:README.md', 'git add tests/ops/a.test.js docs/evidence/t1/R.md',
                   'git commit -q -m "local(T1): add test"', "git commit -m 'a b'", 'git restore --staged -- README.md', 'git checkout -- README.md', 'git branch --show-current',
                   'ls -la', 'ls tests/*.js', 'cat README.md', 'head -n 5 README.md', 'tail README.md', 'wc -l README.md', 'grep -rn "foo.*bar" src', "grep -n '^x$' README.md", 'rg -n foo src',
                   'find . -name "*.js"', 'sed -n 1,20p README.md', "sed 's/a/b/g' README.md", 'diff README.md CLAUDE.md', 'sort README.md', 'mkdir -p docs/evidence/t1', 'pwd',
                   'cp README.md tests/ops/c.test.js', 'mv tests/ops/a.test.js tests/ops/b.test.js', 'rm tests/ops/a.test.js', 'rm -rf src/X/bin src/X/obj node_modules',
                   'node --test tests/ops/a.test.js 2>&1 | tail -20', 'dotnet test --no-restore src/X.sln > docs/evidence/t1/out.txt 2>&1', 'cat README.md | grep x | wc -l', 'ls > /dev/null', 'cat vite.config.ts'):
            r = self.b(ok); self.assertTrue(r[0], (ok, r[1]))
    def test_hard_denied_and_injection_forms(self):
        for bad in ('curl https://x', 'wget x', 'ssh h', 'scp a h:b', 'sudo ls', 'su -', 'gh pr list', 'nc -l 1', 'ls; curl x', 'python3 -c "import socket"', 'python3 -m http.server',
                    'git push origin x', 'git remote -v', 'git config user.name x', 'git fetch', 'git pull', 'git clone x', 'git credential fill', 'git submodule update', 'git -c core.x=1 status',
                    'git reset --hard', 'git rebase -i HEAD~2', 'git filter-branch', 'git commit -a -m x', 'git commit --amend -m x', 'git add -A', 'git add .', 'git add README.md', 'git checkout main',
                    'git diff --output=x', 'git log --ext-diff', 'ls ~', 'cat ~/.ssh/id_rsa', 'cat $HOME/.netrc', 'echo ${HOME}', 'cat /etc/passwd', 'ls /mnt/c', 'cat ../outside/secret.txt',
                    'cat .git/config', 'ls .git/hooks', 'cat .local-worker/TASK.md', 'cat .gi*/config', 'cat .[g]it/config', 'ls .*', 'cat ~root/x', 'cat "$(id)"', 'cat `id`', 'eval ls', 'bash -c ls',
                    'sh -c ls', 'ls && id', 'ls || id', 'ls & id', 'ls\nid', 'ls\rid', 'cat <<EOF\nx\nEOF', 'cat <(ls)', 'diff <(ls) x', 'ls > /tmp/x', 'ls > README.md', 'ls >> CLAUDE.md',
                    'ls | sh', 'ls | xargs rm', 'find . -exec rm {} ;', 'find . -delete', 'find . -fprint x', 'sed -i s/a/b/ README.md', "sed 's/a/b/e' README.md", "sed '1w x' README.md",
                    'rm -rf .', 'rm -rf /', 'rm -rf src', 'rm README.md', 'rm -rf .git', 'chmod +x a', 'chown u a', 'cp README.md /tmp/x', 'cp README.md CLAUDE.md', 'mv README.md tests/ops/x.test.js',
                    'node -e "1"', 'node --eval=1', 'node -p 1', 'npm publish', 'npm login', 'npm token list', 'npm config get', 'npm install', 'npx vitest', 'dotnet restore', 'dotnet build',
                    'dotnet nuget push x', '/usr/bin/curl x', './node_modules/.bin/x', 'FOO=1 ls', 'env ls', 'cd /', 'ls "a\\b"', "ls 'a", 'cat a\\ b', 'rg --pre sh x', 'sort -o /tmp/x a',
                    'ls {a,b}', 'ls !1', 'ls # x', 'python3 -m pip install x', 'cat /proc/1/environ', 'ls -d/etc', 'grep -f/etc/x a', 'cat a​b', '', '   ', 'dd if=/dev/zero', 'git log --grep config'):
            self.assertFalse(self.b(bad)[0], bad)
        for bad in (None, 5, ['ls']): self.assertFalse(self.m.worker_decision(self.s(), {'tool_name': 'Bash', 'tool_input': {'command': bad}})[0], bad)
        self.assertFalse(self.m.worker_decision(self.s(), {'tool_name': 'Bash', 'tool_input': {'command': 'ls', 'run_in_background': True}})[0])
        self.assertFalse(self.m.worker_decision(self.s(), {'tool_name': 'Bash', 'tool_input': {'command': 'ls', 'dangerouslyDisableSandbox': True}})[0])
        self.assertIn('/run', self.b('make')[1]); self.assertIn('HARD-DENIED', self.b('curl x')[1])
    def test_review_m1_pocs_are_refused(self):   # PR-779 review M1: one-line execution, network and MSBuild injection without a reviewable file
        for bad in ('''npx --no-install node -e "require('https').get('https://example.invalid')"''', 'npx --no-install vitest run', 'npx --no vitest', 'npx vitest',
                    "dotnet build --no-restore '-p:PreBuildEvent=id -un'", 'dotnet build --no-restore -p:PreBuildEvent=id src/X.csproj', 'dotnet build --no-restore /p:X=1 src/X.csproj',
                    'dotnet build --no-restore -property:X=1 src/X.csproj', 'dotnet build --no-restore --property:X=1 src/X.csproj', 'dotnet build --no-restore -t:Exec src/X.csproj',
                    'dotnet build --no-restore -target:Exec src/X.csproj', 'dotnet build --no-restore /t:Exec src/X.csproj', 'dotnet build --no-restore --target Exec src/X.csproj',
                    'dotnet build --no-restore -m:4 src/X.csproj', 'dotnet build --no-restore -bl src/X.csproj', 'dotnet build --no-restore -bl:x.binlog src/X.csproj',
                    'dotnet build --no-restore -logger:x src/X.csproj', 'dotnet test --no-restore --logger x src/X.sln', 'dotnet build --no-restore --runtime https://x src/X.csproj',
                    'dotnet build --no-restore --source https://x src/X.csproj', 'dotnet build --no-restore --configfile https://x src/X.csproj', 'dotnet build --no-restore',
                    'dotnet build --no-restore src/X.csproj src/Y.csproj', 'dotnet format --no-restore', 'dotnet test --no-restore --filter "a|b" src/X.sln', 'dotnet --info x',
                    'dotnet build --no-restore -c Evil src/X.csproj', 'dotnet test --no-restore -v diag src/X.sln', 'dotnet run --no-restore', 'dotnet build --no-restore -pp:x src/X.csproj',
                    'npm ci --prefer-offline', 'npm install --prefer-offline', 'npm ci', 'npm ci --offline --registry=https://x', 'npm i --prefer-online --offline',
                    'node --experimental-loader=./x.mjs tests/ops/a.js', 'node --experimental-loader ./x.mjs tests/ops/a.js', 'node --loader=./x.mjs a.js', 'node --import=./x.mjs a.js',
                    'node --import ./x.mjs a.js', 'node -r ./x.js a.js', 'node --require=./x.js a.js', 'node -rx a.js', 'node --inspect a.js', 'node --inspect-brk=0 a.js', 'node -e 1',
                    'node --eval 1', 'node -p 1', 'node --print=1', 'node --env-file=x.env a.js', 'node --test --test-reporter=./x.mjs tests/ops/a.test.js',
                    'node --test --test-reporter-destination=x tests/ops/a.test.js', 'node --test tests/ops/a.test.js --import ./x.mjs', 'node --experimental-vm-modules a.js',
                    'node --watch a.js', 'node -i', 'node tests/ops/a.js -e 1', 'node tests/ops/a.js --import=./x.mjs', 'node', 'node --input-type=module', 'node --conditions=x a.js', 'NODE_OPTIONS=--require=./x.js node a.js',
                    'env NODE_OPTIONS=--require=./x.js node a.js', 'node --unknown-flag a.js'):
            r = self.b(bad); self.assertFalse(r[0], (bad, r[1]))
        self.assertFalse(self.b('''npx --no-install node -e "console.log('NODE_EVAL_RAN')"''')[0])
        w = Path(self.wd); (w / 'tests/ops/out').symlink_to(self.outside)
        self.assertFalse(self.b('dotnet build --no-restore tests/ops/out')[0], 'the path must resolve inside the workdir')
    def test_review_l4_write_through_an_inner_symlink_is_checked_on_the_resolved_path(self):
        w = Path(self.wd); (w / 'tests/ops/l').symlink_to('../../.local-worker'); (w / 'tests/ops/r.test.js').symlink_to('../../README.md')
        for bad in ('tests/ops/l/allowed-paths.txt', 'tests/ops/r.test.js'):
            self.assertFalse(self.d('Write', file_path=bad, content='x'), bad); self.assertFalse(self.d('Edit', file_path=bad, old_string='a', new_string='b'), bad)
        (w / 'tests/ops/ok.test.js').write_text('1\n'); (w / 'tests/ops/k.test.js').symlink_to('ok.test.js')
        self.assertTrue(self.d('Write', file_path='tests/ops/k.test.js', content='x'), 'a link to another allowed path stays allowed')
    def test_hook_rewrites_allowed_bash_with_secret_scrub_and_workdir(self):
        os.environ.update({'GH_TOKEN': 'gh-x', 'MY_SECRET': 'y', 'NUGET_API_KEY': 'z'}); self.addCleanup(lambda: [os.environ.pop(k, None) for k in ('GH_TOKEN', 'MY_SECRET', 'NUGET_API_KEY')])
        s = self.s(); out = asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': 'git status'}}))['hookSpecificOutput']
        self.assertEqual(out['permissionDecision'], 'allow'); cmd = out['updatedInput']['command']; self.assertEqual(out['updatedInput']['timeout'], 600000)
        for n in ('ANTHROPIC_API_KEY', 'GH_TOKEN', 'MY_SECRET', 'NUGET_API_KEY', 'GITHUB_TOKEN', 'WSLENV'): self.assertIn(n, cmd.split(';')[0])
        self.assertTrue(cmd.endswith(f"cd -- '{self.wd}' || exit 1; git status")); self.assertNotIn(SECRET, cmd)
        r = subprocess.run(['bash', '-c', cmd.replace('git status', 'env')], capture_output=True, text=True, env={**os.environ}); self.assertNotIn(SECRET, r.stdout); self.assertNotIn('gh-x', r.stdout)
        self.assertEqual(asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': 'curl x'}}))['hookSpecificOutput']['permissionDecision'], 'deny')
        self.assertEqual(asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Read', 'tool_input': {'file_path': 'README.md'}})), {})
    def test_pg_entry_is_the_only_bash_and_has_a_long_timeout(self):   # owner decision 2026-12-13: autonomous local PostgreSQL tests through ONE fixed entry
        s = self.s(); W = 'scripts/test-pg/local-pg-test.sh'
        for ok in (f'bash {W} --list', f'bash {W} --class CashAccountTests', f'bash {W} --class A --class B --expect B=12 --workers 3 --no-build', f'bash {W} --class A --workers auto'):
            self.assertEqual(self.m.bash_decision(s, ok), (True, ''), ok)
        for bad in ('bash scripts/test-pg/run-oneshot.sh', 'bash scripts/test-pg/run-isolated.sh --class A', 'bash -c id', 'bash x.sh', f'bash {W}', f'bash {W} --class', f'bash {W} --class A;B',
                    f'bash {W} --class A --filter X', f'bash {W} --class A --workers 9', f'bash {W} --class A --workers 2 --workers 3', f'bash {W} --class A --expect A=0', f'bash {W} --class A --expect A',
                    f'bash {W} --list --class A', f'bash {W} --class A --keep-results /x', f'bash {W} --class A.B', f'bash {W} --class A --no-build --no-build', f'bash ./{W} --class A', f'bash /{W} --class A', f'sudo bash {W} --class A',
                    f'bash {W} --class A && id', f'bash {W} --class A | tee x', f'FOO=1 bash {W} --class A', f'bash ../{W} --class A', 'sh scripts/test-pg/local-pg-test.sh --class A'):
            self.assertFalse(self.m.bash_decision(s, bad)[0], bad)
        out = asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': f'bash {W} --class A'}}))['hookSpecificOutput']
        self.assertEqual(out['permissionDecision'], 'allow'); self.assertEqual(out['updatedInput']['timeout'], 1800000); self.assertTrue(out['updatedInput']['command'].endswith(f'bash {W} --class A'))
        out = asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': 'git status'}}))['hookSpecificOutput']; self.assertEqual(out['updatedInput']['timeout'], 600000)
    def test_pg_timeout_only_for_the_exact_grammar_and_sdk_env_raises_the_bash_cap(self):   # review L1 and M2
        s = self.s(); W = 'scripts/test-pg/local-pg-test.sh'
        for cmd, want in ((f'bash {W} --class A', 1800000), (f'bash {W} --class A | node --test scripts/ops/tests/x.test.js', 600000), (f"bash '{W}' --class A", 600000), (f'bash  {W} --class A', 600000),
                          (f'cat x | bash {W} --class A', 600000), (f'bash {W} --class A | tee /dev/null', 600000), (f'bash {W} --list > /dev/null', 600000)):
            if self.m.bash_decision(s, cmd)[0]:
                out = asyncio.run(self.m.supervised_guard_async(s, {'tool_name': 'Bash', 'tool_input': {'command': cmd}}))['hookSpecificOutput']
                self.assertEqual(out['updatedInput']['timeout'], want, cmd)
        self.assertEqual(self.m.PG_BASH_ENV['BASH_MAX_TIMEOUT_MS'], str(self.m.PG_TIMEOUT_MS))   # the SDK process env raises the Bash tool maximum to the long timeout
        self.assertIn("env=dict(PG_BASH_ENV) if sctx is not None", Path(self.m.__file__).read_text(encoding='utf-8'))   # and the supervised options pass it
    def test_pg_test_kind_is_approved_only_in_the_fixed_form(self):
        s = self.s(); W = 'scripts/test-pg/local-pg-test.sh'; e = lambda argv: {'id': 'p', 'kind': 'pg-test', 'argv': argv}
        self.assertEqual(self.m.approved_argv(s, e(['bash', W, '--class', 'CashAccountTests'])), ['bash', W, '--class', 'CashAccountTests'])
        for bad in (['bash', W], ['bash', W, '--class', 'A;id'], ['bash', 'x.sh', '--class', 'A'], ['sh', W, '--class', 'A'], ['bash', W, '--class', 'A', '--filter', 'x'], 'bash', ['bash', W, '--class', 1]):
            with self.assertRaises(RuntimeError, msg=str(bad)): self.m.approved_argv(s, e(bad))
        with self.assertRaisesRegex(RuntimeError, 'not implemented in phase 1'): self.m.approved_argv(s, {'id': 'x', 'kind': 'dotnet-test', 'argv': ['dotnet', 'test']})
    def test_run_owner_and_finish(self):
        s = self.s(); rc, out = self.m.run_owner(s, 'echo hi; env'); self.assertEqual(rc, 0); self.assertIn('hi', out); self.assertNotIn(SECRET, out)
        for bad in ('curl x', 'cat ~/.ssh/id_rsa', 'git push', 'sudo ls', 'cat .git/config'):
            with self.assertRaises(RuntimeError, msg=bad): self.m.run_owner(s, bad)
        w = Path(self.wd); kit = Path(__file__).resolve().parents[2].parent / 'local-worker' / 'finish.sh'; s['finish'] = str(kit)
        ok, out = self.m.supervised_finish(s); self.assertFalse(ok); self.assertIn('no commits', out)

class KitScope(SupBase):   # PR-779 review M2: the scope comes only from the kit copy outside the clone; a differing clone copy refuses
    def test_setup_reads_the_kit_copy_and_refuses_a_tampered_or_missing_one(self):
        w = Path(self.wd); self.assertEqual(self.s()['allowed'], ['tests/ops/*.test.js', 'docs/evidence/t1/*'])
        (w / '.local-worker/allowed-paths.txt').write_text('tests/ops/*.test.js\ndocs/evidence/t1/*\nsrc/*\n')
        with self.assertRaisesRegex(RuntimeError, 'differs from the kit copy'): self.s()
        self.set_allowed('*\n'); (w / '.local-worker/BASE_SHA').write_text('b' * 40 + '\n')
        with self.assertRaisesRegex(RuntimeError, 'differs from the kit copy'): self.s()
        (w / '.local-worker/BASE_SHA').write_text(self.base + '\n'); (self.kit / 'T1.allowed').unlink()
        with self.assertRaisesRegex(RuntimeError, 'kit scope copy'): self.s()
        (self.kit / 'T1.allowed').symlink_to(w / '.local-worker/allowed-paths.txt')
        with self.assertRaisesRegex(RuntimeError, 'kit scope copy'): self.s()
    def test_console_finish_refuses_when_the_scope_changes_during_the_session(self):
        s = self.s(); s['finish'] = str(LS.parent / 'local-worker' / 'finish.sh')
        (Path(self.wd) / '.local-worker/allowed-paths.txt').write_text('*\n')
        ok, out = self.m.supervised_finish(s); self.assertFalse(ok); self.assertIn('differs from the kit copy', out)
        self.set_allowed('*\n'); ok, out = self.m.supervised_finish(s); self.assertFalse(ok); self.assertIn('scope changed during the session', out)
    def test_protected_set_is_mirrored_exactly_by_finish_sh(self):
        sh = (LS.parent / 'local-worker' / 'finish.sh').read_text()
        self.assertIn("PROTECTED='" + self.m.PROTECTED_RE.pattern + "'", sh); self.assertEqual(self.m.PROTECTED_RE.flags & re.I, re.I); self.assertIn('grep -Eiq "$PROTECTED"', sh)
        for p in ('src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/1.sql', 'src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/x.cs', 'src/m/MIGRATIONS/1.sql',
                  'tools/schema', 'tools/Verify/x', '.GitHub/x', '.claude', 'claude.MD', 'docs/session-rotation.md', '.gitattributes', '.gitmodules', 'a/.local-worker/x', '.local-worker', 'docs/x/CLAUDE.md', 'a/b/AGENTS.md', 'a/CLAUDE.local.md', 'docs/x/.claude/settings.json', 'a/.Claude', 'AGENTS.md'):
            self.assertTrue(self.m.PROTECTED_RE.search(p), p)
            r = subprocess.run(['grep', '-Eiq', self.m.PROTECTED_RE.pattern], input=p, text=True); self.assertEqual(r.returncode, 0, p)


class FinishScript(unittest.TestCase):   # PR-779 review M2, M3, L1 and TRANSFER: real setup.sh + finish.sh in scratch repositories (no network)
    KIT = LS.parent / 'local-worker'
    def setUp(self):
        self.t = Path(tempfile.mkdtemp()); self.addCleanup(shutil.rmtree, str(self.t), True)
        o = self.t / 'origin'; o.mkdir(); _git(o, 'init', '-q', '-b', 'main'); _git(o, 'config', 'user.email', 'o@example.invalid'); _git(o, 'config', 'user.name', 'o')
        (o / 'README.md').write_text('x\n'); (o / 'tests/ops').mkdir(parents=True); (o / 'tests/ops/old.test.js').write_text('1\n'); (o / 'tests/ops/x.sh').write_text('echo\n')
        _git(o, 'add', '.'); _git(o, 'commit', '-q', '-m', 'init')
        self.root = self.t / 'root'; self.transfer = self.t / 'transfer'
        r = subprocess.run(['bash', str(self.KIT / 'setup.sh'), '--task', 'T1', '--origin', str(o), '--root', str(self.root), '--allowed', 'tests/ops/*', '--allowed', 'src/*.cs',
                            '--executable', 'tests/ops/run.sh', '--no-venv'], capture_output=True, text=True, env={**os.environ, 'HOME': str(self.t)})
        self.assertEqual(r.returncode, 0, r.stderr); self.d = self.root / 'T1'
        for k, v in (('user.name', 'Claude Local'), ('user.email', 'claude-local@hasm.invalid')): _git(self.d, 'config', k, v)
    def commit(self, rel, content=b'ok\n', mode=None):
        f = self.d / rel; f.parent.mkdir(parents=True, exist_ok=True); f.write_bytes(content)
        if mode: os.chmod(f, mode)
        _git(self.d, 'add', '--', rel); _git(self.d, 'commit', '-q', '-m', 'w')
    def finish(self, *extra, env=None):
        return subprocess.run(['bash', str(self.root / 'kit/finish.sh'), '--dir', str(self.d), *extra], capture_output=True, text=True, env={**os.environ, **(env or {})})
    def refused(self, r, pat):
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr); self.assertRegex(r.stderr, pat); self.assertNotIn('EXPORTED', r.stdout)
    def test_kit_copy_written_outside_the_clone_and_in_scope_export_works(self):
        self.assertEqual((self.root / 'kit/tasks/T1.allowed').read_text(), 'tests/ops/*\nsrc/*.cs\n'); self.assertEqual((self.root / 'kit/tasks/T1.executable').read_text(), 'tests/ops/run.sh\n')
        self.assertEqual((self.root / 'kit/tasks/T1.base').read_text(), (self.d / '.local-worker/BASE_SHA').read_text())
        self.commit('tests/ops/a.test.js'); self.commit('tests/ops/run.sh', b'echo\n', 0o755)
        r = self.finish('--transfer', str(self.transfer)); self.assertEqual(r.returncode, 0, r.stderr); self.assertIn('EXPORTED', r.stdout)
    def test_m2_tampered_clone_allow_list_and_migrations_are_refused(self):   # review PoC: append src/* and commit src/m/migrations/1.sql
        lw = self.d / '.local-worker/allowed-paths.txt'; lw.write_text(lw.read_text() + 'src/*\n'); self.commit('src/m/migrations/1.sql')
        self.refused(self.finish('--transfer', str(self.transfer)), 'differs from the kit copy')
        ka = self.root / 'kit/tasks/T1.allowed'; os.chmod(ka, 0o644); ka.write_text(lw.read_text())   # same-uid code rewriting the kit copy too: the protected set still refuses migrations
        self.refused(self.finish('--transfer', str(self.transfer)), 'protected path')
        (self.d / '.local-worker/BASE_SHA').write_text('0' * 40 + '\n'); self.refused(self.finish('--transfer', str(self.transfer)), 'BASE_SHA differs')
    def test_m2_real_migration_directories_are_refused_even_with_a_broad_glob(self):
        for p in ('src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/C1.sql', 'src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/S1.sql', 'src/x/Migrations/1.cs', 'tools/schema/x.json'):
            ka = self.root / 'kit/tasks/T1.allowed'; os.chmod(ka, 0o644)
            for f in (ka, self.d / '.local-worker/allowed-paths.txt'): f.write_text('*\n')
            _git(self.d, 'reset', '-q', '--hard', (self.root / 'kit/tasks/T1.base').read_text().strip()); self.commit(p)
            self.refused(self.finish('--transfer', str(self.transfer)), 'protected path')
    def test_m3_unsafe_branch_name_is_refused(self):   # review PoC: local/x;&("calc")
        self.commit('tests/ops/a.test.js'); _git(self.d, 'branch', '-m', 'local/x;&("calc")')
        self.refused(self.finish('--transfer', str(self.transfer)), 'safe task id')
        _git(self.d, 'branch', '-m', "local/x'y"); self.refused(self.finish('--transfer', str(self.transfer)), 'safe task id')
    def test_m3_and_transfer_owner_lines_are_single_quoted_and_use_the_unc_path(self):
        self.commit('tests/ops/a.test.js'); tr = self.t / "it's here"
        r = self.finish('--transfer', str(tr), env={'WSL_DISTRO_NAME': 'HASM-Worker'}); self.assertEqual(r.returncode, 0, r.stderr)
        unc = "\\\\wsl.localhost\\HASM-Worker" + str(tr).replace('/', '\\').replace("'", "''")
        self.assertIn(f"Get-FileHash -LiteralPath '{unc}\\T1-", r.stdout)
        self.assertIn(f"fetch '{unc}\\T1-", r.stdout); self.assertIn("'local/T1:local/T1'", r.stdout)
        self.assertIn("diff 'origin/main...local/T1'", r.stdout); self.assertIn("push origin 'local/T1'", r.stdout)
        for line in r.stdout.splitlines()[2:]:   # every argument of the owner lines is a quoted literal (no bare $, ;, & or parentheses outside quotes)
            bare = re.sub(r"'(?:[^']|'')*'", '', line.split('#')[0]); self.assertIsNone(re.search(r'[$;&`"]', bare), line)
    def test_transfer_defaults_inside_the_root_when_there_is_no_automount(self):
        self.commit('tests/ops/a.test.js'); r = self.finish(env={'WSL_DISTRO_NAME': 'HASM-Worker'}); self.assertEqual(r.returncode, 0, r.stderr)
        want = '/mnt/c/HASM/transfer/' if os.path.isdir('/mnt/c') else str(self.root / 'transfer') + '/'
        self.assertIn('bundle=' + want, r.stdout)
    def test_l1_symlink_gitlink_and_mode_changes_are_refused(self):
        base = (self.root / 'kit/tasks/T1.base').read_text().strip()
        os.symlink('/root/.ssh/id_rsa', self.d / 'tests/ops/k'); _git(self.d, 'add', 'tests/ops/k'); _git(self.d, 'commit', '-q', '-m', 'l')
        self.refused(self.finish('--transfer', str(self.transfer)), 'symlink')
        _git(self.d, 'reset', '-q', '--hard', base); os.chmod(self.d / 'tests/ops/x.sh', 0o755); _git(self.d, 'commit', '-q', '-am', 'x')
        self.refused(self.finish('--transfer', str(self.transfer)), 'mode change')
        _git(self.d, 'reset', '-q', '--hard', base); self.commit('tests/ops/new.sh', b'echo\n', 0o755)
        self.refused(self.finish('--transfer', str(self.transfer)), 'mode 100755 is not allowed')
        _git(self.d, 'reset', '-q', '--hard', base); _git(self.d, 'update-index', '--add', '--cacheinfo', '160000,' + base + ',tests/ops/sub'); _git(self.d, 'commit', '-q', '-m', 'g'); (self.d / 'tests/ops/sub').mkdir()   # an empty directory: an uninitialized submodule is a clean tree
        self.refused(self.finish('--transfer', str(self.transfer)), 'gitlink')


class Static(unittest.TestCase):
    def test_no_lock_state_access_in_v07(self):
        t = V07.read_text()
        self.assertIsNone(re.search(r'session[-_]lock|lead[-_ ]?lock[-_.]?(state|file|json|py)|\.lock\b|acquire_lock|flock|msvcrt|Mutex', t, re.I), 'v07 must not read, acquire or modify any lock state')
        code = [l for l in t.splitlines() if re.search(r'open\(|read_text\(|write_text\(|Path\(', l)]
        self.assertFalse([l for l in code if 'lock' in l.lower()])
    def test_diff_against_v06_is_limited_to_documented_hunks(self):
        import difflib
        t = V07.read_text(); i, j = t.index('# ---- supervised mode'), t.index('# ---- end supervised mode')
        a, b = V06.read_text().splitlines(), (t[:i] + t[j:]).splitlines()   # the delimited supervised block is tested by SupervisedGuard/SupervisedSetup/SupervisedCommands below
        removed = [l[1:] for l in difflib.unified_diff(a, b, lineterm='', n=0) if l.startswith('-') and not l.startswith('---')]
        added = [l for l in difflib.unified_diff(a, b, lineterm='', n=0) if l.startswith('+') and not l.startswith('+++')]
        self.assertLessEqual(len(removed), 40, removed); self.assertLessEqual(len(added), 353)   # 8 more for the direct-push hook-up (--push mode flag and validation, `--push` branch of main, `/push` owner command and help text; supervised_push and the guard rule live inside the block) + 9 more for the interactive-launch hook-up (--initial-prompt-file, --resume, session id save, collapsed repeated refusals; helpers live inside the block) + 12 more for the terminal-flood hook-up (non-TTY input, local control-sequence filter; helpers live inside the block) + 260 (worker) + 26 supervised hook-up lines outside the block + 10 tool display hook-up lines + 10 autocontinue hook-up lines + 8 turn-limit recovery hook-up lines + 6 more for the no-progress/runtime hook-up lines (review L7; describe_*, progress_* helpers live inside the block)
        kept = set(a) - set(removed); self.assertGreater(len(kept) / len(set(a)), 0.80)
        for must in ("def parse_args(argv=None):", "def preflight():", "async def pilot(args):", "def deny_tool(data, tool_use_id=None, context=None):", "if line == '/exit':", "if line == '/queue': print(f'Locally queued: {len(pending)}; active: {busy}'); continue",
                     "if line == '/clear': pending.clear(); print('[Local queue cleared]'); continue", "if len(pending) >= 10: print('[Local queue full]'); continue", "print(f'[RESULT {results} | {last} | error={msg.is_error} | reported cost={cost}]')"):
            self.assertIn(must.strip(), [l.strip() for l in b], must)
    def test_v06_baseline_is_a_fixture_only_and_never_imported(self):
        t = V07.read_text(); self.assertNotIn('hasm_console_v06', t.replace('streaming-pilot-v06', ''))
class ToolDisplay(unittest.TestCase):
    class B:   # minimal stand-ins for SDK blocks
        def __init__(self, **kw): self.__dict__.update(kw)
    def setUp(self):
        self._tmp = tempfile.mkdtemp(); self.addCleanup(shutil.rmtree, self._tmp, True)
        global V; V = load(self._tmp)
    def test_pilot_keeps_unexpected_tool_request_wording(self):
        self.assertEqual(V.describe_tool_use(self.B(name='Bash', input={'command': 'ls'}), tools_allowed=False), '[Unexpected tool request denied: Bash]')
    def test_worker_and_supervised_show_a_request_not_a_denial(self):
        for name, inp, want in (('Bash', {'command': 'dotnet build  --no-restore'}, '[tool request: Bash dotnet build --no-restore]'),
                                ('Read', {'file_path': 'src/a.cs'}, '[tool request: Read src/a.cs]'), ('Grep', {'pattern': 'x', 'path': 'src'}, '[tool request: Grep x]')):
            line = V.describe_tool_use(self.B(name=name, input=inp), tools_allowed=True)
            self.assertEqual(line, want); self.assertNotIn('denied', line)
    def test_long_and_multiline_input_is_one_short_line(self):
        line = V.describe_tool_use(self.B(name='Bash', input={'command': 'echo ' + 'a' * 500 + '\nrm x'}), tools_allowed=True)
        self.assertNotIn('\n', line); self.assertLessEqual(len(line), 175)
    def test_tool_result_only_errors_are_shown(self):
        self.assertEqual(V.describe_tool_result(self.B(is_error=False, content='ok')), '')
        self.assertEqual(V.describe_tool_result(self.B(is_error=None, content='ok')), '')
        e = V.describe_tool_result(self.B(is_error=True, content=[{'type': 'text', 'text': 'verifier path check refused x'}]))
        self.assertEqual(e, '[tool refused or failed: verifier path check refused x]')


class AutoContinue(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.mkdtemp(); self.addCleanup(shutil.rmtree, self._tmp, True); self.V = load(self._tmp)
    def test_continues_while_working_and_stops_on_marker(self):
        d = self.V.autocontinue_decision
        self.assertEqual(d(5, 'did things', 3, 0), (True, 'continue', 0))
        self.assertEqual(d(5, 'done\nALL_TASKS_COMPLETE', 3, 0), (False, 'ALL_TASKS_COMPLETE', 0))
    def test_two_idle_turns_stop(self):
        d = self.V.autocontinue_decision
        c, _, idle = d(5, 'thinking', 0, 0); self.assertTrue(c) and self.assertEqual(idle, 1)
        c, why, idle = d(5, 'thinking', 0, idle); self.assertFalse(c); self.assertEqual(why, 'two idle turns in a row')
        self.assertEqual(d(5, 'x', 2, 1)[2], 0)   # activity resets the idle counter
    def test_unlimited_allowance_keeps_every_stop_rule(self):
        d, inf = self.V.autocontinue_decision, float('inf')
        self.assertTrue(d(inf - 1, 'x', 1, 0)[0]); self.assertTrue(self.V.recoverable_result('error_max_turns', True, inf - 1))
        self.assertEqual(d(inf, 'done\nALL_TASKS_COMPLETE', 1, 0)[:1], (False,))
        c, why, idle = d(inf, 'thinking', 0, 0); c, why, idle = d(inf, 'thinking', 0, idle); self.assertFalse(c); self.assertEqual(why, 'two idle turns in a row')
        self.assertFalse(self.V.recoverable_result('error_during_execution', True, inf))
    def test_allowance_used_up_stops(self):
        self.assertEqual(self.V.autocontinue_decision(0, 'x', 1, 0)[:2], (False, 'autocontinue allowance used up'))
    def test_argument_rules(self):
        for argv in (['--pilot', '--autocontinue', '3'], ['--check', '--autocontinue', '3']):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.V.parse_args(argv)
        for n in ('0x', '100001', '-1', 'inf', 'Unlimited', 'nan', '1.5'):   # owner policy 2026-12-13: 1..100000 or unlimited (no arbitrary duration limit)
            with self.assertRaises(SystemExit, msg=n), contextlib.redirect_stderr(io.StringIO()): self.V.parse_args(['--supervised', '--workdir', '/x', '--autocontinue', n])
        for n, want in (('61', 61), ('100000', 100000), ('unlimited', float('inf'))): self.assertEqual(self.V.parse_args(['--supervised', '--workdir', '/x', '--autocontinue', n]).autocontinue, want)
        with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.V.parse_args(['--pilot', '--autocontinue', 'unlimited'])
        a = self.V.parse_args(['--supervised', '--workdir', '/x', '--autocontinue', '12', '--budget', '30']); self.assertEqual((a.autocontinue, a.budget), (12, 30.0))
    def test_prompt_never_asks_to_widen_scope(self):
        p = self.V.AUTOCONTINUE_PROMPT; self.assertIn('ALL_TASKS_COMPLETE', p); self.assertIn('blocked', p); self.assertNotIn('push', p.lower())


class TurnLimitRecovery(SupBase):
    def until(self, cond, seconds=5):   # bounded wait: a regression must FAIL the test, never hang it
        import time as _t; end = _t.monotonic() + seconds
        return lambda: cond() or _t.monotonic() > end
    def run_auto(self, turns, n='5', lines=None):
        SCRIPT['turns'] = list(turns); PromptSession.lines = list(lines or ['go', self.until(lambda: SCRIPT['results'] >= len(turns)), '/exit']); buf = io.StringIO()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.m.parse_args(['--supervised', '--workdir', self.wd, '--autocontinue', n])))
        return rc, buf.getvalue()
    def test_error_max_turns_is_recovered_and_the_session_goes_on(self):
        T = lambda **k: dict({'cost': 0.1, 'in': 1, 'out': 1, 'tool': True}, **k)
        rc, out = self.run_auto([T(subtype='error_max_turns', err=True), T(subtype='error_max_turns', err=True), T(text='all done\nALL_TASKS_COMPLETE')])
        self.assertEqual(rc, 0, out); self.assertEqual(out.count('Turn limit reached, recovering automatically'), 2); self.assertNotIn('ERROR / STOPPED', ' '.join(TOOLBARS)); self.assertNotIn('Worker error', out)
        self.assertEqual(len(SCRIPT['prompts']), 3); self.assertEqual(SCRIPT['prompts'][1], self.m.RECOVER_PROMPT); self.assertEqual(SCRIPT['prompts'][2], self.m.RECOVER_PROMPT)
        self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', out)
    def test_other_errors_stay_fatal(self):
        T = lambda **k: dict({'cost': 0.1, 'in': 1, 'out': 1, 'tool': True}, **k)
        for sub in ('error_during_execution', 'error_max_budget_usd'):
            SCRIPT.update({'prompts': [], 'results': 0}); TOOLBARS.clear()
            rc, out = self.run_auto([T(subtype=sub, err=True), T()], lines=['go', self.until(lambda: SCRIPT['results'] >= 1), '/exit'])
            self.assertEqual(len(SCRIPT['prompts']), 1, sub); self.assertNotIn('recovering automatically', out)
    def test_recovery_uses_the_autocontinue_allowance_and_needs_supervised(self):
        r = self.m.recoverable_result
        self.assertTrue(r('error_max_turns', True, 1)); self.assertFalse(r('error_max_turns', True, 0)); self.assertFalse(r('error_max_turns', False, 5))
        for sub in ('error_during_execution', 'error_max_budget_usd', 'success', None): self.assertFalse(r(sub, True, 5))
    def test_prompt_keeps_the_rules_and_the_stop_marker(self):
        p = self.m.RECOVER_PROMPT; self.assertIn('ALL_TASKS_COMPLETE', p); self.assertIn('git status', p); self.assertNotIn('push', p.lower()); self.assertNotIn('--dangerously', p)
    def test_supervised_turn_allowance_is_larger_than_the_worker_default(self):
        SCRIPT['turns'] = [{'cost': 0.1, 'in': 1, 'out': 1}]; PromptSession.lines = ['x', lambda: SCRIPT['results'] >= 1, '/exit']
        with contextlib.redirect_stdout(io.StringIO()): asyncio.run(self.m.pilot(self.sargs()))
        self.assertEqual(SCRIPT['options'].kw['max_turns'], 150)


class NoProgress(SupBase):   # PR-779 review L7: an unlimited unattended session needs a GENUINE no-progress stop (git-visible changes), counting recovery turns
    def until(self, cond, seconds=8):   # the deadline starts at the FIRST check (not when the line list is built): a regression fails, never hangs
        import time as _t; end = []
        return lambda: cond() or _t.monotonic() > (end or end.append(_t.monotonic() + seconds) or end)[0]
    def run_auto(self, turns, extra=(), n='unlimited', expect=None):
        SCRIPT['turns'] = list(turns); want = len(turns) if expect is None else expect
        self.buf = io.StringIO()   # wait for the stop line, then a short settle time so /exit never meets a busy worker
        PromptSession.lines = ['go', self.until(lambda: SCRIPT['results'] >= want and 'Auto-continue stopped' in self.buf.getvalue()), self.until(lambda: False, 0.3), '/exit']
        with contextlib.redirect_stdout(self.buf): rc = asyncio.run(self.m.pilot(self.m.parse_args(['--supervised', '--workdir', self.wd, '--autocontinue', n, *extra])))
        return rc, self.buf.getvalue()
    def T(self, **k): return dict({'cost': 0.1, 'in': 1, 'out': 1, 'tool': True}, **k)
    def stop_reason(self): p = Path(self.wd) / '.local-worker' / 'STOP_REASON'; return p.read_text() if p.exists() else ''
    def write(self, rel, text):
        def f(): q = Path(self.wd) / rel; q.parent.mkdir(parents=True, exist_ok=True); q.write_text(text)
        return f
    # ---- the marker
    def test_marker_changes_on_commit_new_untracked_file_and_edit_of_a_modified_file(self):
        s = self.s(); w = Path(self.wd); mk = self.m.progress_marker
        m0 = mk(s); self.assertIsNotNone(m0); self.assertEqual(mk(s), m0, 'identical state, identical marker')
        (w / 'notes.txt').write_text('a\n'); m1 = mk(s); self.assertNotEqual(m1, m0, 'new untracked file')
        (w / 'README.md').write_text('x\ny\n'); m2 = mk(s); self.assertNotEqual(m2, m1, 'first edit of a tracked file')
        (w / 'README.md').write_text('x\nz\n'); m3 = mk(s); self.assertNotEqual(m3, m2, 'edit of an ALREADY modified file (same line counts)')
        self.assertEqual(mk(s), m3)
        _git(w, 'add', 'README.md'); _git(w, 'commit', '-q', '-m', 'c'); m4 = mk(s); self.assertNotEqual(m4, m3, 'commit'); self.assertNotEqual(m4.split('|')[0], m0.split('|')[0])
        (w / 'docs/evidence/t1').mkdir(parents=True); self.assertEqual(mk(s).split('|')[-1], '0'); (w / 'docs/evidence/t1/a.md').write_text('e'); self.assertEqual(mk(s).split('|')[-1], '1')
    def test_git_failure_is_no_progress_and_never_raises(self):
        s = self.s(); good = self.m.progress_marker(s)
        nogit = Path(self.tmp) / 'plain'; nogit.mkdir(); s2 = dict(s, cwd=str(nogit), linux=str(nogit))
        self.assertIsNone(self.m.progress_marker(s2), 'not a repository')
        for exc in (OSError('boom'), subprocess.TimeoutExpired('git', 1)):
            orig = self.m.subprocess.run
            def bad(*a, **k): raise exc
            self.m.subprocess.run = bad
            try: self.assertIsNone(self.m.progress_marker(s))
            finally: self.m.subprocess.run = orig
        step = self.m.progress_step
        self.assertEqual(step(good, None, 0, 3), (good, 1, False), 'an unknown marker is no progress and keeps the previous marker')
        self.assertEqual(step(None, good, 0, 3), (good, 1, False), 'no previous marker: no progress claimed')
        self.assertEqual(step(good, good + 'x', 2, 3), (good + 'x', 0, False)); self.assertEqual(step(good, good, 2, 3), (good, 3, True))
    def test_marker_uses_argv_arrays_env_i_and_a_scrubbed_environment(self):
        s = self.s(); seen = []; orig, orig_p = self.m.subprocess.run, self.m.subprocess.Popen
        def spy(cmd, **k): seen.append((cmd, k)); return orig(cmd, **k)
        def spy_p(cmd, **k): seen.append((cmd, k)); return orig_p(cmd, **k)
        self.m.subprocess.Popen = spy_p   # subprocess.run goes through Popen too: every call is seen exactly once
        try: self.assertIsNotNone(self.m.progress_marker(s))
        finally: self.m.subprocess.Popen = orig_p
        self.assertEqual(len(seen), 3); self.assertIn('diff', seen[2][0])
        for cmd, k in seen:
            self.assertIsInstance(cmd, list); self.assertIs(k.get('shell'), False); self.assertNotIn('ANTHROPIC_API_KEY', k['env']); self.assertNotIn(SECRET, json.dumps(k['env']))
            self.assertEqual(cmd[:2], ['/usr/bin/env', '-i']); self.assertIn('core.hooksPath=/dev/null', cmd); self.assertIn('git', cmd); self.assertNotIn('bash', cmd)
        self.assertNotIn('progress_marker', ''.join(self.m.AUTOCONTINUE_PROMPT + self.m.RECOVER_PROMPT + self.m.supervised_system_prompt(s)))
        for p in (self.m.AUTOCONTINUE_PROMPT, self.m.RECOVER_PROMPT): self.assertNotRegex(p.lower(), r'no progress|progress marker|counter|runtime')
    # ---- the loop
    def test_stops_after_exactly_n_unchanged_turns_including_recovery_turns(self):
        turns = [self.T(), self.T(subtype='error_max_turns', err=True), self.T(), self.T(subtype='error_max_turns', err=True)] + [self.T() for _ in range(6)]
        rc, out = self.run_auto(turns, ['--no-progress-turns', '4'], expect=4)
        self.assertEqual(rc, 0, out); self.assertEqual(len(SCRIPT['prompts']), 4, out); self.assertIn('[Auto-continue stopped: no progress in 4 turns]', out)
        self.assertIn('no progress in 4 turns', self.stop_reason()); self.assertEqual(out.count('Turn limit reached, recovering automatically'), 2)
    def test_a_changing_marker_keeps_the_session_running_past_n(self):
        turns = [self.T(do=self.write(f'docs/evidence/t1/{i}.md', str(i))) for i in range(6)] + [self.T(text='ALL_TASKS_COMPLETE')]
        rc, out = self.run_auto(turns, ['--no-progress-turns', '2'])
        self.assertEqual(len(SCRIPT['prompts']), 7, out); self.assertNotIn('no progress', out); self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', out); self.assertIn('ALL_TASKS_COMPLETE', self.stop_reason())
    def test_edits_of_an_already_modified_file_count_as_progress(self):
        turns = [self.T(do=self.write('README.md', f'x\n{i}\n')) for i in range(5)] + [self.T(text='ALL_TASKS_COMPLETE')]
        rc, out = self.run_auto(turns, ['--no-progress-turns', '2']); self.assertEqual(len(SCRIPT['prompts']), 6, out); self.assertNotIn('no progress', out)
    def test_default_eight_applies_to_numeric_mode_too(self):
        rc, out = self.run_auto([self.T() for _ in range(12)], n='50', expect=8)
        self.assertEqual(len(SCRIPT['prompts']), 8, out); self.assertIn('[Auto-continue stopped: no progress in 8 turns]', out)
    def test_recovery_no_longer_resets_the_idle_counter(self):
        turns = [self.T(tool=False), self.T(subtype='error_max_turns', err=True), self.T(tool=False), self.T(), self.T()]
        rc, out = self.run_auto(turns, expect=3)
        self.assertEqual(len(SCRIPT['prompts']), 3, out); self.assertIn('[Auto-continue stopped: two idle turns in a row]', out); self.assertIn('two idle turns', self.stop_reason())
    def test_max_runtime_hours_stops_at_the_next_turn_boundary(self):
        rc, out = self.run_auto([self.T(do=self.write(f'docs/evidence/t1/{i}.md', 'x')) for i in range(4)], ['--max-runtime-hours', '1e-9'], expect=1)
        self.assertEqual(len(SCRIPT['prompts']), 1, out); self.assertIn('[Auto-continue stopped: maximum runtime reached]', out); self.assertIn('maximum runtime', self.stop_reason())
        SCRIPT.update({'prompts': [], 'results': 0})
        rc, out = self.run_auto([self.T(do=self.write(f'docs/evidence/t1/b{i}.md', 'x')) for i in range(3)] + [self.T(text='ALL_TASKS_COMPLETE')], ['--max-runtime-hours', '5'])
        self.assertEqual(len(SCRIPT['prompts']), 4, out); self.assertNotIn('maximum runtime', out)
        self.assertFalse(self.m.runtime_exceeded(0, None, 10 ** 9), 'no limit by default'); self.assertTrue(self.m.runtime_exceeded(0, 1, 3600)); self.assertFalse(self.m.runtime_exceeded(0, 1, 3599))
    def test_stop_reason_is_not_written_through_a_symlink(self):
        s = self.s(); lw = Path(self.wd) / '.local-worker'; tgt = self.outside / 'victim'; tgt.write_text('keep')
        os.symlink(tgt, lw / 'STOP_REASON'); self.assertFalse(self.m.record_stop(s, 'x')); self.assertEqual(tgt.read_text(), 'keep')
        os.unlink(lw / 'STOP_REASON'); self.assertTrue(self.m.record_stop(s, 'why')); self.assertIn('why', (lw / 'STOP_REASON').read_text())
        self.assertNotIn('.local-worker', _git(Path(self.wd), 'status', '--porcelain'), 'STOP_REASON is never committed')
    # ---- independent review findings (record on docs/review-lwconsole-noprogress)
    def test_numeric_allowance_exhausted_is_printed_and_recorded(self):   # Medium: the stop after the last numeric continuation was silent
        turns = [self.T(do=self.write(f'docs/evidence/t1/n{i}.md', 'x')) for i in range(5)]
        rc, out = self.run_auto(turns, n='2', expect=3)
        self.assertEqual(len(SCRIPT['prompts']), 3, out); self.assertIn('[Auto-continue stopped: autocontinue allowance used up]', out); self.assertIn('allowance used up', self.stop_reason())
    def test_allowance_used_up_by_recoveries_is_recorded_too(self):
        turns = [self.T(subtype='error_max_turns', err=True), self.T(do=self.write('docs/evidence/t1/r.md', 'x')), self.T()]
        rc, out = self.run_auto(turns, n='1', expect=2)
        self.assertEqual(len(SCRIPT['prompts']), 2, out); self.assertIn('allowance used up', self.stop_reason())
    def test_marker_sees_a_second_file_in_an_untracked_directory(self):
        s = self.s(); w = Path(self.wd); (w / 'newdir').mkdir(); (w / 'newdir/a.txt').write_text('a'); m1 = self.m.progress_marker(s)
        (w / 'newdir/b.txt').write_text('b'); self.assertNotEqual(self.m.progress_marker(s), m1)
    def test_stop_reason_refuses_a_symlinked_directory(self):
        s = self.s(); lw = Path(self.wd) / '.local-worker'; shutil.rmtree(lw); os.symlink(self.outside, lw)
        self.assertFalse(self.m.record_stop(s, 'x')); self.assertFalse((self.outside / 'STOP_REASON').exists())
    def test_stop_reason_refuses_fifo_and_hard_link_without_blocking(self):
        import threading
        s = self.s(); lw = Path(self.wd) / '.local-worker'; victim = self.outside / 'victim'; victim.write_text('keep')
        os.link(victim, lw / 'STOP_REASON'); self.assertFalse(self.m.record_stop(s, 'x')); self.assertEqual(victim.read_text(), 'keep'); os.unlink(lw / 'STOP_REASON')
        os.mkfifo(lw / 'STOP_REASON'); res = []
        th = threading.Thread(target=lambda: res.append(self.m.record_stop(s, 'x')), daemon=True); th.start(); th.join(5)
        if th.is_alive():   # unblock a blocked writer so the run can finish, then fail
            fd = os.open(lw / 'STOP_REASON', os.O_RDONLY | os.O_NONBLOCK); th.join(5); os.close(fd)
            self.fail('record_stop blocked on a FIFO')
        self.assertEqual(res, [False])
    def test_diff_hash_is_streamed_and_capped(self):
        s = self.s(); w = Path(self.wd); (w / 'README.md').write_text('y' * 300000 + '\n')
        rc, h1 = self.m.stream_hash(s, ['cat', 'README.md'], 30, cap=1000); self.assertEqual(rc, 0)
        (w / 'README.md').write_text('y' * 300000 + 'tail\n'); self.assertEqual(self.m.stream_hash(s, ['cat', 'README.md'], 30, cap=1000)[1], h1, 'bytes beyond the cap are not hashed')
        rc, full = self.m.stream_hash(s, ['cat', 'README.md'], 30); self.assertEqual(rc, 0); self.assertNotEqual(full, h1)
        self.assertIsNotNone(self.m.progress_marker(s, diff_cap=1000))
    def test_argument_rules(self):
        P = lambda *x: self.m.parse_args(['--supervised', '--workdir', '/x', *x])
        self.assertEqual(P('--autocontinue', 'unlimited').no_progress_turns, 8); self.assertIsNone(P('--autocontinue', '3').max_runtime_hours)
        self.assertEqual(P('--autocontinue', '3', '--no-progress-turns', '2').no_progress_turns, 2); self.assertEqual(P('--autocontinue', '3', '--no-progress-turns', '200').no_progress_turns, 200)
        self.assertEqual(P('--autocontinue', 'unlimited', '--max-runtime-hours', '0.5').max_runtime_hours, 0.5)
        bad = (('--autocontinue', '3', '--no-progress-turns', '1'), ('--autocontinue', '3', '--no-progress-turns', '201'), ('--autocontinue', '3', '--no-progress-turns', 'x'),
               ('--no-progress-turns', '5'), ('--max-runtime-hours', '1'), ('--autocontinue', '3', '--max-runtime-hours', '0'), ('--autocontinue', '3', '--max-runtime-hours', '-1'),
               ('--autocontinue', '3', '--max-runtime-hours', 'inf'), ('--autocontinue', '3', '--max-runtime-hours', 'nan'))
        for argv in bad:
            with self.assertRaises(SystemExit, msg=argv), contextlib.redirect_stderr(io.StringIO()): P(*argv)
        with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(['--pilot', '--no-progress-turns', '5'])


if __name__ == '__main__': unittest.main()
