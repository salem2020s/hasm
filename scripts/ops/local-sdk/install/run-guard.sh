#!/usr/bin/env bash
# Single-instance lock + cancellation guard of the Local SDK Windows launchers (Install-/Validate-HasmLocalSdk.ps1 run it through `wsl.exe --exec`).
#   run-guard.sh --kind install|validate [--run-dir /run/hasm-sdk] [--who <text>] [--stdin-eof-kills] [--grace <s>] [--boot-dir <dir>]
#                [--clone-from <git checkout> --commit <40-hex> [--clone-dir /var/lib/hasm-sdk/clone] [--src-root /var/lib/hasm-sdk/src]] [--post-cleanup-js <file with @SRC@>] -- <command ...>
# 1. LOCK (B): flock on a root-owned file in the WSL run directory (tmpfs /run), held on fd 9 for the WHOLE run; the command and every descendant inherit fd 9, so the lock lives exactly as long as
#    any process of the run. A second instance refuses at once (exit 75) and names the holder (pid, start time, kind, who). A dead holder = the kernel dropped the flock = the lock is simply free
#    (stale lock recovered; an old info file of a dead pid is reported and overwritten).
# 2. CANCELLATION (C): the command runs in its OWN session/process group (setsid). On SIGINT/SIGTERM/SIGHUP, or when stdin reaches EOF (--stdin-eof-kills: the Windows launcher died or closed the
#    pipe), the guard sends TERM to the whole run (group, session and every descendant, identified by pid + start time), waits --grace seconds, then KILLs what is left, then runs the run's own residue
#    scrub (--post-cleanup-js: it removes ONLY entries of dead runs from their per-run ledgers). Nothing is ever signalled by process name. LIMIT: SIGKILL of this guard (or of wsl.exe, which cannot run
#    traps) cannot run any handler; the run's processes then notice the closed pipe only if they read it, but the lock is released by the kernel when the last holder dies, and the NEXT run's start scrubs
#    the dead run's stale ledger (cleanup.js --scrub-stale) so no residue survives the next run.
# 3. PREP: with --clone-from the guard first makes the root-owned ext4 checkout of the EXACT commit (make-root-clone.sh --worktree) and runs the command from it (token @SRC@ in an argument is replaced
#    by that directory): no code is executed from the Windows drive.
set -uo pipefail
die() { echo "run-guard: $*" >&2; exit 2; }
KIND=""; BOOT=""; RUN_DIR="${HASM_SDK_RUN_DIR:-/run/hasm-sdk}"; EOFK=no; WHO="unknown"; FROM=""; COMMIT=""; CLONE="/var/lib/hasm-sdk/clone"; SRCROOT="/var/lib/hasm-sdk/src"; POSTJS=""; GRACE="${HASM_GUARD_GRACE_S:-30}"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --kind) KIND="${2:-}"; shift 2;; --boot-dir) BOOT="${2:-}"; shift 2;; --run-dir) RUN_DIR="${2:-}"; shift 2;; --stdin-eof-kills) EOFK=yes; shift;;
    --who) WHO="${2:-}"; shift 2;; --clone-from) FROM="${2:-}"; shift 2;; --commit) COMMIT="${2:-}"; shift 2;; --clone-dir) CLONE="${2:-}"; shift 2;;
    --src-root) SRCROOT="${2:-}"; shift 2;; --post-cleanup-js) POSTJS="${2:-}"; shift 2;; --grace) GRACE="${2:-}"; shift 2;;
    --) shift; break;; *) die "unknown argument: $1";;
  esac
