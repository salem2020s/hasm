#!/usr/bin/env bash
# Local-first CI: run, as closely as possible, the hosted required checks of .github/required-checks.json for the paths changed vs origin/main.
# Usage: scripts/ops/local-ci.sh [--fast | --full] [--only <check>[,<check>]] [--list] [--base <ref>]
#   (default) checks whose paths match the changed files; fails closed to ALL checks when classification/diff fails or is unclear
#   --fast    only the quick always-on checks (docs-traceability, ci-guard, secret-scan, guard-selftest); intended for docs/tooling changes
#   --full    every check, regardless of changed paths
#   --only    run exactly the named check(s)        --list  show checks, whether selected, and parity (no execution)
# Prints PASS/FAIL/SKIPPED(reason)/DURATION per check; exit 1 on any FAIL. A SKIPPED check is never reported as passed (see docs/LOCAL-CI-PARITY.md).
# Safety: never uses port 5432 or any existing database; PostgreSQL tests only via scripts/test-pg/run-isolated.sh (private namespace, own 5433 cluster); on the Cloud VM via scripts/test-pg/cloud-validate.sh. No secrets.
set -uo pipefail
ROOT="$(git rev-parse --show-toplevel)" || exit 2
cd "$ROOT"
MODE=auto; ONLY=""; LIST=0; BASE="origin/main"
while [ $# -gt 0 ]; do
  case "$1" in
    --fast) MODE=fast;; --full) MODE=full;; --list) LIST=1;;
    --only) ONLY="${2:-}"; shift;; --base) BASE="${2:-}"; shift;;
    -h|--help) sed -n 2,9p "$0"; exit 0;;
    *) echo "unknown option: $1" >&2; exit 2;;
  esac; shift
done
ALL="docs-traceability ci-guard secret-scan dependency-scan guard-selftest errorcodes-parity frontend-build-test e2e-smoke ui-geometry desktop-build backend-build-test postgres-integration e2e-fullstack picomatch-policy-validation picomatch-artifact-inspection"
NOLOCAL="merge-gate"
FAST="docs-traceability ci-guard secret-scan guard-selftest"

# ---- selection -------------------------------------------------------------------------------------------------------------------------
select_checks() {
  python3 - "$BASE" "$ALL" <<'PY'
import sys,json,subprocess,fnmatch,re
base,allc=sys.argv[1],sys.argv[2].split()
def allout(): print(" ".join(allc)); sys.exit(0)
try:
    cfg=json.load(open(".github/required-checks.json"))["checks"]
    d=subprocess.run(["git","diff","-z","--name-only","-M",base+"...HEAD"],capture_output=True,check=True).stdout
    w=subprocess.run(["git","status","--porcelain","-z","--untracked-files=all"],capture_output=True,check=True).stdout
    files={x.decode() for x in d.split(b"\0") if x}
    for e in w.split(b"\0"):
        if len(e)>3: files.add(e[3:].decode())
except Exception as ex:
    sys.stderr.write("selection failed (%s): failing closed to all checks\n"%ex); allout()
def rx(g):
    out=""; i=0
    while i<len(g):
        if g.startswith("**/",i): out+="(?:.*/)?"; i+=3
        elif g.startswith("**",i): out+=".*"; i+=2
        elif g[i]=="*": out+="[^/]*"; i+=1
        else: out+=re.escape(g[i]); i+=1
    return re.compile("^"+out+"$")
sel=[]
for c in cfg:
    if any(rx(p).match(f) for p in c["paths"] for f in files): sel.append(c["name"])
known={c["name"] for c in cfg}
# checks we run that are not in the registry or vice versa -> fail closed
if not known<=set(allc)|{"merge-gate"}: allout()
print(" ".join(n for n in allc if n in sel))
PY
}

