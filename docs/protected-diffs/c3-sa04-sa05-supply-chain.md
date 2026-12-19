# Protected diff C-3: SA-04 (pin Actions to commit SHAs) and SA-05 (Rust advisory scan and Dependabot)

Status: PREPARED ONLY (owner directive C-3, 2026-12-13; direction approved in principle 2026-12-11). Not applied; no protected file is changed by this commit. Base: `origin/main` @ eb84fec0. Needs a SEPARATE authorization and the owner-applied `ci-change-approved` label.

| Patch | SHA-256 | `git apply --check` on main |
|---|---|---|
| `sa04-pin-actions-to-sha.patch` (unchanged from `origin/feature/4.7-5x-local` @ a2326121) | `cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50` | OK |
| `sa05-rust-audit-and-dependabot.patch` (REVISED, see finding 1) | `14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7` | OK |

## Exact files
SA-04: replaces every `uses: <action>@vN|stable|master` by the full commit SHA plus the old ref as a comment, in the 18 workflow files, `tools/verify/ci-guard.js`, `tools/verify/golden/backend-pg-jobs.tpl` and the guard tests `known-gaps.test.js`, `merge-gate-guard.test.js`, `record-reuse-guard.test.js` (their expected strings follow the pins); 125 lines changed, no step added or removed. SA-05: new `.github/dependabot.yml` (github-actions, weekly, limit 5) and new `.github/workflows/rust-audit.yml` (job `rust-audit`: `cargo audit` 0.23.0 on `src/desktop/src-tauri/Cargo.lock`, push to main, PR on the Cargo files, weekly cron).

The seven pins: checkout 11d5960a (v4), setup-node 49933ea5 (v4), setup-dotnet 67a3573c (v4), upload-artifact ea165f8d (v4), download-artifact d3f86a10 (v4), dtolnay/rust-toolchain d915a31d (master) and e3de266d (stable); full SHAs are in the patch.

## Findings of this preparation
1. SA-05 patch as previously prepared FAILS the existing test `tools/verify/tests/ci-migration.test.js` ("hosted job rust-audit is not gated by the mode"): every hosted job needs `if: ${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}`. The revised patch adds exactly that one line to job `rust-audit` (like `error-code-parity.yml`). Nothing is weakened; the test is untouched.
2. UPSTREAM PROVENANCE OF THE SEVEN SHAs IS NOT VERIFIED. The directive requires independent validation of identity (SHA resolves in the named upstream repository, is the commit of the claimed tag/branch, not a fork-only commit). This session has no GitHub API access to those repositories (HTTP 403 from the session proxy), so it could not be done and is not claimed. Commands for the independent verifier, per pin: `gh api repos/<owner>/<repo>/commits/<sha> --jq .sha` and `gh api repos/<owner>/<repo>/git/ref/tags/<tag> --jq .object.sha` (peel annotated tags), plus `gh api repos/<owner>/<repo>/compare/<sha>...<tag>`: must report identical/behind-free. `rust-toolchain@master`/`@stable` are moving branches: the owner should accept pinning them to the commit as a one-time snapshot.
3. The `cargo install cargo-audit --locked --version 0.23.0` step and toolchain 1.90.0 were not executed here; the first hosted run is the evidence. Register `rust-audit` in `.github/required-checks.json` ONLY after that green hosted run (follow-up protected PR, like error-code-parity); `ci-guard` refuses a new required job name in a new workflow in the same change.

## Not weakened
No job, step, trigger, test, count or required check is removed or relaxed; pinning only makes the referenced code immutable; Dependabot PRs go through normal review/CI; the new audit job adds a gate.

## Evidence (run locally on main with the patches applied, then reverted)
- `git apply --check` both patches: OK. After applying SA-04 + revised SA-05: `node --test tools/verify/tests/*.test.js` 235 tests, 234 pass, 0 fail (same as main; with the ORIGINAL SA-05 patch: 1 fail, finding 1); `node tools/verify/check-docs.js` passed; `node tools/verify/scan-secrets.js` passed; no remaining mutable `uses:` ref in `.github/workflows`.
- NOT RUN: hosted workflows, `ci-guard.js` with a base ref and label, Dependabot, `cargo audit`.

## Rollback
Revert the single PR (all changes are additive text/pins; reverting restores the tags). Deleting `rust-audit.yml` and `dependabot.yml` removes SA-05; if `rust-audit` was already registered as required, deregister it first in a protected PR.
