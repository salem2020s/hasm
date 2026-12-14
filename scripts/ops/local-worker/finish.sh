#!/usr/bin/env bash
# Supervised Claude Local worker: verify the scope of the finished work and export it as a git bundle for the OWNER to import and push (manual workflow).
#   finish.sh [--dir <clone>] [--transfer <dir>] [--kit <root>/kit]
# The scope (base commit and allow-list) is read ONLY from the kit copy that setup.sh wrote outside the clone (<root>/kit/tasks/<task>.base, .allowed, .executable);
# the clone's .local-worker copy must be identical, otherwise REFUSED. Model-run code under the same uid could still rewrite the kit copy: real containment needs a
# separate uid or distro (docs/LOCAL-WORKER-SUPERVISED.md); Cloud's intake re-check against the brief in the repository stays the authoritative scope gate.
# Refuses (exit 1, nothing written) on: a branch name other than local/<safe id>, merge commits, a commit not by the fixed local identity, any changed path outside the
# allow-list, any path of the protected set (mirrors PROTECTED_RE of hasm_console_v07.py exactly, case-insensitive), deletions/renames, symlinks, gitlinks, any mode
# change or a mode other than 100644 (100755 only for paths in <task>.executable), unsafe path characters, binary files, a dirty working tree.
# It never pushes, never uses the network or a credential. Every printed PowerShell argument is single-quoted (single quotes doubled).
set -euo pipefail
DIR="$(pwd)"; TRANSFER=""; KIT=""
while [ $# -gt 0 ]; do case "$1" in --dir) DIR="$2"; shift 2;; --transfer) TRANSFER="$2"; shift 2;; --kit) KIT="$2"; shift 2;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
refuse() { echo "REFUSED: $1" >&2; exit 1; }
cd "$DIR"; DIR="$(pwd -P)"; ROOT="$(dirname "$DIR")"
[ -n "$KIT" ] || KIT="${ROOT}/kit"
if [ -z "$TRANSFER" ]; then if [ -d /mnt/c ]; then TRANSFER="/mnt/c/HASM/transfer"; else TRANSFER="${ROOT}/transfer"; fi; fi   # dedicated distro without automount: inside the distro
BR="$(git rev-parse --abbrev-ref HEAD)"
[[ "$BR" =~ ^local/[A-Za-z0-9][A-Za-z0-9._-]{0,48}$ ]] || refuse "branch is not local/<task> with a safe task id: $(printf '%q' "$BR")"
TASK="${BR#local/}"
[ -f .local-worker/BASE_SHA ] && [ -f .local-worker/allowed-paths.txt ] || refuse "not a supervised worker clone (.local-worker missing)"
KB="${KIT}/tasks/${TASK}.base"; KA="${KIT}/tasks/${TASK}.allowed"; KX="${KIT}/tasks/${TASK}.executable"
[ -f "$KB" ] && [ ! -L "$KB" ] && [ -f "$KA" ] && [ ! -L "$KA" ] || refuse "kit scope copy missing: ${KA} / ${KB} (prepare the clone with setup.sh)"
cmp -s "$KB" .local-worker/BASE_SHA || refuse "the clone's .local-worker/BASE_SHA differs from the kit copy (scope tampered)"
cmp -s "$KA" .local-worker/allowed-paths.txt || refuse "the clone's .local-worker/allowed-paths.txt differs from the kit copy (scope tampered)"
BASE="$(cat "$KB")"; [[ "$BASE" =~ ^[0-9a-f]{40}$ ]] || refuse "kit base is not a commit id"
[ -z "$(git status --porcelain)" ] || refuse "working tree is not clean (commit or discard first)"
HEAD_SHA="$(git rev-parse HEAD)"; [ "$HEAD_SHA" != "$BASE" ] || refuse "no commits since the base"
git merge-base --is-ancestor "$BASE" HEAD || refuse "base is not an ancestor of HEAD"
[ -z "$(git rev-list --merges "$BASE..HEAD")" ] || refuse "merge commits are not allowed (linear history only)"
while IFS= read -r a; do [ "$a" = "Claude Local <claude-local@hasm.invalid>" ] || refuse "commit author/committer not the fixed identity: $a"; done < <(git log --format='%an <%ae>%n%cn <%ce>' "$BASE..HEAD" | sort -u)
PROTECTED='^(CLAUDE\.md|\.github(/|$)|tools/verify(/|$)|tools/schema(/|$)|\.claude(/|$)|docs/SESSION-ROTATION\.md|docs/CLAUDE-OPERATIONS-REFERENCE\.md|\.gitattributes$|\.gitmodules$|src/backend/Hasm\.Infrastructure/(CompanyDatabase|SystemDatabase)/Migrations(/|$))|(^|/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(/|$)'
mapfile -t ALLOWED < <(grep -v '^[[:space:]]*$' "$KA" || true)
# the new-files-only, deny and add-only lists are MANDATORY (they may be empty): a workspace prepared by an older revision has none and is refused, never silently exempted
KN="${KIT}/tasks/${TASK}.newonly"; KD="${KIT}/tasks/${TASK}.deny"; KAO="${KIT}/tasks/${TASK}.addonly"; KE="${KIT}/tasks/${TASK}.editable"
for f in "$KN" "$KD" "$KAO"; do [ -f "$f" ] && [ ! -L "$f" ] || refuse "scope file missing: ${f} (workspace prepared by an older launcher: re-prepare it; it is not deleted)"; done
mapfile -t NEWONLY < <(grep -v '^[[:space:]]*$' "$KN" || true); mapfile -t DENY < <(grep -v '^[[:space:]]*$' "$KD" || true); mapfile -t ADDONLY < <(grep -v '^[[:space:]]*$' "$KAO" || true)
EDITABLE=(); if [ -f "$KE" ] && [ ! -L "$KE" ]; then mapfile -t EDITABLE < <(grep -v '^[[:space:]]*$' "$KE" || true); fi
EXEC=(); if [ -f "$KX" ] && [ ! -L "$KX" ]; then mapfile -t EXEC < <(grep -v '^[[:space:]]*$' "$KX" || true); fi
[ ${#ALLOWED[@]} -gt 0 ] || refuse "empty allow-list"
n=0
while IFS= read -r -d '' meta && IFS= read -r -d '' p; do
  n=$((n+1)); read -r om nm _ _ st <<<"${meta#:}"
  [ "$st" = "A" ] || [ "$st" = "M" ] || refuse "only added or modified files are allowed ($st $p)"
  if printf '%s' "$p" | grep -Eiq "$PROTECTED"; then refuse "protected path: $(printf '%q' "$p")"; fi
  [[ "$p" =~ ^[A-Za-z0-9_][A-Za-z0-9._/-]*$ && "$p" != *..* ]] || refuse "unsafe path: $(printf '%q' "$p")"
  ok=no; for g in "${ALLOWED[@]}"; do case "$p" in $g) ok=yes;; esac; done
  [ "$ok" = yes ] || refuse "path outside the allowed list: $p"
  for g in "${DENY[@]}"; do case "$p" in $g) refuse "path claimed by another package (deny $g): $p";; esac; done
  if [ "$st" = M ]; then
    ed=no; for e in "${EDITABLE[@]}"; do [ "$e" = "$p" ] && ed=yes; done
    if [ "$ed" = no ]; then for g in "${NEWONLY[@]}"; do case "$p" in $g) refuse "modification of an existing file in a new-files-only area ($g): $p";; esac; done; fi
  fi
  for e in "${ADDONLY[@]}"; do if [ "$e" = "$p" ]; then
    # strict add-only: (1) the real diff of the file has NO removed or changed line, so every original line is present unchanged and in order; (2) every ADDED line, on its own, is exactly one
    # registration call (app./builder.Services./services. + Map.../Add... + identifier-only arguments) and nothing else: no quote, comment, brace, second statement or line continuation; (3) at most 12 lines
    [ "$st" = M ] || refuse "an add-only file may only be modified, not added: $p"
    nrem="$(diff <(git show "${BASE}:${p}") <(git show "HEAD:${p}") | grep -c '^<' || true)"; [ "$nrem" = 0 ] || refuse "add-only file: $nrem original line(s) removed or changed: $p"
    nadd=0
    while IFS= read -r l; do
      nadd=$((nadd+1)); l="${l%$'\r'}"
      printf '%s' "$l" | grep -Eq '^[[:space:]]*(app|builder\.Services|services)\.(Map|Add)[A-Za-z0-9]*(<[A-Za-z0-9_.]+>)?\(([A-Za-z0-9_., ]*)\);[[:space:]]*$' || refuse "add-only file: an added line is not a single Map.../Add... registration call: $p"
    done < <(diff <(git show "${BASE}:${p}") <(git show "HEAD:${p}") | grep '^>' | sed 's/^> \{0,1\}//' || true)
    [ "$nadd" -le 12 ] || refuse "add-only file: more than 12 added lines ($nadd): $p"
  fi; done
  [ "$nm" != 120000 ] || refuse "symlink in the change: $p"
  [ "$nm" != 160000 ] && [ "$om" != 160000 ] || refuse "gitlink (submodule) in the change: $p"
  [ "$st" = A ] || [ "$om" = "$nm" ] || refuse "file mode change ($om -> $nm): $p"
  if [ "$nm" != 100644 ]; then
    x=no; if [ "$nm" = 100755 ]; then for e in "${EXEC[@]}"; do [ "$e" = "$p" ] && x=yes; done; fi
    [ "$x" = yes ] || refuse "file mode $nm is not allowed (only 100644; 100755 only for paths in ${KX}): $p"
  fi
