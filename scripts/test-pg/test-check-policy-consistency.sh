#!/usr/bin/env bash
# Mutation tests of scripts/test-pg/check-policy-consistency.sh: the checker must pass on a copy of the repository files it reads, and FAIL when a mandatory wording is removed.
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; R="$(cd "${HERE}/../.." && pwd)"
T="$(mktemp -d)"; trap 'rm -rf "${T}"' EXIT
fails=0; n=0
mk() {   # fresh copy of exactly the files the checker reads
  rm -rf "${T}/c"; mkdir -p "${T}/c/docs" "${T}/c/.claude" "${T}/c/scripts/ops" "${T}/c/scripts/test-pg"
  for f in CLAUDE.md docs/CLOUD-PG-VALIDATION.md docs/CLAUDE-OPERATIONS-REFERENCE.md docs/SESSION-ROTATION.md docs/RESTART-HANDOFF.md docs/LOCAL-CI-PARITY.md docs/DEVELOPMENT.md docs/S3E-MUTATION-PROCEDURE.md scripts/ops/local-ci.sh scripts/test-pg/cloud-validate.sh scripts/test-pg/check-policy-consistency.sh; do cp "${R}/${f}" "${T}/c/${f}"; done
  cp -r "${R}/.claude/agents" "${R}/.claude/skills" "${T}/c/.claude/"
}
run() { bash "${T}/c/scripts/test-pg/check-policy-consistency.sh" >/dev/null 2>&1; }
mk; if run; then n=$((n + 1)); echo "ok   - the checker passes on an unmodified copy"; else n=$((n + 1)); fails=$((fails + 1)); echo "FAIL - the checker fails on an unmodified copy"; fi
mut() {   # mut <name> <file> <sed-expression>: the checker MUST fail on the mutated copy
  mk; sed -i "$3" "${T}/c/$2"; n=$((n + 1))
  if cmp -s "${R}/$2" "${T}/c/$2"; then fails=$((fails + 1)); echo "FAIL - mutation '$1' changed nothing"; return; fi
  if run; then fails=$((fails + 1)); echo "FAIL - checker does not notice: $1"; else echo "ok   - checker notices: $1"; fi
}
mut "qualifier removed from CLAUDE.md"            CLAUDE.md '0,/PostgreSQL validation on the Cloud VM: only via/s//PostgreSQL validation: only via/'
mut "qualifier removed from the implementer agent" .claude/agents/hasm-implementer.md 's/PostgreSQL validation on the Cloud VM: only via/PostgreSQL validation: only via/'
mut "qualifier removed from the reviewer agent"    .claude/agents/hasm-reviewer.md 's/PostgreSQL validation on the Cloud VM: only via/PostgreSQL validation: only via/'
mut "qualifier removed from the resume skill"      .claude/skills/hasm-session-resume/SKILL.md 's/PostgreSQL validation on the Cloud VM: only via/PostgreSQL validation: only via/'
mut "qualifier removed from the next-task skill"   .claude/skills/hasm-next-task/SKILL.md 's/PostgreSQL validation on the Cloud VM: only via/PostgreSQL validation: only via/'
mut "qualifier removed from SESSION-ROTATION 4a"   docs/SESSION-ROTATION.md 's/on the Cloud VM only `scripts/on only `scripts/'
mut "old one-worker band wording reintroduced"     docs/CLOUD-PG-VALIDATION.md '0,/default 2 workers, started only/s//default 2 workers, 1 worker when CPU utilisation is between 65 and 85 percent, started only/'
mut "strict admission rule removed from CLAUDE.md" CLAUDE.md 's/strictly below 65 percent/below 65 percent/'
mut "one-worker band reworded in the document"    docs/CLOUD-PG-VALIDATION.md 's/no one-worker admission between 65 and 85 percent/a single worker may still be admitted in the 65 to 85 band/'
mut "CLAUDE.md dispatch rule weakened to above 85" CLAUDE.md 's/a dispatch waits at 65 percent or more/a dispatch waits only above 85 percent/'
mut "gate-timeout verdict wording removed"        docs/CLOUD-PG-VALIDATION.md 's/the remaining shards are reported as NOT RUN/the remaining shards are ignored/'
mut "exception clause added next to the 65 percent rule in CLAUDE.md" CLAUDE.md 's/strictly below 65 percent, then/strictly below 65 percent (except for urgent runs), then/'
mut "L27: other-than exception on the same line as the 65 percent rule" CLAUDE.md 's/strictly below 65 percent, then/strictly below 65 percent (other than for the lead), then/'
mut "L27: exception sentence on the line after the 65 percent rule" CLAUDE.md '0,/a dispatch waits at 65 percent or more/s//a dispatch waits at 65 percent or more\nThe lead is exempt from this./'
mut "L31: keyword 'except' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A except the lead./'
mut "L31: keyword 'unless' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A unless the lead./'
mut "L31: keyword 'apart from' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A apart from the lead./'
mut "L31: keyword 'but not for' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A but not for the lead./'
mut "L31: keyword 'exempt' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A exempt the lead./'
mut "L31: keyword 'other than' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A other than the lead./'
mut "L31: keyword 'save for' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A save for the lead./'
mut "L31: keyword 'besides' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A besides the lead./'
mut "L31: keyword 'excluding' at the end of the 65 percent line (keyword list only)" CLAUDE.md '/^- \*\*Limits are not bypassable/s/$/ A excluding the lead./'
mut "L31: next-line keyword 'but not for'" CLAUDE.md '0,/a dispatch waits at 65 percent or more/s//a dispatch waits at 65 percent or more\nThis holds but not for the lead./'
mut "L31: next-line keyword 'besides'" CLAUDE.md '0,/a dispatch waits at 65 percent or more/s//a dispatch waits at 65 percent or more\nThis holds besides the lead./'
mut "L31: next-line keyword 'save for'" CLAUDE.md '0,/a dispatch waits at 65 percent or more/s//a dispatch waits at 65 percent or more\nThis holds save for the lead./'
mut "CLAUDE.md threshold changed to 70"         CLAUDE.md 's/strictly below 65 percent, then/strictly below 70 percent, then/'
mut "CLAUDE.md worker count changed to 3"       CLAUDE.md 's/then with up to 2 workers/then with up to 3 workers/'
mut "document PSI threshold changed"            docs/CLOUD-PG-VALIDATION.md 's/cpu 60 or more, memory 20 or more, io 40 or more/cpu 90 or more, memory 20 or more, io 40 or more/'
mut "document memory threshold changed"        docs/CLOUD-PG-VALIDATION.md 's/MemAvailable` below 4096 MiB/MemAvailable` below 1024 MiB/'
mut "local-ci stops using main's wrapper"          scripts/ops/local-ci.sh 's/git show origin\/main:scripts\/test-pg\/cloud-validate.sh/cat scripts\/test-pg\/cloud-validate.sh/'
echo "${n} checks, ${fails} failed"; [[ "${fails}" == 0 ]]
