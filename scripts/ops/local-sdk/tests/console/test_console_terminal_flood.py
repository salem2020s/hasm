"""Regression tests for the terminal-control flood (LW-M12): ANSI cursor-position replies and EOF must be handled entirely
locally: zero SDK submissions, unchanged queue and counters, bounded output and time. Fake SDK only; no network."""
import asyncio, contextlib, io, os, sys, threading, time, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_console_v07 as T
from test_console_v07 import Base, SupBase, SCRIPT, PromptSession

CPR = '\x1b[41;1R'
def turn(text='ok', tool=False, do=None): return {'text': text, 'cost': 0.5, 'in': 10, 'out': 5, 'tool': tool, 'do': do}

class Gate:
    """Holds the fake SDK turn open (an ACTIVE task) until opened from any thread."""
    def __init__(self): self.ev = threading.Event(); self.started = threading.Event()
def install_gate(gate):
    orig = T.ClaudeSDKClient.receive_response
    async def gated(self):
        gate.started.set()
        while not gate.ev.is_set(): await asyncio.sleep(0.01)
        async for m in orig(self): yield m
    T.ClaudeSDKClient.receive_response = gated
    return orig

class Stripper(unittest.TestCase):
    def setUp(self): T.install_fakes(); self.m = T.load(tempfile_dir())
    def test_sequences_are_discarded(self):
        for seq in (CPR, '\x1b[?62;1;6c', '\x1b[I', '\x1b[O', '\x1b[200~', '\x1b[201~', '\x1b]0;title\x07', '\x1b]52;c;AAAA\x1b\\', '\x1bP1$r0m\x1b\\', '\x9b41;1R', '\x1b(B', '\x07\x00'):
            self.assertEqual(self.m.clean_line(seq), '', repr(seq))
        self.assertEqual(self.m.clean_line('[41;1R[42;1R'), '')
    def test_text_kept_around_embedded_sequences(self):
        self.assertEqual(self.m.clean_line('fix \x1b[41;1Rthe\x1b[200~ bug\x1b[201~ now'), 'fix the bug now')
        self.assertEqual(self.m.clean_line('[x] 2;3 R and 5;6R ok'), '[x] 2;3 R and 5;6R ok')
    def test_split_across_reads(self):
        st = self.m.ControlStripper(); out = ''.join(st.feed(p) for p in ('ab\x1b', '[4', '1;', '1', 'Rcd\x1b]0;t', 'itle\x1b', '\\ef'))
        self.assertEqual(out, 'abcdef')
    def test_overlong_sequence_dropped_whole_without_leak(self):
        st = self.m.ControlStripper(); self.assertEqual(st.feed('\x1b]52;c;' + 'A' * 6000), ''); st.feed('\x07'); self.assertEqual(st.feed('hello'), 'hello')
        self.assertEqual(self.m.clean_line('\x1b]52;c;' + 'A' * 6000 + '\x07real'), 'real'); self.assertEqual(self.m.clean_line('\x1b]52;c;' + 'A' * 6000), '')
    def test_unterminated_sequence_never_spans_lines(self):
        pt = self.m.PipeTerminal(os.open(os.devnull, os.O_RDONLY))
        self.assertEqual(pt.buf_feed('hello\x1b\n/exit\nnext\n'), ['hello', '/exit', 'next'])
        self.assertEqual(pt.buf_feed('hello\x1b[\n/status\n'), ['hello', '/status'])
        self.assertEqual(pt.buf_feed('\x1b]\nprompt one\nprompt two\n/exit\n'), ['prompt one', 'prompt two', '/exit'])
        self.assertEqual(pt.buf_feed('\x1bP1\nx\n'), ['x']); self.assertGreaterEqual(pt.ignored, 4)   # every aborted sequence is counted
    def test_split_chunks_within_one_line_and_crlf(self):
        pt = self.m.PipeTerminal(os.open(os.devnull, os.O_RDONLY)); out = []
        for c in ('ab\x1b[4', '1;1Rcd\r', '\nef\n'): out += pt.buf_feed(c)
        self.assertEqual(out, ['abcd', 'ef'])
    def test_altered_slash_commands_are_refused_and_counted(self):
        for bad in ('/fin\x1b[Aish', '/fin\x00ish', '/fi\x1b]0;t\x07nish'):
            self.assertEqual(self.m.clean_line_info(bad)[0], '', repr(bad)); self.assertGreaterEqual(self.m.clean_line_info(bad)[1], 1)
        self.assertEqual(self.m.clean_line('\x1b[200~/status\x1b[201~'), '/status'); self.assertEqual(self.m.clean_line('/status \x1b[0m'), '/status')
        self.assertEqual(self.m.clean_line('plain fin\x1b[Aish text'), 'plain finish text')
    def test_overlong_pipe_line_counted_and_dropped(self):
        pt = self.m.PipeTerminal(os.open(os.devnull, os.O_RDONLY)); self.assertEqual(pt.buf_feed('x' * 70000 + '\nok\n'), ['ok']); self.assertEqual(pt.ignored, 1)

