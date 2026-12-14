"""Regression tests of the console-reliability change (large assignment delivery, turn-limit recovery, strict completion marker, owner messages, deferred /run, command compatibility, readiness)."""
import asyncio, contextlib, hashlib, io, os, sys, types, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_console_v07 as tc
from test_console_v07 import SCRIPT, PromptSession, TOOLBARS

STATE_OPEN = '| id | status | step |\n|---|---|---|\n| LW-M15 | IN-PROGRESS | M-B |\n| LW-M16 | NOT-STARTED | - |\n'
STATE_DONE = '| id | status | step |\n|---|---|---|\n| LW-M15 | DONE | - |\n| LW-M16 | BLOCKED | - |\n'


class Rel(tc.SupBase):
    until = tc.NoProgress.until; run_auto = tc.NoProgress.run_auto; T = tc.NoProgress.T; stop_reason = tc.NoProgress.stop_reason; write = tc.NoProgress.write
    def ev(self, name, text):
        p = Path(self.wd) / 'docs' / 'evidence' / 't1' / name; p.parent.mkdir(parents=True, exist_ok=True); p.write_text(text)

    # ---- 1. large assignment: never on the command line, never truncated, loud failure
    def test_134k_assignment_is_delivered_through_a_prompt_file_not_argv(self):
        brief = (''.join(f'line {i} ' + 'x' * 300 + '\n' for i in range(500)))[:134385]
        self.assertEqual(len(brief.encode()), 134385)
        (Path(self.wd) / '.local-worker/TASK.md').write_text(brief); sys.modules['claude_agent_sdk.types'] = types.SimpleNamespace(SystemPromptFile=dict); self.addCleanup(sys.modules.pop, 'claude_agent_sdk.types', None)
        SCRIPT['turns'] = [self.T()]; PromptSession.lines = ['go', lambda: SCRIPT['results'] >= 1, '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.sargs()))
        sp = SCRIPT['options'].kw['system_prompt']
        self.assertEqual(rc, 0); self.assertIsInstance(sp, dict); self.assertEqual(sp['type'], 'file')
        data = Path(sp['path']).read_bytes()
        self.assertIn(brief.encode(), data, 'the complete brief is in the prompt file (no truncation)')
        self.assertIn('[System prompt delivery: file', buf.getvalue())
        for k, v in SCRIPT['options'].kw.items():
            if isinstance(v, str): self.assertLess(len(v.encode()), 100000, k)
        self.assertEqual(hashlib.sha256((Path(self.wd) / '.local-worker/TASK.md').read_bytes()).hexdigest(), hashlib.sha256(brief.encode()).hexdigest(), 'TASK.md untouched')

    def test_small_brief_stays_inline_and_loud_failures(self):
        opt, how = self.m.supervised_prompt_option(self.s()); self.assertIsInstance(opt, str); self.assertIn('# brief T1', opt); self.assertIn('inline', how)
        s = self.s(); s['brief'] = 'x' * 100000
        with self.assertRaisesRegex(RuntimeError, 'no system-prompt file option'): self.m.supervised_prompt_option(s, sdk_types=types.SimpleNamespace())
        s['brief'] = '   '
        with self.assertRaisesRegex(RuntimeError, 'TASK.md is empty'): self.m.supervised_prompt_option(s)
        s['brief'] = 'x' * 3000000
        with self.assertRaisesRegex(RuntimeError, 'REFUSED'): self.m.supervised_prompt_option(s, sdk_types=types.SimpleNamespace(SystemPromptFile=dict))
        s['brief'] = 'y' * 100000; (Path(self.wd) / '.local-worker/SYSTEM_PROMPT.txt').symlink_to(Path(self.tmp) / 'victim.txt')
        with self.assertRaisesRegex(RuntimeError, 'could not write'): self.m.supervised_prompt_option(s, sdk_types=types.SimpleNamespace(SystemPromptFile=dict))
        self.assertFalse((Path(self.tmp) / 'victim.txt').exists())

    # ---- 2. turn limit: recoverable with unlimited, bounded by the no-progress guard, terminal errors stay terminal
    def test_unlimited_recovers_error_max_turns_and_repeated_recovery_is_bounded(self):
        rc, out = self.run_auto([self.T(subtype='error_max_turns', err=True) for _ in range(12)], expect=8)
        self.assertNotIn('ERROR / STOPPED', ' '.join(TOOLBARS)); self.assertIn('Turn limit reached, recovering automatically', out)
        self.assertIn('[Auto-continue stopped: no progress in 8 turns]', out); self.assertEqual(len(SCRIPT['prompts']), 8); self.assertEqual(rc, 0)
    def test_progress_keeps_recovering_and_terminal_errors_stop(self):
        turns = [self.T(subtype='error_max_turns', err=True, do=self.write(f'docs/evidence/t1/r{i}.md', 'x')) for i in range(3)] + [self.T(text='fin\nALL_TASKS_COMPLETE', do=self.write('docs/evidence/t1/z.md', 'x'))]
        rc, out = self.run_auto(turns); self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', out); self.assertEqual(len(SCRIPT['prompts']), 4)
        for sub in ('error_during_execution', 'error_max_budget_usd', 'error_authentication'):
            SCRIPT.update({'prompts': [], 'results': 0}); TOOLBARS.clear()
            SCRIPT['turns'] = [self.T(subtype=sub, err=True), self.T()]; PromptSession.lines = ['go', self.until(lambda: SCRIPT['results'] >= 1), '/exit']; buf = io.StringIO()
            with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.m.parse_args(['--supervised', '--workdir', self.wd, '--autocontinue', 'unlimited'])))
            self.assertEqual(len(SCRIPT['prompts']), 1, sub); self.assertEqual(rc, 1); self.assertIn('stopped on an error', self.stop_reason())

    # ---- 3. completion marker
    def test_marker_must_be_the_exclusive_last_line(self):
        f = self.m.marker_is_final
        self.assertTrue(f('done\nALL_TASKS_COMPLETE')); self.assertTrue(f('done\nALL_TASKS_COMPLETE\n\n'))
        for t in ('ALL_TASKS_COMPLETE soon', 'done ALL_TASKS_COMPLETE', 'I will end with ALL_TASKS_COMPLETE\nmore text', '`ALL_TASKS_COMPLETE`', '> ALL_TASKS_COMPLETE', ''): self.assertFalse(f(t), t)
    def test_mention_in_text_does_not_stop_the_session(self):
        turns = [self.T(text='Plan: when all done I end with ALL_TASKS_COMPLETE.', do=self.write('docs/evidence/t1/a.md', '1')), self.T(text='milestone M15 delivered ALL_TASKS_COMPLETE', do=self.write('docs/evidence/t1/b.md', '1')),
                 self.T(text='all\nALL_TASKS_COMPLETE', do=self.write('docs/evidence/t1/c.md', '1'))]
        rc, out = self.run_auto(turns); self.assertEqual(len(SCRIPT['prompts']), 3); self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', out)
    def test_completion_check_cross_checks_progress_records(self):
        c = lambda: self.m.completion_check(self.s())
        self.assertTrue(c()[0], 'no STATE.md: nothing to contradict')
        self.ev('STATE.md', STATE_OPEN); ok, why = c(); self.assertFalse(ok); self.assertIn('LW-M15 IN-PROGRESS', why)
        self.ev('STATE.md', STATE_DONE); ok, why = c(); self.assertFalse(ok); self.assertIn('NEEDS.md', why)
        self.ev('NEEDS.md', 'x'); ok, why = c(); self.assertFalse(ok); self.assertIn('FINAL.md', why)
        self.ev('FINAL.md', 'x'); self.assertTrue(c()[0])
        self.ev('STATE.md', '| id | status |\n|--|--|\n| LW-M15 | `DELIVERED-VALIDATED` |\n| LW-M17 | BLOCKED-PARTIAL |\n'); self.assertTrue(c()[0])
    def test_marker_contradicted_by_state_is_rejected_then_accepted_when_true(self):
        self.ev('STATE.md', STATE_OPEN)
        def fix(): self.ev('STATE.md', STATE_DONE); self.ev('NEEDS.md', 'n'); self.ev('FINAL.md', 'f')
        turns = [self.T(text='all\nALL_TASKS_COMPLETE', do=self.write('docs/evidence/t1/a.md', '1')), self.T(text='really\nALL_TASKS_COMPLETE', do=fix)]
        rc, out = self.run_auto(turns); self.assertEqual(len(SCRIPT['prompts']), 2); self.assertTrue(SCRIPT['prompts'][1].startswith(self.m.MARKER_REJECT_PREFIX)); self.assertIn('LW-M15 IN-PROGRESS', SCRIPT['prompts'][1])
        self.assertIn('Completion marker rejected', out); self.assertIn('Auto-continue stopped: ALL_TASKS_COMPLETE', out)
    def test_repeated_rejected_markers_are_bounded(self):
        self.ev('STATE.md', STATE_OPEN)
        turns = [self.T(text='x\nALL_TASKS_COMPLETE', do=self.write(f'docs/evidence/t1/m{i}.md', '1')) for i in range(6)]
        rc, out = self.run_auto(turns, expect=3); self.assertEqual(len(SCRIPT['prompts']), 3); self.assertIn('rejected 3 times in a row', out)
    def test_decision_function_is_backward_compatible(self):
        d = self.m.autocontinue_decision
        self.assertEqual(d(5, 'x\nALL_TASKS_COMPLETE', 1, 0), (False, 'ALL_TASKS_COMPLETE', 0)); self.assertEqual(d(5, 'x\nALL_TASKS_COMPLETE', 1, 0, verify=(False, 'open'))[:2], (True, 'completion marker rejected: open'))
        self.assertFalse(d(0, 'x\nALL_TASKS_COMPLETE', 1, 0, verify=(False, 'open'))[0])

    # ---- 4. owner messages are never lost or postponed
    def test_owner_messages_go_before_automatic_prompts(self):
        from collections import deque
        q = deque([self.m.RECOVER_PROMPT]); self.m.enqueue_owner(q, 'owner 1'); self.m.enqueue_owner(q, 'owner 2'); self.assertEqual(list(q), ['owner 1', 'owner 2', self.m.RECOVER_PROMPT])
        q = deque(['a']); self.m.enqueue_owner(q, 'b'); self.assertEqual(list(q), ['a', 'b'])
        q = deque([self.m.marker_reject_prompt('why')]); self.m.enqueue_owner(q, 'o'); self.assertEqual(list(q)[0], 'o')
    def test_owner_message_queued_with_a_recovery_runs_first(self):
        turns = [self.T(subtype='error_max_turns', err=True, delay=0.4), self.T(), self.T(text='x\nALL_TASKS_COMPLETE')]
        SCRIPT['turns'] = turns; PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), 'OWNER-NOW', self.until(lambda: SCRIPT['results'] >= 3), '/exit']
        with contextlib.redirect_stdout(io.StringIO()): asyncio.run(self.m.pilot(self.m.parse_args(['--supervised', '--workdir', self.wd, '--autocontinue', '5'])))
        self.assertEqual(SCRIPT['prompts'][:3], ['go', 'OWNER-NOW', self.m.RECOVER_PROMPT])
    def test_fatal_stop_saves_unprocessed_owner_messages(self):
        SCRIPT['turns'] = [self.T(subtype='error_during_execution', err=True)]; PromptSession.lines = ['go', 'please also do X', self.until(lambda: SCRIPT['results'] >= 1), self.until(lambda: False, 0.3), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): rc = asyncio.run(self.m.pilot(self.sargs()))
        f = Path(self.wd) / '.local-worker/PENDING_OWNER_MESSAGES.txt'; self.assertEqual(rc, 1); self.assertIn('please also do X', f.read_text()); self.assertIn('NOT processed', buf.getvalue())

    # ---- 5. /run while the model works: queued to the turn boundary, hard-deny kept
    def test_run_while_busy_is_deferred_to_the_turn_boundary(self):
        turns = [self.T(delay=0.4), self.T()]
        SCRIPT['turns'] = turns; PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), '/run echo deferred-ok', self.until(lambda: SCRIPT['results'] >= 2), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): asyncio.run(self.m.pilot(self.sargs()))
        out = buf.getvalue(); self.assertIn('RUN approved and queued', out); self.assertEqual(len(SCRIPT['prompts']), 2); self.assertIn('deferred-ok', SCRIPT['prompts'][1]); self.assertIn('nothing else was running', SCRIPT['prompts'][1])
    def test_run_while_busy_keeps_the_hard_deny_and_other_commands_stay_refused(self):
        turns = [self.T(delay=0.4)]
        SCRIPT['turns'] = turns; PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), '/run git push origin x', self.until(lambda: SCRIPT['results'] >= 1), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): asyncio.run(self.m.pilot(self.sargs()))
        self.assertIn('HARD-DENIED', buf.getvalue()); self.assertEqual(len(SCRIPT['prompts']), 1)
        with self.assertRaises(RuntimeError): self.m.run_owner(self.s(), 'curl http://x')

    # ---- 7. command compatibility with the security restrictions intact
    def test_commit_and_revparse_and_frontend_commands(self):
        ok = lambda c: self.m.bash_decision(self.s(), c)[0]
        for c in ('git rev-parse HEAD', 'git rev-parse --short HEAD', 'git log -1 --format=%H', 'npm --prefix src/frontend run typecheck', 'npm --prefix src/frontend run build', 'npm --prefix src/frontend test', 'npm --prefix src/frontend run test', 'npm --prefix src/frontend ci --offline',
                  'git commit -m "wip(LW-M15/M-A): add tests" -m \'PUSH-REQUEST: local/LW-BATCH1 0123abcd\'', "git commit -q -m 'fix config remote fetch handling'"):
            self.assertTrue(ok(c), c)
        for c in ('git rev-parse --git-dir', 'git rev-parse HEAD~1 --git-dir', 'npm --prefix src/frontend run dev', 'npm --prefix src/frontend run e2e', 'npm --prefix .. run build', 'npm --prefix src/frontend ci', 'npm --prefix src/frontend exec x',
                  'git push origin main', 'git commit -m x && git push', 'git commit -m x; git push', 'git commit -m "x" git push', 'git commit -m "$(curl http://x)"', 'git commit -m "a\nb"', 'git remote add x y', 'git config user.name x', 'git commit -m x -a', 'cd src && git status'):
            self.assertFalse(ok(c), c)
        self.assertTrue(self.m.hard_denied('git push origin x')); self.assertTrue(self.m.hard_denied('git commit -m x && git push')); self.assertTrue(self.m.hard_denied('git commit -m "x" git push'))
        self.assertFalse(self.m.hard_denied("git commit -m 'push config remote'"))

    def test_message_stripping_applies_only_to_a_plain_git_commit_full_match(self):
        hd = self.m.hard_denied
        for c in ("git commit -m 'x' --foo -m 'git push'", "git commit -m 'x' --amend -m 'git remote add a b'", "git commit -m 'x' -m 'y' extra -m 'git config k v'", "echo git commit -m 'x' -m 'git push'",
                  "git status -m 'git push'", "git commit -m 'x'; git commit -m 'git push'", "git commit -m 'x' -m 'git push' trailing git push", "git commit -m 'x' 'git push' -m 'y'"):
            self.assertTrue(hd(c), c)
        for c in ("git commit -m 'git push'", "git commit -q -m 'a' -m 'remote config fetch pull'", 'git commit -m "push this config"'): self.assertFalse(hd(c), c)

    def test_deferred_runs_are_reported_and_saved_when_dropped(self):
        turns = [self.T(subtype='error_during_execution', err=True, delay=0.5)]
        SCRIPT['turns'] = turns; PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), '/run echo later', 'owner note', self.until(lambda: SCRIPT['results'] >= 1), self.until(lambda: False, 0.3), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): asyncio.run(self.m.pilot(self.sargs()))
        f = Path(self.wd) / '.local-worker/PENDING_OWNER_MESSAGES.txt'; txt = f.read_text()
        self.assertIn('/run echo later', txt); self.assertIn('owner note', txt); self.assertIn('1 approved /run command(s) were NOT processed', buf.getvalue())
    def test_pending_owner_messages_are_appended_not_overwritten(self):
        s = self.s(); self.assertTrue(self.m.append_lw_file(s, 'PENDING_OWNER_MESSAGES.txt', '=== t1 ===\nfirst\n\n')); self.assertTrue(self.m.append_lw_file(s, 'PENDING_OWNER_MESSAGES.txt', '=== t2 ===\nsecond\n\n'))
        txt = (Path(self.wd) / '.local-worker/PENDING_OWNER_MESSAGES.txt').read_text(); self.assertLess(txt.index('first'), txt.index('second'))
        (Path(self.wd) / '.local-worker/PENDING_OWNER_MESSAGES.txt').unlink(); (Path(self.wd) / '.local-worker/PENDING_OWNER_MESSAGES.txt').symlink_to(Path(self.tmp) / 'victim2.txt')
        self.assertFalse(self.m.append_lw_file(s, 'PENDING_OWNER_MESSAGES.txt', 'x')); self.assertFalse((Path(self.tmp) / 'victim2.txt').exists())
    def test_clear_and_interrupt_report_dropped_runs_and_interrupt_skips_the_deferred_run_phase(self):
        SCRIPT['turns'] = [self.T(delay=0.5)]; PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), '/run echo a', '/clear', self.until(lambda: SCRIPT['results'] >= 1), self.until(lambda: False, 0.3), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): asyncio.run(self.m.pilot(self.sargs()))
        self.assertIn('Dropped queued /run command(s), re-issue if needed: echo a', buf.getvalue()); self.assertEqual(len(SCRIPT['prompts']), 1)
        # a queued /run executing at the boundary: /interrupt must not call client.interrupt()
        SCRIPT.update({'prompts': [], 'results': 0, 'interrupted': False}); SCRIPT['turns'] = [self.T(delay=0.3)]
        PromptSession.lines = ['go', lambda: bool(SCRIPT['prompts']), '/run sleep 1', self.until(lambda: SCRIPT['results'] >= 1), '/interrupt', self.until(lambda: False, 1.5), '/exit']; buf = io.StringIO()
        with contextlib.redirect_stdout(buf): asyncio.run(self.m.pilot(self.sargs()))
        self.assertFalse(SCRIPT['interrupted']); self.assertIn('nothing to interrupt', buf.getvalue())

    # ---- 6/8. readiness and resume, read-only
    def test_readiness_report_is_read_only_and_labelled(self):
        before = sorted(str(p) for p in Path(self.wd).rglob('*') if '.git/' not in str(p))
        rep = self.m.readiness_report(self.s()); names = [r[0] for r in rep]
        for want in ('.NET SDK', 'node', 'npm', 'NuGet restore', 'frontend node_modules', 'PostgreSQL wrapper', 'PostgreSQL env', 'Python', 'claude-agent-sdk', 'ANTHROPIC_API_KEY'): self.assertTrue(any(want in n for n in names), want)
        self.assertTrue(all(r[1] in ('VERIFIED', 'UNTESTED', 'MISSING') for r in rep)); self.assertNotIn(tc.SECRET, repr(rep))
        self.assertEqual(sorted(str(p) for p in Path(self.wd).rglob('*') if '.git/' not in str(p)), before)
    def test_readiness_flag_prints_and_exits_without_api_call(self):
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf): rc = self.m.main(['--supervised', '--workdir', self.wd, '--readiness'])
        self.assertEqual(rc, 0); self.assertIn('[Readiness', buf.getvalue()); self.assertIsNone(SCRIPT['options']); self.assertIn('last commit:', buf.getvalue())
        with self.assertRaises(SystemExit), contextlib.redirect_stderr(io.StringIO()): self.m.parse_args(['--pilot', '--readiness'])
    def test_resume_report_shows_previous_stop_and_keeps_state(self):
        self.m.record_stop(self.s(), 'no progress in 8 turns'); (Path(self.wd) / 'wip.txt').write_text('x')
        lines = '\n'.join(self.m.resume_report(self.s())); self.assertIn('no progress in 8 turns', lines); self.assertIn('uncommitted changes: 1', lines); self.assertTrue((Path(self.wd) / 'wip.txt').exists())


if __name__ == '__main__': unittest.main()
