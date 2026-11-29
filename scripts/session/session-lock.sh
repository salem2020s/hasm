#!/usr/bin/env bash
# HASM development-session ownership lock (docs/SESSION-ROTATION.md).
# State lives in ONE file (LOCK.json) on ONE orphan branch (default feature/session-coordination, never merged, never a PR).
# Every transition is a new commit whose parent is the state the caller read, pushed WITHOUT force: if another session
# moved the branch in between, git rejects the push (non-fast-forward) and nothing changes. That push is the atomic
# compare-and-swap; a status-file read alone is never trusted.
# Needs: git (origin with write access), python3. Output: one line "RESULT <word> ..." plus the JSON state; exit 0 = success.
set -euo pipefail
BR="${HASM_LOCK_BRANCH:-feature/session-coordination}"
REF="refs/hasm/coord-local"
cmd="${1:-}"; shift || true
sid=""; evidence=""; handover=""; main_sha=""; note=""; hbranch=""
while [ $# -gt 0 ]; do case "$1" in
  --session) sid="${2:-}"; shift 2;; --evidence) evidence="${2:-}"; shift 2;;
  --handover-commit) handover="${2:-}"; shift 2;; --main-sha) main_sha="${2:-}"; shift 2;; --handover-branch) hbranch="${2:-}"; shift 2;; --note) note="${2:-}"; shift 2;;
  *) echo "RESULT ERROR unknown option $1" >&2; exit 2;; esac; done
