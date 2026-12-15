#!/usr/bin/env bash
# Owner-operated only. No privilege, no credentials. Review before running.
set -euo pipefail
candidate="${1:?exact candidate commit required}"
[[ "$candidate" =~ ^[0-9a-f]{40}$ ]]
root="$HOME/hasm-local"; w="$root/LW-V3"; boot="$HOME/hasm-v3-bootstrap"; kit="$root/kit/tasks"; scope="docs/local-worker/v3"
old="2da908263472e7c2ff85589f1655c6b0315ab8f7"
[[ "$(git -C "$boot" rev-parse HEAD)" == "$candidate" ]]
[[ "$(git -C "$w" rev-parse HEAD)" == "$old" ]]
[[ "$(git -C "$w" branch --show-current)" == local/LW-V3 ]]
[[ -z "$(git -C "$w" status --porcelain)" ]]
[[ "$(git -C "$w" remote get-url --push origin)" == no-push://disabled-for-local-worker ]]
cmp "$kit/LW-V3.base" "$w/.local-worker/BASE_SHA"
cmp "$kit/LW-V3.allowed" "$w/.local-worker/allowed-paths.txt"
cmp "$root/kit/hasm_console_v07.py" "$boot/scripts/ops/local-sdk/console/hasm_console_v07.py"
cmp "$root/kit/finish.sh" "$boot/scripts/ops/local-worker/finish.sh"
test -s "$boot/$scope/V3-CONTINUOUS-ALLOWLIST.txt"
test -s "$boot/$scope/V3-CONTINUOUS-ASSIGNMENT.md"
if grep -Eq '^$|^/|\.\.|^\.github/|^\.claude/|^tools/(verify|schema)/|/Migrations/|/\.local-worker/' "$boot/$scope/V3-CONTINUOUS-ALLOWLIST.txt"; then echo 'REFUSED: unsafe path list'; exit 1; fi
backup="$root/v3-scope-before-continuous-$old"
test ! -e "$backup"
git -C "$w" fetch --no-tags "$boot" "$candidate"
git -C "$w" merge-base --is-ancestor "$old" "$candidate"
mkdir "$backup"
cp -a "$w/.local-worker/BASE_SHA" "$w/.local-worker/allowed-paths.txt" "$w/.local-worker/TASK.md" "$kit/LW-V3.base" "$kit/LW-V3.allowed" "$backup/"
git -C "$w" merge --ff-only "$candidate"
printf '%s\n' "$candidate" > "$w/.local-worker/BASE_SHA"
cp "$boot/$scope/V3-CONTINUOUS-ALLOWLIST.txt" "$w/.local-worker/allowed-paths.txt"
cp "$boot/$scope/V3-CONTINUOUS-ASSIGNMENT.md" "$w/.local-worker/TASK.md"
install -m 0444 "$w/.local-worker/BASE_SHA" "$kit/LW-V3.base"
install -m 0444 "$w/.local-worker/allowed-paths.txt" "$kit/LW-V3.allowed"
cmp "$kit/LW-V3.base" "$w/.local-worker/BASE_SHA"
cmp "$kit/LW-V3.allowed" "$w/.local-worker/allowed-paths.txt"
[[ "$(git -C "$w" rev-parse HEAD)" == "$candidate" ]]
[[ -z "$(git -C "$w" status --porcelain)" ]]
printf 'READY continuous V3 base=%s scope_entries=%s backup=%s\n' "$candidate" "$(wc -l < "$kit/LW-V3.allowed")" "$backup"
