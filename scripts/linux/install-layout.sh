#!/usr/bin/env bash
# LW-M20 M-E/M-F (T-LNX-001/004): installs the package layout on a Linux host. RUN BY THE OPERATOR AS ROOT; Local never runs it. NOT VERIFIED on a real Linux server.
# Usage: sudo bash install-layout.sh --package <extracted hasm-linux-<version> directory> [--dry-run]
# Steps: create the hasm system user (no login), copy api and admin to /opt/hasm, install unit, timer and tmpfiles files, create directories (systemd-tmpfiles),
# install env EXAMPLES only when no real file exists. It never overwrites /etc/hasm/api.env or admin.env, never starts or enables a service, and prints the next steps.
# --dry-run prints every action and changes nothing.
set -euo pipefail

usage() { echo "usage: sudo bash install-layout.sh --package <directory> [--dry-run]" >&2; exit 2; }
pkg=""; dry=0
while [ "$#" -gt 0 ]; do
  case "$1" in
    --package) [ "$#" -ge 2 ] || usage; pkg="$2"; shift 2 ;;
    --dry-run) dry=1; shift ;;
    *) usage ;;
  esac
done
[ -n "$pkg" ] && [ -d "$pkg/api" ] && [ -d "$pkg/admin" ] && [ -d "$pkg/deploy/linux" ] || { echo "not a package directory: $pkg" >&2; exit 2; }

# Pre-install integrity validation: runs BEFORE any privileged or changing action, also in --dry-run. Exit 4 on any failure.
# SHA256SUMS lives inside the package, so this detects damage and accidental tampering only. It is NOT authenticity:
# verify the archive .sha256 you obtained through a separate trusted channel before extracting.
fail_integrity() { echo "package integrity check failed: $1" >&2; exit 4; }
verify_package() {
  local m="$pkg/SHA256SUMS" tmp line rel
  [ -f "$m" ] && [ ! -L "$m" ] || fail_integrity "SHA256SUMS missing or not a regular file"
  [ -z "$(find "$pkg" ! -type f ! -type d -print -quit)" ] || fail_integrity "symlink or special file in the package"
  [ -z "$(find "$pkg" -name '*
*' -print -quit)" ] || fail_integrity "a file name contains a newline"
  [ -s "$m" ] || fail_integrity "SHA256SUMS is empty"
  tmp="$(mktemp -d)"
  # every manifest line must be exactly: 64 lowercase hex, two spaces, ./relative path without dot-dot components
  while IFS= read -r line || [ -n "$line" ]; do
    [[ "$line" =~ ^[0-9a-f]{64}\ \ \./[^[:cntrl:]\\]+$ ]] || { rm -rf "$tmp"; fail_integrity "invalid manifest line"; }
    rel="${line:66}"
    case "/${rel#./}/" in */../*|*/./*|*//*) rm -rf "$tmp"; fail_integrity "unsafe path in manifest: $rel" ;; esac
    printf '%s\n' "$rel"
  done < "$m" | LC_ALL=C sort > "$tmp/listed" || { rm -rf "$tmp"; fail_integrity "invalid manifest"; }
  [ -s "$tmp/listed" ] || { rm -rf "$tmp"; fail_integrity "invalid manifest"; }
  [ "$(uniq -d "$tmp/listed" | wc -l)" -eq 0 ] || { rm -rf "$tmp"; fail_integrity "duplicate manifest entry"; }
  ( cd "$pkg" && find . -type f ! -path ./SHA256SUMS | LC_ALL=C sort ) > "$tmp/actual"
  if ! cmp -s "$tmp/listed" "$tmp/actual"; then rm -rf "$tmp"; fail_integrity "files missing from or extra to the manifest"; fi
  if ! ( cd "$pkg" && sha256sum --check --strict --quiet SHA256SUMS ) >/dev/null 2>&1; then rm -rf "$tmp"; fail_integrity "checksum mismatch (tampered or damaged file)"; fi
  rm -rf "$tmp"
}
verify_package

run() { if [ "$dry" -eq 1 ]; then echo "DRY-RUN: $*"; else "$@"; fi; }

if [ "$dry" -eq 0 ] && [ "$(id -u)" -ne 0 ]; then echo "run as root (or use --dry-run)" >&2; exit 1; fi

if ! id hasm >/dev/null 2>&1; then run useradd --system --home-dir /var/lib/hasm --shell /usr/sbin/nologin --user-group hasm; fi

run install -d -m 0755 /opt/hasm
run rm -rf /opt/hasm/api /opt/hasm/admin
run cp -R "$pkg/api" /opt/hasm/api
run cp -R "$pkg/admin" /opt/hasm/admin
run chown -R root:root /opt/hasm

for f in hasm-api.service hasm-backup.service hasm-backup.timer hasm-backup-status.service hasm-backup-status.timer; do
  run install -m 0644 "$pkg/deploy/linux/$f" "/etc/systemd/system/$f"
done
run install -m 0644 "$pkg/deploy/linux/hasm-tmpfiles.conf" /etc/tmpfiles.d/hasm.conf
run systemd-tmpfiles --create /etc/tmpfiles.d/hasm.conf

for pair in "api.env.example:api.env" "admin.env.example:admin.env"; do
  ex="${pair%%:*}"; real="${pair##*:}"
  run install -m 0640 -o root -g hasm "$pkg/deploy/linux/$ex" "/etc/hasm/$ex"
  if [ -e "/etc/hasm/$real" ]; then echo "kept existing /etc/hasm/$real"; else echo "create /etc/hasm/$real from /etc/hasm/$ex (mode 0640 root:hasm) and fill in the placeholders"; fi
done

run systemctl daemon-reload
cat <<'EOF'
Next steps (manual, in order): fill /etc/hasm/api.env and /etc/hasm/admin.env; run scripts/linux/check-postgres.sh; initialise the databases with Hasm.Admin (docs/DEVELOPMENT.md);
install the nginx template and certificates (deploy/linux/nginx-hasm.conf.template); then: systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer.
EOF
