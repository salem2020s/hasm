#!/usr/bin/env bash
# Consistency of the Cloud PostgreSQL execution policy: every mandatory reference points to docs/CLOUD-PG-VALIDATION.md, the documented flags exist in cloud-validate.sh, the documented
# worker capacity equals the script's constants and no document makes a third worker a default. Read-only; run from any checkout: scripts/test-pg/check-policy-consistency.sh
set -uo pipefail
R="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"; cd "${R}"
S=scripts/test-pg/cloud-validate.sh; D=docs/CLOUD-PG-VALIDATION.md; fails=0
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }; ok() { echo "ok:   $1"; }
for f in CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md docs/SESSION-ROTATION.md docs/RESTART-HANDOFF.md docs/LOCAL-CI-PARITY.md .claude/agents/hasm-implementer.md .claude/agents/hasm-reviewer.md .claude/skills/hasm-session-resume/SKILL.md .claude/skills/hasm-next-task/SKILL.md; do
  grep -q 'docs/CLOUD-PG-VALIDATION.md' "${f}" && ok "${f} points to ${D}" || bad "${f} does not point to ${D}"; done
for f in .claude/agents/hasm-implementer.md .claude/agents/hasm-reviewer.md .claude/skills/hasm-session-resume/SKILL.md .claude/skills/hasm-next-task/SKILL.md; do
  grep -q 'never run run-isolated.sh/dotnet test against PostgreSQL directly; never bypass admission/limits' "${f}" && ok "${f} carries the inheritance line" || bad "${f} lacks the inheritance line"; done
for flag in --sha --shards --workers --only-shards --run-id --attempt --admission-wait --keep-worktrees; do
  grep -q -- "${flag})" "${S}" && ok "flag ${flag} exists in ${S}" || bad "flag ${flag} not in ${S}"; done
for flag in $(grep -o -- '--[a-z][a-z-]*' "${D}" CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md | sed 's/.*://' | sort -u | grep -E '^--(sha|shards|workers|only-shards|run-id|attempt|admission-wait|keep-worktrees|build|filter|recover|force)$'); do
  case "${flag}" in --build|--filter|--recover|--force) continue ;; esac; grep -q -- "${flag})" "${S}" || bad "documented flag ${flag} unknown to the script"; done
mw="$(sed -n 's/^MAX_WORKERS=\([0-9]*\).*/\1/p' "${S}")"; H="$("${S}" --help 2>&1)"; dw="$(sed -n 's/.*default \([0-9]*\), maximum.*/\1/p' <<<"${H}" | head -1)"
cpu_a="$(sed -n 's/.*CPU_ADMIT_PCT=\([0-9]*\).*/\1/p' "${S}")"; cpu_s="$(sed -n 's/.*CPU_STOP_PCT=\([0-9]*\).*/\1/p' "${S}")"
[[ -n "${mw}" && "${dw}" == "${mw}" ]] && ok "script defaults: default ${dw}, maximum ${mw}" || bad "script default and maximum differ (${dw}/${mw})"
grep -q "default ${dw} workers; 1 worker when CPU utilisation is between ${cpu_a} and ${cpu_s} percent" "${D}" && ok "doc capacity numbers equal the script (${cpu_a}/${cpu_s}, default ${dw})" || bad "doc capacity numbers differ from the script"
grep -q -- '--trusted-ref' <<<"${H}" && grep -q 'LEAD ONLY' <<<"${H}" && ok "--help marks --trusted-ref as lead only" || bad "--help lacks the lead-only --trusted-ref"
grep -q 'ONE trust domain' "${D}" && grep -q 'ONE trust domain' CLAUDE.md && ok "trust model stated honestly in the document and CLAUDE.md" || bad "trust model statement missing"
if grep -n -i -E 'security boundary' "${D}" CLAUDE.md | grep -v -i -E 'not a security boundary|no security boundary|neither' >/dev/null; then bad "a document presents the SHA check as a security boundary"; else ok "no document claims a security boundary for the SHA check"; fi
for f in CLAUDE.md "${D}" docs/CLAUDE-OPERATIONS-REFERENCE.md; do
  if grep -n -i -E 'third worker is (the |a )?default|default[^.]{0,20}(3|three) workers' "${f}" | grep -v -i 'never' >/dev/null; then bad "${f} makes a third worker a default"; else ok "${f}: no third-worker default"; fi; done
grep -q '^## Scalability principle' "${D}" && ok "scalability principle section exists" || bad "scalability principle section missing"
grep -q 'not tied to agent count' CLAUDE.md && ok "CLAUDE.md states capacity is not tied to agent count" || bad "CLAUDE.md capacity line missing"
if grep -n -i -E '(workers?|capacity)[^.]{0,40}(equal|proportional|scales?|per|one per)[^.]{0,20}(agents?)|(one|1) (postgres(ql)? )?worker (per|for each) agent' CLAUDE.md "${D}" docs/CLAUDE-OPERATIONS-REFERENCE.md | grep -v -i -E 'not tied|never' >/dev/null; then bad "a document ties worker count to agent count"; else ok "no document ties worker count to agent count"; fi
[[ "${fails}" == 0 ]] && echo "policy consistency: OK" || { echo "policy consistency: ${fails} failure(s)"; exit 1; }
