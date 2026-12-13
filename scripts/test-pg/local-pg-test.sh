#!/usr/bin/env bash
# FIXED entry for autonomous local PostgreSQL integration testing by Claude Local (supervised mode; docs/LOCAL-PG-RUNNER-DESIGN.md). Owner decision 2026-12-13.
# Runs the EXISTING unprivileged one-shot harness scripts/test-pg/run-oneshot.sh (no root, disposable cluster on 127.0.0.1:5433 only, never 5432,
# own-run cleanup) with a CLASS-EXACT filter and verifies the TRX strictly with scripts/test-pg/local-pg-gate.js: executed == expected per class, everything Passed, skipped == 0,
# failures reported by test name and message. Results are LOCAL EVIDENCE: Cloud keeps the registry, the final validation and the independent review.
# Usage: local-pg-test.sh --list                                         list the test classes (registry count, count derived from source) and exit
#        local-pg-test.sh --class <Class> [--class <Class>]... [--expect <Class>=<N>]... [--workers 1|2|3|auto] [--no-build] [--keep-results <new dir>]
# The build is done HERE with `dotnet build --no-restore` (never an implicit restore, so no network): when the NuGet packages are not restored the run is refused and the owner's prefetch is required.
# --expect gives explicit local-discovery evidence for a NEWLY authored class that is not in the Cloud registry yet and whose count cannot be derived from source (MemberData theory).
# --workers sets the machine-wide capacity tokens (HASM_ISO_WORKERS): default 2, at most 3; auto = min(3, cpus/2) (not a measured optimum). New work is refused below 4 GiB free RAM.
# Exit: 0 gate PASS | 1 tests failed or gate FAIL (analysis printed) | 2 refusal or usage error | 3 resources too low (nothing was started).
set -euo pipefail
SELF="$(readlink -f "${BASH_SOURCE[0]}")"; HERE="$(dirname "${SELF}")"; WT="$(cd "${HERE}/../.." && pwd -P)"
die() { echo "local-pg-test: $*" >&2; exit 2; }
[[ "$(id -u)" != "0" ]] || die "refusing to run as root: Local runs PostgreSQL tests unprivileged only (run-oneshot.sh in the worker environment)."
command -v node >/dev/null || die "node is required."
[[ -x "${HERE}/run-oneshot.sh" && -f "${HERE}/local-pg-gate.js" ]] || die "the test-pg harness is missing in ${WT}."
LIST=no; BUILD=yes; WORKERS=2; CLASSES=(); EXPECTS=(); KEEP=""
while (( $# )); do
  case "$1" in
    --list) LIST=yes; shift ;;
    --class) [[ "${2:-}" =~ ^[A-Za-z][A-Za-z0-9_]{0,100}$ ]] || die "--class needs a test class name"; CLASSES+=("$2"); shift 2 ;;
    --expect) [[ "${2:-}" =~ ^[A-Za-z][A-Za-z0-9_]{0,100}=[1-9][0-9]{0,5}$ ]] || die "--expect needs <Class>=<N>"; EXPECTS+=("$2"); shift 2 ;;
    --workers) [[ "${2:-}" =~ ^([1-3]|auto)$ ]] || die "--workers needs 1, 2, 3 or auto"; WORKERS="$2"; shift 2 ;;
    --no-build) BUILD=no; shift ;;
    --keep-results) [[ "${2:-}" == /* && "${2:-}" != *..* && ! -e "${2:-}" ]] || die "--keep-results needs a NEW absolute directory path"; KEEP="$2"; shift 2 ;;   # for the benchmark script; the console never allows it
    *) die "unknown argument: $1 (see the header of ${SELF})" ;;
  esac
done
GATE=("node" "${HERE}/local-pg-gate.js")
if [[ "${LIST}" == yes ]]; then (( ${#CLASSES[@]} == 0 )) || die "--list takes no other argument"; exec "${GATE[@]}" discover; fi
(( ${#CLASSES[@]} > 0 )) || die "at least one --class is required (use --list to see them)."

if [[ "${WORKERS}" == auto ]]; then n="$(nproc 2>/dev/null || echo 2)"; WORKERS=$(( n / 2 )); (( WORKERS >= 1 )) || WORKERS=1; (( WORKERS <= 3 )) || WORKERS=3; fi
avail_mib="$(awk '/^MemAvailable:/ { printf "%d", $2/1024 }' "${HASM_LOCALPG_MEMINFO:-/proc/meminfo}" 2>/dev/null || true)"
[[ "${avail_mib}" =~ ^[0-9]+$ ]] || { echo "local-pg-test: NOT STARTED: available RAM cannot be determined (fail closed)." >&2; exit 3; }
if (( avail_mib < 4096 )); then echo "local-pg-test: NOT STARTED: only ${avail_mib} MiB RAM available (no new job below 4096 MiB)." >&2; exit 3; fi

FILTER="$("${GATE[@]}" filter $(printf -- '--class %s ' "${CLASSES[@]}"))" || die "could not build the class filter"
[[ -n "${FILTER}" ]] || die "empty filter"
# pre-check of the expectation, so an unknown class or a missing --expect is refused BEFORE a build and a cluster are started
PLAN=(); for c in "${CLASSES[@]}"; do PLAN+=(--class "$c"); done; for e in "${EXPECTS[@]}"; do PLAN+=(--expect "$e"); done
"${GATE[@]}" plan "${PLAN[@]}" || die "refused by the expectation check (see above)"
if [[ -n "${KEEP}" ]]; then mkdir -m 700 -- "${KEEP}"; RESULTS="${KEEP}"; else RESULTS="$(mktemp -d /tmp/hasm-localpg-XXXXXX)"; chmod 700 "${RESULTS}"; trap 'rm -rf -- "${RESULTS}"' EXIT; fi
export HASM_ISO_WORKERS="${WORKERS}" HASM_ONESHOT_RESULTS="${RESULTS}"
echo "local-pg-test: classes=${CLASSES[*]} workers=${WORKERS} build=${BUILD} (LOCAL EVIDENCE; unprivileged one-shot harness, 127.0.0.1:5433 only)"
if [[ "${BUILD}" == yes ]]; then
  command -v dotnet >/dev/null || die "dotnet is required."
  set +e; BUILD_OUT="$(cd "${WT}" && dotnet build src/backend/Hasm.slnx -c Release --no-restore --nologo -v q 2>&1 6<&-)"; BRC=$?; set -e
  if (( BRC != 0 )); then
    echo "${BUILD_OUT}" | tail -n 60 >&2
    if grep -Eq 'NETSDK1004|NETSDK1064|NU1101|NU1102|NU1301|project\.assets\.json|[Rr]estore' <<<"${BUILD_OUT}"; then
      echo "local-pg-test: BUILD REFUSED: NuGet packages are not restored and this entry never restores (no network). The owner must run the existing NuGet prefetch (docs/LOCAL-SDK-INSTALL.md: local-sdk-ctl.js prefetch, or /run dotnet restore) and then rerun this command." >&2
    else echo "local-pg-test: BUILD FAILED (dotnet build --no-restore, exit ${BRC}); fix the compile errors above and rerun." >&2; fi
    exit 1
  fi
fi
set +e
"${HERE}/run-oneshot.sh" --filter "${FILTER}"
RC=$?
set -e
TRX="$(find "${RESULTS}" -name pg-integration.trx -type f 2>/dev/null | head -1)"
if [[ -z "${TRX}" ]]; then echo "local-pg-test: FAIL: no TRX was produced (run-oneshot.sh exit ${RC}); nothing can be verified." >&2; (( RC == 2 )) && exit 2; exit 1; fi
CHK=("${PLAN[@]}")
set +e
GATE_OUT="$("${GATE[@]}" check --trx "${TRX}" "${CHK[@]}")"; GRC=$?
set -e
echo "${GATE_OUT}"
if [[ "${GRC}" == 0 && ( "${RC}" == 0 || "${RC}" == 4 ) ]]; then echo "LOCAL PG GATE: PASS (strict TRX gate: executed == expected, 0 skipped, 0 failed) - LOCAL EVIDENCE, not a Cloud validation."; exit 0; fi
echo "LOCAL PG GATE: FAIL (run-oneshot exit ${RC}, gate exit ${GRC}); read the failures above, fix the code, rerun this same command." >&2
exit 1
