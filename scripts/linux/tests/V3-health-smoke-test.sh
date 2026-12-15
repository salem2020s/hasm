#!/usr/bin/env bash
# LW-V3 T-LNX-003: tests of V3-health-smoke.sh against a LOOPBACK stub server (python3 http.server, ephemeral port). No external network, no root, no real service.
# Run: bash scripts/linux/tests/V3-health-smoke-test.sh
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
smoke="$root/scripts/linux/V3-health-smoke.sh"
pass=0; fail=0
ok()  { pass=$((pass+1)); echo "ok   $1"; }
bad() { fail=$((fail+1)); echo "FAIL $1"; }

tmp="$(mktemp -d)"; pids=()
cleanup() { for p in "${pids[@]:-}"; do [ -n "$p" ] && kill "$p" 2>/dev/null; done; rm -rf "$tmp"; }
trap cleanup EXIT

# start_stub <live-code> <ready-code> -> sets $port
start_stub() {
  rm -f "$tmp/port"
  # optional $3/$4: override the 200 liveness / readiness body (raw string)
  python3 -I - "$1" "$2" "$tmp/port" "${3:-}" "${4:-}" >/dev/null 2>&1 <<'PY' &
import sys, http.server
live, ready, portfile = int(sys.argv[1]), int(sys.argv[2]), sys.argv[3]
live_body, ready_body = sys.argv[4].encode(), sys.argv[5].encode()
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path == "/api/v1/health":
            code, body = live, (live_body or b'{"status":"healthy","service":"hasm-api"}') if live == 200 else b'oops stack trace canary-secret-body'
        elif self.path == "/api/v1/health/ready":
            code, body = ready, (ready_body or b'{"status":"ready"}') if ready == 200 else b'{"status":"database_unavailable","detail":"canary-secret-body"}'
        else:
            code, body = 404, b'nope'
        self.send_response(code)
        if code in (301, 302): self.send_header("Location", "http://127.0.0.1:1/")
        self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
    def log_message(self, *a): pass
s = http.server.HTTPServer(("127.0.0.1", 0), H)
open(portfile, "w").write(str(s.server_address[1]))
s.serve_forever()
PY
  pids+=("$!")
  for _ in $(seq 1 50); do [ -s "$tmp/port" ] && break; sleep 0.1; done
  port="$(cat "$tmp/port")"
}

run() { out="$(bash "$smoke" "$@" 2>&1)"; rc=$?; }
expect() { # description expected-rc
  if [ "$rc" -eq "$2" ]; then ok "$1"; else bad "$1 (rc $rc, out: $out)"; fi
}

start_stub 200 200; run "http://127.0.0.1:$port"; expect "alive and ready exits 0" 0
echo "$out" | grep -q "alive and ready" && ok "ready message printed" || bad "ready message printed"

start_stub 200 503; run "http://127.0.0.1:$port"; expect "alive but not ready exits 3 (health and readiness are distinguished)" 3
if echo "$out" | grep -q "canary-secret-body"; then bad "readiness error body is never echoed"; else ok "readiness error body is never echoed"; fi

start_stub 500 200; run "http://127.0.0.1:$port"; expect "not alive exits 2 even if readiness would pass" 2
if echo "$out" | grep -q "canary-secret-body"; then bad "liveness error body is never echoed"; else ok "liveness error body is never echoed"; fi

start_stub 200 404; run "http://127.0.0.1:$port"; expect "unexpected readiness status exits 2" 2

run "http://127.0.0.1:1"; expect "connection refused exits 2" 2

run "http://example.invalid:5000"; expect "non-loopback target is refused (4) before any request" 4
run "http://example.invalid:5000" --bogus; expect "unknown option is refused (4)" 4
run "ftp://127.0.0.1:5000"; expect "non-http scheme is refused (4)" 4

# exact JSON status validation: a substring match is not enough
start_stub 200 200 '{"status":"unhealthy"}'; run "http://127.0.0.1:$port"; expect "liveness status \"unhealthy\" (contains healthy) exits 2" 2
start_stub 200 200 '{"note":"healthy"}'; run "http://127.0.0.1:$port"; expect "liveness without a status field exits 2" 2
start_stub 200 200 'not json "healthy"'; run "http://127.0.0.1:$port"; expect "liveness non-JSON body exits 2" 2
start_stub 200 200 '[{"status":"healthy"}]'; run "http://127.0.0.1:$port"; expect "liveness JSON array exits 2" 2
start_stub 200 200 '' '{"status":"degraded"}'; run "http://127.0.0.1:$port"; expect "readiness 200 with status degraded exits 2" 2
start_stub 200 200 '' '{"status":"not-ready"}'; run "http://127.0.0.1:$port"; expect "readiness 200 with status not-ready exits 2" 2
start_stub 200 200 '' 'garbage'; run "http://127.0.0.1:$port"; expect "readiness 200 non-JSON exits 2" 2
start_stub 302 200; run "http://127.0.0.1:$port"; expect "a redirect is not followed and is not alive (2)" 2

# proxy isolation: a dead proxy in the environment must not affect a loopback check
start_stub 200 200
out="$(HTTP_PROXY=http://127.0.0.1:1 http_proxy=http://127.0.0.1:1 ALL_PROXY=http://127.0.0.1:1 all_proxy=http://127.0.0.1:1 bash "$smoke" "http://127.0.0.1:$port" 2>&1)"; rc=$?
expect "proxy environment variables are ignored" 0
# curlrc isolation: a hostile ~/.curlrc is not read
mkdir -p "$tmp/home"; echo 'proxy = "http://127.0.0.1:1"' > "$tmp/home/.curlrc"
out="$(HOME="$tmp/home" bash "$smoke" "http://127.0.0.1:$port" 2>&1)"; rc=$?
expect "curlrc is ignored" 0

# strict URL parsing: lookalikes and smuggling forms are refused (4) before any request
for u in "http://127.0.0.1:80@example.invalid/" "http://127.0.0.1.example.invalid:5000" "http://localhost.example.invalid:5000" "http://127.0.0.1:5000/path" "http://127.0.0.1:5000?x=1" "http://127.0.0.1:5000#f" "http://user@127.0.0.1:5000" "http://127.0.0.1:99999" "http://127.0.0.1:0" "http://127.0.0.1:" "http:// 127.0.0.1:5000" "http://127.0.0.1:5000 " "" "127.0.0.1:5000" "http://[::1" "http://127.0.0.1:5000\\evil"; do
  run "$u"; expect "malformed or lookalike URL refused: '$u'" 4
done
run "http://127.0.0.1:$port/" "--allow-remote" ; [ "$rc" -eq 0 ] && ok "trailing slash accepted" || bad "trailing slash accepted (rc $rc)"
run "http://127.0.0.1:$port" --allow-remote extra; expect "extra argument refused (4)" 4

echo "passed=$pass failed=$fail"
[ "$fail" -eq 0 ]
