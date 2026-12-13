#!/usr/bin/env bash
# WSL side of the HASM Local SDK installation (called by Install-HasmLocalSdk.ps1; can also be run as root in WSL).
#   install-wsl.sh --source <repo checkout> [--kit-dir /mnt/c/HASM/AgentSDK] [--prefix <root>] [--skip-user] [--uid 59871] [--user hasm-pgtest] [--worker-user <name>] [--no-preflight] [--allow-real-accounts-with-prefix]
# Idempotent. Never overwrites an existing configuration (a <file>.new is written beside it and the differences are reported). Backs up before changing anything.
# Installs root-owned, hash-pinned copies of the broker and the pg boundary, creates the unprivileged test user (no sudo, no login), writes configs with
# local_workers_enabled=false. It grants no root to workers and never touches CLAUDE.md, .github or tools/verify (it only READS the source checkout).
set -euo pipefail
die() { echo "ERROR: $*" >&2; exit 1; }
NO_PREFLIGHT=no; PREFIX_REAL=no; SRC=""; KIT="/mnt/c/HASM/AgentSDK"; PREFIX=""; SKIP_USER=no; UID_N=59871; USER_N="hasm-pgtest"; WORKER_USER=""; BROKER_UID=59870; BROKER_USER="hasm-broker"; WORKER_UID_N=1000; GROUP_N="hasm-sdk"; PF_USER="hasm-prefetch"; PF_UID=59872
while [[ $# -gt 0 ]]; do
  case "$1" in
    --source) SRC="${2:-}"; shift 2;; --kit-dir) KIT="${2:-}"; shift 2;; --prefix) PREFIX="${2:-}"; shift 2;;
    --skip-user) SKIP_USER=yes; shift;; --no-preflight) NO_PREFLIGHT=yes; shift;; --allow-real-accounts-with-prefix) PREFIX_REAL=yes; shift;; --worker-user) WORKER_USER="${2:-}"; shift 2;; --group) GROUP_N="${2:-}"; shift 2;; --prefetch-user) PF_USER="${2:-}"; shift 2;; --prefetch-uid) PF_UID="${2:-}"; shift 2;; --broker-user) BROKER_USER="${2:-}"; shift 2;; --broker-uid) BROKER_UID="${2:-}"; shift 2;; --uid) UID_N="${2:-}"; shift 2;; --user) USER_N="${2:-}"; shift 2;;
    *) die "unknown argument: $1";;
  esac
done
[[ "$(id -u)" == "0" ]] || die "must run as root (it creates root-owned, pinned files)."
[[ -n "${SRC}" && -d "${SRC}/scripts/ops/local-sdk" ]] || die "--source must be a checkout containing scripts/ops/local-sdk."
[[ "${UID_N}" =~ ^[0-9]+$ && "${UID_N}" -ge 1000 ]] || die "--uid must be a number >= 1000."
[[ "${USER_N}" =~ ^[a-z_][a-z0-9_-]{0,31}$ ]] || die "--user is not a valid account name."
[[ "${GROUP_N}" =~ ^[a-z_][a-z0-9_-]{0,31}$ && "${BROKER_USER}" =~ ^[a-z_][a-z0-9_-]{0,31}$ && "${BROKER_UID}" =~ ^[0-9]+$ && "${BROKER_UID}" -ge 59000 ]] || die "--group/--broker-user/--broker-uid invalid (uid must be in the reserved range >= 59000)."
[[ -z "${WORKER_USER}" || "${WORKER_USER}" =~ ^[a-z_][a-z0-9_-]{0,31}$ ]] || die "--worker-user is not a valid account name."
[[ -f "${KIT}/hasm_resource_policy.json" ]] || die "the owner's ${KIT}/hasm_resource_policy.json was not found (it is read, backed up and mapped; never overwritten)."
for c in node sha256sum install cp find; do command -v "$c" >/dev/null 2>&1 || die "$c is required: sudo apt-get update && sudo apt-get install -y nodejs coreutils findutils   (the SYSTEM node in /usr/bin; nvm is invisible to wsl --exec)"; done
# F-14: --prefix relocates FILES only; accounts and groups are always real. Refuse the production account names with --prefix unless explicitly allowed (tests use test names).
if [[ -n "${PREFIX}" && "${PREFIX_REAL}" != yes ]]; then
  [[ "${GROUP_N}" != hasm-sdk && "${BROKER_USER}" != hasm-broker && "${BROKER_UID}" != 59870 && "${UID_N}" != 59871 && "${USER_N}" != hasm-pgtest && "${PF_USER}" != hasm-prefetch && "${PF_UID}" != 59872 ]] \
    || die "--prefix does NOT relocate accounts: it would create the REAL group hasm-sdk / users hasm-broker, hasm-pgtest, hasm-prefetch on this machine. Use test names (--group/--broker-user/--broker-uid/--user/--uid/--prefetch-user/--prefetch-uid) or pass --allow-real-accounts-with-prefix."
