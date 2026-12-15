#!/usr/bin/env bash
# OWNER ONLY. Final base argument must be supplied by ChatGPT after admission.
set -euo pipefail
umask 077
[ "$#" -eq 1 ] || { echo "Usage: Prepare-HasmLBNext.sh <approved 40-hex launch commit>"; exit 2; }
base="$1"
[[ "$base" =~ ^[0-9a-f]{40}$ ]] || { echo "Invalid launch commit"; exit 2; }
root=/home/salem/hasm-local
worker="$root/lb-next"
bootstrap=/home/salem/hasm-v3-bootstrap
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
py="$root/.venv/bin/python"
[ "$(id -un)" = salem ] && [ "$(id -u)" != 0 ] || { echo "Run as salem"; exit 1; }
[ -x "$py" ] && [ -x /usr/lib/postgresql/16/bin/pg_dump ]
dotnet --list-sdks | grep -E '^10\.'
node --version | grep -E '^v24\.'
# Offline regression tests first; no model/API call.
"$py" -m py_compile "$here/hasm_console_lb_next.py"
"$py" "$here/test_has_m_console_lb_next.py"
[ ! -e "$worker" ] || { echo "Existing LB-NEXT workspace preserved; refusing to replace it"; exit 1; }
# Owner fetches exactly the chosen commit. Never update the worker's base later.
if ! git -C "$bootstrap" cat-file -e "$base^{commit}" 2>/dev/null; then
  git -C "$bootstrap" fetch --no-tags origin "$base"
fi
git -C "$bootstrap" cat-file -e "$base^{commit}"
tmp="$(mktemp -d)"
trap 'rm -rf -- "$tmp"' EXIT
git -C "$bootstrap" show "$base:docs/local-worker/next/LB-NEXT-ADMISSION.json" > "$tmp/manifest.json"
git -C "$bootstrap" show "$base:docs/local-worker/next/LB-NEXT-ASSIGNMENT.md" > "$tmp/assignment.md"
git -C "$bootstrap" ls-tree -r --name-only "$base" > "$tmp/base-paths.txt"
PYTHONPATH="$here" "$py" - "$tmp" <<'PY'
import hashlib, json, pathlib, sys
import hasm_console_lb_next as runtime
p=pathlib.Path(sys.argv[1])
m=json.loads((p/"manifest.json").read_text())
why=runtime.manifest_error(m)
if why: raise SystemExit("NOT ADMITTED: "+why)
if hashlib.sha256((p/"assignment.md").read_bytes()).hexdigest()!=m["assignment_sha256"]:
    raise SystemExit("Assignment hash mismatch")
existing=set((p/"base-paths.txt").read_text().splitlines())
edits=set(m["edit_existing"])
if not edits.issubset(existing): raise SystemExit("Existing edit absent on base")
if (set(m["scope"])&existing)!=edits: raise SystemExit("New-only/old scope collision")
(p/"scope.txt").write_text("\n".join(m["scope"])+"\n")
print("ADMISSION_VALIDATED")
PY
# Preserve the old bootstrap worktree. Setup from a detached temporary clone.
git init -q "$tmp/bootstrap"
git -C "$tmp/bootstrap" fetch --no-tags "$bootstrap" "$base"
git -C "$tmp/bootstrap" update-ref refs/heads/lb-next-approved "$base"
git -C "$tmp/bootstrap" checkout --detach "$base"
args=()
while IFS= read -r g; do [ -n "$g" ] && args+=(--allowed "$g"); done < "$tmp/scope.txt"
bash "$tmp/bootstrap/scripts/ops/local-worker/setup.sh" --task lb-next --base "$base" --origin "$tmp/bootstrap" --root "$root" --no-venv --brief "$tmp/assignment.md" "${args[@]}"
install -m 0444 "$here/hasm_console_lb_next.py" "$root/kit/hasm_console_lb_next.py"
"$py" "$root/kit/hasm_console_lb_next.py" --supervised --workdir "$worker" --phase-check
[ "$(git -C "$worker" rev-parse HEAD)" = "$base" ]
[ -z "$(git -C "$worker" status --porcelain --untracked-files=all)" ]
cd "$worker"
env -u ANTHROPIC_API_KEY -u ANTHROPIC_AUTH_TOKEN dotnet restore src/backend/Hasm.slnx
bash scripts/test-pg/local-pg-test.sh --list
echo LB_NEXT_READY
