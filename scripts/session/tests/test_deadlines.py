import datetime as dt, json, os, subprocess, sys, unittest
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import deadlines as D

U = lambda s: D.parse_utc(s)


def c(utc):
    return D.compute(U(utc))


class T(unittest.TestCase):
    def test_normal_evening_start_winter(self):  # 19:00 Vienna (18:00Z) -> same day
        r = c("2026-12-01T18:00:00Z")
        self.assertEqual(r["stop_new_utc"], "2026-12-01T19:45:00Z")
        self.assertEqual(r["drain_utc"], "2026-12-01T20:00:00Z")

    def test_delayed_start_next_day(self):  # 21:59 Vienna on Dec 1 -> Dec 2
        r = c("2026-12-01T20:59:41Z")
        self.assertEqual(r["stop_new_local"], "2026-12-02T20:45:00+01:00")
        self.assertEqual(r["drain_local"], "2026-12-02T21:00:00+01:00")

    def test_exact_boundary(self):
        self.assertTrue(c("2026-12-01T19:44:59Z")["drain_local"].startswith("2026-12-01"))
        self.assertTrue(c("2026-12-01T19:45:00Z")["drain_local"].startswith("2026-12-02"))

    def test_midnight_transition(self):  # 23:30 Vienna Dec 1 and 00:30 Dec 2
        self.assertTrue(c("2026-12-01T22:30:00Z")["drain_local"].startswith("2026-12-02"))
        self.assertTrue(c("2026-12-01T23:30:00Z")["drain_local"].startswith("2026-12-02"))  # 00:30 Dec 2 -> same day Dec 2

    def test_dst_spring_forward_evening(self):  # 2027-03-28 clocks +1h at 02:00 local
        r = c("2027-03-27T21:00:00Z")  # 22:00 CET Mar 27 -> cutoff Mar 28, CEST
        self.assertEqual(r["drain_local"], "2027-03-28T21:00:00+02:00")
        self.assertEqual(r["drain_utc"], "2027-03-28T19:00:00Z")

    def test_dst_fall_back_evening(self):  # 2026-10-25 clocks -1h at 03:00 local
        r = c("2026-10-24T20:30:00Z")  # 22:30 CEST Oct 24 -> Oct 25 CET
        self.assertEqual(r["stop_new_local"], "2026-10-25T20:45:00+01:00")
        self.assertEqual(r["drain_utc"], "2026-10-25T20:00:00Z")

    def test_session_spanning_dst_change_uses_absolute_instants(self):
        # acquired Sat 20:50 before the spring change; cutoff is Sunday (CEST): 24h5m wall clock, 23h5m elapsed
        r = c("2027-03-27T19:50:00Z")
        self.assertEqual(r["drain_utc"], "2027-03-28T19:00:00Z")

    def test_phase_is_instant_comparison(self):
        r = c("2026-12-01T20:59:41Z")
        P = lambda s: D.phase(r, U(s))
        self.assertEqual(P("2026-12-01T21:30:00Z"), "ACTIVE_ASSIGN")  # same clock time as drain? no: before Dec 2
        self.assertEqual(P("2026-12-02T08:00:00Z"), "ACTIVE_ASSIGN")
        self.assertEqual(P("2026-12-02T19:45:00Z"), "STOP_NEW")
        self.assertEqual(P("2026-12-02T19:59:59Z"), "STOP_NEW")
        self.assertEqual(P("2026-12-02T20:00:00Z"), "DRAIN")

    def test_stored_deadlines_not_recomputed_after_restart(self):
        r = c("2026-12-01T20:59:41Z")
        restored = json.loads(json.dumps(r))  # what a restarted container reads back from LOCK.json
        self.assertEqual(restored, r)
        # a recompute at a later instant (restart after 20:45 on the cutoff day) would move the deadline by a day: stored must win
        self.assertNotEqual(c("2026-12-02T19:50:00Z")["drain_utc"], r["drain_utc"])
        self.assertEqual(D.phase(restored, U("2026-12-02T10:00:00Z")), "ACTIVE_ASSIGN")


class CLI(unittest.TestCase):
    def test_cli(self):
        p = os.path.join(os.path.dirname(__file__), "..", "deadlines.py")
        out = json.loads(subprocess.check_output([sys.executable, p, "compute", "2026-12-01T20:59:41Z"]))
        self.assertEqual(out["drain_utc"], "2026-12-02T20:00:00Z")
        ph = subprocess.check_output([sys.executable, p, "check", json.dumps(out), "2026-12-02T20:00:00Z"]).decode().strip()
        self.assertEqual(ph, "DRAIN")


if __name__ == "__main__":
    unittest.main()
