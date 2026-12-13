#!/usr/bin/env bash
# PostgreSQL test-run benchmark: ONE measured run of an exact commit and a class-exact shard filter, recorded as JSON (docs/LOCAL-PG-RUNNER-DESIGN.md section 8).
# Records: wall clock, CPU time (user+sys of all waited-for descendants), peak RSS of the largest single process, machine-level minimum MemAvailable / free disk and
# peak CPU PSI / load during the run, evidence disk use, test counts from the raw TRX (total, executed, passed, failed, not executed/skipped), expected count from the registry,
# and the setup overhead split (before harness: admission + worktree + build; harness: cluster start/teardown outside the test window; after). Nothing is estimated: a value
# that could not be read is null, never a guess.
#
# It adds NO new way to run PostgreSQL:
#   --runner cloud (default)       the Cloud VM entry point scripts/test-pg/cloud-validate.sh, taken from origin/main's copy (never the tested branch's), admission and limits unchanged.
#                                  The wrapper has no per-class option (CPG-GAP-2): the class filter is expressed as "--shards N --only-shards i" (a whole shard = a registry class set).
#   --runner local-isolated        the legacy harness scripts/test-pg/run-isolated.sh --build --filter <class-exact filter of the shard>; for the owner's WSL machine or a Local
#                                  machine ONLY. REFUSED on the Cloud VM (/root/.ccr or HASM_CLOUD_VM=1), where only cloud-validate.sh is allowed.
#   --runner local-oneshot         the ACTUAL unprivileged worker environment (owner decision 2026-12-13): scripts/test-pg/local-pg-test.sh -> run-oneshot.sh as a non-root user
#                                  (HASM-Worker), class-exact filter of the shard, strict TRX gate. Refused on the Cloud VM and when run as root. --workers 1..3 (default of the owner policy is 2).
#                                  Owner's measured baseline of this path (53/53 PostgreSQL tests, 158 s test window, 285.038 s wall) is the reference for comparing a run; it is not reproduced by the script.
# Usage: benchmark-run.sh --sha <40-hex> --shards N --only-shards I[,J] [--workers 1|2] [--label TEXT] [--out FILE.json] [--runner cloud|local-isolated|local-oneshot] [--admission-wait S]
# Exit: the exit code of the measured run (0 = pass, 3/4 = NOT VERIFIED admission refused or gate closed, 1 fail, 2 refused argument); the JSON is written in every case.
set -euo pipefail
die() { echo "benchmark-run: $*" >&2; exit 2; }
SHA="" SHARDS="" ONLY="" WORKERS=1 LABEL="" OUT="" RUNNER=cloud ADMIT_WAIT=900
while (( $# )); do
  case "$1" in
    --sha) SHA="${2:-}"; shift 2 ;; --shards) SHARDS="${2:-}"; shift 2 ;; --only-shards) ONLY="${2:-}"; shift 2 ;; --workers) WORKERS="${2:-}"; shift 2 ;;
    --label) LABEL="${2:-}"; shift 2 ;; --out) OUT="${2:-}"; shift 2 ;; --runner) RUNNER="${2:-}"; shift 2 ;; --admission-wait) ADMIT_WAIT="${2:-}"; shift 2 ;;
    -h|--help) sed -n 2,16p "$0"; exit 0 ;;
    *) die "unknown argument $1" ;;
  esac
done
[[ "${SHA}" =~ ^[0-9a-f]{40}$ ]] || die "--sha needs a full 40-hex commit"
[[ "${SHARDS}" =~ ^[0-9]+$ && "${SHARDS}" -ge 1 && "${SHARDS}" -le 32 ]] || die "--shards 1..32"
[[ "${ONLY}" =~ ^[0-9]+(,[0-9]+)*$ ]] || die "--only-shards needs a comma list of shard numbers"
[[ "${WORKERS}" =~ ^[1-3]$ ]] || die "--workers 1, 2 or 3"
[[ "${ADMIT_WAIT}" =~ ^[0-9]+$ ]] || die "--admission-wait is a number of seconds"
[[ "${RUNNER}" == cloud || "${RUNNER}" == local-isolated || "${RUNNER}" == local-oneshot ]] || die "--runner cloud|local-isolated|local-oneshot"
[[ "${RUNNER}" != cloud || "${WORKERS}" -le 2 ]] || die "--runner cloud: workers 1 or 2 (the Cloud wrapper admission policy)"
[[ "${LABEL}" =~ ^[A-Za-z0-9._:\ /+=-]*$ ]] || die "--label has unsupported characters"
cloud_vm=no; { [[ -d /root/.ccr ]] || [[ "${HASM_CLOUD_VM:-}" == 1 ]]; } && cloud_vm=yes
if [[ "${RUNNER}" != cloud && "${cloud_vm}" == yes ]]; then die "the ${RUNNER} runner is refused on the Cloud VM: only scripts/test-pg/cloud-validate.sh is allowed there (docs/CLOUD-PG-VALIDATION.md)"; fi
if [[ "${RUNNER}" == cloud && "${cloud_vm}" == no ]]; then die "--runner cloud is for the Cloud VM; on a Local/WSL machine use --runner local-isolated"; fi
for t in jq node python3 git; do command -v "${t}" >/dev/null || die "${t} is required"; done

