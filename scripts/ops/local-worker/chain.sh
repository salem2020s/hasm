#!/usr/bin/env bash
# Local master chain (PROPOSAL, not activated): ONE owner launch progresses through successive approved "waves" without relaunch.
# Runs INSIDE the HASM-Worker distro (started by Setup-HasmWorker.ps1 -Package <row with Chain> -Launch through wsl.exe --exec; the owner's terminal is inherited, no pipe).
#   chain.sh --manifest-ref origin/<branch> --envelope-sha256 <64 hex> --console-sha256 <64 hex> [--kit ~/hasm-kit] [--root ~/hasm-local] [--origin <url>]
#            [--manifest-path docs/local-worker/WAVES.json] [--base-refs main,feature/batch-1] [--python <exe>] [--console <file>] [--restore-cmd <cmd>|--no-restore]
#            [--wait-interval 1200] [--wait-cap 43200] [--exit-grace 60] [--poll 5]
# Per wave it runs the UNCHANGED setup.sh (one clone, one task id, branch local/<id>, one allow-list fixed at setup) and the UNCHANGED pinned console as a CHILD (not exec).
# It never deletes anything, never pushes, never touches a clone of another task, never reads a credential (public https fetch only).
# Exit codes: 0 chain complete, 2 stopped (invalid manifest/envelope/console/wave state, console failure), 3 waited the cap without a ready wave, 130/other: owner interrupt.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
KIT="${HOME}/hasm-kit"; ROOT="${HOME}/hasm-local"; ORIGIN=""; MREF=""; MPATH="docs/local-worker/WAVES.json"; BASEREFS="main,feature/batch-1"
ENVSHA=""; CONSHA=""; PY=""; CONSOLE=""; RESTORE="dotnet restore src/backend/Hasm.slnx"; WAIT_INT=1200; WAIT_CAP=43200; GRACE=60; POLL=5; ALLOC_REF="origin/main"
while [ $# -gt 0 ]; do case "$1" in
  --kit) KIT="$2"; shift 2;; --root) ROOT="$2"; shift 2;; --origin) ORIGIN="$2"; shift 2;; --manifest-ref) MREF="$2"; shift 2;; --manifest-path) MPATH="$2"; shift 2;;
  --base-refs) BASEREFS="$2"; shift 2;; --envelope-sha256) ENVSHA="$2"; shift 2;; --console-sha256) CONSHA="$2"; shift 2;; --python) PY="$2"; shift 2;; --console) CONSOLE="$2"; shift 2;;
  --restore-cmd) RESTORE="$2"; shift 2;; --no-restore) RESTORE=""; shift;; --wait-interval) WAIT_INT="$2"; shift 2;; --wait-cap) WAIT_CAP="$2"; shift 2;;
  --exit-grace) GRACE="$2"; shift 2;; --poll) POLL="$2"; shift 2;; --alloc-ref) ALLOC_REF="$2"; shift 2;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
