---
name: hasm-query
description: Look up HASM decisions, owner-decision register rows, roadmap phases, PR records and requirements with the read-only CLI instead of loading DECISIONS.md, INTEGRATION-STATUS.md, ROADMAP.md or RESTART-HANDOFF.md whole.
---

# hasm-query

Never read docs/DECISIONS.md (634 KB), docs/INTEGRATION-STATUS.md (244 KB), docs/RESTART-HANDOFF.md or docs/ROADMAP.md whole. Run `node scripts/ops/hasm-query.js <subcommand>` from the repo root; output is compact JSON (add `--text` for lines) with the source sha256 and bytes. Exit 0 found, 1 not found, 2 error: fail closed.

- A decision by id: `decision D-336` (`--full` for the verbatim row). By topic: `decisions --topic "landed cost"` (searches whole rows; no status filter).
- What waits for the owner: `owner-open` (tiers open / needs_review / closed; read every needs_review excerpt), then `owner <id>` (ranges like `3.8D-Q4` resolve).
- Roadmap: `phase 3.13`, `phases --status merged`. Only 8 phases carry a machine-readable state, so completion of the rest is UNKNOWN and `ready`/`blocked` exit 2 (refused) until the roadmap data is reconciled; use the roadmap prose and `status` instead. Requirement statuses are unverified (warning printed).
- PR or merge records: `status 479` or `status "keyword"`.
- Session start: `handoff [--prs]`.
- Requirement ids for a topic: `requirements tax`.

On exit 2 (unrecognised table format, ambiguous id) do not trust partial output: read only the specific row with `Grep -n` on the id and `Read` with offset and limit. Details: docs/DOC-RETRIEVAL-TOOLS.md.