class BareCR(unittest.TestCase):
    """PipeTerminal splits on LF, CRLF and a bare CR; no command may be formed across a break (review L-CR)."""
    def setUp(self): T.install_fakes(); self.m = T.load(tempfile_dir())
    def pt(self): return self.m.PipeTerminal(os.open(os.devnull, os.O_RDONLY))
    def test_bare_cr_never_merges_into_a_command(self):
        for text, want in (('/ex\rit\n', ['/ex', 'it']), ('/fin\rish\n', ['/fin', 'ish']), ('/ex\r\nit\n', ['/ex', 'it']), ('/ex\nit\n', ['/ex', 'it'])):
            out = self.pt().buf_feed(text); self.assertEqual(out, want, repr(text))
            self.assertNotIn('/exit', out); self.assertNotIn('/finish', out)
    def test_mixed_terminators(self):
        self.assertEqual(self.pt().buf_feed('a\rb\nc\r\nd\n'), ['a', 'b', 'c', 'd'])
        self.assertEqual(self.pt().buf_feed('a\r\rb\n\n\r\nc\r'), ['a', 'b', 'c'])   # empty lines are dropped, a trailing CR ends the line
    def test_cr_inside_a_sequence_aborts_it_at_the_break(self):
        self.assertEqual(self.pt().buf_feed('x\x1b[4\r/status\n'), ['x', '/status'])
        self.assertEqual(self.pt().buf_feed('\x1b]0;ti\rtle\n'), ['tle'])
    def test_cr_at_chunk_end_then_lf_is_one_break_without_empty_line(self):
        pt = self.pt(); out = []
        for c in ('/ex\r', '\nit\n'): out += pt.buf_feed(c)
        self.assertEqual(out, ['/ex', 'it'])
        pt = self.pt(); out = []
        for c in ('/ex\r', '\r', '\n', 'it\n'): out += pt.buf_feed(c)
        self.assertEqual(out, ['/ex', 'it']); self.assertNotIn('/exit', out)
        pt = self.pt(); out = []
        for c in ('/exit\r', '\n/status\n'): out += pt.buf_feed(c)
        self.assertEqual(out, ['/exit', '/status'])
    def test_cr_split_halves_are_not_executable_commands(self):
        self.assertEqual(self.pt().buf_feed('/ex\rit\n'), ['/ex', 'it'])
        self.assertTrue(self.pt().buf_feed('/ex\rit\n')[0] not in ('/exit', '/finish', '/status'))
    def test_trailing_escape_before_text_current_behaviour(self):
        # pinned (L6/L7, accepted): ESC X starts a string-type sequence which consumes the rest of the line
        self.assertEqual(self.m.clean_line('/exit\x1bXnow'), '/exit')
        self.assertEqual(self.pt().buf_feed('/exit\x1bXnow\n/status\n'), ['/exit', '/status'])

def tempfile_dir():
    import tempfile; return tempfile.mkdtemp()