done
[[ "${KIND}" =~ ^[a-z-]{1,20}$ ]] || die "--kind must be a short lowercase word"
[[ "${GRACE}" =~ ^[0-9]{1,3}$ ]] || die "--grace must be a number of seconds"
[[ $# -gt 0 ]] || die "no command given after --"
[[ -z "${FROM}" || "${COMMIT}" =~ ^[0-9a-f]{40}$ ]] || die "--clone-from needs an explicit full 40-hex --commit"
WHO="$(printf '%s' "${WHO}" | tr -c 'A-Za-z0-9 _.@:\\/-' '?' | cut -c1-120)"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# PATH hygiene: WSL appends the Windows PATH (/mnt/c/...); nothing of the run may be looked up on a Windows-mounted drive
NP=""; IFS=: read -r -a _parts <<< "${PATH}"; for _p in "${_parts[@]}"; do [[ "${_p}" == /mnt/* ]] || NP="${NP:+${NP}:}${_p}"; done; export PATH="${NP:-/usr/sbin:/usr/bin:/sbin:/bin}"
SELF_PID=$$
cleanup_boot() { [[ -n "${BOOT}" && "${BOOT}" == */hasm-boot.* && -d "${BOOT}" ]] && rm -rf -- "${BOOT}"; return 0; }
# /proc helpers: "pid ppid pgrp sid state start" for every process (field positions after the `)` of the comm field)
snapshot() {
  local d line rest; local -a f
  for d in /proc/[0-9]*; do
    line=""; { read -r line < "${d}/stat"; } 2>/dev/null || continue; [[ -n "${line}" ]] || continue
    rest="${line##*) }"; read -r -a f <<< "${rest}"
    echo "${d#/proc/} ${f[1]:-0} ${f[2]:-0} ${f[3]:-0} ${f[0]:-?} ${f[19]:-0}"
  done
}
start_of() { local line; { read -r line < "/proc/$1/stat"; } 2>/dev/null || return 1; local rest="${line##*) }"; local -a f; read -r -a f <<< "${rest}"; echo "${f[19]:-0}"; }

mkdir -p -m 0700 "${RUN_DIR}" 2>/dev/null; [[ -d "${RUN_DIR}" && -O "${RUN_DIR}" && ! -L "${RUN_DIR}" ]] || die "run directory ${RUN_DIR} is not a directory owned by this user"
LOCK="${RUN_DIR}/run.lock"; INFO="${RUN_DIR}/run.info"
[[ ! -L "${LOCK}" && ! -L "${INFO}" ]] || die "${LOCK} or ${INFO} is a symlink"
exec 9>>"${LOCK}" || die "cannot open ${LOCK}"
if ! /usr/bin/flock -n 9; then
  for _ in 1 2 3 4 5 6 7 8 9 10; do [[ -s "${INFO}" ]] && break; sleep 0.1; done
  hp=""; hs=""; hk="?"; hw="?"; hst="?"; if [[ -s "${INFO}" ]]; then hp="$(sed -n 's/^pid=//p' "${INFO}" | head -1)"; hs="$(sed -n 's/^start_ticks=//p' "${INFO}" | head -1)"; hk="$(sed -n 's/^kind=//p' "${INFO}" | head -1)"; hw="$(sed -n 's/^who=//p' "${INFO}" | head -1)"; hst="$(sed -n 's/^started=//p' "${INFO}" | head -1)"; fi
  alive="no (the guard process is gone but descendants of the run still hold the lock)"; [[ "${hp}" =~ ^[0-9]+$ && "$(start_of "${hp}" 2>/dev/null)" == "${hs}" ]] && alive="yes"
  echo "REFUSED: another HASM Local SDK run is active: kind=${hk} pid=${hp:-unknown} started=${hst} by=${hw} guard-alive=${alive}. Wait for it to finish or cancel it (Ctrl-C in its window; or in WSL: kill -TERM ${hp:-<pid>}). Lock: ${LOCK}" >&2
  exit 75
fi
if [[ -s "${INFO}" ]]; then op="$(sed -n 's/^pid=//p' "${INFO}" | head -1)"; echo "run-guard: recovered a stale lock (previous holder pid ${op:-unknown} is gone)" >&2; fi
MYSTART="$(start_of "${SELF_PID}")"
printf 'pid=%s\nstart_ticks=%s\nkind=%s\nwho=%s\nstarted=%s\n' "${SELF_PID}" "${MYSTART}" "${KIND}" "${WHO}" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" > "${INFO}.tmp.$$" && mv -f "${INFO}.tmp.$$" "${INFO}"
cleanup_exit() { rm -f "${KNOWN:-/nonexistent}"; [[ "$(sed -n 's/^pid=//p' "${INFO}" 2>/dev/null | head -1)" == "${SELF_PID}" ]] && rm -f "${INFO}"; cleanup_boot; }
trap cleanup_exit EXIT

# ---- the run: its own session (pid == pgid == sid); its environment carries HASM_GUARD_RUN=<guard pid>-<start>, which finds even daemonised processes that left the session and were reparented
MARK="${SELF_PID}-${MYSTART}"
INNER='set -euo pipefail; MR=$1; FROM=$2; CLONE=$3; SRCROOT=$4; COMMIT=$5; shift 5
out="$(/usr/bin/bash "${MR}" --from "${FROM}" --to "${CLONE}" --worktree "${COMMIT}" --src-root "${SRCROOT}")"; printf "%s\n" "${out}" >&2
W="${out##*WORKTREE=}"; [[ "${W}" == /* && -d "${W}" ]] || { echo "run-guard: no worktree was produced" >&2; exit 1; }
args=(); for a in "$@"; do args+=("${a//@SRC@/${W}}"); done; exec "${args[@]}"'
if [[ -n "${FROM}" ]]; then MR="${BOOT:-${HERE}}/make-root-clone.sh"; [[ -f "${MR}" ]] || die "make-root-clone.sh not found at ${MR}"; HASM_GUARD_RUN="${MARK}" setsid /usr/bin/bash -c "${INNER}" run-inner "${MR}" "${FROM}" "${CLONE}" "${SRCROOT}" "${COMMIT}" "$@" < /dev/null &
else HASM_GUARD_RUN="${MARK}" setsid "$@" < /dev/null & fi
CHILD=$!
CANCEL=0; CANCEL_RC=0
group_members() {   # pids (with start ticks) that belong to the run: session == CHILD, group == CHILD, or a descendant of CHILD (even in another group); zombies excluded
  local snap p pp pg sid st start; local -A parent=() member=()
  snap="$(snapshot)"
  while read -r p pp pg sid st start; do parent[$p]="${pp}"; if [[ "${st}" != Z && ( "${sid}" == "${CHILD}" || "${pg}" == "${CHILD}" ) ]]; then member[$p]="${start}"; fi; done <<< "${snap}"
  local changed=1
  while (( changed )); do changed=0; while read -r p pp pg sid st start; do [[ "${st}" == Z || -n "${member[$p]:-}" || "${p}" == "${SELF_PID}" ]] && continue; if [[ "${pp}" == "${CHILD}" || -n "${member[$pp]:-}" ]]; then member[$p]="${start}"; changed=1; fi; done <<< "${snap}"; done
  while read -r p pp pg sid st start; do [[ -z "${p}" || "${st}" == Z || "${p}" == "${SELF_PID}" || -n "${member[$p]:-}" ]] && continue; has_marker "${p}" && member[$p]="${start}"; done <<< "${snap}"
  for p in "${!member[@]}"; do [[ "${p}" == "${SELF_PID}" ]] || echo "${p}:${member[$p]}"; done
}
has_marker() { local -a e; local x; { mapfile -d '' -t e < "/proc/$1/environ"; } 2>/dev/null || return 1; for x in "${e[@]}"; do [[ "${x}" == "HASM_GUARD_RUN=${MARK}" ]] && return 0; done; return 1; }
KNOWN="${RUN_DIR}/members.${SELF_PID}"; : > "${KNOWN}"
all_members() { { group_members; cat "${KNOWN}" 2>/dev/null; } | sort -u; }   # the run's processes now + every one the tracker saw earlier (a grandchild whose parent already died is no longer a descendant by ppid)
entry_alive() { local p="${1%%:*}" s="${1##*:}" line; { read -r line < "/proc/${p}/stat"; } 2>/dev/null || return 1; local rest="${line##*) }"; local -a f; read -r -a f <<< "${rest}"; [[ "${f[19]:-}" == "${s}" && "${f[0]:-Z}" != Z ]]; }
live_members() { local e; while read -r e; do [[ -n "${e}" ]] && entry_alive "${e}" && echo "${e}"; done < <(all_members); }
signal_run() {      # $1 = signal; the member list is taken BEFORE the first signal; identity (pid + start time) is re-checked right before each kill
  local sig="$1" e p s list; list="$(all_members)"; kill -"${sig}" -- "-${CHILD}" 2>/dev/null
  while read -r e; do [[ -n "${e}" ]] || continue; p="${e%%:*}"; s="${e##*:}"; [[ "$(start_of "${p}" 2>/dev/null)" == "${s}" ]] && kill -"${sig}" "${p}" 2>/dev/null; done <<< "${list}"
}
stop_run() {        # TERM, wait up to GRACE seconds, then KILL; returns when nothing of the run is left
  signal_run TERM
  local i; for (( i = 0; i < GRACE; i++ )); do [[ -z "$(live_members)" ]] && break; sleep 1; done
  if [[ -n "$(live_members)" ]]; then echo "run-guard: processes of the run ignored TERM for ${GRACE}s: sending KILL" >&2; signal_run KILL; sleep 1; fi
}
on_signal() {
  (( CANCEL )) && return; CANCEL=1; CANCEL_RC=$((128 + $2)); echo "run-guard: $1 received: stopping the run (pid ${CHILD}) and all its descendants" >&2
  [[ -z "${WATCH:-}" ]] || kill "${WATCH}" 2>/dev/null
  stop_run
}
( while kill -0 "${SELF_PID}" 2>/dev/null; do group_members >> "${KNOWN}"; sleep 1; done ) 9>&- &   # tracker: remembers every process of the run (also orphaned ones) for the cancellation
TRACK=$!
trap 'on_signal SIGINT 2' INT; trap 'on_signal SIGTERM 15' TERM; trap 'on_signal SIGHUP 1' HUP
WATCH=""
if [[ "${EOFK}" == yes ]]; then   # launcher gone or stdin closed (wsl.exe relays EOF when the Windows process dies): same as a cancellation
  ( while kill -0 "${SELF_PID}" 2>/dev/null; do
      read -r -t 2 -N 1 _x; rc=$?; (( rc == 0 || rc > 128 )) && continue   # data (never expected) or the 2 s timeout: keep watching; 1 = EOF
      kill -TERM "${SELF_PID}" 2>/dev/null; exit 0
    done ) <&0 9>&- &
  WATCH=$!
fi
wait "${CHILD}"; RC=$?
if (( CANCEL )); then wait "${CHILD}" 2>/dev/null; RC="${CANCEL_RC}"; fi
[[ -z "${WATCH}" ]] || kill "${WATCH}" 2>/dev/null
# sweep: nothing of the run may survive (daemonised stragglers of this session are stopped; everything else is untouched)
if [[ -n "$(live_members)" ]]; then echo "run-guard: stopping leftover processes of the run" >&2; stop_run; fi
kill "${TRACK}" 2>/dev/null; rm -f "${KNOWN}"
if [[ -n "${POSTJS}" ]]; then
  PJ="${POSTJS//@SRC@/${SRCROOT}/${COMMIT}}"
  if [[ -f "${PJ}" ]]; then /usr/bin/env node "${PJ}" --scrub-stale >&2 || echo "run-guard: residue scrub reported a problem (see above)" >&2; fi
fi
exit "${RC}"