stop() { echo "CHAIN STOPPED: $1" >&2; exit 2; }
[[ "$MREF" =~ ^origin/[A-Za-z0-9][A-Za-z0-9._/-]{0,100}$ && "$MREF" != *..* ]] || stop "--manifest-ref must be origin/<branch>"
[[ "$MPATH" =~ ^[A-Za-z0-9_][A-Za-z0-9._/-]*$ && "$MPATH" != *..* ]] || stop "unsafe --manifest-path"
[[ "$ENVSHA" =~ ^[0-9a-f]{64}$ ]] || stop "--envelope-sha256 (the owner-approved envelope hash, 64 hex) is required"
[[ "$CONSHA" =~ ^[0-9a-f]{64}$ ]] || stop "--console-sha256 (the pinned console hash, 64 hex) is required"
for n in "$WAIT_INT" "$WAIT_CAP" "$GRACE" "$POLL"; do [[ "$n" =~ ^[0-9]+$ ]] || stop "numeric option expected, got: $n"; done
case "$ROOT" in /mnt/*) stop "the working root must be on the native WSL filesystem";; esac
[ -d "$KIT/.git" ] || stop "$KIT is not a git clone (the kit clone of the distro)"
[ -n "$ORIGIN" ] || ORIGIN="$(git -C "$KIT" remote get-url origin)"
[ -n "$PY" ] || PY="${ROOT}/.venv/bin/python"
[ -n "$CONSOLE" ] || CONSOLE="${ROOT}/kit/hasm_console_v07.py"
command -v node >/dev/null 2>&1 || stop "node is required"
VAL="${HERE}/waves-validate.js"; [ -f "$VAL" ] || stop "missing ${VAL}"
export GIT_TERMINAL_PROMPT=0
g() { git -c credential.helper= "$@"; }
BRANCH="${MREF#origin/}"
CH="${ROOT}/kit/chain"; mkdir -p "$CH"
MAN="${CH}/waves.json"

sha_of() { sha256sum "$1" | cut -d' ' -f1; }
fetch_manifest() {   # public https, no credential; a failed fetch keeps the last good manifest only if it is already on disk (never silently)
  g -C "$KIT" fetch -q origin "+refs/heads/${BRANCH}:refs/remotes/origin/${BRANCH}" || return 1
  local b; IFS=, read -ra bs <<<"$BASEREFS"
  for b in "${bs[@]}"; do g -C "$KIT" fetch -q origin "+refs/heads/${b}:refs/remotes/origin/${b}" 2>/dev/null || true; done
  g -C "$KIT" fetch -q origin "+refs/heads/main:refs/remotes/origin/main" 2>/dev/null || true
  git -C "$KIT" show "${MREF}:${MPATH}" > "${MAN}.new" || return 1
  mv -f "${MAN}.new" "$MAN"
}
validate_manifest() {
  local out; out="$(node "$VAL" validate "$MAN" --repo "$KIT" --base-refs "$BASEREFS" 2>&1)" || stop "invalid manifest or ENVELOPE VIOLATION (nothing was started for it):
${out}"
  [ "$(node "$VAL" envelope-hash "$MAN")" = "$ENVSHA" ] || stop "the envelope in the manifest differs from the owner-approved envelope hash ${ENVSHA}: owner approval required, nothing was started"
}
lc() { printf '%s' "$1" | tr 'A-Z' 'a-z'; }
wave_ws() { printf '%s/%s' "$ROOT" "$1"; }
wave_done() {   # DONE marker: docs/evidence/<lowercase id>/FINAL.md on the wave's branch (committed HEAD of its workspace) containing the line ALL_TASKS_COMPLETE
  local ws; ws="$(wave_ws "$1")"; [ -f "${ws}/.local-worker/TASK.md" ] || return 1
  git -C "$ws" show "HEAD:docs/evidence/$(lc "$1")/FINAL.md" 2>/dev/null | grep -qx 'ALL_TASKS_COMPLETE'
}
done_list() { local id out=""; for id in $(node -e 'for (const w of JSON.parse(require("fs").readFileSync(process.argv[1],"utf8")).waves) console.log(w.id)' "$MAN"); do wave_done "$id" && out="${out}${out:+,}${id}"; done; printf '%s' "$out"; }
check_console() {
  [ -f "$CONSOLE" ] && [ ! -L "$CONSOLE" ] || stop "console missing: ${CONSOLE}"
  [ "$(sha_of "$CONSOLE")" = "$CONSHA" ] || stop "console hash differs from the pin (${CONSHA}); refusing to start it"
}
wave_json() { node -e 'const m=JSON.parse(require("fs").readFileSync(process.argv[1],"utf8"));process.stdout.write(JSON.stringify(m.waves.find(w=>w.id===process.argv[2])))' "$MAN" "$1"; }

run_wave() {
  local id="$1" wj="${CH}/wave-$1.json" ws; ws="$(wave_ws "$1")"
  wave_json "$id" > "$wj"
  local base brief; base="$(node "$VAL" field "$wj" baseSha)"; base="${base%$'\n'}"; brief="$(node "$VAL" field "$wj" brief)"; brief="${brief%$'\n'}"
  mapfile -t ALLOWED < <(node "$VAL" field "$wj" allowed)
  local flags=(--supervised --workdir "$ws" --autocontinue unlimited)
  if [ -f "${ws}/.local-worker/TASK.md" ]; then
    echo "[chain] wave ${id}: workspace exists, resuming (never re-created)"
    [ "$(cat "${ROOT}/kit/tasks/${id}.base" 2>/dev/null)" = "$base" ] || stop "wave ${id}: the existing workspace was set up with another base than the manifest row (never recreated or changed)"
    local want have; want="$(printf '%s\n' "${ALLOWED[@]}")"; have="$(cat "${ROOT}/kit/tasks/${id}.allowed" 2>/dev/null)"
    [ "$want" = "$have" ] || stop "wave ${id}: the allow-list fixed at setup differs from the manifest row; a widened or changed row needs a NEW wave id (the old workspace is never changed)"
    flags+=(--resume)
  else
    [ ! -e "$ws" ] || stop "wave ${id}: ${ws} exists but is not a prepared workspace (never overwritten or deleted)"
    local bf="${ROOT}/${id}-brief.md"
    git -C "$KIT" show "${MREF}:${brief}" > "$bf" || stop "wave ${id}: brief ${brief} not found at ${MREF}"
    git -C "$KIT" show "${ALLOC_REF}:docs/LOCAL-WORKER-ALLOCATION.md" >> "$bf" 2>/dev/null || true
    local pinned="${CH}/console.pinned"; cp -f -- "$CONSOLE" "$pinned"
    local args=(--task "$id" --no-venv --base "$base" --origin "$ORIGIN" --root "$ROOT" --brief "$bf")
    local a; for a in "${ALLOWED[@]}"; do args+=(--allowed "$a"); done
    bash "${HERE}/setup.sh" "${args[@]}"
    install -m 0644 "$pinned" "$CONSOLE"   # setup.sh reinstalls the console of the kit tree; the pinned one is put back and re-verified before the start
    if [ -n "$RESTORE" ]; then echo "[chain] wave ${id}: restoring dependencies"; ( cd "$ws" && bash -c "$RESTORE" ); fi
    local fm="${ROOT}/kit/first-message-${id}.txt"
    local msg; msg="$(node "$VAL" field "$wj" firstMessage)"
    ( set -e; rm -f -- "$fm"; umask 077; set -C
      printf '%s\nChain protocol: when the whole scope of this wave is DONE or documented as blocked, commit docs/evidence/%s/FINAL.md containing the single line ALL_TASKS_COMPLETE, then end your last message with ALL_TASKS_COMPLETE. The next wave starts only from that committed marker.\n' "$msg" "$(lc "$id")" > "$fm" )
    flags+=(--initial-prompt-file "$fm")
  fi
  check_console
  echo "[chain] wave ${id}: starting the pinned console (${#ALLOWED[@]} allowed entries; the console enforces this wave's union allow-list)"
  local watch=""
  if [ "$GRACE" -gt 0 ]; then
    ( set +e; local seen=0
      while :; do
        sleep "$POLL"
        if wave_done "$id" && grep -q 'ALL_TASKS_COMPLETE' "${ws}/.local-worker/STOP_REASON" 2>/dev/null; then
          seen=$((seen + POLL)); [ "$seen" -ge "$GRACE" ] || continue
          pid="$(pgrep -P "$CHAIN_PID" -f -- "$CONSOLE" | head -n1)"; [ -n "$pid" ] || exit 0
          echo "[chain] wave ${id}: ALL_TASKS_COMPLETE recorded and FINAL.md committed; closing the idle console (SIGINT)" >&2
          kill -INT "$pid" 2>/dev/null; sleep 30; kill -0 "$pid" 2>/dev/null && kill -TERM "$pid" 2>/dev/null; exit 0
        else seen=0; fi
      done ) &
    watch=$!
  fi
  local code=0
  "$PY" "$CONSOLE" "${flags[@]}" || code=$?   # foreground child: the owner's tty is inherited, no pipe
  [ -z "$watch" ] || { kill "$watch" 2>/dev/null || true; wait "$watch" 2>/dev/null || true; }
  if wave_done "$id"; then echo "[chain] wave ${id}: DONE (FINAL.md with ALL_TASKS_COMPLETE committed; console exit ${code})"; return 0; fi
  local why; why="$(cat "${ws}/.local-worker/STOP_REASON" 2>/dev/null || echo 'no STOP_REASON recorded')"
  stop "wave ${id} ended without a committed docs/evidence/$(lc "$id")/FINAL.md containing ALL_TASKS_COMPLETE (console exit ${code}; console stop reason: ${why}). Not restarting: inspect ${ws}, then run the launcher again to resume"
}

CHAIN_PID=$$
waited=0
while :; do
  fetch_manifest || { [ -f "$MAN" ] && echo "[chain] fetch failed; evaluating the last fetched manifest" >&2 || stop "cannot fetch the manifest from ${MREF}"; }
  validate_manifest
  done="$(done_list)"
  res="$(node "$VAL" next "$MAN" --done "$done")"
  state="$(node -e 'process.stdout.write(JSON.parse(process.argv[1]).state)' "$res")"
  case "$state" in
    complete) echo "CHAIN COMPLETE: every wave of the manifest is DONE (${done})"; exit 0;;
    ready) id="$(node -e 'process.stdout.write(JSON.parse(process.argv[1]).wave.id)' "$res")"; waited=0; run_wave "$id";;
    blocked)
      node -e 'for (const b of JSON.parse(process.argv[1]).blockers) console.log("[chain] blocked: " + b)' "$res"
      [ "$waited" -lt "$WAIT_CAP" ] || { echo "CHAIN WAITED ${waited}s without a ready wave (cap ${WAIT_CAP}s); exiting. Relaunch after the blocker is resolved." >&2; exit 3; }
      echo "[chain] no wave is ready; fetching again in ${WAIT_INT}s (waited ${waited}s of ${WAIT_CAP}s)"; sleep "$WAIT_INT"; waited=$((waited + WAIT_INT));;
    *) stop "unexpected state: ${state}";;
  esac
done
