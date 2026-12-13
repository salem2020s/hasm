#!/usr/bin/env bash
# Tests of scripts/test-pg/cloud-validate.sh. No PostgreSQL, no dotnet build: the harness, pg-shard.js, dotnet and node tools are replaced by fakes in a temporary git repository.
# Part 1 unit-tests the pure helpers and a REAL concurrent admission race; part 2 (root only) runs the real script end to end (trust bypasses, signals, dispatch gate, cleanup).
# Part 3 is the mutation check: the script is mutated (flock removed, dispatch re-check removed, FULL label without verify, trust check removed, ...) and the same scenarios MUST fail.
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="${HERE}/cloud-validate.sh"
T="$(mktemp -d)"
fails=0; n=0
ok() { n=$((n + 1)); echo "ok   - $1"; }
bad() { n=$((n + 1)); fails=$((fails + 1)); echo "FAIL - $1"; }
expect() { local name="$1" want="$2" got="$3"; if [[ "${got}" == "${want}"* ]]; then ok "${name}"; else bad "${name} (want '${want}', got '${got}')"; fi; }
check() { local name="$1"; shift; if "$@"; then ok "${name}"; else bad "${name}"; fi; }
refuse() { local name="$1"; shift; if "$@"; then bad "${name}"; else ok "${name}"; fi; }

export CLOUD_PG_TEST_MODE=1 CLOUD_PG_STATE_DIR="${T}/state" CLOUD_PG_PROC="${T}/proc" CLOUD_PG_INTERVAL=0.05 CLOUD_PG_POLL=1 CLOUD_PG_TERM_WAIT=20 CLOUD_PG_ALLOW_ANY_ORIGIN=1 CLOUD_PG_BASE="${T}/base"
mkdir -p "${CLOUD_PG_STATE_DIR}" "${CLOUD_PG_PROC}/pressure"; chmod 700 "${CLOUD_PG_STATE_DIR}"
set_proc() { echo 5 > "${T}/cpubusy"; printf 'MemAvailable: 12000000 kB\n' > "${CLOUD_PG_PROC}/meminfo"
  for k in cpu memory io; do printf 'some avg10=0.00 avg60=0.00 avg300=0.00 total=0\n' > "${CLOUD_PG_PROC}/pressure/${k}"; done; }
set_proc
# /proc/stat of the fake machine ADVANCES (frozen counters are refused on purpose): ${T}/cpubusy percent of every 20 ms tick is busy
( u=0; i=0; while :; do b="$(cat "${T}/cpubusy" 2>/dev/null || echo 5)"; u=$((u + b)); i=$((i + 100 - b)); echo "cpu ${u} 0 0 ${i} 0 0 0 0" > "${CLOUD_PG_PROC}/stat.tmp"; mv "${CLOUD_PG_PROC}/stat.tmp" "${CLOUD_PG_PROC}/stat"; sleep 0.02; done ) & GEN=$!
trap 'kill "${GEN}" 2>/dev/null; rm -rf "${T}"' EXIT
sleep 0.1
CLOUD_PG_SOURCE_ONLY=1 source "${SCRIPT}"
set +e +u

# =============================================================== part 1: units
expect "admits 2 on a quiet machine"            "ADMIT 2" "$(admission_decide 2 20 12000 30 0.1 0 0 0)"
expect "no new run from 65 percent on (sustained CPU must be below 65)" "WAIT cpu 70% at or above 65%" "$(admission_decide 2 70 12000 30 0.1 0 0 0)"
expect "refuses above 85 percent"               "WAIT cpu" "$(admission_decide 2 90 12000 30 0.1 0 0 0)"
expect "refuses on CPU pressure (PSI 65 >= 60)" "WAIT pressure" "$(admission_decide 2 20 12000 30 65 0 0 0)"
expect "CPU PSI 59 is not significant"        "ADMIT 2" "$(admission_decide 2 20 12000 30 59 0 0 0)"
expect "refuses on IO pressure (45 >= 40)"      "WAIT pressure" "$(admission_decide 1 20 12000 30 0 0 45 0)"
expect "IO PSI 39 is not significant"         "ADMIT 1" "$(admission_decide 1 20 12000 30 0 0 39 0)"
expect "refuses on memory pressure (25 >= 20)"  "WAIT pressure" "$(admission_decide 1 20 12000 30 0 25 0 0)"
expect "memory PSI 19 is not significant"     "ADMIT 1" "$(admission_decide 1 20 12000 30 0 19 0 0)"
expect "refuses below the memory minimum"       "WAIT MemAvailable" "$(admission_decide 1 20 3000 30 0 0 0 0)"
expect "refuses below 20 GiB disk"              "WAIT free disk" "$(admission_decide 1 20 12000 19 0 0 0 0)"
expect "capacity reserved by others limits"     "ADMIT 1" "$(admission_decide 2 20 12000 30 0 0 0 1)"
expect "owner probe: CPU 84 with PSI 49.9 is refused" "WAIT cpu 84% at or above" "$(admission_decide 2 84 12000 30 49.9 0 0 0)"
expect "CPU 40 with the run's own CPU PSI 30 still gets 2 workers" "ADMIT 2" "$(admission_decide 2 40 12000 30 30 0 0 0)"
expect "CPU 40 with CPU PSI 65 is refused"     "WAIT pressure" "$(admission_decide 2 40 12000 30 65 0 0 0)"
expect "owner probe: CPU 70 is refused (strict reading)" "WAIT cpu 70%" "$(admission_decide 2 70 12000 30 0 0 0 0)"
expect "owner probe: CPU 65 is refused"        "WAIT cpu 65%" "$(admission_decide 2 65 12000 30 0 0 0 0)"
expect "owner probe: CPU 40 admits 2 workers"   "ADMIT 2" "$(admission_decide 2 40 12000 30 0 0 0 0)"
expect "owner probe: CPU 90 is refused"         "WAIT cpu" "$(admission_decide 2 90 12000 30 0 0 0 0)"
expect "CPU 64 admits 2 workers (strictly below 65)" "ADMIT 2" "$(admission_decide 2 64 12000 30 0 0 0 0)"
expect "a second run at 70 percent is not admitted" "WAIT cpu 70% at or above 65%" "$(admission_decide 1 70 12000 30 0 0 0 1)"
sc_noscale() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(admission_decide 1 70 12000 30 0 0 0 1)" == WAIT* && "$(admission_decide 2 70 12000 30 0 0 0 0)" == WAIT* && "$(admission_decide 2 64 12000 30 0 0 0 0)" == "ADMIT 2" ]] ); }
check "no scale-out rule holds" sc_noscale "${SCRIPT}"
expect "full capacity reserved waits"           "WAIT worker capacity" "$(admission_decide 1 20 12000 30 0 0 0 2)"
expect "missing PSI data refuses (fail closed)" "WAIT pressure data unavailable" "$(admission_decide 1 20 12000 30 NA 0 0 0)"
expect "unparsable PSI data refuses"            "WAIT pressure data unavailable" "$(admission_decide 1 20 12000 30 0 abc 0 0)"
expect "missing memory data refuses"            "WAIT resource data unavailable" "$(admission_decide 1 20 "" 30 0 0 0 0)"
expect "garbage CPU data refuses"               "WAIT resource data unavailable" "$(admission_decide 1 999x 12000 30 0 0 0 0)"
rm -f "${CLOUD_PG_PROC}/pressure/memory"; expect "psi10 of a missing file is NA" "NA" "$(psi10 memory)"; set_proc
printf 'some avg10=oops\n' > "${CLOUD_PG_PROC}/pressure/io"; expect "psi10 of garbage is NA" "NA" "$(psi10 io)"; set_proc
expect "psi10 parses" "0.00" "$(psi10 cpu)"

