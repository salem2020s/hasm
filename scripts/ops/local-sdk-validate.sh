#!/usr/bin/env bash
# ONE validation entry point of the Local SDK package.
#   scripts/ops/local-sdk-validate.sh [--profile linux-ci|windows-wsl-kit] [--config /etc/hasm-sdk/broker.json] [--skip-mutation]
# Prints a short human table on stderr and, as the LAST stdout line, ONE machine-readable JSON summary (schema hasm-local-sdk-validation/1) with per-gate status
# PASS/FAIL/SKIPPED/NOT_VERIFIED and an `activation_gates` object (everything not proven stays false). Exit 0 only if every non-activation gate of the profile passes.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
command -v node >/dev/null 2>&1 || { echo "ERROR: node is required." >&2; exit 3; }
exec node "${HERE}/local-sdk/tests/validate-driver.js" "$@"
