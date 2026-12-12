#!/usr/bin/env bash
# WSL side of the HASM Local SDK installation (called by Install-HasmLocalSdk.ps1; can also be run as root in WSL).
#   install-wsl.sh --source <repo checkout> [--kit-dir /mnt/c/HASM/AgentSDK] [--prefix <root>] [--skip-user] [--uid 59871] [--user hasm-pgtest]
# Idempotent. Never overwrites an existing configuration (a <file>.new is written beside it and the differences are reported). Backs up before changing anything.
# Installs root-owned, hash-pinned copies of the broker and the pg boundary, creates the unprivileged test user (no sudo, no login), writes configs with
# local_workers_enabled=false. It grants no root to workers and never touches CLAUDE.md, .github or tools/verify (it only READS the source checkout).
set -euo pipefail
die() { echo "ERROR: $*" >&2; exit 1; }
SRC=""; KIT="/mnt/c/HASM/AgentSDK"; PREFIX=""; SKIP_USER=no; UID_N=59871; USER_N="hasm-pgtest"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --source) SRC="${2:-}"; shift 2;; --kit-dir) KIT="${2:-}"; shift 2;; --prefix) PREFIX="${2:-}"; shift 2;;
    --skip-user) SKIP_USER=yes; shift;; --uid) UID_N="${2:-}"; shift 2;; --user) USER_N="${2:-}"; shift 2;;
    *) die "unknown argument: $1";;
  esac
