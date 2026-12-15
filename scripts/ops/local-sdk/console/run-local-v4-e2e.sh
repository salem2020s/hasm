#!/usr/bin/env bash
# Owner-installed, unprivileged wrapper for the existing external-mode full-stack runner.
# Shared WSL loopback, not a private network namespace. Never run as root.
# Do not install inside the worker checkout. No real credentials or existing DB allowed.
set -euo pipefail
umask 077
die() { printf 'LOCAL E2E REFUSED: %s\n' "$*" >&2; exit 2; }
[[ "$(id -u)" != 0 && "$(id -un)" == salem ]] || die 'run as the dedicated salem WSL user, never root'
[[ $# == 2 ]] || die 'usage: run-local-v4-e2e.sh <LW-V3|LW-V4> <smoke|v4|all>'
task="$1"; suite="$2"
case "$task:$suite" in LW-V3:smoke|LW-V4:smoke|LW-V4:v4|LW-V4:all) ;; *) die 'unsupported task or suite';; esac
ROOT=/home/salem/hasm-local
WT="$ROOT/$task"
[[ -d "$WT/.git" && "$(readlink -f "$WT")" == "$WT" ]] || die 'worker clone missing or noncanonical'
[[ "$(git -C "$WT" branch --show-current)" == "local/$task" ]] || die 'wrong worker branch'
[[ "$(git -C "$WT" remote get-url --push origin)" == no-push://disabled-for-local-worker ]] || die 'worker push guard changed'
BASE="$(cat "$ROOT/kit/tasks/$task.base")"
[[ "$BASE" =~ ^[0-9a-f]{40}$ ]] || die 'invalid owner base'
cmp -s "$ROOT/kit/tasks/$task.base" "$WT/.local-worker/BASE_SHA" || die 'base copy mismatch'
cmp -s "$ROOT/kit/tasks/$task.allowed" "$WT/.local-worker/allowed-paths.txt" || die 'scope copy mismatch'
git -C "$WT" merge-base --is-ancestor "$BASE" HEAD || die 'base is not an ancestor'
# Infrastructure is not part of the V4 write grant. Test specs and product implementation may change.
protected=(scripts/test-pg scripts/e2e-fullstack src/frontend/e2e-fullstack/harness src/frontend/e2e-fullstack/support.ts src/frontend/playwright.fullstack.config.ts)
git -C "$WT" diff --quiet "$BASE" -- "${protected[@]}" || die 'pinned test infrastructure differs from owner base'
[[ -z "$(git -C "$WT" ls-files --others --exclude-standard -- "${protected[@]}")" ]] || die 'untracked infrastructure file'
for x in git bash dotnet node npm npx openssl certutil psql flock mktemp python3 ss; do command -v "$x" >/dev/null || die "missing $x"; done
[[ -x /usr/lib/postgresql/16/bin/initdb ]] || die 'PostgreSQL 16 binaries absent'
[[ -d "$WT/src/frontend/node_modules/@playwright/test" ]] || die 'provision node_modules before launch'
[[ -f "$WT/src/backend/Hasm.Api/obj/project.assets.json" && -f "$WT/src/backend/Hasm.Admin/obj/project.assets.json" ]] || die 'provision NuGet assets before launch'
# Re-exec with a minimal environment BEFORE creating the disposable credentials.
# Explicit caller-only flag is NOT an authorization mechanism; repeat all checks on each invocation.
if [[ "${HASM_V4_E2E_CLEAN:-}" != yes ]]; then
  exec /usr/bin/env -i HOME=/home/salem USER=salem LOGNAME=salem PATH=/usr/local/bin:/usr/bin:/bin LANG=C.UTF-8 TZ=UTC HASM_V4_E2E_CLEAN=yes /bin/bash --noprofile --norc "$0" "$@"
fi
# A wrapper must always start clean. No inherited connection, proxy or live application settings.
[[ -z "${HASM_TEST_PG_ADMIN_CONNECTION:-}${HASM_TEST_PG_ROLE_ADMIN_CONNECTION:-}${HASM_TEST_ROOT:-}" ]] || die 'inherited database settings'
# Serialize with the existing shared PostgreSQL runner. Never recover/stop someone else's cluster.
LOCK=/tmp/hasm-test.lock
[[ ! -L "$LOCK" ]] || die 'shared lock is a symlink'
if [[ ! -e "$LOCK" ]]; then (set -C; : > "$LOCK") 2>/dev/null || true; fi
[[ -f "$LOCK" && ! -L "$LOCK" && -O "$LOCK" ]] || die 'shared lock is not a regular file owned by the worker'
exec 5<"$LOCK"
flock -n 5 || die 'another shared PostgreSQL test is running'
exec 6<"$WT"
flock -n 6 || die 'another test is using this checkout'
listeners="$(ss -H -ltn)" || die 'cannot inspect listening ports'
if awk '{print $4}' <<<"$listeners" | grep -Eq ':(5433|4173|18443|18444)$'; then die 'a required test port is already occupied; no existing service will be touched'; fi
W="$(mktemp -d /tmp/hasm-v4-e2e-XXXXXX)"
[[ "$W" =~ ^/tmp/hasm-v4-e2e-[A-Za-z0-9]{6}$ ]] || die 'unexpected temporary root'
export HASM_TEST_ROOT="$W/cluster"
child=''
cleanup() {
  local rc=$?
  trap - EXIT INT TERM HUP
  if [[ -f "$HASM_TEST_ROOT/.hasm-disposable-test-cluster" ]]; then
    if ! "$WT/scripts/test-pg/destroy-test-cluster.sh" 5<&- 6<&- || [[ -e "$HASM_TEST_ROOT" ]]; then
      printf 'LOCAL E2E CLEANUP REQUIRED: %s (own disposable cluster; no other cluster touched)\n' "$HASM_TEST_ROOT" >&2
      exit 2
    fi
  elif [[ -e "$HASM_TEST_ROOT" ]]; then
    printf 'LOCAL E2E REFUSED CLEANUP: unknown directory %s\n' "$HASM_TEST_ROOT" >&2
    exit 2
  fi
  # Only our private mktemp tree. Keep failure artifacts privately for owner review.
  if [[ $rc == 0 ]]; then rm -rf -- "$W"; else
    printf 'LOCAL E2E: failure artifacts, if any, retained in %s (private, disposable test data)\n' "$W" >&2
  fi
  printf 'LOCAL E2E: disposable PostgreSQL cleanup complete, exit=%s\n' "$rc"
  exit "$rc"
}
on_signal() {
  local code="$1"
  trap '' INT TERM HUP
  if [[ -n "$child" ]]; then kill -TERM "$child" 2>/dev/null || true; wait "$child" 2>/dev/null || true; fi
  exit "$code"
}
trap cleanup EXIT
trap 'on_signal 130' INT
trap 'on_signal 143' TERM HUP
# Preserve the existing runner, but disable implicit package restore/download in its build commands.
# Known paths come from the dedicated worker image. No package install is performed by this wrapper.
DOTNET="$(command -v dotnet)"; NPX="$(command -v npx)"
[[ "$DOTNET" == /usr/bin/dotnet && "$NPX" == /usr/local/bin/npx ]] || die 'unexpected dotnet or npx location'
mkdir -m 700 "$W/bin"
cat > "$W/bin/dotnet" <<'SH'
#!/bin/bash
if [[ "${1:-}" == build ]]; then exec /usr/bin/dotnet "$@" --no-restore; fi
exec /usr/bin/dotnet "$@"
SH
cat > "$W/bin/npx" <<'SH'
#!/bin/bash
exec /usr/local/bin/npx --offline --no-install "$@"
SH
chmod 700 "$W/bin/dotnet" "$W/bin/npx"
export PATH="$W/bin:/usr/local/bin:/usr/bin:/bin"
export npm_config_offline=true npm_config_yes=false DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Playwright grep matches the full title (project/file/describe/test), not just the test name.
args=()
case "$suite" in smoke) args=(--grep 'E2E-001\b');; v4) args=(--grep 'E2E-LWV3-');; all) ;; esac
# Reject a wrong selector before expensive build, database creation or seeding.
# The list-only import needs a state file, but no real credentials or running service.
printf '%s\n' '{"webUrl":"https://127.0.0.1:18444"}' > "$W/list-state.json"
if ! (cd "$WT/src/frontend" && HASM_E2E_STATE_FILE="$W/list-state.json" HASM_E2E_ARTIFACT_DIR="$W/list-artifacts" npx playwright test -c playwright.fullstack.config.ts --list "${args[@]}") > "$W/discovery.log" 2>&1; then
  cat "$W/discovery.log" >&2
  die 'Playwright discovery failed before creating a database'
