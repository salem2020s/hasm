#!/usr/bin/env bash
# Cloud PostgreSQL validation of ONE exact commit, sharded over at most two isolated workers (docs/CLOUD-PG-VALIDATION.md). Uses only the existing harness:
# scripts/test-pg/run-isolated.sh (private network namespace + private cluster per run, WITHOUT --build), tools/verify/pg-shard.js (filter, check-shard, verify), pg-shard-weights.json.
#
# Usage: scripts/test-pg/cloud-validate.sh --sha <40-hex> [--shards N=8] [--workers 1|2 (default 2, admission may lower it)] [--only-shards 1,3] [--run-id POSITIVE-INTEGER] [--attempt N=1]
#                                           [--admission-wait SECONDS=900] [--keep-worktrees]
# Prints exactly one verdict: "FULL SUITE PASS" (all shards, per-shard check-shard, aggregate verify), "SUBSET PASS (...)" (never a full-suite result) or "FAIL: ...". Exit 0 only on a pass.
# Trust: the legacy harness executes the worktree's scripts and test code AS ROOT. Therefore only a commit that is already contained in a remote-tracking branch of THIS repository is
# accepted, the worktrees are fresh detached checkouts of exactly that commit, and every child runs under `env -i` (no tokens, no inherited PG*/HASM_* settings). A network namespace is
# not a privilege sandbox; do not point this at agent-writable or unreviewed code.
# Heavy-resource policy: ONE Linux heavy-build lock (/tmp/hasm-cloud-heavy-build.lock, serial builds), atomic admission (one flock-protected check-and-reserve), the shared run-isolated
# capacity tokens (/tmp/hasm-iso-capacity), zero idle clusters (a cluster exists only inside a run-isolated.sh run). Running tests are never killed because of pressure; only this run's
# own processes are ever signalled, by PID. Nothing is touched that this run did not create.
set -euo pipefail

CLOUD_STATE_DIR="${CLOUD_PG_STATE_DIR:-/tmp}"
CLOUD_PROC="${CLOUD_PG_PROC:-/proc}"                       # overridable for tests only (fake /proc files)
ADMIT_LOCK="${CLOUD_STATE_DIR}/hasm-cloud-admission.lock"
ADMIT_STATE="${CLOUD_STATE_DIR}/hasm-cloud-admission.state"
BUILD_LOCK="${CLOUD_PG_BUILD_LOCK:-/tmp/hasm-cloud-heavy-build.lock}"
MAX_WORKERS=2                                              # validated on the 4-vCPU Cloud VM (3 was not measured as useful; the harness hard maximum is 3)
CPU_ADMIT_PCT=65 CPU_STOP_PCT=85 MEM_MIN_MB=4096 DISK_MIN_GB=20 PSI_MAX=10

log() { echo "cloud-validate: $*" >&2; }
die() { echo "FAIL: $1" >&2; exit "${2:-1}"; }

