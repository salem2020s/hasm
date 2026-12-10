#!/usr/bin/env bash
# PERF baseline run (docs/PERF-BASELINE.md): builds the API and the admin tool (Release), creates a disposable PostgreSQL cluster with the UNCHANGED scripts/test-pg/new-test-cluster.sh
# inside a PRIVATE network namespace (it listens on 127.0.0.1:5433 only there; nothing ever connects to 5432), runs tools/loadtest/baseline.js, and destroys the cluster afterwards.
# Measurement only: no threshold, no CI use. Modelled on scripts/e2e-fullstack/run.sh (same isolation, same capacity token and CPU gate).
#
# Usage: HASM_PERF_PROFILE=smoke|baseline|large [HASM_PERF_OUT=dir] scripts/perf/run-baseline.sh
# Needs root (network namespace, PostgreSQL server account), unshare, flock, python3, psql, dotnet, node, PostgreSQL 16 server binaries (or HASM_PG_BIN).
set -euo pipefail
SELF="$(readlink -f "${BASH_SOURCE[0]}")"
HERE="$(dirname "${SELF}")"
WT="$(cd "${HERE}/../.." && pwd -P)"
die() { echo "ERROR: $*" >&2; exit 2; }
lo_up() { python3 -I -c '
import socket, fcntl, struct
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
flags = struct.unpack("16sH", fcntl.ioctl(s, 0x8913, struct.pack("16sH", b"lo", 0)))[1]
fcntl.ioctl(s, 0x8914, struct.pack("16sH", b"lo", flags | 1))'; }

if [[ "${1:-}" == "--_inner" ]]; then
  lo_up
  export HASM_TEST_ROOT="${HASM_PERF_W}/cluster"
  trap '"${WT}/scripts/test-pg/destroy-test-cluster.sh" >/dev/null 2>&1 || echo "WARNING: the test cluster under ${HASM_TEST_ROOT} could not be destroyed cleanly." >&2' EXIT
  "${WT}/scripts/test-pg/new-test-cluster.sh" >/dev/null
  # shellcheck disable=SC1091
  . "${HASM_TEST_ROOT}/secrets/test-env.sh"
  echo "[perf] disposable PostgreSQL cluster up inside a private network namespace (127.0.0.1:5433 there only)"
  set +e
  node "${WT}/tools/loadtest/baseline.js" 7>&- &
  NODEPID=$!
  trap 'kill -TERM "${NODEPID}" 2>/dev/null || true' INT TERM HUP
  wait "${NODEPID}"; rc=$?
  while kill -0 "${NODEPID}" 2>/dev/null; do wait "${NODEPID}"; rc=$?; done
  exit "${rc}"
fi

for c in node dotnet psql flock mktemp python3 unshare; do command -v "$c" >/dev/null 2>&1 || die "$c is required."; done
[[ "$(id -u)" == "0" ]] || die "needs root (private network namespace and the PostgreSQL server account)."
unshare --net -- true 2>/dev/null || die "unshare --net is not permitted here."
[[ -x /usr/lib/postgresql/16/bin/initdb || -n "${HASM_PG_BIN:-}" ]] || die "PostgreSQL 16 server binaries are required (set HASM_PG_BIN)."

WAIT="${HASM_PERF_WAIT_SECONDS:-1800}"; waited=0
busy() { ps -eo args= | grep -E '(^|/)dotnet( exec)? .*(vstest|testhost)|(^|/)dotnet test ' | grep -v grep >/dev/null; }
while busy; do [[ "${waited}" -lt "${WAIT}" ]] || die "another dotnet test process is running (CPU gate)."; sleep 15; waited=$((waited + 15)); done
CAP="${HASM_ISO_CAPACITY_DIR:-/tmp/hasm-iso-capacity}"; WORKERS="${HASM_ISO_WORKERS:-2}"; [[ "${WORKERS}" =~ ^[1-3]$ ]] || die "HASM_ISO_WORKERS must be 1, 2 or 3."
[[ -e "${CAP}" ]] || mkdir -m 700 "${CAP}" 2>/dev/null || [[ -d "${CAP}" ]] || die "Cannot create ${CAP}."
[[ -d "${CAP}" && ! -L "${CAP}" ]] || die "${CAP} is not a plain directory."
got=no
while [[ "${got}" == no ]]; do
  for n in $(seq 1 "${WORKERS}"); do exec 7>>"${CAP}/slot${n}.lock"; if flock -n 7; then got=yes; break; fi; exec 7>&-; done
  [[ "${got}" == yes ]] && break
  [[ "${waited}" -lt "${WAIT}" ]] || die "all capacity tokens are taken."; sleep 15; waited=$((waited + 15))
done

W="$(mktemp -d /tmp/hasm-perf-XXXXXX)"
[[ "${W}" =~ ^/tmp/hasm-perf-[A-Za-z0-9]{6}$ ]] || die "Unexpected run directory ${W}."
chmod 711 "${W}"; install -d -m 700 "${W}/run"
cleanup() {
  local rc=$?; trap - EXIT
  if [[ -e "${W}/cluster" ]]; then HASM_TEST_ROOT="${W}/cluster" unshare --net -- "${WT}/scripts/test-pg/destroy-test-cluster.sh" >/dev/null 2>&1 || echo "WARNING: ${W}/cluster was not removed." >&2; fi
  if [[ ! -e "${W}/cluster" || -z "$(ls -A "${W}/cluster" 2>/dev/null)" ]]; then rm -rf -- "${W}"; else echo "WARNING: ${W} kept (cluster leftovers)." >&2; fi
  exit "${rc}"
}
trap cleanup EXIT
CHILD=""
bgwait() { "$@" 7>&- & CHILD=$!; wait "${CHILD}"; local r=$?; CHILD=""; return "${r}"; }
on_signal() { trap '' INT TERM HUP; [[ -z "${CHILD}" ]] || { kill -TERM "${CHILD}" 2>/dev/null || true; for _ in $(seq 1 150); do kill -0 "${CHILD}" 2>/dev/null || break; sleep 0.2; done; kill -KILL "${CHILD}" 2>/dev/null || true; wait "${CHILD}" 2>/dev/null || true; }; echo "[perf] interrupted; cleaning up" >&2; exit "$1"; }
trap 'on_signal 130' INT; trap 'on_signal 143' TERM; trap 'on_signal 129' HUP

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
echo "[perf] building backend (Release) ..."
for p in Hasm.Api Hasm.Admin; do
  bgwait dotnet build "${WT}/src/backend/${p}/${p}.csproj" -c Release --nologo -v q -clp:NoSummary -nodeReuse:false -p:UseSharedCompilation=false >"${W}/run/build-${p}.log" 2>&1 || { tail -30 "${W}/run/build-${p}.log" >&2; die "${p} build failed"; }
done
export HASM_PERF_RUN_DIR="${W}/run" HASM_PERF_W="${W}"
HASM_PERF_API_DLL="$(ls "${WT}"/src/backend/Hasm.Api/bin/Release/*/Hasm.Api.dll | head -1)"
HASM_PERF_ADMIN_DLL="$(ls "${WT}"/src/backend/Hasm.Admin/bin/Release/*/Hasm.Admin.dll | head -1)"
export HASM_PERF_API_DLL HASM_PERF_ADMIN_DLL
export HASM_PERF_OUT="${HASM_PERF_OUT:-${WT}/loadtest-results/baseline-$(date -u +%Y%m%dT%H%M%SZ)}"
set +e
bgwait unshare --net -- "${SELF}" --_inner
rc=$?
set -e
exit "${rc}"
