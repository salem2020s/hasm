# Independent review record (delta confirmation): security-hardening-1 round 1 fixes

* **Pull request:** none opened yet (batch branch `feature/security-hardening-1`; base `docs/security-audit-52` b9f948e2); this record adds to `security-hardening-1-review-1.md` (full-diff review of 3b238dd5) and covers the final head
* **Head SHA reviewed (full 40 characters):** aed5856ccfce95b4022353a80490a57ea97277d3
* **Reviewer context:** the same separate Claude subagent (model family Claude Opus 5.5) as review 1, NOT the author's context. Prompt summary from the lead: delta-confirm aed5856c against M-1..M-3 and the Lows; rerun my own probes and all four mutations; check the D-567 renumbering, the wording fixes on `origin/docs/owner-package-delegation` 70ddbe8e and `origin/docs/ui-modernization-batch` 0fa9dd1c, and the E4-SEC-1/2 tracker rows. Own read-only worktree at the exact head; the reviewed branch was not edited.
* **Scope read:** `git diff 3b238dd5..aed5856c` in full (one commit, 8 files, +192/-9): `ProductionConfigGuard.cs`, `AttachmentGuard.cs`, `ProductionConfigGuardTests.cs`, `AttachmentStorageLinkTests.cs`, new `ExportGateEndpointTests.cs`, `DECISIONS.md` (D-561 renumbered to D-567), `SECURITY-AUDIT-5.2-PREP-2026-12-11.md` section 5, `PHASE-4.5-E4-INSTALLER-LAYOUT.md` (E4-SEC-1/2). Also the diffs 1d385e88..70ddbe8e and df02fa1f..0fa9dd1c, `DECISIONS.md` on every remote branch (D-561/D-567), and the PG registry in `.github/workflows/backend.yml`. The rest of the full diff was reviewed in review 1 and is unchanged.
* **Checks run (commands and results):**
  - Unit tests `ExportGate|AttachmentStorageLink|AttachmentOptions` plus my re-run probe (Quarantine through a symlink at root, `_quarantine` and company level, each must be refused and write nothing): 40/40 passed.
  - Api tests `ProductionConfigGuard|Cors|EndpointAuthorizationInventory` plus my probes: 83/83 passed. The probes were wildcards `0.0.0.0`, `[::]`, `[::]:443`, `0.0.0.0:7241`, `*.`, ` * `, `a.example;0.0.0.0` and `*:80` (all refused); unparsable `StrictProduction` `1`/`yes`/`ture` (all strict); `AllowInsecureTransport` with database host `db.example`, unset or `127.0.0.1.evil.example` (refused) and `127.0.0.1`/`localhost` (allowed). The end-to-end probe was a strict host with `AllowedHosts=0.0.0.0` or `[::]`, which now refuses to start and names `AllowedHosts`.
  - `scripts/test-pg/run-isolated.sh "$PWD" --build --filter "Attachment|LedgerReport|SecurityHardeningApi|ExportGateEndpoint"`: 78/78 passed (subset only, not a full-suite verification).
  - Four mutations, applied together and then reverted, each killed:
    - (a) `RefuseLink` as a no-op: 4 unit tests fail, including the new Quarantine test.
    - (b) per-user concurrency removed and the per-minute rate disabled: 3 ExportGate unit tests fail, and the PG endpoint rate test fails.
    - (c) guard lenient (only `*` refused): 7 ProductionConfigGuard cases fail, including the end-to-end test.
    - (d) slot never released in `ExportAsync`: PG `ExportGateEndpointTests.A_slot_is_released_after_every_successful_and_every_refused_export` fails. This mutation survived in review 1.
  - The probe files were deleted and the worktree is clean.
