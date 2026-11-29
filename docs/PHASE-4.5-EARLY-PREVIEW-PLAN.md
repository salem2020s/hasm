# Phase 4.5 early-preview sequencing plan (INTERNAL PREVIEW, not production)

Status: TEAM PROPOSAL / execution-sequence note, 2026-11-29. It changes **no** phase identifier, scope, prerequisite, acceptance criterion or Definition of Done of `docs/ROADMAP.md`; Phase 4.5 (prerequisites 4.1, 4.4) stays at its original position and is **not** started as a phase. Origin: owner request of 2026-11-29 (conversation of that date; to be recorded once in the owner-decision register of `docs/INTEGRATION-STATUS.md` at the next handoff refresh) to bring forward only genuinely dependency-ready, independent installation tasks, with the instruction that critical-path development, architectural correctness and roadmap integrity win over early installer testing. Everything delivered under this plan is labelled **INTERNAL PREVIEW, NOT PRODUCTION-READY**.

## 1. Dependency analysis of the requested components

Test per component: (a) technical, (b) architectural, (c) security, (d) business/licensing dependency on an unfinished phase; (e) rework risk if done now.

| # | Component | Depends on unfinished work? | Decision |
|---|---|---|---|
| E1 | Backend self-contained win-x64 publish profile + CI packaging check (no SDK/Node/Git/VS/OpenSSL on target) | No. Pure build configuration; no schema, identity or accounting change. | **Bring forward** (slice P45-E1) |
| E2 | Backend as Windows Service (service host integration, config-file Kestrel endpoint and certificate binding, logging to a protected directory) | No for hosting itself. Must not decide key custody or identity behaviour. | **Bring forward** (slice P45-E2), inert unless started as a service |
| E3 | Existing compatible PostgreSQL: read-only preflight (server version, reachability, TLS mode, required roles/privileges, and an empty target database or one whose applied migration set is a prefix of the shipped set; credentials are never logged or echoed) as a `Hasm.Admin` command | No migration, no schema change; reuses existing admin tooling. | **Bring forward** (slice P45-E3), read-only |
| E4 | Installer technology and layout decision (bundle format, install/data/log directory split, service account, ACLs, uninstall data preservation rules) | Architectural; blocks every later installer slice. | **Bring forward as decision document** (this PR) |
| E5 | Secure generation/storage of keys and credentials | Key custody sits on the protected key ring that **Phase 4.1 (D-240..D-247)** hardens (IdentityAnchor, maintenance window, rotation). Implementing a storage scheme now risks rework. | **Design only now**; implementation stays in 4.1/4.5 |
| E6 | Integrated install/config wizard (DB init, migrations, first administrator, company, TLS, desktop connectivity) | Needs E1-E5 plus 4.1 (first-administrator/MFA policy, named security operator for a real installation) and the run-time backend-address design. | **Defer** to its roadmap position (behind 4.1 and 4.4, its stated prerequisites; a licence step additionally depends on 4.2, see E8); a documented manual sequence (WINDOWS-PREVIEW.md) remains the preview path |
| E7 | PostgreSQL installation by the installer | Needs E4 (bundle format), a pinned and hardened PostgreSQL build and licence/redistribution review; upgrade path needs 4.3/4.4. | **Defer** (installer-bundled PG); external/existing PG via E3 first |
| E8 | Licensing / Trial step in the wizard (licensing is Phase 4.2 scope, not a 4.5 deliverable; 4.5 does not list 4.2 as a prerequisite) | A Trial/licence step cannot exist before **Phase 4.2 (prerequisite 3.17)** is built; the Trial counter is wired to the 3.13 hook. | **Not part of any early slice**; no placeholder, no bypass. Whether the 4.5 wizard must include licence activation, and so whether 4.2 is a missing 4.5 prerequisite, is reported to the owner as an open question in the consolidated review package; the roadmap is not changed here. |
| E9 | Signed packages, update, rollback, upgrade tests | **Phase 4.4 (prerequisite 4.3 backup)**; code-signing certificate is an owner matter. | **Stay at original position** |
| E10 | Desktop first-run backend address dialog | Changes the build-time CSP `connect-src` model: a security design (Tauri allow-list vs runtime address). | **Design in E4 now**, implement after E6 decision |
| E11 | Safe uninstall preserving databases, attachments and recovery material | Needs E4 layout; recovery material definition belongs to 4.3. | **Rules in E4 now**; implementation with the installer |

