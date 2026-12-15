# LB-1 REVIEW REQUEST (all eight slices; Opus review for rollback, privilege and trust)

Base 2224d4f0b. Commit range per slice (branch `local/lb-launch`):
| slice | commit | risk to review |
|---|---|---|
| g rollback-failure audit | e77563fa6 | audit detail leaks nothing; rollback failure never reported as rolled back |
| d marker guard | 7f59ccb27 | marker never taken over or deleted; pin of pending set |
| c window locks | fb916fdc8 | locks released on every path; all-or-nothing; ForwardFailed holds until holder disposal |
| b preflight runner | 190d84b01 | unreadable fact is a refusal; apply step changes nothing |
| a trial migration | 5c2d0d32b | only copies of this update dropped; live DB only read; roles compared; PG facts 4/4 |
| e full health check | 12c6a9488 | fail closed on exception/null/blank; first failure code journaled |
| f forward resume | d2a26c45c | forward only after PNR; ambiguous stop refused (OQ-LB1-1) |
| h commit/release | (this range end) | trust hook before commit; no deletion of journal (rename), copy drop only when owned |
Tests: `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~Update` all green locally; PG: `local-pg-test.sh --class UpdateTrialMigrationDatabaseTests --expect UpdateTrialMigrationDatabaseTests=4` PASS (LOCAL EVIDENCE). The PG expected-count registry in `backend.yml` needs the new class line (Cloud).
