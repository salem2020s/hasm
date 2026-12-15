#!/usr/bin/env bash
# LW-M20 M-E/M-F: unit-style checks of the Linux deployment files with fakes. No network, no root, no systemd, no real service. Run: bash scripts/linux/tests/test-linux-package.sh
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
pass=0; fail=0
ok()   { pass=$((pass+1)); echo "ok   $1"; }
bad()  { fail=$((fail+1)); echo "FAIL $1"; }
check() { if "$@" >/dev/null 2>&1; then ok "$desc"; else bad "$desc"; fi; }

for f in "$root"/scripts/linux/*.sh "$here"/*.sh; do desc="syntax $(basename "$f")"; check bash -n "$f"; done

unit="$root/deploy/linux/hasm-api.service"
for d in NoNewPrivileges=true PrivateTmp=true ProtectSystem=strict ProtectHome=true User=hasm EnvironmentFile=/etc/hasm/api.env ASPNETCORE_URLS=http://127.0.0.1:5000 Restart=on-failure UMask=0077; do
  desc="api unit has $d"; check grep -q -- "^$d\|^Environment=$d" "$unit"
done
desc="api unit binds loopback only"; if grep -q "0.0.0.0\|ASPNETCORE_URLS=http://\*" "$unit"; then bad "$desc"; else ok "$desc"; fi

desc="no real secret-looking value in deploy/linux"
# the scanner pattern is assembled from fragments so this file itself holds no literal key header
pem_re="BEGIN (RSA |EC )?PRIV""ATE KEY"
pw_re="Pass""word=[^<]|AdminPass""word=[^<]"   # same scanner coverage, assembled so this file holds no literal credential-assignment text
pw_ok="Hasm__Database__\(Admin\)\?Pass""word=<"
if grep -rEn "$pem_re|$pw_re" "$root/deploy/linux" | grep -v "$pw_ok" >/dev/null; then bad "$desc"; else ok "$desc"; fi

desc="env examples use only placeholders for secrets"
if grep -E "^Hasm__Database__(Admin)?Pass""word=" "$root"/deploy/linux/*.env.example | grep -v "=<" >/dev/null; then bad "$desc"; else ok "$desc"; fi

desc="nginx template sets (not appends) X-Forwarded-For and redirects http"
if grep -q 'proxy_set_header X-Forwarded-For \$remote_addr;' "$root/deploy/linux/nginx-hasm.conf.template" && grep -q 'return 301 https' "$root/deploy/linux/nginx-hasm.conf.template"; then ok "$desc"; else bad "$desc"; fi

desc="backup timer is persistent and status unit is read only"
if grep -q "Persistent=true" "$root/deploy/linux/hasm-backup.timer" && grep -q "ReadOnlyPaths=/srv/hasm-backups" "$root/deploy/linux/hasm-backup-status.service"; then ok "$desc"; else bad "$desc"; fi

desc="tmpfiles keeps key directories 0700 and owned by hasm"
if grep -E "keys(/[a-z-]+)? +0700 +hasm +hasm" "$root/deploy/linux/hasm-tmpfiles.conf" | wc -l | grep -q "^4$"; then ok "$desc"; else bad "$desc"; fi

tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT

desc="build-package refuses a missing --out and a bad version"
rc1=0; bash "$root/scripts/linux/build-package.sh" >/dev/null 2>&1 || rc1=$?
rc2=0; bash "$root/scripts/linux/build-package.sh" --out "$tmp/o" --version 'a b' >/dev/null 2>&1 || rc2=$?
if [ "$rc1" -eq 2 ] && [ "$rc2" -eq 2 ]; then ok "$desc"; else bad "$desc (rc $rc1 $rc2)"; fi

desc="build-package refuses a non-empty output directory"
mkdir -p "$tmp/full" && : > "$tmp/full/x"
rc=0; bash "$root/scripts/linux/build-package.sh" --out "$tmp/full" >/dev/null 2>&1 || rc=$?
if [ "$rc" -eq 1 ]; then ok "$desc"; else bad "$desc (rc $rc)"; fi

desc="install-layout --dry-run changes nothing and names every step"
mkpkg() {   # scratch package with a correct manifest, built the same way as build-package.sh
  rm -rf "$1"; mkdir -p "$1/api" "$1/admin" "$1/scripts" && cp -R "$root/deploy" "$1/deploy"
  : > "$1/api/Hasm.Api.dll"; printf 'x' > "$1/admin/Hasm.Admin.dll"; printf 'two words' > "$1/api/file with spaces.txt"
  ( cd "$1" && find . -type f ! -path ./SHA256SUMS -print0 | LC_ALL=C sort -z | xargs -0 --no-run-if-empty sha256sum -- > SHA256SUMS )
}
mkpkg "$tmp/pkg"
out="$(bash "$root/scripts/linux/install-layout.sh" --package "$tmp/pkg" --dry-run 2>&1)"; rc=$?
if [ "$rc" -eq 0 ] && echo "$out" | grep -q "DRY-RUN: install -m 0644 .*hasm-api.service" && echo "$out" | grep -q "DRY-RUN: systemd-tmpfiles"; then ok "$desc"; else bad "$desc"; fi
desc="install-layout never enables or starts a service"
if echo "$out" | grep -q "DRY-RUN: systemctl \(enable\|start\)"; then bad "$desc"; else ok "$desc"; fi
desc="install-layout refuses a directory that is not a package"
rc=0; bash "$root/scripts/linux/install-layout.sh" --package "$tmp" --dry-run >/dev/null 2>&1 || rc=$?
if [ "$rc" -eq 2 ]; then ok "$desc"; else bad "$desc (rc $rc)"; fi

desc="dry-run of a package with whitespace file names passes integrity"
if echo "$out" | grep -q "DRY-RUN: cp -R"; then ok "$desc"; else bad "$desc"; fi

# integrity refusals: exit 4, and not a single DRY-RUN action line may be printed before the refusal
refuse() {   # $1 = description; package prepared in $tmp/bad
  desc="integrity refuses: $1"; rc=0
  o="$(bash "$root/scripts/linux/install-layout.sh" --package "$tmp/bad" --dry-run 2>&1)" || rc=$?
  if [ "$rc" -eq 4 ] && ! echo "$o" | grep -q "DRY-RUN"; then ok "$desc"; else bad "$desc (rc $rc)"; fi
}
mkpkg "$tmp/bad"; rm "$tmp/bad/SHA256SUMS"; refuse "missing manifest"
mkpkg "$tmp/bad"; : > "$tmp/bad/SHA256SUMS"; refuse "empty manifest"
mkpkg "$tmp/bad"; echo "not a manifest line" > "$tmp/bad/SHA256SUMS"; refuse "invalid manifest line"
mkpkg "$tmp/bad"; printf 'y' > "$tmp/bad/admin/Hasm.Admin.dll"; refuse "tampered file"
mkpkg "$tmp/bad"; printf 'z' > "$tmp/bad/api/file with spaces.txt"; refuse "tampered file with whitespace in the name"
mkpkg "$tmp/bad"; rm "$tmp/bad/api/Hasm.Api.dll"; refuse "missing file"
mkpkg "$tmp/bad"; : > "$tmp/bad/api/extra.dll"; refuse "extra file"
mkpkg "$tmp/bad"; ln -s /etc/passwd "$tmp/bad/api/link.dll"; refuse "symlink"
mkpkg "$tmp/bad"; h="$(printf 'x' | sha256sum | cut -d' ' -f1)"; printf '%s  ./../escape\n' "$h" >> "$tmp/bad/SHA256SUMS"; refuse "dot-dot path in manifest"
mkpkg "$tmp/bad"; head -n 1 "$tmp/bad/SHA256SUMS" >> "$tmp/bad/SHA256SUMS"; refuse "duplicate manifest entry"
mkpkg "$tmp/bad"; l="$(grep -F ' ./api/Hasm.Api.dll' "$tmp/bad/SHA256SUMS")"; printf '%s\n' "$l" >> "$tmp/bad/SHA256SUMS"; refuse "duplicate entry for a real file (appended last)"
mkpkg "$tmp/bad"; h="$(printf 'x' | sha256sum | cut -d' ' -f1)"; printf '%s  ../escape\n' "$h" >> "$tmp/bad/SHA256SUMS"; refuse "bare dot-dot path in manifest"
mkpkg "$tmp/bad"; h="$(printf 'x' | sha256sum | cut -d' ' -f1)"; printf '%s  ./api/../admin/Hasm.Admin.dll\n' "$h" >> "$tmp/bad/SHA256SUMS"; refuse "embedded dot-dot segment in manifest"
mkpkg "$tmp/bad"; h="$(printf 'x' | sha256sum | cut -d' ' -f1)"; printf '%s  /etc/passwd\n' "$h" >> "$tmp/bad/SHA256SUMS"; refuse "absolute path in manifest"

desc="check-postgres refuses a non-validating TLS mode before any connection"
canary="SYNTHETIC-CANARY-$$-not-a-credential"   # clearly synthetic fixture, never a real value
printf 'Hasm__Database__SslMode=Require\nHasm__Database__Pass''word=%s\n' "$canary" > "$tmp/bad.env"
: > "$tmp/Fake.dll"
out="$(bash "$root/scripts/linux/check-postgres.sh" --env-file "$tmp/bad.env" --admin-dll "$tmp/Fake.dll" 2>&1)"; rc=$?
if [ "$rc" -eq 3 ] && ! echo "$out" | grep -q "$canary"; then ok "$desc"; else bad "$desc (rc $rc)"; fi

desc="check-postgres refuses AllowInsecureTransport"
printf 'Hasm__Database__SslMode=VerifyFull\nHasm__Database__AllowInsecureTransport=true\n' > "$tmp/ins.env"
rc=0; bash "$root/scripts/linux/check-postgres.sh" --env-file "$tmp/ins.env" --admin-dll "$tmp/Fake.dll" >/dev/null 2>&1 || rc=$?
if [ "$rc" -eq 3 ]; then ok "$desc"; else bad "$desc (rc $rc)"; fi

desc="check-postgres does not execute env values"
printf 'Hasm__Database__SslMode=Require\nHasm__X=$(touch %s/pwned)\n' "$tmp" > "$tmp/inj.env"
bash "$root/scripts/linux/check-postgres.sh" --env-file "$tmp/inj.env" --admin-dll "$tmp/Fake.dll" >/dev/null 2>&1
if [ -e "$tmp/pwned" ]; then bad "$desc"; else ok "$desc"; fi

echo "passed=$pass failed=$fail"
[ "$fail" -eq 0 ]
