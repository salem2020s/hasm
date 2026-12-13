#!/usr/bin/env bash
# Consistency of the Cloud PostgreSQL execution policy: every mandatory reference points to docs/CLOUD-PG-VALIDATION.md, the documented flags exist in cloud-validate.sh, the documented
# worker capacity equals the script's constants and no document makes a third worker a default. Read-only; run from any checkout: scripts/test-pg/check-policy-consistency.sh
set -uo pipefail
R="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"; cd "${R}"
S=scripts/test-pg/cloud-validate.sh; D=docs/CLOUD-PG-VALIDATION.md; fails=0
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }; ok() { echo "ok:   $1"; }
for f in CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md docs/SESSION-ROTATION.md docs/RESTART-HANDOFF.md docs/LOCAL-CI-PARITY.md .claude/agents/hasm-implementer.md .claude/agents/hasm-reviewer.md .claude/skills/hasm-session-resume/SKILL.md .claude/skills/hasm-next-task/SKILL.md; do
  grep -q 'docs/CLOUD-PG-VALIDATION.md' "${f}" && ok "${f} points to ${D}" || bad "${f} does not point to ${D}"; done
LINE='PostgreSQL validation on the Cloud VM: only via scripts/test-pg/cloud-validate.sh per docs/CLOUD-PG-VALIDATION.md; never run run-isolated.sh/dotnet test against PostgreSQL directly there; never bypass admission/limits.'
for f in CLAUDE.md .claude/agents/hasm-implementer.md .claude/agents/hasm-reviewer.md .claude/skills/hasm-session-resume/SKILL.md .claude/skills/hasm-next-task/SKILL.md; do
  grep -qF "${LINE}" "${f}" && ok "${f} carries the inheritance line" || bad "${f} lacks the full inheritance line (with the 'on the Cloud VM' qualifier)"; done
grep -q 'on the Cloud VM only `scripts/test-pg/cloud-validate.sh`' docs/SESSION-ROTATION.md && ok "SESSION-ROTATION step 4a carries the Cloud VM qualifier" || bad "SESSION-ROTATION step 4a lacks the Cloud VM qualifier"
for flag in --sha --shards --workers --only-shards --run-id --attempt --admission-wait --keep-worktrees; do
  grep -q -- "${flag})" "${S}" && ok "flag ${flag} exists in ${S}" || bad "flag ${flag} not in ${S}"; done
for flag in $(grep -o -- '--[a-z][a-z-]*' "${D}" CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md | sed 's/.*://' | sort -u | grep -E '^--(sha|shards|workers|only-shards|run-id|attempt|admission-wait|keep-worktrees|build|filter|recover|force)$'); do
  case "${flag}" in --build|--filter|--recover|--force) continue ;; esac; grep -q -- "${flag})" "${S}" || bad "documented flag ${flag} unknown to the script"; done
mw="$(sed -n 's/^MAX_WORKERS=\([0-9]*\).*/\1/p' "${S}")"; H="$("${S}" --help 2>&1)"; dw="$(sed -n 's/.*default \([0-9]*\), maximum.*/\1/p' <<<"${H}" | head -1)"
cpu_a="$(sed -n 's/.*CPU_ADMIT_PCT=\([0-9]*\).*/\1/p' "${S}")"; cpu_s="$(sed -n 's/.*CPU_STOP_PCT=\([0-9]*\).*/\1/p' "${S}")"
[[ -n "${mw}" && "${dw}" == "${mw}" ]] && ok "script defaults: default ${dw}, maximum ${mw}" || bad "script default and maximum differ (${dw}/${mw})"
grep -q "default ${dw} workers, started only when sustained CPU is strictly below ${cpu_a} percent" "${D}" && grep -q "above ${cpu_s} percent" "${D}" && ok "doc capacity numbers equal the script (${cpu_a}/${cpu_s}, default ${dw})" || bad "doc capacity numbers differ from the script"
grep -q -- '--trusted-ref' <<<"${H}" && grep -q 'LEAD ONLY' <<<"${H}" && ok "--help marks --trusted-ref as lead only" || bad "--help lacks the lead-only --trusted-ref"
grep -q 'ONE trust domain' "${D}" && grep -q 'ONE trust domain' CLAUDE.md && ok "trust model stated honestly in the document and CLAUDE.md" || bad "trust model statement missing"
if grep -n -i -E 'security boundary' "${D}" CLAUDE.md | grep -v -i -E 'not a security boundary|no security boundary|neither' >/dev/null; then bad "a document presents the SHA check as a security boundary"; else ok "no document claims a security boundary for the SHA check"; fi
for f in CLAUDE.md "${D}" docs/CLAUDE-OPERATIONS-REFERENCE.md; do
  if grep -n -i -E 'third worker is (the |a )?default|default[^.]{0,20}(3|three) workers' "${f}" | grep -v -i 'never' >/dev/null; then bad "${f} makes a third worker a default"; else ok "${f}: no third-worker default"; fi; done
