# Company migrations 0077, 0083-0086, 0088 (final numbering D-659): index

Prepared 2026-12-15 on branch `claude/mig-system-final` (base `origin/feature/batch-1-2-cloud` `c4b3ac94b`). Numbering: D-659, `docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`. NOTHING here is authorized, applied, activated or merged; no file is under `tools/schema/**`, a `Migrations` directory, `.github/**` or `CLAUDE.md`. **Validation for every item: PostgreSQL NOT RUN; SQL not parsed by any tool (no parser available); generators were run only with `--print`.** A byte change or a renumbering voids the sha256. The `sha256` column is of the file in THIS directory; the hash of the generated migration file (what the owner authorizes) equals the `.candidate` hash because the generator `--print` output is byte-identical to `--write` output.

Label legend: CANDIDATE = complete SQL bytes generated deterministically, awaiting independent database review; DRAFT = incomplete or logical-name text; DRAFT-NOT-READY = design stub, specification insufficient, no SQL.

| Path | sha256 | Reviewed commit and verdict (docs/review-records) | Validation | Protected changes needed | Unlocks | Label |
|---|---|---|---|---|---|---|
| `0077-cheque-identity-key.DRAFT-NOT-READY.md` | `9143f4f3d6daf0aa6b27b342b7e12da3c9209f64a19e57a5ac6ddf2c2de61d57` | none | n/a | allow path for the old unique-key replacement | T-CASH-008; blocks 0078..0088 by gap rule (0076 is the S6 register, outside this task) | DRAFT-NOT-READY |
| `0083-cheque-represent-outgoing-states.DRAFT-NOT-READY.md` | `bc007b9c8e862b680729dbb441024626d829078cb0f325ca066930c84a8caf6f` | none | n/a | `ApprovedFunctionReplacements` for `f_de1c4b3e` | T-CASH-005/008 | DRAFT-NOT-READY |
| `0084-stage-persistence-m4b.DRAFT-NOT-READY.md` | `df0be16a2ab0e68e37904a991f2b32fd98c3d642b63db1b0aef5971da61eebb1` | none | n/a | `--check` line, runtime grants | T-MIG-002 | DRAFT-NOT-READY |
| `0085-runtime-insert-grant.DRAFT-NOT-READY.md` | `63687d5d1363f03273d4fe6bb98b8f5c1fdf998a9dc82646c2cfcfb4b8499d2d` | none | n/a | none for the grant (catalog code); number likely releasable (FINDING in file) | T-INV-007 | DRAFT-NOT-READY (finding: not a SQL migration) |
| `0086-migration-evidence-retention-m8.DRAFT-NOT-READY.md` | `49b21cb81e81d4a7eb67c8ff3898c6544af8b2bbb6368f847f10620d54a8092e` | none | n/a | see file | T-MIG-006 | DRAFT-NOT-READY |
| `0088_company_trial_counter.sql.draft` | `1fe63fb446e650dd5be3250e316add2ea365b27b29033a0eba087b1d9d95fec4` | none for the SQL (`lic-001...approve` is a code review) | PG NOT RUN; logical names (generator needed) | generator + `--check`; D-569 blocker and DP-13 | licensing activation only | DRAFT (D-569 gated, LAST) |

Not in this directory (owner of other tasks): company 0076, 0078-0082, 0087 (existing drafts under `docs/strategy/mig/drafts/`). If 0085 is released the lead renumbers 0086, 0087, 0088 (all hashes void). Body of 0088 is byte-identical to `docs/drafts/0076_company_trial_counter.sql.draft` apart from the two header lines.
