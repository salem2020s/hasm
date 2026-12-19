# Cheque forward fix B (provisional company 0084): candidate artifacts, status and protected-change list

Status 2026-12-15 (revision 3 after the delta review N-H1/N-M1/N-L1/N-L2; revision 2, after the independent Opus review request-changes M-1..M-3, L-1..L-6; see DESIGN Revision 2): CANDIDATE ONLY. Not authorized, not applied, **never run against PostgreSQL**, nothing compiled (no dotnet), not independently reviewed. Numbering provisional (0084). Design: `DESIGN.md`. Re-presentation is DEFAULT OFF (empty setting table = disabled), nothing is seeded, nothing posts (D-214). Cheque identity (0083) is not encoded; dependency in DESIGN section 5. Open owner questions: DESIGN section 8 (O1..O8).

## Artifacts (SHA-256, taken at commit time of this file)
| File | SHA-256 |
|---|---|
| `company-0084-cheque-represent-outgoing-states.cjs.draft` (generator input, seed `hasm.company.cheque-represent-outgoing.v1:`) | 2fa734ee6627f67b843e23991943c4d22f128f367947163f32bf412f3ff9c868 |
| `0084_company_cheque_represent_outgoing_states.sql.candidate` (generated, byte-identical to `--write`) | 2ac227614bc094aee526b91b70d29318d3e6603ef5caed33fe4f600a48d983cd |
| `CompanySchema.ChequeRepresentOutgoing.cs.candidate` (generated dictionary) | 3e2657f8a3fb0d3959afd6e7010447ab0d5e5aed40f89760d5bdb1e211261bb5 |
| `CompanyRuntimePrivileges.entries.cs.candidate` (runtime grant entries) | 648617a641123dee09a4be78f22f8a46ee879ebe987b6e1c221cdc7e9545eaed |
| `ChequeStateMachine.companion.cs.candidate` (companion change (comment form)) | c9f1ff0b6b76122414255a0d90dafbc656b3c4fef2cc3674ac9e59130b69aa42 |
| `ChequeRepresentOutgoingSchemaTests.cs.draft` (unit/parity, 11 facts) | 81e83fd7716986ba180f650d7ff10a0f8c030f6a481ffac72fe4fd464b652e7a |
| `ChequeRepresentOutgoingTests.cs.draft` (PostgreSQL, 23+1 facts) | 06783c7eae3f64a9c3417cc9704e77d5ed71e4e56ff5c9eb7625e1a528b4cb0e |
| `DESIGN.md` (design) | facafa7c4309eca7f16bb90354e2ad29d62044dbc55cc65a2f1c084b95fd4016 |

(`STATUS-INDEX.md` does not hash itself.)

Generation evidence: generator ran from a scratch copy in the session scratchpad (nothing added under `tools/schema`): `--write` then `--check` printed "cheque_represent_outgoing_states schema files match the generator"; the SQL is byte-identical to the `--write` output; balanced parentheses, even `$$` count, scanned free of removal verbs, ALTER, GRANT, INSERT, SECURITY DEFINER and dynamic SQL; no name collision (generator aborts on one). This is NOT a PostgreSQL parse: syntax and behaviour are NOT VERIFIED.

## Fact counts (to register once wired; counts from source of these drafts)
- Unit/parity draft: 11 `[Fact]` (the row-guard fact is now ordered and duplicate-sensitive), no Skip (parses the generated SQL, compares with the companion `ChequeStateMachine`).
- PostgreSQL draft: 23 `[PostgresFact]` + 1 `[PostgresRoleFact]` = 24, no Skip (revision 3 added: the reviewer's s1..s7 sequence must be refused; the commit-time chain check alone with the row guard disabled in a rolled-back owner transaction; SQL rule function equals the 4-argument machine for every triple).
- Mutation lists: 18 text-level (unit draft M1..M18) and 20 behavioural (PostgreSQL draft P1..P20), each mapped to the fact that must fail; none was executed, so none is proven to be killed.

## Reviewer focus (known risks of unrun SQL)
1. The three `CREATE OR REPLACE` bodies (rule function, row guard, consistency function) against 0071; the row guard must equal 0071 except the final check.
2. plpgsql details: `count(*) FILTER`, `SELECT ... INTO` with `NOT FOUND` after `ORDER BY ... LIMIT 1`, the deferred constraint triggers, the `txid_current()` linkage across two logs, the BEFORE INSERT freeze trigger's lock order (cheque row first).
3. Concurrency: the cheque row lock serialises two re-presentations; the setting is read after the lock (READ COMMITTED).
4. The 0083 hazard (DESIGN 5): replacing the register guard twice.

## Protected changes needed to adopt this (LIST ONLY; none made; owner authorization of the exact hash required)
See DESIGN section 6: generator + `--check` in backend.yml; three `ApprovedFunctionReplacements` entries (f_de1c4b3e, f_35a92cd5, f_a2f1151a, bound to the checksum); the migration, schema dictionary and runtime-privilege entries; registry (+23/+1, DP-02 raise-only) and pinned counts; `docs/INTEGRATION-STATUS.md` allocation. Non-protected companions: the 4-argument `ChequeStateMachine` overload (the 3-argument one is unchanged) and the update of `ChequeRegisterTests.The_SQL_rule_function_equals_...` (DESIGN 6). No service, endpoint or permission is part of this item.