# sustained CPU: the maximum over several intervals counts, one calm sample is not enough
seq_set() { printf '%s\n' "$@" > "${T}/seq.txt"; echo 0 > "${T}/seq.idx"; }   # state lives in files: cpu_jiffies runs in command substitutions
cpu_jiffies() { local i; i="$(cat "${T}/seq.idx")"; echo $((i + 1)) > "${T}/seq.idx"; sed -n "$((i + 1))p" "${T}/seq.txt"; }
seq_set "cpu 0 0 0 100 0 0 0 0" "cpu 5 0 0 195 0 0 0 0" "cpu 95 0 0 205 0 0 0 0" "cpu 100 0 0 300 0 0 0 0"; expect "one busy interval of three is seen (sustained, not one sample)" "90" "$(cpu_max_pct)"
seq_set "cpu 0 0 0 100 0 0 0 0" "cpu 5 0 0 195 0 0 0 0" "cpu 10 0 0 290 0 0 0 0" "cpu 15 0 0 385 0 0 0 0"; expect "calm intervals pass" "5" "$(cpu_max_pct)"
seq_set "cpu 0 0 0 100 0 0 0 0" "garbage" "cpu 10 0 0 290 0 0 0 0" "cpu 15 0 0 385 0 0 0 0"; expect "unparsable /proc/stat refuses (999)" "999" "$(cpu_max_pct)"
unset -f cpu_jiffies seq_set; CLOUD_PG_SOURCE_ONLY=1 source "${SCRIPT}"; set +e +u
expect "script samples at least 3 intervals of 2 s" "3" "$(grep -o '^CPU_SAMPLES=[0-9]*' "${SCRIPT}" | cut -d= -f2)"

# reservations: PID + start time, state directory
sleep 60 & P1=$!; sleep 60 & P2=$!
PPID_SELF=${P1}; g1="$(admit_try 2)"; expect "first agent is granted 2 workers" "2" "${g1}"
PPID_SELF=${P2}; g2="$(admit_try 2)"; rc=$?; [[ "${rc}" != 0 && -z "${g2}" ]] && ok "second agent cannot admit from the same observation" || bad "second agent was admitted (${g2})"
PPID_SELF=${P1}; admit_release; PPID_SELF=${P2}; g3="$(admit_try 2)"; expect "capacity is free after release" "2" "${g3}"
PPID_SELF=${P2}; admit_release
echo "999999 12345 2" > "${ADMIT_STATE}"; PPID_SELF=$$; g4="$(admit_try 2)"; expect "reservation of a dead PID is dropped" "2" "${g4}"; admit_release
echo "${P1} 1 2" > "${ADMIT_STATE}"; g5="$(admit_try 2)"; expect "a live PID with a different start time (PID reuse) holds no slot" "2" "${g5}"; admit_release
kill "${P1}" "${P2}" 2>/dev/null; wait "${P1}" "${P2}" 2>/dev/null
ln -s "${T}" "${T}/statelink"; ( STATE_DIR="${T}/statelink"; state_dir_init 2>/dev/null ) && bad "symlinked state directory accepted" || ok "symlinked state directory refused"
mkdir -m 755 "${T}/openstate"; ( STATE_DIR="${T}/openstate"; state_dir_init 2>/dev/null ) && bad "mode-755 state directory accepted" || ok "state directory with the wrong mode refused"
# --- L26: PID reuse (start time) and the check-then-act race of reap_dead_jobs; L28: the exit-3 message says NOT VERIFIED
sleep 30 & LP=$!; PIDSTART[${LP}]="$(proc_start "${LP}")"
check "L26b: a live job whose start time matches counts as alive" job_alive "${LP}"
PIDSTART[${LP}]=1; refuse "L26b: a live PID with a different start time (PID reuse) is not the job" job_alive "${LP}"
kill "${LP}" 2>/dev/null; wait "${LP}" 2>/dev/null; unset "PIDSTART[${LP}]"
sc_reaprace() {   # the .rc appears between the first .rc test and the aliveness test: it must not be overwritten
  local d="${T}/reaprace"; mkdir -p "${d}/status"; RUN_DIR="${d}"; PIDSLOT=([999999]="1:1"); ALL_OK=yes; echo 0 > "${d}/status/shard-1.rc"
  job_alive() { return 1; }; reap_dead_jobs; local r; r="$(cat "${d}/status/shard-1.rc")"
  unset -f job_alive; eval "$(sed -n '/^job_alive() {/,/^}/p' "${SCRIPT}")"; PIDSLOT=(); [[ "${r}" == 0 && "${ALL_OK}" == yes ]]
}
check "L26a: an existing rc 0 of a finished job is never overwritten by the dead-job reaper" sc_reaprace
sc_reaprace2() {   # simulated race: the job writes rc 0 while the aliveness test runs (uses the script file given as $1, so the mutation check can mutate it)
  local f="${1:-${SCRIPT}}" d="${T}/reaprace2" r; mkdir -p "${d}/status"; rm -f "${d}/status/"*
  r="$(RUN_DIR="${d}" ALL_OK=yes bash -c 'log() { :; }; eval "$(sed -n "/^reap_dead_jobs() {/,/^}/p" "$1")"; declare -A PIDSLOT=([999999]="1:1"); job_alive() { echo 0 > "${RUN_DIR}/status/shard-1.rc"; return 1; }; reap_dead_jobs; cat "${RUN_DIR}/status/shard-1.rc"; echo "${ALL_OK}"' _ "${f}")"
  [[ "${r}" == $'0\nyes' ]]
}
check "L26a: a result written during the aliveness test is kept (re-test after job_alive)" sc_reaprace2
check "L28: the admission refusal (exit 3) is printed as NOT VERIFIED, not FAIL" bash -c 'grep -q "^die_nv() { echo \"NOT VERIFIED: " "$1" && grep -q "die_nv \"not quiet" "$1" && ! grep -q "die \"not quiet" "$1"' _ "${SCRIPT}"
sc_dienv() { local o rc; o="$( (die_nv "x" 3) 2>&1 )"; rc=$?; [[ "${rc}" == 3 && "${o}" == "NOT VERIFIED: x" ]]; }
check "L28: die_nv prints NOT VERIFIED and exits with the given code" sc_dienv
( STATE_DIR="${T}/newstate"; state_dir_init && [[ "$(stat -c %a "${T}/newstate")" == 700 ]] ) && ok "state directory is created with mode 700" || bad "state directory creation"

# the REAL 8-way race: exactly MAX_WORKERS grants (the script under test may be a mutant)
sc_race() {   # $1 = script path; succeeds when exactly 2 of 8 concurrent single-worker requests were granted
  local s="$1" i d="${T}/race.${RANDOM}" granted=0
  mkdir -p "${d}"; rm -f "${CLOUD_PG_STATE_DIR}/admission.state"
  local rp=()
  for i in 1 2 3 4 5 6 7 8; do ( CLOUD_PG_SOURCE_ONLY=1 source "${s}"; set +e +u; PPID_SELF=${BASHPID}; admit_try 1 > "${d}/${i}" 2>/dev/null && sleep 6 ) & rp+=($!); done
  sleep 4; granted="$(grep -l '^1$' "${d}"/* 2>/dev/null | wc -l)"; wait "${rp[@]}" 2>/dev/null
  rm -f "${CLOUD_PG_STATE_DIR}/admission.state"; echo "granted=${granted}" > "${T}/race.result"
  [[ "${granted}" == 2 ]]
}
sc_race "${SCRIPT}" && ok "8 concurrent requests: exactly 2 grants ($(cat "${T}/race.result"))" || bad "8-way race ($(cat "${T}/race.result"))"

