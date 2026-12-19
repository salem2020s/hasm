#!/usr/bin/env bash
# LW-M20 M-E (T-LNX-001): build the Linux package layout from the repository checkout. NOT VERIFIED on a real Linux server.
# Usage: bash scripts/linux/build-package.sh --out <new-empty-directory> [--version <label>]
# Needs the .NET SDK and restored packages (the operator restores first: dotnet restore src/backend/Hasm.slnx). No network access of its own, no root, no service control.
# Layout produced under <out>:
#   hasm-linux-<version>/api/            dotnet publish of Hasm.Api
#   hasm-linux-<version>/admin/          dotnet publish of Hasm.Admin
#   hasm-linux-<version>/deploy/linux/   the unit, timer, env example, nginx and tmpfiles templates
#   hasm-linux-<version>/scripts/linux/  the install and check scripts
#   hasm-linux-<version>/SHA256SUMS      checksums of every file (sorted)
# and the archive <out>/hasm-linux-<version>.tar.gz with its .sha256.
set -euo pipefail

usage() { echo "usage: bash scripts/linux/build-package.sh --out <new-empty-directory> [--version <label>]" >&2; exit 2; }

out=""; version="dev"
while [ "$#" -gt 0 ]; do
  case "$1" in
    --out) [ "$#" -ge 2 ] || usage; out="$2"; shift 2 ;;
    --version) [ "$#" -ge 2 ] || usage; version="$2"; shift 2 ;;
    *) usage ;;
  esac
done
[ -n "$out" ] || usage
case "$version" in
  *[!A-Za-z0-9._-]*|"") echo "version may only contain letters, digits, dot, underscore and hyphen" >&2; exit 2 ;;
esac

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
[ -f "$root/src/backend/Hasm.slnx" ] || { echo "repository root not found from $root" >&2; exit 1; }
if [ -e "$out" ] && [ -n "$(ls -A "$out" 2>/dev/null)" ]; then echo "output directory exists and is not empty: $out" >&2; exit 1; fi
mkdir -p "$out"
out="$(cd "$out" && pwd)"
pkg="$out/hasm-linux-$version"
mkdir -p "$pkg/api" "$pkg/admin" "$pkg/deploy" "$pkg/scripts"

dotnet publish "$root/src/backend/Hasm.Api/Hasm.Api.csproj" -c Release --no-restore -o "$pkg/api"
dotnet publish "$root/src/backend/Hasm.Admin/Hasm.Admin.csproj" -c Release --no-restore -o "$pkg/admin"
cp -R "$root/deploy/linux" "$pkg/deploy/linux"
cp -R "$root/scripts/linux" "$pkg/scripts/linux"

# a package must never carry a filled environment file or key material
if find "$pkg" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name 'api.env' -o -name 'admin.env' \) | grep -q .; then
  echo "refusing: secret-looking file in the package" >&2; exit 1
fi

# the manifest is only a transport integrity list: it is NOT signed and does not prove who built the package.
# filenames that the line-based manifest cannot represent are refused; symlinks and special files are refused too
if [ -n "$(find "$pkg" -name '*
*' -print -quit)" ]; then echo "refusing: a file name contains a newline" >&2; exit 1; fi
if [ -n "$(find "$pkg" -name '*\\*' -print -quit)" ]; then echo "refusing: a file name contains a backslash" >&2; exit 1; fi
if [ -n "$(find "$pkg" ! -type f ! -type d -print -quit)" ]; then echo "refusing: symlink or special file in the package" >&2; exit 1; fi
( cd "$pkg" && find . -type f ! -path ./SHA256SUMS -print0 | LC_ALL=C sort -z | xargs -0 --no-run-if-empty sha256sum -- > SHA256SUMS )
( cd "$out" && tar --sort=name --owner=0 --group=0 --numeric-owner -czf "hasm-linux-$version.tar.gz" "hasm-linux-$version" && sha256sum "hasm-linux-$version.tar.gz" > "hasm-linux-$version.tar.gz.sha256" )
echo "package: $out/hasm-linux-$version.tar.gz"
