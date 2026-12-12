# Phase 4.7 and 5.x readiness (2026-12-12)

Base: `origin/main` c8e69ec0. Branch `feature/4.7-5x-local`. Local engineering, documentation and protected-diff preparation only: no code behaviour, migration, owner decision or protected file was changed or applied. Eligibility test: implementable now without new SQL/migration, without an open owner decision, without a protected-file change and without inventing accounting rules.

## 1. Per-phase eligibility

| Phase | Slice | Eligible now? | Exact blocker / result |
|---|---|---|---|
| 4.7 | S0 contract design | Already done | Plan in `docs/PHASE-4.7.md` (contract, conflict codes, threat model). Nothing new to write. |
| 4.7 | S1 backend idempotent draft create/update, invariant tests | NO | Only `ImportEndpoints` uses an `Idempotency-Key` today; a server idempotency/revision store for eligible document types needs a company migration (`docs/PHASE-4.7.md` S1: "if a revision column is missing it is a company migration, Class B", allocated in `docs/INTEGRATION-STATUS.md`) and the eligible-type list needs owner question 4.7-Q1. No-ledger/no-stock tests of existing online draft endpoints are already part of the 3.13 and 3.17 suites; a duplicate would be assertion-by-copy, not new coverage. |
| 4.7 | S2 `drafts/validate` dry run, `drafts/eligible-types` | NO | Depends on 4.7-Q1 (OPEN, owner-reserved business scope) and on 3.17 completion (prerequisite is "In progress"). |
| 4.7 | S3/S4 Tauri adapter and shared React logic | NO (not this track) | Codex track (D-461), needs S0/S2 contract and a `docs/COORDINATION.md` reservation of `src-tauri/`. |
| 4.7 | S5 evidence | NO | Last; needs S1-S4. |
| 5.1 | Reference environment, reference data, 60-minute load, P95 | NO | Prerequisites 4.7, 4.8, 3.17 and others not complete; the measurement needs a reference environment (not available in this session); anything not run stays NOT VERIFIED. Harness stage 1 and the PKG-PERF-00 baseline exist (`tools/loadtest`); `tools/**` is not a protected path, but extending scenarios for unfinished modules would test endpoints that do not exist yet. |
| 5.2 | SA-01/02/03, SA-06..SA-12 | Done (PR #746) | Independent security review still open. |
| 5.2 | SA-04 pin Actions to SHA | Prepared as protected diff only | `.github/workflows/*` and `tools/verify/**` are protected; owner authorization plus label `ci-change-approved` needed. Diff: `docs/protected-diffs/sa04-pin-actions-to-sha.patch`. |
| 5.2 | SA-05 Rust advisory scan, Dependabot | Prepared as protected diff only | New workflow plus `.github/dependabot.yml`; owner decision C/M6 and CI change control. Diff: `docs/protected-diffs/sa05-rust-audit-and-dependabot.patch`. |
| 5.2 | SA-08 (Web CSP / frame-ancestors) | NO | Frontend/hosting requirement A14 (UI track) and E4 installer deployment guide. |
| 5.2 | Independent security review of hardening 1+2 | NO (not this agent) | Needs a separate reviewing agent (Opus for security), never self-review. |
| 5.3 | Final validation and acceptance | NO | Prerequisites 5.1, 5.2, 4.7, 4.8 and 3.x incomplete; "Accepted" is reserved to the owner/release process; Critical risk; no invented checklist. `docs/RELEASE1-ACCEPTANCE.md` already exists. |
| 5.4+ | | n/a | Not in the roadmap data (`hasm-query phase 5.4` not found). |

Result: no eligible code or test slice exists for 4.7, 5.1 or 5.3 without a migration, an open owner decision (4.7-Q1, 4.7-Q2) or an incomplete prerequisite. The only remaining actionable items are the two protected diffs below. No assertion-free or invented tests were added.

## 2. Protected diffs prepared (NOT applied)

Authorization request: the owner already approved SA-04/SA-05 in principle (`docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`: "final protected diffs need SEPARATE authorization"). This is that request. Applying needs the owner's explicit instruction and label `ci-change-approved`; nothing was applied.

### 2.1 `docs/protected-diffs/sa04-pin-actions-to-sha.patch`
* Every `uses:` in all `.github/workflows/*.yml` pinned to a full 40-character commit SHA with the tag in a trailing comment (23 files: 18 workflows plus the `tools/verify` pieces below). SHAs resolved with `git ls-remote` on 2026-12-12: checkout v4 `11d5960a`, setup-node v4 `49933ea5`, upload-artifact v4 `ea165f8d`, download-artifact v4 `d3f86a10`, setup-dotnet v4 `67a3573c`, rust-toolchain `stable` branch `e3de266d`, `master` branch `d915a31d`. Moving tags: re-resolve on apply day (`git apply --check` first).
* `tools/verify/ci-guard.js`, `tools/verify/golden/backend-pg-jobs.tpl` and the guard tests textually pinned `@v4`; they are updated in the same diff (the guard now requires the pinned checkout/setup-node SHAs and tolerates the trailing tag comment). `tools/verify/tests/known-gaps.test.js` pins the SHA-256 of `ui-geometry.yml`; the new hash is updated in the same diff.
* Verified locally on the patched tree: `node --test tools/verify/tests/*.test.js` (see section 3 for counts); `git apply --check` clean on `c8e69ec0`. NOT verified: hosted run of every workflow with the new SHAs (risk: a wrong SHA breaks a workflow; mitigation: all workflows run on the authorization PR). `ci-guard.js` itself reports the protected-file flag as missing, as expected without the owner approval.
* Rust toolchain note: `@stable` pinned to the branch head: its `toolchain` input default stays `stable`; the `@master` users pass `toolchain: 1.90.0`.

### 2.2 `docs/protected-diffs/sa05-rust-audit-and-dependabot.patch`
* New workflow `.github/workflows/rust-audit.yml` (path-filtered on `src/desktop/src-tauri/Cargo.*` plus a weekly schedule; `cargo-audit` 0.23.0 pinned; contents: read) and `.github/dependabot.yml` (github-actions, weekly).
* NOT included, by design: registration of `rust-audit` in `.github/required-checks.json` (to be added only after its first green run so no required status stays pending; path filter must mirror the workflow's), and `cargo-deny`. Lock state at 2026-12-11: cookie 0.18.3, serde_json 1.0.157, url 2.5.9; expected exit 0 but NOT RE-RUN here (no `cargo-audit` installed in this session; no network DB fetch executed). Demonstrating failure on a throwaway lock with a known-vulnerable crate is required in the authorization PR.
* The scheduled run can fail for an advisory not introduced by a PR: do not make it required without that trade-off being accepted (see `docs/SECURITY-RUST-DEPENDENCY-AUDIT-2026-12-09.md` section 4).

## 3. Tests run
* `node --test tools/verify/tests/*.test.js` on a tree with the SA-04 patch applied (then reverted): 235 tests, 234 pass, 0 fail, 1 skipped. Without the guard/golden/hash adjustments inside the patch, 3 of them fail (that is why the patch includes `tools/verify`).
* `scripts/ops/local-ci.sh --only backend-build-test,errorcodes-parity,docs-traceability,secret-scan` on this branch (docs and patch files only): all four PASS (backend: Infrastructure 4315, Api 435, Database.IntegrationTests 73 passed with 2988 PG tests skipped (PG not run; not claimed), 0 failed).
* NOT run: PostgreSQL classes (none added), hosted CI, workflows with pinned SHAs, `cargo audit`.
