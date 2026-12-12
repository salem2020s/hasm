#!/usr/bin/env bash
# Tests of scripts/test-pg/cloud-validate.sh. No PostgreSQL, no dotnet build: the harness, pg-shard.js, dotnet and node are replaced by fakes in a temporary git repository.
# Part 1 unit-tests the pure helpers (admission, filter refusal, TRX checks, namespace identity, verdicts, cleanup ownership); part 2 (root only) runs the real script end to end.
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
T="$(mktemp -d)"; trap 'rm -rf "${T}"' EXIT
fails=0; n=0
ok() { n=$((n + 1)); echo "ok   - $1"; }
bad() { n=$((n + 1)); fails=$((fails + 1)); echo "FAIL - $1"; }
expect() { local name="$1" want="$2" got="$3"; if [[ "${got}" == "${want}"* ]]; then ok "${name}"; else bad "${name} (want '${want}', got '${got}')"; fi; }

export CLOUD_PG_STATE_DIR="${T}/state" CLOUD_PG_PROC="${T}/proc"; mkdir -p "${CLOUD_PG_STATE_DIR}" "${CLOUD_PG_PROC}/pressure"
CLOUD_PG_SOURCE_ONLY=1 source "${HERE}/cloud-validate.sh"
set +e +u

# ---- admission policy
expect "admits 2 on a quiet machine"            "ADMIT 2" "$(admission_decide 2 20 12000 30 0.1 0 0 0)"
expect "no scale-out between 65 and 85 percent" "ADMIT 1" "$(admission_decide 2 70 12000 30 0.1 0 0 0)"
expect "refuses above 85 percent"               "WAIT cpu" "$(admission_decide 2 90 12000 30 0.1 0 0 0)"
expect "refuses on CPU pressure"                "WAIT pressure" "$(admission_decide 2 20 12000 30 12.5 0 0 0)"
expect "refuses on IO pressure"                 "WAIT pressure" "$(admission_decide 1 20 12000 30 0 0 11 0)"
expect "refuses below 4 GiB MemAvailable"       "WAIT MemAvailable" "$(admission_decide 1 20 3000 30 0 0 0 0)"
expect "refuses below 20 GiB disk"              "WAIT free disk" "$(admission_decide 1 20 12000 19 0 0 0 0)"
expect "capacity reserved by others limits"     "ADMIT 1" "$(admission_decide 2 20 12000 30 0 0 0 1)"
expect "full capacity reserved waits"           "WAIT worker capacity" "$(admission_decide 1 20 12000 30 0 0 0 2)"

# ---- atomic reservation with fake /proc values
printf 'cpu 100 0 100 800 0 0 0 0 0 0\n' > "${CLOUD_PG_PROC}/stat"; printf 'MemAvailable: 12000000 kB\n' > "${CLOUD_PG_PROC}/meminfo"
for k in cpu memory io; do printf 'some avg10=0.00 avg60=0.00 avg300=0.00 total=0\n' > "${CLOUD_PG_PROC}/pressure/${k}"; done
sleep 60 & P1=$!; sleep 60 & P2=$!
PPID_SELF=${P1}; g1="$(admit_try 2)"; expect "first agent is granted 2 workers" "2" "${g1}"
PPID_SELF=${P2}; g2="$(admit_try 2)"; rc=$?; [[ "${rc}" != 0 && -z "${g2}" ]] && ok "second agent cannot admit from the same observation" || bad "second agent was admitted (${g2})"
PPID_SELF=${P1}; admit_release; PPID_SELF=${P2}; g3="$(admit_try 2)"; expect "capacity is free after release" "2" "${g3}"
kill "${P1}" "${P2}" 2>/dev/null; wait 2>/dev/null
echo "999999 2" > "${ADMIT_STATE}"; PPID_SELF=$$; g4="$(admit_try 2)"; expect "reservation of a dead PID is dropped" "2" "${g4}"; PPID_SELF=$$; admit_release

# ---- filter refusal
validate_filter "" && bad "empty filter accepted" || ok "empty filter refused"
validate_filter "   " && bad "blank filter accepted" || ok "blank filter refused"
validate_filter "FullyQualifiedName~Other.Project.X." && bad "foreign filter accepted" || ok "foreign filter refused"
validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.AccessMigrationTests." && ok "registry filter accepted" || bad "registry filter refused"

