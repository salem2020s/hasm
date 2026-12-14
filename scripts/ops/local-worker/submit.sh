#!/usr/bin/env bash
# Worker side of the automated delivery: runs the scope checks of finish.sh, writes the bundle into the outbox and then the request JSON
# (the request is written LAST and atomically, it is the commit marker the broker waits for). Holds no credential and uses no network.
#   submit.sh [--dir <clone>] [--outbox <dir>] [--kit <root>/kit]
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"; ARGS=(); OUTBOX=""; KIT=""; DIR="$(pwd)"
while [ $# -gt 0 ]; do case "$1" in --dir) DIR="$2"; shift 2;; --outbox) OUTBOX="$2"; shift 2;; --kit) KIT="$2"; shift 2;; *) echo "unknown argument: $1" >&2; exit 2;; esac; done
cd "$DIR"; ROOT="$(dirname "$(pwd -P)")"; [ -n "$KIT" ] || KIT="${ROOT}/kit"
[ -n "$OUTBOX" ] || OUTBOX="${ROOT}/outbox"   # inside the worker distro; the Windows-side Broker polls it (\\wsl.localhost\<distro>\...), the worker never reaches Windows
mkdir -p "$OUTBOX"
FOUT="$("$HERE/finish.sh" --dir "$DIR" --transfer "$OUTBOX" --kit "$KIT")" || exit 1
printf '%s\n' "$FOUT" | grep -v '^OWNER (PowerShell\|^  ' || true   # scope-check output; the manual import commands are not needed with the Broker
OUT="$(printf '%s\n' "$FOUT" | grep '^EXPORTED ')" || exit 1
B="$(sed -E 's/.*bundle=([^ ]+).*/\1/' <<<"$OUT")"; H="$(sed -E 's/.*head=([0-9a-f]{40}).*/\1/' <<<"$OUT")"; BASE="$(sed -E 's/.*base=([0-9a-f]{40}).*/\1/' <<<"$OUT")"
BR="$(sed -E 's/.*branch=(\S+).*/\1/' <<<"$OUT")"; TASK="${BR#local/}"
FENC=""; [ -f "$KIT/tasks/$TASK.fencing" ] && FENC="$(tr -d '\r\n' <"$KIT/tasks/$TASK.fencing")"
SHA="$(sha256sum "$B" | cut -d' ' -f1)"; SZ="$(stat -c %s "$B")"; NAME="$(basename "$B" .bundle)"
TMP="$OUTBOX/.${NAME}.tmp"
printf '{"version":1,"task":"%s","reservation":"","fencing":"%s","base":"%s","head":"%s","bundle":"%s","bundleSha256":"%s","bundleBytes":%s}\n' "$TASK" "$FENC" "$BASE" "$H" "$(basename "$B")" "$SHA" "$SZ" >"$TMP"
mv "$TMP" "$OUTBOX/${NAME}.request.json"
echo "SUBMITTED ${NAME}: the broker delivers it automatically to refs/heads/${BR} (no owner action)."