parity() { case "$1" in
  docs-traceability|ci-guard|secret-scan|guard-selftest) echo "exact";;
  dependency-scan) echo "partial (needs network to the npm registry; NuGet vulnerable scan needs nuget.org)";;
  errorcodes-parity|frontend-build-test|backend-build-test|desktop-build) echo "exact commands; local OS/toolchain";;
  postgres-integration) echo "same tests; 1 isolated cluster, not 4 hosted shards";;
  e2e-smoke|ui-geometry) echo "same commands; pre-installed Chromium via env shim (revision/fonts may differ; geometry is font-sensitive; --trace off)";;
  e2e-fullstack) echo "same harness (local mode: private netns + own 5433 cluster, not the hosted container); needs root+unshare; browser shim if revision differs";;
  picomatch-artifact-inspection) echo "NOT reproducible locally: always SKIPPED (Windows NSIS installer, hosted runner)";;
  picomatch-*) echo "partial (Linux; the NSIS installer inspection is Windows-only)";;
  *) echo "?";; esac; }

if [ -n "$ONLY" ]; then SEL="${ONLY//,/ }"
elif [ "$MODE" = full ]; then SEL="$ALL"
elif [ "$MODE" = fast ]; then SEL="$FAST"
else SEL="$(select_checks)"; fi

if [ "$LIST" = 1 ]; then
  printf '%-34s %-9s %s\n' CHECK SELECTED PARITY
  for c in $ALL; do s=no; case " $SEL " in *" $c "*) s=yes;; esac; printf '%-34s %-9s %s\n' "$c" "$s" "$(parity "$c")"; done
  printf '%-34s %-9s %s\n' "$NOLOCAL" "never" "cannot reproduce locally (hosted merge gate: verify-head waits on GitHub check runs of the exact SHA)"
  exit 0
fi

# ---- commands --------------------------------------------------------------------------------------------------------------------------
LOGDIR="$(mktemp -d /tmp/hasm-local-ci-XXXXXX)"
FE=src/frontend
need() { command -v "$1" >/dev/null 2>&1 || { echo "missing tool: $1" >&2; return 78; }; }
# Browser shim (env only, no workflow/config edit): when `playwright install chromium` cannot download (proxy) but a pre-installed Chromium of a DIFFERENT revision exists
# (PRE=/opt/pw-browsers/chromium-<rev>), expose it under the revision this Playwright expects through a private PLAYWRIGHT_BROWSERS_PATH of symlinks. Sets PW_SHIM=1.
pw_shim() {
  PW_SHIM=0; local pre="${HASM_PW_PREINSTALLED:-/opt/pw-browsers}" exe want src
  exe="$(cd $FE && node -e "console.log(require('playwright-core').chromium.executablePath())" 2>/dev/null)" || return 1
  [ -x "$exe" ] && return 0                                  # the expected revision is already installed: nothing to do
  want="$(basename "$(dirname "$(dirname "$exe")")")"
  src="$(ls -d "$pre"/chromium-[0-9]* 2>/dev/null | head -1)"; [ -n "$src" ] && [ -x "$src/chrome-linux64/chrome" ] || return 1
  local d="$LOGDIR/pw-browsers"; mkdir -p "$d/$want" && ln -sfn "$src/chrome-linux64" "$d/$want/chrome-linux" && touch "$d/$want/INSTALLATION_COMPLETE"
  export PLAYWRIGHT_BROWSERS_PATH="$d"; PW_SHIM=1; echo "playwright browser shim: $want -> $src (local fonts/browser revision differ from hosted)"
}
pw_ready() { pw_shim || true; [ "$PW_SHIM" = 1 ] || (cd $FE && npx playwright install chromium); }
fe_install() { [ -d "$FE/node_modules" ] || (cd $FE && npm ci); }

