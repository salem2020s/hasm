#!/usr/bin/env bash
# HASM development-session ownership lock (docs/SESSION-ROTATION.md).
# State lives in ONE file (LOCK.json) on ONE orphan branch (default feature/session-coordination, never merged, never a PR).
# Every transition is a new commit whose parent is the state the caller read, pushed WITHOUT force: if another session
# moved the branch in between, git rejects the push (non-fast-forward) and nothing changes. That push is the atomic
# compare-and-swap; a status-file read alone is never trusted.
# Needs: git (origin with write access), python3. Output: one line "RESULT <word> ..." plus the JSON state; exit 0 = success.
set -euo pipefail
unset NEW_DEADLINES PREV_JSON   # never trust these from the caller environment
BR="${HASM_LOCK_BRANCH:-feature/session-coordination}"
REF="refs/hasm/coord-local"
cmd="${1:-}"; shift || true
sid=""; evidence=""; handover=""; main_sha=""; note=""; hbranch=""; attest=""; forwhat="assign"
while [ $# -gt 0 ]; do case "$1" in
  --session) sid="${2:-}"; shift 2;; --evidence) evidence="${2:-}"; shift 2;;
  --handover-commit) handover="${2:-}"; shift 2;; --main-sha) main_sha="${2:-}"; shift 2;; --handover-branch) hbranch="${2:-}"; shift 2;; --attest) attest="${2:-}"; shift 2;; --for) forwhat="${2:-}"; shift 2;; --note) note="${2:-}"; shift 2;;
  *) echo "RESULT ERROR unknown option $1" >&2; exit 2;; esac; done
