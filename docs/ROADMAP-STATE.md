# Roadmap state data: cause, repair and rules (2026-12-06)

**Symptom:** `node scripts/ops/hasm-query.js ready|blocked` refused with "status data incomplete: ... 4 prerequisite(s) are absent from it (3.6, 3.2B, 3.4, 3.2A)", so the lead could not select the next task mechanically and fell back to reading handover prose.

**Root cause (verified):** the four phases are real, delivered phases (PRs 16, 17, 24, 25, 27 merged) that only existed in the hardcoded "Delivered" table of `tools/roadmap/generate.js`; `tools/roadmap/phases.js`, which the query tool reads, held only the remaining phases. Second defect: eleven phases (3.7A-D, 3.8A, 3.8B, 3.9A-C, 3.10, 3.11) were recorded as "Activated (PR ...)" while the tool counts only states starting with `MERGED`; they would have been reported as not done. Third defect: `ready` listed in-progress phases with open remainders next to not-started ones.

**Repair (PR 578, independently reviewed twice, no safeguard loosened):** delivered phases added to `phases.js` as `delivered:true` (filtered out of generated tables), `MERGED; ` prefix on the eleven phases after verifying every cited PR is merged on `main`, and `ready` now separates "not started" from "in progress (open remainder)" through a `started` flag derived from the state text. The completeness refusal itself is unchanged.

**Rules (single source; do not duplicate elsewhere):**
1. `tools/roadmap/phases.js` is the machine-readable state. A phase becomes `MERGED` only when merged PRs on `main` prove it (REST check), in the same PR that merges its last slice; remainders are moved to a named slice, never left under a MERGED phase.
2. A refusal of `hasm-query ready|blocked` is handled per `docs/SESSION-ROTATION.md` section 15 item 4 (repair the data in a docs/tools PR; protected files are never part of it).
3. "Ready" means prerequisites merged. In-progress phases need the open remainder checked against the owner-decision register (`hasm-query owner-open`) before assignment; an open owner decision makes only that slice blocked.
4. Genuine blockers are recorded once in `docs/OWNER-DECISION-PACKAGE-LATEST.md` or the register; outdated tracking text is corrected, not reported.
