# Cheque forward fix B (provisional company 0084): candidate artifacts, status and protected-change list

Status 2026-12-15 (revision 1): CANDIDATE ONLY. Not authorized, not applied, **never run against PostgreSQL**, nothing compiled (no dotnet), not independently reviewed. Numbering provisional (0084). Design: `DESIGN.md`. Re-presentation is DEFAULT OFF (empty setting table = disabled), nothing is seeded, nothing posts (D-214). Cheque identity (0083) is not encoded; dependency in DESIGN section 5. Open owner questions: DESIGN section 8 (O1..O8).

## Artifacts (SHA-256, taken at commit time of this file)
| File | SHA-256 |
|---|---|
| `company-0084-cheque-represent-outgoing-states.cjs.draft` (generator input, seed `hasm.company.cheque-represent-outgoing.v1:`) | efa26478d7ace01c7a7aa0f37e59dc136816dfe2e2109d68cb18a19f8fe5db90 |
| `0084_company_cheque_represent_outgoing_states.sql.candidate` (generated, byte-identical to `--write`) | 8853868c6816ea518ea4d5a5fcce858b7a37b1a03dee63f1b2be23691a78fd22 |
| `CompanySchema.ChequeRepresentOutgoing.cs.candidate` (generated dictionary) | 3e2657f8a3fb0d3959afd6e7010447ab0d5e5aed40f89760d5bdb1e211261bb5 |
| `CompanyRuntimePrivileges.entries.cs.candidate` (runtime grant entries) | a7c4e6024fb525e5b6bd7b5636e16da05713df2e0037a51c69d73f448f86981f |
| `ChequeStateMachine.companion.cs.candidate` (companion change (comment form)) | 10d7fbed3e0c9d15644f7b1bb9193e61e807a4af76b7d5dc59b4cfb9446c87ad |
| `ChequeRepresentOutgoingSchemaTests.cs.draft` (unit/parity, 11 facts) | f643f3abf6f73d831953d41345cabbc8e50f8caf3bae8b51ce11f63aed190b92 |
| `ChequeRepresentOutgoingTests.cs.draft` (PostgreSQL, 17+1 facts) | 9a27cec8135d6d48a0e43571fe5023b8efa1edb3dd4587ff6d599e5a0de62d65 |
| `DESIGN.md` (design) | b58e64dd2247d04a163cc737254efe64f19715b8047a0c44e0c1e7ed4154b049 |

Generation evidence: generator ran from a scratch copy in the session scratchpad (nothing added under `tools/schema`): `--write` then `--check` printed "cheque_represent_outgoing_states schema files match the generator"; the SQL is byte-identical to the `--write` output; balanced parentheses, even `$$` count, scanned free of removal verbs, ALTER, GRANT, INSERT, SECURITY DEFINER and dynamic SQL; no name collision (generator aborts on one). This is NOT a PostgreSQL parse: syntax and behaviour are NOT VERIFIED.

## Fact counts (to register once wired; counts from source of these drafts)
- Unit/parity draft: 11 `[Fact]`, no Skip (parses the generated SQL, compares with the companion `ChequeStateMachine`).
- PostgreSQL draft: 17 `[PostgresFact]` + 1 `[PostgresRoleFact]` = 18, no Skip.
- Mutation lists: 14 text-level (unit draft M1..M14) and 14 behavioural (PostgreSQL draft P1..P14), each mapped to the fact that must fail; none was executed.

## Reviewer focus (known risks of unrun SQL)
1. The three `CREATE OR REPLACE` bodies (rule function, row guard, consistency function) against 0071; the row guard must equal 0071 except the final check.
2. plpgsql details: `count(*) FILTER`, `SELECT ... INTO` with `NOT FOUND` after `ORDER BY ... LIMIT 1`, the deferred constraint triggers, the `txid_current()` linkage across two logs, the BEFORE INSERT freeze trigger's lock order (cheque row first).
3. Concurrency: the cheque row lock serialises two re-presentations; the setting is read after the lock (READ COMMITTED).
4. The 0083 hazard (DESIGN 5): replacing the register guard twice.

## Protected changes needed to adopt this (LIST ONLY; none made; owner authorization of the exact hash required)
See DESIGN section 6: generator + `--check` in backend.yml; three `ApprovedFunctionReplacements` entries (f_de1c4b3e, f_35a92cd5, f_a2f1151a, bound to the checksum); the migration, schema dictionary and runtime-privilege entries; registry (+17/+1, DP-02 raise-only) and pinned counts; `docs/INTEGRATION-STATUS.md` allocation. Non-protected companions: `ChequeStateMachine` change and test updates. No service, endpoint or permission is part of this item.
