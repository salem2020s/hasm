# STATE
M-A..M-F DONE (M-F: unit 3/3, PG AllocationReadEndpointTests 5/5, AllocationReadIsolationTests 1/1).
Current: M-G (tracking exports and expiry register). Next: read Inventory tracking reads (TrackingBalanceRead.cs, TrackingTraceRead.cs), then Inventory/TrackingReports/*, TrackingReportEndpoints.cs.
Workflow notes: dotnet build floods warnings; to see errors re-run the same build. Unit tests: `dotnet test ... --no-restore --no-build -v m`. PG: local-pg-test.sh (--class repeated). Commit with two -m args. No python/pipes/$/heredocs in Bash. N-0 in NEEDS.md (git fetch denied).
