"""Offline V08 regression tests. No SDK, API, network or live repository writes."""
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
import hasm_console_v08 as c

IDS = """T-CDF-001 T-CDF-002 T-CDF-003 T-CDF-004 T-CDF-005 T-CDF-006 T-ACC-010 T-INV-001 T-INV-002 T-INV-003 T-INV-010 T-PUR-001 T-PUR-002 T-SAL-001 T-SAL-002 T-SAL-003 T-SAL-004 T-AR-001 T-AR-002 T-AR-003 T-AR-004 T-AR-005 T-AR-006 T-AR-007 T-FX-001 T-FX-002 T-CASH-002 T-CASH-003 T-CASH-004 T-CASH-005 T-CASH-006 T-MIG-001 T-MIG-002 T-MIG-003 T-MIG-004 T-MIG-005 T-MIG-006 T-MIG-007 T-MIG-008 T-MIG-009 T-ADM-004 T-ADM-005 T-ADM-006 T-RPT-001 T-RPT-002 T-RPT-005 T-RPT-006 T-RPT-007 T-PRT-001 T-PRT-002 T-PRT-003 T-QA-001 T-QA-002 T-QA-003 T-QA-005 T-QA-006 T-QA-007 T-QA-008 T-IDN-004 T-SEC-005 T-UPD-003 T-WIN-001 T-LNX-001 T-LNX-002 T-LNX-003 T-LNX-004 T-LNX-005 T-UI-002 T-UI-003 T-UI-004 T-UI-005 T-UI-006""".split()
NEEDS = '| N-7 | waiting for Cloud |'


def rows(status='DONE'):
    return '\n'.join(f'| {i} | {status} | evidence N-7 |' for i in IDS)


class CompletionTests(unittest.TestCase):
    def decision(self, state, needs=NEEDS, final='final', metrics='metrics', ids=IDS):
        return c.v3_state_decision(ids, state, needs, final, metrics)[0]

    def test_exact_72(self):
        self.assertEqual(len(set(IDS)), 72)
        self.assertEqual(self.decision(rows()), 'COMPLETE')

    def test_all_blocked_is_wait_not_complete(self):
        self.assertEqual(self.decision(rows('BLOCKED')), 'WAITING')

    def test_partial_is_wait(self):
        self.assertEqual(self.decision(rows().replace('T-CDF-001 | DONE', 'T-CDF-001 | BLOCKED-PARTIAL')), 'WAITING')

    def test_open_rejected(self):
        for st in ('NOT-STARTED', 'IN-PROGRESS'):
            self.assertEqual(self.decision(rows().replace('T-CDF-001 | DONE', 'T-CDF-001 | '+st)), 'INVALID')

    def test_grouped_and_cloud_reserved(self):
        state = rows()
        state = state.replace('| T-CDF-001 | DONE | evidence N-7 |\n| T-CDF-002 | DONE | evidence N-7 |', '| T-CDF-001, 002 | BLOCKED-PARTIAL | evidence N-7 |')
        state = state.replace('T-WIN-001 | DONE', 'T-WIN-001 | BLOCKED (external, Cloud-reserved)')
        self.assertEqual(self.decision(state), 'WAITING')

    def test_missing_duplicate_extra_unknown(self):
        lines = rows().splitlines()
        for state in ('\n'.join(lines[1:]), rows()+'\n'+lines[0], rows()+'\n| T-ZZZ-001 | DONE | evidence |', rows().replace('T-CDF-001 | DONE', 'T-CDF-001 | MAYBE')):
            self.assertEqual(self.decision(state), 'INVALID')

    def test_missing_needs_final_metrics_and_manifest(self):
        self.assertEqual(self.decision(rows('BLOCKED'), needs=''), 'INVALID')
        self.assertEqual(self.decision(rows(), final=''), 'INVALID')
        self.assertEqual(self.decision(rows(), metrics=''), 'INVALID')
        self.assertEqual(self.decision(rows(), ids=IDS[:-1]), 'INVALID')
        self.assertEqual(self.decision(''), 'INVALID')

    def test_marker_last_line_only(self):
        self.assertEqual(c.final_signal('summary\nWAITING_DEPENDENCIES\n'), c.WAITING_MARKER)
        self.assertEqual(c.final_signal('summary\nALL_TASKS_COMPLETE'), c.COMPLETION_MARKER)
        self.assertIsNone(c.final_signal('ALL_TASKS_COMPLETE\nnot actually finished'))
        self.assertIsNone(c.final_signal('quoted WAITING_DEPENDENCIES'))

    def test_current_marker_guard_with_open_rows(self):
        go, reason, _ = c.autocontinue_decision(10, c.COMPLETION_MARKER, 1, 0, verify=(False, 'open rows'))
        self.assertTrue(go)
        self.assertIn('rejected', reason)

    def test_pinned_manifest_and_missing_file(self):
        with tempfile.TemporaryDirectory() as tmp:
            s = {'cwd':tmp, 'task':'LW-V3', 'base':'a'*40, 'allowed':['safe']}
            p = Path(tmp)/'docs/evidence/lw-v3'; p.mkdir(parents=True)
            for name, value in [('STATE.md',rows('BLOCKED')),('NEEDS.md',NEEDS),('FINAL.md','final'),('METRICS.md','metrics')]:
                (p/name).write_text(value)
            manifest = '\n'.join('| '+i+' | AUTHORIZED-CHECK |' for i in IDS)
            with patch.object(c,'kit_scope',return_value=(s['base'],s['allowed'])), patch.object(c,'run_argv',return_value=(0,manifest)) as run:
                self.assertEqual(c.completion_state(s)[0],'WAITING')
                self.assertIn(s['base']+':'+c.V3_MANIFEST,run.call_args.args[1])
                self.assertFalse(c.completion_check(s)[0])
                (p/'STATE.md').unlink()
                self.assertEqual(c.completion_state(s)[0],'INVALID')


