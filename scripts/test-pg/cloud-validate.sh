#!/usr/bin/env bash
# Cloud PostgreSQL validation of ONE exact commit, sharded over at most MAX_WORKERS isolated workers (docs/CLOUD-PG-VALIDATION.md is the single authoritative reference).
# Uses only the existing harness: scripts/test-pg/run-isolated.sh (private network namespace + private cluster per run, WITHOUT --build), tools/verify/pg-shard.js, pg-shard-weights.json.
#
# Usage: see `cloud-validate.sh --help` (flags and capacity numbers are printed from the constants below, never from this comment).
# Verdict: exactly one of "FULL SUITE PASS" (every shard, check-shard per shard, aggregate verify), "SUBSET PASS (...)" (never a full-suite result) or "FAIL: ...". Exit 0 only on a pass.
#
# TRUST MODEL (read this, it is deliberately modest): every agent on this VM already runs as root and can read /root (SSH keys, proxy and cloud credentials). The legacy harness executes the
# tested worktree's scripts and test code as root. The Cloud VM is therefore ONE trust domain and nothing here is a security boundary against a malicious agent or malicious test code.
# `env -i` and the commit rules reduce ACCIDENTS (externally supplied paths, unreviewed accidental branches, stale or locally forged refs, replace/graft/commit-graph tricks); they do not
# sandbox code. Untrusted code needs the privilege-separated boundary of the Local SDK (docs/LOCAL-SDK-QUEUE.md), not this script.
# What IS enforced: (1) the commit must be an ancestor-or-equal of a FRESHLY fetched origin/main (explicit refspec into the private namespace refs/hasm-cloud/; local remote-tracking refs are
# ignored); alternatively of the branch named by --trusted-ref, which is lead-only BY INSTRUCTION (the tool cannot know its caller): a PR head with an independent review record bound to that
# exact SHA, or the lead's own integration commit; a notice is printed when it is used; (2) replace objects, grafts, alternates, refs/replace/* and the commit-graph are refused or
# disabled (a shallow file is accepted: it can only truncate history); (3) the tested tree hash is printed; (4) pg-shard.js (filter/classes/check-shard/verify) ALWAYS runs from a checkout of
# the freshly fetched origin/main, never from the tested commit, and parses the tested commit's backend.yml registry; (5) build and tests run under `env -i` whitelists (build: clean HOME,
# proxy variables only for restore; tests: HOME=/root, no tokens).
# What is NOT guaranteed: run-isolated.sh and the test code necessarily come from the tested worktree and produce the TRX and the namespace evidence, so for a commit that is not on origin/main
# the evidence is produced by the tested commit itself; such runs carry the label "LOCAL EVIDENCE" and hosted CI stays authoritative.
# RUN THE WRAPPER FROM MAIN'S COPY: the guarantees above hold only when this script itself is origin/main's code. The current directory decides which repository is used, so run
# `git show origin/main:scripts/test-pg/cloud-validate.sh` (scripts/ops/local-ci.sh does this on the Cloud VM) from the checkout to validate; a branch that changes this file must never
# be graded by its own copy.
# Heavy-resource policy: ONE serial heavy-build lock, atomic admission (one flock-protected check-and-reserve in a root-owned 0700 directory), the shared run-isolated capacity tokens, zero idle
# clusters. Running tests are never killed because of pressure; only this run's own processes are ever signalled, by PID and process group.
set -euo pipefail

# ----------------------------------------------------------------------------------------------- policy constants: the ONLY place capacity is defined
MAX_WORKERS=2                      # approved for the measured 4-vCPU/16 GB Cloud VM; changing it needs the owner-approved reassessment of docs/CLOUD-PG-VALIDATION.md
DEFAULT_WORKERS="${MAX_WORKERS}"
CPU_ADMIT_PCT=65 CPU_STOP_PCT=85 MEM_MIN_MB=4096 DISK_MIN_GB=20
PSI_CPU_MAX=60 PSI_MEM_MAX=20 PSI_IO_MAX=40   # "significant pressure" (some avg10), lead-chosen defaults, not measured limits: two real workers measured ~30 CPU PSI, other agents saturating the VM ~90
CPU_SAMPLES=3 CPU_INTERVAL=2       # at least 3 intervals of 2 s = 6 s of sustained observation, all below the threshold

for v in CLOUD_PG_STATE_DIR CLOUD_PG_PROC CLOUD_PG_BASE CLOUD_PG_INTERVAL CLOUD_PG_POLL CLOUD_PG_TERM_WAIT CLOUD_PG_HPID_DELAY CLOUD_PG_FORK_DELAY CLOUD_PG_ALLOW_ANY_ORIGIN; do
  [[ -z "${!v:-}" || "${CLOUD_PG_TEST_MODE:-}" == 1 ]] || { echo "FAIL: ${v} is a test-only override (needs CLOUD_PG_TEST_MODE=1); refusing" >&2; exit 2; }
done
STATE_DIR="${CLOUD_PG_STATE_DIR:-/run/hasm-cloud-pg}"
CLOUD_PROC="${CLOUD_PG_PROC:-/proc}"
CPU_INTERVAL="${CLOUD_PG_INTERVAL:-${CPU_INTERVAL}}"
POLL="${CLOUD_PG_POLL:-15}"
TERM_WAIT="${CLOUD_PG_TERM_WAIT:-240}"
ADMIT_LOCK="${STATE_DIR}/admission.lock"; ADMIT_STATE="${STATE_DIR}/admission.state"; BUILD_LOCK="${STATE_DIR}/heavy-build.lock"

# git must see the real objects and refs of this repository, nothing else
for v in $(compgen -e | grep '^GIT_' || true); do unset "${v}"; done
export GIT_NO_REPLACE_OBJECTS=1 GIT_GRAFT_FILE=/dev/null GIT_TERMINAL_PROMPT=0 GIT_NO_LAZY_FETCH=1
gitq() { git -c core.useReplaceRefs=false -c core.commitGraph=false -c core.hooksPath=/dev/null -c core.fsmonitor=false -c gc.auto=0 -c advice.graftFileDeprecated=false "$@"; }

log() { echo "cloud-validate: $*" >&2; }
die() { echo "FAIL: $1" >&2; exit "${2:-1}"; }
die_nv() { echo "NOT VERIFIED: $1" >&2; exit "${2:-1}"; }   # L28: exit 3 means NOT VERIFIED, so the prefix says so