* **Findings:** all three Medium findings are closed; L-1, L-2, L-3, L-5 and L-6 are closed; L-4 is accepted as documented; one new Low (L-7, registry bookkeeping). Details:
  - **M-1 closed.** Entries are now resolved with `HostString.FromUriComponent(e).Host`. `*`, `[::]`, `0.0.0.0` and `*.` are refused, with or without a port. Both my probes and the author's end-to-end test (`Host: evil.example` is answered with 400 for exact hosts, and every wildcard form refuses to start) pass.
  - **M-2 closed.** `Quarantine` calls `RefuseLink` after creating root, `_quarantine` and the company folder. My three-level probe passes, and the author's test kills the no-op mutation.
  - **M-3 closed.** `ExportGateEndpointTests` (3 PG tests) checks:
    - 429 `export_busy` with `Retry-After: 5`;
    - 429 `export_rate_limited` with `Retry-After` between 1 and 60;
    - that the slot is released after successful and after refused (404 build) exports;
    - that JSON report reads are not gated.

    It kills the never-release mutation. Cancellation is not tested. I judge that acceptable: the slot is held by `using var` across every await in `ExportAsync`, so an `OperationCanceledException` from `build()`, the identity read or the renderer unwinds through the same dispose as a refused build, and the refused-build path is proven. Recorded as a NOT VERIFIED item, not a finding.
  - **L-1 closed.** Strict mode now also refuses:
    - `Backup:UnencryptedDevTestOnly` (any value);
    - `Attachments:Scanner:AllowRemoteHost` unless it is explicitly false;
    - `AllowInsecureTransport` unless `Hasm:Database:Host` is `localhost` or a loopback IP. An unset or look-alike host is refused, as my probe confirmed.
  - **L-2 closed.** The E4-SEC-1 row (the MSI writes `AllowedHosts` and no refused opt-out) and the E4-SEC-2 row (`upgrade-hasm.ps1` sets it when a preview is converted to a service) are in `PHASE-4.5-E4-INSTALLER-LAYOUT.md`. This does not block release, because no installation runs in service mode today.
  - **L-3 closed.** Any non-empty `StrictProduction` value that is not an explicit `false` turns strict mode on, and an unparsable value is additionally reported as an error.
  - **L-4 accepted (unchanged).** The slot is released before the response streams; the temp-file residency is bounded by the per-minute rate.
  - **L-5 closed.** The decision is now D-567, used only on this branch. D-561 remains on the 4.2-s1, 4.2-l2, 4.2-l3a, licensing-architecture and licensing-azure branches, which is their own concern.
  - **L-6 closed.**
    - D-567 now says that the deployment-guide header form is to be written by the E4 installer slice.
    - The owner package at 70ddbe8e says "implemented ... unmerged until its review and CI gates pass".
    - The UI batch at 0fa9dd1c counts 14 (A) items, 31 in total, with A14 in wave 1.
  - **L-7 Low (new, bookkeeping, open until batch assembly).** The new PG class `ExportGateEndpointTests` (3 tests) has no line in the PostgreSQL expected-count registry of `.github/workflows/backend.yml` (0 occurrences). The full-suite per-class check in CI will refuse an unregistered class. At batch assembly, add `"ExportGateEndpointTests": 3` and recompute the header total under DP-02 (`docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7), then check it against actual discovery. This is not a weakening: it adds a count.
  - Untrusted-text check: no instruction-like text addressed to the reviewer in the new commit or documents.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** five items:
  - Native Windows: junctions and a service-mode start with the guard (no Windows host).
  - The full PostgreSQL suite and the registry check: only the named subsets ran, and the registry line is still missing (L-7).
  - Hosted CI: no PR exists.
  - Cancellation of an in-flight export at the HTTP level (code reasoning only, see M-3).
  - Behaviour under real parallel load.
* **Verdict:** approve

Fit to batch: yes, provided the batch assembly adds the DP-02 registry line for `ExportGateEndpointTests` (3) and the usual exact-head CI and merge gates then pass on the batch head.

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect (start-up guard, export admission control, attachment storage, tests and documentation only).
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable (no UI effect).
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable (no UI effect).
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable (no UI effect).
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source review, .NET unit and Api tests, and PostgreSQL subset; native Windows NOT VERIFIED.
* **Design verdict:** no UI effect; the client mapping (AR/EN) of `export_busy` and `export_rate_limited` belongs to the frontend track when it maps them.
