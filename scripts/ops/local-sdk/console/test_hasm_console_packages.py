"""Offline tests of the exact candidate console. No SDK, GitHub or product test run."""
import copy
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

P = Path(__file__).with_name('hasm_console_packages.py')
spec = importlib.util.spec_from_file_location('package_console', P)
c = importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)
TASK='lb-master-03-full'
E='docs/evidence/'+TASK+'/'
SRC='src/backend/Hasm.Infrastructure/Reporting/M3Example.cs'
TEST='tests/unit/Hasm.Infrastructure.Tests/M3ExampleTests.cs'
DOC='docs/user-guide/M3-Example.md'

def phase(i, paths):
    return {'id':i,'title':'Example','paths':paths,'acceptance':['Test it'],'requirements':['Approved scope'],'admission_evidence':['Fixture only']}

def manifest():
    return {'version':1,'task':TASK,'status':'APPROVED_FOR_LAUNCH','assignment_sha256':'a'*64,
            'scope':[E+'**',SRC,TEST,DOC],'edit_existing':[],'capabilities':[],
            'lead_reservation_record':'synthetic fixture only','phases':[phase('P-REPORTING',[SRC,TEST]),phase('P-DOC',[DOC])]}

class ManifestTests(unittest.TestCase):
    def test_dynamic_phases(self):
        m=manifest()
        self.assertIsNone(c.manifest_error(m,TASK))
        m['phases'][0]['id']='P-ANY-NEW-PHASE'
        self.assertIsNone(c.manifest_error(m,TASK))
        self.assertIsNone(c.manifest_error(dict(m,task='lb-master-104-full',scope=['docs/evidence/lb-master-104-full/**',SRC,TEST,DOC]),'lb-master-104-full'))

    def test_no_authority_from_candidate_or_task_mismatch(self):
        for change in ({'status':'PREPARED_NOT_ADMITTED'},{'task':'lb-master-04-full'},{'version':True},{'assignment_sha256':''},{'lead_reservation_record':''},{'capabilities':['frontend-browser']},{'edit_existing':[SRC]},{'extra':True}):
            with self.subTest(change=change):
                self.assertIsNotNone(c.manifest_error(dict(manifest(),**change),TASK))
        for t in ('lb-next','LW-V4','../evil','lb-master-03-full/other',None):
            self.assertIsNotNone(c.manifest_error(manifest(),t))

    def test_unsafe_paths(self):
        for p in ('.github/workflows/backend.yml','src/backend/Hasm.Infrastructure/Reporting/Program.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/XSetup.cs','src/backend/Hasm.Infrastructure/Reporting/XEndpoints.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/Migrations/001.cs','src/backend/Hasm.Infrastructure/Reporting/NUL.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/.git/X.cs','src/backend/Hasm.Infrastructure/Reporting/../X.cs',
                  'src/backend/Hasm.Infrastructure/Reporting//X.cs','src/backend/Hasm.Infrastructure/Reporting/*.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/X.csproj','src/backend/Hasm.Infrastructure/Reporting/X.sh',
                  'src/frontend/apps/web/src/X.tsx','tools/verify/X.cs','scripts/ops/local-sdk/X.cs',
                  'docs/DECISIONS.md','docs/user-guide/../COORDINATION.md','docs/user-guide/CON.md'):
            with self.subTest(p=p):
                m=manifest();m['scope'][1]=p;m['phases'][0]['paths'][0]=p
                self.assertIsNotNone(c.manifest_error(m,TASK))

    def test_scope_and_phase_integrity(self):
        cases=[]
        for fn in (
            lambda m:m['scope'].append(SRC),
            lambda m:m['scope'].append(SRC.lower()),
            lambda m:m['scope'].append(SRC+'/Nested.cs'),
            lambda m:m['scope'].remove(E+'**'),
            lambda m:m['scope'].append('docs/user-guide/M3-Extra.md'),
            lambda m:m['phases'].append(phase('P-DOC',[DOC])),
            lambda m:m['phases'].append(phase('P-OVERLAP',[DOC])),
            lambda m:m['phases'][0]['paths'].remove(TEST),
            lambda m:m['phases'][0].update(acceptance=[]),
            lambda m:m['phases'][0].update(id='bad'),
            lambda m:m['phases'][0].update(paths=[SRC,TEST,SRC]),
            lambda m:m['phases'][0].update(paths=['docs/user-guide/Missing.md']),
            lambda m:m.update(phases=[]),
        ):
            m=manifest();fn(m);cases.append(m)
        for i,m in enumerate(cases):
            with self.subTest(i=i): self.assertIsNotNone(c.manifest_error(m,TASK))

    def test_duplicate_json(self):
        with self.assertRaises(ValueError):
            json.loads('{"scope":[],"scope":[]}',object_pairs_hook=c.unique_json_pairs)

    def test_base_collisions(self):
        s=manifest()['scope']
        self.assertIsNone(c.base_scope_error(s,E,{'docs/user-guide/Existing.md'}))
        for p in (SRC,SRC.lower(),SRC+'/child',SRC.rsplit('/',1)[0],E+'STATE.md',E.rstrip('/'),'docs/evidence'):
            with self.subTest(p=p): self.assertIsNotNone(c.base_scope_error(s,E,{p}))

    def test_write_guard(self):
        s={'task':TASK,'allowed':manifest()['scope'],'base_paths':set()}
        for p in (SRC,TEST,DOC,E+'STATE.md',E+'n1/metrics.json'):
            self.assertTrue(c.allowed_write(s,p),p)
        for p in (E+'x.cs',E+'x.sh',E+'.git/x.md',E+'NUL.md',E+'../x.md',SRC+'.bak','docs/COORDINATION.md','src/backend/Hasm.Infrastructure/Reporting/Other.cs'):
            self.assertFalse(c.allowed_write(s,p),p)
        s['base_paths']={SRC}
        self.assertFalse(c.allowed_write(s,SRC))

    def test_marker(self):
        p=['P-NEW']
        self.assertEqual(c.phase_state_decision(p,'| P-NEW | DONE | actual evidence |','','final','metrics')[0],'COMPLETE')
        self.assertEqual(c.phase_state_decision(p,'| P-NEW | BLOCKED | N-1 |','| N-1 | blocker |','final','metrics')[0],'WAITING')
        for state,needs in (('| P-NEW | BLOCKED | N-1 |',''),('| P-NEW | IN-PROGRESS | progress |',''),('| P-OTHER | DONE | evidence |',''),('| P-NEW | DONE | evidence |\n| P-NEW | DONE | evidence |','')):
            self.assertEqual(c.phase_state_decision(p,state,needs,'final','metrics')[0],'INVALID')

