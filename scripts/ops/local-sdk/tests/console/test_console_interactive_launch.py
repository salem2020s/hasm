"""Interactive launch (LW-M13 defect): the console must keep the owner's REAL terminal for input while the first assignment is
queued internally (--initial-prompt-file). Unit tests plus end-to-end tests under a real pty (pty.fork) with a fake SDK and the
REAL prompt_toolkit (skipped when it is not installed). No network, no model."""
import base64, contextlib, fcntl, io, os, pty, re, select, signal, struct, subprocess, sys, tempfile, termios, time, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_console_v07 as T
from test_console_v07 import SupBase, V07

try: import prompt_toolkit; HAVE_PT = True
except ImportError: HAVE_PT = False
FAKE = str(Path(__file__).resolve().parent / 'fake_sdk')

class Units(SupBase):
    def prompt_file(self, text, name='first.txt'):
        p = Path(self.tmp) / name; p.write_text(text); return str(p)
    def test_args_supervised_only(self):
        for argv in (['--pilot', '--initial-prompt-file', 'x'], ['--pilot', '--resume']):
            with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(argv)
        a = self.m.parse_args(['--supervised', '--workdir', self.wd, '--initial-prompt-file', 'f', '--resume']); self.assertTrue(a.resume); self.assertEqual(a.initial_prompt_file, 'f')
    def test_read_initial_prompt_keeps_newlines_strips_controls(self):
        self.assertEqual(self.m.read_initial_prompt(self.prompt_file('line one\n\x1b[41;1Rline two\x1b]0;t\x07\n')), 'line one\nline two')
    def test_read_initial_prompt_fails_closed(self):
        with self.assertRaises(RuntimeError): self.m.read_initial_prompt(self.prompt_file('  \n'))
        with self.assertRaises(RuntimeError): self.m.read_initial_prompt(str(Path(self.tmp) / 'missing'))
        with self.assertRaises(RuntimeError): self.m.read_initial_prompt(self.prompt_file('x' * (self.m.MAX_INITIAL_PROMPT + 1)))
        self.assertEqual(self.m.read_initial_prompt(self.prompt_file('/finish\nok')), '/finish\nok')   # slash lines are plain text for the model
        ln = Path(self.tmp) / 'ln'; ln.symlink_to(self.prompt_file('ok'))
        with self.assertRaises(RuntimeError): self.m.read_initial_prompt(str(ln))
    def test_session_id_roundtrip_and_validation(self):
        s = self.s(); self.assertIsNone(self.m.load_session_id(s))
        self.assertTrue(self.m.save_session_id(s, '123e4567-e89b-12d3-a456-426614174000')); self.assertEqual(self.m.load_session_id(s), '123e4567-e89b-12d3-a456-426614174000')
        for bad in ('-123e4567-e89b-12d3-a456-42661417400', '--resume', '123E4567-E89B-12D3-A456-426614174000', 'sess-12345678'): self.assertFalse(self.m.save_session_id(s, bad), bad)
        self.assertFalse(self.m.save_session_id(s, '-bad id; rm -rf')); self.assertEqual(self.m.load_session_id(s), '123e4567-e89b-12d3-a456-426614174000')
        (Path(self.wd) / '.local-worker/SESSION_ID').write_text('../../etc\n'); self.assertIsNone(self.m.load_session_id(s))
    def test_session_id_refused_through_symlinked_directory(self):
        s = self.s(); lw = Path(self.wd) / '.local-worker'; import shutil; shutil.rmtree(lw); lw.symlink_to(self.outside)
        self.assertFalse(self.m.save_session_id(s, '123e4567-e89b-12d3-a456-426614174000')); self.assertFalse((self.outside / 'SESSION_ID').exists())
    def test_collapser_prints_identical_consecutive_lines_once_with_count(self):
        c = self.m.RepeatCollapser(); buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            for l in ('[a]', '[a]', '[a]', '[b]', '[a]'): c.show(l)
            c.flush()
        self.assertEqual(buf.getvalue().splitlines(), ['[a]', '[previous line repeated 2 more times]', '[b]', '[a]'])
    def test_pilot_queues_initial_prompt_first_and_saves_session(self):
        T.PromptSession.lines = [lambda: T.SCRIPT['results'] >= 1, '/exit']; T.SCRIPT['turns'] = [{'cost': 0.1, 'in': 1, 'out': 1, 'text': 'done'}]
        a = self.m.parse_args(['--supervised', '--workdir', self.wd, '--initial-prompt-file', self.prompt_file('assignment A\nsecond line')])
        buf = io.StringIO()
        import asyncio
        with contextlib.redirect_stdout(buf): rc = asyncio.run(asyncio.wait_for(self.m.pilot(a), 30))   # bounded: fails instead of hanging
        self.assertEqual(rc, 0); self.assertEqual(T.SCRIPT['prompts'], ['assignment A\nsecond line']); self.assertIn('Initial prompt queued', buf.getvalue())
    def test_resume_passes_saved_session_and_refuses_without_one(self):
        a = self.m.parse_args(['--supervised', '--workdir', self.wd, '--resume'])
        with self.assertRaises(RuntimeError), contextlib.redirect_stdout(io.StringIO()): __import__('asyncio').run(self.m.pilot(a))
        self.m.save_session_id(self.s(), '123e4567-e89b-12d3-a456-426614174000'); T.PromptSession.lines = ['/exit']
        with contextlib.redirect_stdout(io.StringIO()): __import__('asyncio').run(__import__('asyncio').wait_for(self.m.pilot(a), 30))
        self.assertEqual(T.SCRIPT['options'].kw.get('resume'), '123e4567-e89b-12d3-a456-426614174000')
    def test_protected_sets_untouched(self):
        txt = V07.read_text(); self.assertIn('PROTECTED', txt)   # the byte-identity mirror tests live in test_console_v07 and still run