## 2. Honest outcome for the two requested test scenarios

* Scenario 1 (clean Windows 11 VM) and scenario 2 (VM with existing PostgreSQL): after E1-E3 the **backend can run self-contained as a service** and **an existing PostgreSQL can be checked**; the remaining steps (database initialization, administrator and company creation, certificate, desktop address) still use the documented `Hasm.Admin` sequence from `docs/WINDOWS-PREVIEW.md`, not a wizard. A single-click integrated installer needs E6-E7 and is **not** available before its dependencies; this is stated rather than faked. No scenario is reported as passed until executed on a VM (NOT VERIFIED until then).
* Nothing here bypasses authentication, RBAC, licensing, audit or database integrity; no step weakens a safeguard to shorten the path.

## 3. Sequencing and cost control

* Order: E4 document (this PR) -> E1 -> E2 -> E3 (each a small independent PR with independent review; E2 and any key/ACL handling reviewed by an Opus security reviewer). No migrations, so no migration-queue contact.
* Capacity: the three-agent cap (Lead + 2) is unchanged; these slices use at most one implementer slot, only when a slot is free, and **never ahead of an accounting critical-path task that is ready** (S3d, 3.14 posting path, 3.15 slices). If it would delay the critical path or raise overall cost, the slice waits at its original position.
* Deployment models: Windows all-in-one/standalone (prioritised for preview), central on-prem server and split backend/PostgreSQL all remain in the architecture; E1-E3 are model-neutral (self-contained backend, service host, external-PostgreSQL preflight serve all three).

## 4. Installer architecture proposal (E4, PROVISIONAL)

* **Directory split:** program files (read-only, replaced on upgrade) / `%ProgramData%\Hasm\config` (settings, ACL: SYSTEM + service account + Administrators) / `%ProgramData%\Hasm\secrets` (keys, ACL restricted to the service account, never in the program directory, never in logs) / `%ProgramData%\Hasm\data` (attachments, local PostgreSQL data when bundled) / `%ProgramData%\Hasm\logs` (redacted). Uninstall removes only program files and the service registration; config, secrets, data, databases and recovery material are preserved by default, and removal is an explicit, separately confirmed, documented step.
* **Service identity:** a dedicated low-privilege service account (virtual service account `NT SERVICE\HasmBackend` preferred), no interactive logon, no local administrator.
* **TLS:** the backend binds HTTPS only; certificate from the Windows certificate store by thumbprint or a protected PFX path in the secrets directory; no certificate or private key is generated silently with a blank password; development CA stays test-only.
* **Bundle format:** to be decided by a short comparison (NSIS bundle extending the existing Tauri NSIS flow vs WiX/MSI for service and ACL handling); recorded in `docs/DECISIONS.md` as a TEAM decision when E1 is built. Not decided here to avoid anticipating signing and update (4.4) requirements.
* **Runtime backend address (E10):** candidates are a signed-config file read by the desktop shell with a Rust-side origin allow-list, or build-time only; the choice must keep the CSP `connect-src` tight. Owner-visible only if it relaxes the CSP.

## 5. What stays untouched

Phase identifiers, acceptance criteria, definitions of done, the Phase 4.5/4.6 prerequisites, Phase 4.1/4.2/4.4 scope, `docs/WINDOWS-PREVIEW.md` gap table (the early slices reduce rows only when actually delivered and reviewed), and every protected file.