REPO="$(git rev-parse --show-toplevel)"; cd "${REPO}"
git fetch -q origin main || die "git fetch origin main failed"
TMP="$(mktemp -d)"; trap 'rm -rf "${TMP}"' EXIT
git archive origin/main tools/verify | tar -x -C "${TMP}"          # trusted pg-shard.js from origin/main, never from the tested commit
git show "${SHA}:.github/workflows/backend.yml" > "${TMP}/backend.yml" || die "commit ${SHA} is not in this repository (fetch it first)"
shard_tool() { ( cd "${TMP}" && node tools/verify/pg-shard.js "$@" --registry "${TMP}/backend.yml" ); }
EXPECTED=0; CLASSES=""
for i in ${ONLY//,/ }; do
  while IFS= read -r c; do
    [[ -n "${c}" ]] || continue
    n="$(grep -oE "\"${c}\": *[0-9]+" "${TMP}/backend.yml" | head -1 | grep -oE '[0-9]+$')" || true
    [[ -n "${n:-}" ]] || die "class ${c} has no registry count"
    EXPECTED=$(( EXPECTED + n )); CLASSES+="${c},"
  done < <(shard_tool classes --shard "${i}" --of "${SHARDS}")
done
[[ "${ONLY}" != *,1,* && "${ONLY}" != 1,* && "${ONLY}" != *,1 && "${ONLY}" != 1 ]] || true   # shard 1 also runs SafetyGateTests (pure logic, not in the registry): its tests are not in EXPECTED
RID="$(date +%s)"; RUN_DIR="/root/hasm-cloud-validate/${RID}"
[[ -n "${OUT}" ]] || OUT="${PWD}/benchmark-${RID}.json"
T0="$(date +%s.%N)"

