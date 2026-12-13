#!/usr/bin/env bash
# Creates the ROOT-OWNED clone that `local-sdk-ctl prepare-base` / `prefetch` / `local-sdk-task fetch` need (docs/LOCAL-SDK-INSTALL.md).
#   sudo bash make-root-clone.sh [--from /mnt/c/HASM/Repository] [--to /var/lib/hasm-sdk/clone] [--ref <sha-or-branch>]
# Why: the Windows checkout on /mnt/c (drvfs) shows mode 0777 and a foreign owner, so `git archive` as root with GIT_CONFIG_GLOBAL=/dev/null fails with "dubious ownership" and safe.directory
# cannot be configured (the global config is neutralised on purpose). The clone lives on the Linux file system, is owned by root and is a FULL (not shallow) clone so the pinned base commit exists.
# Re-running updates it with `git fetch` (never deletes anything). Reads the source only.
set -euo pipefail
FROM="/mnt/c/HASM/Repository"; TO="/var/lib/hasm-sdk/clone"; REF=""
while [[ $# -gt 0 ]]; do case "$1" in --from) FROM="${2:-}"; shift 2;; --to) TO="${2:-}"; shift 2;; --ref) REF="${2:-}"; shift 2;; *) echo "ERROR: unknown argument: $1" >&2; exit 2;; esac; done
[[ "$(id -u)" == 0 ]] || { echo "ERROR: must run as root: sudo bash $0" >&2; exit 1; }
case "${TO}" in /mnt/*) echo "ERROR: the clone must be on the Linux file system, not ${TO} (drvfs)." >&2; exit 1;; /*) ;; *) echo "ERROR: --to must be an absolute path." >&2; exit 2;; esac
[[ -d "${FROM}/.git" || -f "${FROM}/.git" ]] || { echo "ERROR: ${FROM} is not a git checkout." >&2; exit 1; }
# a private, root-created global config trusting ONLY the source for reading (the upload-pack child does not honour a command-line safe.directory); removed on exit
GC="$(mktemp)"; trap 'rm -f "${GC}"' EXIT; printf '[safe]\n\tdirectory = *\n' > "${GC}"
export GIT_CONFIG_GLOBAL="${GC}" GIT_CONFIG_NOSYSTEM=1
G=(/usr/bin/git -c core.fsmonitor=false)
if [[ -d "${TO}/.git" ]]; then "${G[@]}" -C "${TO}" fetch --no-tags -q "${FROM}" '+refs/heads/*:refs/remotes/origin/*'; echo "updated ${TO}"
else mkdir -p "$(dirname "${TO}")"; "${G[@]}" clone --no-hardlinks --no-local -q "${FROM}" "${TO}"; echo "cloned ${TO}"; fi
[[ -z "${REF}" ]] || { /usr/bin/git -C "${TO}" fetch -q "${FROM}" "${REF}" && echo "fetched ${REF}"; }
chown -R root:root "${TO}"; chmod -R go-w "${TO}"
echo "OK: $(stat -c '%U %a' "${TO}") ${TO} (use: --repo ${TO})"
