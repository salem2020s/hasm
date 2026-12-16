"""Offline regression tests for LB-NEXT admission and completion protocol.
Run with the installed Python before model/API startup. No network or database.
"""
import copy
import hashlib
import json
import subprocess
from types import SimpleNamespace
from unittest.mock import patch
import unittest
from pathlib import Path
import tempfile
import hasm_console_lb_next as m

SRC="src/backend/Hasm.Infrastructure/Recurring/RecurringTemplateStore.cs"
TEST="tests/unit/Hasm.Infrastructure.Tests/RecurringTemplateTests.cs"
RPT="src/backend/Hasm.Infrastructure/Reporting/Designer/SqlReportDesignStore.cs"
RPT_TEST="tests/unit/Hasm.Infrastructure.Tests/ReportDesignerPersistenceTests.cs"
EV="docs/evidence/lb-next/**"
QA="tests/integration/Hasm.Database.IntegrationTests/Invariants/FinancialEffectInvariantTests.cs"
def valid():
    v = dict(version=1,task="lb-next",status="APPROVED_FOR_LAUNCH",assignment_sha256="a"*64,
        scope=[SRC,TEST,RPT,RPT_TEST,QA,EV],edit_existing=[],capabilities=[],lead_reservation_record="test fixture only",
        phases=[dict(id="P-REC",title="recurring",paths=[SRC,TEST],requirements=["fixture"],acceptance=["test"],admission_evidence=["fixture"]),
                dict(id="P-RPT",title="designer",paths=[RPT,RPT_TEST],requirements=["fixture"],acceptance=["test"],admission_evidence=["fixture"]),
                dict(id="P-QA",title="invariants",paths=[QA],requirements=["fixture"],acceptance=["test"],admission_evidence=["fixture"])])
    for id,module in (("P-RES","Inventory/Reservations"),("P-FXS","Ledger/FxRates"),("P-PUR","Purchasing"),("P-SAL","Sales")):
        src="src/backend/Hasm.Infrastructure/"+module+"/Fixture.cs"
        test="tests/unit/Hasm.Infrastructure.Tests/"+id[2:]+"FixtureTests.cs"
        v["scope"] += [src,test]
        v["phases"].append(dict(id=id,title=module,paths=[src,test],requirements=["fixture"],acceptance=["test"],admission_evidence=["fixture"]))
    return v

class Admission(unittest.TestCase):
    def test_valid(self): self.assertIsNone(m.manifest_error(valid()))
    def test_proposal_refused(self):
        v=valid(); v["status"]="PROPOSAL_NOT_ADMITTED"; self.assertIsNotNone(m.manifest_error(v))
    def test_frontend_capability_refused(self):
        v=valid(); v["capabilities"]=["real-backend-e2e"]; self.assertIsNotNone(m.manifest_error(v))
    def test_qa_only_refused(self):
        v=valid(); v["phases"]=[p for p in v["phases"] if p["id"]=="P-QA"]; v["scope"]=[QA,EV]; self.assertIsNotNone(m.manifest_error(v))
    def test_single_phase_refused(self):
        v=valid(); v["phases"]=v["phases"][:1]; v["scope"]=[SRC,TEST,EV]; self.assertIsNotNone(m.manifest_error(v))
    def test_any_missing_phase_refused(self):
        for phase in valid()['phases']:
            with self.subTest(id=phase['id']):
                v=valid(); v['phases']=[p for p in v['phases'] if p['id']!=phase['id']]; v['scope']=[p for p in v['scope'] if p not in phase['paths']]
                self.assertIn('full LB-NEXT package required',m.manifest_error(v))
    def test_phase_module_mismatch_refused(self):
        v=valid(); v["phases"][0]["paths"][0]=RPT; v["phases"][1]["paths"][0]=SRC; self.assertIsNotNone(m.manifest_error(v))
    def test_protected_and_glob_paths_refused(self):
        for p in (".github/workflows/backend.yml","src/backend/Hasm.Infrastructure/Recurring/**","src/backend/Hasm.Infrastructure/Recurring/Program.cs","src/backend/Hasm.Infrastructure/Recurring/AnySetup.cs","src/backend/Hasm.Infrastructure/Recurring/../Bad.cs","src/backend/Hasm.Infrastructure/Recurring/Migrations/A.cs"):
            with self.subTest(path=p):
                v=valid(); v["scope"][0]=p; v["phases"][0]["paths"][0]=p; self.assertIsNotNone(m.manifest_error(v))
    def test_overlap_refused(self):
        v=valid(); v["phases"][1]["paths"].append(TEST); self.assertIsNotNone(m.manifest_error(v))
    def test_extra_scope_refused(self):
        v=valid(); v["scope"].append("src/backend/Hasm.Infrastructure/Recurring/Unassigned.cs"); self.assertIsNotNone(m.manifest_error(v))
    def test_qa_existing_refused(self):
        v=valid(); v["edit_existing"]=[QA]; self.assertIsNotNone(m.manifest_error(v))
    def test_missing_evidence_refused(self):
        v=valid(); v["phases"][0]["admission_evidence"]=[]; self.assertIsNotNone(m.manifest_error(v))
    def test_existing_edit_requires_exact_name(self):
        v=valid(); s={"task":"lb-next","phase_manifest":v,"base_paths":{SRC},"allowed":v["scope"]}
        self.assertFalse(m.allowed_write(s,SRC)); self.assertTrue(m.allowed_write(s,TEST))
        v["edit_existing"]=[SRC]; self.assertTrue(m.allowed_write(s,SRC))
        self.assertFalse(m.allowed_write(s,"src/backend/Hasm.Infrastructure/Recurring/Unassigned.cs"))
    def test_dotnet_pg_only_fixed_wrapper(self):
        with tempfile.TemporaryDirectory() as d:
            s={"task":"lb-next","cwd":d}
            self.assertIsNone(m._dotnet_rule(s,["dotnet","test","tests/unit/Hasm.Infrastructure.Tests","--no-restore"]))
            self.assertIsNotNone(m._dotnet_rule(s,["dotnet","test","tests/integration/Hasm.Database.IntegrationTests","--no-restore"]))
            self.assertIsNotNone(m._dotnet_rule(s,["dotnet","test","src/backend/Hasm.slnx","--no-restore"]))

