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
sleep 1; L acquire --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "$d1" ] || fail "restart re-acquire recomputed deadlines"
L deadlines --session sess-aaaa1111 | head -1 | grep -q 'phase=' || fail "deadlines command"
# legacy state without deadlines (hand-written, acquired 2026-12-01T20:59:41Z): derived from acquired_at, not now
head=$(git ls-remote origin refs/heads/feature/session-coordination | cut -f1); git fetch -q origin "$head"
git show FETCH_HEAD:LOCK.json | python3 -c 'import json,sys;d=json.load(sys.stdin);d.pop("deadlines",None);d["acquired_at"]="2026-12-01T20:59:41Z";print(json.dumps(d))' > "$T/l.json"
b=$(git hash-object -w "$T/l.json"); tr=$(printf '100644 blob %s\tLOCK.json\n' "$b" | git mktree)
c=$(git -c user.name=t -c user.email=t@t commit-tree "$tr" -p "$head" -m legacy); git push -q origin "$c:refs/heads/feature/session-coordination"
L heartbeat --session sess-aaaa1111 >/dev/null; [ "$(dl)" = "2026-12-02T20:00:00Z" ] || fail "legacy derivation: $(dl)"
echo "lock deadline tests passed"
