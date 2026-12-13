#!/usr/bin/env bash
# Supervised Claude Local worker: verify the scope of the finished work and export it as a git bundle for the OWNER to import and push (manual workflow).
#   finish.sh [--dir <clone>] [--transfer <dir>]
# Refuses (exit 1, nothing written) on: wrong branch, merge commits, a commit not by the fixed local identity, any changed path outside .local-worker/allowed-paths.txt,
# any path of the protected set, deletions/renames of existing files, binary files, a dirty working tree. It never pushes, never uses the network or a credential.
set -euo pipefail
DIR="$(pwd)"; TRANSFER="/mnt/c/HASM/transfer"
while [ $# -gt 0 ]; do case "$1" in --dir) DIR="$2"; shift 2;; --transfer) TRANSFER="$2"; shift 2;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
cd "$DIR"
refuse() { echo "REFUSED: $1" >&2; exit 1; }
BR="$(git rev-parse --abbrev-ref HEAD)"; [[ "$BR" == local/* ]] || refuse "branch is not local/<task>: $BR"
TASK="${BR#local/}"
[ -f .local-worker/BASE_SHA ] && [ -f .local-worker/allowed-paths.txt ] || refuse "not a supervised worker clone (.local-worker missing)"
BASE="$(cat .local-worker/BASE_SHA)"
[ -z "$(git status --porcelain)" ] || refuse "working tree is not clean (commit or discard first)"
HEAD_SHA="$(git rev-parse HEAD)"; [ "$HEAD_SHA" != "$BASE" ] || refuse "no commits since the base"
git merge-base --is-ancestor "$BASE" HEAD || refuse "base is not an ancestor of HEAD"
[ -z "$(git rev-list --merges "$BASE..HEAD")" ] || refuse "merge commits are not allowed (linear history only)"
while IFS= read -r a; do [ "$a" = "Claude Local <claude-local@hasm.invalid>" ] || refuse "commit author/committer not the fixed identity: $a"; done < <(git log --format='%an <%ae>%n%cn <%ce>' "$BASE..HEAD" | sort -u)
PROTECTED='^(CLAUDE\.md|\.github/|tools/verify/|\.claude/|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|\.gitattributes$|src/backend/Hasm\.Infrastructure/Migrations|tools/schema/)'
mapfile -t ALLOWED < .local-worker/allowed-paths.txt
while IFS=$'\t' read -r st p rest; do
  [ -n "$st" ] || continue
  [ "$st" = "A" ] || [ "$st" = "M" ] || refuse "only added or modified files are allowed ($st $p)"
  [[ "$p" != *..* && "$p" != /* ]] || refuse "unsafe path: $p"
  if printf '%s' "$p" | grep -Eq "$PROTECTED"; then refuse "protected path: $p"; fi
  ok=no; for g in "${ALLOWED[@]}"; do case "$p" in $g) ok=yes;; esac; done
  [ "$ok" = yes ] || refuse "path outside the allowed list: $p"
done < <(git diff --name-status --no-renames "$BASE" HEAD)
if git diff --numstat "$BASE" HEAD | grep -q '^-'; then refuse "binary file in the change"; fi
[ -d "$TRANSFER" ] || mkdir -p "$TRANSFER"
OUT="${TRANSFER}/${TASK}-${HEAD_SHA:0:12}.bundle"
[ ! -e "$OUT" ] || refuse "$OUT already exists"
git bundle create "$OUT" "${BASE}..refs/heads/${BR}" >/dev/null 2>&1 || refuse "git bundle create failed"
SHA="$(sha256sum "$OUT" | cut -d' ' -f1)"
echo "EXPORTED bundle=${OUT} sha256=${SHA} head=${HEAD_SHA} base=${BASE} branch=${BR}"
echo "OWNER (PowerShell, from the Windows repository), compare the hash, import, REVIEW the diff yourself, then push with your own credentials:"
WIN="$(printf '%s' "$OUT" | sed -E 's#^/mnt/([a-z])/#\U\1:/#; s#/#\\#g')"
echo "  (Get-FileHash '${WIN}' -Algorithm SHA256).Hash   # must equal ${SHA}"
echo "  git -C C:\\HASM\\Repository fetch '${WIN}' ${BR}:${BR}"
echo "  git -C C:\\HASM\\Repository diff origin/main...${BR}"
echo "  git -C C:\\HASM\\Repository push origin ${BR}"
