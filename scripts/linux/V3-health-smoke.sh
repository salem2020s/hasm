#!/usr/bin/env bash
# LW-V3 T-LNX-003: smoke consumer of the documented health endpoints (Cloud owns the routes).
#   GET /api/v1/health        liveness: the process answers 200 with JSON status exactly "healthy"
#   GET /api/v1/health/ready  readiness: 200 with JSON status exactly "ready"; 503 = database not reachable
# Usage: V3-health-smoke.sh [base-url] [--allow-remote]
# Exit codes: 0 alive and ready; 2 not alive, transport failure or unexpected answer; 3 alive but NOT ready; 4 refused usage (non-loopback target without --allow-remote, malformed URL, bad argument).
# The script reads two anonymous coarse answers and prints only status words; it never prints a response body, so a confidential error body cannot be echoed.
# It sends no credential, ignores proxy environment variables and curlrc, follows no redirect. NOT VERIFIED on a real host.
set -euo pipefail

base="${1-http://127.0.0.1:5000}"   # default only when NO argument is given: an explicit empty string is refused by the URL check below
allow_remote="${2:-}"
if [ "$#" -gt 2 ]; then echo "refused: too many arguments" >&2; exit 4; fi
if [ -n "$allow_remote" ] && [ "$allow_remote" != "--allow-remote" ]; then echo "refused: unknown option" >&2; exit 4; fi

# strict URL: scheme://host[:port] with an optional bare "/" - no userinfo, path, query, fragment, whitespace or control characters.
# host: loopback literal / localhost, or (only with --allow-remote) a plain DNS name or IPv4 literal.
port_ok() { [ -z "$1" ] || { [[ "$1" =~ ^[0-9]{1,5}$ ]] && [ "$((10#$1))" -ge 1 ] && [ "$((10#$1))" -le 65535 ]; }; }
url_re='^(https?)://(\[::1\]|[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?)(:([0-9]+))?/?$'
if ! [[ "$base" =~ $url_re ]]; then echo "refused: target must be a plain http(s)://host[:port] URL" >&2; exit 4; fi
host="${BASH_REMATCH[2]}"; port="${BASH_REMATCH[5]}"
if ! port_ok "$port"; then echo "refused: port out of range" >&2; exit 4; fi
base="${base%/}"
case "$host" in
  127.0.0.1|localhost|"[::1]") ;;
  *) if [ "$allow_remote" != "--allow-remote" ]; then echo "refused: target is not loopback (pass --allow-remote to check a remote edge)" >&2; exit 4; fi ;;
esac

# $1 path -> sets fetch_code (http code, "000" on transport failure), fetch_status (the JSON "status" string or "")
fetch() {
  local path="$1" body rc=0
  body="$(mktemp)"
  fetch_code="000"; fetch_status=""
  # -q: no curlrc; --noproxy '*': no proxy regardless of environment; --proto: http(s) only; no -L: redirects are not followed; -g: allow [::1]
  fetch_code="$(curl -q -g --noproxy '*' --proto '=http,https' --silent --show-error --max-time 10 --output "$body" --write-out '%{http_code}' "$base$path" 2>/dev/null)" || rc=$?
  if [ "$rc" -ne 0 ]; then rm -f "$body"; fetch_code="000"; return 0; fi
  fetch_status="$(python3 -I -c 'import json,sys
try:
    d=json.load(open(sys.argv[1],"rb"))
    s=d.get("status") if isinstance(d,dict) else None
    print(s if isinstance(s,str) and "\n" not in s else "")
except Exception:
    print("")' "$body" 2>/dev/null || true)"
  rm -f "$body"
}

fetch /api/v1/health
if [ "$fetch_code" = "000" ]; then echo "not alive (transport failure)"; exit 2; fi
if [ "$fetch_code" != "200" ] || [ "$fetch_status" != "healthy" ]; then echo "not alive (liveness http $fetch_code)"; exit 2; fi

fetch /api/v1/health/ready
case "$fetch_code" in
  200) if [ "$fetch_status" = "ready" ]; then echo "alive and ready"; exit 0; else echo "unexpected readiness answer (http 200, status not ready)"; exit 2; fi ;;
  503) echo "alive but not ready"; exit 3 ;;
  000) echo "unexpected readiness answer (transport failure)"; exit 2 ;;
  *)   echo "unexpected readiness answer (http $fetch_code)"; exit 2 ;;
esac
