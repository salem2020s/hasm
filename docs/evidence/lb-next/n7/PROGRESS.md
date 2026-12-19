# P-QA (LOCAL EVIDENCE)

Each invariant class derives from one fixture base, so a composition that needs another base is proved in its own Stage 2 class and cross-referenced in the class summary, not repeated.

- QA-01 `Master2CompanyIsolationInvariantTests` 3/3: two real companies; sales quotation reader, fulfilment, return facts loader and draft adapter reveal nothing across companies, positive controls included.
- QA-02 `Master2NonPostingInvariantTests` 2/2: row count plus md5 checksum of journal, stock, posting, cost, physical-event and counter tables identical around refused and pure sales operations; N02 proves the probe detects a real counter change.
- QA-03 `Master2IdempotentDraftInvariantTests` 3/3: two service instances, concurrent identical requests give one draft (recurring and sales); changed payload refused, never a second draft.
- QA-04 `Master2RollbackCancellationInvariantTests` 4/4: failure and cancellation injected through test wrappers; no document, line or audit row left; racing cancellation is atomic. No fault code in product files.
- QA-05 `Master2RuntimeRoleInvariantTests` 4/4: actual runtime role; grants equal the catalogue; adapter-read tables selectable; DELETE on journal entry, stock posting, cost entry and clearing register refused (42501); frozen recurring-template columns not updatable, mutable ones are. Note: `journal_line` DELETE IS granted to the runtime role (draft-line replacement); not asserted as forbidden, recorded as an observation, no grant touched.
- QA-06 `Master2PersistedFactConsistencyInvariantTests` 2/2: purchasing side (receipt, register, GRNI ledger, open items, no synthetic rows); the sales side is proved by W03 and S01/S02.
- QA-07 `Master2ArtifactRedactionInvariantTests` 2/2: CSV/XLSX formula payloads neutralised; no artifact or audit row contains the runtime password, cell payloads or the secret-like design name. The producer is a labelled test producer (N-24).
