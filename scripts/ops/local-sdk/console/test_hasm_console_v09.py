"""V09 offline tests: no SDK requests, no network, no actual project modification."""
import json
import hashlib
import asyncio
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
import hasm_console_v09 as c


def manifest():
    return {'version':1,'task':'LW-V4','phases':[
        {'id':'P-REPORTING','title':'Reporting end to end','acceptance':['real implementation','tested registration']},
        {'id':'P-PRINT','title':'Print','acceptance':['approved contract','focused tests']}],
        'capabilities':['frontend-browser','linux-fixtures']}


class ManifestTests(unittest.TestCase):
    def test_valid(self):
        self.assertEqual(c.parse_phase_manifest(json.dumps(manifest()),'LW-V4'),manifest())

    def test_missing_empty_duplicate(self):
        for value in ([], [manifest()['phases'][0]]*2):
            m=manifest(); m['phases']=value
            with self.assertRaises(ValueError): c.parse_phase_manifest(json.dumps(m),'LW-V4')

    def test_no_arbitrary_capabilities(self):
        m=manifest();m['capabilities']=['sudo','shell-anything']
        with self.assertRaises(ValueError): c.parse_phase_manifest(json.dumps(m),'LW-V4')

    def test_no_v3_reuse(self):
        with self.assertRaises(ValueError): c.parse_phase_manifest(json.dumps(manifest()),'LW-V3')

    def test_missing_acceptance(self):
        m=manifest();m['phases'][0]['acceptance']=[]
        with self.assertRaises(ValueError): c.parse_phase_manifest(json.dumps(m),'LW-V4')

    def test_pinned_git_manifest_and_base(self):
        s={'task':'LW-V4','base':'a'*40}
        with patch.object(c,'run_argv',side_effect=[(0,'b'*40),(0,''),(0,json.dumps(manifest()))]) as run:
            self.assertEqual(c.load_phase_manifest(s),manifest())
            self.assertIn('a'*40+':'+c.PHASE_MANIFEST,run.call_args.args[1])
        with patch.object(c,'run_argv',side_effect=[(0,'b'*40),(1,'')]):
            with self.assertRaises(RuntimeError): c.load_phase_manifest(s)


class PhaseTests(unittest.TestCase):
    ids=['P-REPORTING','P-PRINT']
    def decision(self,state,needs='| N-1 | exact external blocker |',final='final',metrics='metrics'):
        return c.phase_state_decision(self.ids,state,needs,final,metrics)[0]

    def test_two_phases_not_72(self):
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit and tests |\n| P-PRINT | DELIVERED-VALIDATED | evidence |'),'COMPLETE')

    def test_in_progress_prevents_wait(self):
        self.assertEqual(self.decision('| P-REPORTING | IN-PROGRESS | work |\n| P-PRINT | BLOCKED | N-1 |'),'INVALID')

    def test_missing_phase_and_unknown_phase(self):
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit |'),'INVALID')
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit |\n| P-NEW | DONE | commit |'),'INVALID')

    def test_blocker_must_match_needs(self):
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit |\n| P-PRINT | BLOCKED | N-1 |'),'WAITING')
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit |\n| P-PRINT | BLOCKED | N-2 |'),'INVALID')
        self.assertEqual(self.decision('| P-REPORTING | DONE | commit |\n| P-PRINT | BLOCKED | vague |'),'INVALID')

    def test_final_and_metrics_required(self):
        rows='| P-REPORTING | DONE | commit |\n| P-PRINT | DONE | commit |'
        self.assertEqual(self.decision(rows,final=''),'INVALID')
        self.assertEqual(self.decision(rows,metrics=''),'INVALID')

    def test_dirty_worker_cannot_claim_terminal(self):
        s={'cwd':'/tmp/LW-V4','task':'LW-V4','base':'a'*40,'allowed':['safe'],'phase_manifest':manifest()}
        with patch.object(c,'kit_scope',return_value=(s['base'],s['allowed'])),patch.object(c,'load_phase_manifest',return_value=manifest()),patch.object(c,'run_argv',return_value=(0,' M file')):
            self.assertEqual(c.completion_state(s)[0],'INVALID')


class CapabilityTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.s={'cwd':self.tmp.name,'linux':self.tmp.name,'allowed':[],'phase_manifest':manifest()}

    def tearDown(self):
        self.tmp.cleanup()

    def test_exact_fixtures(self):
        for cmd in ('bash scripts/linux/tests/test-linux-package.sh','bash scripts/linux/tests/V3-health-smoke-test.sh'):
            self.assertTrue(c.bash_decision(self.s,cmd)[0])
            self.assertFalse(c.bash_decision(self.s,cmd+' extra')[0])
            self.assertFalse(c.bash_decision(self.s,cmd+' | cat')[0])
            self.assertFalse(c.bash_decision(self.s,cmd+' > /dev/null')[0])

    def test_fixture_requires_capability(self):
        self.s['phase_manifest']['capabilities']=[]
        self.assertFalse(c.bash_decision(self.s,'bash scripts/linux/tests/test-linux-package.sh')[0])

    def test_browser_capability(self):
        for cmd in ('npm --prefix src/frontend run qa:screens','npm --prefix src/frontend run test:geometry'):
            self.assertTrue(c.bash_decision(self.s,cmd)[0])
        self.s['phase_manifest']['capabilities']=[]
        self.assertFalse(c.bash_decision(self.s,'npm --prefix src/frontend run qa:screens')[0])

    def test_quoted_dotnet_or_filter(self):
        cmd='dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter "FullyQualifiedName~A|FullyQualifiedName~B"'
        self.assertTrue(c.bash_decision(self.s,cmd)[0])
        self.assertFalse(c.bash_decision(self.s,cmd.replace('~B','~B;curl'))[0])

    def test_hard_deny_and_unapproved_runner(self):
        for cmd in ('sudo bash scripts/e2e-fullstack/run.sh','bash scripts/e2e-fullstack/run.sh','git push origin HEAD','curl https://example.invalid','bash other.sh'):
            self.assertFalse(c.bash_decision(self.s,cmd)[0],cmd)

    def test_start_requires_autocontinue(self):
        args=['--supervised','--workdir','/home/salem/hasm-local/LW-V4','--start']
        with self.assertRaises(SystemExit): c.parse_args(args)
        self.assertTrue(c.parse_args(args+['--autocontinue','unlimited']).start)
        self.assertTrue(c.parse_args(['--supervised','--workdir','/home/salem/hasm-local/LW-V4','--phase-check']).phase_check)

class E2ECapabilityTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        root=Path(self.tmp.name)
        worker=root/'LW-V4'; worker.mkdir()
        kit=root/'kit'; kit.mkdir()
        self.runner=kit/c.E2E_KIT
        self.runner.write_bytes(b'owner-reviewed runner')
        self.receipt=self.runner.with_suffix('.sha256')
        self.receipt.write_text(hashlib.sha256(self.runner.read_bytes()).hexdigest())
        m=manifest(); m['capabilities']=['real-backend-e2e']
        self.s={'cwd':str(worker),'linux':str(worker),'task':'LW-V4','allowed':[],'phase_manifest':m}

    def test_exact_aliases_only(self):
        for suite in ('smoke','v4','all'):
            self.assertTrue(c.bash_decision(self.s,'hasm-e2e '+suite)[0])
        for cmd in ('hasm-e2e --help','hasm-e2e smoke extra','hasm-e2e all | cat','hasm-e2e smoke > /dev/null','hasm-e2e smoke; git push','hasm-e2e  smoke','bash ../kit/run-local-v4-e2e.sh LW-V4 all'):
            self.assertFalse(c.bash_decision(self.s,cmd)[0],cmd)

    def test_requires_pinned_capability_and_v4(self):
        self.s['phase_manifest']['capabilities']=[]
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])
        self.s['phase_manifest']['capabilities']=['real-backend-e2e']
        self.s['task']='LW-V3'
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])

    def test_missing_or_changed_runner_refused(self):
        self.runner.write_bytes(b'changed')
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])
        self.runner.unlink()
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])

    def test_missing_receipt_and_symlink_refused(self):
        self.receipt.unlink()
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])
        self.receipt.write_text(hashlib.sha256(self.runner.read_bytes()).hexdigest())
        other=self.runner.with_name('other.sh'); self.runner.rename(other)
        self.runner.symlink_to(other)
        self.assertFalse(c.bash_decision(self.s,'hasm-e2e smoke')[0])

    def test_hook_rewrites_only_fixed_command(self):
        from unittest.mock import AsyncMock
        data={'tool_name':'Bash','tool_input':{'command':'hasm-e2e v4'}}
        with patch.object(c,'worker_guard_async',new=AsyncMock(return_value={})):
            result=asyncio.run(c.supervised_guard_async(self.s,data))
        out=result['hookSpecificOutput']
        self.assertEqual(out['permissionDecision'],'allow')
        self.assertEqual(out['updatedInput']['timeout'],c.PG_TIMEOUT_MS)
        import shlex
        argv=shlex.split(out['updatedInput']['command'])
        self.assertEqual(argv[:2],['/usr/bin/env','-i'])
        self.assertEqual(argv[-3:],[str(self.runner),'LW-V4','v4'])

    def test_hook_refuses_changed_runner(self):
        from unittest.mock import AsyncMock
        self.runner.write_bytes(b'changed')
        with patch.object(c,'worker_guard_async',new=AsyncMock(return_value={})):
            result=asyncio.run(c.supervised_guard_async(self.s,{'tool_name':'Bash','tool_input':{'command':'hasm-e2e all'}}))
        self.assertEqual(result['hookSpecificOutput']['permissionDecision'],'deny')

    def test_capability_is_valid_manifest(self):
        self.assertEqual(c.parse_phase_manifest(json.dumps(self.s['phase_manifest']),'LW-V4'),self.s['phase_manifest'])


if __name__=='__main__': unittest.main()
