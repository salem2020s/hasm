# Documentation retrieval tools (hasm-query)

Purpose: look up a few rows of the very large project documents without loading them (docs/DECISIONS.md about 634 KB, docs/INTEGRATION-STATUS.md about 244 KB, docs/RESTART-HANDOFF.md about 60 KB). Owner-authorized token-efficiency initiative, 2026-12-04. This is READ-ONLY tooling: it never writes, caches or changes any file, and it is not wired into CI. It is not a source of truth; the documents and `tools/roadmap/*.js` stay authoritative, and a result is only as current as the file it prints a `sha256` for.

## Usage

`node scripts/ops/hasm-query.js <subcommand> [args] [--text] [--limit n] [--full]`

Output is one line of compact JSON (or `--text` lines; warnings are printed in both). Unknown options and every unexpected exception exit 2, never 1. Every result carries `sources: [{source, sha256 (first 12), bytes}]`, so staleness is visible. Exit codes: 0 found, 1 not found or nothing matches, 2 error (fail closed; message on stderr as JSON).

| Subcommand | Answers | Source |
|---|---|---|
| `decision <D-id> [--full]` | one DECISIONS row: title, first 300 chars, status words (`--full`: whole row) | DECISIONS.md |
| `decisions --topic <words> [--limit n]` | matching ids with one-line summaries, total count (AND of words over the whole row, case-insensitive; there is no status filter because DECISIONS.md has no status field) | DECISIONS.md |
| `owner-open` | owner-decision register in three tiers: `open`, `needs_review` (row starts closed but its current text still has an OPEN/BLOCKED marker; excerpt shown), `closed`; counts for each | INTEGRATION-STATUS.md |
| `owner <id> [--full] [--all]` | one register row (exact id, first token, case-insensitive, members of range/list ids such as `3.8D-Q4` or `3.13-Q3`, then prefix; several rows at the best tier exit 2 unless `--all`) | INTEGRATION-STATUS.md |
| `phase <id> [--full]` | roadmap phase facts: prerequisites with their state (`complete` is `true` or `null` = unknown, never `false`), risk, migration, state text, owner-register mentions with tier | tools/roadmap/phases.js |
| `phases --status all\|merged\|unstated`; `ready`, `blocked` (= `phases --status ready\|blocked`) | phase lists; `ready`/`blocked` are REFUSED (exit 2, 'status data incomplete') until every phase in phases.js has a state and every prerequisite is in the data | tools/roadmap/phases.js |
| `status <pr-number\|keyword...>` | lines of INTEGRATION-STATUS.md mentioning `#N` / `PR N` or all keywords, with section, capped | INTEGRATION-STATUS.md |
| `handoff [--prs] [--repo o/r]` | newest (by date) `END OF SESSION` section of RESTART-HANDOFF.md (first lines), section list, owner tier counts; `--prs` adds open PRs through `gh api` when available | RESTART-HANDOFF.md |
| `requirements <words>` | requirement ids, title, phases, status (`roadmap_status_unverified`, always with a staleness warning) | tools/roadmap/requirements.js |

`--root <dir>` points the document sources at another checkout (used by the tests with fixtures); `--roadmap <dir>` does the same for the roadmap modules and must lie inside the repository after resolving symlinks, as must each data file (it is loaded with `require`).

## Freshness

There is no cache. Each call parses the sources it needs (about 30 to 50 ms for the largest file), so it cannot return outdated data for the checkout it runs in. Run it in a worktree at the commit you care about; `git fetch` and compare the printed `sha256` with `git show origin/main:<path> | sha256sum` when in doubt. Roadmap data is loaded with `require()` of the existing modules; nothing is copied. The single exception is the 6-entry requirement status legend (M/P/N/R/X/C), which `generate.js` does not export; a test compares it with the `const ST` line of `tools/roadmap/generate.js`, so drift fails the test.

## Formats relied on, and how it fails closed

- DECISIONS.md: lines `| D-nnn | body |` after a `| ID |` table header. The real file has unescaped pipes in prose and code spans and some rows with a fourth cell, so cells are not split reliably: `title` is the text before the first ` | ` (approximate), `summary` the rest, `--full` the verbatim row. Exit 2 when: no `| ID |` header, a D-row before it, a D-row that does not end with `|`, a duplicate D-id, or no rows. `status_keywords_first_700_chars` in `decision` are uppercase markers (OPEN, TEAM DECISION, ...) from the first 700 characters; a hint, not a status field.
- INTEGRATION-STATUS.md owner register: section `## Owner-decision register` up to the next `## ` heading, header exactly `| ID | Decision | Effect while open |`, separator row, rows of 2 or 3 cells (pipes inside backtick spans and `\|` are not separators). Exit 2 on any other header or cell count, an unbalanced backtick, a duplicate id, a `|` row after a blank or prose line inside the section (silent truncation), or a missing section. Tier: `open` when neither the ID cell nor the first words of the Decision cell carry a closing word (DECIDED, RESOLVED, ANSWERED, APPROVED, AUTHORIZED, CLOSED, RECONCILED, RECORDED, INFORMATION, DEPENDENCY, DONE, UNBLOCKED, OWNER INVARIANT, OWNER INSTRUCTION, "Owner approves"); otherwise the CURRENT text of the whole row (Decision and Effect cells, each cut at `HISTORY (` or `Earlier text kept for the record`) is searched for the uppercase words OPEN and BLOCKED and the phrase 'open owner item/question/decision' in any case: found means `needs_review` (a human reads the row; it may be an open item or a remark), not found means `closed`. Never a false `closed`, at the price of some `needs_review` noise. A ranged or listed id (`3.8D-Q1..Q5`, `3.13-Q2, Q3`, `X1-X8`) resolves for each member. Scanning the whole row makes `needs_review` large (24 of 100 at this commit): it is a reading list, not a verdict.
- RESTART-HANDOFF.md: the first `# ` line and `## ` headings; the summarized section is the `## END OF SESSION <date>` with the latest date (not the first or last by position). Exit 2 when there is no `# ` line.
- Roadmap: `phases.js` carries a machine-readable `state` (free text starting `MERGED`, set by `S(...)` lines) for only 8 of 42 phases, and prerequisites 3.2A, 3.2B, 3.4, 3.6 are absent from it. Completion of every other phase is therefore UNKNOWN, not "not done". `phase` and `phases --status merged|unstated` report what the data says; `ready` and `blocked` exit 2 until the data is complete. The reconciled `phases.js` of PR 478 (branch `docs/roadmap-reconciliation-2026-12-04`) is the intended source; the refusal lifts by itself once it is on main and every phase has a state. Requirement statuses in `requirements.js` are likewise hand-maintained and lag merged work, hence the warning.
- `status` is a text search, not a parser: INTEGRATION-STATUS.md can lag GitHub, so a PR that is not found there may still exist.

## Tests

`node --test scripts/ops/tests/hasm-query.test.js` (fixtures for each parser, fail-closed cases, freshness after an edit, a fixture roadmap for ready/blocked, plus structural assertions on the real documents; no volatile values are pinned). The suite is not run by any workflow: wiring it into CI needs the owner/gate PR for protected workflow files.
