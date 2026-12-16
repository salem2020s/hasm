"""Offline tests of the exact candidate console. No SDK, GitHub or product test run."""
import copy
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import subprocess
from types import SimpleNamespace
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
                  'docs/DECISIONS.md','docs/user-guide/../COORDINATION.md','docs/user-guide/CON.md','docs/user-guide/M3..bad.md',
                  'docs/user-guide/COM0.md','docs/user-guide/LPT0.md',
                  'src/backend/Hasm.Infrastructure/Reporting/DependencyInjection.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/PermissionCatalogExtra.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/ReportModule.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/AssemblyInfo.cs',
                  'src/backend/Hasm.Infrastructure/Inbox/M3Example.cs',
                  'docs/runbooks/linux/M3-Example.md'):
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

    def test_fully_allocated_ancestor_collision(self):
        m=manifest()
        nested=SRC+'/Nested.cs'
        m['scope'].append(nested)
        m['phases'][0]['paths'].append(nested)
        self.assertEqual(c.manifest_error(m,TASK),'file/ancestor collision')

    def test_source_tripwires(self):
        good='namespace Hasm.Infrastructure.Reporting; public sealed class Report {}'
        self.assertIsNone(c.package_content_error(SRC,good))
        self.assertIsNone(c.package_content_error(TEST,'namespace Hasm.Infrastructure.Tests.ReportData; public class ReportTests {}'))
        self.assertIsNone(c.package_content_error(DOC,'partial and module are legitimate prose'))
        for source in (
            'namespace Hasm.Infrastructure.Access; public sealed partial class PermissionCatalog {}',
            'namespace Hasm.Infrastructure.Reporting; public partial class Existing {}',
            'namespace Hasm.Infrastructure.Reporting; [ModuleInitializer] public static void Init() {}',
            'namespace Hasm.Infrastructure.Reporting; [assembly: SomeAttribute]',
            'namespace Hasm.Infrastructure.Reporting; [ module : SomeAttribute]',
            'namespace Hasm.Infrastructure.Reporting; public class X { /* \\u0061 */ }',
            'namespace Hasm.Infrastructure.Access; public class X {}',
            'namespace Hasm.Infrastructure.Reporting; namespace Hasm.Infrastructure.Access { public class X {} }',
            'public class X {}',
        ):
            with self.subTest(source=source): self.assertIsNotNone(c.package_content_error(SRC,source))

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

    def test_loader_rejects_duplicate_key_at_read_boundary(self):
        m=manifest(); brief='approved fixture brief\n';m['assignment_sha256']=hashlib.sha256(brief.encode()).hexdigest()
        s={'task':TASK,'base':'b'*40,'allowed':m['scope'],'brief':brief}
        # Duplicate first key is overwritten by a valid final key with ordinary json.loads.
        raw='{"version":99,'+json.dumps(m)[1:]
        self.assertEqual(json.loads(raw),m)
        def runner(s,argv,timeout,clean=False):
            if 'rev-parse' in argv:return 0,'c'*40+'\n'
            if 'merge-base' in argv:return 0,''
            if argv[-1].endswith('/ADMISSION.json'):return 0,raw
            if argv[-1].endswith('/ASSIGNMENT.md'):return 0,brief
            raise AssertionError(argv)
        with patch.object(c,'run_argv',side_effect=runner):
            with self.assertRaisesRegex(RuntimeError,'invalid admission JSON'):
                c.load_phase_manifest(s)

    def test_delivery_paths_and_modes(self):
        m=manifest();s={'task':TASK,'base':'b'*40,'cwd':'/tmp/example','allowed':m['scope'],'base_paths':set(),'phase_manifest':m}
        def check(diff,merges='',push='no-push://disabled-for-local-worker',scope_changed=False):
            def runner(s,argv,timeout,clean=False):
                if 'remote' in argv:return 0,push+'\n'
                if 'diff' in argv:return 0,diff
                if 'rev-list' in argv:return 0,merges
                raise AssertionError(argv)
            with patch.object(c,'kit_scope',return_value=(s['base'],[] if scope_changed else s['allowed'])),patch.object(c,'load_phase_manifest',return_value=m),patch.object(c,'run_argv',side_effect=runner),patch.object(c,'package_history_error',return_value=None):
                return c.package_delivery_error(s)
        def record(p,mode='100644',status='A'):return ':000000 '+mode+' 0000000 abcdef0 '+status+'\0'+p+'\0'
        self.assertIsNone(check(record(SRC)+record(E+'STATE.md')))
        for d in ('',record(SRC,'120000'),record(SRC,'100755'),record(SRC,status='M'),record('docs/DECISIONS.md'),record(E+'bad.sh'),record(E+'a.md')+record(E+'A.md'),record(SRC)[:-1]):
            self.assertIsNotNone(check(d),d)
        self.assertIsNotNone(check(record(SRC),merges='a'*40))
        self.assertIsNotNone(check(record(SRC),push='https://example.invalid'))
        self.assertEqual(check(record(SRC),scope_changed=True),'owner scope changed')

    def test_commands(self):
        with tempfile.TemporaryDirectory() as d:
            s={'task':TASK,'cwd':d,'allowed':manifest()['scope'],'base_paths':set(),'phase_manifest':manifest()}
            self.assertIsNotNone(c._cmd_rule(s,['npm','--prefix','src/frontend','run','test']))
            self.assertIsNotNone(c._cmd_rule(s,['npx','playwright']))
            self.assertIsNotNone(c._dotnet_rule(s,['dotnet','test','--no-restore','tests/integration/Hasm.Database.IntegrationTests']))
            self.assertIsNone(c._dotnet_rule(s,['dotnet','test','--no-restore','tests/unit/Hasm.Infrastructure.Tests']))
            self.assertIsNone(c._cmd_rule(s,['bash',c.PG_WRAPPER,'--class','ExampleTests','--expect','ExampleTests=2']))
            self.assertIsNotNone(c._cmd_rule(s,['bash',c.PG_WRAPPER,'--connection','example']))
            self.assertIsNotNone(c._cmd_rule(s,['bash',c.PG_WRAPPER,'--class','ExampleTests','--connection','example']))