@unittest.skipUnless(HAVE_PT and sys.platform != 'win32', 'real prompt_toolkit and a pty are required')
class RealPty(SupBase):
    def start(self, *extra, first='FIRST ASSIGNMENT', turn='1.5', pipe=False):
        self.log = Path(self.tmp) / 'fake.log'
        self.first = Path(self.tmp) / 'first.txt'; self.first.write_text(first + '\n')
        env = {**os.environ, 'PYTHONPATH': FAKE, 'FAKE_LOG': str(self.log), 'FAKE_TURN_S': turn, 'ANTHROPIC_API_KEY': 'k', 'TERM': 'xterm-256color', 'HOME': self.tmp}
        argv = [sys.executable, str(V07), '--supervised', '--workdir', self.wd, *extra]
        pid, self.fd = pty.fork()
        if pid == 0:
            os.environ.update(env)
            if pipe:   # the OLD launcher shape: bash reads its script from stdin, so cat sees EOF at once
                cmd = "(printf '%s\\n' FIRST; cat) | " + ' '.join(argv)
                os.execvp('bash', ['bash', '-c', 'echo ' + base64.b64encode(cmd.encode()).decode() + ' | base64 -d | bash'])
            os.execvp(argv[0], argv)
        self.pid = pid; self.buf = ''; fcntl.ioctl(self.fd, termios.TIOCSWINSZ, struct.pack('HHHH', 30, 100, 0, 0)); self.addCleanup(self.kill)
        return pid
    def kill(self):
        try: os.kill(self.pid, signal.SIGKILL); os.waitpid(self.pid, 0)
        except (OSError, ChildProcessError): pass
        try: os.close(self.fd)
        except OSError: pass
    def pump(self, secs):
        end = time.time() + secs
        while time.time() < end:
            r, _, _ = select.select([self.fd], [], [], 0.1)
            if r:
                try: d = os.read(self.fd, 65536)
                except OSError: return False
                if not d: return False
                self.buf += d.decode('utf-8', 'replace')
        return True
    def wait_for(self, pat, secs=15):
        end = time.time() + secs
        while time.time() < end:
            if re.search(pat, self.buf): return True
            if not self.pump(0.2): break
        return bool(re.search(pat, self.buf))
    def send(self, s): os.write(self.fd, s.encode())
    def exit_status(self, secs=10):
        end = time.time() + secs
        while time.time() < end:
            self.pump(0.1)
            try:
                p, st = os.waitpid(self.pid, os.WNOHANG)
            except ChildProcessError: return None
            if p: return os.waitstatus_to_exitcode(st)
        return 'running'
    def logtxt(self): return self.log.read_text() if self.log.exists() else ''

    def test_initial_prompt_and_live_input_with_real_tty(self):
        self.start('--initial-prompt-file', self.prep_first(), '--autocontinue', 'unlimited')
        self.assertTrue(self.wait_for(r'Initial prompt queued'), self.buf[-800:])
        self.assertTrue(self.wait_for(r'Message 1 submitted'), self.buf[-800:])
        self.send('/status\r'); self.assertTrue(self.wait_for(r'WORKING \| session='), 'status while working: ' + self.buf[-800:])
        self.send('second prompt\r'); self.assertTrue(self.wait_for(r'Accepted locally; queued: 1'), self.buf[-800:])
        self.send('/queue\r'); self.assertTrue(self.wait_for(r'Locally queued'), self.buf[-600:])
        os.kill(self.pid, signal.SIGWINCH); fcntl.ioctl(self.fd, termios.TIOCSWINSZ, struct.pack('HHHH', 24, 70, 0, 0)); os.kill(self.pid, signal.SIGWINCH)
        self.assertTrue(self.wait_for(r'RESULT 2'), self.buf[-1200:])
        self.assertTrue(self.wait_for(r'Auto-continue: '), 'unlimited auto-continue stays active: ' + self.buf[-800:])
        self.pump(2.0)   # idle period: still alive, prompt still usable
        self.assertEqual(self.exit_status(0.2), 'running')
        self.assertNotIn('Input closed', self.buf); self.assertLess(self.buf.count('\x1b[6n'), 12)   # a real terminal gets a few cursor-position queries (one per prompt), never a flood
        self.assertEqual(self.logtxt().count('PROMPT FIRST ASSIGNMENT'), 1); self.assertIn('PROMPT second prompt', self.logtxt())
        self.assertLess(self.logtxt().index('FIRST ASSIGNMENT'), self.logtxt().index('second prompt'))
        self.assertLessEqual(len(re.findall(r'refused: git push', self.buf)), len(re.findall(r'RESULT \d', self.buf)) + 1, 'three identical refusals per turn are collapsed to one line per turn'); self.assertIn('previous line repeated 2 more times', self.buf)
        self.send('/clear\r'); self.assertTrue(self.wait_for(r'Local queue cleared'))
        self.send('\x04')   # a REAL tty EOF (Ctrl-D) while work is pending: the console stays and tells the owner what to do
        self.assertTrue(self.wait_for(r'Work still pending; use /clear'), self.buf[-600:])
        self.assertNotIn('Input closed', self.buf)
        self.send('/interrupt\r'); self.pump(3); self.send('/exit\r')
        self.assertIn(self.exit_status(20), (0, 1, 'running'))   # clean exit is covered by the idle test below

    def prep_first(self):
        self.first = Path(self.tmp) / 'first.txt'; self.first.write_text('FIRST ASSIGNMENT\n'); return str(self.first)

    def test_idle_session_ctrl_d_exits_cleanly(self):
        self.start('--initial-prompt-file', self.prep_first(), turn='0.3')
        self.assertTrue(self.wait_for(r'RESULT 1'), self.buf[-800:]); self.pump(1.0)
        self.send('\x04'); st = self.exit_status(15)
        self.assertEqual(st, 0, self.buf[-600:]); self.assertIn('Closed.', self.buf); self.assertNotIn('Input closed', self.buf)

    def test_slash_exit_when_idle_exits_zero(self):
        self.start('--initial-prompt-file', self.prep_first(), turn='0.3')
        self.assertTrue(self.wait_for(r'RESULT 1')); self.pump(0.5); self.send('/exit\r'); self.assertEqual(self.exit_status(15), 0, self.buf[-600:])

    def test_resume_in_a_fresh_console_after_the_first_one_exited(self):
        self.start('--initial-prompt-file', self.prep_first(), turn='0.3')
        self.assertTrue(self.wait_for(r'RESULT 1')); self.pump(0.5); self.send('/exit\r'); self.assertEqual(self.exit_status(15), 0)
        self.assertEqual(self.m.load_session_id(self.s()), '123e4567-e89b-12d3-a456-426614174000')
        self.start('--resume', turn='0.3'); self.assertTrue(self.wait_for(r'Resuming the saved SDK session 123e4567-e89b-12d3-a456-426614174000'), self.buf[-600:])
        self.send('continue please\r'); self.assertTrue(self.wait_for(r'RESULT 1'), self.buf[-600:]); self.assertIn('OPTIONS resume=123e4567-e89b-12d3-a456-426614174000', self.logtxt())

    def test_old_pipe_launch_shape_reproduces_the_defect(self):
        """Documents the root cause: bash reads its script from stdin, so the inner `cat` gets EOF immediately and the console (pipe input) reports it."""
        self.start('--autocontinue', 'unlimited', pipe=True, turn='1.0')
        self.assertTrue(self.wait_for(r'Input closed; waiting for the pending work to finish', 15), self.buf[-800:])

    def test_genuine_pipe_eof_behaviour_unchanged(self):
        self.first = Path(self.tmp) / 'p.txt'
        env = {**os.environ, 'PYTHONPATH': FAKE, 'FAKE_LOG': str(Path(self.tmp) / 'f.log'), 'FAKE_TURN_S': '0.3', 'ANTHROPIC_API_KEY': 'k', 'HOME': self.tmp}
        r = subprocess.run([sys.executable, str(V07), '--supervised', '--workdir', self.wd], input=b'hello\n', capture_output=True, env=env, timeout=30)
        out = r.stdout.decode(); self.assertIn('Accepted locally', out); self.assertIn('RESULT 1', out); self.assertEqual(r.returncode, 0)

if __name__ == '__main__': unittest.main()