need_sid() { [[ "$sid" =~ ^session_[A-Za-z0-9]+$ ]] || { echo "RESULT ERROR --session session_<id> required" >&2; exit 2; }; }
now() { date -u +%Y-%m-%dT%H:%M:%SZ; }
fetch() { git update-ref -d "$REF" 2>/dev/null || true; git fetch -q origin "+refs/heads/$BR:$REF" 2>/dev/null || true; git rev-parse -q --verify "$REF" 2>/dev/null || true; }
read_state() { local head="$1"; [ -n "$head" ] && git show "$head:LOCK.json" || echo '{"state":"NONE","seq":0}'; }
field() { python3 -c 'import json,sys;print(json.load(sys.stdin).get(sys.argv[1],""))' "$1"; }
push_state() {  # $1 = new json, $2 = parent head (may be empty for the very first state)
  local blob tree commit
  blob=$(printf '%s\n' "$1" | git hash-object -w --stdin)
  tree=$(printf '100644 blob %s\tLOCK.json\n' "$blob" | git mktree)
  if [ -n "$2" ]; then commit=$(git -c user.name=hasm-session -c user.email=session@hasm.invalid commit-tree "$tree" -p "$2" -m "session-lock: $(printf '%s' "$1" | field state) $(printf '%s' "$1" | field owner)")
  else commit=$(git -c user.name=hasm-session -c user.email=session@hasm.invalid commit-tree "$tree" -m "session-lock: initial $(printf '%s' "$1" | field state)"); fi
  if git push -q origin "$commit:refs/heads/$BR" 2>/dev/null; then return 0; fi
  return 1
}
mk() {  # mk <state> <seq> <owner> <handover_commit> <main_sha> <verified> <acquired_at> <note>
  python3 - "$@" <<'PY'
import json,sys,datetime
s,seq,owner,hc,ms,ver,acq,note=sys.argv[1:9]
now=datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
print(json.dumps({"state":s,"seq":int(seq),"owner":owner,"acquired_at":acq or now,"last_activity":now,
 "handover":{"commit":hc,"main_sha":ms,"verified_remote":ver=="true"},"note":note},sort_keys=True))
PY
}
head=$(fetch); st=$(read_state "$head"); state=$(printf '%s' "$st" | field state); owner=$(printf '%s' "$st" | field owner); seq=$(printf '%s' "$st" | field seq); acq=$(printf '%s' "$st" | field acquired_at)
out() { echo "RESULT $1 ${2:-}"; printf '%s\n' "${3:-$st}"; }
case "$cmd" in
  status) out STATUS "state=$state owner=${owner:--}";;
  acquire)  # only from NONE or HANDOVER_READY (or resume by the same owner). ACTIVE/DRAINING of another session is never taken over, even when stale.
    need_sid
    if [ "$state" = "NONE" ] || [ "$state" = "HANDOVER_READY" ] || { [ "$owner" = "$sid" ] && { [ "$state" = "ACTIVE" ] || [ "$state" = "DRAINING" ]; }; }; then
      new=$(mk ACTIVE $((seq+1)) "$sid" "" "" false "" "acquired from $state")
      if push_state "$new" "$head"; then out ACQUIRED "owner=$sid seq=$((seq+1))" "$new"; else out LOST_RACE "another session changed the lock; do not start work"; exit 3; fi
    elif [ "$state" = "BLOCKED" ]; then out BLOCKED "lock is BLOCKED (owner decision or recovery needed); do not start work"; exit 4
    else out WAIT "previous session $owner is $state; do not start implementation or subagents"; exit 5; fi;;
  heartbeat|verify-owner)  # ownership check that every session must pass before each substantial step / merge / push; heartbeat also refreshes last_activity
    need_sid
    if [ "$owner" = "$sid" ] && [ "$state" = "ACTIVE" ]; then
      if [ "$cmd" = "heartbeat" ]; then new=$(mk ACTIVE "$seq" "$sid" "" "" false "$acq" "${note:-heartbeat}"); push_state "$new" "$head" && out OWNER "heartbeat ok" "$new" || { out LOST_RACE "lock moved; re-run verify-owner"; exit 3; }
      else out OWNER "ok"; fi
    else out NOT_OWNER "state=$state owner=${owner:--}: STOP all implementation, merges and pushes now"; exit 6; fi;;
  drain)    # owner announces shutdown: no new substantial tasks; work in flight may finish
    need_sid; [ "$owner" = "$sid" ] && { [ "$state" = "ACTIVE" ] || [ "$state" = "DRAINING" ]; } || { out NOT_OWNER "cannot drain"; exit 6; }
    new=$(mk DRAINING "$seq" "$sid" "" "" false "$acq" "${note:-draining}"); push_state "$new" "$head" && out DRAINING "" "$new" || { out LOST_RACE ""; exit 3; };;
  ready)    # owner marks handover complete; refuses unless the handover commit is verified to exist on origin
    need_sid; [ "$owner" = "$sid" ] && [ "$state" = "DRAINING" ] || { out NOT_OWNER "ready requires owner in DRAINING"; exit 6; }
    [[ "$handover" =~ ^[0-9a-f]{40}$ && "$main_sha" =~ ^[0-9a-f]{40}$ ]] || { echo "RESULT ERROR --handover-commit and --main-sha must be 40-hex" >&2; exit 2; }
    git fetch -q origin main 2>/dev/null || true
    where="origin/main"
    if ! git merge-base --is-ancestor "$handover" origin/main 2>/dev/null; then
      # not merged yet: accept only if the commit is the tip of a pushed handover branch (the next session merges it through its own PR)
      [[ "$hbranch" =~ ^(docs|feature)/[A-Za-z0-9._/-]+$ ]] && [ "$(git ls-remote origin "refs/heads/$hbranch" | cut -f1)" = "$handover" ] || { out REFUSED "handover commit $handover is neither on origin/main nor the tip of a pushed --handover-branch"; exit 7; }
      where="branch $hbranch"
    fi
    new=$(mk HANDOVER_READY "$seq" "$sid" "$handover" "$main_sha" true "$acq" "${note:-handover verified on $where}"); push_state "$new" "$head" && out HANDOVER_READY "" "$new" || { out LOST_RACE ""; exit 3; };;
  block)    # any session may record a blocker (e.g. recovery impossible); only an explicit owner-confirmed recover clears it
    need_sid; new=$(mk BLOCKED $((seq+1)) "${owner:-$sid}" "" "" false "$acq" "${note:-blocked by $sid}"); push_state "$new" "$head" && out BLOCKED "" "$new" || { out LOST_RACE ""; exit 3; };;
  recover)  # evidence-based takeover of ACTIVE/DRAINING/BLOCKED, only when the caller documents that the previous session is verified stopped; never automatic
    need_sid; [ -n "$evidence" ] || { echo "RESULT ERROR --evidence required (how the previous session $owner was verified stopped)" >&2; exit 2; }
    new=$(mk ACTIVE $((seq+1)) "$sid" "" "" false "" "RECOVERY from $state of $owner; evidence: $evidence"); push_state "$new" "$head" && out RECOVERED "owner=$sid seq=$((seq+1))" "$new" || { out LOST_RACE ""; exit 3; };;
  *) echo "usage: session-lock.sh status|acquire|heartbeat|verify-owner|drain|ready|block|recover --session session_<id> [--handover-commit SHA --main-sha SHA [--handover-branch docs/NAME]] [--evidence TEXT] [--note TEXT]" >&2; exit 2;;
esac