done < <(git diff --raw --no-abbrev --no-renames -z "$BASE" HEAD)
[ "$n" -gt 0 ] || refuse "no changed files"
if git diff --numstat "$BASE" HEAD | grep -q '^-'; then refuse "binary file in the change"; fi
[ -d "$TRANSFER" ] || mkdir -p "$TRANSFER"
OUT="${TRANSFER}/${TASK}-${HEAD_SHA:0:12}.bundle"
[ ! -e "$OUT" ] || refuse "$OUT already exists"
git bundle create "$OUT" "${BASE}..refs/heads/${BR}" >/dev/null 2>&1 || refuse "git bundle create failed"
SHA="$(sha256sum "$OUT" | cut -d' ' -f1)"
echo "EXPORTED bundle=${OUT} sha256=${SHA} head=${HEAD_SHA} base=${BASE} branch=${BR}"
psq() { local v="$1"; printf "'%s'" "${v//\'/\'\'}"; }   # PowerShell single-quoted literal: no expansion, single quotes doubled
case "$OUT" in
  /mnt/[a-z]/*) WIN="$(printf '%s' "$OUT" | sed -E 's#^/mnt/([a-z])/#\U\1:/#; s#/#\\#g')";;
  *) D="${WSL_DISTRO_NAME:-}"; [[ "$D" =~ ^[A-Za-z0-9._-]+$ ]] || D="<distro>"; WIN="\\\\wsl.localhost\\${D}$(printf '%s' "$OUT" | sed 's#/#\\#g')";;
esac
echo "OWNER (PowerShell, from the Windows repository), compare the hash, import, REVIEW every line of the diff yourself, then push with your own credentials:"
echo "  (Get-FileHash -LiteralPath $(psq "$WIN") -Algorithm SHA256).Hash   # must equal ${SHA}"
echo "  git -C 'C:\\HASM\\Repository' fetch $(psq "$WIN") $(psq "${BR}:${BR}")"
echo "  git -C 'C:\\HASM\\Repository' diff $(psq "origin/main...${BR}")"
echo "  git -C 'C:\\HASM\\Repository' push origin $(psq "${BR}")"
