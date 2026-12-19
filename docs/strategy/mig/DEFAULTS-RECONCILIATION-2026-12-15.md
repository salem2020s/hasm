# 0078 / 0080 "unanswered defaults" reconciled against the Batch 0 decisions (2026-12-15; D-663)

Scope: documentation and candidate headers only. Sources read: D-634 (owner decision D4), D-637, D-642, `docs/strategy/batch0/QUESTION-REGISTER.md` Q-RPT-003/004/005 and Q-CDF-010/011, PHASE-3.18 pins in `PermissionCatalog.cs`, `RecurringRunEngine.cs`. No answered question is reopened. Nothing here authorizes SQL, a preset grant, activation or sign-off.

Finding: the headers of the 0078 and 0080 candidates said the owner items "are NOT ANSWERED" and "INVALID if the owner answers otherwise". That was stale: every item is answered (or recorded as a concrete implementation answer) by D-634/D-637/D-642. No answer needs a stored column, so no SQL structure changes; only the header comment changed (re-hash, re-review).

| # | Migration / item | Default assumed by the candidate | Q id | Source decision | Resolution | Change needed in the candidates |
|---|---|---|---|---|---|---|
| 1 | 0080 approval mode | none stored; engine decides; drafts | Q-CDF-010, N-321-1, AR-34 | D-634 D4 (owner): option (i), submit-into-approval default; automatic posting only for eligible document types where policy, permissions, SoD and open period permit; D-212 binding. D-637 | Matches: no approval-mode, retry or auto-post column; engine/configuration behaviour (eligibility comes from the existing approval policy, not the template) | Header text only (done) |
| 2 | 0080 catch-up window | 0 days default, not stored | Q-CDF-011, N-321-2 | D-637 (D-048): 0 days default, company-configurable up to 31 days | Matches (no column). `RecurringRunPolicy` code default is 0 but `IsValid` allows up to 3660; the 31-day cap and the company setting are an application-PR item (see open item O-1) | none in 0080; app follow-up |
| 3 | 0080 stale claim | 30 min, not stored | Q-CDF-011, N-321-3 | D-637: 30 min then `claim_expired`, bounded retry, idempotency key mandatory | Matches engine (`StaleClaim` 30 min, `MaxAttempts` 3, `claim_expired`); idempotent retry already in 0073 run table | none |
| 4 | 0080 retry / requeue | no retry flag stored (bounded retry on the 0073 run row) | AR-34 | D-637 (bounded idempotent retry) | Matches; the retry-refused-on-paused-template trigger of 0080 stays | none |
| 5 | 0078 presets | no preset or grant data in SQL | Q-RPT-004, DP-02 | D-637 answer A (dedicated presets; recurring, publish/retire, reconciliation review privileged); preset migration is its own exact-hash request (0050 stub, separate) | Matches: retain dedicated least-privilege presets, nothing granted by 0078 | Header text only |
| 6 | 0078 designer codes | codes live in the catalogue, not SQL | Q-RPT-005, DP-03 | D-637, D-642: `company.reportdesigner.design/run/share`, Company scope, privileged resource, in no preset; running also needs the base report's own permission | Matches (catalogue already holds the codes, `ReportDesignService` checks them); the base-report authorization is enforced by producers, not by the DB | Header text only |
| 7 | 0078 export/view codes | n/a | Q-RPT-003 | D-637, D-642: dedicated codes in no preset, `stocktracking.export` privileged, per-family print codes NOT created | Matches; unrelated to 0078 columns | none |
| 8 | 0078 audit events 1114..1117 | code | - | unchanged | Matches | none |

## Open items (not answered by the decisions; one proposed configurable default each)
- O-1 Where the company-configurable catch-up window (0..31) is stored. Proposal: the existing company-level configuration mechanism of the application (no migration; a per-template column would be a new 0080-class change and is NOT proposed). Default 0; a value above 31 is refused. Needed by the recurring application PR, not by 0080.
- O-2 Whether "automatic posting for eligible document types" is decided per template or only by the existing document-type policy. Proposal: only by the document-type approval policy at run time (nothing stored on the template); if the owner wants a per-template opt-in, it is a new column and would void the 0080 bytes. Default: submit into approval, never auto-post.

## Hash changes (re-review required; the earlier approve at `589242b5` covers neither)
| File | old sha256 | new sha256 |
|---|---|---|
| 0078 SQL candidate | fd0d5a36...4588 (7691 B) | 360950f4fb4cb5a78673f38913a0a750342abb2589af057745f1800032718475 (8030 B) |
| 0078 generator draft | 9a161429...78d4 | 5bf18fdc60780c9e22d12bf6c82e824efce54b914de99e9899779114acb71757 |
| 0078 patch | 0ffe56b6...b124 | bc04128a4209aa9dbc62de25fb87d9ab413ff7f8c3187b06fac8867a9a4b8248 |
| 0080 SQL candidate | 7e10e3c3...0bc90 (8557 B) | 1538d7a3368ffeb1efedb97d47ad947eb4074494544c7517c2518d710dabd282 (8827 B) |
| 0080 generator draft | 67ceb507...421d | 7a5012fa209234f1a23c59794c600e52cac6ffa5df0bd8b6d47a9177d214fb4e |
| 0080 patch | ff1e0e80...3a0e | ec1ec2e77e9d1dbe45e865cd880fbee25c8d21a3934da31ad3808f2e897f6215 |

The change is one comment line per file (SQL line 2 and the same line in the generator template); the `.cs.candidate` dictionaries contain no SQL hash and are unchanged. `diffs/00{78,80}-*-vs-draft.diff` and `-generator-vs-draft.diff` were regenerated/extended. `OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r2.md` still lists the OLD hashes for 0078 and 0080: it is superseded for those two items and must be re-issued before any exact-hash authorization (not edited here). NOT run: generator `--check` and PostgreSQL (policy: cloud-validate.sh only); the SQL line is a comment, the structure is byte-identical.

Review follow-up (Opus, resolve-code-review): L-3 wording: in the 0080 header, "drafts default ... submit default" is read as "drafts are the default document state; submitting into the ordinary approval is the default OPTION per D-634 D4" (the SQL/generator bytes were deliberately NOT changed again, so the hashes above stand). L-2: the `index` blob ids in the 0078/0080 patch files are stale relative to the edited headers; they are informational for `git apply` and are regenerated when the patches are re-issued for the exact-hash request (not trivially regenerable here without changing the hashes again).