run_check() { case "$1" in
  docs-traceability) need node && node tools/verify/check-docs.js;;
  ci-guard) need node && node tools/verify/ci-guard.js --base "$BASE";;
  secret-scan) need node && node tools/verify/scan-secrets.js;;
  guard-selftest) need node && need python3 && node --test tools/verify/tests/*.test.js && node tools/verify/check-qa.js \
      && python3 -m unittest discover -s scripts/session/tests -p 'test_*.py' && bash scripts/session/tests/test_lock_deadlines.sh;;
  dependency-scan) need npm && node --test tools/verify/dependency-audit-policy.test.cjs && (cd $FE && npm ci && npm audit --omit=dev --audit-level=high --registry=https://registry.npmjs.org) \
      && node tools/verify/dependency-audit-policy.cjs --root .;;
  errorcodes-parity) need npm && fe_install && (cd $FE && npx vitest run src/errorCodes.test.ts);;
  frontend-build-test) need npm && fe_install && (cd $FE && npm run typecheck && npm test && npm run build);;
  e2e-smoke) need npm && fe_install && pw_ready && (cd $FE && npx playwright test --trace off);;
  ui-geometry) need npm && fe_install && node --test tools/verify/tests/known-gaps.test.js \
      && pw_ready && (cd $FE && VITE_API_BASE_URL=http://127.0.0.1:9 VITE_E2E_WORKSPACE=1 VITE_E2E_LOCATE=1 npm run build \
          && PLAYWRIGHT_JSON_OUTPUT_NAME="$LOGDIR/ui-geometry-report.json" npm run test:geometry -- --reporter=list,json \
          && node e2e-geometry/check-run.cjs "$LOGDIR/ui-geometry-report.json");;
  desktop-build) need cargo && fe_install && (cd src/desktop && npm ci && npx tauri build --debug --no-bundle);;
  backend-build-test)
      need dotnet && need node || return $?
      # every schema generator --check step of backend.yml, taken verbatim from the workflow
      steps=$(grep -oE 'node tools/(schema/[A-Za-z0-9._-]+\.cjs --check|loadtest/tests/smoke\.test\.js)' .github/workflows/backend.yml | sort -u)
      [ -n "$steps" ] || { echo "no schema --check steps found in backend.yml (format changed?): failing closed"; return 1; }
      printf '%s\n' "$steps" | while read -r cmd; do
        case "$cmd" in *smoke*) node --test tools/loadtest/tests/smoke.test.js;; *) $cmd;; esac || exit 1
      done || return 1
      dotnet restore src/backend/Hasm.slnx && dotnet build src/backend/Hasm.slnx --no-restore --configuration Release && dotnet test src/backend/Hasm.slnx --no-build --configuration Release;;
  postgres-integration)
      need dotnet && [ "$(id -u)" = 0 ] && need unshare || { echo "needs root + unshare for scripts/test-pg/run-isolated.sh"; return 78; }
      if [ -d /root/.ccr ] || [ "${HASM_CLOUD_VM:-}" = 1 ]; then
        # Cloud VM (owner policy 2026-12-12, docs/CLOUD-PG-VALIDATION.md): the only PostgreSQL entry point is cloud-validate.sh, for the COMMITTED and PUSHED HEAD, run from origin/main's copy.
        # HASM_CLOUD_TRUSTED_REF is lead-only (a batch/PR branch with an independent review record bound to this SHA); everything else must be on origin/main.
        head_sha=$(git rev-parse HEAD) || return 1
        if [ -n "$(git status --porcelain)" ]; then
          echo "postgres-integration on the Cloud VM validates only the committed and pushed HEAD $head_sha; the working tree has uncommitted or untracked changes that would NOT be tested: commit and push first. NOT VERIFIED (docs/CLOUD-PG-VALIDATION.md)"; return 78
        fi
        git fetch -q origin main 2>/dev/null || { echo "git fetch of origin main failed: a possibly stale wrapper would be used; NOT VERIFIED (docs/CLOUD-PG-VALIDATION.md)"; return 78; }
        if ! git merge-base --is-ancestor "$head_sha" origin/main 2>/dev/null && [ -z "${HASM_CLOUD_TRUSTED_REF:-}" ]; then
          echo "postgres-integration on the Cloud VM validates only pushed commits: HEAD $head_sha is not contained in origin/main and HASM_CLOUD_TRUSTED_REF (lead only) is not set; NOT VERIFIED (docs/CLOUD-PG-VALIDATION.md)"; return 78
        fi
        if ! git cat-file -e origin/main:scripts/test-pg/cloud-validate.sh 2>/dev/null; then
          echo "origin/main does not contain scripts/test-pg/cloud-validate.sh yet (the adoption PR must merge first); the tested branch's own copy is never used to grade itself. NOT VERIFIED"; return 78
        fi
        wd=$(mktemp -d /root/hasm-cloud-wrapper.XXXXXX) || return 1
        git show origin/main:scripts/test-pg/cloud-validate.sh > "$wd/cloud-validate.sh" || { rm -rf "$wd"; return 1; }
        echo "using origin/main's cloud-validate.sh, sha256 $(sha256sum "$wd/cloud-validate.sh" | cut -d' ' -f1)"
        bash "$wd/cloud-validate.sh" --sha "$head_sha" ${HASM_CLOUD_TRUSTED_REF:+--trusted-ref "$HASM_CLOUD_TRUSTED_REF"}; cv_rc=$?
        rm -rf "$wd"
        if [ "$cv_rc" = 3 ]; then echo "admission refused (machine not quiet, nothing was run): NOT VERIFIED, not a test failure"; return 78; fi
        if [ "$cv_rc" = 4 ]; then echo "dispatch gate timed out (machine busy while the run waited; the remaining shards were NOT RUN): NOT VERIFIED, not a test failure"; return 78; fi
        return "$cv_rc"
      else
        bash scripts/test-pg/run-isolated.sh "$ROOT" --build
      fi;;
  e2e-fullstack)
      need dotnet && need node && need openssl && need certutil && need psql && need flock && fe_install || return $?
      { [ "$(id -u)" = 0 ] && need unshare && unshare --net -- true 2>/dev/null && [ -x /usr/lib/postgresql/16/bin/initdb ]; } || { echo "needs root, unshare --net and PostgreSQL 16 server binaries"; return 78; }
      pw_ready || return 78
      # Same isolation pattern as postgres-integration (run-isolated.sh): the harness takes one of 2 capacity tokens (/tmp/hasm-iso-capacity), no /tmp/hasm-test.lock.
      # LOCAL mode of the harness: private network namespace, own cluster on 127.0.0.1:5433 inside it; never 5432. External-PG variables are unset so the external mode is not selected.
      HASM_ISO_WORKERS="${HASM_ISO_WORKERS:-2}" env -u HASM_TEST_PG_ADMIN_CONNECTION -u HASM_TEST_PG_ROLE_ADMIN_CONNECTION bash scripts/e2e-fullstack/run.sh;;
  picomatch-policy-validation) need npm && node --test tools/verify/dependency-audit-policy.test.cjs tools/verify/inspect-production-artifacts.test.cjs \
      && fe_install && (cd $FE && npm run typecheck && npm test && npm run build) && node tools/verify/validate-picomatch-policy.cjs --root . \
      && node tools/verify/inspect-production-artifacts.cjs capture --root .;;
  picomatch-artifact-inspection) echo "needs the Windows NSIS release installer build (hosted windows runner)"; return 78;;
  merge-gate) echo "hosted-only: verify-head waits for GitHub check runs on the exact SHA"; return 78;;
  *) echo "unknown check: $1" >&2; return 98;;
esac; }

# ---- run -------------------------------------------------------------------------------------------------------------------------------
echo "local-ci: base=$BASE mode=$MODE selected: ${SEL:-<none>}   logs: $LOGDIR"
FAILS=0; SKIPS=0; RES=()
for c in $SEL; do
  t0=$(date +%s); run_check "$c" >"$LOGDIR/$c.log" 2>&1; rc=$?; d=$(( $(date +%s) - t0 ))
  case $rc in
    0) st=PASS;;
    78) SKIPS=$((SKIPS+1)); st="SKIPPED (cannot reproduce locally: $(tail -n1 "$LOGDIR/$c.log"))";;
    *) st=FAIL; FAILS=$((FAILS+1));;
  esac
  line="$(printf '%-32s %s  [%ss]' "$c" "$st" "$d")"; echo "$line"; RES+=("$line")
  [ "$st" = FAIL ] && { echo "  --- last lines of $LOGDIR/$c.log"; tail -n 8 "$LOGDIR/$c.log" | sed 's/^/  | /'; }
done
echo "---- summary"; printf '%s\n' "${RES[@]:-}"
echo "NOT PASSED (skipped, run only on hosted CI): $SKIPS"; [ -n "$SEL" ] || { echo "no checks selected: nothing was run"; exit 1; }
echo "FAIL=$FAILS  (SKIPPED checks are NOT passed: they run only on hosted CI; see docs/LOCAL-CI-PARITY.md)"
[ "$FAILS" -eq 0 ] || exit 1
