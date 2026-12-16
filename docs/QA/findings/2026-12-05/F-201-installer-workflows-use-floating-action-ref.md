# F-201: Installer-producing workflows run `dtolnay/rust-toolchain@master` (floating branch ref)

- **Finding ID:** F-201
- **Title:** Windows installer/package workflows pin the Rust version but not the action that installs it
- **Severity:** Low
- **Classification:** Improvement opportunity
- **Area:** 6 (Windows packaging / supply chain)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:** `.github/workflows/desktop-package.yml:43`, `.github/workflows/windows-test-package.yml:73`

## Evidence
```
# desktop-package.yml:42-45
      # Pinned toolchain (the repo has no rust-toolchain file or rust-version; ...
      - uses: dtolnay/rust-toolchain@master
        with:
          toolchain: 1.90.0
# windows-test-package.yml:73-75
      - uses: dtolnay/rust-toolchain@master
        with:
          toolchain: 1.90.0
```
`@master` is a moving branch of a third-party action. The toolchain version is pinned, the code that installs and configures it is not. Every other action in these workflows uses a major-version tag (`actions/checkout@v4`, etc.), none a commit SHA. These two jobs build the Tauri NSIS installer that testers run on Windows (they have `contents: read` and no secrets, which limits but does not remove the exposure: the installer content itself is produced by this job).

## Impact
A compromised or force-pushed `master` of the third-party action would execute in the job that builds the shipped installer, and builds are not reproducible across dates. Low likelihood, high consequence for a tool distributed to testers; will matter more at Phase 4.5 signing.

## Recommended action
Pin third-party actions that run in packaging jobs to a full commit SHA (with a version comment), at least `dtolnay/rust-toolchain`; consider the same for `actions/*` in the packaging workflows; optionally add a check in `tools/verify/check-qa.js`-style static verification that forbids `@master`/`@main` refs.

## Owner approval required
Workflow files `desktop-package.yml` and `windows-test-package.yml` are not in the protected-files list of CLAUDE.md (`verification.yml`, `required-checks.json`, `tools/verify/**` are); a verification rule for refs would touch `tools/verify/**` and need the owner's explicit instruction.

## Confidence
High (reference quoted from the files).

## Proposed verification tests
Static grep in CI: no `uses:` ref equal to `@master`/`@main`/`@HEAD` in `.github/workflows/*.yml`; for packaging workflows every `uses:` ref is a 40-hex SHA.

## Duplicate check
Searched INTEGRATION-STATUS.md, DECISIONS.md, OWNER-DECISION-PACKAGE-2026-12-05.md, ROADMAP.md, RESTART-HANDOFF.md and docs/review-records/CI-GATE-AUDIT-2026-12-04.md for `rust-toolchain`, `@master`, action pinning/SHA: nothing recorded. No overlapping finding in docs/QA/findings/2026-12-05/.