need_sid() { [[ "$sid" =~ ^[A-Za-z0-9][A-Za-z0-9_-]{7,63}$ ]] || { echo "RESULT ERROR --session <unique session id, 8-64 chars [A-Za-z0-9_-]> required (session_... from get_session, or the session uuid when get_session does not exist)" >&2; exit 2; }; }
now() { date -u +%Y-%m-%dT%H:%M:%SZ; }
fetch() {  # prints the branch head ("" when the branch does not exist); a NETWORK/GIT error is fatal (exit 9), never read as "no branch"
  local ls; git update-ref -d "$REF" 2>/dev/null || true
  ls=$(git ls-remote --heads origin "refs/heads/$BR") || { echo "RESULT ERROR cannot read origin (network/credentials); lock state unknown, do not start work" >&2; exit 9; }
  [ -z "$ls" ] && return 0
  git fetch -q origin "+refs/heads/$BR:$REF" 2>/dev/null || { echo "RESULT ERROR fetch of the lock branch failed; lock state unknown, do not start work" >&2; exit 9; }
  git rev-parse -q --verify "$REF"
}
read_state() { local head="$1"; if [ -z "$head" ]; then echo '{"state":"NONE","seq":0}'; else git show "$head:LOCK.json" 2>/dev/null || { echo "RESULT ERROR lock branch tip has no LOCK.json (tampered?); BLOCK and report" >&2; exit 9; }; fi; }
field() { python3 -c 'import json,sys;v=json.load(sys.stdin).get(sys.argv[1],"");print(json.dumps(v,sort_keys=True) if isinstance(v,(dict,list)) else v)' "$1"; }
push_state() {  # $1 = new json, $2 = parent head (may be empty for the very first state)
  local blob tree commit
  blob=$(printf '%s\n' "$1" | git hash-object -w --stdin)
  tree=$(printf '100644 blob %s\tLOCK.json\n' "$blob" | git mktree)
  if [ -n "$2" ]; then commit=$(git -c user.name=hasm-session -c user.email=session@hasm.invalid commit-tree "$tree" -p "$2" -m "session-lock: $(printf '%s' "$1" | field state) $(printf '%s' "$1" | field owner)")
  else commit=$(git -c user.name=hasm-session -c user.email=session@hasm.invalid commit-tree "$tree" -m "session-lock: initial $(printf '%s' "$1" | field state)"); fi
  if git push -q origin "$commit:refs/heads/$BR" 2>/dev/null; then return 0; fi
  [ "$(git ls-remote --heads origin "refs/heads/$BR" 2>/dev/null | cut -f1)" = "$commit" ] && return 0   # push reached the server but the client saw an error
  return 1
}
mk() {  # mk <state> <seq> <owner> <handover_commit> <main_sha> <verified> <acquired_at> <note>
  python3 - "$@" <<'PY'
import json,sys,datetime
s,seq,owner,hc,ms,ver,acq,note=sys.argv[1:9]
now=datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
import os
prev=os.environ.get("PREV_JSON") or os.environ.get("ST_PREV") or "{}"
try: prev=json.loads(prev)
except Exception: prev={}
if not isinstance(prev,dict): prev={}
dl=os.environ.get("NEW_DEADLINES") or os.environ.get("ST_DEADLINES") or "{}"   # stored deadlines are carried unchanged by every transition
try: dl=json.loads(dl)
except Exception: dl={}
d={"state":s,"seq":int(seq),"owner":owner,"acquired_at":acq or now,"last_activity":now,
 "handover":{"commit":hc,"main_sha":ms,"verified_remote":ver=="true"},"previous":prev,"note":note}
if isinstance(dl,dict) and dl: d["deadlines"]=dl
print(json.dumps(d,sort_keys=True))
PY
}
head=$(fetch); st=$(read_state "$head"); state=$(printf '%s' "$st" | field state); owner=$(printf '%s' "$st" | field owner); seq=$(printf '%s' "$st" | field seq); acq=$(printf '%s' "$st" | field acquired_at); export ST_PREV=$(printf '%s' "$st" | field previous); export ST_DEADLINES=$(printf '%s' "$st" | field deadlines)
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# legacy lock state without stored deadlines: derive them deterministically from the STORED acquired_at (an absolute instant), never from the current time
if { [ -z "$ST_DEADLINES" ] || [ "$ST_DEADLINES" = '""' ]; } && [[ "$acq" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]{8}Z$ ]]; then ST_DEADLINES=$(python3 "$HERE/deadlines.py" compute "$acq"); export ST_DEADLINES; fi
newdl() { python3 "$HERE/deadlines.py" compute "$(now)"; }   # deadlines come from the acquisition instant, computed once
out() { echo "RESULT $1 ${2:-}"; printf '%s\n' "${3:-$st}"; }
case "$cmd" in
  status) out STATUS "state=$state owner=${owner:--}";;
  deadlines)  # prints the STORED deadlines and the current phase (instant comparison); never recomputes
    need_sid; [ "$owner" = "$sid" ] && [ -n "$ST_DEADLINES" ] && [ "$ST_DEADLINES" != '""' ] || { out NOT_OWNER "no stored deadlines for this session"; exit 6; }
    ph=$(python3 "$HERE/deadlines.py" check "$ST_DEADLINES") || { out ERROR "stored deadlines are malformed; do not rely on them, report"; exit 9; }
    out DEADLINES "phase=$ph" "$(printf '%s' "$st" | python3 -c 'import json,os,sys;d=json.load(sys.stdin);d["deadlines"]=json.loads(os.environ["ST_DEADLINES"]);print(json.dumps(d,sort_keys=True))')" ;;
  acquire)  # only from NONE or HANDOVER_READY (or resume by the same owner). ACTIVE/DRAINING of another session is never taken over, even when stale.
    need_sid
    if [ "$state" = "NONE" ] || [ "$state" = "HANDOVER_READY" ] || { [ "$owner" = "$sid" ] && { [ "$state" = "ACTIVE" ] || [ "$state" = "DRAINING" ]; }; }; then
      # the previous handover is taken from the exact state this compare-and-swap push is based on (never from an earlier status read)
      if [ "$state" = "HANDOVER_READY" ]; then PREV_JSON=$(printf '%s' "$st" | python3 -c 'import json,sys;d=json.load(sys.stdin);print(json.dumps({"owner":d.get("owner"),"state":"HANDOVER_READY","seq":d.get("seq"),"handover":d.get("handover",{}),"note":d.get("note","")},sort_keys=True))')
      elif [ "$state" = "NONE" ]; then PREV_JSON='{"state":"NONE"}'; else PREV_JSON="$ST_PREV"; fi
      export PREV_JSON
      if [ "$owner" = "$sid" ] && { [ "$state" = "ACTIVE" ] || [ "$state" = "DRAINING" ]; } && [ -n "$ST_DEADLINES" ] && [ "$ST_DEADLINES" != '""' ]; then NEW_DEADLINES="$ST_DEADLINES"; else NEW_DEADLINES=$(newdl); fi   # same-owner resume (container restart) restores the stored deadlines
      export NEW_DEADLINES
      new=$(mk ACTIVE $((seq+1)) "$sid" "" "" false "" "acquired from $state")
      unset PREV_JSON NEW_DEADLINES
      if push_state "$new" "$head"; then out ACQUIRED "owner=$sid seq=$((seq+1)) previous_handover=see JSON field previous.handover" "$new"; else out LOST_RACE "another session changed the lock; do not start work"; exit 3; fi
    elif [ "$state" = "BLOCKED" ]; then out BLOCKED "lock is BLOCKED (owner decision or recovery needed); do not start work"; exit 4
    else out WAIT "previous session $owner is $state; do not start implementation or subagents"; exit 5; fi;;
  heartbeat|verify-owner)  # permission to FINISH existing work (ACTIVE or DRAINING) is separate from permission to ASSIGN new tasks/agents (ACTIVE only).
    # verify-owner --for assign (default, strict): before assigning a task or creating an agent. verify-owner --for finish: before a merge, push, review or commit that completes work already in flight.
    need_sid
    [ "$forwhat" = "assign" ] || [ "$forwhat" = "finish" ] || { echo "RESULT ERROR --for assign|finish" >&2; exit 2; }
    if [ "$owner" = "$sid" ] && [ "$state" = "ACTIVE" ]; then
      if [ "$cmd" = "heartbeat" ]; then new=$(mk ACTIVE "$seq" "$sid" "" "" false "$acq" "${note:-heartbeat}"); push_state "$new" "$head" && out OWNER "heartbeat ok" "$new" || { out LOST_RACE "lock moved; re-run verify-owner"; exit 3; }
      else out OWNER "ok (ACTIVE: may assign new work and finish work)"; fi
    elif [ "$owner" = "$sid" ] && [ "$state" = "DRAINING" ]; then
      if [ "$forwhat" = "finish" ]; then
        if [ "$cmd" = "heartbeat" ]; then new=$(mk DRAINING "$seq" "$sid" "" "" false "$acq" "${note:-heartbeat while draining}"); push_state "$new" "$head" && out OWNER "heartbeat ok (DRAINING)" "$new" || { out LOST_RACE "lock moved; re-run verify-owner"; exit 3; }
        else out OWNER "finish-only (DRAINING: complete work already in flight; do NOT assign new tasks or create agents)"; fi
      else out DRAINING_NO_NEW_WORK "state=DRAINING: no new tasks and no new agents; finishing existing work is allowed (--for finish)"; exit 8; fi
    else out NOT_OWNER "state=$state owner=${owner:--}: STOP all implementation, merges and pushes now"; exit 6; fi;;
  drain)    # owner announces shutdown: no new substantial tasks; work in flight may finish
    need_sid; [ "$owner" = "$sid" ] && { [ "$state" = "ACTIVE" ] || [ "$state" = "DRAINING" ]; } || { out NOT_OWNER "cannot drain"; exit 6; }
    new=$(mk DRAINING "$seq" "$sid" "" "" false "$acq" "${note:-draining}"); push_state "$new" "$head" && out DRAINING "" "$new" || { out LOST_RACE ""; exit 3; };;
  ready)    # owner marks handover complete; refuses unless the handover commit is verified to exist on origin
    need_sid; [ "$owner" = "$sid" ] && [ "$state" = "DRAINING" ] || { out NOT_OWNER "ready requires owner in DRAINING"; exit 6; }
    [[ "$handover" =~ ^[0-9a-f]{40}$ && "$main_sha" =~ ^[0-9a-f]{40}$ ]] || { echo "RESULT ERROR --handover-commit and --main-sha must be 40-hex" >&2; exit 2; }
    # the lead must attest that every agent and every session-scoped check-in is stopped BEFORE the final transition; ready is the LAST operation
    python3 - "$attest" <<'PY' || { out REFUSED "--attest must be exactly agents=none;checkins=none;ci=<run ids or none> (stop all agents and delete all own send_later check-ins first)"; exit 7; }
