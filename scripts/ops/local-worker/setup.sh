#!/usr/bin/env bash
# Supervised Claude Local worker: prepare an isolated working clone on the native WSL ext4 filesystem.
#   setup.sh --task <ID> [--base <sha|origin/main>] [--origin <url>] [--root <dir>] [--allowed <glob>]... [--executable <path>]... [--test <path>]... [--pg-class <TestClass>]... [--brief <file>] [--no-venv]
# The clone has NO push path (push URL disabled), NO credential helper, NO hooks, a fixed commit identity, the task allow-list and the approved commands (commands.json).
# The session runs in the supervised mode of the SDK console (hasm_console_v07.py --supervised, inside WSL; a venv under <root>/.venv is created once, the only step that
# uses the network besides the clone). Nothing here uses the Local SDK activation gates. It never reads or writes any credential (the API key stays in the owner's environment).
set -euo pipefail
TASK=""; BASE="origin/main"; ORIGIN="https://github.com/salem2020s/hasm.git"; ROOT="${HOME}/hasm-local"; BRIEF=""; ALLOWED=(); NEWONLY=(); EDITABLE=(); ADDONLY=(); EXECS=(); TESTS=(); PGC=(); VENV=yes
while [ $# -gt 0 ]; do case "$1" in
  --task) TASK="$2"; shift 2;; --base) BASE="$2"; shift 2;; --origin) ORIGIN="$2"; shift 2;; --root) ROOT="$2"; shift 2;;
  --brief) BRIEF="$2"; shift 2;; --allowed) ALLOWED+=("$2"); shift 2;; --newonly) NEWONLY+=("$2"); shift 2;; --editable) EDITABLE+=("$2"); shift 2;; --addonly) ADDONLY+=("$2"); shift 2;; --executable) EXECS+=("$2"); shift 2;; --test) TESTS+=("$2"); shift 2;; --pg-class) PGC+=("$2"); shift 2;; --no-venv) VENV=no; shift;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