class Ledger(unittest.TestCase):
    def check(self,state,needs="",final="real evidence",metrics="test counts"):
        return m.phase_state_decision(["P-REC","P-QA"],state,needs,final,metrics)
    def test_completed(self):
        self.assertEqual(self.check("| P-REC | DONE | commit and tests |\n| P-QA | DELIVERED-VALIDATED | commit and tests |")[0],"COMPLETE")
    def test_named_dependency(self):
        self.assertEqual(self.check("| P-REC | BLOCKED-PARTIAL | N-1; commit and tests |\n| P-QA | DONE | tests |","| N-1 | Cloud wiring | REQUEST-1.md | Cloud | integrate |")[0],"WAITING")
    def test_previous_regression_prose_only(self):
        state="| P-REC | BLOCKED-PARTIAL | Cloud wiring REQUEST-001 |\n| P-QA | DONE | tests |"
        status,reason=self.check(state,"Cloud wiring REQUEST-001")
        self.assertEqual(status,"INVALID"); self.assertIn("N-1",reason); self.assertIn("NEEDS.md",reason)
    def test_missing_phase_refused(self):
        self.assertEqual(self.check("| P-REC | DONE | commit |")[0],"INVALID")
    def test_no_final_refused(self):
        self.assertEqual(self.check("| P-REC | DONE | commit |\n| P-QA | DONE | tests |",final="")[0],"INVALID")
    def test_real_work_remaining_refused(self):
        self.assertEqual(self.check("| P-REC | BLOCKED | N-1 |\n| P-QA | IN-PROGRESS | tests |","| N-1 | Cloud | evidence | Cloud | next |")[0],"INVALID")


def valid_m3(brief='fixture assignment\n'):
    phases=[dict(id=i,title=i,paths=list(paths),requirements=['fixture'],acceptance=['test'],admission_evidence=['fixture']) for i,paths in m.M3_PHASE_PATHS.items()]
    return dict(version=1,task=m.M3_TASK,status='APPROVED_FOR_LAUNCH',
                assignment_sha256=hashlib.sha256(brief.encode()).hexdigest(),
                scope=[m.M3_EVIDENCE+'**']+[p for phase in phases for p in phase['paths']],
                edit_existing=[],capabilities=[],lead_reservation_record='fixture only',phases=phases)