class PinAndDeliveryTests(unittest.TestCase):
    def test_pinned_load_and_hash(self):
        m=manifest(); brief='approved fixture brief\n';m['assignment_sha256']=hashlib.sha256(brief.encode()).hexdigest()
        s={'task':TASK,'base':'b'*40,'allowed':m['scope'],'brief':brief}
        def runner(s,argv,timeout,clean=False):
            if 'rev-parse' in argv:return 0,'c'*40+'\n'
            if 'merge-base' in argv:return 0,''
            if argv[-1].endswith('/ADMISSION.json'):return 0,json.dumps(m)
            if argv[-1].endswith('/ASSIGNMENT.md'):return 0,brief
            raise AssertionError(argv)
        with patch.object(c,'run_argv',side_effect=runner):
            self.assertEqual(c.load_phase_manifest(s),m)
            s['brief']='changed'
            with self.assertRaises(RuntimeError):c.load_phase_manifest(s)
            s['brief']=brief;s['allowed']=list(reversed(m['scope']))
            with self.assertRaises(RuntimeError):c.load_phase_manifest(s)
            s['allowed']=m['scope'];m['assignment_sha256']='a'*64
            with self.assertRaises(RuntimeError):c.load_phase_manifest(s)

    def test_delivery_paths_and_modes(self):
        m=manifest();s={'task':TASK,'base':'b'*40,'cwd':'/tmp/example','allowed':m['scope'],'base_paths':set(),'phase_manifest':m}
        def check(diff,merges='',push='no-push://disabled-for-local-worker'):
            def runner(s,argv,timeout,clean=False):
                if 'remote' in argv:return 0,push+'\n'
                if 'diff' in argv:return 0,diff
                if 'rev-list' in argv:return 0,merges
                raise AssertionError(argv)
            with patch.object(c,'kit_scope',return_value=(s['base'],s['allowed'])),patch.object(c,'load_phase_manifest',return_value=m),patch.object(c,'run_argv',side_effect=runner):
                return c.package_delivery_error(s)
        def record(p,mode='100644',status='A'):return ':000000 '+mode+' 0000000 abcdef0 '+status+'\0'+p+'\0'
        self.assertIsNone(check(record(SRC)+record(E+'STATE.md')))
        for d in ('',record(SRC,'120000'),record(SRC,'100755'),record(SRC,status='M'),record('docs/DECISIONS.md'),record(E+'bad.sh'),record(E+'a.md')+record(E+'A.md'),record(SRC)[:-1]):
            self.assertIsNotNone(check(d),d)
        self.assertIsNotNone(check(record(SRC),merges='a'*40))
        self.assertIsNotNone(check(record(SRC),push='https://example.invalid'))

    def test_commands(self):
        with tempfile.TemporaryDirectory() as d:
            s={'task':TASK,'cwd':d,'allowed':manifest()['scope'],'base_paths':set(),'phase_manifest':manifest()}
            self.assertIsNotNone(c._cmd_rule(s,['npm','--prefix','src/frontend','run','test']))
            self.assertIsNotNone(c._cmd_rule(s,['npx','playwright']))
            self.assertIsNotNone(c._dotnet_rule(s,['dotnet','test','--no-restore','tests/integration/Hasm.Database.IntegrationTests']))
            self.assertIsNone(c._dotnet_rule(s,['dotnet','test','--no-restore','tests/unit/Hasm.Infrastructure.Tests']))
            self.assertIsNone(c._cmd_rule(s,['bash',c.PG_WRAPPER,'--class','ExampleTests','--expect','ExampleTests=2']))
            self.assertIsNotNone(c._cmd_rule(s,['bash',c.PG_WRAPPER,'--connection','example']))

if __name__=='__main__':unittest.main()
