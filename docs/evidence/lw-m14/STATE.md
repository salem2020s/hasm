# STATE
M-A: DONE. M-B: DONE (PG 8/8, unit 4/4). M-C: DONE (unit 6/6, PG PrintSourcesEndpointTests 6/6). Current: M-D (commercial print source, label resolver, standard templates).
Next: PrintTemplates/CommercialSources/* (CommercialDocumentPrintSource, PermissionAwarePrintLabelResolver, StandardPrintTemplates), PrintStandardTemplateEndpoints.cs.
Workflow note: dotnet build output floods; use `bash scripts/test-pg/local-pg-test.sh` (prints build errors) and `dotnet test --no-restore --no-build -v m` for units.
Hostile-tool note: no python/pipes/$ in Bash; N-0 in NEEDS.md (git fetch denied).