# frozen or backwards CPU counters fail closed
expect "frozen /proc/stat counters refuse (999)" "999" "$(cpu_pair_pct "cpu 5 0 0 95 0 0 0 0" "cpu 5 0 0 95 0 0 0 0")"
expect "backwards /proc/stat counters refuse (999)" "999" "$(cpu_pair_pct "cpu 50 0 0 95 0 0 0 0" "cpu 5 0 0 95 0 0 0 0")"
expect "a single counter going backwards while totals advance refuses (999)" "999" "$(cpu_pair_pct "cpu 10 0 50 40 0 0 0 0" "cpu 60 0 40 50 0 0 0 0")"
expect "a plausible interval still parses (20 percent)" "20" "$(cpu_pair_pct "cpu 0 0 0 0 0 0 0 0" "cpu 20 0 0 80 0 0 0 0")"
sc_backwards() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(cpu_pair_pct "cpu 10 0 50 40 0 0 0 0" "cpu 60 0 40 50 0 0 0 0")" == 999 ]] ); }
expect "an absurd counter (above 2^53) refuses (999)" "999" "$(cpu_pair_pct "cpu 0 0 0 0 0 0 0 0" "cpu 5 0 0 99999999999999999 0 0 0 0")"
sc_absurd() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(cpu_pair_pct "cpu 0 0 0 0 0 0 0 0" "cpu 5 0 0 99999999999999999 0 0 0 0")" == 999 ]] ); }
sc_frozen() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(cpu_pair_pct "cpu 5 0 0 95 0 0 0 0" "cpu 5 0 0 95 0 0 0 0")" == 999 ]] ); }

# memory rule, gate, commit-graph, TERM window
expect "memory: +1 GiB per reserved worker is required (refused)" "WAIT MemAvailable" "$(admission_decide 1 20 4500 30 0 0 0 1)"
expect "memory: +1 GiB per reserved worker is satisfied (admitted)" "ADMIT 1" "$(admission_decide 1 20 5200 30 0 0 0 1)"
sc_mem() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(admission_decide 1 20 4500 30 0 0 0 1)" == WAIT* && "$(gate_decide 20 4500 30 0 0 0 1 0)" == WAIT* ]] ); }
check "memory rule holds in admission and gate" sc_mem "${SCRIPT}"
expect "gate: quiet machine, nothing of this run running -> admit" "ADMIT 1" "$(gate_decide 20 12000 30 0 0 0 0 0)"
expect "gate: CPU 84 with a shard running degrades (owner probe)" "WAIT cpu 84% at or above" "$(gate_decide 84 12000 30 49.9 0 0 0 1)"
expect "gate: CPU 84, PSI 49.9, nothing of this run running: one shard is allowed" "ADMIT 1" "$(gate_decide 84 12000 30 49.9 0 0 0 0)"
expect "gate: the run's own CPU PSI 30 with CPU 40 dispatches the second shard" "ADMIT 1" "$(gate_decide 40 12000 30 30 0 0 0 1)"
expect "gate: CPU 40 with CPU PSI 65 waits" "WAIT pressure" "$(gate_decide 40 12000 30 65 0 0 0 1)"
expect "gate: io pressure refuses" "WAIT pressure" "$(gate_decide 20 12000 30 0 0 45 0 0)"
expect "gate: CPU above the stop threshold refuses" "WAIT cpu" "$(gate_decide 90 12000 30 0 0 0 0 0)"
expect "gate: missing PSI data refuses" "WAIT pressure data unavailable" "$(gate_decide 20 12000 30 NA 0 0 0 0)"
expect "gate: CPU 70 with another shard of this run running degrades to one worker" "WAIT cpu 70% at or above 65% while another shard" "$(gate_decide 70 12000 30 0 0 0 0 1)"
expect "gate: CPU 70 with nothing of this run running admits one shard" "ADMIT 1" "$(gate_decide 70 12000 30 0 0 0 0 0)"
sc_degrade() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(gate_decide 70 12000 30 0 0 0 0 1)" == WAIT* && "$(gate_decide 70 12000 30 0 0 0 0 0)" == ADMIT* ]] ); }
check "the degrade-to-one-worker rule holds" sc_degrade "${SCRIPT}"
sc_cg() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(gitq config --type=bool core.commitGraph)" == false && "$(gitq config core.hooksPath)" == /dev/null && "$(gitq config --type=bool core.fsmonitor)" == false ]] ); }
check "git runs with commit-graph, hooks and fsmonitor disabled" sc_cg "${SCRIPT}"
check "frozen CPU counters fail closed" sc_frozen "${SCRIPT}"
check "a backwards single counter fails closed" sc_backwards "${SCRIPT}"
check "an absurd counter fails closed" sc_absurd "${SCRIPT}"
mkdir -p "${T}/st"; : > "${T}/st/shard-1.starting"; ( sleep 1; : > "${T}/st/shard-1.hpid" ) & t0=$(date +%s); await_hpids "${T}/st" 5; t1=$(date +%s)
(( t1 - t0 >= 1 && t1 - t0 < 5 )) && ok "a TERM waits for a harness that is just starting (pid file appears)" || bad "await_hpids ($((t1 - t0)) s)"
rm -f "${T}/st/shard-1.hpid"; t0=$(date +%s); await_hpids "${T}/st" 2; t1=$(date +%s); (( t1 - t0 >= 2 && t1 - t0 <= 4 )) && ok "the wait for a starting harness is bounded" || bad "await_hpids bound ($((t1 - t0)) s)"
expect "label: LOCAL EVIDENCE qualifier on FULL" "FULL SUITE PASS (LOCAL EVIDENCE: harness, TRX and registry produced by the tested commit; hosted CI is authoritative)" "$(verdict 4 1,2,3,4 yes yes yes)"
expect "label: LOCAL EVIDENCE qualifier on SUBSET" "SUBSET PASS (LOCAL EVIDENCE:" "$(verdict 4 1,2 yes na yes)"

printf '1 1 2 a\n' > "${T}/tsv1"; refuse "evidence line count must equal the dispatched shards" evidence_complete "${T}/tsv1" 2; check "evidence line count equal accepted" evidence_complete "${T}/tsv1" 1

