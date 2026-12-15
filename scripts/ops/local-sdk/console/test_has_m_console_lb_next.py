"""Offline regression tests for LB-NEXT admission and completion protocol.
Run with the installed Python before model/API startup. No network or database.
"""
import copy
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

if __name__=="__main__": unittest.main(verbosity=2)
