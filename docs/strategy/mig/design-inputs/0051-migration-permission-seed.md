# Design input: system 0051, migration permission seed

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- D-578 and D-642: duty codes `company.migration.prepare|approve|apply|accept` and `company.migration.profile.request|approve` exist in the catalogue, all privileged, in no preset, excluded from Company Administrator. D-578: setting store and permission seed are slice M4, separate exact-SQL authorization.
- Q-MIG-002 option A (analogy and precedent): dedicated privileged presets, no automatic grants, no Company Administrator widening. Q-MIG-009: exact SQL per slice, none authorized. Q-ADM-001 conditions (no auto-grant, SoD check, preset never activates a feature, D-254) apply to any preset.
- Design section 4.1 duty matrix and AT-327-DUTY-01..18 define who may perform which duty and the pairwise-distinct-user rules per profile (user level).
- Silent: which role(s) receive these codes; one role per duty vs one operator role per profile; whether anything beyond role + permission rows is seeded.

## 2. Semantics the approvals imply
- Seed = role row(s) + permission rows only (pattern 0046/0049), both immutability triggers paused and resumed within the migration, no user assignment, nothing granted to existing users.
- Duty separation is enforced at USER level by the stage machine and by 0084 constraints; the role design must not make the user-level rule unreachable: a single role holding all four duties is permitted only if the profile checks still force distinct users (D-578), otherwise separate roles per duty make the rule visible in review.
- Privileged flag derived from the codes; Company Administrator seed unchanged; exclusion list `Cu1Codes` stays.
- Tests: preset parity, administrator-equals-seed, no assignment rows, a role holding approve does not hold prepare (if separate roles are chosen), AT-327-DUTY-01..18 unaffected, paired trigger switches allow-listed by identity and checksum.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Role structure: one role per duty (prepare, approve, apply, accept) plus a profile-admin role, or per-profile operator roles | one dedicated role per duty plus one for profile request/approve, so SoD is explicit and nothing is combined by default; installations combine by explicit assignment | Lead proposes; Owner approves matrix (security policy, D-254) |
| U2 | May a role hold two duties | no role holds two duties by default | Owner |
| U3 | Anything else seeded | no | Lead |

## 4. Dependencies and ordering
- Number 0051 per D-659, after 0050 and before 0052..0055. Companion company 0084 (stage persistence) for the activation path; independent SoD review required. Protected: `ApprovedTriggerSwitches` entry, `--check` line, generator. Does not modify D-214 (apply stays closed).