# M-G: the dispatcher's own count never misses a just-dispatched shard (250 trials; the job is a stub that does nothing for a moment)
sc_stress() {
  ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u
    declare -A PIDSLOT=() FREE=(); RUN_DIR="${T}/stress"; mkdir -p "${RUN_DIR}/status"; shard_job() { sleep 0.05; }
    local i c miss=0
    for i in $(seq 1 250); do
      rm -f "${RUN_DIR}"/status/*; PIDSLOT=(); dispatch_shard 1 1; c="$(own_running_count)"; [[ "${c}" == 1 ]] || miss=$((miss + 1)); wait "${!}" 2>/dev/null
    done
    [[ "${miss}" == 0 ]] )
}
check "250 dispatch trials: the own-shard count never misses a just-dispatched shard" sc_stress "${SCRIPT}"

# filters
refuse "empty filter refused" validate_filter ""
refuse "blank filter refused" validate_filter "   "
refuse "foreign filter refused" validate_filter "FullyQualifiedName~Other.Project.X."
check "registry-shaped filter accepted (format)" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.AccessMigrationTests."
refuse "compound filter with a foreign term refused" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A.|FullyQualifiedName~Other.B."
refuse "compound filter with a not-in-shard term refused" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A.|FullyQualifiedName~Hasm.Database.IntegrationTests.Z." 3 "A"
check "exact class list accepted" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A.|FullyQualifiedName~Hasm.Database.IntegrationTests.B." 3 $'A\nB'
refuse "a missing class refused" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A." 3 $'A\nB'
check "shard 1 requires SafetyGateTests" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A.|FullyQualifiedName~Hasm.Database.IntegrationTests.SafetyGateTests." 1 "A"
refuse "shard 1 without SafetyGateTests refused" validate_filter "FullyQualifiedName~Hasm.Database.IntegrationTests.A." 1 "A"
refuse "shell metacharacters refused" validate_filter 'FullyQualifiedName~Hasm.Database.IntegrationTests.A$(id).'

# TRX, namespaces, verdict
mkdir -p "${T}/trx/a" "${T}/trx/b" "${T}/trx/c"
refuse "missing TRX refused" find_trx "${T}/trx/a" 0
: > "${T}/trx/b/pg-integration.trx"; touch -d '2020-01-01' "${T}/trx/b/pg-integration.trx"
refuse "stale TRX refused" find_trx "${T}/trx/b" "$(date +%s)"
: > "${T}/trx/c/pg-integration.trx"; mkdir "${T}/trx/c/x"; : > "${T}/trx/c/x/pg-integration.trx"
refuse "two TRX files refused" find_trx "${T}/trx/c" 0
[[ "$(find_trx "${T}/trx/b" 0)" == "${T}/trx/b/pg-integration.trx" ]] && ok "fresh single TRX accepted" || bad "fresh TRX refused"
mklog() { printf 'isolated: private network namespace %s (outer net:[1]), loopback up, no listening sockets before the cluster is created.\n' "$2" > "$1"; }
mklog "${T}/ok.log" "net:[2]"; expect "private namespace accepted" "net:[2]" "$(isolation_ns "${T}/ok.log")"
mklog "${T}/host.log" "net:[1]"; refuse "namespace equal to host refused" isolation_ns "${T}/host.log"
echo "nothing" > "${T}/none.log"; refuse "missing namespace evidence refused" isolation_ns "${T}/none.log"
printf '1 100 200 net:[5]\n2 150 250 net:[5]\n' > "${T}/ov.tsv"; refuse "concurrent shards in one namespace refused" check_overlap_isolation "${T}/ov.tsv"
printf '2 100 200 net:[5]\n10 150 250 net:[5]\n' > "${T}/ov3.tsv"; refuse "shard 2 vs 10 compared numerically, not as strings" check_overlap_isolation "${T}/ov3.tsv"
printf '1 100 200 net:[5]\n2 150 250 net:[6]\n3 300 400 net:[5]\n' > "${T}/ov2.tsv"; check "distinct or non-overlapping namespaces accepted" check_overlap_isolation "${T}/ov2.tsv"
sc_verdict() { ( CLOUD_PG_SOURCE_ONLY=1 source "$1"; set +e +u; [[ "$(verdict 4 1,2,3,4 yes na)" != FULL* && "$(verdict 4 1,2,3,4 yes yes)" == FULL* ]] ); }   # FULL needs the aggregate verify
expect "full verdict"            "FULL SUITE PASS" "$(verdict 4 1,2,3,4 yes yes)"
expect "subset is not full"      "SUBSET PASS" "$(verdict 4 1,2 yes na)"
expect "failed shard fails"      "FAIL" "$(verdict 4 1,2,3,4 no na)"
expect "failed verify fails"     "FAIL: all shards ran but the aggregate verify" "$(verdict 4 1,2,3,4 yes no)"
check "FULL label requires verify" sc_verdict "${SCRIPT}"

# cleanup ownership
R="${T}/repo"; git init -q -b main "${R}"; git -C "${R}" -c user.email=t@t -c user.name=t commit -q --allow-empty -m i
git -C "${R}" worktree add -q --detach "${T}/mine"; git -C "${R}" worktree add -q --detach "${T}/other"
echo "${T}/mine" > "${T}/owned.txt"; cleanup_owned "${T}/owned.txt" "${R}"
[[ ! -e "${T}/mine" && -d "${T}/other" ]] && ok "only the owned worktree is removed" || bad "cleanup removed the wrong worktree"
echo "dirty" > "${T}/other/untracked.txt"; echo "${T}/other" > "${T}/owned2.txt"; cleanup_owned "${T}/owned2.txt" "${R}" 2>/dev/null
[[ -d "${T}/other" ]] && ok "a worktree with untracked work is never forcibly removed" || bad "dirty worktree was force-removed"

# repository state that changes what an object id means
check "a plain repository is accepted" refuse_unsafe_repo "${R}"
mkdir -p "${R}/.git/info"; echo x > "${R}/.git/info/grafts"; refuse "info/grafts refused" refuse_unsafe_repo "${R}" 2>/dev/null; rm "${R}/.git/info/grafts"
git -C "${R}" rev-parse HEAD > "${R}/.git/shallow"; check "a shallow file is accepted (it can only truncate history)" refuse_unsafe_repo "${R}"; rm "${R}/.git/shallow"
mkdir -p "${R}/.git/objects/info"; echo /tmp > "${R}/.git/objects/info/alternates"; refuse "alternates refused" refuse_unsafe_repo "${R}" 2>/dev/null; rm "${R}/.git/objects/info/alternates"
H="$(git -C "${R}" rev-parse HEAD)"; git -C "${R}" -c user.email=t@t -c user.name=t commit -q --allow-empty -m j; git -C "${R}" replace "${H}" HEAD
refuse "refs/replace refused" refuse_unsafe_repo "${R}" 2>/dev/null; git -C "${R}" replace -d "${H}" >/dev/null

# overrides are test-only; help text derives from the constants
out="$(env -i PATH="${PATH}" CLOUD_PG_BASE=/x "${SCRIPT}" --sha x 2>&1)"; expect "a test override without test mode is refused" "FAIL: CLOUD_PG_BASE is a test-only override" "${out}"
out="$("${SCRIPT}" --help)"; [[ "${out}" == *"default ${DEFAULT_WORKERS}, maximum ${MAX_WORKERS} workers"* && "${out}" == *"--trusted-ref"* ]] && ok "--help derives capacity from the constants and documents --trusted-ref" || bad "--help text"

# =============================================================== part 2: end to end with fakes (root only)
mk_fake() {
  local r="$1"; rm -rf "${r}" "${r}.git"; git init -q -b main "${r}"; mkdir -p "${r}/scripts/test-pg" "${r}/tools/verify" "${r}/src/backend" "${r}/.github/workflows" "${T}/fake"
  cp "${SCRIPT}" "${r}/scripts/test-pg/"; : > "${r}/src/backend/Hasm.slnx"; echo "EXPECTED = {}" > "${r}/.github/workflows/backend.yml"
  cat > "${r}/tools/verify/pg-shard.js" <<'JS'
const [, , cmd, ...a] = process.argv; const o = {}; for (let i = 0; i < a.length; i += 2) o[a[i].slice(2)] = a[i + 1];
const fs = require("fs"); const F = "@FAKE@"; fs.writeFileSync(F + "/node.env", Object.keys(process.env).map(k => k + "=" + process.env[k]).join("\n"));
const cls = o.shard === "1" ? [`Cls${o.shard}`, "SafetyGateTests"] : [`Cls${o.shard}`];
if (cmd === "filter") {
  if (fs.existsSync(F + "/slowfilter")) { fs.writeFileSync(F + "/filter-started", "1"); Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 3000); }
  if (fs.existsSync(F + "/empty") && fs.readFileSync(F + "/empty", "utf8").trim() === o.shard) { console.log(""); process.exit(0); }
  let f = cls.map(c => `FullyQualifiedName~Hasm.Database.IntegrationTests.${c}.`).join("|");
  if (fs.existsSync(F + "/compound")) f += "|FullyQualifiedName~Other.Foreign.";
  console.log(f);
} else if (cmd === "classes") { console.log(`Cls${o.shard}`); }
else if (cmd === "check-shard") {
  if (fs.existsSync(F + "/reject")) process.exit(1);
  if (!/^[1-9][0-9]*$/.test(o["run-id"]) || !fs.existsSync(o.registry)) process.exit(1); fs.writeFileSync(o.out, "{}"); }
else if (cmd === "verify") { for (let i = 1; i <= +o.of; i++) if (!fs.existsSync(`${o.dir}/shard-${i}.trx`) || !fs.existsSync(`${o.dir}/shard-${i}.json`)) process.exit(1); }
else process.exit(1);
JS
  cat > "${r}/scripts/test-pg/run-isolated.sh" <<'SH'
#!/usr/bin/env bash
wt="$1"; f="$3"; R=@FAKE@; env > "${R}/harness.env"; [[ -f "${R}/droptsv" ]] && rm -f "$(dirname "$(dirname "${HASM_ISO_RESULTS}")")/isolation.tsv"; d="${HASM_ISO_RESULTS}/hasm-pgw-$$"; mkdir -p "${d}"
echo "$$ $(date +%s.%N) $f" >> "${R}/log"
[[ -f "${wt}/EVIL" ]] && touch "${R}/evil-ran"
[[ -f "${R}/killjob" && "${f}" == *Cls1.* ]] && kill -9 "$PPID"
cleanup() { echo "cleanup-start wt=$([ -d "${wt}/scripts" ] && echo present || echo gone)" >> "${R}/order"; sleep 1; echo "cleanup-end wt=$([ -d "${wt}/scripts" ] && echo present || echo gone)" >> "${R}/order"; exit 143; }
trap cleanup TERM INT HUP
if [[ -f "${R}/ownpsi" ]]; then echo "some avg10=30.00 avg60=0 avg300=0 total=0" > @PROC@/pressure/cpu; fi
if [[ -f "${R}/gate" && "${f}" == *Cls1.* ]]; then echo "some avg10=80.00 avg60=0 avg300=0 total=0" > @PROC@/pressure/cpu; ( sleep 5; echo "some avg10=0.00 avg60=0 avg300=0 total=0" > @PROC@/pressure/cpu ) >/dev/null 2>&1 & fi
echo "isolated: private network namespace net:[$((1000 + $$))] (outer net:[1]), loopback up, no listening sockets before the cluster is created." > "${d}/run.log"
if [[ -f "${R}/slow" ]]; then sleep "$(cat "${R}/slow")" & wait $!; fi
sleep 1
[[ "${f}" == *"Cls$(cat "${R}/fail" 2>/dev/null || echo none)."* ]] && exit 1
: > "${d}/pg-integration.trx"; exit 0
SH
  sed -i "s|@FAKE@|${T}/fake|g; s|@PROC@|${CLOUD_PG_PROC}|g" "${r}/tools/verify/pg-shard.js" "${r}/scripts/test-pg/run-isolated.sh"
  chmod +x "${r}/scripts/test-pg/run-isolated.sh" "${r}/scripts/test-pg/cloud-validate.sh"
  git -C "${r}" add -A; git -C "${r}" -c user.email=t@t -c user.name=t commit -q -m fake
  git clone -q --bare "${r}" "${r}.git"; git -C "${r}" remote add origin "${r}.git"; git -C "${r}" fetch -q origin
}
E2E="${T}/e2e"
reset_fake() { rm -f "${T}"/fake/{killjob,dotnetcount,cpu70,ownpsi,droptsv,slowfilter,filter-started,empty,compound,gate,slow,fail,log,order,evil-ran,reject,pr-tools-ran,harness.env,node.env,dotnet.env}; set_proc; rm -f "${ADMIT_STATE}"; }
cw() { ( cd "${E2E}" && "${E2E}/scripts/test-pg/cloud-validate.sh" "$@" ); }
runw() { local id="$1"; shift; cw --sha "${SHA}" --admission-wait 0 --run-id "${id}" "$@" 2>&1; }
verdict_of() { grep -E '^(FULL|SUBSET|FAIL)' | tail -1; }
if [[ "$(id -u)" == 0 ]] && command -v node >/dev/null && command -v setsid >/dev/null; then
  mkdir -p "${T}/bin"; cat > "${T}/bin/dotnet" <<DN
#!/bin/sh
env > ${T}/fake/dotnet.env
n=\$(cat ${T}/fake/dotnetcount 2>/dev/null || echo 0); n=\$((n + 1)); echo \$n > ${T}/fake/dotnetcount
# last build of a run with the cpu70 flag: from now on the fake /proc/stat shows 70 percent utilisation (until the test resets it)
if [ -f ${T}/fake/cpu70 ] && [ "\$n" = "\$(cat ${T}/fake/cpu70)" ]; then echo 70 > ${T}/cpubusy; fi
exit 0
DN
chmod +x "${T}/bin/dotnet"; export PATH="${T}/bin:${PATH}"
  mk_fake "${E2E}"; SHA="$(git -C "${E2E}" rev-parse HEAD)"

  reset_fake; out="$(runw 901 --shards 4 --workers 2)"; expect "e2e: all shards -> FULL SUITE PASS" "FULL SUITE PASS" "$(verdict_of <<<"${out}")"
  [[ "$(wc -l < "${T}/fake/log")" == 4 ]] && ok "e2e: every shard ran exactly once" || bad "e2e: shard run count $(wc -l < "${T}/fake/log")"
  [[ ! -d "${T}/base/901/worker1" && ! -d "${T}/base/901/trusted" && -f "${T}/base/901/results/shard-4.trx" ]] && ok "e2e: own worktrees removed, raw TRX kept" || bad "e2e: cleanup/evidence"
  grep -q "tree $(git -C "${E2E}" rev-parse 'HEAD^{tree}')" <<<"${out}" && ok "e2e: the tested tree hash is printed" || bad "e2e: tree hash not printed"
  reset_fake; out="$(runw 902 --shards 4 --workers 2 --only-shards 1,2)"; expect "e2e: partial run is a SUBSET" "SUBSET PASS" "$(verdict_of <<<"${out}")"
  reset_fake; out="$(runw 903 --shards 4 --workers 2 --only-shards 4,3,2,1)"; expect "e2e: naming every shard is a full run with verify" "FULL SUITE PASS" "$(verdict_of <<<"${out}")"
  reset_fake; out="$(runw 904 --shards 4 --only-shards 1,1)"; expect "e2e: a duplicate shard is refused" "FAIL: --only-shards lists a shard twice" "$(verdict_of <<<"${out}")"
  reset_fake; echo 2 > "${T}/fake/fail"; out="$(runw 905 --shards 4 --workers 1)"; expect "e2e: failed worker -> FAIL" "FAIL" "$(verdict_of <<<"${out}")"
  [[ "$(wc -l < "${T}/fake/log")" == 2 ]] && ok "e2e: no new shard after a failure" || bad "e2e: shards after failure $(wc -l < "${T}/fake/log")"
  reset_fake; echo 1 > "${T}/fake/empty"; out="$(runw 906 --shards 2 --workers 1)"; expect "e2e: empty filter is refused" "FAIL" "$(verdict_of <<<"${out}")"
  reset_fake; touch "${T}/fake/compound"; out="$(runw 907 --shards 2 --workers 1)"; expect "e2e: compound filter is refused" "FAIL" "$(verdict_of <<<"${out}")"
  [[ ! -s "${T}/fake/log" ]] && ok "e2e: the harness never ran with a compound filter" || bad "e2e: harness ran with a bad filter"
  reset_fake; runw 901 --shards 2 >/dev/null; [[ $? != 0 ]] && ok "e2e: a result directory is never reused" || bad "e2e: reuse allowed"
  out="$(cw --sha 1234 --run-id 908 2>&1)"; expect "e2e: short sha refused" "FAIL: --sha must be the full 40-hex commit" "${out}"
  out="$(runw 909 --shards 2 --workers 3)"; expect "e2e: more than the approved maximum is refused" "FAIL: --workers 3 exceeds the approved maximum of 2" "$(verdict_of <<<"${out}")"
  out="$(CLOUD_PG_ALLOW_ANY_ORIGIN= runw 910 --shards 2)"; expect "e2e: a foreign origin is refused" "FAIL: origin is not the HASM repository" "$(verdict_of <<<"${out}")"

  # --- trust bypasses of the review (H1), each must be refused and must not execute the planted code
  git -C "${E2E}" checkout -q -b evilbranch; touch "${E2E}/EVIL"; git -C "${E2E}" add EVIL; git -C "${E2E}" -c user.email=t@t -c user.name=t commit -q -m evil; EVIL="$(git -C "${E2E}" rev-parse HEAD)"
  git -C "${E2E}" checkout -q main
  bypass_localref() { reset_fake; git -C "${E2E}" update-ref refs/remotes/origin/evil "${EVIL}"; local o; o="$(SHA="${EVIL}" runw 911 --shards 2 --workers 1)"; git -C "${E2E}" update-ref -d refs/remotes/origin/evil
    [[ "$(verdict_of <<<"${o}")" == FAIL* && ! -e "${T}/fake/evil-ran" ]]; }
  check "e2e: bypass 1, a forged refs/remotes ref is refused and nothing runs" bypass_localref
  bypass_replace() { reset_fake; git -C "${E2E}" replace "${SHA}" "${EVIL}"; local o; o="$(runw 912 --shards 2 --workers 1)"; git -C "${E2E}" replace -d "${SHA}" >/dev/null
    [[ "$(verdict_of <<<"${o}")" == FAIL* && ! -e "${T}/fake/evil-ran" ]]; }
  check "e2e: bypass 2, git replace is refused and nothing runs" bypass_replace
  bypass_graft() { reset_fake; echo "${SHA}" > "${E2E}/.git/info/grafts"; local o; o="$(runw 913 --shards 2 --workers 1)"; rm -f "${E2E}/.git/info/grafts"; [[ "$(verdict_of <<<"${o}")" == FAIL* ]]; }
  check "e2e: a graft file is refused" bypass_graft
  trusted_ref_flow() {   # an unreviewed branch head is refused; accepted only with the lead's --trusted-ref
    reset_fake; git -C "${E2E}" push -q origin "${EVIL}:refs/heads/pr-head"; local o1 o2
    o1="$(SHA="${EVIL}" runw 914 --shards 2 --workers 1)"; [[ "$(verdict_of <<<"${o1}")" == FAIL* ]] || return 1
    o2="$(SHA="${EVIL}" runw 915 --shards 2 --workers 1 --trusted-ref pr-head)"
    [[ "$(verdict_of <<<"${o2}")" == "FULL SUITE PASS (LOCAL EVIDENCE: harness, TRX and registry produced by the tested commit; hosted CI is authoritative)" ]] && grep -q "NOTICE: --trusted-ref is lead-only by instruction" <<<"${o2}"; }
  check "e2e: a PR head runs only with the lead's --trusted-ref" trusted_ref_flow
  stale_main() { reset_fake; git -C "${E2E}" update-ref refs/remotes/origin/main "${EVIL}"; local o; o="$(SHA="${EVIL}" runw 916 --shards 2 --workers 1)"; git -C "${E2E}" update-ref -d refs/remotes/origin/main; [[ "$(verdict_of <<<"${o}")" == FAIL* ]]; }
  check "e2e: a locally forged origin/main is ignored (fresh fetch)" stale_main

  # --- own load: two real workers raise CPU PSI to ~30; that must not hold back the second shard
  sc_ownload() {
    reset_fake; touch "${T}/fake/ownpsi"; echo "some avg10=30.00 avg60=0 avg300=0 total=0" > "${CLOUD_PG_PROC}/pressure/cpu"; local o t1 t2
    o="$(runw 937 --shards 2 --workers 2)"; [[ "$(verdict_of <<<"${o}")" == "FULL SUITE PASS"* ]] || return 1
    t1="$(sed -n 1p "${T}/fake/log" | awk '{print $2}')"; t2="$(sed -n 2p "${T}/fake/log" | awk '{print $2}')"
    [[ -n "${t2}" ]] && awk -v a="${t1}" -v b="${t2}" 'BEGIN{exit !(b - a < 2.0)}'
  }
  check "e2e: the run's own CPU PSI (30) does not delay the second shard on two workers" sc_ownload
  # --- M-G: at 70 percent CPU the second slot must not start while the first shard is still running (also while it is only preparing)
  sc_degrade_e2e() {
    reset_fake; echo 2 > "${T}/fake/cpu70"; local o t1 t2
    o="$(CLOUD_PG_FORK_DELAY=2 runw 938 --shards 2 --workers 2 --admission-wait 90)"; rm -f "${T}/fake/cpu70"; echo 5 > "${T}/cpubusy"   # the fork delay makes the old child-side marker lose the race every time
    [[ "$(verdict_of <<<"${o}")" == "FULL SUITE PASS"* ]] || return 1
    t1="$(sed -n 1p "${T}/fake/log" | awk '{print $2}')"; t2="$(sed -n 2p "${T}/fake/log" | awk '{print $2}')"
    [[ -n "${t2}" ]] && awk -v a="${t1}" -v b="${t2}" 'BEGIN{exit !(b - a >= 1.0)}'     # the second harness starts only after the first one finished (>= its 1 s run)
  }
  check "e2e: at 70 percent CPU the second shard waits for the first, also while the first is only just forked (deterministic)" sc_degrade_e2e
  # --- L22: a shard job that dies without a result (SIGKILL) must neither hang the gate nor let further shards in
  sc_deadjob() {
    reset_fake; echo 2 > "${T}/fake/cpu70"; touch "${T}/fake/killjob"; local o rc
    o="$(cd "${E2E}" && timeout 90 "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 60 --run-id 942 --shards 3 --workers 2 2>&1 < /dev/null)"; rc=$?
    rm -f "${T}/fake/cpu70" "${T}/fake/killjob"; echo 5 > "${T}/cpubusy"
    [[ "${rc}" == 1 ]] && grep -q "^FAIL" <<<"${o}" && ! grep -q "PASS" <<<"${o}" && [[ "$(wc -l < "${T}/fake/log")" == 1 ]] || { echo "deadjob debug: rc=${rc} log=$(wc -l < "${T}/fake/log")" >&2; grep -a -v '^hint' <<<"${o}" | tail -8 >&2; return 1; }   # FAIL, no hang (timeout would give 124), only shard 1 ever started
  }
  check "e2e: a job that died without a result ends the run with FAIL and admits no further shard (no hang)" sc_deadjob
  # --- L18: long own shards while the machine is busy never turn into a failure: waiting for them is free, the run goes on afterwards
  sc_ownwait() {
    reset_fake; echo 2 > "${T}/fake/cpu70"; echo 3 > "${T}/fake/slow"; local o
    o="$(runw 941 --shards 2 --workers 2 --admission-wait 1)"; rm -f "${T}/fake/cpu70"; echo 5 > "${T}/cpubusy"
    [[ "$(verdict_of <<<"${o}")" == "FULL SUITE PASS"* ]]
  }
  check "e2e: waiting for a long own shard does not count against --admission-wait" sc_ownwait
  # --- L14: a TERM in the window between the harness start and its pid record still reaches the harness
  sc_hpidwindow() {
    reset_fake; echo 8 > "${T}/fake/slow"; local pid i
    ( cd "${E2E}"; CLOUD_PG_HPID_DELAY=2 exec "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 0 --run-id 939 --shards 2 --workers 1 > "${T}/win.out" 2>&1 ) & pid=$!
    for i in $(seq 1 100); do [[ -s "${T}/fake/log" ]] && break; sleep 0.1; done
    [[ -s "${T}/fake/log" ]] || return 1
    kill -TERM "${pid}"; wait "${pid}"
    grep -q 'cleanup-start' "${T}/fake/order" 2>/dev/null      # the harness received the forwarded TERM although its pid record did not exist yet
  }
  check "e2e: TERM before the harness pid record exists still reaches the harness" sc_hpidwindow
  # --- L11: a shard whose evidence line is missing can never yield a pass
  sc_evidence() { reset_fake; touch "${T}/fake/droptsv"; local o; o="$(runw 935 --shards 2 --workers 1)"; [[ "$(verdict_of <<<"${o}")" == FAIL* ]]; }
  check "e2e: missing isolation evidence of a shard fails the run" sc_evidence
  # --- L10: a TERM that arrives while a shard job is still preparing (before its harness) never lets the harness start
  sc_termrace() {
    reset_fake; touch "${T}/fake/slowfilter"; local pid i
    ( cd "${E2E}"; exec "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 0 --run-id 936 --shards 2 --workers 1 > "${T}/race.out" 2>&1 ) & pid=$!
    for i in $(seq 1 100); do [[ -e "${T}/fake/filter-started" ]] && break; sleep 0.1; done
    [[ -e "${T}/fake/filter-started" ]] || return 1
    kill -TERM "${pid}"; wait "${pid}"; rm -f "${T}/fake/slowfilter" "${T}/fake/filter-started"
    [[ ! -s "${T}/fake/log" ]] && [[ ! -d "${T}/base/936/worker1" ]]
  }
  check "e2e: TERM during shard preparation: the harness never starts, nothing is left" sc_termrace

  # --- M-A: the grading tools always come from origin/main, also for --trusted-ref runs; the PR's own pg-shard.js must never run
  git -C "${E2E}" checkout -q -b prtools main; sed -i '/reject/d' "${E2E}/tools/verify/pg-shard.js"; sed -i "1i require('fs').writeFileSync('${T}/fake/pr-tools-ran', '1');" "${E2E}/tools/verify/pg-shard.js"
  git -C "${E2E}" add -A; git -C "${E2E}" -c user.email=t@t -c user.name=t commit -q -m "PR: pg-shard.js that always passes"; PRSHA="$(git -C "${E2E}" rev-parse HEAD)"; git -C "${E2E}" push -q origin "${PRSHA}:refs/heads/prtools"; git -C "${E2E}" checkout -q main
  sc_tools() {
    reset_fake; touch "${T}/fake/reject"; local o1 o2
    o1="$(SHA="${PRSHA}" runw 930 --shards 2 --workers 1 --trusted-ref prtools)"
    [[ "$(verdict_of <<<"${o1}")" == FAIL* && ! -e "${T}/fake/pr-tools-ran" ]] || return 1       # the trusted (main) tools reject; the PR's always-pass tools never ran
    rm -f "${T}/fake/reject"; o2="$(SHA="${PRSHA}" runw 931 --shards 2 --workers 1 --trusted-ref prtools)"
    [[ "$(verdict_of <<<"${o2}")" == "FULL SUITE PASS (LOCAL EVIDENCE:"* && ! -e "${T}/fake/pr-tools-ran" ]]   # control: without the rejection the same PR passes, still graded by main's tools
  }
  check "e2e: a PR that modifies pg-shard.js is graded by origin/main's tools, never its own; label says LOCAL EVIDENCE" sc_tools
  reset_fake; out="$(SHA="${PRSHA}" runw 932 --shards 4 --workers 1 --trusted-ref prtools --only-shards 1)"; expect "e2e: a --trusted-ref SUBSET carries the LOCAL EVIDENCE qualifier" "SUBSET PASS (LOCAL EVIDENCE:" "$(verdict_of <<<"${out}")"

  # --- M-C: the environments of build, harness and trusted tools are whitelists (no token reaches them)
  sc_env() {
    reset_fake; local o f bad=0
    o="$(SECRET_TOKEN=leak GH_TOKEN=leak GITHUB_TOKEN=leak runw 933 --shards 2 --workers 1)"; [[ "$(verdict_of <<<"${o}")" == "FULL SUITE PASS"* ]] || return 1
    for f in dotnet.env harness.env node.env; do [[ -s "${T}/fake/${f}" ]] || return 1; grep -q -E 'leak|SECRET_TOKEN|GH_TOKEN|GITHUB_TOKEN' "${T}/fake/${f}" && return 1; done
    cut -d= -f1 "${T}/fake/harness.env" | grep -v -E '^(HOME|USER|LOGNAME|PATH|HASM_PG_BIN|HASM_ISO_WORKERS|HASM_REQUIRE_PG_TESTS|HASM_REQUIRE_PG_ROLE_TESTS|HASM_ISO_RESULTS|PWD|SHLVL|_|OLDPWD)$' | grep -q . && return 1
    cut -d= -f1 "${T}/fake/node.env" | grep -v -E '^(HOME|USER|LOGNAME|PATH|HASM_PG_BIN|HASM_ISO_WORKERS|HASM_REQUIRE_PG_TESTS|HASM_REQUIRE_PG_ROLE_TESTS|PWD|SHLVL|_|OLDPWD)$' | grep -q . && return 1
    cut -d= -f1 "${T}/fake/dotnet.env" | grep -v -E '^(HOME|PATH|DOTNET_[A-Z_]+|NUGET_PACKAGES|HTTP_PROXY|HTTPS_PROXY|NO_PROXY|http_proxy|https_proxy|no_proxy|SSL_CERT_FILE|PWD|SHLVL|_|OLDPWD)$' | grep -q . && return 1
    return 0
  }
  check "e2e: build, harness and tools run under env -i whitelists (planted tokens never arrive)" sc_env

  # --- L4: a gate timeout reports itself accurately
  sc_gatemsg() { reset_fake; touch "${T}/fake/gate"; local o rc; o="$(runw 934 --shards 2 --workers 1 --admission-wait 2)"; rc=$?; sleep 4; [[ "${rc}" == 4 ]] && grep -q "NOT VERIFIED: the dispatch gate stayed closed" <<<"${o}" && grep -q "NOT RUN" <<<"${o}" && ! grep -q -E "^FAIL|at least one shard failed|PASS" <<<"${o}"; }
  check "e2e: a dispatch-gate timeout is NOT VERIFIED (exit 4, remaining shards NOT RUN), never FAIL or PASS" sc_gatemsg

  # --- M3: SIGTERM is forwarded, the wrapper waits for the harness cleanup, then releases and removes
  sc_sigterm() {
    reset_fake; echo 30 > "${T}/fake/slow"; local pid i
    ( cd "${E2E}"; exec "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 0 --run-id 920 --shards 2 --workers 1 > "${T}/sig.out" 2>&1 ) & pid=$!
    for i in $(seq 1 100); do [[ -s "${T}/fake/log" ]] && break; sleep 0.2; done
    [[ -s "${T}/fake/log" ]] || return 1
    kill -TERM "${pid}"; wait "${pid}"
    grep -q 'cleanup-start wt=present' "${T}/fake/order" && grep -q 'cleanup-end wt=present' "${T}/fake/order" || return 1     # the harness finished its own cleanup while the worktree still existed
    [[ ! -d "${T}/base/920/worker1" && ! -d "${T}/base/920/trusted" ]] || return 1                                                  # only then was the worktree removed
    ! grep -q "^${pid} " "${ADMIT_STATE}" 2>/dev/null                                                                              # and the reservation released
  }
  check "e2e: SIGTERM forwarded; harness cleans up first, then worktree and reservation are released" sc_sigterm

  # --- L5: recovery after SIGKILL of the wrapper
  sc_recover() {
    reset_fake; echo 30 > "${T}/fake/slow"; local pid hp i
    ( cd "${E2E}"; exec "${E2E}/scripts/test-pg/cloud-validate.sh" --sha "${SHA}" --admission-wait 0 --run-id 921 --shards 2 --workers 1 > "${T}/rec.out" 2>&1 ) & pid=$!
    for i in $(seq 1 100); do [[ -s "${T}/fake/log" ]] && break; sleep 0.2; done
    kill -9 "${pid}"; wait "${pid}" 2>/dev/null; sleep 0.5
    cw --cleanup-run 921 > "${T}/rec1.out" 2>&1; grep -q "harness of this run is still alive" "${T}/rec1.out" || { cat "${T}/rec1.out" >&2; return 1; }; [[ -d "${T}/base/921/worker1" ]] || return 1   # never touches a live harness
    read -r hp _ < "${T}/base/921/status/shard-1.hpid"; kill -TERM "${hp}"; for i in $(seq 1 50); do kill -0 "${hp}" 2>/dev/null || break; sleep 0.2; done
    cw --cleanup-run 921 > "${T}/rec2.out" 2>&1; grep -q "own worktrees removed" "${T}/rec2.out" || { cat "${T}/rec2.out" >&2; return 1; }; [[ ! -d "${T}/base/921/worker1" ]]
  }
  check "e2e: --cleanup-run refuses while a harness is alive and cleans only the run's own worktrees afterwards" sc_recover

  sc_buildpid() {
    mkdir -p "${T}/base/940/status"; sleep 30 & local bp=$!; echo "999999 1" > "${T}/base/940/runner"; echo "${bp} $(pid_start "${bp}")" > "${T}/base/940/build.pid"; : > "${T}/base/940/owned-worktrees.txt"
    local o; o="$(cw --cleanup-run 940 2>&1)"; kill "${bp}" 2>/dev/null; wait "${bp}" 2>/dev/null
    grep -q "a build of this run is still alive" <<<"${o}"
  }
  check "e2e: --cleanup-run refuses while a build of that run is alive" sc_buildpid

  # --- M4/M5: the dispatch-time gate re-observes pressure before each later shard
  sc_gate() {
    reset_fake; touch "${T}/fake/gate"; runw 922 --shards 2 --workers 1 --admission-wait 60 >/dev/null
    local t1 t2; t1="$(sed -n 1p "${T}/fake/log" | awk '{print $2}')"; t2="$(sed -n 2p "${T}/fake/log" | awk '{print $2}')"
    [[ -n "${t2}" ]] && awk -v a="${t1}" -v b="${t2}" 'BEGIN{exit !(b - a >= 4.0)}'     # shard 2 only after the pressure raised by shard 1 had cleared (>= 4 s)
  }
  check "e2e: dispatch is delayed while pressure is high (re-admission before every shard)" sc_gate

  # =============================================================== part 3: mutation checks (each mutant must be caught)
  caught() { local name="$1" sed_expr="$2" fn="$3"
    cp "${SCRIPT}" "${T}/mut.sh"; sed -i "${sed_expr}" "${T}/mut.sh"
    if cmp -s "${SCRIPT}" "${T}/mut.sh"; then bad "mutation '${name}' did not apply"; return; fi
    rm -rf "${T}/base"; git -C "${E2E}" worktree prune   # fresh run directories: a mutant must fail for its own reason, never because a run id exists (test repo only)
    cp "${E2E}/scripts/test-pg/cloud-validate.sh" "${T}/orig.sh"; cp "${T}/mut.sh" "${E2E}/scripts/test-pg/cloud-validate.sh"; chmod +x "${E2E}/scripts/test-pg/cloud-validate.sh"
    if "${fn}" "${T}/mut.sh" >/dev/null 2>&1; then bad "mutant '${name}' SURVIVED"; else ok "mutant '${name}' is caught"; fi
    cp "${T}/orig.sh" "${E2E}/scripts/test-pg/cloud-validate.sh"; chmod +x "${E2E}/scripts/test-pg/cloud-validate.sh"; }
  caught "flock removed from admission" 's/flock -x 7/true/' sc_race
  caught "dispatch re-admission removed" 's/dispatch_gate \&\& gate_rc=0 || gate_rc=$?/gate_rc=0/' sc_gate
  caught "FULL label without verify" 's/"${n}" == "${total}" \&\& "${ver}" == yes/"${n}" == "${total}"/' sc_verdict
  caught "trust check removed" 's/if sha_trusted_by "${REPO}" "${SHA}" refs\/hasm-cloud\/trusted\/main; then/if true; then/' bypass_localref
  caught "replace-object refusal removed" 's/\[\[ -z "$(gitq -C "${repo}" for-each-ref refs\/replace)" \]\] ||.*$/true/' bypass_replace
  caught "env -i removed from the build" 's/setsid flock "${BUILD_LOCK}" env -i /setsid flock "${BUILD_LOCK}" env /' sc_env
  caught "env -i removed from the harness invocation" 's/setsid env -i HOME=\/root/setsid env HOME=\/root/' sc_env
  caught "pg-shard.js run from the tested worktree" 's|shard_tool() { ( cd "${TRUSTED}"|shard_tool() { ( cd "${RUN_DIR}/worker1"|' sc_tools
  caught "tools taken from the trusted ref's tip" "s|'refs/hasm-cloud/trusted/main^{commit}'|'refs/hasm-cloud/trusted/ref^{commit}'|" sc_tools
  caught "memory +1 GiB per reserved worker removed" 's/MEM_MIN_MB + 1024 \* resv/MEM_MIN_MB/' sc_mem
  caught "commit-graph left enabled" 's/ -c core.commitGraph=false//' sc_cg
  caught "isolation evidence count check removed" 's/evidence_complete "${RUN_DIR}\/isolation.tsv" "${#DISPATCHED\[@\]}" || ALL_OK=no/true/' sc_evidence
  caught "stop flag before the harness start removed" 's/\[\[ ! -e "${RUN_DIR}\/stop" \]\] ||/true ||/' sc_termrace
  caught "65 percent admission rule removed" 's/(( cpu < CPU_ADMIT_PCT )) || {/true || {/' sc_noscale
  caught "degrade-to-one-worker rule removed" 's/(( own == 0 || cpu < CPU_ADMIT_PCT )) ||/true ||/' sc_degrade
  caught "strict CPU PSI threshold of 10 (own load blocks the second shard)" 's/PSI_CPU_MAX=60/PSI_CPU_MAX=10/' sc_ownload
  caught "own-running count wired to 0 at the gate" 's/gate_try() { admit_peek "$(own_running_count)"; }/gate_try() { admit_peek 0; }/' sc_degrade_e2e
  caught "await of the harness pid records removed" 's/^  await_hpids "${RUN_DIR}\/status" 5$/  true/' sc_hpidwindow
  caught "frozen CPU counters admit" 's/echo 999; return; }                    # counters frozen/echo 0; return; }                    # counters frozen/' sc_frozen
  caught "git hooks left enabled" 's/ -c core.hooksPath=\/dev\/null//' sc_cg
  caught "dispatch count misses a just-forked shard (in-memory table removed)" 's/^  for p in "${!PIDSLOT\[@\]}"; do e="${PIDSLOT\[$p\]}"; \[\[ -e "${RUN_DIR}\/status\/shard-${e##\*:}.rc" \]\] ||.*$/  :/' sc_degrade_e2e
  caught "dispatch count misses a just-forked shard (stress)" 's/^  for p in "${!PIDSLOT\[@\]}"; do e="${PIDSLOT\[$p\]}"; \[\[ -e "${RUN_DIR}\/status\/shard-${e##\*:}.rc" \]\] ||.*$/  :/' sc_stress
  caught "own-shard wait counted against the admission wait" 's/if (( $(own_running_count) == 0 )); then (( waited/if true; then (( waited/' sc_ownwait
  caught "single backwards CPU counter ignored" 's/for i in 1 2 3 4 6 7 8; do (( b\[i\] >= a\[i\] )) || { echo 999; return; }; done/:/' sc_backwards
  caught "dead jobs not reaped at the gate" 's/^    reap_dead_jobs; \[\[ "${ALL_OK}" == yes \]\] || return 2.*$/    :/' sc_deadjob
  caught "L26a re-test of rc after job_alive removed" 's/ \&\& \[\[ ! -e "${RUN_DIR}\/status\/shard-${n}.rc" \]\]; then echo 1/; then echo 1/' sc_reaprace2
  caught "absurd CPU counters admitted" 's/(( ${#x} <= 16 \&\& x <= 9007199254740992 )) || { echo 999; return; }/:/' sc_absurd
  caught "SIGTERM forwarding removed" 's/kill -TERM -- "-${hp}" 2>\/dev\/null || true; fi/true; fi/' sc_sigterm
else echo "skip - end-to-end and mutation parts need root, node and setsid"; fi

echo "${n} checks, ${fails} failed"; [[ "${fails}" == 0 ]]