class Master03Admission(unittest.TestCase):
    def test_exact_profile_and_previous_task(self):
        v=valid_m3()
        self.assertEqual(len(v['scope']),18)
        self.assertIsNone(m.m3_manifest_error(v))
        self.assertIsNone(m.manifest_error(valid()))
        self.assertIsNotNone(m.manifest_error(v))
        self.assertIsNotNone(m.m3_manifest_error(valid()))
        self.assertTrue(all(m.m3_path_ok(p) for p in m.M3_PATHS))

    def test_no_scope_expansion_or_phase_substitution(self):
        for p in ('src/backend/Hasm.Infrastructure/Reporting/Other.cs',
                  'src/backend/Hasm.Infrastructure/Reporting/PermissionCatalogExtra.cs',
                  'src/backend/Hasm.Infrastructure/PrintTemplates/DependencyInjection.cs',
                  'src/backend/Hasm.Infrastructure/Alerts/AssemblyInfo.cs',
                  'src/backend/Hasm.Infrastructure/Inbox/M3.cs',
                  'docs/runbooks/linux/M3.md',
                  '.github/workflows/backend.yml'):
            v=valid_m3();v['scope'][1]=p;v['phases'][0]['paths'][0]=p
            self.assertIsNotNone(m.m3_manifest_error(v),p)
        v=valid_m3();v['phases'][0]['paths'][0],v['phases'][1]['paths'][0]=v['phases'][1]['paths'][0],v['phases'][0]['paths'][0]
        self.assertIn('wrong exact phase paths',m.m3_manifest_error(v))
        for phase in valid_m3()['phases']:
            v=valid_m3();v['scope']=[p for p in v['scope'] if p not in phase['paths']];v['phases']=[p for p in v['phases'] if p['id']!=phase['id']]
            self.assertIsNotNone(m.m3_manifest_error(v))

    def test_authority_and_capability(self):
        for change in ({'status':'PREPARED_NOT_ADMITTED'},{'task':'lb-master-04-full'},{'version':True},
                       {'assignment_sha256':''},{'lead_reservation_record':''},{'capabilities':['real-backend-e2e']},
                       {'edit_existing':[next(iter(m.M3_PATHS))]},{'extra':True}):
            v=valid_m3();v.update(change)
            self.assertIsNotNone(m.m3_manifest_error(v),change)

    def test_existing_paths_and_ancestors(self):
        p=next(iter(m.M3_PATHS))
        self.assertIsNone(m.m3_base_error({'README.md'}))
        for paths in ({p.upper()},{p+'/Nested.cs'},{'/'.join(p.split('/')[:-1])},
                      {m.M3_EVIDENCE+'PLAN.md'},{m.M3_EVIDENCE.rstrip('/').upper()},{'docs/evidence'}):
            self.assertIsNotNone(m.m3_base_error(paths),paths)
        v=valid_m3()
        nested=p+'/Nested.cs';v['scope'].append(nested);v['phases'][0]['paths'].append(nested)
        self.assertIsNotNone(m.m3_manifest_error(v)) # even when fully allocated

    def test_new_only_write_and_evidence(self):
        v=valid_m3();p=v['phases'][0]['paths'][0]
        s={'task':m.M3_TASK,'allowed':v['scope'],'base_paths':set()}
        self.assertTrue(m.allowed_write(s,p))
        self.assertTrue(m.allowed_write(s,m.M3_EVIDENCE+'PLAN.md'))
        for bad in (p.upper(),m.M3_EVIDENCE+'COM0.md',m.M3_EVIDENCE+'LPT0.txt',
                    m.M3_EVIDENCE+'CON.txt',m.M3_EVIDENCE+'AGENTS.md',
                    m.M3_EVIDENCE+'secret.cs',m.M3_EVIDENCE+'bad./PLAN.md',
                    m.M3_EVIDENCE+'../outside.md',m.M3_EVIDENCE+'PLAN.md\n',
                    m.NEXT_EVIDENCE+'PLAN.md','.github/workflows/backend.yml'):
            self.assertFalse(m.allowed_write(s,bad),bad)
        s['base_paths']={p.upper()}
        self.assertFalse(m.allowed_write(s,p))

    def test_content_tripwires(self):
        p=m.M3_PHASE_PATHS['P-B-1'][0]
        self.assertIsNone(m.m3_content_error(p,'namespace Hasm.Infrastructure.Reporting; public sealed class Report {}'))
        self.assertIsNone(m.m3_content_error(m.M3_PHASE_PATHS['P-B-1'][-1],'namespace Hasm.Infrastructure.Tests.ReportData; public class ReportTests {}'))
        for source in ('namespace Hasm.Infrastructure.Access; public sealed partial class PermissionCatalog {}',
                       'namespace Hasm.Infrastructure.Reporting; public partial class Existing {}',
                       'namespace Hasm.Infrastructure.Reporting; [ModuleInitializer] public static void Init() {}',
                       'namespace Hasm.Infrastructure.Reporting; [assembly: SomeAttribute]',
                       'namespace Hasm.Infrastructure.Reporting; [ module : SomeAttribute]',
                       'namespace Hasm.Infrastructure.Reporting; public class X { /* \\u0061 */ }',
                       'namespace Hasm.Infrastructure.Reporting; namespace Hasm.Infrastructure.Access { public class X {} }',
                       'public class X {}'):
            self.assertIsNotNone(m.m3_content_error(p,source),source)

    def test_pg_wrapper_and_no_frontend_capability(self):
        with tempfile.TemporaryDirectory() as d:
            s={'task':m.M3_TASK,'cwd':d}
            self.assertIsNone(m._dotnet_rule(s,['dotnet','test','tests/unit/Hasm.Infrastructure.Tests','--no-restore']))
            self.assertIsNotNone(m._dotnet_rule(s,['dotnet','test','tests/integration/Hasm.Database.IntegrationTests','--no-restore']))
            self.assertIsNone(m._cmd_rule(s,['bash',m.PG_WRAPPER,'--class','ReportDiscoveryPgTests','--expect','ReportDiscoveryPgTests=1']))
            self.assertIsNotNone(m._cmd_rule(s,['bash',m.PG_WRAPPER,'--class','ReportDiscoveryPgTests','--connection','example']))
            self.assertIsNotNone(m._cmd_rule(s,['bash',m.PG_WRAPPER,'--class','ReportDiscoveryPgTests','--workers','4']))
            self.assertIsNotNone(m._cmd_rule(s,['npm','test']))
            self.assertIsNotNone(m._cmd_rule(s,['npx','playwright','test']))

    def test_recovery_and_state_namespace(self):
        self.assertIn(m.M3_EVIDENCE+'STATE.md',m.M3_RECOVER_PROMPT)
        self.assertNotIn(m.NEXT_EVIDENCE+'STATE.md',m.M3_RECOVER_PROMPT)
        self.assertTrue(m.is_auto_prompt(m.M3_RECOVER_PROMPT))
        pending=[m.M3_RECOVER_PROMPT];m.enqueue_owner(pending,'owner message')
        self.assertEqual(pending[0],'owner message')
        v=valid_m3();s={'task':m.M3_TASK,'allowed':v['scope'],'phase_manifest':v,'brief':'fixture'}
        self.assertIn(m.M3_EVIDENCE,m.supervised_prompt_text(s))
        self.assertNotIn(m.NEXT_EVIDENCE,m.supervised_prompt_text(s))
        state='\n'.join('| '+i+' | DONE | evidence |' for i in m.M3_PHASE_PATHS)
        self.assertEqual(m.phase_state_decision(list(m.M3_PHASE_PATHS),state,'','final','metrics')[0],'COMPLETE')
        self.assertEqual(m.phase_state_decision(list(m.NEXT_IDS),state,'','final','metrics')[0],'INVALID')


