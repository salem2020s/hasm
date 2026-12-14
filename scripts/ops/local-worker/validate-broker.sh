#!/usr/bin/env bash
# One-command validation on Linux/WSL: runs the broker core and end-to-end tests. No network, no credential.
# EXPECTED_TESTS must equal the value in Test-HasmBroker.ps1 (a test enforces it); the run fails on any other count, a failure, a skip or a todo.
set -euo pipefail
cd "$(dirname "$0")"
EXPECTED_TESTS=96
OUT="$(mktemp)"; trap 'rm -f "$OUT"' EXIT
set +e; node --test --test-reporter=tap broker-core.test.js broker-e2e.test.js broker-single.test.js broker-launcher.test.js broker-testenv.test.js broker-fs.test.js >"$OUT" 2>&1; CODE=$?; set -e
grep -E '^(not ok|# (tests|pass|fail|skipped|cancelled|todo))' "$OUT" || true
cnt() { grep -E "^# $1 " "$OUT" | awk '{print $3}'; }
[ "$CODE" -eq 0 ] && [ "$(cnt tests)" = "$EXPECTED_TESTS" ] && [ "$(cnt pass)" = "$EXPECTED_TESTS" ] && [ "$(cnt fail)" = 0 ] && [ "$(cnt skipped)" = 0 ] && [ "$(cnt cancelled)" = 0 ] && [ "$(cnt todo)" = 0 ] || { echo "BROKER VALIDATION FAIL (exit $CODE, expected $EXPECTED_TESTS tests)"; exit 1; }
echo "BROKER VALIDATION PASS ($EXPECTED_TESTS tests)"