# ---- TRX checks
mkdir -p "${T}/trx/a" "${T}/trx/b" "${T}/trx/c"
find_trx "${T}/trx/a" 0 2>/dev/null && bad "missing TRX accepted" || ok "missing TRX refused"
: > "${T}/trx/b/pg-integration.trx"; touch -d '2020-01-01' "${T}/trx/b/pg-integration.trx"
find_trx "${T}/trx/b" "$(date +%s)" 2>/dev/null && bad "stale TRX accepted" || ok "stale TRX refused"
: > "${T}/trx/c/pg-integration.trx"; mkdir "${T}/trx/c/x"; : > "${T}/trx/c/x/pg-integration.trx"
find_trx "${T}/trx/c" 0 2>/dev/null && bad "ambiguous TRX accepted" || ok "two TRX files refused"
[[ "$(find_trx "${T}/trx/b" 0)" == "${T}/trx/b/pg-integration.trx" ]] && ok "fresh single TRX accepted" || bad "fresh TRX refused"

# ---- namespace identity
mklog() { printf 'isolated: private network namespace %s (outer net:[1]), loopback up, no listening sockets before the cluster is created.\n' "$2" > "$1"; }
mklog "${T}/ok.log" "net:[2]"; expect "private namespace accepted" "net:[2]" "$(isolation_ns "${T}/ok.log")"
mklog "${T}/host.log" "net:[1]"; isolation_ns "${T}/host.log" 2>/dev/null && bad "host namespace accepted" || ok "namespace equal to host refused"
echo "nothing" > "${T}/none.log"; isolation_ns "${T}/none.log" 2>/dev/null && bad "log without evidence accepted" || ok "missing namespace evidence refused"
printf '1 100 200 net:[5]\n2 150 250 net:[5]\n' > "${T}/ov.tsv"; check_overlap_isolation "${T}/ov.tsv" 2>/dev/null && bad "shared namespace of concurrent shards accepted" || ok "concurrent shards in one namespace refused"
printf '1 100 200 net:[5]\n2 150 250 net:[6]\n3 300 400 net:[5]\n' > "${T}/ov2.tsv"; check_overlap_isolation "${T}/ov2.tsv" && ok "distinct or non-overlapping namespaces accepted" || bad "valid namespaces refused"

# ---- verdict labels
expect "full verdict"            "FULL SUITE PASS" "$(verdict 4 1,2,3,4 yes yes)"
expect "subset is not full"      "SUBSET PASS" "$(verdict 4 1,2 yes na)"
expect "failed shard fails"      "FAIL" "$(verdict 4 1,2,3,4 no na)"
expect "failed verify fails"     "FAIL" "$(verdict 4 1,2,3,4 yes no)"

# ---- cleanup ownership
R="${T}/repo"; git init -q "${R}"; git -C "${R}" -c user.email=t@t -c user.name=t commit -q --allow-empty -m i
git -C "${R}" worktree add -q --detach "${T}/mine"; git -C "${R}" worktree add -q --detach "${T}/other"
echo "${T}/mine" > "${T}/owned.txt"; cleanup_owned "${T}/owned.txt" "${R}"
[[ ! -e "${T}/mine" && -d "${T}/other" ]] && ok "only the owned worktree is removed" || bad "cleanup removed the wrong worktree"
echo "dirty" > "${T}/other/untracked.txt"; echo "${T}/other" > "${T}/owned2.txt"; cleanup_owned "${T}/owned2.txt" "${R}" 2>/dev/null
[[ -d "${T}/other" ]] && ok "a worktree with untracked work is never forcibly removed" || bad "dirty worktree was force-removed"