done
[[ "$(id -u)" == "0" ]] || die "must run as root (it creates root-owned, pinned files)."
[[ -n "${SRC}" && -d "${SRC}/scripts/ops/local-sdk" ]] || die "--source must be a checkout containing scripts/ops/local-sdk."
[[ "${UID_N}" =~ ^[0-9]+$ && "${UID_N}" -ge 1000 ]] || die "--uid must be a number >= 1000."
[[ "${USER_N}" =~ ^[a-z_][a-z0-9_-]{0,31}$ ]] || die "--user is not a valid account name."
for c in node sha256sum install cp find; do command -v "$c" >/dev/null 2>&1 || die "$c is required."; done
SRC="$(cd "${SRC}" && pwd -P)"
P="${PREFIX%/}"
INSTALL="${P}/opt/hasm-sdk"; CONF="${P}/etc/hasm-sdk"; STATE="${P}/var/lib/hasm-sdk"; BACKUPS="${P}/var/backups/hasm-sdk"
case "${INSTALL}/" in "${SRC}"/*) die "the install directory must not be inside the source checkout.";; esac
TS="$(date -u +%Y%m%dT%H%M%SZ)"; REPORT_ACTIONS=()
note() { REPORT_ACTIONS+=("$1"); echo "install: $1"; }

# --- 1. release directory named by the content hash of the files to install (identical content = identical directory = no change)
FILES=(scripts/ops/local-sdk/lib.js docs/local-sdk/reservation.schema.json)
while IFS= read -r f; do FILES+=("${f}"); done < <(cd "${SRC}" && find scripts/ops/local-sdk/broker scripts/ops/local-sdk/pg-boundary scripts/ops/local-sdk/install -type f ! -name '*.test.js' | LC_ALL=C sort)
for f in "${FILES[@]}"; do [[ -f "${SRC}/${f}" && ! -L "${SRC}/${f}" ]] || die "source file missing or a symlink: ${f}"; done
HASH="$(cd "${SRC}" && for f in "${FILES[@]}"; do printf '%s  %s\n' "$(sha256sum "${f}" | cut -d' ' -f1)" "${f}"; done | sha256sum | cut -c1-16)"
REL="${INSTALL}/releases/${HASH}"
install -d -m 0755 -o root -g root "${P}/opt" "${INSTALL}" "${INSTALL}/releases"
if [[ -d "${REL}" ]]; then
  note "release ${HASH} already installed (unchanged)"
else
  TMP="${INSTALL}/releases/.tmp-${HASH}-$$"; rm -rf "${TMP}"; install -d -m 0755 -o root -g root "${TMP}"
  for f in "${FILES[@]}"; do install -D -m 0644 -o root -g root "${SRC}/${f}" "${TMP}/${f}"; done
  ( cd "${TMP}" && for f in "${FILES[@]}"; do sha256sum "${f}"; done > SHA256SUMS && chmod 0644 SHA256SUMS && chown root:root SHA256SUMS )
  find "${TMP}" -type d -exec chmod 0755 {} + -exec chown root:root {} +
  ( cd "${TMP}" && sha256sum --quiet -c SHA256SUMS ) || die "hash verification of the new release failed."
  mv "${TMP}" "${REL}"; note "installed release ${HASH}"
fi
# --- 2. `current` symlink (root-owned); the previous release stays on disk for rollback
install -d -m 0755 -o root -g root "${BACKUPS}"
PREV=""; [[ -L "${INSTALL}/current" ]] && PREV="$(readlink "${INSTALL}/current")"
if [[ "${PREV}" != "${REL}" ]]; then
  [[ -n "${PREV}" ]] && { printf '%s\n' "${PREV}" > "${BACKUPS}/previous-release-${TS}.txt"; note "previous release recorded: ${PREV}"; }
  ln -sfn "${REL}" "${INSTALL}/current.new" && mv -T "${INSTALL}/current.new" "${INSTALL}/current"; note "current -> ${REL}"
fi
( cd "${REL}" && sha256sum --quiet -c SHA256SUMS ) || die "installed release does not match its SHA256SUMS."

# --- 3. configuration: create when missing, never overwrite
install -d -m 0755 -o root -g root "${CONF}" "${P}/var" "${P}/var/lib" "${STATE}" "${STATE}/state" "${STATE}/pins" "${STATE}/work" "${STATE}/results"
LOGIC="${REL}/scripts/ops/local-sdk/install/install-logic.js"
BROKER_CFG="${CONF}/broker.json"
OUT="$(node "${LOGIC}" build-config --kit "${KIT}" --state-dir "${STATE}/state" --existing "${BROKER_CFG}")"
ACTION="$(printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.parse(s).action))')"
if [[ "${ACTION}" == create ]]; then
  printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.stringify(JSON.parse(s).config,null,1)+"\n"))' > "${BROKER_CFG}.tmp"
  chown root:root "${BROKER_CFG}.tmp"; chmod 0644 "${BROKER_CFG}.tmp"; mv -f "${BROKER_CFG}.tmp" "${BROKER_CFG}"; note "created ${BROKER_CFG} (local_workers_enabled=false)"
else
  printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.stringify(JSON.parse(s).fresh,null,1)+"\n"))' > "${BROKER_CFG}.fresh"
  if cmp -s "${BROKER_CFG}" "${BROKER_CFG}.fresh"; then rm -f "${BROKER_CFG}.fresh" "${BROKER_CFG}.new"; note "existing ${BROKER_CFG} already matches the defaults (unchanged)"
  else
    install -d -m 0755 "${BACKUPS}/${TS}"; cp -p "${BROKER_CFG}" "${BACKUPS}/${TS}/broker.json"
    mv -f "${BROKER_CFG}.fresh" "${BROKER_CFG}.new"; chown root:root "${BROKER_CFG}.new"; chmod 0644 "${BROKER_CFG}.new"
    note "kept existing ${BROKER_CFG} (owner-tuned values preserved; backup in ${BACKUPS}/${TS}; defaults in broker.json.new)"
  fi
fi
BOUND_CFG="${CONF}/pg-boundary.json"
if [[ ! -e "${BOUND_CFG}" ]]; then
  node -e '
    const [out, user, uid, state, pins, work, results, worker] = process.argv.slice(1);
    require("fs").writeFileSync(out, JSON.stringify({ schema: "hasm-local-sdk-pg-boundary-config/1", unpriv: { user, uid: Number(uid), gid: Number(uid) }, pin_root: pins, work_root: work, worker_root: worker, results_root: results, broker_state_dir: state }, null, 1) + "\n");' \
    "${BOUND_CFG}.tmp" "${USER_N}" "${UID_N}" "${STATE}/state" "${STATE}/pins" "${STATE}/work" "${STATE}/results" "${STATE}/workers"
  install -d -m 0755 -o root -g root "${STATE}/workers"
  chown root:root "${BOUND_CFG}.tmp"; chmod 0644 "${BOUND_CFG}.tmp"; mv -f "${BOUND_CFG}.tmp" "${BOUND_CFG}"; note "created ${BOUND_CFG}"
else note "kept existing ${BOUND_CFG}"; fi

# --- 4. unprivileged test user (fixed uid/gid, no login shell, no home, no sudo/wheel); idempotent
if [[ "${SKIP_USER}" == yes ]]; then note "user creation skipped (--skip-user)"
else
  node "${REL}/scripts/ops/local-sdk/pg-boundary/admin.js" ensure-user --config "${BOUND_CFG}" >/dev/null || die "could not create the unprivileged user."
  note "unprivileged user ${USER_N} (uid ${UID_N}) present"
fi
# --- 5. result
printf '{"schema":"hasm-local-sdk-install/1","release":"%s","install_dir":"%s","config_dir":"%s","workers_enabled":false,"actions":[' "${HASH}" "${INSTALL}" "${CONF}"
first=yes; for a in "${REPORT_ACTIONS[@]}"; do [[ "${first}" == yes ]] || printf ','; first=no; printf '%s' "$(printf '%s' "${a}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.stringify(s)))')"; done; printf ']}\n'
