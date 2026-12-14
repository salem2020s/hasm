# STATE
M-A..M-G DONE (M-G: unit 2/2, PG TrackingReportEndpointTests 5/5, TrackingReportIsolationTests 1/1).
Current: M-H (numbering register). Next: read Ledger/NumberingService.cs (rules read, NumberIssue table CompanySchema.LedgerNumbering.cs), then NumberingRegister/*, NumberingRegisterEndpoints.cs.
Workflow notes: dotnet build floods warnings; to see errors re-run the same build. Unit tests: `dotnet test ... --no-restore --no-build -v m`. PG: local-pg-test.sh (--class repeated). Commit with two -m args. No python/pipes/$/heredocs in Bash. N-0 in NEEDS.md (git fetch denied).
