# NEEDS (outstanding Cloud requests; all PENDING-CLOUD, none counted as passed)

## LB-1
- REQUEST-001 marker guard call sites (d)
- REQUEST-002 window lock adapters + plan wiring (c)
- REQUEST-003 preflight runner wiring (b)
- REQUEST-004 trial migration wiring (a); also add `UpdateTrialMigrationDatabaseTests=4` to the PG registry
- REQUEST-005 health proofs adapters + dispatch (e)
- REQUEST-006 update-resume dispatch + classification (f)
- REQUEST-007 update-commit/update-release dispatch, trust installer, previous-version release decision (h)
- `runtime_grants_after_migration`: Cloud entirely
- Owner question: OQ-LB1-1 (docs/evidence/lb-1/OWNER-QUESTIONS.md)

## LB-2 (docs/evidence/lb-2/REQUEST-001)
- (A) production store registration and import binding (DI, config key, key-usage scan for D-181, registry line `StatementSourceDatabaseTests=5`)
- (B) manager integration for MT940/CAMT.053 (V-36 conditions 1, 3, 4, 5 already enforced per the Cloud clarification 6bbd17df4 as stated by the owner; that commit is not in the local repository)

## LB-3 (docs/evidence/lb-3/REQUEST-001-wiring.md)
- map the endpoints, register `OfflineDraftService`, endpoint matrix rows, licence-state call, registry line `OfflineDraftDatabaseTests=6`
- Owner question: OQ-LB3-1 (docs/evidence/lb-3/OWNER-QUESTIONS.md)
