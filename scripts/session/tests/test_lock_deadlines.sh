#!/usr/bin/env bash
# Lock-script regression: deadlines stored at acquire, carried by every transition, restored on same-owner re-acquire
# (container restart), derived from stored acquired_at for legacy states. Uses a throw-away local bare origin only.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"; T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
git init -q --bare "$T/o.git"; git init -q "$T/w"; cd "$T/w"; git remote add origin "$T/o.git"
git -c user.name=t -c user.email=t@t commit -q --allow-empty -m i; git push -q origin HEAD:refs/heads/main
L() { bash "$here/session-lock.sh" "$@"; }
dl() { L status --session sess-aaaa1111 | tail -1 | python3 -c 'import json,sys;print(json.load(sys.stdin).get("deadlines",{}).get("drain_utc",""))'; }
fail() { echo "FAIL: $*" >&2; exit 1; }
L acquire --session sess-aaaa1111 >/dev/null
d1=$(dl); [ -n "$d1" ] || fail "no deadlines stored"
L heartbeat --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "$d1" ] || fail "heartbeat changed deadlines"
L drain --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "$d1" ] || fail "drain changed deadlines"
# seed(): rewrite the lock state with a python transform (d = state dict) as a new commit on top of the current tip
seed() { head=$(git ls-remote origin refs/heads/feature/session-coordination | cut -f1); git fetch -q origin "$head"
  git show FETCH_HEAD:LOCK.json | python3 -c "import json,sys;d=json.load(sys.stdin);$1;print(json.dumps(d))" > "$T/l.json"
  b=$(git hash-object -w "$T/l.json"); tr=$(printf '100644 blob %s\tLOCK.json\n' "$b" | git mktree)
  c=$(git -c user.name=t -c user.email=t@t commit-tree "$tr" -p "$head" -m seed); git push -q origin "$c:refs/heads/feature/session-coordination"; }
# restart: stored deadlines (a value a fresh compute can never produce) must survive a same-owner re-acquire
seed 'd["deadlines"]["drain_utc"]="2020-01-01T20:00:00Z"'
L acquire --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2020-01-01T20:00:00Z" ] || fail "restart re-acquire recomputed deadlines: $(dl)"
L block --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2020-01-01T20:00:00Z" ] || fail "block dropped deadlines"
# legacy state: derived from stored acquired_at (far past, so 'now' would give a different answer)
seed 'd.pop("deadlines",None);d["acquired_at"]="2026-12-01T20:59:41Z";d["state"]="ACTIVE"'
L heartbeat --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2026-12-02T20:00:00Z" ] || fail "legacy derivation: $(dl)"
seed 'd.pop("deadlines",None);d["acquired_at"]="2020-03-10T10:00:00Z"'
L heartbeat --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2020-03-10T20:00:00Z" ] || fail "legacy derivation must use acquired_at, not now: $(dl)"
# caller environment must not override stored deadlines
NEW_DEADLINES='{"drain_utc":"1999-01-01T00:00:00Z"}' L heartbeat --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2020-03-10T20:00:00Z" ] || fail "env NEW_DEADLINES leaked"
# malformed stored deadlines: deadlines command must fail, not print an empty phase
seed 'd["deadlines"]={"drain_utc":"garbage","stop_new_utc":"garbage"}'
if L deadlines --session sess-aaaa1111 >/dev/null 2>&1; then fail "malformed deadlines accepted"; fi
# re-acquire from HANDOVER_READY computes fresh deadlines (no restore)
seed 'd["deadlines"]={"drain_utc":"2020-01-01T20:00:00Z","stop_new_utc":"2020-01-01T19:45:00Z","timezone":"Europe/Vienna","computed_from":"x"};d["state"]="HANDOVER_READY"'
L acquire --session sess-aaaa1111 >/dev/null; [ "$(dl)" != "2020-01-01T20:00:00Z" ] || fail "HANDOVER_READY re-acquire restored stale deadlines"
# recover computes fresh deadlines
seed 'd["deadlines"]={"drain_utc":"2020-01-01T20:00:00Z","stop_new_utc":"2020-01-01T19:45:00Z","timezone":"Europe/Vienna","computed_from":"x"};d["last_activity"]="2020-01-01T00:00:00Z"'
L recover --session sess-bbbb2222 --evidence "conn=disconnected;bucket=IDLE;last_event=2020-01-01T00:00:00Z;triggers=none;children=none" >/dev/null
[ "$(L status --session sess-bbbb2222 | tail -1 | python3 -c 'import json,sys;print(json.load(sys.stdin)["deadlines"]["drain_utc"])')" != "2020-01-01T20:00:00Z" ] || fail "recover restored old deadlines"
echo "lock deadline tests passed"