[[ "$TASK" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$ ]] || { echo "ERROR: --task must match [A-Za-z0-9][A-Za-z0-9._-]{0,48}" >&2; exit 2; }
[ ${#ALLOWED[@]} -gt 0 ] || { echo "ERROR: at least one --allowed glob is required (the only paths this task may change)" >&2; exit 2; }
for g in "${ALLOWED[@]}"; do case "$g" in /*|*..*|"") echo "ERROR: unsafe allowed glob: $g" >&2; exit 2;; esac; done
for t in "${TESTS[@]}" "${EXECS[@]}"; do [[ "$t" =~ ^[A-Za-z0-9_][A-Za-z0-9._/-]*$ && "$t" != *..* ]] || { echo "ERROR: unsafe --test or --executable path: $t" >&2; exit 2; }; done
for c in "${PGC[@]}"; do [[ "$c" =~ ^[A-Za-z][A-Za-z0-9_]{0,100}$ ]] || { echo "ERROR: unsafe --pg-class: $c" >&2; exit 2; }; done
case "$ROOT" in /mnt/*) echo "ERROR: the working root must be on the native WSL filesystem, not under /mnt (drvfs)" >&2; exit 2;; esac
DIR="${ROOT}/${TASK}"
[ ! -e "$DIR" ] || { echo "ERROR: $DIR already exists (never overwritten)" >&2; exit 2; }
mkdir -p "$ROOT"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
mkdir -p "${ROOT}/locks" "${ROOT}/kit/tasks"
# several agents may be prepared at the same time (docs/LOCAL-MULTI-AGENT.md): the shared venv and the shared kit files are created under one lock, and the kit files are
# replaced atomically (temp file + rename) so that a running agent never reads a half-written finish.sh or console
[ ! -L "${ROOT}/locks/setup.lock" ] || { echo "ERROR: ${ROOT}/locks/setup.lock is a symbolic link" >&2; exit 2; }
exec 9>>"${ROOT}/locks/setup.lock"; flock -w 900 9 || { echo "ERROR: could not take ${ROOT}/locks/setup.lock" >&2; exit 2; }
if [ "$VENV" = yes ] && [ ! -x "${ROOT}/.venv/bin/python" ]; then
  python3 -m venv "${ROOT}/.venv" || { echo "ERROR: python3 -m venv failed (install it once: sudo apt-get install -y python3-venv)" >&2; exit 2; }
  # review L3: exact versions (latest on the package index when pinned, 2026-12-13); transitive dependencies are not hash-pinned (docs/LOCAL-WORKER-SUPERVISED.md)
  "${ROOT}/.venv/bin/pip" install --quiet --disable-pip-version-check 'claude-agent-sdk==0.2.193' 'prompt_toolkit==3.0.53'
  echo "INSTALLED into ${ROOT}/.venv: $("${ROOT}/.venv/bin/pip" list --disable-pip-version-check 2>/dev/null | grep -Ei '^(claude-agent-sdk|prompt.toolkit) ' | tr -s ' ' | paste -sd ',')"
fi
mkdir -p "${ROOT}/kit/tasks"
# finish-v2.sh (mandatory scope files) is a NEW name: kit/finish.sh is left alone, so a workspace of the earlier launcher (a live agent) keeps the script it started with
for f in "${HERE}/finish.sh:finish-v2.sh" "${HERE}/../local-sdk/console/hasm_console_v07.py:hasm_console_v07.py"; do
  install -m 0644 "${f%%:*}" "${ROOT}/kit/.${f##*:}.new.$$" && mv -f "${ROOT}/kit/.${f##*:}.new.$$" "${ROOT}/kit/${f##*:}"
done
flock -u 9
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
# review M2: the scope copy outside the clone is the one finish.sh and the console /finish read; the clone copy must stay identical (else REFUSED)
install -m 0444 .local-worker/BASE_SHA "${ROOT}/kit/tasks/${TASK}.base"
install -m 0444 .local-worker/allowed-paths.txt "${ROOT}/kit/tasks/${TASK}.allowed"
# --newonly GLOB: shared directories in which this task may only ADD files (finish.sh refuses a modified existing file there)
{ [ ${#NEWONLY[@]} -eq 0 ] || printf '%s\n' "${NEWONLY[@]}"; } > "${ROOT}/kit/tasks/${TASK}.newonly"; chmod 0444 "${ROOT}/kit/tasks/${TASK}.newonly"
# --editable FILE: exact existing files that stay editable inside a new-files-only area; --addonly FILE: files that may only receive added registration lines (finish.sh checks the diff)
{ [ ${#EDITABLE[@]} -eq 0 ] || printf '%s\n' "${EDITABLE[@]}"; } > "${ROOT}/kit/tasks/${TASK}.editable"; chmod 0444 "${ROOT}/kit/tasks/${TASK}.editable"
{ [ ${#ADDONLY[@]} -eq 0 ] || printf '%s\n' "${ADDONLY[@]}"; } > "${ROOT}/kit/tasks/${TASK}.addonly"; chmod 0444 "${ROOT}/kit/tasks/${TASK}.addonly"
: > "${ROOT}/kit/tasks/${TASK}.deny"; chmod 0444 "${ROOT}/kit/tasks/${TASK}.deny"   # the multi-agent core rewrites it at every launch
printf '%s\n' "${EXECS[@]}" | grep -v '^$' > "${ROOT}/kit/tasks/${TASK}.executable" || true
chmod 0444 "${ROOT}/kit/tasks/${TASK}.executable"
if [ -n "$BRIEF" ]; then cp -- "$BRIEF" .local-worker/TASK.md; else printf '# %s\n(no brief given)\n' "$TASK" > .local-worker/TASK.md; fi
printf '%s\n' "${ROOT}/kit/finish-v2.sh" > .local-worker/FINISH
date -u +%Y-%m-%dT%H:%M:%SZ > .local-worker/STARTED_AT
{ printf '{"schema":"hasm-local-worker-commands/1","commands":['; n=0
  for t in "${TESTS[@]}"; do n=$((n+1)); [ $n -eq 1 ] || printf ','; printf '{"id":"test-%d","kind":"node-test","argv":["node","--test","%s"],"timeout_s":600,"network":false}' "$n" "$t"; done
  n=0; for c in "${PGC[@]}"; do n=$((n+1)); { [ ${#TESTS[@]} -eq 0 ] && [ $n -eq 1 ]; } || printf ','; printf '{"id":"pg-%d","kind":"pg-test","argv":["bash","scripts/test-pg/local-pg-test.sh","--class","%s"],"timeout_s":1800,"network":false}' "$n" "$c"; done
  printf ']}\n'; } > .local-worker/commands.json
printf '.local-worker/\n' >> .git/info/exclude
DISTRO="${WSL_DISTRO_NAME:-Ubuntu-24.04}"
echo "READY dir=${DIR} branch=local/${TASK} base=${BASE_SHA}"
echo "START (PowerShell, one line; the key is passed through WSLENV, never written to disk):"
echo "  \$env:WSLENV='ANTHROPIC_API_KEY/u'; wsl.exe -d ${DISTRO} --cd ${DIR} --exec ${ROOT}/.venv/bin/python ${ROOT}/kit/hasm_console_v07.py --supervised --workdir ${DIR}"
echo "FINISH: /finish inside the console, or: wsl.exe -d ${DISTRO} --exec bash ${ROOT}/kit/finish-v2.sh --dir ${DIR}"