# ---------------------------------------------------------------------------------------------------- pure helpers (unit-tested)
# Prints "ADMIT <workers>" or "WAIT <reason>". Arguments: requested_workers cpu_pct mem_avail_mb disk_free_gb psi_cpu psi_mem psi_io reserved_by_others
admission_decide() {
  local req="$1" cpu="$2" mem="$3" disk="$4" pc="$5" pm="$6" pi="$7" resv="$8"
  local free=$(( MAX_WORKERS - resv ))
  (( free >= 1 )) || { echo "WAIT worker capacity reserved by other runs (${resv}/${MAX_WORKERS})"; return 0; }
  (( cpu <= CPU_STOP_PCT )) || { echo "WAIT cpu ${cpu}% above ${CPU_STOP_PCT}%"; return 0; }
  awk -v a="${pc}" -v b="${pm}" -v c="${pi}" -v m="${PSI_MAX}" 'BEGIN{exit !(a<m && b<m && c<m)}' || { echo "WAIT pressure (cpu ${pc}, memory ${pm}, io ${pi} avg10 >= ${PSI_MAX})"; return 0; }
  (( mem >= MEM_MIN_MB + 1024 * resv )) || { echo "WAIT MemAvailable ${mem} MiB too low"; return 0; }
  (( disk >= DISK_MIN_GB )) || { echo "WAIT free disk ${disk} GiB below ${DISK_MIN_GB}"; return 0; }
  local w="${req}"; (( w <= free )) || w="${free}"
  (( cpu <= CPU_ADMIT_PCT )) || w=1                         # between 65 and 85 percent: no scale-out
  echo "ADMIT ${w}"
}
# A filter is acceptable only when it is non-empty and names classes of the integration assembly (an empty VSTest filter would run everything or foreign tests).
validate_filter() {
  local f="$1"
  [[ -n "${f//[[:space:]]/}" ]] || return 1
  [[ "${f}" == *"FullyQualifiedName~Hasm.Database.IntegrationTests."* ]]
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
  local f="$1" a b
  while read -r a_s a_b a_e a_n; do
    while read -r b_s b_b b_e b_n; do
      [[ "${a_s}" < "${b_s}" ]] || continue
      if (( a_b < b_e && b_b < a_e )) && [[ "${a_n}" == "${b_n}" ]]; then echo "shards ${a_s} and ${b_s} ran concurrently in the same namespace ${a_n}" >&2; return 1; fi
    done < "${f}"
  done < "${f}"
}
# Verdict label. Arguments: shards_total shards_run_csv all_ok(yes|no) verify_ok(yes|no|na)
verdict() {
  local total="$1" run="$2" ok="$3" ver="$4" n
  [[ "${ok}" == yes ]] || { echo "FAIL: at least one shard failed (see results)"; return 1; }
  n="$(tr ',' '\n' <<<"${run}" | grep -c .)"
  if [[ "${n}" == "${total}" && "${ver}" == yes ]]; then echo "FULL SUITE PASS (${total}/${total} shards, check-shard and aggregate verify)"; return 0; fi
  if [[ "${n}" == "${total}" ]]; then echo "FAIL: all shards ran but the aggregate verify did not pass"; return 1; fi
  echo "SUBSET PASS (shards ${run} of ${total}; NOT a full-suite result, the aggregate verify was not run)"
}
# Removes ONLY the worktrees listed in <owned_file> (created by this run), never forced, and only when no run-isolated.sh of this run is still alive.
cleanup_owned() {
  local owned="$1" repo="$2" wt
  [[ -f "${owned}" ]] || return 0
  while IFS= read -r wt; do
    [[ -n "${wt}" && -d "${wt}" ]] || continue
    git -C "${repo}" worktree remove "${wt}" 2>/dev/null || log "worktree ${wt} not removed (not clean or in use); left in place"
  done < "${owned}"
}

# ---------------------------------------------------------------------------------------------------- live probes
cpu_pct() {   # utilisation over 2 s from /proc/stat (utilisation is not pressure; both are checked)
  local a b i1 t1 i2 t2
  read -r -a a < <(head -1 "${CLOUD_PROC}/stat"); sleep 2; read -r -a b < <(head -1 "${CLOUD_PROC}/stat")
  i1=$(( a[4] + a[5] )); t1=0; for x in "${a[@]:1:8}"; do t1=$((t1 + x)); done
  i2=$(( b[4] + b[5] )); t2=0; for x in "${b[@]:1:8}"; do t2=$((t2 + x)); done
  (( t2 > t1 )) || { echo 0; return; }
  echo $(( 100 * ( (t2 - t1) - (i2 - i1) ) / (t2 - t1) ))
}
psi10() { sed -n 's/^some avg10=\([0-9.]*\).*/\1/p' "${CLOUD_PROC}/pressure/$1" 2>/dev/null | head -1 || echo 0; }
mem_mb() { awk '/^MemAvailable:/ {print int($2/1024)}' "${CLOUD_PROC}/meminfo"; }
disk_gb() { df -P -BG "${1:-/}" | awk 'NR==2 {gsub(/[^0-9]/, "", $4); print $4}'; }

