#!/usr/bin/env bash
# One-command validation on Linux/WSL: runs the broker core and end-to-end tests. No network, no credential.
set -euo pipefail
cd "$(dirname "$0")"
node --test broker-core.test.js broker-e2e.test.js broker-single.test.js broker-launcher.test.js broker-testenv.test.js
