#!/usr/bin/env bash
# LW-V3 T-LNX-003: smoke consumer of the documented health endpoints (Cloud owns the routes).
#   GET /api/v1/health        liveness: the process answers (200, status "healthy")
#   GET /api/v1/health/ready  readiness: the system database is reachable (200 ready, 503 not ready)
# Exit codes: 0 alive and ready; 2 not alive or unexpected answer; 3 alive but NOT ready; 4 refused usage (non-loopback target without --allow-remote, or bad argument).
# The script reads two anonymous coarse answers and prints only the status words; it never prints a response body, so a confidential error body cannot be echoed.
# It sends no credential. NOT VERIFIED on a real host.
set -euo pipefail

base="${1:-http://127.0.0.1:5000}"
allow_remote="${2:-}"

case "$base" in
  http://127.0.0.1:*|http://localhost:*|http://\[::1\]:*|https://127.0.0.1:*|https://localhost:*) ;;
  http://*|https://*)
    if [ "$allow_remote" != "--allow-remote" ]; then echo "refused: target is not loopback (pass --allow-remote to check a remote edge)" >&2; exit 4; fi ;;
  *) echo "refused: target must be an http(s) URL" >&2; exit 4 ;;
esac
if [ -n "$allow_remote" ] && [ "$allow_remote" != "--allow-remote" ]; then echo "refused: unknown option" >&2; exit 4; fi

fetch() { # prints "<http-code> <body-has-marker>" for the path and marker; never the body
  local path="$1" marker="$2" body code
  body="$(mktemp)"
  trap 'rm -f "$body"' RETURN
  code="$(curl --silent --show-error --max-time 10 --output "$body" --write-out '%{http_code}' "$base$path" || true)"
  if grep -q "$marker" "$body" 2>/dev/null; then echo "$code yes"; else echo "$code no"; fi
}

read -r live_code live_ok <<<"$(fetch /api/v1/health '"healthy"')"
if [ "$live_code" != "200" ] || [ "$live_ok" != "yes" ]; then echo "not alive (liveness http $live_code)"; exit 2; fi

read -r ready_code ready_ok <<<"$(fetch /api/v1/health/ready '"status"')"
case "$ready_code" in
  200) echo "alive and ready"; exit 0 ;;
  503) echo "alive but not ready"; exit 3 ;;
  *)   echo "unexpected readiness answer (http $ready_code)"; exit 2 ;;
esac
