# PostgreSQL expected-count registry request: migration calendar reader facts (DP-02 bookkeeping; NOT applied)

`.github/workflows/backend.yml` is protected and is NOT edited. Date 2026-12-15. PG NOT RUN by the author (Cloud VM: only `scripts/test-pg/cloud-validate.sh`, lead-run). Counts come from source discovery.

## Patch
ONE new file `tests/integration/Hasm.Database.IntegrationTests/DataMigration/CompanyMigrationCalendarReaderFacts.cs` (tests only; no SQL, no migration, no protected file). Branch `claude/cloud-night-data`. It builds (0 errors).

## Class and count
| Class | Facts | Kind | Harness |
|---|---|---|---|
| CompanyMigrationCalendarReaderFacts | 7 | PostgresFact | JournalTestBase (PrepareJournal: zone UTC, FY2026 monthly) |

Facts: zone and 12 open periods; soft-closed to Closed and final-closed to Locked; cutover rules over the read calendar (not open, not period start, unknown, ok); reading changes nothing (fiscal period digest and config revision count); no time zone gives null; zone without a fiscal year gives null; two companies never see each other's zone or periods.

## Proposed registry line (raise-only; NOT applied)
```
"CompanyMigrationCalendarReaderFacts": 7,
```
Header total: raise by 7 over the base value at apply time (recompute from the actual base; the lead verifies with cloud-validate.sh and corrects a line if discovery or execution differs).