fi
# the owner's policy is validated BEFORE the first change (F-15)
SRC_EARLY="$(cd "${SRC}" && pwd -P)"
POLICY_ERR="$(node -e 'const {readKitPolicy,mapToBroker}=require(process.argv[1]); const k=readKitPolicy(process.argv[2]); mapToBroker(k.policy);' "${SRC_EARLY}/scripts/ops/local-sdk/broker/kit-policy.js" "${KIT}/hasm_resource_policy.json" 2>&1 >/dev/null)" || die "the owner's ${KIT}/hasm_resource_policy.json was refused (fail closed; nothing was changed): ${POLICY_ERR:0:1500}"
# preflight (read-only): names every missing prerequisite with ONE exact fix line; nothing has been changed yet
if [[ "${NO_PREFLIGHT}" != yes ]]; then
  node "${SRC_EARLY}/scripts/ops/local-sdk/install/preflight.js" --for install --source "${SRC_EARLY}" ${WSL_DISTRO_NAME:+--distro "${WSL_DISTRO_NAME}"} >&2 || die "preflight failed (nothing was changed): run the 'fix:' lines above, then run this installer again."
fi
SRC="$(cd "${SRC}" && pwd -P)"
P="${PREFIX%/}"
INSTALL="${P}/opt/hasm-sdk"; CONF="${P}/etc/hasm-sdk"; STATE="${P}/var/lib/hasm-sdk"; BACKUPS="${P}/var/backups/hasm-sdk"
case "${INSTALL}/" in "${SRC}"/*) die "the install directory must not be inside the source checkout.";; esac
TS="$(date -u +%Y%m%dT%H%M%SZ)"; REPORT_ACTIONS=()
note() { REPORT_ACTIONS+=("$1"); echo "install: $1"; }

# --- 1. release directory named by the content hash of the files to install (identical content = identical directory = no change)
FILES=(scripts/ops/local-sdk/lib.js docs/local-sdk/reservation.schema.json)
while IFS= read -r f; do FILES+=("${f}"); done < <(cd "${SRC}" && find scripts/ops/local-sdk/broker scripts/ops/local-sdk/pg-boundary scripts/ops/local-sdk/install scripts/ops/local-sdk/task scripts/ops/local-sdk/console -type f ! -name '*.test.js' ! -path '*/baseline/*' ! -name '*.md' | LC_ALL=C sort)
for f in "${FILES[@]}"; do [[ -f "${SRC}/${f}" && ! -L "${SRC}/${f}" ]] || die "source file missing or a symlink: ${f}"; done
HASH="$(cd "${SRC}" && for f in "${FILES[@]}"; do printf '%s  %s\n' "$(sha256sum "${f}" | cut -d' ' -f1)" "${f}"; done | sha256sum | cut -c1-16)"
REL="${INSTALL}/releases/${HASH}"
install -d -m 0755 -o root -g root "${P}/opt" "${INSTALL}" "${INSTALL}/releases"
if [[ -d "${REL}" ]]; then
  note "release ${HASH} already installed (unchanged)"
else
  TMP="${INSTALL}/releases/.tmp-${HASH}-$$"; rm -rf "${TMP}"; install -d -m 0755 -o root -g root "${TMP}"
  for f in "${FILES[@]}"; do install -D -m 0644 -o root -g root "${SRC}/${f}" "${TMP}/${f}"; done
  node "${TMP}/scripts/ops/local-sdk/install/install-logic.js" adapter-manifest "${TMP}/scripts/ops/local-sdk/install/adapters" > "${TMP}/adapters.manifest.json" || die "adapter manifest failed."
  chmod 0644 "${TMP}/adapters.manifest.json"
  ( cd "${TMP}" && for f in "${FILES[@]}" adapters.manifest.json; do sha256sum "${f}"; done > SHA256SUMS && chmod 0644 SHA256SUMS && chown root:root SHA256SUMS )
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

# --- 3. accounts, directories, configuration (create when missing, never overwrite)
getent group "${GROUP_N}" >/dev/null 2>&1 || groupadd -r "${GROUP_N}"
getent group "${BROKER_UID}" >/dev/null 2>&1 || groupadd -g "${BROKER_UID}" "${BROKER_USER}"
if getent passwd "${BROKER_UID}" >/dev/null 2>&1; then [[ "$(getent passwd "${BROKER_UID}" | cut -d: -f1)" == "${BROKER_USER}" ]] || die "uid ${BROKER_UID} is held by account $(getent passwd "${BROKER_UID}" | cut -d: -f1), not ${BROKER_USER}: refusing to reuse a foreign account as the broker."; else useradd -u "${BROKER_UID}" -g "${BROKER_UID}" -G "${GROUP_N}" -M -N -s /usr/sbin/nologin "${BROKER_USER}"; fi
if [[ -z "${WORKER_USER}" ]]; then WORKER_USER="$(getent passwd 1000 | cut -d: -f1 || true)"; fi
if [[ -n "${WORKER_USER}" ]] && getent passwd "${WORKER_USER}" >/dev/null 2>&1; then WORKER_UID_N="$(id -u "${WORKER_USER}")"; [[ "${WORKER_UID_N}" -ge 1000 ]] || die "the worker user must be an unprivileged account (uid >= 1000), not ${WORKER_USER} (uid ${WORKER_UID_N})."; GID_N="$(getent group "${GROUP_N}" | cut -d: -f3)"; STALE=no; for pd in /proc/[0-9]*; do [[ "$(stat -c %u "${pd}" 2>/dev/null)" == "${WORKER_UID_N}" ]] && ! grep -q "^Groups:.*\b${GID_N}\b" "${pd}/status" 2>/dev/null && { STALE=yes; break; }; done
  id -nG "${WORKER_USER}" | tr ' ' '\n' | grep -qx "${GROUP_N}" || STALE=yes
  usermod -aG "${GROUP_N}" "${WORKER_USER}"; note "worker user ${WORKER_USER} (uid ${WORKER_UID_N}) is a member of ${GROUP_N} (a new WSL session is needed for the group to apply)"; else note "no worker user found: pass --worker-user"; fi
if [[ "${STALE:-no}" == yes ]]; then echo "ACTION REQUIRED: the group ${GROUP_N} is not effective in running sessions yet. In PowerShell run exactly:  wsl --terminate ${WSL_DISTRO_NAME:-Ubuntu-24.04}" >&2; note "ACTION REQUIRED in PowerShell: wsl --terminate ${WSL_DISTRO_NAME:-Ubuntu-24.04}"; fi
install -d -m 0755 -o root -g root "${CONF}" "${P}/var" "${P}/var/lib" "${STATE}" "${STATE}/pins" "${STATE}/work" "${STATE}/results" "${STATE}/pg-status"   # pg-status: written ONLY by root (drain), read by the broker
install -d -m 0750 -o "${BROKER_UID}" -g "${GROUP_N}" "${STATE}/state" "${STATE}/state/inbox" "${STATE}/state/pg-queue"
install -d -m 0750 -o "${BROKER_UID}" -g "${GROUP_N}" "${STATE}/sock"
install -d -m 0775 -o root -g "${GROUP_N}" "${STATE}/workers"
LOGIC="${REL}/scripts/ops/local-sdk/install/install-logic.js"
# the owner's kit policy is only READ; a copy is kept in the backup directory (never written back, never overwritten)
install -d -m 0755 "${BACKUPS}/${TS}"; cp -p "${KIT}/hasm_resource_policy.json" "${BACKUPS}/${TS}/hasm_resource_policy.json"; note "backed up ${KIT}/hasm_resource_policy.json to ${BACKUPS}/${TS}"
BROKER_CFG="${CONF}/broker.json"
OUT="$(node "${LOGIC}" build-config --kit "${KIT}" --state-dir "${STATE}/state" --existing "${BROKER_CFG}" --adapters "${REL}/scripts/ops/local-sdk/install/adapters" --release-adapters "${INSTALL}/current/scripts/ops/local-sdk/install/adapters" --socket "${STATE}/sock/admission.sock" --worker-uid "${WORKER_UID_N}" --group "${GROUP_N}" --pg-status "${STATE}/pg-status")" || die "the owner's hasm_resource_policy.json was refused (fail closed): see the message above."
ACTION="$(printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.parse(s).action))')"
if [[ "${ACTION}" == create ]]; then
  printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.stringify(JSON.parse(s).config,null,1)+"\n"))' > "${BROKER_CFG}.tmp"
  chown root:root "${BROKER_CFG}.tmp"; chmod 0644 "${BROKER_CFG}.tmp"; mv -f "${BROKER_CFG}.tmp" "${BROKER_CFG}"; note "created ${BROKER_CFG} from the owner's policy (local_workers_enabled=false)"
else
  printf '%s' "${OUT}" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>process.stdout.write(JSON.stringify(JSON.parse(s).fresh,null,1)+"\n"))' > "${BROKER_CFG}.fresh"
  if cmp -s "${BROKER_CFG}" "${BROKER_CFG}.fresh"; then rm -f "${BROKER_CFG}.fresh" "${BROKER_CFG}.new"; note "existing ${BROKER_CFG} already matches the defaults (unchanged)"
  else
    cp -p "${BROKER_CFG}" "${BACKUPS}/${TS}/broker.json"
    mv -f "${BROKER_CFG}.fresh" "${BROKER_CFG}.new"; chown root:root "${BROKER_CFG}.new"; chmod 0644 "${BROKER_CFG}.new"
    note "kept existing ${BROKER_CFG} (owner-tuned values preserved; backup in ${BACKUPS}/${TS}; defaults in broker.json.new)"
  fi
  # the adapter pins (file + sha256) always follow the installed release: only those two keys change, after a backup
  node "${REL}/scripts/ops/local-sdk/broker/local-sdk-ctl.js" pin-adapters >/dev/null 2>&1 || true
fi
BOUND_CFG="${CONF}/pg-boundary.json"
if [[ ! -e "${BOUND_CFG}" ]]; then
  node -e '
    const [out, user, uid, state, pins, work, results, worker, bcfg, buid, status, pfuser, pfuid] = process.argv.slice(1);
    require("fs").writeFileSync(out, JSON.stringify({ schema: "hasm-local-sdk-pg-boundary-config/1", unpriv: { user, uid: Number(uid), gid: Number(uid) }, pin_root: pins, work_root: work, worker_root: worker, results_root: results, broker_state_dir: state, broker_config: bcfg, broker_uid: Number(buid), status_root: status, prefetch_unpriv: { user: pfuser, uid: Number(pfuid), gid: Number(pfuid) } }, null, 1) + "\n");' \
    "${BOUND_CFG}.tmp" "${USER_N}" "${UID_N}" "${STATE}/state" "${STATE}/pins" "${STATE}/work" "${STATE}/results" "${STATE}/workers" "${BROKER_CFG}" "${BROKER_UID}" "${STATE}/pg-status" "${PF_USER}" "${PF_UID}"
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
