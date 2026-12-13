#!/usr/bin/env bash
# ONE validation entry point of the Local SDK package.
#   scripts/ops/local-sdk-validate.sh [--profile linux-ci|windows-wsl-kit] [--config /etc/hasm-sdk/broker.json] [--kit-dir /mnt/c/HASM/AgentSDK] [--summary-out <file>] [--windows-gates <base64 json>] [--skip-mutation]
# Prints a short human table on stderr and, as the LAST stdout line, ONE machine-readable JSON summary (schema hasm-local-sdk-validation/1) with per-gate status
# PASS/FAIL/SKIPPED/NOT_VERIFIED and an `activation_gates` object (everything not proven stays false). `overall` is PASS only if EVERY required gate is PASS; a skipped or
# unverified required gate makes it NOT_VERIFIED. Exit codes: 0 PASS, 1 FAIL, 4 NOT_VERIFIED.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
command -v node >/dev/null 2>&1 || { echo "ERROR: node is required." >&2; exit 3; }
exec node "${HERE}/local-sdk/tests/validate-driver.js" "$@"
