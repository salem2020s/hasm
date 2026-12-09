# Rust (Tauri) dependency audit report, 2026-12-09

Status: read-only local report (backlog item C-5, report part). No workflow, policy JSON, `tools/verify/**` or dependency change is made by this document. Advisory data is a snapshot of 2026-12-09 and ages quickly.

## 1. Scope and manifests

- Only one Rust workspace exists: `src/desktop/src-tauri/Cargo.toml` with `Cargo.lock` (lock version 4, committed).
- Package `hasm-desktop` 0.0.0, edition 2021, `publish = false`, lib crate types `staticlib`, `cdylib`, `rlib`.
- Direct dependencies: `tauri` 2 (features: none; resolved 2.12.5); build-dependency `tauri-build` 2 (resolved 2.7.4). No Tauri plugins (`tauri-plugin-*` crates are absent from the lock file); `tauri.conf.json` has no `plugins` section; one capability file `capabilities/default.json`.
- `Cargo.lock` holds 404 crates (cargo-audit: "404 crate dependencies"). Toolchain used: cargo 1.97.0.

## 2. Existing CI coverage

`.github/workflows/verification.yml` (around lines 90-110) runs `npm audit` for the frontend and desktop npm packages, the dependency-audit policy, and `dotnet list package --vulnerable --include-transitive`. No step audits `Cargo.lock`.

## 3. Advisory check result (executed)

Tool: `cargo-audit` 0.23.0 (installed with `cargo install cargo-audit --locked`). The RustSec database (`https://github.com/RustSec/advisory-db.git`, 1630 advisories, last updated 2026-12-09) and the crates.io index were fetched through the sandbox proxy without any TLS or proxy workaround. Command: `cargo audit` in `src/desktop/src-tauri`. Exit code 1: 5 vulnerabilities, 7 warnings. All findings are transitive (pulled in by `tauri`, `tauri-runtime`, `wry`, `tao` and similar); none is a direct dependency.

### Vulnerabilities (fail the audit)

| Advisory | Crate | Locked | Patched | Severity | Title |
|---|---|---|---|---|---|
| RUSTSEC-2026-0594 | cookie | 0.18.2 | >=0.18.3 | 6.5 medium (CVSS:3.1 AV:N/AC:H/PR:N/UI:N/S:U/C:L/I:H/A:N) | Private cookie nonces can repeat in processes that fork (used by tauri, tauri-runtime, wry) |
| RUSTSEC-2026-0650 | serde_json | 1.0.154 | >=1.0.157 | not rated | Parsing Value from untrusted input can overflow stack |
| RUSTSEC-2026-0659 | serde_json | 1.0.154 | >=1.0.156 | not rated | Deserialization of bool in a map key can produce non-UTF-8 error message |
| RUSTSEC-2026-0649 | serde_json | 1.0.154 | >=1.0.157 | not rated | Deserializing RawValue from Map skips JSON validation |
| RUSTSEC-2026-0592 | url | 2.5.8 | >=2.5.9 | not rated | Stack overflow in `Url::origin()` on nested `blob:` URLs |

Severity is "not rated" where RustSec gives no CVSS; this report does not invent one. All have patched versions available; a `cargo update -p <crate>` of the lock file would likely resolve them (not tried here: this task makes no dependency change). Whether the vulnerable code paths are reachable from the HASM shell (UI only, no database access) is NOT ASSESSED.

### Warnings (informational, "allowed warnings")

- Unmaintained: chrono 0.4.45 (RUSTSEC-2026-0543), proc-macro-error 1.0.4 (RUSTSEC-2024-0370); no fixed upgrade.
- Unsound: glib 0.18.5 (RUSTSEC-2024-0429, patched >=0.20.0; GTK3 stack of the Linux build, not part of the Windows target).
- Yanked: pin-project-lite 0.2.17, serde 1.0.229, serde_core 1.0.229, serde_derive 1.0.229.

Platform note: the audit reads the whole lock file, which includes Linux/macOS-only crates (for example glib) that are not compiled into the Windows desktop build; a CI policy can optionally restrict by target.

## 4. Proposal: future CI step (NOT implemented)

A dedicated, independently reviewed CI-change PR. If it edits `.github/workflows/verification.yml`, `.github/required-checks.json` or `tools/verify/**`, it is protected and needs the owner's explicit instruction recorded in the same conversation, plus the `ci-change-approved` label applied by the owner. Existing checks stay; nothing is weakened.

- Tool: `cargo-audit` (RustSec) or `cargo-deny` (adds license and source policy); recommendation: start with `cargo-audit`, consider `cargo-deny` later.
- Version pinning: install with `cargo install cargo-audit --locked --version 0.23.0` (or a pinned prebuilt binary with checksum); build takes about 4 minutes cold, so use a cache of `~/.cargo/bin` keyed on the version. Pin the action or toolchain by SHA as the other workflow steps do.
- Advisory DB: fetch fresh on every run (the value of the check is the current database); do not cache it across runs. Use `--deny warnings` only after the baseline is clean.
- Failure policy: fail on any vulnerability (cargo-audit default exit code 1), consistent with the `npm audit` and NuGet steps; warnings (unmaintained, unsound, yanked) reported but non-blocking at first. Accepted exceptions go in a reviewed `audit.toml` (`[advisories] ignore`) with an id, reason and expiry date, not in the workflow.
- Because the DB changes daily, a PR can fail for an advisory it did not introduce: add a scheduled (weekly) run in addition to the path-filtered PR run (`src/desktop/src-tauri/Cargo.*`), and make the check a required one only if the owner accepts that trade-off. Do not leave a required status pending when the path filter skips it.
- Prerequisite: first clear the five vulnerabilities in section 3 (lock file update in a separate dependency PR) so the new gate starts green; the Tauri compile check must pass after the update.
- Optional: Dependabot or Renovate for `cargo` in `src/desktop/src-tauri` (separate decision).

## 5. Not verified

- Reachability and real-world impact of the listed advisories in HASM.
- That `cargo update` clears all five without breaking the Tauri build (not attempted).
- Windows-only dependency subset (`cargo audit` was run on the whole lock file on Linux).
- Time cost and cache behaviour of the proposed step on GitHub-hosted runners.