class Flood(Base):
    def setUp(self):
        super().setUp(); self.gate = Gate(); self.orig = install_gate(self.gate); self.addCleanup(setattr, T.ClaudeSDKClient, 'receive_response', self.orig)
    # ---- interactive (PTY-like) path: the fake PromptSession returns the replies as lines
    def test_tty_flood_during_active_task_is_zero_submissions(self):
        SCRIPT['turns'] = [turn()]
        lines = ['the task', lambda: self.gate.started.is_set()] + [CPR] * 10000 + ['/queue', '/status', lambda: self.gate.ev.set() or True, lambda: SCRIPT['results'] == 1, lambda: time.sleep(0.3) or True, '/exit', '/exit']
        t0 = time.monotonic(); rc, out = self.run_worker(lines); dt = time.monotonic() - t0
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], ['the task'])          # ZERO additional submissions
        self.assertIn('Locally queued: 0; active: True', out); self.assertIn('ignored_terminal_input=10000', out)
        self.assertEqual(out.count('[Accepted locally'), 1); self.assertEqual(out.count('[Message'), 1)
        self.assertIn('reported cost=0.5', out); self.assertEqual(out.count('[RESULT'), 1)  # counters unchanged by the flood
        self.assertLess(len(out), 3000); self.assertLess(dt, 20)
    def test_tty_flood_mixed_with_one_genuine_prompt_submits_it_once(self):
        SCRIPT['turns'] = [turn(), turn()]
        lines = ['first', lambda: self.gate.started.is_set()] + [CPR] * 5000 + ['real \x1b[41;1Rprompt'] + [CPR] * 5000 + [lambda: self.gate.ev.set() or True, lambda: SCRIPT['results'] == 2, lambda: time.sleep(0.3) or True, '/exit', '/exit']
        rc, out = self.run_worker(lines)
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], ['first', 'real prompt']); self.assertLess(len(out), 3000)
    def test_tty_eof_while_busy_backs_off(self):
        SCRIPT['turns'] = [turn()]; t0 = time.monotonic()
        threading.Timer(1.2, self.gate.ev.set).start()
        rc, out = self.run_worker(['task'])   # fake terminal then raises EOF repeatedly while the task is active
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], ['task']); self.assertLessEqual(out.count('Work still pending'), 1)
        self.assertLess(PromptSession.eofs, 30)   # 0.25 s backoff plus the fake's own delay: no tight loop
    # ---- non-TTY pipe path: no prompt_toolkit at all
    def pipe(self):
        r, w = os.pipe(); self.m._stdin_is_tty = lambda: False; self.m.STDIN_FD = r
        class Boom:
            def __init__(s, *a, **k): raise AssertionError('prompt_toolkit PromptSession must not be created without a TTY')
        sys.modules['prompt_toolkit'].PromptSession = Boom
        self.addCleanup(setattr, sys.modules['prompt_toolkit'], 'PromptSession', PromptSession)
        self.addCleanup(lambda: [os.close(x) for x in (r, w) if self._open(x)])
        return w
    @staticmethod
    def _open(fd):
        try: os.fstat(fd); return True
        except OSError: return False
    def run_pipe(self, writer, *extra):
        w = self.pipe(); buf = io.StringIO(); th = threading.Thread(target=writer, args=(w,)); th.start()
        os.environ.pop('PROMPT_TOOLKIT_NO_CPR', None); t0 = time.monotonic()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.args(*extra)))
        th.join(); return rc, buf.getvalue(), time.monotonic() - t0
    def test_pipe_flood_during_active_task_zero_submissions_and_split_reads(self):
        SCRIPT['turns'] = [turn()]
        def writer(w):
            os.write(w, b'the task\n'); self.gate.started.wait(10)
            data = (CPR.encode() * 10000)
            for i in range(0, len(data), 7): os.write(w, data[i:i + 7])      # sequences split across reads
            os.write(w, b'\n\r\n/queue\n/status\n'); time.sleep(0.5); self.gate.ev.set(); os.close(w)   # then EOF while busy
        rc, out, dt = self.run_pipe(writer)
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], ['the task'])
        self.assertIn('Locally queued: 0; active: True', out); self.assertEqual(out.count('[Accepted locally'), 1); self.assertEqual(out.count('[RESULT'), 1)
        self.assertIn('reported cost=0.5', out); self.assertLess(len(out), 3000); self.assertLess(dt, 20)
        self.assertEqual(os.environ.get('PROMPT_TOOLKIT_NO_CPR'), '1')
    def test_pipe_flood_plus_one_genuine_prompt_exactly_once(self):
        SCRIPT['turns'] = [turn(), turn()]
        def writer(w):
            os.write(w, b'first\n'); self.gate.started.wait(10)
            os.write(w, (CPR.encode() * 3000) + b'\ngenuine \x1b[41;1Rprompt\n' + (CPR.encode() * 3000)); time.sleep(0.5); self.gate.ev.set(); os.close(w)
        rc, out, dt = self.run_pipe(writer)
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], ['first', 'genuine prompt'])
    def test_pipe_eof_while_idle_exits_and_repeated_eof_is_sticky(self):
        rc, out, dt = self.run_pipe(lambda w: os.close(w))
        self.assertEqual(rc, 0); self.assertEqual(SCRIPT['prompts'], []); self.assertLess(dt, 5); self.assertIn('Closed.', out)
        pt = self.m.PipeTerminal(os.open(os.devnull, os.O_RDONLY))
        async def go():
            for _ in range(5):
                with self.assertRaises(EOFError): await pt.prompt_async()
        asyncio.run(go())
    def test_pipe_status_counts_stream_stripped_replies(self):
        SCRIPT['turns'] = []
        rc, out, dt = self.run_pipe(lambda w: (os.write(w, (CPR.encode() * 50) + b'\n' + b'x' * 70000 + b'\n/fin\x1b[Aish\n/status\n/exit\n'), os.close(w)))
        self.assertIn('ignored_terminal_input=53', out); self.assertEqual(SCRIPT['prompts'], [])
    def test_pipe_eof_while_paused_with_queue_exits_with_message(self):
        SCRIPT['turns'] = []
        rc, out, dt = self.run_pipe(lambda w: (os.write(w, b'/pause\nqueued one\n'), time.sleep(0.3), os.close(w)))
        self.assertEqual(rc, 0); self.assertIn('1 queued prompt(s) were NOT run', out); self.assertEqual(SCRIPT['prompts'], []); self.assertLess(dt, 10)
    def test_pipe_commands_still_work(self):
        SCRIPT['turns'] = []
        rc, out, dt = self.run_pipe(lambda w: (os.write(w, b'/status\n/cost\n/queue\n/clear\n/bogus\n/exit\n'), os.close(w)))
        for want in ('IDLE | session=None', 'Last SDK reported cost', 'Locally queued: 0', 'Local queue cleared', 'Unknown command'): self.assertIn(want, out)
        self.assertEqual(SCRIPT['prompts'], [])

class Unattended(SupBase):
    def test_pipe_mode_keeps_autocontinue_until_completion_then_exits(self):
        w = Path(self.wd); n = []
        def mk(): n.append(1); (w / f'f{len(n)}.txt').write_text('x')
        SCRIPT['turns'] = [turn('step', True, mk), turn('step', True, mk), turn('done\nALL_TASKS_COMPLETE', True, mk)]
        r, wr = os.pipe(); self.m._stdin_is_tty = lambda: False; self.m.STDIN_FD = r
        def writer():
            os.write(wr, b'start\n' + CPR.encode() * 500 + b'\n'); os.close(wr)   # first message, replies, then EOF while busy
        th = threading.Thread(target=writer); th.start(); buf = io.StringIO(); t0 = time.monotonic()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.m.parse_args(['--supervised', '--workdir', self.wd, '--autocontinue', 'unlimited'])))
        th.join(); os.close(r)
        self.assertEqual(rc, 0); self.assertEqual(len(SCRIPT['prompts']), 3); self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', buf.getvalue()); self.assertLess(time.monotonic() - t0, 20)

if __name__ == '__main__': unittest.main()