# the measured command ------------------------------------------------------------------------------------------------------------------------------------
if [[ "${RUNNER}" == local-oneshot ]]; then
  [[ "$(id -u)" != 0 ]] || die "local-oneshot is the unprivileged path: run it as the worker user, not root"
  [[ "$(git rev-parse HEAD)" == "${SHA}" && -z "$(git status --porcelain)" ]] || die "local-oneshot measures the clean checked-out HEAD, which must equal --sha"
  [[ "${ONLY}" != *,* ]] || die "local-oneshot measures ONE shard per run"
  WSHA="$(sha256sum scripts/test-pg/local-pg-test.sh | cut -d' ' -f1)"; RUN_DIR="${TMP}/oneshot-results"
  CMD=("${REPO}/scripts/test-pg/local-pg-test.sh" --workers "${WORKERS}" --keep-results "${RUN_DIR}")
  for c in ${CLASSES//,/ }; do CMD+=(--class "${c}"); done
elif [[ "${RUNNER}" == cloud ]]; then
  git show origin/main:scripts/test-pg/cloud-validate.sh > "${TMP}/cloud-validate.sh"; chmod 700 "${TMP}/cloud-validate.sh"   # main's copy grades the run
  WSHA="$(sha256sum "${TMP}/cloud-validate.sh" | cut -d' ' -f1)"
  CMD=("${TMP}/cloud-validate.sh" --sha "${SHA}" --shards "${SHARDS}" --only-shards "${ONLY}" --workers "${WORKERS}" --run-id "${RID}" --admission-wait "${ADMIT_WAIT}")
else
  [[ "$(git rev-parse HEAD)" == "${SHA}" && -z "$(git status --porcelain)" ]] || die "local-isolated measures the clean checked-out HEAD, which must equal --sha"
  [[ "${ONLY}" != *,* ]] || die "local-isolated measures ONE shard per run"
  FILTER="$(shard_tool filter --shard "${ONLY}" --of "${SHARDS}")"; [[ -n "${FILTER}" ]] || die "empty filter"
  WSHA="$(sha256sum scripts/test-pg/run-isolated.sh | cut -d' ' -f1)"; RUN_DIR="${TMP}/iso-results"
  CMD=(env HASM_ISO_WORKERS="${WORKERS}" HASM_REQUIRE_PG_TESTS=1 HASM_REQUIRE_PG_ROLE_TESTS=1 HASM_ISO_RESULTS="${RUN_DIR}" "${REPO}/scripts/test-pg/run-isolated.sh" "${REPO}" --build --filter "${FILTER}")
fi
FREE0="$(df -Pk / | awk 'NR==2{print $4}')"

set +e
python3 -I - "${TMP}/measure.json" "${CMD[@]}" > "${TMP}/run.stdout" 2> "${TMP}/run.stderr" <<'PY'
import json, os, resource, subprocess, sys, threading, time
out, cmd = sys.argv[1], sys.argv[2:]
st = {"min_mem_avail_mb": None, "min_free_disk_gb": None, "max_psi_cpu_avg10": None, "max_psi_mem_avg10": None, "max_loadavg1": None, "samples": 0}
stop = threading.Event()
def mn(k, v): st[k] = v if st[k] is None else min(st[k], v)
def mx(k, v): st[k] = v if st[k] is None else max(st[k], v)
def sample():
    while not stop.is_set():
        try:
            for l in open("/proc/meminfo"):
                if l.startswith("MemAvailable:"): mn("min_mem_avail_mb", int(l.split()[1]) // 1024)
            s = os.statvfs("/"); mn("min_free_disk_gb", round(s.f_bavail * s.f_frsize / 2**30, 2))
            for f, k in (("cpu", "max_psi_cpu_avg10"), ("memory", "max_psi_mem_avg10")):
                try: mx(k, float(open("/proc/pressure/" + f).readline().split("avg10=")[1].split()[0]))
                except Exception: pass
            mx("max_loadavg1", float(open("/proc/loadavg").read().split()[0])); st["samples"] += 1
        except Exception: pass
        stop.wait(1.0)
th = threading.Thread(target=sample, daemon=True); th.start()
t = time.monotonic(); p = subprocess.Popen(cmd, stdout=sys.stdout, stderr=sys.stderr, stdin=subprocess.DEVNULL); rc = p.wait(); wall = time.monotonic() - t
stop.set(); th.join(2); r = resource.getrusage(resource.RUSAGE_CHILDREN)
json.dump({"rc": rc, "wall_s": round(wall, 2), "cpu_user_s": round(r.ru_utime, 2), "cpu_sys_s": round(r.ru_stime, 2),
           "peak_rss_single_process_mb": round(r.ru_maxrss / 1024, 1), **st}, open(out, "w"))
sys.exit(rc if rc < 256 else 1)
PY
RC=$?
set -e
FREE1="$(df -Pk / | awk 'NR==2{print $4}')"
VERDICT="$(grep -hE '^(FULL SUITE PASS|SUBSET PASS|FAIL:|NOT VERIFIED:|LOCAL PG GATE:)' "${TMP}/run.stdout" "${TMP}/run.stderr" | tail -1 || true)"

# counts and phases from the raw TRX ------------------------------------------------------------------------------------------------------------------------
TRXS="$(find "${RUN_DIR}" -name 'pg-integration.trx' 2>/dev/null | sort || true)"
TOTAL=0 EXEC=0 PASSED=0 FAILED=0 NOTEXEC=0 WINDOW=0 FOUND=0
for f in ${TRXS}; do
  FOUND=1; c="$(grep -o '<Counters [^>]*>' "${f}" | head -1)"
  g() { sed -n "s/.*[ ]$1=\"\([0-9]*\)\".*/\1/p" <<<"${c}"; }
  TOTAL=$(( TOTAL + $(g total) )); EXEC=$(( EXEC + $(g executed) )); PASSED=$(( PASSED + $(g passed) )); FAILED=$(( FAILED + $(g failed) ))
  NOTEXEC=$(( NOTEXEC + $(grep -c 'outcome="NotExecuted"' "${f}" || true) ))
  w="$(grep -o '<Times [^>]*>' "${f}" | head -1 | sed -n 's/.*start="\([^"]*\)".*finish="\([^"]*\)".*/\1 \2/p')"
  [[ -z "${w}" ]] || WINDOW="$(awk -v a="${WINDOW}" -v s="$(date -d "${w% *}" +%s.%N)" -v e="$(date -d "${w#* }" +%s.%N)" 'BEGIN{printf "%.2f", a + e - s}')"
done
HAR_START="" HAR_END=""
if [[ -f "${RUN_DIR}/isolation.tsv" ]]; then HAR_START="$(awk 'NR==1||$2<m{m=$2}END{print m}' "${RUN_DIR}/isolation.tsv")"; HAR_END="$(awk '$3>m{m=$3}END{print m}' "${RUN_DIR}/isolation.tsv")"; fi
EVID_KB="$(du -sk "${RUN_DIR}" 2>/dev/null | cut -f1 || true)"
# "skipped unexpectedly" rule (design section 4): any not-executed test, executed != total, executed != registry expectation, or no TRX at all is a benchmark FAILURE
GATE=ok
if [[ "${RC}" == 0 ]]; then
  [[ "${FOUND}" == 1 && "${NOTEXEC}" == 0 && "${EXEC}" == "${TOTAL}" && "${FAILED}" == 0 && "${PASSED}" == "${TOTAL}" ]] || GATE="FAIL: skipped, not executed, failed or missing tests"
  # shard 1 adds SafetyGateTests (not in the registry), so expected is a lower bound there
  if [[ "${GATE}" == ok ]] && { [[ ",${ONLY}," == *,1,* ]] && (( TOTAL < EXPECTED )) || { [[ ",${ONLY}," != *,1,* ]] && (( TOTAL != EXPECTED )); }; }; then GATE="FAIL: executed ${TOTAL} differs from registry expectation ${EXPECTED}"; fi
else GATE="not evaluated: the run did not pass (rc ${RC})"; fi

jq -n --slurpfile m "${TMP}/measure.json" \
  --arg label "${LABEL}" --arg sha "${SHA}" --arg runner "${RUNNER}" --arg wsha "${WSHA}" --arg verdict "${VERDICT}" --arg gate "${GATE}" --arg classes "${CLASSES%,}" \
  --arg host "$(uname -n | sha256sum | cut -c1-8)" --arg date "$(date -u +%FT%TZ)" --arg only "${ONLY}" \
  --argjson shards "${SHARDS}" --argjson workers "${WORKERS}" --argjson rc "${RC}" --argjson expected "${EXPECTED}" \
  --argjson total "${TOTAL}" --argjson exec "${EXEC}" --argjson passed "${PASSED}" --argjson failed "${FAILED}" --argjson notexec "${NOTEXEC}" \
  --argjson window "${WINDOW}" --argjson evkb "${EVID_KB:-null}" --argjson free0 "${FREE0}" --argjson free1 "${FREE1}" \
  --arg t0 "${T0}" --arg hs "${HAR_START}" --arg he "${HAR_END}" --arg nproc "$(nproc)" --arg memtotal "$(awk '/MemTotal/{print int($2/1024)}' /proc/meminfo)" '
  ($m[0]) as $r | {
    label: $label, date_utc: $date, host_id: $host, commit: $sha, runner: $runner, runner_script_sha256: $wsha, shards_total: $shards, only_shards: $only, workers: $workers,
    classes: ($classes | split(",")), exit_code: $rc, verdict_line: $verdict, strict_gate: $gate,
    machine: {cpus: ($nproc|tonumber), mem_total_mb: ($memtotal|tonumber)},
    time: {wall_s: $r.wall_s, cpu_user_s: $r.cpu_user_s, cpu_sys_s: $r.cpu_sys_s, cpu_total_s: (($r.cpu_user_s + $r.cpu_sys_s) * 100 | round / 100),
           test_window_s: (if $window > 0 then $window else null end),
           setup_overhead_s: (if $window > 0 then (($r.wall_s - $window) * 100 | round / 100) else null end),
           pre_harness_s: (if $hs != "" then (($hs|tonumber) - ($t0|tonumber) | . * 100 | round / 100) else null end),
           harness_outside_test_window_s: (if $hs != "" and $window > 0 then ((($he|tonumber) - ($hs|tonumber) - $window) * 100 | round / 100) else null end)},
    memory: {peak_rss_single_process_mb: $r.peak_rss_single_process_mb, min_mem_available_mb: $r.min_mem_avail_mb, note: "peak RSS is the largest single process (ru_maxrss of waited descendants), not the tree sum"},
    pressure: {max_psi_cpu_avg10: $r.max_psi_cpu_avg10, max_psi_mem_avg10: $r.max_psi_mem_avg10, max_loadavg1: $r.max_loadavg1, samples: $r.samples, note: "machine-wide, includes other agents"},
    disk: {evidence_dir_kb: $evkb, root_fs_free_kb_before: $free0, root_fs_free_kb_after: $free1, min_root_fs_free_gb_during: $r.min_free_disk_gb},
    tests: {expected_registry: $expected, total: $total, executed: $exec, passed: $passed, failed: $failed, not_executed_or_skipped: $notexec}
  }' > "${OUT}"
echo "benchmark-run: ${OUT} (rc ${RC}; strict gate: ${GATE})" >&2
cat "${TMP}/run.stdout" "${TMP}/run.stderr" | tail -3 >&2 || true
if [[ "${RC}" == 0 && "${GATE}" != ok ]]; then exit 1; fi
exit "${RC}"
