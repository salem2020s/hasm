#!/usr/bin/env bash
# Owner only. Run before starting the model. Never overwrite an existing worker.
set -euo pipefail
umask 077
base=2224d4f0b3762d648640f63033d99fdbb5c21ec8
root=/home/salem/hasm-local
worker="$root/lb-launch"
bootstrap=/home/salem/hasm-v3-bootstrap
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
[ "$(id -un)" = salem ] && [ "$(id -u)" != 0 ] || { echo "Run as salem"; exit 1; }
[ -x "$root/.venv/bin/python" ]
[ -x /usr/lib/postgresql/16/bin/pg_dump ]
dotnet --list-sdks | grep -E '^10\.'
node --version
if [ ! -e "$worker" ]; then
  git -C "$bootstrap" fetch --no-tags origin feature/batch-1-2-cloud
  git -C "$bootstrap" cat-file -e "$base^{commit}"
  git -C "$bootstrap" checkout --detach "$base"
  args=()
  while IFS= read -r g; do [ -n "$g" ] && args+=(--allowed "$g"); done < "$here/LB-approved-scope.txt"
  bash "$bootstrap/scripts/ops/local-worker/setup.sh" --task lb-launch --base "$base" --origin "$bootstrap" --root "$root" --no-venv --brief "$bootstrap/docs/local-worker/v4/backend/LB-LAUNCH-ASSIGNMENT-2026-12-15.md" "${args[@]}"
fi
[ "$(git -C "$worker" rev-parse HEAD)" = "$base" ] || { echo "Existing worker has progressed; refusing networked restore"; exit 1; }
[ -z "$(git -C "$worker" status --porcelain --untracked-files=all)" ] || { echo "Existing worker dirty"; exit 1; }
install -m 0444 "$here/hasm_console_lb.py" "$root/kit/hasm_console_lb.py"
"$root/.venv/bin/python" -m py_compile "$root/kit/hasm_console_lb.py"
"$root/.venv/bin/python" "$root/kit/hasm_console_lb.py" --supervised --workdir "$worker" --phase-check
cd "$worker"
# Supervised worker, not the separate root-owned broker cache. Owner restores only the exact pinned clean solution.
env -u ANTHROPIC_API_KEY -u ANTHROPIC_AUTH_TOKEN dotnet restore src/backend/Hasm.slnx
bash scripts/test-pg/local-pg-test.sh --list
echo LB_READY