# Atomic check-and-reserve: the observation, the decision and the reservation happen under ONE exclusive flock, so two agents cannot admit from the same observation.
# Reservations of dead PIDs are dropped. Prints the granted worker count; returns 1 when not admitted.
admit_try() {
  local req="$1" out
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  touch "${ADMIT_STATE}"
  local live="" resv=0 pid w
  while read -r pid w; do [[ "${pid}" =~ ^[0-9]+$ ]] && kill -0 "${pid}" 2>/dev/null && { live+="${pid} ${w}"$'\n'; resv=$((resv + w)); }; done < "${ADMIT_STATE}"
  printf '%s' "${live}" > "${ADMIT_STATE}"
  out="$(admission_decide "${req}" "$(cpu_pct)" "$(mem_mb)" "$(disk_gb /tmp)" "$(psi10 cpu)" "$(psi10 memory)" "$(psi10 io)" "${resv}")"
  if [[ "${out}" == ADMIT* ]]; then echo "${PPID_SELF:-$$} ${out#ADMIT }" >> "${ADMIT_STATE}"; echo "${out#ADMIT }"; flock -u 7; exec 7>&-; return 0; fi
  log "admission: ${out}"; flock -u 7; exec 7>&-; return 1
}
admit_release() {
  [[ -e "${ADMIT_LOCK}" ]] || return 0
  exec 7>>"${ADMIT_LOCK}"; flock -x 7
  if [[ -f "${ADMIT_STATE}" ]]; then grep -v "^${PPID_SELF:-$$} " "${ADMIT_STATE}" > "${ADMIT_STATE}.new" || true; mv -f "${ADMIT_STATE}.new" "${ADMIT_STATE}"; fi
  flock -u 7; exec 7>&-
}
admit_wait() {   # bounded wait; returns the granted workers
  local req="$1" limit="$2" waited=0 g
  until g="$(admit_try "${req}")"; do
    (( waited < limit )) || return 1
    sleep 15; waited=$((waited + 15))
  done
  echo "${g}"
}

[[ "${CLOUD_PG_SOURCE_ONLY:-}" == 1 ]] && return 0 2>/dev/null || true

# ---------------------------------------------------------------------------------------------------- main
SHA="" SHARDS=8 WORKERS_REQ=2 ONLY="" RUN_ID="" ATTEMPT=1 ADMIT_WAIT=900 KEEP=no
while (( $# )); do
  case "$1" in
    --sha) SHA="${2:-}"; shift 2 ;; --shards) SHARDS="${2:-}"; shift 2 ;; --workers) WORKERS_REQ="${2:-}"; shift 2 ;; --only-shards) ONLY="${2:-}"; shift 2 ;;
    --run-id) RUN_ID="${2:-}"; shift 2 ;; --attempt) ATTEMPT="${2:-}"; shift 2 ;; --admission-wait) ADMIT_WAIT="${2:-}"; shift 2 ;; --keep-worktrees) KEEP=yes; shift ;;
    *) die "unknown argument $1" 2 ;;
  esac
done
[[ "${SHA}" =~ ^[0-9a-f]{40}$ ]] || die "--sha must be the full 40-hex commit" 2
[[ "${SHARDS}" =~ ^[1-9][0-9]*$ && "${ATTEMPT}" =~ ^[1-9][0-9]*$ && "${WORKERS_REQ}" =~ ^[12]$ && "${ADMIT_WAIT}" =~ ^[0-9]+$ ]] || die "invalid numeric argument" 2
[[ -z "${ONLY}" || "${ONLY}" =~ ^[0-9]+(,[0-9]+)*$ ]] || die "--only-shards must be a comma list" 2
[[ "$(id -u)" == 0 ]] || die "needs root (run-isolated.sh uses network namespaces)" 2
for c in git node dotnet flock unshare runuser awk; do command -v "${c}" >/dev/null || die "${c} is required" 2; done
REPO="$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse --show-toplevel)"
git -C "${REPO}" cat-file -e "${SHA}^{commit}" 2>/dev/null || die "commit ${SHA} is not in this repository (fetch it first)" 2
[[ -n "$(git -C "${REPO}" branch -r --contains "${SHA}" 2>/dev/null)" ]] || die "commit ${SHA} is not contained in any remote-tracking branch: refusing to execute unreviewed code as root" 2
RUN_ID="${RUN_ID:-$(date +%s)}"; [[ "${RUN_ID}" =~ ^[1-9][0-9]*$ ]] || die "--run-id must be a positive integer (pg-shard.js requires it)" 2
BASE="${CLOUD_PG_BASE:-/root/hasm-cloud-validate}"; install -d -m 700 "${BASE}"
RUN_DIR="${BASE}/${RUN_ID}"; mkdir -m 700 "${RUN_DIR}" || die "run directory ${RUN_DIR} already exists (never reuse results of another attempt)" 2
RES="${RUN_DIR}/results"; mkdir -m 700 "${RES}" "${RUN_DIR}/raw" "${RUN_DIR}/status"
OWNED="${RUN_DIR}/owned-worktrees.txt"; : > "${OWNED}"; : > "${RUN_DIR}/isolation.tsv"
PPID_SELF=$$

