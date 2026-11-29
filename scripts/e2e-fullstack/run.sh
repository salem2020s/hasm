#!/usr/bin/env bash
# Full-stack E2E harness: Browser -> React production bundle -> HTTPS API -> ASP.NET Core -> PostgreSQL. No mocked API response anywhere. See docs/E2E-FULLSTACK.md.
#
# Usage: scripts/e2e-fullstack/run.sh [playwright arguments, e.g. --grep E2E-002]
#
# Two modes, one orchestrator (src/frontend/e2e-fullstack/harness/orchestrate.mjs):
#  - LOCAL (default, root + `unshare --net`): the disposable PostgreSQL cluster of scripts/test-pg is created by the UNCHANGED new-test-cluster.sh inside a PRIVATE network
#    namespace (the same isolation as run-isolated.sh), so it listens on 127.0.0.1:5433 only inside that namespace and can never clash with, or reach, another worker's
#    cluster, and nothing is ever connected to on 5432. The API, the static server and Chromium run in the same namespace. Everything is destroyed afterwards.
#  - EXTERNAL (CI): set HASM_TEST_PG_ADMIN_CONNECTION and HASM_TEST_PG_ROLE_ADMIN_CONNECTION (the same variables the repository's integration tests use; a CREATEDB account and a
#    CREATEROLE account on a disposable server) and HASM_E2E_EXTERNAL_PG_DISPOSABLE=yes-this-server-is-disposable. Port 5432 is accepted only on GitHub Actions.
#
# CPU gate: the run waits (HASM_E2E_WAIT_SECONDS, default 1800) while another dotnet/vstest test process is running on the machine, and takes one of the capacity tokens of
# run-isolated.sh (/tmp/hasm-iso-capacity/slot<N>.lock, HASM_ISO_WORKERS, default 2, maximum 3), so it counts toward the machine-wide limit of parallel database workers.
# Exit codes: 0 all scenarios passed | 1 a stage or a scenario failed | 2 safety refusal or usage error.
set -euo pipefail
SELF="$(readlink -f "${BASH_SOURCE[0]}")"
HERE="$(dirname "${SELF}")"
WT="$(cd "${HERE}/../.." && pwd -P)"
FRONTEND="${WT}/src/frontend"
die() { echo "ERROR: $*" >&2; exit 2; }

lo_up() {   # brings the loopback interface of the CURRENT (private) network namespace up (as run-isolated.sh does; no `ip` needed)
  python3 -I -c '
import socket, fcntl, struct
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
flags = struct.unpack("16sH", fcntl.ioctl(s, 0x8913, struct.pack("16sH", b"lo", 0)))[1]
fcntl.ioctl(s, 0x8914, struct.pack("16sH", b"lo", flags | 1))'
}

# ------------------------------------------------------------------ inner part: runs INSIDE the private network namespace (local mode)
if [[ "${1:-}" == "--_inner" ]]; then
  shift
  lo_up
  export HASM_TEST_ROOT="${HASM_E2E_W}/cluster"
  cleanup_cluster() {
    "${WT}/scripts/test-pg/destroy-test-cluster.sh" >/dev/null 2>&1 || echo "WARNING: the test cluster under ${HASM_TEST_ROOT} could not be destroyed cleanly." >&2
  }
  trap cleanup_cluster EXIT
  "${WT}/scripts/test-pg/new-test-cluster.sh" >/dev/null
  # shellcheck disable=SC1091
  . "${HASM_TEST_ROOT}/secrets/test-env.sh"
  echo "[e2e] disposable PostgreSQL cluster up inside a private network namespace (127.0.0.1:5433 there only)"
  # The orchestrator runs in the background so that this shell can react to a signal at once (bash defers a trap while a foreground command runs): the signal is forwarded to
  # the orchestrator, which stops the API, the static server, Playwright and the browser; then the EXIT trap destroys the cluster. fd 7 (the capacity token) is not inherited.
  set +e
  node "${FRONTEND}/e2e-fullstack/harness/orchestrate.mjs" "$@" 7>&- &
  NODEPID=$!
  trap 'kill -TERM "${NODEPID}" 2>/dev/null || true' INT TERM HUP
  wait "${NODEPID}"; rc=$?
  while kill -0 "${NODEPID}" 2>/dev/null; do wait "${NODEPID}"; rc=$?; done     # an early return of wait means a trapped signal, not the end of the child
  trap - INT TERM HUP
  set -e
  exit "${rc}"
fi

# ------------------------------------------------------------------ outer part
for c in node npm dotnet openssl certutil psql flock mktemp python3; do command -v "$c" >/dev/null 2>&1 || die "$c is required."; done
[[ -d "${FRONTEND}/node_modules/@playwright/test" ]] || die "Run 'npm ci' in src/frontend first (the Playwright test runner is a dev dependency)."

