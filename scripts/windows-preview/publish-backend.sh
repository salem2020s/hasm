#!/usr/bin/env bash
# INTERNAL PREVIEW, NOT PRODUCTION-READY, UNSIGNED (slice P45-E1).
# Produces a self-contained win-x64 layout (backend/, admin/) plus SHA-256 manifest. Runs on Linux, macOS or Git Bash; needs the .NET SDK on the BUILD machine only.
# Usage: scripts/windows-preview/publish-backend.sh <output-dir>   (output-dir must not exist or be empty; intermediates go to the gitignored obj/ folders of the checkout)
set -euo pipefail
out="${1:?usage: publish-backend.sh <output-dir>}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
[ -e "$out" ] && [ -n "$(ls -A "$out" 2>/dev/null)" ] && { echo "output dir $out exists and is not empty" >&2; exit 2; }
mkdir -p "$out"; out="$(cd "$out" && pwd)"
for p in "Hasm.Api:backend" "Hasm.Admin:admin"; do
  proj="${p%%:*}"; dir="${p##*:}"
  dotnet publish "$root/src/backend/$proj/$proj.csproj" -p:PublishProfile=win-x64-selfcontained \
    -o "$out/$dir" -p:DebugType=none -p:DebugSymbols=false --nologo -v:minimal
done
# Policy: no debug symbols are shipped (managed PDBs are suppressed above; native PDBs that NuGet packages carry, e.g. SkiaSharp, are pruned here).
find "$out" -type f -iname '*.pdb' -delete
# Guards: nothing secret or development-only may be shipped.
bad="$(find "$out" -type f \( -iname '*.pfx' -o -iname '*.p12' -o -iname '*.pem' -o -iname '*.key' -o -iname '*.pdb' -o -iname 'appsettings.Development.json' -o -iname '.env*' \) -print)"
[ -z "$bad" ] || { echo "forbidden files in publish output:" >&2; echo "$bad" >&2; exit 3; }
# Any PEM-style private key header (RSA, EC, DSA, OPENSSH, ENCRYPTED, PGP ...) in text files fails the build; a grep error (status >= 2) fails closed.
rc=0; grep -rIlE 'PRIVATE KEY' "$out" >/dev/null 2>&1 || rc=$?
[ "$rc" -eq 1 ] || { echo "private key material found in output or scan error (grep status $rc)" >&2; exit 3; }
# Only appsettings.json may ship as an appsettings file (no Development/Local/Production variants).
extra="$(find "$out" -type f -iname 'appsettings*.json' ! -name 'appsettings.json' -print)"
[ -z "$extra" ] || { echo "unexpected appsettings variants in publish output:" >&2; echo "$extra" >&2; exit 3; }
cat > "$out/README-INTERNAL-PREVIEW.txt" <<'TXT'
HASM backend - INTERNAL PREVIEW. NOT PRODUCTION-READY. UNSIGNED.
Self-contained win-x64 (no .NET SDK/runtime needed on the target). Contains NO configuration secrets, certificates, keys or default passwords.
Not included: Windows Service host, PostgreSQL preflight, installer/wizard, licensing, code signing. See docs/WINDOWS-STANDALONE-PREVIEW.md.
backend\Hasm.Api.exe  - API (configure only through environment variables / protected config; HTTPS and authentication unchanged)
admin\Hasm.Admin.exe  - administrative tool
Verify files with manifest.sha256 (sha256sum -c, or Get-FileHash -Algorithm SHA256).
TXT
( cd "$out" && find . -type f ! -name manifest.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sed 's#  \./#  #' > manifest.sha256 )
echo "files: $(wc -l < "$out/manifest.sha256")  size: $(du -sh "$out" | cut -f1)"