declare -A PIDSLOT=()
on_exit() {
  local rc=$?
  for p in "${!PIDSLOT[@]}"; do kill -0 "${p}" 2>/dev/null && kill -TERM "${p}" 2>/dev/null || true; done   # own children only; run-isolated.sh cleans its cluster itself
  for p in "${!PIDSLOT[@]}"; do wait "${p}" 2>/dev/null || true; done
  admit_release || true
  [[ "${KEEP}" == yes ]] || cleanup_owned "${OWNED}" "${REPO}"
  exit "${rc}"
}
trap on_exit EXIT; trap 'exit 130' INT TERM HUP

# 1. admission (atomic reservation) --------------------------------------------------------------------------
WORKERS="$(admit_wait "${WORKERS_REQ}" "${ADMIT_WAIT}")" || die "not quiet: admission refused for ${ADMIT_WAIT}s (CPU < ${CPU_ADMIT_PCT}% sustained, MemAvailable >= 4 GiB, >= ${DISK_MIN_GB} GiB disk, no PSI pressure)" 3
log "admitted with ${WORKERS} worker(s)"

# 2. worktrees of the EXACT commit, one per worker, never shared; serial locked builds -------------------------
for w in $(seq 1 "${WORKERS}"); do
  wt="${RUN_DIR}/worker${w}"
  git -C "${REPO}" worktree add --detach "${wt}" "${SHA}" -q || die "cannot create worktree ${wt}"
  echo "${wt}" >> "${OWNED}"
  [[ "$(git -C "${wt}" rev-parse HEAD)" == "${SHA}" ]] || die "worktree ${wt} is not at ${SHA}"
done
build_start=$(date +%s)
for w in $(seq 1 "${WORKERS}"); do
  s=$(date +%s)
  flock "${BUILD_LOCK}" dotnet build "${RUN_DIR}/worker${w}/src/backend/Hasm.slnx" -c Release --nologo -v q --disable-build-servers > "${RUN_DIR}/build${w}.log" 2>&1 \
    || die "build of worker${w} failed (see ${RUN_DIR}/build${w}.log)"
  log "built worker${w} in $(( $(date +%s) - s )) s"
done
log "all builds done in $(( $(date +%s) - build_start )) s (serial, under ${BUILD_LOCK})"

# 3. queue of shards ----------------------------------------------------------------------------------------
DOTNET_DIR="$(dirname "$(readlink -f "$(command -v dotnet)")")"; NODE_DIR="$(dirname "$(command -v node)")"
SAFE_PATH="$(dirname "$(command -v dotnet)"):${DOTNET_DIR}:${NODE_DIR}:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
safe_env() { env -i HOME=/root USER=root LOGNAME=root PATH="${SAFE_PATH}" HASM_PG_BIN=/usr/lib/postgresql/16/bin HASM_ISO_WORKERS="${WORKERS}" HASM_REQUIRE_PG_TESTS=1 HASM_REQUIRE_PG_ROLE_TESTS=1 "$@"; }