grep -q 'LOCAL EVIDENCE' "${D}" && grep -q 'LOCAL EVIDENCE' CLAUDE.md && grep -q 'LOCAL EVIDENCE' "${S}" && ok "LOCAL EVIDENCE label documented and implemented" || bad "LOCAL EVIDENCE label missing"
grep -q "lead's own integration commit" CLAUDE.md && grep -q "lead's own integration commit" "${D}" && grep -q "lead's own integration commit" <<<"${H}" && ok "--trusted-ref has the same scope text in CLAUDE.md, the document and --help" || bad "--trusted-ref scope text differs"
grep -q 'cloud-validate.sh' scripts/ops/local-ci.sh && grep -q 'DELEGATES' docs/LOCAL-CI-PARITY.md && grep -q 'Cloud VM note' docs/DEVELOPMENT.md && grep -q 'scripts/ops/local-ci.sh' CLAUDE.md && ok "local-ci.sh delegation is documented consistently (CLAUDE.md, DEVELOPMENT.md, LOCAL-CI-PARITY.md)" || bad "local-ci.sh delegation documentation incomplete"
if grep -n -i -E 'accident|evidence forgery|cannot grade itself' "${D}" | grep -i -E 'prevent[s]? evidence forgery|cannot grade itself' >/dev/null; then bad "a document still makes a false guarantee (evidence forgery / cannot grade itself)"; else ok "no false guarantee about evidence forgery"; fi
if grep -n '/tmp/hasm-cloud-heavy-build\|build lock under `/tmp`' "${D}" >/dev/null; then bad "stale lock path in the document"; else ok "lock path text is /run/hasm-cloud-pg"; fi
grep -q 'git show origin/main:scripts/test-pg/cloud-validate.sh' scripts/ops/local-ci.sh && grep -q 'git status --porcelain' scripts/ops/local-ci.sh && grep -q "'s copy, never from the tested branch" CLAUDE.md && grep -q "FROM MAIN'S COPY" "${D}" && ok "wrapper is run from main's copy and a dirty tree is NOT VERIFIED (local-ci.sh, CLAUDE.md, document)" || bad "main's-copy / dirty-tree rule missing"
if grep -n 'GATE_CPU_PSI_MAX' "${S}" "${D}" >/dev/null; then bad "the CPU-PSI tolerance constant still exists"; else ok "no CPU-PSI tolerance constant"; fi
grep -q 'CPG-GAP-1' "${D}" && grep -q 'CPG-GAP-2' "${D}" && ok "known gaps are tracked in the document" || bad "known gaps missing"
grep -q 'run-isolated.sh` directly: there is no targeted' docs/S3E-MUTATION-PROCEDURE.md && ok "S3E mutation procedure points to the sanctioned Cloud path" || bad "S3E mutation procedure still tells agents to call run-isolated.sh on Cloud"
pc="$(sed -n 's/^PSI_CPU_MAX=\([0-9]*\).*/\1/p' "${S}")"; pm="$(sed -n 's/.*PSI_MEM_MAX=\([0-9]*\).*/\1/p' "${S}" | head -1)"; pi="$(sed -n 's/.*PSI_IO_MAX=\([0-9]*\).*/\1/p' "${S}" | head -1)"
grep -q '^## Pressure thresholds' "${D}" && grep -q "of CPU at or above ${pc}, memory at or above ${pm}, or I/O at or above ${pi}" "${D}" && grep -q "lead-chosen defaults" "${D}" && ok "pressure thresholds ${pc}/${pm}/${pi} documented and equal to the script" || bad "pressure thresholds in the document differ from the script"
grep -q "PSI_MAX" "${S}" && bad "stale PSI_MAX constant in the script" || ok "no stale PSI_MAX in the script"
if grep -n -E '1 at 65-85|1 worker when CPU utilisation is between 65 and 85|one worker at 65|65-85 percent CPU' CLAUDE.md "${D}" docs/CLAUDE-OPERATIONS-REFERENCE.md "${S}" | grep -v -i -E 'no one-worker admission|no new' >/dev/null; then bad "a document or the script still allows a one-worker admission between 65 and 85 percent"; else ok "strict 65 percent admission rule stated consistently (no one-worker admission band)"; fi
grep -q 'strictly BELOW 65 percent' "${D}" && grep -q 'strictly below 65 percent' CLAUDE.md && ok "document and CLAUDE.md state the strict admission rule" || bad "strict admission rule missing in the document or CLAUDE.md"
grep -q 'no one-worker admission between 65 and 85 percent' "${D}" && ok "document states the strict rule in positive words (no one-worker admission between 65 and 85 percent)" || bad "document lacks the positive strict-admission sentence"
grep -q 'a dispatch waits at 65 percent or more' CLAUDE.md && ok "CLAUDE.md states the dispatch rule (a dispatch waits at 65 percent or more)" || bad "CLAUDE.md lacks the dispatch rule sentence"
grep -q 'the remaining shards are reported as NOT RUN' "${D}" && grep -q 'the exit code is 4' "${D}" && ok "gate-timeout verdict (NOT VERIFIED, NOT RUN, exit 4) documented" || bad "gate-timeout verdict missing in the document"
# L25: no exception clause next to the strict 65 percent rule, and the numbers in CLAUDE.md and the document equal the script constants
if grep -n -i -E '65 percent' CLAUDE.md "${D}" | grep -i -E '\b(except|unless|apart from|but not for|exempt|other than|save for|besides|excluding)' | grep -v -i 'unless it is the lead' >/dev/null; then bad "an exception clause sits next to the 65 percent rule"; else ok "no exception clause next to the 65 percent rule"; fi
# L27: also the line after a 65 percent line must not open an exception
if grep -n -i -A1 -E '65 percent' CLAUDE.md "${D}" | grep -i -E '^[^:]*-[0-9]+-.*\b(except|unless|apart from|but not for|exempt|other than|save for|besides|excluding)' | grep -v -i 'unless it is the lead' >/dev/null; then bad "an exception clause follows the 65 percent rule"; else ok "no exception clause on the line after the 65 percent rule"; fi
CS="$(sed -n '/^## Cloud PostgreSQL execution policy/,$p' CLAUDE.md)"
grep -q "strictly below ${cpu_a} percent, then with up to ${mw} workers" <<<"${CS}" && grep -q "nothing above ${cpu_s} percent" <<<"${CS}" && grep -q "waits at ${cpu_a} percent or more" <<<"${CS}" && ok "CLAUDE.md numbers (${cpu_a}/${cpu_s}, up to ${mw} workers) equal the script constants" || bad "CLAUDE.md numbers differ from the script constants"
grep -q "cpu ${pc} or more, memory ${pm} or more, io ${pi} or more" "${D}" && ok "document admission text uses the script PSI thresholds ${pc}/${pm}/${pi}" || bad "document admission text PSI numbers differ from the script"
grep -q "MemAvailable\` below $(sed -n 's/.*MEM_MIN_MB=\([0-9]*\).*/\1/p' "${S}" | head -1) MiB" "${D}" && grep -q "less than $(sed -n 's/.*DISK_MIN_GB=\([0-9]*\).*/\1/p' "${S}" | head -1) GiB" "${D}" && ok "document memory and disk numbers equal the script" || bad "document memory/disk numbers differ from the script"
grep -q 'exit code 4\|exit 4\|4 dispatch gate' "${D}" && ok "exit code 4 (dispatch gate timeout) documented" || bad "exit code 4 missing in the document"
grep -q '^## Scalability principle' "${D}" && ok "scalability principle section exists" || bad "scalability principle section missing"
grep -q 'not tied to agent count' CLAUDE.md && ok "CLAUDE.md states capacity is not tied to agent count" || bad "CLAUDE.md capacity line missing"
if grep -n -i -E '(workers?|capacity)[^.]{0,40}(equal|proportional|scales?|per|one per)[^.]{0,20}(agents?)|(one|1) (postgres(ql)? )?worker (per|for each) agent' CLAUDE.md "${D}" docs/CLAUDE-OPERATIONS-REFERENCE.md | grep -v -i -E 'not tied|never' >/dev/null; then bad "a document ties worker count to agent count"; else ok "no document ties worker count to agent count"; fi
[[ "${fails}" == 0 ]] && echo "policy consistency: OK" || { echo "policy consistency: ${fails} failure(s)"; exit 1; }