fi
cat "$W/discovery.log"
grep -Eq '^Total: [1-9][0-9]* tests? in [1-9][0-9]* files?' "$W/discovery.log" || die 'no tests selected; database was not created'
rm -f -- "$W/list-state.json"
# Use only the sanctioned cluster creator. It refuses a non-disposable or occupied database.
"$WT/scripts/test-pg/new-test-cluster.sh" 5<&- 6<&-
# Generated by that script, outside the checkout; credentials are fresh, test-only and never printed.
source "$HASM_TEST_ROOT/secrets/test-env.sh"
[[ "$HASM_TEST_PG_ADMIN_CONNECTION" == 'Host=127.0.0.1;Port=5433;Username=hasm_test_admin;'* && "$HASM_TEST_PG_ROLE_ADMIN_CONNECTION" == 'Host=127.0.0.1;Port=5433;Username=hasm_test_roleadmin;'* ]] || die 'unexpected disposable connection'
export HASM_E2E_EXTERNAL_PG_DISPOSABLE=yes-this-server-is-disposable
export HASM_E2E_API_PORT=18443 HASM_E2E_WEB_PORT=18444 HASM_E2E_ARTIFACT_DIR="$W/artifacts"
export PLAYWRIGHT_BROWSERS_PATH=/home/salem/.cache/ms-playwright

printf 'LOCAL E2E: %s %s, shared disposable loopback 5433, no root, no restore\n' "$task" "$suite"
# The runner uses its own signal forwarding and teardown. It must not inherit the lock fds.
"$WT/scripts/e2e-fullstack/run.sh" "${args[@]}" 5<&- 6<&- &
child=$!
set +e
wait "$child"; rc=$?
set -e
child=''
exit "$rc"
