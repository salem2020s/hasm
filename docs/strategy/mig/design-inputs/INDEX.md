# Design inputs for the remaining cheque and migration items (D-664)

Documentation only (2026-12-15, Cloud). Each file lists what is approved (decision/question ids), the semantics those approvals imply, what is genuinely undecided once with a proposed configurable default and the decider, and ordering. No SQL, no hash, no authorization; the stubs in `docs/strategy/mig/final/company-tail/` and `final/system/` stay DRAFT-NOT-READY until an owner or reviewed design closes the listed items. Numbering: `docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md` (D-659, D-660).

| No. | Database | File | Main open items |
|---|---|---|---|
| 0077 | company | `0077-cheque-identity-key.md` | identity columns, normalization, legacy rows, old-key drop |
| 0083 | company | `0083-cheque-represent-outgoing-states.md` | Stopped vs Cancelled, log uniqueness, flag storage |
| 0084 | company | `0084-stage-persistence-m4b.md` | all table design (reviewed design needed) |
| 0085 | company | `0085-migration-evidence-retention-m8.md` | storage, key custody, retention period |
| 0050 | system | `0050-operational-presets.md` | owner-approved matrix, SoD review |
| 0051 | system | `0051-migration-permission-seed.md` | role structure for the duty codes |
| 0054 | system | `0054-backup-cutover-persistence.md` | column spec, transition graph, DROP CONSTRAINT allow path |

Order (gap rule): company 0077 < 0083 < 0084 < 0085; system 0050 < 0051 < 0054; 0084 feeds 0085 and pairs with system 0051; 0083 and 0054 share the protected DROP CONSTRAINT/function-replacement requests (D-661).
