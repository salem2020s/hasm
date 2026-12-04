# Documentation retrieval tools (hasm-query)

Purpose: look up a few rows of the very large project documents without loading them (docs/DECISIONS.md about 634 KB, docs/INTEGRATION-STATUS.md about 244 KB, docs/RESTART-HANDOFF.md about 60 KB). Owner-authorized token-efficiency initiative, 2026-12-04. This is READ-ONLY tooling: it never writes, caches or changes any file, and it is not wired into CI. It is not a source of truth; the documents and `tools/roadmap/*.js` stay authoritative, and a result is only as current as the file it prints a `sha256` for.

## Usage

`node scripts/ops/hasm-query.js <subcommand> [args] [--text] [--limit n] [--full]`

Output is one line of compact JSON (or `--text` lines). Every result carries `sources: [{source, sha256 (first 12), bytes}]`, so staleness is visible. Exit codes: 0 found, 1 not found or nothing matches, 2 error (fail closed; message on stderr as JSON).

| Subcommand | Answers | Source |
|---|---|---|
| `decision <D-id> [--full]` | one DECISIONS row: title, first 300 chars, status words (`--full`: whole row) | DECISIONS.md |
| `decisions --topic <words> [--status open\|decided\|approved...] [--limit n]` | matching ids with one-line summaries, total count (AND of words, case-insensitive) | DECISIONS.md |
| `owner-open` | unresolved rows of the owner-decision register, plus a heuristic list of closed rows that still mention OPEN | INTEGRATION-STATUS.md |
| `owner <id> [--full] [--all]` | one register row (exact id, then first token, then case-insensitive, then prefix; several rows at the best tier exit 2 unless `--all`) | INTEGRATION-STATUS.md |
| `phase <id> [--full]` | roadmap phase facts: prerequisites with their state, risk, migration, state text | tools/roadmap/phases.js |
| `phases --status all\|merged\|unstated\|ready\|blocked`, `ready`, `blocked` | phase lists derived from the roadmap data only | tools/roadmap/phases.js |
| `status <pr-number\|keyword...>` | lines of INTEGRATION-STATUS.md mentioning `#N` / `PR N` or all keywords, with section, capped | INTEGRATION-STATUS.md |
| `handoff [--prs] [--repo o/r]` | newest session section of RESTART-HANDOFF.md (first lines), section list, owner-open count; `--prs` adds open PRs through `gh api` when available | RESTART-HANDOFF.md |
| `requirements <words>` | requirement ids, title, phases, status from the roadmap data | tools/roadmap/requirements.js |

`--root <dir>` points the document sources at another checkout (used by the tests with fixtures); `--roadmap <dir>` does the same for the roadmap modules.

## Freshness

There is no cache. Each call parses the sources it needs (about 30 to 50 ms for the largest file), so it cannot return outdated data for the checkout it runs in. Run it in a worktree at the commit you care about; `git fetch` and compare the printed `sha256` with `git show origin/main:<path> | sha256sum` when in doubt. Roadmap data is loaded with `require()` of the existing modules; nothing is copied. The single exception is the 6-entry requirement status legend (M/P/N/R/X/C), which `generate.js` does not export; a test compares it with the `const ST` line of `tools/roadmap/generate.js`, so drift fails the test.

## Formats relied on, and how it fails closed

- DECISIONS.md: lines `| D-nnn | body |` after a `| ID |` table header. The real file has unescaped pipes in prose and code spans and some rows with a fourth cell, so cells are not split reliably: `title` is the text before the first ` | ` (approximate), `summary` the rest, `--full` the verbatim row. Exit 2 when: no `| ID |` header, a D-row before it, a D-row that does not end with `|`, a duplicate D-id, or no rows. `status_words` are uppercase markers (OPEN, TEAM DECISION, APPROVED, ...) found in the first 700 characters; a keyword hint, not a status field, and "OPEN" may be incidental.
- INTEGRATION-STATUS.md owner register: section `## Owner-decision register`, header exactly `| ID | Decision | Effect while open |`, separator row, rows of 2 or 3 cells (pipes inside backtick spans and `\|` are not separators). Exit 2 on any other header or cell count, an unbalanced backtick, or a missing section. State is classified from the first words of the Decision cell and the ID cell: closed when it starts with DECIDED, RESOLVED, ANSWERED, APPROVED, AUTHORIZED, CLOSED, RECONCILED, RECORDED, INFORMATION, DEPENDENCY, DONE, UNBLOCKED, OWNER INVARIANT, OWNER INSTRUCTION or "Owner approves", or the ID cell says ANSWERED/DECIDED/RESOLVED; everything else is `open`. This is a heuristic over free text: confirm an open item with `owner <id>`.
- RESTART-HANDOFF.md: the first `# ` line and `## ` headings; the file keeps the newest `## END OF SESSION` section first, which is the one summarized. Exit 2 when there is no `# ` line.
- Roadmap: `phases.js` records a machine-readable `state` for only a few phases (free text starting `MERGED`, set by `S(...)` lines); most phases have none even when merged. Therefore `ready`/`blocked` mean "by roadmap data only": a phase is complete only if its state starts with `MERGED`, ready if it is not complete and every prerequisite is complete, blocked if some prerequisite is not complete. Prerequisites absent from phases.js (3.2A, 3.2B, 3.4, 3.6) are listed as `unverifiable_prereqs` and are not counted as incomplete. Nothing else is guessed; use `status` and the roadmap prose for the real state. Each phase result also lists open owner-register rows that mention the phase id.
- `status` is a text search, not a parser: INTEGRATION-STATUS.md can lag GitHub, so a PR that is not found there may still exist.

## Tests

`node --test scripts/ops/tests/hasm-query.test.js` (fixtures for each parser, fail-closed cases, freshness after an edit, plus assertions on the real documents and roadmap data).
