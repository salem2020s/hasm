#!/usr/bin/env bash
# Creates the ROOT-OWNED clone that `local-sdk-ctl prepare-base` / `prefetch` / `local-sdk-task fetch` need (docs/LOCAL-SDK-INSTALL.md).
#   sudo bash make-root-clone.sh [--from /mnt/c/HASM/Repository] [--to /var/lib/hasm-sdk/clone] [--ref <sha-or-branch>] [--worktree <40-hex commit> [--src-root /var/lib/hasm-sdk/src]]
# --worktree: ALL Linux install/validate workloads run from a root-owned checkout of ONE exact commit on the Linux file system (ext4), never from the Windows checkout on drvfs (I/O cost, and code
# executed from drvfs is not root-controlled): `git worktree add --detach <src-root>/<sha> <sha>` of this clone (concurrent runs of other commits never disturb each other). The Windows checkout
# is only the input of ONE `git clone/fetch` (hooks off, fsmonitor off, no filters). The last stdout line is `WORKTREE=<dir>`.
# Why: the Windows checkout on /mnt/c (drvfs) shows mode 0777 and a foreign owner, so `git archive` as root with GIT_CONFIG_GLOBAL=/dev/null fails with "dubious ownership" and safe.directory
# cannot be configured (the global config is neutralised on purpose). The clone lives on the Linux file system, is owned by root and is a FULL (not shallow) clone so the pinned base commit exists.
# Re-running updates it with `git fetch` (never deletes anything). Reads the source only.
set -euo pipefail
FROM="/mnt/c/HASM/Repository"; TO="/var/lib/hasm-sdk/clone"; REF=""; WT=""; SRCROOT=""
while [[ $# -gt 0 ]]; do case "$1" in --from) FROM="${2:-}"; shift 2;; --to) TO="${2:-}"; shift 2;; --ref) REF="${2:-}"; shift 2;; --worktree) WT="${2:-}"; shift 2;; --src-root) SRCROOT="${2:-}"; shift 2;; *) echo "ERROR: unknown argument: $1" >&2; exit 2;; esac; done
[[ "$(id -u)" == 0 ]] || { echo "ERROR: must run as root: sudo bash $0" >&2; exit 1; }
case "${TO}" in /mnt/*) echo "ERROR: the clone must be on the Linux file system, not ${TO} (drvfs)." >&2; exit 1;; /*) ;; *) echo "ERROR: --to must be an absolute path." >&2; exit 2;; esac
[[ -d "${FROM}/.git" || -f "${FROM}/.git" ]] || { echo "ERROR: ${FROM} is not a git checkout." >&2; exit 1; }
# a private, root-created global config trusting ONLY the source for reading (the upload-pack child does not honour a command-line safe.directory); removed on exit
GC="$(mktemp)"; trap 'rm -f "${GC}"' EXIT; printf '[safe]\n\tdirectory = *\n' > "${GC}"
export GIT_CONFIG_GLOBAL="${GC}" GIT_CONFIG_NOSYSTEM=1
G=(/usr/bin/git -c core.fsmonitor=false -c core.hooksPath=/dev/null -c advice.detachedHead=false)
[[ -z "${WT}" || "${WT}" =~ ^[0-9a-f]{40}$ ]] || { echo "ERROR: --worktree needs a full 40-hex commit id (the source commit must be explicit)." >&2; exit 2; }
[[ -n "${SRCROOT}" ]] || SRCROOT="$(dirname "${TO}")/src"
case "${SRCROOT}" in /mnt/*) echo "ERROR: --src-root must be on the Linux file system (${SRCROOT})." >&2; exit 1;; /*) ;; *) echo "ERROR: --src-root must be an absolute path." >&2; exit 2;; esac
if [[ -d "${TO}/.git" ]]; then "${G[@]}" -C "${TO}" fetch --no-tags -q "${FROM}" '+refs/heads/*:refs/remotes/origin/*'; echo "updated ${TO}"
else mkdir -p "$(dirname "${TO}")"; "${G[@]}" clone --no-hardlinks --no-local -q "${FROM}" "${TO}"; echo "cloned ${TO}"; fi
[[ -z "${REF}" ]] || { /usr/bin/git -C "${TO}" fetch -q "${FROM}" "${REF}" && echo "fetched ${REF}"; }
if [[ -n "${WT}" ]]; then
  "${G[@]}" -C "${TO}" cat-file -e "${WT}^{commit}" 2>/dev/null || "${G[@]}" -C "${TO}" fetch --no-tags -q "${FROM}" "${WT}" || { echo "ERROR: commit ${WT} is not available in ${FROM}." >&2; exit 1; }
  "${G[@]}" -C "${TO}" cat-file -e "${WT}^{commit}" || { echo "ERROR: commit ${WT} is not available after fetch." >&2; exit 1; }
  W="${SRCROOT}/${WT}"; mkdir -p "${SRCROOT}"; chmod 0755 "${SRCROOT}"
  if [[ -e "${W}" ]]; then
    if [[ "$("${G[@]}" -C "${W}" rev-parse HEAD 2>/dev/null)" == "${WT}" && -z "$("${G[@]}" -C "${W}" status --porcelain --ignored 2>/dev/null)" ]]; then echo "reusing ${W}"
    else "${G[@]}" -C "${TO}" worktree remove --force "${W}" 2>/dev/null || rm -rf -- "${W}"; "${G[@]}" -C "${TO}" worktree prune; fi   # only OUR derived directory <src-root>/<sha>
  fi
  [[ -e "${W}" ]] || { "${G[@]}" -C "${TO}" worktree add --detach --force -q "${W}" "${WT}"; echo "checked out ${WT} into ${W}"; }
  [[ "$("${G[@]}" -C "${W}" rev-parse HEAD)" == "${WT}" ]] || { echo "ERROR: ${W} is not at ${WT}." >&2; exit 1; }
  chown -R root:root "${W}"; chmod -R go-w "${W}"
fi
chown -R root:root "${TO}"; chmod -R go-w "${TO}"
echo "OK: $(stat -c '%U %a' "${TO}") ${TO} (use: --repo ${TO})"
[[ -z "${WT}" ]] || echo "WORKTREE=${W}"
