# T-SEC-005 status (Batch 2, Cloud, no migration)

Base: origin/feature/batch-1-2-cloud 8df68800e. On inspection almost every code item of the row was already implemented by CT-4 and the earlier claude/sec-005 work now contained in the base; this task verified them and records the residue. No code was changed (nothing was missing that is code, non-protected and unblocked). Decision D-655.

| Item | State | Evidence (tests) |
|---|---|---|
| V-25 key-id anchor `\z` (audit and KEK rings) | DONE | `KeyIdAnchorTests` (trailing LF, CRLF, leading LF, trailing space, both rings) |
| V-26 L2 filter-then-cap, L5 503 `company_database_unavailable`, admission gate | DONE | `AggregationReportTests`, `ExportGateTests`; PostgreSQL `AggregationEndpointTests` (51+ companies, 429 busy gate, 503, hidden-branch and opening/closing) authored, NOT RUN here |
| V-26 `LicensedOperation.Report` mapping | BLOCKED on licence-enforcement wiring (Cloud/lead; licence activation blocker) |
| V-54 scan row in the upload transaction | DONE (code); PostgreSQL `AttachmentQuotaScanTests` NOT RUN here |
| V-55 refused-download audit (1612, 1613) | DONE (code); scope confirmation R-1 in `docs/evidence/sec-005/REQUESTS.md` is a routine owner note, not blocking |
| V-19 REPEATABLE READ snapshot follow-up | DONE (code); PostgreSQL read tests NOT RUN here |
| V-58 indexed evidence source | BLOCKED: needs a NEW company migration, individual exact-hash owner authorization (request R-2); Q-SEC-002 context |
| LW-M2 F5 negative floor blocking finding | DONE (`TrialFloorReconcilerTests`) |
| LW-M2 F6 single `trial_` prefix | DONE (`LicenceStatusProjection` tests) |
| LW-M2 F7 multi-line opt-in scan | DONE (`TrackingOptInCallSiteScanTests`) |
| LW-M3 L4 composite codes | DONE (stable single code plus field error, `PrintTemplateLifecycle.BodyInvalid`) |
| LW-M3 L3 own permission for opening a reconciliation session | BLOCKED: permission catalog is Cloud/lead-owned; need recorded in D-631/D-655, not added |
| Local lows, launcher lows | BLOCKED: `scripts/ops/local-worker/**` and `scripts/ops/local-sdk/**` are owner-frozen/protected-adjacent; listed owner-needed (Q-SEC-002 stage-3 tests are protected files) |
| Q-SEC-001 (approver identity, workflow-file protection) | OWNER-AUTHORIZATION, OPEN: protected files, not implemented |

Ran (nice, Debug, unit only): `KeyIdAnchor|TrialFloorReconciler|TrackingOptInCallSiteScan|AggregationReport|ExportGate|LicenceStatusProjection|PrintTemplateLifecycle` filter in `Hasm.Infrastructure.Tests`: 62 passed, 0 failed.
NOT run: all PostgreSQL facts (need `scripts/test-pg/cloud-validate.sh` by the lead), frontend vitest, check-qa, Opus security review.