shard_job() {   # runs in a background subshell; writes status/shard-N.rc; never touches another run's files
  local n="$1" wt="$2" f start end trx ns
  f="$(cd "${wt}" && safe_env node tools/verify/pg-shard.js filter --shard "${n}" --of "${SHARDS}")" || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; echo "shard ${n}: filter step failed" >&2; return 1; }
  validate_filter "${f}" || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; echo "shard ${n}: refusing an empty or foreign filter" >&2; return 1; }
  start=$(date +%s)
  safe_env HASM_ISO_RESULTS="${RUN_DIR}/raw/shard-${n}" "${wt}/scripts/test-pg/run-isolated.sh" "${wt}" --filter "${f}" > "${RUN_DIR}/shard-${n}.out" 2>&1 \
    || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; echo "shard ${n}: run-isolated.sh failed (see ${RUN_DIR}/shard-${n}.out)" >&2; return 1; }
  end=$(date +%s)
  trx="$(find_trx "${RUN_DIR}/raw/shard-${n}" "${start}")" || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; return 1; }
  ns="$(isolation_ns "$(dirname "${trx}")/run.log")" || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; return 1; }
  cp -f "${trx}" "${RES}/shard-${n}.trx"
  ( cd "${wt}" && safe_env node tools/verify/pg-shard.js check-shard --shard "${n}" --of "${SHARDS}" --trx "${RES}/shard-${n}.trx" --out "${RES}/shard-${n}.json" --run-id "${RUN_ID}" --attempt "${ATTEMPT}" --sha "${SHA}" ) \
    > "${RUN_DIR}/check-${n}.out" 2>&1 || { echo 1 > "${RUN_DIR}/status/shard-${n}.rc"; echo "shard ${n}: check-shard failed (see ${RUN_DIR}/check-${n}.out)" >&2; return 1; }
  echo "${n} ${start} ${end} ${ns}" >> "${RUN_DIR}/isolation.tsv"
  echo 0 > "${RUN_DIR}/status/shard-${n}.rc"
}

if [[ -n "${ONLY}" ]]; then IFS=, read -r -a LIST <<<"${ONLY}"; else mapfile -t LIST < <(seq 1 "${SHARDS}"); fi
for n in "${LIST[@]}"; do (( n >= 1 && n <= SHARDS )) || die "shard ${n} is outside 1..${SHARDS}" 2; done
declare -A FREE=(); for w in $(seq 1 "${WORKERS}"); do FREE[$w]=1; done
ALL_OK=yes
reap_one() { local p; wait -n -p p || true; local s="${PIDSLOT[$p]:-}"; [[ -n "${s}" ]] && { FREE[${s%%:*}]=1; [[ "$(cat "${RUN_DIR}/status/shard-${s##*:}.rc" 2>/dev/null)" == 0 ]] || ALL_OK=no; unset "PIDSLOT[$p]"; }; }
for n in "${LIST[@]}"; do
  [[ "${ALL_OK}" == yes ]] || break                          # fail fast: no new shard after a failure; running shards finish normally
  slot=""; while [[ -z "${slot}" ]]; do for w in "${!FREE[@]}"; do [[ "${FREE[$w]}" == 1 ]] && { slot="${w}"; break; }; done; [[ -n "${slot}" ]] || reap_one; done
  [[ "${ALL_OK}" == yes ]] || break
  until [[ "$(cpu_pct)" -le "${CPU_STOP_PCT}" ]]; do log "dispatch of shard ${n} waits (cpu above ${CPU_STOP_PCT}%)"; sleep 10; done   # re-evaluated immediately before dispatch
  FREE[$slot]=0
  shard_job "${n}" "${RUN_DIR}/worker${slot}" & PIDSLOT[$!]="${slot}:${n}"
  log "shard ${n}/${SHARDS} dispatched on worker${slot} (pid $!)"
done
while (( ${#PIDSLOT[@]} )); do reap_one; done

# 4. verdict ------------------------------------------------------------------------------------------------
RUN_CSV="$(IFS=,; echo "${LIST[*]}")"; VER=na
if [[ "${ALL_OK}" == yes ]]; then
  check_overlap_isolation "${RUN_DIR}/isolation.tsv" || ALL_OK=no
fi
if [[ "${ALL_OK}" == yes && -z "${ONLY}" ]]; then
  if ( cd "${RUN_DIR}/worker1" && safe_env node tools/verify/pg-shard.js verify --dir "${RES}" --of "${SHARDS}" --run-id "${RUN_ID}" --attempt "${ATTEMPT}" --sha "${SHA}" ) > "${RUN_DIR}/verify.out" 2>&1; then VER=yes; else VER=no; fi
fi
V="$(verdict "${SHARDS}" "${RUN_CSV}" "${ALL_OK}" "${VER}")" && rc=0 || rc=1
echo "${V}"; echo "evidence: ${RUN_DIR} (raw TRX, run.log, postgres.log under raw/; shard-N.trx and shard-N.json under results/)"
exit "${rc}"