usage() {
  cat <<E
Usage: cloud-validate.sh --sha <40-hex> [--shards N=8] [--workers 1..${MAX_WORKERS} (default ${DEFAULT_WORKERS}; admission may lower it)] [--only-shards 1,3]
                         [--run-id POSITIVE-INTEGER] [--attempt N=1] [--admission-wait SECONDS=900] [--keep-worktrees]
                         [--trusted-ref <remote-branch>   LEAD ONLY (by instruction; the tool cannot know its caller): PR head with an independent review record bound to that exact SHA, or the lead's own integration commit]
       cloud-validate.sh --cleanup-run <run-id>          after a SIGKILL or crash: remove ONLY that run's own worktrees and reservation (never touches a live harness)
Capacity: default ${DEFAULT_WORKERS}, maximum ${MAX_WORKERS} workers; new runs only below ${CPU_ADMIT_PCT}% sustained CPU (none from ${CPU_ADMIT_PCT}% on, none above ${CPU_STOP_PCT}%), none under PSI (cpu/memory/io avg10) >= ${PSI_CPU_MAX}/${PSI_MEM_MAX}/${PSI_IO_MAX}, below ${MEM_MIN_MB} MiB MemAvailable or ${DISK_MIN_GB} GiB disk.
Exit codes: 0 pass, 1 FAIL, 2 refused argument or commit, 3 admission refused (not quiet), 4 dispatch gate timeout (NOT VERIFIED, remaining shards NOT RUN).
E
}

# ----------------------------------------------------------------------------------------------- pure helpers (unit-tested)
is_num() { [[ "${1:-}" =~ ^[0-9]+([.][0-9]+)?$ ]]; }
# Prints "ADMIT <workers>" or "WAIT <reason>". Arguments: requested cpu_pct mem_avail_mb disk_free_gb psi_cpu psi_mem psi_io reserved_by_others. Missing or unparsable input is a refusal.
admission_decide() {
  local req="$1" cpu="$2" mem="$3" disk="$4" pc="$5" pm="$6" pi="$7" resv="$8" x
  for x in "${cpu}" "${mem}" "${disk}" "${resv}"; do [[ "${x}" =~ ^[0-9]+$ ]] || { echo "WAIT resource data unavailable or unparsable (fail closed)"; return 0; }; done
  for x in "${pc}" "${pm}" "${pi}"; do is_num "${x}" || { echo "WAIT pressure data unavailable or unparsable (fail closed)"; return 0; }; done
  local free=$(( MAX_WORKERS - resv ))
  (( free >= 1 )) || { echo "WAIT worker capacity reserved by other runs (${resv}/${MAX_WORKERS})"; return 0; }
  (( cpu <= CPU_STOP_PCT )) || { echo "WAIT cpu ${cpu}% above ${CPU_STOP_PCT}%"; return 0; }
  awk -v a="${pc}" -v b="${pm}" -v c="${pi}" -v mc="${PSI_CPU_MAX}" -v mm="${PSI_MEM_MAX}" -v mi="${PSI_IO_MAX}" 'BEGIN{exit !(a<mc && b<mm && c<mi)}' || { echo "WAIT pressure (cpu ${pc}, memory ${pm}, io ${pi} avg10 at or above ${PSI_CPU_MAX}/${PSI_MEM_MAX}/${PSI_IO_MAX})"; return 0; }
  (( cpu < CPU_ADMIT_PCT )) || { echo "WAIT cpu ${cpu}% at or above ${CPU_ADMIT_PCT}%: no new heavy job (a new run needs sustained CPU below ${CPU_ADMIT_PCT}%)"; return 0; }
  (( mem >= MEM_MIN_MB + 1024 * resv )) || { echo "WAIT MemAvailable ${mem} MiB below ${MEM_MIN_MB} MiB (+1 GiB per reserved worker)"; return 0; }
  (( disk >= DISK_MIN_GB )) || { echo "WAIT free disk ${disk} GiB below ${DISK_MIN_GB}"; return 0; }
  local w="${req}"; (( w <= free )) || w="${free}"
  echo "ADMIT ${w}"
}
# Dispatch-time gate for the next shard of a run that ALREADY holds its reservation. The number of workers was decided once at admission; the gate never admits an extra worker and never
# kills anything. It re-checks the hard stops only: CPU above the stop threshold, significant PSI pressure (cpu/memory/io avg10 >= PSI_CPU_MAX/PSI_MEM_MAX/PSI_IO_MAX), low memory or disk. In addition, while
# ANY shard of THIS run is still running (dispatched and not finished, including one still preparing), a CPU utilisation at or above the admission threshold also waits (the run degrades toward one worker instead of scaling out under load).
# Arguments: cpu_pct mem_mb disk_gb psi_cpu psi_mem psi_io reserved_by_others own_running_shards
gate_decide() {
  local cpu="$1" mem="$2" disk="$3" pc="$4" pm="$5" pi="$6" resv="$7" own="$8" x
  for x in "${cpu}" "${mem}" "${disk}" "${resv}" "${own}"; do [[ "${x}" =~ ^[0-9]+$ ]] || { echo "WAIT resource data unavailable or unparsable (fail closed)"; return 0; }; done
  for x in "${pc}" "${pm}" "${pi}"; do is_num "${x}" || { echo "WAIT pressure data unavailable or unparsable (fail closed)"; return 0; }; done
  (( cpu <= CPU_STOP_PCT )) || { echo "WAIT cpu ${cpu}% above ${CPU_STOP_PCT}%"; return 0; }
  awk -v a="${pc}" -v b="${pm}" -v c="${pi}" -v mc="${PSI_CPU_MAX}" -v mm="${PSI_MEM_MAX}" -v mi="${PSI_IO_MAX}" 'BEGIN{exit !(a<mc && b<mm && c<mi)}' || { echo "WAIT pressure (cpu ${pc}, memory ${pm}, io ${pi} avg10 at or above ${PSI_CPU_MAX}/${PSI_MEM_MAX}/${PSI_IO_MAX})"; return 0; }
  (( own == 0 || cpu < CPU_ADMIT_PCT )) || { echo "WAIT cpu ${cpu}% at or above ${CPU_ADMIT_PCT}% while another shard of this run is running (degrading to one worker)"; return 0; }
  (( mem >= MEM_MIN_MB + 1024 * resv )) || { echo "WAIT MemAvailable ${mem} MiB below ${MEM_MIN_MB} MiB (+1 GiB per reserved worker)"; return 0; }
  (( disk >= DISK_MIN_GB )) || { echo "WAIT free disk ${disk} GiB below ${DISK_MIN_GB}"; return 0; }
  echo "ADMIT 1"
}
# The filter must be EXACTLY what pg-shard.js emits for this shard: the classes of `pg-shard.js classes` (plus SafetyGateTests in shard 1), each as
# FullyQualifiedName~Hasm.Database.IntegrationTests.<Class>. joined by '|'; nothing else (no compound or foreign terms). Arguments: filter [shard classes(newline separated)]
validate_filter() {
  local f="$1" shard="${2:-}" classes="${3:-}" got want
  [[ -n "${f//[[:space:]]/}" ]] || return 1
  [[ "${f}" =~ ^FullyQualifiedName~Hasm\.Database\.IntegrationTests\.[A-Za-z0-9_]+\.(\|FullyQualifiedName~Hasm\.Database\.IntegrationTests\.[A-Za-z0-9_]+\.)*$ ]] || return 1
  [[ -n "${shard}" ]] || return 0                           # format-only check (unit use)
  got="$(tr '|' '\n' <<<"${f}" | sed 's/^FullyQualifiedName~Hasm\.Database\.IntegrationTests\.//; s/\.$//' | sort -u)"
  want="$(printf '%s\n' "${classes}"; [[ "${shard}" == 1 ]] && echo SafetyGateTests || true)"; want="$(sed '/^$/d' <<<"${want}" | sort -u)"
  [[ -n "${want}" && "${got}" == "${want}" ]]
}
# Exactly one pg-integration.trx below <dir>, not older than <since_epoch>. Prints its path.
find_trx() {
  local dir="$1" since="$2" f n=0 found=""
  while IFS= read -r -d '' f; do n=$((n + 1)); found="${f}"; done < <(find "${dir}" -name pg-integration.trx -type f -print0 2>/dev/null)
  [[ "${n}" == 1 ]] || { echo "expected exactly one TRX under ${dir}, found ${n}" >&2; return 1; }
  [[ "$(stat -c %Y "${found}")" -ge "${since}" ]] || { echo "stale TRX ${found} (older than this shard run)" >&2; return 1; }
  echo "${found}"
}
# Reads a run.log: the worker must have run in a private namespace different from the host's, with loopback up and no listener before the cluster existed. Prints the namespace id.
isolation_ns() {
  local log="$1" line ns outer
  line="$(grep -m1 'isolated: private network namespace' "${log}" 2>/dev/null)" || { echo "no namespace line in ${log}" >&2; return 1; }
  ns="$(sed -n 's/.*namespace \(net:\[[0-9]*\]\) (outer \(net:\[[0-9]*\]\)).*/\1/p' <<<"${line}")"; outer="$(sed -n 's/.*(outer \(net:\[[0-9]*\]\)).*/\1/p' <<<"${line}")"
  [[ -n "${ns}" && -n "${outer}" && "${ns}" != "${outer}" ]] || { echo "worker namespace is not private in ${log}" >&2; return 1; }
  grep -q 'loopback up, no listening sockets before the cluster is created' "${log}" || { echo "no clean-start evidence in ${log}" >&2; return 1; }
  echo "${ns}"
}
# TSV lines "<shard> <start> <end> <ns>": two shards whose time windows overlap must have different namespaces.
check_overlap_isolation() {
  local f="$1" a_s a_b a_e a_n b_s b_b b_e b_n
  while read -r a_s a_b a_e a_n; do
    while read -r b_s b_b b_e b_n; do
      (( a_s < b_s )) || continue
      if (( a_b < b_e && b_b < a_e )) && [[ "${a_n}" == "${b_n}" ]]; then echo "shards ${a_s} and ${b_s} ran concurrently in the same namespace ${a_n}" >&2; return 1; fi
    done < "${f}"
  done < "${f}"
}
# Verdict label. Arguments: shards_total shards_run_csv all_ok(yes|no) verify_ok(yes|no|na) [local_evidence(yes|no)]
# A run of a commit that is not on origin/main (--trusted-ref) produced its harness and TRX evidence itself: it carries the LOCAL EVIDENCE qualifier.
verdict() {
  local total="$1" run="$2" ok="$3" ver="$4" loc="${5:-no}" n q=""
  [[ "${loc}" != yes ]] || q="LOCAL EVIDENCE: harness, TRX and registry produced by the tested commit; hosted CI is authoritative"
  [[ "${ok}" == yes ]] || { echo "FAIL: at least one shard failed (see results)"; return 1; }
  n="$(tr ',' '\n' <<<"${run}" | sort -un | grep -c .)"
  if [[ "${n}" == "${total}" && "${ver}" == yes ]]; then
    if [[ -n "${q}" ]]; then echo "FULL SUITE PASS (${q})"; else echo "FULL SUITE PASS (${total}/${total} shards, check-shard and aggregate verify)"; fi
    return 0
  fi
  if [[ "${n}" == "${total}" ]]; then echo "FAIL: all shards ran but the aggregate verify did not pass"; return 1; fi
  echo "SUBSET PASS (${q:+${q}; }shards ${run} of ${total}; NOT a full-suite result, the aggregate verify was not run)"
}
# Removes ONLY the worktrees listed in <owned_file>, never forced.
cleanup_owned() {
  local owned="$1" repo="$2" wt
  [[ -f "${owned}" ]] || return 0
  while IFS= read -r wt; do
    [[ -n "${wt}" && -d "${wt}" ]] || continue
    gitq -C "${repo}" worktree remove "${wt}" 2>/dev/null || log "worktree ${wt} not removed (not clean or in use); left in place"
  done < "${owned}"
}
# The repository must not carry anything that changes what an object id means.
refuse_unsafe_repo() {
  local repo="$1" common
  common="$(gitq -C "${repo}" rev-parse --path-format=absolute --git-common-dir)" || return 1
  [[ ! -e "${common}/info/grafts" ]] || { echo "refusing: ${common}/info/grafts exists" >&2; return 1; }
  # A shallow file is ACCEPTED on purpose: it can only hide parents (shrinking the set of commits that count as ancestors of origin/main), never add trust; this VM's clone is shallow.
  [[ ! -s "${common}/objects/info/alternates" ]] || { echo "refusing: object alternates are configured" >&2; return 1; }
  [[ -z "$(gitq -C "${repo}" for-each-ref refs/replace)" ]] || { echo "refusing: refs/replace/* exist" >&2; return 1; }
}
# Is <sha> equal to or an ancestor of <ref> (a ref of the private namespace)?
sha_trusted_by() { gitq -C "$1" merge-base --is-ancestor "$2" "$3" 2>/dev/null; }

# ----------------------------------------------------------------------------------------------- live probes
pid_start() { sed -n 's/.*) //p' "/proc/$1/stat" 2>/dev/null | awk '{print $20}'; }   # start time (field 22): PID plus start time identifies a process, a reused PID does not match
cpu_jiffies() { head -1 "${CLOUD_PROC}/stat" 2>/dev/null; }
cpu_pair_pct() {   # two /proc/stat lines -> utilisation percent; non-numeric -> 999 (refused)
  local -a a b; read -r -a a <<<"$1"; read -r -a b <<<"$2"
  local i t1=0 t2=0 x
  for x in "${a[@]:1:8}" "${b[@]:1:8}"; do [[ "${x}" =~ ^[0-9]+$ ]] || { echo 999; return; }; done
  (( ${#a[@]} >= 9 && ${#b[@]} >= 9 )) || { echo 999; return; }
  for x in "${a[@]:1:8}" "${b[@]:1:8}"; do (( ${#x} <= 16 && x <= 9007199254740992 )) || { echo 999; return; }; done   # absurd counters (above 2^53) fail closed
  for i in 1 2 3 4 5 6 7 8; do t1=$((t1 + a[i])); t2=$((t2 + b[i])); done
  (( t2 > t1 )) || { echo 999; return; }                    # counters frozen or going backwards: fail closed
  for i in 1 2 3 4 6 7 8; do (( b[i] >= a[i] )) || { echo 999; return; }; done   # any single counter going backwards (iowait, field 5, may legitimately dip) fails closed
  local pct=$(( 100 * ( (t2 - t1) - ( (b[4] + b[5]) - (a[4] + a[5]) ) ) / (t2 - t1) ))
  (( pct >= 0 && pct <= 100 )) || { echo 999; return; }
  echo "${pct}"
}
cpu_max_pct() {   # highest utilisation over CPU_SAMPLES consecutive intervals (sustained, not a single sample)
  local prev cur i p max=0
  prev="$(cpu_jiffies)"
  for ((i = 0; i < CPU_SAMPLES; i++)); do
    sleep "${CPU_INTERVAL}"; cur="$(cpu_jiffies)"; p="$(cpu_pair_pct "${prev}" "${cur}")"
    (( p <= max )) || max="${p}"; prev="${cur}"
  done
  echo "${max}"
}
psi10() { local v; v="$(sed -n 's/^some avg10=\([0-9.]*\).*/\1/p' "${CLOUD_PROC}/pressure/$1" 2>/dev/null | head -1)"; is_num "${v}" && echo "${v}" || echo NA; }
mem_mb() { awk '/^MemAvailable:/ {print int($2/1024)}' "${CLOUD_PROC}/meminfo" 2>/dev/null | head -1; }
disk_gb() { df -P -BG "${1:-/}" 2>/dev/null | awk 'NR==2 {gsub(/[^0-9]/, "", $4); print $4}'; }

state_dir_init() {   # root-owned 0700 directory created with mkdir; symlinks and foreign owners are refused
  [[ -e "${STATE_DIR}" || -L "${STATE_DIR}" ]] || mkdir -m 700 -p -- "${STATE_DIR}" || return 1
  [[ -d "${STATE_DIR}" && ! -L "${STATE_DIR}" && "$(stat -c '%u %a' "${STATE_DIR}")" == "$(id -u) 700" ]] || { echo "refusing state directory ${STATE_DIR} (must be a real directory, mode 700, owned by the current user)" >&2; return 1; }
}
# Reads the reservations of live processes (pid + start time must match) into LIVE (text) and RESV_ALL / RESV_OTHERS (worker counts; others = every pid except PPID_SELF).
read_reservations() {
  local pid st w
  LIVE="" RESV_ALL=0 RESV_OTHERS=0
  [[ -f "${ADMIT_STATE}" ]] || return 0
  while read -r pid st w; do
    [[ "${pid}" =~ ^[0-9]+$ && "${w}" =~ ^[0-9]+$ && -n "${st}" && "$(pid_start "${pid}")" == "${st}" ]] || continue
    LIVE+="${pid} ${st} ${w}"$'\n'; RESV_ALL=$((RESV_ALL + w)); [[ "${pid}" == "${PPID_SELF:-$$}" ]] || RESV_OTHERS=$((RESV_OTHERS + w))
  done < "${ADMIT_STATE}"
  return 0
}
decision_now() { admission_decide "$1" "$(cpu_max_pct)" "$(mem_mb)" "$(disk_gb /tmp)" "$(psi10 cpu)" "$(psi10 memory)" "$(psi10 io)" "$2"; }
# Atomic check-and-reserve: observation, decision and reservation happen under ONE exclusive flock. Prints the granted worker count; returns 1 when not admitted.
admit_try() {
  local req="$1" out me="${PPID_SELF:-$$}"
  state_dir_init || return 1
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  touch "${ADMIT_STATE}"; read_reservations; printf '%s' "${LIVE}" > "${ADMIT_STATE}"
  out="$(decision_now "${req}" "${RESV_ALL}")"
  if [[ "${out}" == ADMIT* ]]; then echo "${me} $(pid_start "${me}") ${out#ADMIT }" >> "${ADMIT_STATE}"; echo "${out#ADMIT }"; flock -u 7; exec 7>&-; return 0; fi
  log "admission: ${out}"; flock -u 7; exec 7>&-; return 1
}
# Dispatch-time gate for ONE more shard of a run that already holds its reservation: everything is observed again (cpu sustained, PSI, memory, disk); the run's own reservation is not counted.
admit_peek() {
  local out own="${1:-0}"
  state_dir_init || return 1
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  touch "${ADMIT_STATE}"; read_reservations
  out="$(gate_decide "$(cpu_max_pct)" "$(mem_mb)" "$(disk_gb /tmp)" "$(psi10 cpu)" "$(psi10 memory)" "$(psi10 io)" "${RESV_OTHERS}" "${own}")"
  flock -u 7; exec 7>&-
  [[ "${out}" == ADMIT* ]] || { log "dispatch gate: ${out}"; return 1; }
}
admit_release() {
  [[ -d "${STATE_DIR}" && -f "${ADMIT_STATE}" ]] || return 0
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  read_reservations
  { printf '%s' "${LIVE}" | awk -v me="${PPID_SELF:-$$}" '$1 != me'; } > "${ADMIT_STATE}.new" || true; mv -f "${ADMIT_STATE}.new" "${ADMIT_STATE}"
  flock -u 7; exec 7>&-
}
admit_swap() {   # hand this run's reservation to still-running harness processes (given as "pid:start ..."); used when cleanup had to be left undone
  local e
  [[ -d "${STATE_DIR}" ]] || return 0
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  read_reservations
  { printf '%s' "${LIVE}" | awk -v me="${PPID_SELF:-$$}" '$1 != me'; for e in "$@"; do echo "${e%%:*} ${e##*:} 1"; done; } > "${ADMIT_STATE}.new"; mv -f "${ADMIT_STATE}.new" "${ADMIT_STATE}"
  flock -u 7; exec 7>&-
}
wait_for() {   # wait_for <limit_seconds> <command...>: retries the command every POLL seconds, echoes its output
  local limit="$1" waited=0 g; shift
  until g="$("$@")"; do
    (( waited < limit )) || return 1
    sleep "${POLL}"; waited=$((waited + POLL))
  done
  echo "${g}"
}
# A shard job writes status/shard-N.starting before it launches its harness and status/shard-N.hpid right after; a TERM in between must not be missed: wait (bounded) for the pid files.
await_hpids() {
  local dir="$1" max="$2" f n waited=0 pending
  while :; do
    pending=0
    for f in "${dir}"/shard-*.starting; do [[ -e "${f}" ]] || continue; n="${f%.starting}"; [[ -e "${n}.hpid" ]] || pending=1; done
    (( pending == 1 && waited < max )) || return 0
    sleep 1; waited=$((waited + 1))
  done
}
# Shards of this run that are dispatched, still ALIVE and without a result (.rc). Aliveness is read from /proc (a finished but not yet reaped job is a zombie and does not count), so a job
# that died without writing its .rc can never hold the gate. The in-memory table PIDSLOT ("slot:shard" by job pid) is filled by the parent right after the fork, so a just-dispatched
# shard is always counted.
# L26b: a PID is also compared with its recorded start time (PIDSTART, /proc stat field 22), so a reused PID of an unrelated process never counts as the job.
declare -A PIDSTART=()
proc_start() { sed -n 's/^.*) //p' "/proc/$1/stat" 2>/dev/null | awk '{print $20}'; }
job_alive() {
  local st; st="$(sed -n 's/.*) \(.\).*/\1/p' "/proc/$1/stat" 2>/dev/null)"
  [[ -n "${st}" && "${st}" != Z && "${st}" != X ]] || return 1
  [[ -z "${PIDSTART[$1]:-}" || "$(proc_start "$1")" == "${PIDSTART[$1]}" ]]
}
own_running_count() {
  local m=0 p e
  for p in "${!PIDSLOT[@]}"; do e="${PIDSLOT[$p]}"; [[ -e "${RUN_DIR}/status/shard-${e##*:}.rc" ]] || { job_alive "${p}" && m=$((m + 1)); }; done
  echo "${m}"
}
# A job that is gone without a result is recorded as FAILED (rc synthesized): the run stops admitting shards and ends with a FAIL verdict.
reap_dead_jobs() {
  local p e n
  for p in "${!PIDSLOT[@]}"; do e="${PIDSLOT[$p]}"; n="${e##*:}"
    if [[ ! -e "${RUN_DIR}/status/shard-${n}.rc" ]] && ! job_alive "${p}" && [[ ! -e "${RUN_DIR}/status/shard-${n}.rc" ]]; then echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; ALL_OK=no; log "shard ${n}: its job (pid ${p}) died without a result; recorded as FAILED"; fi
  done
  return 0
}
dispatch_shard() {   # dispatch_shard <shard> <slot>
  local n="$1" slot="$2"
  : > "${RUN_DIR}/status/shard-${n}.starting"               # parent-side marker, before the fork
  FREE[$slot]=0
  shard_job "${n}" "${RUN_DIR}/worker${slot}" & PIDSLOT[$!]="${slot}:${n}"; PIDSTART[$!]="$(proc_start "$!")"
}
gate_try() { admit_peek "$(own_running_count)"; }
# While shards of THIS run are running, waiting is free (the run finishes them and goes on); the wait limit applies only when nothing of this run is running. Returns 1 on timeout, 2 when a job died without a result.
dispatch_gate() {
  local waited=0
  while :; do
    reap_dead_jobs; [[ "${ALL_OK}" == yes ]] || return 2   # a dead job: stop admitting shards
    gate_try >/dev/null && return 0
    if (( $(own_running_count) == 0 )); then (( waited < ${ADMIT_WAIT:-900} )) || return 1; waited=$((waited + POLL)); fi
    sleep "${POLL}"
  done
}
# every dispatched shard must have produced verified evidence (one isolation.tsv line each)
evidence_complete() { [[ "$(wc -l < "$1")" == "$2" ]]; }

[[ "${CLOUD_PG_SOURCE_ONLY:-}" == 1 ]] && return 0 2>/dev/null || true

# ----------------------------------------------------------------------------------------------- main
SHA="" SHARDS=8 WORKERS_REQ="${DEFAULT_WORKERS}" ONLY="" RUN_ID="" ATTEMPT=1 ADMIT_WAIT=900 KEEP=no TRUSTED_REF="" CLEANUP_RUN=""
while (( $# )); do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --sha) SHA="${2:-}"; shift 2 ;; --shards) SHARDS="${2:-}"; shift 2 ;; --workers) WORKERS_REQ="${2:-}"; shift 2 ;; --only-shards) ONLY="${2:-}"; shift 2 ;;
    --run-id) RUN_ID="${2:-}"; shift 2 ;; --attempt) ATTEMPT="${2:-}"; shift 2 ;; --admission-wait) ADMIT_WAIT="${2:-}"; shift 2 ;; --keep-worktrees) KEEP=yes; shift ;;
    --trusted-ref) TRUSTED_REF="${2:-}"; shift 2 ;; --cleanup-run) CLEANUP_RUN="${2:-}"; shift 2 ;;
    *) usage >&2; die "unknown argument $1" 2 ;;
  esac
done
[[ "$(id -u)" == 0 ]] || die "needs root (run-isolated.sh uses network namespaces)" 2
REPO="$(gitq rev-parse --show-toplevel)" || die "run this from a checkout of the HASM repository (the current directory decides the repository, so main's copy of this script can be run against any worktree)" 2
BASE="${CLOUD_PG_BASE:-/root/hasm-cloud-validate}"; install -d -m 700 "${BASE}"

# --cleanup-run: recovery after SIGKILL/crash for the wrapper's OWN run directory only (PID + start time ownership); a live runner or harness is never touched
if [[ -n "${CLEANUP_RUN}" ]]; then
  [[ "${CLEANUP_RUN}" =~ ^[1-9][0-9]*$ ]] || die "--cleanup-run needs a positive-integer run id" 2
  D="${BASE}/${CLEANUP_RUN}"; [[ -d "${D}" && ! -L "${D}" && -f "${D}/runner" ]] || die "no run directory with a runner record: ${D}" 2
  read -r rp rs < "${D}/runner"
  [[ -z "${rs}" || "$(pid_start "${rp}")" != "${rs}" ]] || die "the wrapper of run ${CLEANUP_RUN} (pid ${rp}) is still running; send TERM to that PID and let it clean up"
  for f in "${D}"/status/*.hpid; do
    [[ -e "${f}" ]] || continue; read -r hp hs < "${f}"
    [[ -z "${hs}" || "$(pid_start "${hp}")" != "${hs}" ]] || die "a harness of this run is still alive (pid ${hp}); wait for it or send TERM to that PID yourself; nothing was removed"
  done
  if [[ -f "${D}/build.pid" ]]; then read -r bp bs < "${D}/build.pid"; [[ -z "${bs}" || "$(pid_start "${bp}")" != "${bs}" ]] || die "a build of this run is still alive (pid ${bp}); send TERM to that PID yourself and retry; nothing was removed"; fi
  PPID_SELF="${rp}"; admit_release || true
  cleanup_owned "${D}/owned-worktrees.txt" "${REPO}"; log "run ${CLEANUP_RUN}: own worktrees removed where clean, reservation released"; exit 0
fi

[[ "${SHA}" =~ ^[0-9a-f]{40}$ ]] || die "--sha must be the full 40-hex commit" 2
[[ "${SHARDS}" =~ ^[1-9][0-9]*$ && "${ATTEMPT}" =~ ^[1-9][0-9]*$ && "${WORKERS_REQ}" =~ ^[1-9][0-9]*$ && "${ADMIT_WAIT}" =~ ^[0-9]+$ ]] || die "invalid numeric argument" 2
(( WORKERS_REQ <= MAX_WORKERS )) || die "--workers ${WORKERS_REQ} exceeds the approved maximum of ${MAX_WORKERS}" 2
[[ -z "${ONLY}" || "${ONLY}" =~ ^[0-9]+(,[0-9]+)*$ ]] || die "--only-shards must be a comma list" 2
[[ -z "${TRUSTED_REF}" || ( "${TRUSTED_REF}" =~ ^[A-Za-z0-9._/-]+$ && "${TRUSTED_REF}" != *..* && "${TRUSTED_REF}" != -* ) ]] || die "invalid --trusted-ref" 2
for c in git node dotnet flock unshare runuser awk setsid; do command -v "${c}" >/dev/null || die "${c} is required" 2; done

# 0. trust: fresh fetch into the private namespace, nothing local is believed -----------------------------------------------------------------
refuse_unsafe_repo "${REPO}" || die "unsafe repository state" 2
ORIGIN_URL="$(gitq -C "${REPO}" remote get-url origin)"
[[ "${ORIGIN_URL}" =~ ^(https://([^@/]*@)?github\.com/|git@github\.com:)salem2020s/hasm(\.git)?/?$ || "${CLOUD_PG_ALLOW_ANY_ORIGIN:-}" == 1 ]] || die "origin is not the HASM repository on GitHub (${ORIGIN_URL})" 2
SPECS=("+refs/heads/main:refs/hasm-cloud/trusted/main"); [[ -z "${TRUSTED_REF}" ]] || SPECS+=("+refs/heads/${TRUSTED_REF}:refs/hasm-cloud/trusted/ref")
gitq -C "${REPO}" fetch -q --no-tags --no-write-fetch-head origin "${SPECS[@]}" || die "fetch of origin main${TRUSTED_REF:+ and ${TRUSTED_REF}} failed" 2
refuse_unsafe_repo "${REPO}" || die "unsafe repository state after fetch" 2
gitq -C "${REPO}" cat-file -e "${SHA}^{commit}" 2>/dev/null || die "commit ${SHA} is not in this repository after a fresh fetch (it is not reachable from origin/main${TRUSTED_REF:+ or ${TRUSTED_REF}})" 2
LOCAL_EVIDENCE=no
if sha_trusted_by "${REPO}" "${SHA}" refs/hasm-cloud/trusted/main; then TRUST_WHY="ancestor-or-equal of freshly fetched origin/main"
elif [[ -n "${TRUSTED_REF}" ]] && sha_trusted_by "${REPO}" "${SHA}" refs/hasm-cloud/trusted/ref; then
  TRUST_WHY="ancestor-or-equal of the lead-named trusted ref ${TRUSTED_REF}"; LOCAL_EVIDENCE=yes
  log "NOTICE: --trusted-ref is lead-only by instruction (this tool cannot know its caller); the result will carry the LOCAL EVIDENCE label"
else die "commit ${SHA} is neither on origin/main nor on the lead-named --trusted-ref: refusing (local branches and remote-tracking refs are not believed)" 2; fi
TREE="$(gitq -C "${REPO}" rev-parse "${SHA}^{tree}")"
TOOLS_SHA="$(gitq -C "${REPO}" rev-parse 'refs/hasm-cloud/trusted/main^{commit}')"   # the grading tools ALWAYS come from the freshly fetched origin/main
log "testing commit ${SHA}, tree ${TREE} (${TRUST_WHY}); verification tools from origin/main ${TOOLS_SHA}"

RUN_ID="${RUN_ID:-$(date +%s)}"; [[ "${RUN_ID}" =~ ^[1-9][0-9]*$ ]] || die "--run-id must be a positive integer (pg-shard.js requires it)" 2
RUN_DIR="${BASE}/${RUN_ID}"; mkdir -m 700 "${RUN_DIR}" || die "run directory ${RUN_DIR} already exists (never reuse results of another attempt)" 2
RES="${RUN_DIR}/results"; mkdir -m 700 "${RES}" "${RUN_DIR}/raw" "${RUN_DIR}/status" "${RUN_DIR}/home"
OWNED="${RUN_DIR}/owned-worktrees.txt"; : > "${OWNED}"; : > "${RUN_DIR}/isolation.tsv"
PPID_SELF=$$; echo "$$ $(pid_start $$)" > "${RUN_DIR}/runner"

declare -A PIDSLOT=(); BUILD_PID=""
harness_alive() { local hp hs f; for f in "${RUN_DIR}"/status/*.hpid; do [[ -e "${f}" ]] || continue; read -r hp hs < "${f}" || true; [[ -n "${hs:-}" && "$(pid_start "${hp}")" == "${hs}" ]] && return 0; done; return 1; }
on_exit() {
  local rc=$? f hp hs p waited=0 live=()
  trap '' INT TERM HUP
  : > "${RUN_DIR}/stop"                                     # no shard may start its harness after this point
  await_hpids "${RUN_DIR}/status" 5
  [[ -z "${BUILD_PID}" ]] || { kill -TERM -- "-${BUILD_PID}" 2>/dev/null || true; wait "${BUILD_PID}" 2>/dev/null || true; }
  for f in "${RUN_DIR}"/status/*.hpid; do
    [[ -e "${f}" ]] || continue; read -r hp hs < "${f}" || true
    if [[ -n "${hs:-}" && "$(pid_start "${hp}")" == "${hs}" ]]; then kill -TERM -- "-${hp}" 2>/dev/null || true; fi   # own harness process groups only; run-isolated.sh cleans its own cluster on TERM
  done
  while harness_alive && (( waited < TERM_WAIT )); do sleep 1; waited=$((waited + 1)); done
  if harness_alive; then
    for f in "${RUN_DIR}"/status/*.hpid; do read -r hp hs < "${f}" || true; [[ -n "${hs:-}" && "$(pid_start "${hp}")" == "${hs}" ]] && live+=("${hp}:${hs}"); done
    log "a harness is still running after ${TERM_WAIT}s (${live[*]}); worktrees are left in place and the reservation is handed to the harness PIDs; later: cloud-validate.sh --cleanup-run ${RUN_ID}"
    admit_swap "${live[@]}" || true
  else
    for p in "${!PIDSLOT[@]}"; do wait "${p}" 2>/dev/null || true; done
    admit_release || true
    [[ "${KEEP}" == yes ]] || cleanup_owned "${OWNED}" "${REPO}"
  fi
  exit "${rc}"
}
trap on_exit EXIT; trap 'exit 130' INT TERM HUP

# 1. admission (atomic reservation) ---------------------------------------------------------------------------------------------------------
WORKERS="$(wait_for "${ADMIT_WAIT}" admit_try "${WORKERS_REQ}")" || die_nv "not quiet: admission refused for ${ADMIT_WAIT}s (sustained CPU < ${CPU_ADMIT_PCT}%, MemAvailable >= ${MEM_MIN_MB} MiB, >= ${DISK_MIN_GB} GiB disk, no PSI pressure, PSI data present)" 3
log "admitted with ${WORKERS} worker(s)"

# 2. TRUSTED tools checkout, worktrees of the EXACT commit (one per worker), serial locked builds ------------------------------------------------
TRUSTED="${RUN_DIR}/trusted"
gitq -C "${REPO}" worktree add --detach "${TRUSTED}" "${TOOLS_SHA}" -q || die "cannot create the trusted tools checkout"; echo "${TRUSTED}" >> "${OWNED}"
for w in $(seq 1 "${WORKERS}"); do
  wt="${RUN_DIR}/worker${w}"
  gitq -C "${REPO}" worktree add --detach "${wt}" "${SHA}" -q || die "cannot create worktree ${wt}"; echo "${wt}" >> "${OWNED}"
  [[ "$(gitq -C "${wt}" rev-parse HEAD)" == "${SHA}" && "$(gitq -C "${wt}" rev-parse 'HEAD^{tree}')" == "${TREE}" ]] || die "worktree ${wt} is not exactly commit ${SHA} / tree ${TREE}"
done
REGISTRY="${RUN_DIR}/worker1/.github/workflows/backend.yml"
[[ -f "${REGISTRY}" && "$(gitq -C "${REPO}" show "${SHA}:.github/workflows/backend.yml" | sha256sum)" == "$(sha256sum < "${REGISTRY}")" ]] || die "registry of the worktree differs from backend.yml of ${SHA}"
DOTNET_DIR="$(dirname "$(readlink -f "$(command -v dotnet)")")"; NODE_DIR="$(dirname "$(command -v node)")"
SAFE_PATH="$(dirname "$(command -v dotnet)"):${DOTNET_DIR}:${NODE_DIR}:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
PROXY_ARGS=(); for v in HTTP_PROXY HTTPS_PROXY NO_PROXY http_proxy https_proxy no_proxy SSL_CERT_FILE; do [[ -z "${!v:-}" ]] || PROXY_ARGS+=("${v}=${!v}"); done
state_dir_init || die "state directory refused"
build_start=$(date +%s)
for w in $(seq 1 "${WORKERS}"); do
  s=$(date +%s)
  # build: clean HOME, no tokens; only proxy settings for restore; own session so a forwarded signal reaches flock and dotnet together
  setsid flock "${BUILD_LOCK}" env -i HOME="${RUN_DIR}/home" PATH="${SAFE_PATH}" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_HOME="${RUN_DIR}/home" NUGET_PACKAGES="${NUGET_PACKAGES:-/root/.nuget/packages}" "${PROXY_ARGS[@]}" \
    dotnet build "${RUN_DIR}/worker${w}/src/backend/Hasm.slnx" -c Release --nologo -v q --disable-build-servers > "${RUN_DIR}/build${w}.log" 2>&1 &
  BUILD_PID=$!; echo "${BUILD_PID} $(pid_start "${BUILD_PID}")" > "${RUN_DIR}/build.pid"
  wait "${BUILD_PID}" || die "build of worker${w} failed (see ${RUN_DIR}/build${w}.log)"; BUILD_PID=""; rm -f "${RUN_DIR}/build.pid"
  log "built worker${w} in $(( $(date +%s) - s )) s"
done
log "all builds done in $(( $(date +%s) - build_start )) s (serial, under ${BUILD_LOCK})"

# 3. queue of shards -------------------------------------------------------------------------------------------------------------------------
safe_env() { env -i HOME=/root USER=root LOGNAME=root PATH="${SAFE_PATH}" HASM_PG_BIN=/usr/lib/postgresql/16/bin HASM_ISO_WORKERS="${WORKERS}" HASM_REQUIRE_PG_TESTS=1 HASM_REQUIRE_PG_ROLE_TESTS=1 "$@"; }
shard_tool() { ( cd "${TRUSTED}" && safe_env node tools/verify/pg-shard.js "$@" --registry "${REGISTRY}" ); }   # trusted code, registry of the tested commit

shard_job() {   # background subshell; writes status/shard-N.rc; the harness runs in its OWN session so a terminal signal reaches only the wrapper, which forwards it deliberately
  trap ':' INT HUP TERM
  local n="$1" wt="$2" f cl start end trx ns hp rc rcf="${RUN_DIR}/status/shard-${n}.rc" stf="${RUN_DIR}/status/shard-${n}.starting"
  [[ -z "${CLOUD_PG_FORK_DELAY:-}" ]] || sleep "${CLOUD_PG_FORK_DELAY}"   # test-only: widens the window between the fork and the job's first action
  f="$(shard_tool filter --shard "${n}" --of "${SHARDS}")" && cl="$(shard_tool classes --shard "${n}" --of "${SHARDS}")" || { rm -f "${stf}"; echo 1 > "${rcf}"; echo "shard ${n}: filter/classes step failed" >&2; return 1; }
  validate_filter "${f}" "${n}" "${cl}" || { rm -f "${stf}"; echo 1 > "${rcf}"; echo "shard ${n}: refusing an empty, compound or foreign filter" >&2; return 1; }
  [[ ! -e "${RUN_DIR}/stop" ]] || { rm -f "${stf}"; echo 1 > "${rcf}"; echo "shard ${n}: not started, the run is being stopped" >&2; return 1; }
  start=$(date +%s)
  setsid env -i HOME=/root USER=root LOGNAME=root PATH="${SAFE_PATH}" HASM_PG_BIN=/usr/lib/postgresql/16/bin HASM_ISO_WORKERS="${WORKERS}" HASM_REQUIRE_PG_TESTS=1 HASM_REQUIRE_PG_ROLE_TESTS=1 \
    HASM_ISO_RESULTS="${RUN_DIR}/raw/shard-${n}" "${wt}/scripts/test-pg/run-isolated.sh" "${wt}" --filter "${f}" > "${RUN_DIR}/shard-${n}.out" 2>&1 &
  hp=$!; [[ -z "${CLOUD_PG_HPID_DELAY:-}" ]] || sleep "${CLOUD_PG_HPID_DELAY}"   # test-only: widens the window between the harness start and its pid record
  echo "${hp} $(pid_start "${hp}")" > "${RUN_DIR}/status/shard-${n}.hpid"
  while :; do wait "${hp}" && rc=0 || rc=$?; kill -0 "${hp}" 2>/dev/null || break; done
  (( rc == 0 )) || { echo 1 > "${rcf}"; echo "shard ${n}: run-isolated.sh failed (see ${RUN_DIR}/shard-${n}.out)" >&2; return 1; }
  end=$(date +%s)
  trx="$(find_trx "${RUN_DIR}/raw/shard-${n}" "${start}")" || { echo 1 > "${rcf}"; return 1; }
  ns="$(isolation_ns "$(dirname "${trx}")/run.log")" || { echo 1 > "${rcf}"; return 1; }
  cp -f "${trx}" "${RES}/shard-${n}.trx"
  shard_tool check-shard --shard "${n}" --of "${SHARDS}" --trx "${RES}/shard-${n}.trx" --out "${RES}/shard-${n}.json" --run-id "${RUN_ID}" --attempt "${ATTEMPT}" --sha "${SHA}" \
    > "${RUN_DIR}/check-${n}.out" 2>&1 || { echo 1 > "${rcf}"; echo "shard ${n}: check-shard failed (see ${RUN_DIR}/check-${n}.out)" >&2; return 1; }
  echo "${n} ${start} ${end} ${ns}" >> "${RUN_DIR}/isolation.tsv"
  echo 0 > "${rcf}"
}

if [[ -n "${ONLY}" ]]; then IFS=, read -r -a LIST <<<"${ONLY}"; else mapfile -t LIST < <(seq 1 "${SHARDS}"); fi
for n in "${LIST[@]}"; do (( n >= 1 && n <= SHARDS )) || die "shard ${n} is outside 1..${SHARDS}" 2; done
[[ "$(printf '%s\n' "${LIST[@]}" | sort -n | uniq -d | wc -l)" == 0 ]] || die "--only-shards lists a shard twice" 2
FULL_CANDIDATE=no; (( ${#LIST[@]} == SHARDS )) && FULL_CANDIDATE=yes   # naming every shard is a full run and gets the aggregate verify
declare -A FREE=(); for w in $(seq 1 "${WORKERS}"); do FREE[$w]=1; done
ALL_OK=yes; FAIL_REASON=""; GATE_TIMEOUT=""; DISPATCHED=()
finish_entry() {   # a job is over: free its slot; no .rc or a non-zero .rc means FAILED
  local k="$1" e="${PIDSLOT[$1]:-}"
  [[ -n "${e}" ]] || return 0
  FREE[${e%%:*}]=1
  [[ -e "${RUN_DIR}/status/shard-${e##*:}.rc" ]] || echo 1 > "${RUN_DIR}/status/shard-${e##*:}.rc"
  [[ "$(cat "${RUN_DIR}/status/shard-${e##*:}.rc" 2>/dev/null)" == 0 ]] || ALL_OK=no
  unset "PIDSLOT[$k]" "PIDSTART[$k]"
}
reap_one() {
  local p="" k
  wait -n -p p 2>/dev/null || true
  if [[ -n "${p:-}" ]]; then finish_entry "${p}"
  else for k in "${!PIDSLOT[@]}"; do job_alive "${k}" || finish_entry "${k}"; done; sleep 0.2; fi   # bash may already have reaped a killed job
  return 0
}
for n in "${LIST[@]}"; do
  [[ "${ALL_OK}" == yes ]] || break                          # fail fast: no new shard after a failure; running shards finish normally
  slot=""; while [[ -z "${slot}" ]]; do for w in "${!FREE[@]}"; do [[ "${FREE[$w]}" == 1 ]] && { slot="${w}"; break; }; done; [[ -n "${slot}" ]] || reap_one; done
  [[ "${ALL_OK}" == yes ]] || break
  dispatch_gate && gate_rc=0 || gate_rc=$?
  if (( gate_rc == 2 )); then FAIL_REASON="a shard job died without a result; no further shard was admitted"; break; fi
  if (( gate_rc == 1 )); then GATE_TIMEOUT="the dispatch gate stayed closed for ${ADMIT_WAIT}s before shard ${n} (machine load or pressure, nothing of this run was running; no shard failed)"; break; fi   # everything is observed again immediately before EVERY dispatch
  dispatch_shard "${n}" "${slot}"; DISPATCHED+=("${n}")
  log "shard ${n}/${SHARDS} dispatched on worker${slot} (pid $!)"
done
while (( ${#PIDSLOT[@]} )); do reap_one; done

# 4. verdict ---------------------------------------------------------------------------------------------------------------------------------
RUN_CSV="$(IFS=,; echo "${DISPATCHED[*]}")"; VER=na
if [[ "${ALL_OK}" == yes ]]; then check_overlap_isolation "${RUN_DIR}/isolation.tsv" || ALL_OK=no; fi
evidence_complete "${RUN_DIR}/isolation.tsv" "${#DISPATCHED[@]}" || ALL_OK=no
if [[ "${ALL_OK}" == yes && "${FULL_CANDIDATE}" == yes && -z "${GATE_TIMEOUT}" ]]; then
  if ( cd "${TRUSTED}" && safe_env node tools/verify/pg-shard.js verify --dir "${RES}" --of "${SHARDS}" --run-id "${RUN_ID}" --attempt "${ATTEMPT}" --sha "${SHA}" --registry "${REGISTRY}" ) > "${RUN_DIR}/verify.out" 2>&1; then VER=yes; else VER=no; fi
fi
if [[ -n "${FAIL_REASON}" ]]; then V="FAIL: ${FAIL_REASON}"; rc=1
elif [[ "${ALL_OK}" == yes && -n "${GATE_TIMEOUT}" ]]; then V="NOT VERIFIED: ${GATE_TIMEOUT}; shards run and verified: ${RUN_CSV:-none}; the remaining shards were NOT RUN (this is not a pass and not a test failure)"; rc=4
else V="$(verdict "${SHARDS}" "${RUN_CSV}" "${ALL_OK}" "${VER}" "${LOCAL_EVIDENCE}")" && rc=0 || rc=1; fi
echo "${V}"; echo "evidence: ${RUN_DIR} (tree ${TREE}; shard-N.trx and shard-N.json under results/, raw TRX, run.log and postgres.log under raw/)"
exit "${rc}"
