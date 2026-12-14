#!/usr/bin/env bash
# OWNER remediation (run inside the worker distro, normally piped by the PowerShell one-liner): refresh the worker kit with the fixed finish.sh + binary-policy.js
# (sha256-pinned, verified here again), run READ-ONLY pre-checks on the finished workspace, then export it with the kit's finish.sh. It never modifies the workspace
# (no reset, no checkout, no commit, no branch or file deletion); the only writes are the kit files (dated backups kept) and finish.sh's own bundle in the transfer folder.
#   kit-refresh-export.sh <commit-sha> <sha256 finish.sh> <sha256 binary-policy.js>
# Environment (defaults for LW-M12): HASM_ROOT=$HOME/hasm-local TASK=LW-M12 HEAD_PREFIX=f3badbb6 BACKUP_BRANCH=backup/LW-M12-full PNG_DIR=docs/evidence/lw-m12/M-A/P4/png
# HASM_KIT_SRC=<dir> (tests only) takes the two files from a directory instead of raw.githubusercontent.com.
set -euo pipefail
SHA="${1:?commit sha}"; H1="${2:?sha256 finish.sh}"; H2="${3:?sha256 binary-policy.js}"
[[ "$SHA" =~ ^[0-9a-f]{40}$ && "$H1" =~ ^[0-9a-f]{64}$ && "$H2" =~ ^[0-9a-f]{64}$ ]] || { echo "REFUSED: arguments are not a 40-hex commit and two sha256 values" >&2; exit 2; }
R="${HASM_ROOT:-$HOME/hasm-local}"; TASK="${TASK:-LW-M12}"; PFX="${HEAD_PREFIX:-f3badbb6}"; BK="${BACKUP_BRANCH:-backup/LW-M12-full}"; PNG="${PNG_DIR:-docs/evidence/lw-m12/M-A/P4/png}"
W="$R/$TASK"; K="$R/kit"; fail() { echo "REFUSED: $1" >&2; exit 1; }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
for f in finish.sh binary-policy.js; do
  if [ -n "${HASM_KIT_SRC:-}" ]; then cp -- "$HASM_KIT_SRC/$f" "$T/$f"; else curl -fsSL "https://raw.githubusercontent.com/salem2020s/hasm/$SHA/scripts/ops/local-worker/$f" -o "$T/$f" || fail "download of $f failed"; fi
done
echo "$H1  $T/finish.sh" | sha256sum -c --quiet - || fail "finish.sh sha256 mismatch"
echo "$H2  $T/binary-policy.js" | sha256sum -c --quiet - || fail "binary-policy.js sha256 mismatch"
echo "verified in WSL: finish.sh $H1 / binary-policy.js $H2"
# ---- read-only pre-checks (nothing is changed before all of them pass)
[ -d "$W/.git" ] && [ -d "$K" ] || fail "workspace or kit not found: $W / $K"
cd "$W"
[ "$(git rev-parse --abbrev-ref HEAD)" = "local/$TASK" ] || fail "workspace branch is not local/$TASK"
P="$(git rev-parse --verify --quiet "${PFX}^{commit}")" || fail "commit $PFX is not in the workspace"
git merge-base --is-ancestor "$P" HEAD || fail "workspace HEAD is not $PFX or a descendant of it"
[ -z "$(git status --porcelain)" ] || fail "working tree is not clean"
git rev-parse --verify --quiet "$BK^{commit}" >/dev/null || fail "preserved branch $BK not found"
git diff --quiet "$BK" HEAD -- "$PNG" || fail "$PNG differs from $BK (the preserved evidence PNGs are not identical)"
NP="$(git ls-tree -r --name-only HEAD -- "$PNG" | grep -c '\.png$' || true)"; [ "$NP" -gt 0 ] || fail "no PNG under $PNG at HEAD"
echo "pre-checks ok: HEAD $(git rev-parse HEAD), $NP PNG file(s) under $PNG identical to $BK"
# ---- install into the kit (atomic, dated backup of the replaced files)
D="$(date +%Y%m%d-%H%M%S)"
for f in finish.sh binary-policy.js; do
  [ ! -f "$K/$f" ] || cp -p -- "$K/$f" "$K/$f.bak-$D"
  install -m 0644 "$T/$f" "$K/.$f.new-$D" && mv -f -- "$K/.$f.new-$D" "$K/$f"
done
echo "kit refreshed: $K/finish.sh $K/binary-policy.js (backups *.bak-$D)"
# ---- export (finish.sh refuses anything outside the policy; it prints the bundle, its sha256 and the owner commands)
bash "$K/finish.sh" --dir "$W"
echo "--- binary files accepted by the policy (path, format, bytes):"
BASE="$(cat "$K/tasks/$TASK.base")"
node "$K/binary-policy.js" check --repo "$W" --base "$BASE" --head "$(git rev-parse HEAD)" --allowed "$K/tasks/$TASK.allowed" --protected "$(sed -n "s/^PROTECTED='\(.*\)'\$/\1/p" "$K/finish.sh")"
echo "--- request files in the delivery:"; git ls-tree -r --name-only HEAD | grep -E '(^|/)[A-Z0-9-]*REQUEST[A-Z0-9-]*\.md$' || echo "(none)"
