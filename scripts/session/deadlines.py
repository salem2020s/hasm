#!/usr/bin/env python3
"""Session shutdown deadlines (docs/SESSION-ROTATION.md section 3).

Absolute, timezone-aware deadlines derived ONCE from the lock acquisition instant and stored in LOCK.json.
Rule: local time (Europe/Vienna) of acquisition < 20:45 -> cutoff day is that local calendar day;
otherwise the following calendar day. stop_new = 20:45 local, drain = 21:00 local, stored as UTC instants
(plus the local rendering). Evaluation compares instants only, never the time of day; stored deadlines are
never recomputed (container restart, DST change, midnight crossing).
Usage: deadlines.py compute <acquired_at_utc_iso> | check <deadlines_json> [now_utc_iso]
"""
import datetime as dt, json, sys
from zoneinfo import ZoneInfo

TZ = "Europe/Vienna"
STOP_NEW = dt.time(20, 45)
DRAIN = dt.time(21, 0)
FMT = "%Y-%m-%dT%H:%M:%SZ"


def parse_utc(s):
    return dt.datetime.strptime(s, FMT).replace(tzinfo=dt.timezone.utc)


def compute(acquired_utc, tz=TZ):
    z = ZoneInfo(tz)
    loc = acquired_utc.astimezone(z)
    day = loc.date() if loc.time() < STOP_NEW else loc.date() + dt.timedelta(days=1)
    out = {"timezone": tz, "computed_from": acquired_utc.strftime(FMT)}
    for key, t in (("stop_new", STOP_NEW), ("drain", DRAIN)):
        l = dt.datetime.combine(day, t, tzinfo=z)  # 20:45/21:00 are never in a DST gap or fold
        out[key + "_utc"] = l.astimezone(dt.timezone.utc).strftime(FMT)
        out[key + "_local"] = l.isoformat()
    return out


def phase(deadlines, now_utc):
    """ACTIVE_ASSIGN before stop_new, STOP_NEW between, DRAIN from drain onward (instant comparison only)."""
    if now_utc >= parse_utc(deadlines["drain_utc"]):
        return "DRAIN"
    if now_utc >= parse_utc(deadlines["stop_new_utc"]):
        return "STOP_NEW"
    return "ACTIVE_ASSIGN"


if __name__ == "__main__":
    if len(sys.argv) >= 3 and sys.argv[1] == "compute":
        print(json.dumps(compute(parse_utc(sys.argv[2])), sort_keys=True))
    elif len(sys.argv) >= 3 and sys.argv[1] == "check":
        now = parse_utc(sys.argv[3]) if len(sys.argv) > 3 else dt.datetime.now(dt.timezone.utc)
        print(phase(json.loads(sys.argv[2]), now))
    else:
        sys.exit("usage: deadlines.py compute <utc> | check <json> [utc]")
