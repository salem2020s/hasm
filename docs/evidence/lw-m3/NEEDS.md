# LW-M3 NEEDS (questions and blockers for Cloud / owner)

## 3.20
- N-320-1 Permission codes for import/match/review/close/acknowledge/decide live in `ReconciliationPermissions` (new file), NOT in `PermissionCatalog`: adding constants there may trip catalogue, translation or routing tests; the activation slice must register them (in no preset until approved). `DecideLine` is defined but the manager has no decide-line operation yet (the service method exists; add when wiring).
- N-320-2 MT940 and CAMT.053 imports are refused by the manager: the parsed model (`ImportedStatementLine`) has no per-record source text, but 0074 requires a non-empty `RawRecord` per line, and inventing one from parsed fields would be fabricated evidence. Needs a lead decision (extend the parsers to keep the raw record text, or accept a canonical rendering).
- N-320-3 Closing rule: the manager does not require a zero difference to close (PostgreSQL does not either); whether outstanding/unmatched items or a non-zero difference must block, or be acknowledged, is an accounting decision not found in the SRS/decisions I read. The difference is computed and shown only (no tolerance, no write-off, no posting).
- N-320-4 Retention store is a seam (`IStatementSourceStore`); where the original bytes live (disk path, DB, encryption, retention class) is not defined. Retention happens BEFORE import so a failed retention imports nothing; a failed import after retention leaves harmless retained evidence.
- N-320-5 Correction/rejection/reopen of a reviewed session remains V-37 (needs the lead's design); the manager deliberately offers no path (no forced closure).
- N-320-6 The manager checks reviewer is not the opener and closer is not the reviewer early; "reviewer is not a matcher" and "closer did not acknowledge a flag" stay with PostgreSQL (needs the match list; not duplicated).
- N-320-7 No PostgreSQL test was written for the adapter `BankReconciliationServicePort` (delegation only).

## 3.21
- N-321-1 Pause state and skipped-cycle records are not persisted: schema 0073 has only `recurring_run` (Claimed/Produced/Failed, no template table, no "skipped" status). The engine takes pause as a value on `RecurringTemplateState` and reports cycles older than the catch-up window as `SkippedBeyondWindow` in the pass result and the observer only. A durable template/pause/skip record needs a migration REQUEST (Local would write it on instruction; not requested here because 0073 is authorized as is).
- N-321-2 Default catch-up window is 0 days (no back-fill) because the brief says "default no back-fill beyond a configured window"; the production default value is a lead/owner choice.
- N-321-3 Stale-claim expiry (default 30 min, then `Fail("claim_expired")` and bounded retry) is an engine policy of mine, not in a decision row; confirm or change. A crashed worker's document may already exist: the factory MUST honour `RecurringDocumentRequest.IdempotencyKey`.
- N-321-4 Document factory, actor identity and authorization are seams only (the ledger service has no authorization by design); nothing is wired.