class ResumeTests(unittest.TestCase):
    def setUp(self):
        self.s = {'cwd':'/tmp/LW-V3','task':'LW-V3','base':'a'*40,'allowed':['safe']}
        self.event = {'nonce':'event-0001','base':'a'*40,'head':'b'*40,'resolved':['N-7']}
        self.responses = [(0,'b'*40),(0,'local/LW-V3'),(0,'no-push://disabled-for-local-worker'),(0,'')]

    def validate(self, event=None, responses=None, scope=None):
        with patch.object(c,'kit_scope',return_value=scope if scope is not None else (self.s['base'],self.s['allowed'])), patch.object(c,'run_argv',side_effect=responses if responses is not None else self.responses):
            return c.validate_resume_signal(self.s,json.dumps(event if event is not None else self.event).encode())

    def test_event_good(self):
        self.assertEqual(self.validate(),(True,'N-7'))

    def test_scope_and_head_and_push_guard(self):
        self.assertFalse(self.validate(scope=('c'*40,['safe']))[0])
        self.assertFalse(self.validate(responses=[(0,'c'*40)])[0])
        self.assertFalse(self.validate(responses=[(0,'b'*40),(0,'local/LW-V3'),(0,'https://example.invalid')])[0])
        self.assertFalse(self.validate(responses=[(0,'b'*40),(0,'local/LW-V3'),(0,'no-push://disabled-for-local-worker'),(0,' M x')])[0])

    def test_invalid_signal_fields(self):
        for k,v in [('base','c'*40),('head','bad'),('nonce','x'),('resolved',['shell command']),('resolved',[])]:
            event=dict(self.event);event[k]=v
            self.assertFalse(self.validate(event)[0])
        event=dict(self.event);event['command']='anything'
        self.assertFalse(self.validate(event)[0])

    def test_signal_file_outside_clone_and_symlink_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            s=dict(self.s,cwd=str(Path(tmp)/'LW-V3'))
            p=c.resume_signal_path(s)
            self.assertEqual(p,Path(tmp)/'kit/tasks/LW-V3.resume.json')
            p.parent.mkdir(parents=True)
            p.write_bytes(b'{}')
            self.assertEqual(c.read_resume_signal(s),b'{}')
            p.unlink()
            target=Path(tmp)/'target';target.write_bytes(b'{}')
            p.symlink_to(target)
            self.assertIsNone(c.read_resume_signal(s))

    def test_runtime_limit(self):
        self.assertTrue(c.runtime_exceeded(0,1,3600))
        self.assertFalse(c.runtime_exceeded(0,None,100000))

    def test_wait_existing_requires_autocontinue(self):
        a=c.parse_args(['--supervised','--workdir','/home/salem/hasm-local/LW-V3','--autocontinue','unlimited','--wait-existing'])
        self.assertTrue(a.wait_existing)
        with self.assertRaises(SystemExit):
            c.parse_args(['--supervised','--workdir','/home/salem/hasm-local/LW-V3','--wait-existing'])


if __name__ == '__main__':
    unittest.main()