def m3_git_fixture(tmp, duplicate=False, extra_pin=False):
    root=Path(tmp);work=root/m.M3_TASK;work.mkdir()
    def git(*args):
        p=subprocess.run(['git','-C',str(work),*args],check=True,capture_output=True,text=True)
        return p.stdout
    def add(path,content):
        p=work/path;p.parent.mkdir(parents=True,exist_ok=True)
        p.write_text(content,encoding='utf-8')
        git('add','--',path)
    git('init','-q')
    git('config','user.name',m.IDENTITY[0]);git('config','user.email',m.IDENTITY[1]);git('config','commit.gpgsign','false')
    add('README.md','source fixture\n')
    add('.gitignore','.local-worker/\n')
    git('commit','-qm','reviewed fixture base')
    source=git('rev-parse','HEAD').strip()
    brief='fixture assignment\n';v=valid_m3(brief)
    raw=json.dumps(v)
    if duplicate: raw='{"version":99,'+raw[1:]
    add(m.M3_MANIFEST,raw+'\n');add(m.M3_ASSIGNMENT,brief)
    if extra_pin: add('UNAUTHORIZED.md','not part of pin\n')
    git('commit','-qm','pin fixture')
    base=git('rev-parse','HEAD').strip()
    git('checkout','-qb','local/'+m.M3_TASK)
    git('remote','add','origin','https://example.invalid/repo')
    git('remote','set-url','--push','origin','no-push://disabled-for-local-worker')
    lw=work/'.local-worker';lw.mkdir()
    kt=root/'kit'/'tasks';kt.mkdir(parents=True)
    (lw/'BASE_SHA').write_text(base+'\n',encoding='utf-8')
    (kt/(m.M3_TASK+'.base')).write_bytes((lw/'BASE_SHA').read_bytes())
    (lw/'allowed-paths.txt').write_text('\n'.join(v['scope'])+'\n',encoding='utf-8')
    (kt/(m.M3_TASK+'.allowed')).write_bytes((lw/'allowed-paths.txt').read_bytes())
    (lw/'TASK.md').write_text(brief,encoding='utf-8')
    (lw/'commands.json').write_text('{"commands":[]}\n',encoding='utf-8')
    return work,source,base,v,git,add,lw,kt


