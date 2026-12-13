#!/usr/bin/env bash
# Supervised Claude Local worker: prepare an isolated working clone on the native WSL ext4 filesystem.
#   setup.sh --task <ID> [--base <sha|origin/main>] [--origin <url>] [--root <dir>] [--allowed <glob>]... [--brief <file>]
# The clone has NO push path (push URL disabled), NO credential helper, NO hooks, a fixed commit identity, and the task allow-list. Nothing here uses the Local SDK
# activation gates: this is a human-supervised mode (owner watches the session). It never reads or writes any credential.
set -euo pipefail
TASK=""; BASE="origin/main"; ORIGIN="https://github.com/salem2020s/hasm.git"; ROOT="${HOME}/hasm-local"; BRIEF=""; ALLOWED=()
while [ $# -gt 0 ]; do case "$1" in
  --task) TASK="$2"; shift 2;; --base) BASE="$2"; shift 2;; --origin) ORIGIN="$2"; shift 2;; --root) ROOT="$2"; shift 2;;
  --brief) BRIEF="$2"; shift 2;; --allowed) ALLOWED+=("$2"); shift 2;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
[[ "$TASK" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$ ]] || { echo "ERROR: --task must match [A-Za-z0-9][A-Za-z0-9._-]{0,48}" >&2; exit 2; }
[ ${#ALLOWED[@]} -gt 0 ] || { echo "ERROR: at least one --allowed glob is required (the only paths this task may change)" >&2; exit 2; }
for g in "${ALLOWED[@]}"; do case "$g" in /*|*..*|"") echo "ERROR: unsafe allowed glob: $g" >&2; exit 2;; esac; done
case "$ROOT" in /mnt/*) echo "ERROR: the working root must be on the native WSL filesystem, not under /mnt (drvfs)" >&2; exit 2;; esac
DIR="${ROOT}/${TASK}"
[ ! -e "$DIR" ] || { echo "ERROR: $DIR already exists (never overwritten)" >&2; exit 2; }
mkdir -p "$ROOT"
GIT_TERMINAL_PROMPT=0 git -c credential.helper= clone --quiet --no-tags "$ORIGIN" "$DIR"
cd "$DIR"
BASE_SHA="$(git rev-parse --verify "${BASE}^{commit}")"
git checkout --quiet -b "local/${TASK}" "$BASE_SHA"
git remote set-url --push origin "no-push://disabled-for-local-worker"
git config credential.helper ""
git config core.hooksPath /dev/null
git config user.name "Claude Local"
git config user.email "claude-local@hasm.invalid"
git config commit.gpgsign false
mkdir -p .local-worker
printf '%s\n' "$BASE_SHA" > .local-worker/BASE_SHA
printf '%s\n' "${ALLOWED[@]}" > .local-worker/allowed-paths.txt
[ -z "$BRIEF" ] || cp -- "$BRIEF" .local-worker/TASK.md
printf '.local-worker/\n.claude/settings.local.json\n' >> .git/info/exclude
mkdir -p .claude
cat > .claude/settings.local.json <<'JSON'
{
  "permissions": {
    "deny": [
      "Read(~/.ssh/**)", "Read(~/.config/gh/**)", "Read(~/.git-credentials)", "Read(~/.aws/**)", "Read(~/.netrc)", "Read(/mnt/c/**)", "Read(/etc/shadow)",
      "Bash(git push:*)", "Bash(git remote:*)", "Bash(git config:*)", "Bash(gh:*)", "Bash(curl:*)", "Bash(wget:*)", "Bash(ssh:*)", "Bash(scp:*)", "Bash(sudo:*)", "Bash(su:*)",
      "Edit(CLAUDE.md)", "Edit(.github/**)", "Edit(tools/verify/**)", "Edit(.claude/**)", "Edit(docs/SESSION-ROTATION.md)", "Edit(docs/CLAUDE-OPERATIONS-REFERENCE.md)"
    ]
  }
}
JSON
echo "READY dir=${DIR} branch=local/${TASK} base=${BASE_SHA}"
echo "Start the supervised session here: cd ${DIR} && claude   (default permission mode: approve each command; never --dangerously-skip-permissions)"