external=no
if [[ -n "${HASM_TEST_PG_ADMIN_CONNECTION:-}" || -n "${HASM_TEST_PG_ROLE_ADMIN_CONNECTION:-}" ]]; then
  external=yes
  [[ -n "${HASM_TEST_PG_ADMIN_CONNECTION:-}" && -n "${HASM_TEST_PG_ROLE_ADMIN_CONNECTION:-}" ]] || die "Both HASM_TEST_PG_ADMIN_CONNECTION and HASM_TEST_PG_ROLE_ADMIN_CONNECTION are needed."
  [[ "${HASM_E2E_EXTERNAL_PG_DISPOSABLE:-}" == "yes-this-server-is-disposable" ]] || die "External PostgreSQL mode needs HASM_E2E_EXTERNAL_PG_DISPOSABLE=yes-this-server-is-disposable."
  if grep -Eq 'Port=5432(;|$)' <<<"${HASM_TEST_PG_ADMIN_CONNECTION};${HASM_TEST_PG_ROLE_ADMIN_CONNECTION}" && [[ "${GITHUB_ACTIONS:-}" != "true" ]]; then
    die "Refusing port 5432 outside GitHub Actions (5432 is the development cluster)."
  fi
else
  [[ "$(id -u)" == "0" ]] || die "Local mode needs root (private network namespace and the PostgreSQL server account); in CI use the external mode."
  command -v unshare >/dev/null 2>&1 && unshare --net -- true 2>/dev/null || die "unshare --net is not permitted here; local mode is unavailable (use the external mode with a disposable server)."
  [[ -x /usr/lib/postgresql/16/bin/initdb || -n "${HASM_PG_BIN:-}" ]] || die "PostgreSQL 16 server binaries are required (set HASM_PG_BIN)."
fi

# ---- CPU gate and capacity token
WAIT="${HASM_E2E_WAIT_SECONDS:-1800}"
busy() { ps -eo args= | grep -E '(^|/)dotnet( exec)? .*(vstest|testhost)|(^|/)dotnet test ' | grep -v grep >/dev/null; }
waited=0
while busy; do
  [[ "${waited}" -lt "${WAIT}" ]] || die "Another dotnet test process is running and HASM_E2E_WAIT_SECONDS (${WAIT}) elapsed; not starting (CPU gate)."
  [[ $((waited % 120)) -ne 0 ]] || echo "[e2e] CPU gate: a dotnet test process is running; waiting (${waited}s of ${WAIT}s)..."
  sleep 15; waited=$((waited + 15))
done
if [[ "${external}" == no ]]; then
  CAP="${HASM_ISO_CAPACITY_DIR:-/tmp/hasm-iso-capacity}"
  WORKERS="${HASM_ISO_WORKERS:-2}"; [[ "${WORKERS}" =~ ^[1-3]$ ]] || die "HASM_ISO_WORKERS must be 1, 2 or 3."
  [[ -e "${CAP}" ]] || mkdir -m 700 "${CAP}" 2>/dev/null || [[ -d "${CAP}" ]] || die "Cannot create ${CAP}."
  [[ -d "${CAP}" && ! -L "${CAP}" ]] || die "${CAP} is not a plain directory."
  got=no
  while [[ "${got}" == no ]]; do
    for n in $(seq 1 "${WORKERS}"); do
      exec 7>>"${CAP}/slot${n}.lock"
      if flock -n 7; then got=yes; break; fi
      exec 7>&-
    done
    [[ "${got}" == yes ]] && break
    [[ "${waited}" -lt "${WAIT}" ]] || die "All ${WORKERS} capacity tokens are taken and HASM_E2E_WAIT_SECONDS elapsed."
    [[ $((waited % 120)) -ne 0 ]] || echo "[e2e] all capacity tokens are taken; waiting (${waited}s of ${WAIT}s)..."
    sleep 15; waited=$((waited + 15))
  done
fi