class Master03RealGit(unittest.TestCase):
    def test_duplicate_key_at_real_loader(self):
        with tempfile.TemporaryDirectory() as d:
            work,source,*_=m3_git_fixture(d,duplicate=True)
            with patch.object(m,'M3_SOURCE_BASE',source):
                with self.assertRaisesRegex(RuntimeError,'invalid admission JSON'):
                    m.supervised_setup(SimpleNamespace(workdir=str(work)))

    def test_pin_cannot_carry_extra_files(self):
        with tempfile.TemporaryDirectory() as d:
            work,source,*_=m3_git_fixture(d,extra_pin=True)
            with patch.object(m,'M3_SOURCE_BASE',source):
                with self.assertRaisesRegex(RuntimeError,'pin may add only admission and assignment'):
                    m.supervised_setup(SimpleNamespace(workdir=str(work)))

    def test_setup_push_guard_and_history(self):
        with tempfile.TemporaryDirectory() as d:
            work,source,base,v,git,add,lw,kt=m3_git_fixture(d)
            args=SimpleNamespace(workdir=str(work))
            with patch.object(m,'M3_SOURCE_BASE',source):
                s=m.supervised_setup(args)
                self.assertEqual(s['phase_manifest'],v)
                self.assertEqual(m.completion_state(s)[0],'INVALID')
                # A misleading config comment must not satisfy the effective push guard.
                git('remote','set-url','--push','origin','https://example.invalid/push')
                with (work/'.git'/'config').open('a') as f:f.write('\n# no-push://disabled-for-local-worker\n')
                with self.assertRaisesRegex(RuntimeError,'push guard mismatch'):m.supervised_setup(args)
                git('remote','set-url','--push','origin','no-push://disabled-for-local-worker')
                src=m.M3_PHASE_PATHS['P-B-1'][0]
                add(src,'namespace Hasm.Infrastructure.Reporting; public class Fixture {}\n')
                add(m.M3_EVIDENCE+'STATE.md','\n'.join('| '+i+' | DONE | fixture |' for i in m.M3_PHASE_PATHS)+'\n')
                add(m.M3_EVIDENCE+'FINAL.md','fixture final\n')
                add(m.M3_EVIDENCE+'METRICS.md','fixture metrics\n')
                git('commit','-qm','valid fixture')
                self.assertIsNone(m.m3_delivery_error(s))
                self.assertEqual(m.completion_state(s)[0],'COMPLETE')
                good=git('rev-parse','HEAD').strip()
                add('CLAUDE.md','unauthorized intermediate\n');git('commit','-qm','forbidden history')
                git('rm','--','CLAUDE.md');git('commit','-qm','revert forbidden history')
                self.assertEqual(git('diff',good,'HEAD'),'')
                self.assertIn('historical path',m.m3_delivery_error(s))
                git('reset','--hard',good)
                add(src,'namespace Hasm.Infrastructure.Reporting; public partial class Fixture {}\n');git('commit','-qm','bad declaration')
                add(src,'namespace Hasm.Infrastructure.Reporting; public class Fixture {}\n');git('commit','-qm','revert bad declaration')
                self.assertIn('C# history rejected',m.m3_delivery_error(s))
                git('reset','--hard',good)
                add(src,'namespace Hasm.Infrastructure.Reporting; public class Fixture { public int Value => 1; }\n')
                git('commit','-qm','valid incremental change')
                self.assertIsNone(m.m3_delivery_error(s))
                # Both scope copies are changed identically: the live context pin
                # (not merely the kit/workdir comparison) must catch the change.
                (lw/'allowed-paths.txt').write_text('different\n',encoding='utf-8')
                (kt/(m.M3_TASK+'.allowed')).write_bytes((lw/'allowed-paths.txt').read_bytes())
                self.assertEqual(m.m3_delivery_error(s),'owner scope changed')
                self.assertEqual(m.completion_state(s)[0],'INVALID')

if __name__=="__main__": unittest.main(verbosity=2)