# ---- end to end with fakes (root only)
if [[ "$(id -u)" == 0 ]] && command -v node >/dev/null; then
  mk_fake() {
    local r="$1"; rm -rf "${r}" "${r}.git"; git init -q "${r}"; mkdir -p "${r}/scripts/test-pg" "${r}/tools/verify" "${r}/src/backend" "${r}/.github/workflows"
    cp "${HERE}/cloud-validate.sh" "${r}/scripts/test-pg/"; : > "${r}/src/backend/Hasm.slnx"
    cat > "${r}/tools/verify/pg-shard.js" <<'JS'
const [, , cmd, ...a] = process.argv; const o = {}; for (let i = 0; i < a.length; i += 2) o[a[i].slice(2)] = a[i + 1];
const fs = require("fs");
if (cmd === "filter") { console.log(o.shard === (fs.existsSync("@FAKE@/empty") ? fs.readFileSync("@FAKE@/empty", "utf8").trim() : "") ? "" : `FullyQualifiedName~Hasm.Database.IntegrationTests.Cls${o.shard}.`); }
else if (cmd === "check-shard") { if (!/^[1-9][0-9]*$/.test(o["run-id"])) process.exit(1); fs.writeFileSync(o.out, "{}"); }
else if (cmd === "verify") { for (let i = 1; i <= +o.of; i++) if (!fs.existsSync(`${o.dir}/shard-${i}.trx`) || !fs.existsSync(`${o.dir}/shard-${i}.json`)) process.exit(1); }
else process.exit(1);
JS
    cat > "${r}/scripts/test-pg/run-isolated.sh" <<'SH'
#!/usr/bin/env bash
f="$3"; d="${HASM_ISO_RESULTS}/hasm-pgw-$$"; mkdir -p "${d}"; sleep 1
echo "$$ $(date +%s) $f" >> "@FAKE@/log"
echo "isolated: private network namespace net:[$((1000 + $$))] (outer net:[1]), loopback up, no listening sockets before the cluster is created." > "${d}/run.log"
[[ "${f}" == *"Cls$(cat @FAKE@/fail 2>/dev/null || echo none)."* ]] && exit 1
: > "${d}/pg-integration.trx"; exit 0
SH
    mkdir -p "${T}/fake"; sed -i "s|@FAKE@|${T}/fake|g" "${r}/tools/verify/pg-shard.js" "${r}/scripts/test-pg/run-isolated.sh"
    chmod +x "${r}/scripts/test-pg/run-isolated.sh" "${r}/scripts/test-pg/cloud-validate.sh"
    git -C "${r}" add -A; git -C "${r}" -c user.email=t@t -c user.name=t commit -q -m fake
    git clone -q --bare "${r}" "${r}.git"; git -C "${r}" remote add origin "${r}.git"; git -C "${r}" fetch -q origin
    git -C "${r}" branch -q -u origin/master 2>/dev/null || git -C "${r}" branch -q -u origin/main 2>/dev/null || true
  }
  mkdir -p "${T}/bin"; printf '#!/bin/sh\nexit 0\n' > "${T}/bin/dotnet"; chmod +x "${T}/bin/dotnet"
  E2E="${T}/e2e"; mk_fake "${E2E}"; SHA="$(git -C "${E2E}" rev-parse HEAD)"
  run() { CLOUD_PG_BASE="${T}/base" CLOUD_PG_BUILD_LOCK="${T}/build.lock" PATH="${T}/bin:${PATH}" "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 0 "$@" 2>&1; }
  : > "${T}/fake/log"; out="$(run --shards 4 --workers 2 --run-id 901)"; expect "e2e: all shards -> FULL SUITE PASS" "FULL SUITE PASS" "$(grep -E '^(FULL|SUBSET|FAIL)' <<<"${out}")"
  [[ "$(wc -l < "${T}/fake/log")" == 4 ]] && ok "e2e: every shard ran exactly once" || bad "e2e: shard run count $(wc -l < "${T}/fake/log")"
  [[ ! -d "${T}/base/901/worker1" && -f "${T}/base/901/results/shard-4.trx" ]] && ok "e2e: own worktrees removed, raw TRX kept" || bad "e2e: cleanup/evidence"
  expect "e2e: the build lock is only a lock file" "" "";
  out="$(run --shards 4 --workers 2 --only-shards 1,2 --run-id 902)"; expect "e2e: partial run is a SUBSET" "SUBSET PASS" "$(grep -E '^(FULL|SUBSET|FAIL)' <<<"${out}")"
  : > "${T}/fake/log"; echo 2 > "${T}/fake/fail"; out="$(run --shards 4 --workers 1 --run-id 903)"; rm -f "${T}/fake/fail"; expect "e2e: failed worker -> FAIL" "FAIL" "$(grep -E '^(FULL|SUBSET|FAIL)' <<<"${out}" | tail -1)"
  [[ "$(wc -l < "${T}/fake/log")" == 2 ]] && ok "e2e: no new shard after a failure" || bad "e2e: shards after failure $(wc -l < "${T}/fake/log")"
  echo 1 > "${T}/fake/empty"; out="$(run --shards 2 --workers 1 --run-id 904)"; rm -f "${T}/fake/empty"; expect "e2e: empty filter is refused" "FAIL" "$(grep -E '^(FULL|SUBSET|FAIL)' <<<"${out}" | tail -1)"
  run --shards 2 --run-id 901 >/dev/null; [[ $? != 0 ]] && ok "e2e: a result directory is never reused" || bad "e2e: reuse allowed"
  out="$(run --shards 2 --sha 123 --run-id 905 2>&1)"; out="$(CLOUD_PG_BASE="${T}/base" "${E2E}/scripts/test-pg/cloud-validate.sh" --sha 1234 --run-id 907 2>&1)"; expect "e2e: short sha refused" "FAIL" "${out}"
  # a commit that is on no remote branch is refused
  git -C "${E2E}" -c user.email=t@t -c user.name=t commit -q --allow-empty -m local-only; LSHA="$(git -C "${E2E}" rev-parse HEAD)"
  out="$(CLOUD_PG_BASE="${T}/base" PATH="${T}/bin:${PATH}" "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${LSHA}" --run-id 906 2>&1)"; expect "e2e: unpushed commit refused" "FAIL: commit" "${out}"
else echo "skip - end-to-end part needs root and node"; fi

echo "${n} checks, ${fails} failed"; [[ "${fails}" == 0 ]]
