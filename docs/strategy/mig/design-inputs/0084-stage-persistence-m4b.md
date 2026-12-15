# Design input: company 0084, migration stage persistence M4b

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-MIG-004 (APPROVED): one cutover at the first day of an open period; separate duties (two- or four-person profile); retain encrypted originals; verified backup before applying; post-cutover corrections only through accounting documents.
- D-578: configurable duty profiles. TwoPerson: preparer != approver, the approver never applies, the accepter is neither preparer nor applier (preparer = applier and approver = accepter may coincide; minimum two users). FourPerson (default): four pairwise-distinct users. All four duties always performed; approval bound to the frozen plan hash and the immutable evidence digest including company context and profile; any post-approval modification needs renewed approval (Withdraw, Prepare, Approve); the profile is a stored per-company setting changeable only with independent approval and never while a stage is open; the profile in force is recorded in the evidence. Setting store and permission seed are slice M4 and need a separate exact-SQL authorization; `ApplyAuthorized` stays false.
- D-642: duty codes `company.migration.prepare|approve|apply|accept`, `company.migration.profile.request|approve` (privileged, in no preset).
- Design `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` row M4 (records: stage, cutover, plan hash, actors, evidence digest; per-company duty profile setting), section 4.1 (actor/duty matrix, AT-327-DUTY-01..18), section 137 (evidence digest = SHA-256 over plan hash, company-context fingerprint, canonical reconciliation report).
- Q-MIG-009 (ACCEPTED-CONDITIONAL, Owner + Cloud): exact SQL presented per slice after independent accounting review; none authorized.
- Silent: the documents give NO table or column list, no stage state set beyond the pure `MigrationStageMachine`, no key/idempotency design, no append-only vs updatable rules.

## 2. Semantics the approvals imply
- Three kinds of record: (a) company duty-profile setting (one effective value per company, versioned because changes need independent approval and the profile in force is recorded in evidence); (b) stage/cutover record per migration attempt carrying plan hash, company-context fingerprint, profile at preparation, evidence digest, and the four actor ids (preparer, approver, applier, accepter); (c) approval linkage binding approver to the exact plan hash + digest.
- Invariants: plan hash and evidence digest immutable once Prepared/approved; approval row bound to digest, a changed digest requires a new approval (no mutation of an approval); actor columns written once, and pairwise rules of D-578 enforced for the profile recorded on the record, not only in code; profile change refused while any stage for the company is open; no apply path without an approval bound to the digest (guard trigger, defence in depth; `ApplyAuthorized` stays false in code); no deletion (history retained).
- State transitions are exactly those of the existing pure `MigrationStageMachine` (a trigger may only mirror them; the sources name no others).
- Privileges: runtime reads/writes only the records through the application path; privilege list is a protected `CompanyRuntimePrivileges` change; no new permission codes (D-642 exist).
- Audit: every state change and profile change audited (existing audit infrastructure; event codes are a catalog matter, not yet allocated here).
- Tests: AT-327-DUTY-01..18 against persistence; profile-change-while-open refused; digest/hash immutability; approval bound to digest; actor distinctness per profile enforced by the database; no delete/update outside allowed transitions; idempotent prepare.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Table and column names/types, keys | derive 1:1 from the fields listed in section 2, bytes created by the generator; independently reviewed before any authorization request | Lead (D-048), then Owner by exact hash (Q-MIG-009) |
| U2 | Idempotency key of Prepare | (company, plan hash) unique among non-withdrawn stages | Lead |
| U3 | Stage state values stored | exactly the `MigrationStageMachine` names, as a CHECK-closed set | Lead after reading the machine |
| U4 | Append-only vs updatable | stage row updatable only along allowed transitions with guard trigger; approvals and evidence append-only | Lead, independent DB review |
| U5 | Default profile for a company without a setting row | FourPerson (D-578 default); a setting row exists only after an approved change | already D-578; no new decision |

## 4. Dependencies and ordering
- Number 0084 (D-660: after 0083, before 0085). Companion system 0051 (permission seed) is a separate database but the activation path needs both. 0085 (evidence retention) depends on the stage/evidence record ids defined here. Needs protected: generator `--check` line in `backend.yml`, `CompanyRuntimePrivileges`, count pins, registry bookkeeping (DP-02). Apply remains gated by D-214.