import sys
pairs=[p.split("=",1) for p in sys.argv[1].split(";")]
d=dict(pairs) if all(len(p)==2 for p in pairs) else {}
sys.exit(0 if len(pairs)==3 and sorted(d)==["agents","checkins","ci"] and d["agents"]=="none" and d["checkins"]=="none" and d["ci"] else 1)
PY
    git fetch -q origin main 2>/dev/null || { out REFUSED "cannot fetch origin/main; handover cannot be verified"; exit 7; }
    live=$(git ls-remote --heads origin refs/heads/main | cut -f1); [ -n "$live" ] && [ "$live" = "$(git rev-parse FETCH_HEAD)" ] || { out REFUSED "origin/main moved or cannot be read during verification; re-run ready"; exit 7; }
    git cat-file -e "$main_sha^{commit}" 2>/dev/null && git merge-base --is-ancestor "$main_sha" origin/main || { out REFUSED "--main-sha is not a commit on origin/main"; exit 7; }
    git cat-file -e "$handover:docs/RESTART-HANDOFF.md" 2>/dev/null || { out REFUSED "handover commit has no docs/RESTART-HANDOFF.md"; exit 7; }
    doc=$(git show "$handover:docs/RESTART-HANDOFF.md")
    [[ "$doc" == *"${main_sha:0:7}"* ]] || { out REFUSED "docs/RESTART-HANDOFF.md at the handover commit does not mention main ${main_sha:0:7}"; exit 7; }
    # freshness by position, not by age: --main-sha must be the origin/main tip or one of its 5 latest first-parent commits (a handover document cannot contain its own merge SHA, so it names the pre-merge tip; quiet days must still work)
    git rev-list --first-parent -n 5 "$live" | grep -qx "$main_sha" || { out REFUSED "--main-sha is not within the 5 latest first-parent commits of origin/main: record the CURRENT origin/main in the handover"; exit 7; }
    where="origin/main"
    if ! git merge-base --is-ancestor "$handover" origin/main 2>/dev/null; then
      # not merged yet: accept only if the commit is the tip of a pushed docs/ handover branch (the next session merges it through its own PR)
      [[ "$hbranch" =~ ^docs/[A-Za-z0-9._/-]+$ ]] && [ "$hbranch" != "$BR" ] && [ "$(git ls-remote origin "refs/heads/$hbranch" | cut -f1)" = "$handover" ] || { out REFUSED "handover commit $handover is neither on origin/main nor the tip of a pushed docs/ --handover-branch"; exit 7; }
      where="branch $hbranch"
    fi
    new=$(mk HANDOVER_READY "$seq" "$sid" "$handover" "$main_sha" true "$acq" "${note:-handover verified on $where; remote main tip $live; attest: $attest}"); push_state "$new" "$head" && out HANDOVER_READY "" "$new" || { out LOST_RACE ""; exit 3; };;
  block)    # the owner may block its own lock; any session may block only when NO session is working (NONE/HANDOVER_READY/BLOCKED). A healthy ACTIVE/DRAINING owner can never be blocked by another session. The recorded handover is preserved.
    need_sid
    if [ "$owner" = "$sid" ] || [ "$state" = "NONE" ] || [ "$state" = "HANDOVER_READY" ] || [ "$state" = "BLOCKED" ]; then
      new=$(python3 - "$st" "$((seq+1))" "${owner:-$sid}" "${note:-blocked by $sid}" <<'PY'
import json,sys,datetime
st=json.loads(sys.argv[1]); now=datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
import os
d={"state":"BLOCKED","seq":int(sys.argv[2]),"owner":sys.argv[3],"acquired_at":st.get("acquired_at") or now,"last_activity":now,"handover":st.get("handover",{}),"previous":st.get("previous",{}),"note":sys.argv[4]}
try: dl=json.loads(os.environ.get("ST_DEADLINES") or "{}")
except Exception: dl={}
if isinstance(dl,dict) and dl: d["deadlines"]=dl
print(json.dumps(d,sort_keys=True))
PY
)
      push_state "$new" "$head" && out BLOCKED "" "$new" || { out LOST_RACE ""; exit 3; }
    else out NOT_OWNER "another session is $state; it cannot be blocked from outside"; exit 6; fi;;
  recover)  # evidence-based takeover, never automatic. The evidence must be the structured line below (the script checks form and thresholds, the CALLER must have really checked get_session/list_events/list_triggers/list_sessions):
            #   conn=disconnected|archived;bucket=<not WORKING>;last_event=<UTC ISO, older than 30 min>;triggers=none;children=none
    need_sid
    case "$state" in ACTIVE|DRAINING|BLOCKED) ;; *) out REFUSED "recover applies only to ACTIVE, DRAINING or BLOCKED (state is $state)"; exit 7;; esac
    ok=$(python3 - "$evidence" "$(printf '%s' "$st" | field last_activity)" <<'PY'
import sys,datetime,re
pairs=[p.split("=",1) for p in sys.argv[1].split(";")]
keys=[k for k,*_ in pairs]
if len(pairs)!=5 or any(len(p)!=2 for p in pairs) or sorted(keys)!=sorted(["conn","bucket","last_event","triggers","children"]): print("no"); sys.exit(0)   # exactly the five keys, each once
ev=dict(pairs)
now=datetime.datetime.now(datetime.timezone.utc)
def ts(x): return datetime.datetime.strptime(x,"%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=datetime.timezone.utc)
try:
    ok = ev.get("conn") in ("disconnected","archived") and "WORKING" not in ev.get("bucket","WORKING").upper() and ev.get("bucket","")!="" \
        and ev.get("triggers")=="none" and ev.get("children")=="none" \
        and (now-ts(ev["last_event"])).total_seconds()>1800 and (now-ts(sys.argv[2])).total_seconds()>10800
except Exception: ok=False
print("yes" if ok else "no")
PY
)
    [ "$ok" = "yes" ] || { out REFUSED "evidence must be exactly conn=disconnected|archived;bucket=<not WORKING>;last_event=<UTC, >30min ago>;triggers=none;children=none and the lock's last_activity must be >3h old; otherwise BLOCK and report"; exit 7; }
    NEW_DEADLINES=$(newdl); export NEW_DEADLINES; new=$(mk ACTIVE $((seq+1)) "$sid" "" "" false "" "RECOVERY from $state of $owner; evidence: $evidence"); push_state "$new" "$head" && out RECOVERED "owner=$sid seq=$((seq+1))" "$new" || { out LOST_RACE ""; exit 3; };;
  *) echo "usage: session-lock.sh status|deadlines|acquire|heartbeat|verify-owner|drain|ready|block|recover --session <id> [--handover-commit SHA --main-sha SHA [--handover-branch docs/NAME]] [--attest 'agents=none;checkins=none;ci=none|IDS'] [--for assign|finish] [--evidence TEXT] [--note TEXT]" >&2; exit 2;;
esac