# ---- the run directory: /tmp/hasm-e2e-XXXXXX (outside every checkout), traversable by the server account; secrets live in W/run (owner-only)
W="$(mktemp -d /tmp/hasm-e2e-XXXXXX)"
[[ "${W}" =~ ^/tmp/hasm-e2e-[A-Za-z0-9]{6}$ ]] || die "Unexpected run directory ${W}."
chmod 711 "${W}"
install -d -m 700 "${W}/run"
cleanup() {
  local rc=$?
  trap - EXIT
  if [[ -e "${W}/cluster" ]]; then
    # the inner trap normally destroyed it already; a SIGKILLed namespace is handled by destroying in a fresh empty one, exactly as run-isolated.sh does
    HASM_TEST_ROOT="${W}/cluster" unshare --net -- "${WT}/scripts/test-pg/destroy-test-cluster.sh" >/dev/null 2>&1 || echo "WARNING: ${W}/cluster was not removed; run: HASM_TEST_ROOT=${W}/cluster ${WT}/scripts/test-pg/destroy-test-cluster.sh" >&2
  fi
  if [[ ! -e "${W}/cluster" || -z "$(ls -A "${W}/cluster" 2>/dev/null)" ]]; then rm -rf -- "${W}"; else echo "WARNING: ${W} kept (cluster leftovers)." >&2; fi
  exit "${rc}"
}
trap cleanup EXIT
# Every long step runs in the background through bgwait and a signal is forwarded to it (see the note in the inner part); fd 7 (the capacity token) is closed for the child so that a
# process that outlives this script can never keep the token. On SIGINT/SIGTERM/SIGHUP: stop the child (which stops its own process tree), wait for it, then the EXIT trap removes the cluster
# and the run directory and the token is released when this shell exits.
CHILD=""
bgwait() { "$@" 7>&- & CHILD=$!; wait "${CHILD}"; local r=$?; CHILD=""; return "${r}"; }
on_signal() {
  local code=$1
  trap '' INT TERM HUP
  if [[ -n "${CHILD}" ]]; then
    kill -TERM "${CHILD}" 2>/dev/null || true
    local i; for i in $(seq 1 150); do kill -0 "${CHILD}" 2>/dev/null || break; sleep 0.2; done
    kill -KILL "${CHILD}" 2>/dev/null || true
    wait "${CHILD}" 2>/dev/null || true
  fi
  echo "[e2e] interrupted (signal ${code}); cleaning up" >&2
  exit "${code}"
}
trap 'on_signal 130' INT
trap 'on_signal 143' TERM
trap 'on_signal 129' HUP

# ---- build once, outside the namespace (needs the package feeds): backend (Release) and the production bundle for THIS run's API address
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
API_PORT="${HASM_E2E_API_PORT:-18443}"; WEB_PORT="${HASM_E2E_WEB_PORT:-18444}"
echo "[e2e] building backend (Release) ..."
bgwait dotnet build "${WT}/src/backend/Hasm.Api/Hasm.Api.csproj" -c Release --nologo -v q -clp:NoSummary -nodeReuse:false -p:UseSharedCompilation=false >"${W}/run/build-api.log" 2>&1 || { tail -30 "${W}/run/build-api.log" >&2; die "backend build failed"; }
bgwait dotnet build "${WT}/src/backend/Hasm.Admin/Hasm.Admin.csproj" -c Release --nologo -v q -clp:NoSummary -nodeReuse:false -p:UseSharedCompilation=false >"${W}/run/build-admin.log" 2>&1 || { tail -30 "${W}/run/build-admin.log" >&2; die "admin tool build failed"; }
API_DLL="$(ls "${WT}"/src/backend/Hasm.Api/bin/Release/*/Hasm.Api.dll | head -1)"
ADMIN_DLL="$(ls "${WT}"/src/backend/Hasm.Admin/bin/Release/*/Hasm.Admin.dll | head -1)"
echo "[e2e] building the production bundle (VITE_API_BASE_URL=https://127.0.0.1:${API_PORT}) ..."
pushd "${FRONTEND}/apps/web" >/dev/null
export VITE_API_BASE_URL="https://127.0.0.1:${API_PORT}"
bgwait npx vite build --outDir "${W}/web-dist" --emptyOutDir >"${W}/run/build-web.log" 2>&1 || { tail -30 "${W}/run/build-web.log" >&2; die "frontend build failed"; }
unset VITE_API_BASE_URL; popd >/dev/null

export HASM_E2E_RUN_DIR="${W}/run" HASM_E2E_W="${W}" HASM_E2E_API_DLL="${API_DLL}" HASM_E2E_ADMIN_DLL="${ADMIN_DLL}" HASM_E2E_WEB_DIST="${W}/web-dist"
export HASM_E2E_API_PORT="${API_PORT}" HASM_E2E_WEB_PORT="${WEB_PORT}" HASM_E2E_REAL_HOME="${HOME}"
export HASM_E2E_ARTIFACT_DIR="${HASM_E2E_ARTIFACT_DIR:-${FRONTEND}/e2e-fullstack-results}"
rm -rf -- "${HASM_E2E_ARTIFACT_DIR}"

set +e
if [[ "${external}" == yes ]]; then
  bgwait node "${FRONTEND}/e2e-fullstack/harness/orchestrate.mjs" "$@"
else
  bgwait unshare --net -- "${SELF}" --_inner "$@"
fi
rc=$?
set -e
if [[ -d "${HASM_E2E_ARTIFACT_DIR}" && -z "$(find "${HASM_E2E_ARTIFACT_DIR}" -type f ! -name .last-run.json -print -quit)" ]]; then rm -rf -- "${HASM_E2E_ARTIFACT_DIR}"; fi   # nothing was written: a passing run leaves no artifacts
if [[ -d "${HASM_E2E_ARTIFACT_DIR}" ]]; then echo "[e2e] failure artifacts (screenshots, traces, redacted logs): ${HASM_E2E_ARTIFACT_DIR}"; fi
exit "${rc}"