class RealPinnedGitTests(unittest.TestCase):
    def test_setup_delivery_and_resume_checks(self):
        # A completely disposable git repo; no fetch/push, no SDK, no real product data.
        with tempfile.TemporaryDirectory() as root:
            root=Path(root); work=root/TASK; work.mkdir(); kit=root/'kit'/'tasks';kit.mkdir(parents=True)
            def git(*args):
                return subprocess.check_output(['git','-C',str(work),*args],stderr=subprocess.STDOUT).decode()
            git('init','-q');git('config','user.name','Claude Local');git('config','user.email','claude-local@hasm.invalid')
            git('config','commit.gpgsign','false');git('checkout','-qb','local/'+TASK)
            git('remote','add','origin','https://example.invalid');git('remote','set-url','--push','origin','no-push://disabled-for-local-worker')
            m=manifest();brief='approved fixture brief\n';m['assignment_sha256']=hashlib.sha256(brief.encode()).hexdigest()
            mp,ap,_=c.package_paths(TASK);(work/mp).parent.mkdir(parents=True)
            (work/mp).write_text(json.dumps(m)+'\n');(work/ap).write_text(brief)
            git('add','--',mp,ap);git('commit','-qm','base');base=git('rev-parse','HEAD').strip()
            lw=work/'.local-worker';lw.mkdir()
            (work/'.git'/'info'/'exclude').write_text('.local-worker/\n')
            for name,body in [('BASE_SHA',base+'\n'),('allowed-paths.txt','\n'.join(m['scope'])+'\n'),('TASK.md',brief),('commands.json','{"commands":[]}\n')]:
                (lw/name).write_text(body)
            (kit/(TASK+'.base')).write_bytes((lw/'BASE_SHA').read_bytes())
            (kit/(TASK+'.allowed')).write_bytes((lw/'allowed-paths.txt').read_bytes())
            args=SimpleNamespace(workdir=str(work))
            s=c.supervised_setup(args)
            self.assertEqual(s['phase_manifest'],m)
            self.assertEqual(c.completion_state(s)[0],'INVALID')
            git('remote','set-url','--push','origin','https://example.invalid')
            # Keep the old sentinel in an irrelevant config comment; only the
            # effective push URL check can detect this configuration.
            with (work/'.git'/'config').open('a') as cfg: cfg.write('\n# no-push://disabled-for-local-worker\n')
            with self.assertRaisesRegex(RuntimeError,'push guard mismatch'):c.supervised_setup(args)
            git('remote','set-url','--push','origin','no-push://disabled-for-local-worker')
            def add(p,body):
                f=work/p;f.parent.mkdir(parents=True,exist_ok=True);f.write_text(body);git('add','--',p)
            add(SRC,'namespace Hasm.Infrastructure.Reporting; public class Example {}\n');add(TEST,'namespace Hasm.Infrastructure.Tests; public class ExampleTests {}\n');add(DOC,'fixture\n')
            add(E+'STATE.md','| P-REPORTING | DONE | actual fixture |\n| P-DOC | DONE | actual fixture |\n')
            add(E+'FINAL.md','fixture\n');add(E+'METRICS.md','fixture\n')
            git('commit','-qm','fixture delivery')
            self.assertIsNone(c.package_delivery_error(s))
            self.assertEqual(c.completion_state(s)[0],'COMPLETE')
            add('docs/DECISIONS.md','unauthorized fixture\n');git('commit','-qm','bad')
            self.assertIsNotNone(c.package_delivery_error(s));self.assertEqual(c.completion_state(s)[0],'INVALID')
            git('reset','--hard','HEAD^')
            good_head=git('rev-parse','HEAD').strip()
            # A protected intermediate change must fail even when final tree is identical.
            add('docs/DECISIONS.md','unauthorized fixture\n');git('commit','-qm','bad historical addition')
            git('rm','--','docs/DECISIONS.md');git('commit','-qm','remove historical addition')
            self.assertEqual(git('diff',good_head,'HEAD'),'')
            self.assertIn('historical path',c.package_delivery_error(s))
            git('reset','--hard',good_head)
            # A forbidden source declaration in a historical version must fail even
            # if corrected in a later commit.
            add(SRC,'namespace Hasm.Infrastructure.Reporting; public partial class Example {}\n')
            git('commit','-qm','bad historical content')
            add(SRC,'namespace Hasm.Infrastructure.Reporting; public class Example {}\n')
            git('commit','-qm','correct historical content')
            self.assertIn('C# history rejected',c.package_delivery_error(s))
            git('reset','--hard',good_head)
            # Ordinary permitted edits of a newly added file remain supported.
            add(SRC,'namespace Hasm.Infrastructure.Reporting; public class Example { public int Value => 1; }\n')
            git('commit','-qm','valid incremental improvement')
            self.assertIsNone(c.package_delivery_error(s))
            (lw/'allowed-paths.txt').write_text('different\n')
            with self.assertRaises(RuntimeError):c.supervised_setup(args)
            (lw/'allowed-paths.txt').write_bytes((kit/(TASK+'.allowed')).read_bytes())
            (lw/'TASK.md').write_text('changed')
            with self.assertRaises(RuntimeError):c.supervised_setup(args)

if __name__=='__main__':unittest.main()
