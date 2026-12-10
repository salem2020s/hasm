# Phase 4.5 E4: installer technology and layout decision (design only; E10 and E11 rules included)

Status: DESIGN DOCUMENT. No code, no workflow, no protected file is changed. Nothing here has been built or executed on Windows: every behaviour below that concerns a real Windows installation is NOT VERIFIED. Recommended choices are routine technical decisions under D-048 (recorded as D-531 in `docs/DECISIONS.md`); every item marked **OWNER-RESERVED** is deliberately not decided. This document refines section 4 of `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` (E4, E10, E11) and does not change Phase 4.5 acceptance criteria.

Sources read: `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md`, `docs/WINDOWS-STANDALONE-PREVIEW.md` (E1, delivered), `src/backend/Hasm.Api/Hosting/WindowsServiceHost.cs` (E2, delivered, inert outside the Service Control Manager), `src/backend/Hasm.Infrastructure/Installer/PostgresPreflight.cs` and `Hasm.Admin postgres-preflight` (E3, delivered, read-only), `docs/WINDOWS-PREVIEW.md`, `docs/WINDOWS-UPGRADE-PREVIEW.md`, `scripts/windows-preview/**`, `docs/QA/design-enhancement/revision-6/INSTALLER-LANGUAGE-PLAN.md`, `docs/PHASE-4.4.md` (D-171..D-178, D-231..D-233), D-273 and OWNER-2026-11-29-CONSOLIDATED in `docs/INTEGRATION-STATUS.md`, and the reservations in `docs/COORDINATION.md`. A search of `origin/main` (E4, "installer layout", `docs/PHASE-4.5*`) found only the plan document above; no equivalent decision exists.

## 1. Inputs that are already fixed (not re-decided here)

* E1: the backend (`Hasm.Api`) and `Hasm.Admin` are published self-contained win-x64, not trimmed, not single-file, no PDBs, with `manifest.sha256`; the target needs no SDK, Node, Git or OpenSSL.
* E2: service mode reads `Hasm:Service` (`ServiceName` default `HASM`, `LogDirectory`) plus the standard Kestrel `Endpoints` configuration; it fails closed on an insecure or missing setting and refuses a log directory whose ACL lets anyone other than SYSTEM, Administrators, TrustedInstaller or the service account write. It makes no key-custody or identity decision.
* E3: `postgres-preflight` is read-only and never prints credentials, hosts or database names.
* The desktop client is the existing Tauri 2 shell with `bundle.targets = ["nsis"]`; its `connect-src` allows `https://localhost:7241` only (a build-time model).
* D-171/D-172: an update is a signed `.hup` ZIP carrying `payload/<platform>/` (backend, admin tool, Web bundle) and optionally `desktop/<platform>/` (the separately signed desktop installer); nothing is executed before the whole package is verified. D-231: the update-signing key is a dedicated publisher key under offline custody. D-232: a production update needs a named MFA-verified administrator plus independent approval. D-233: version entitlement is implemented in Phase 4.2, never by disabling an owned version.
* D-273 (OWNER-2026-11-29-CONSOLIDATED item 5): the final wizard must support licensing (keyless Trial initialization, commercial activation, perpetual and subscription models, secure online and offline workflows); Phase 4.2 is a prerequisite of the licensing-dependent portions only.

## 2. Two separate artifacts

| Artifact | Contents | Who installs it |
|---|---|---|
| **Server bundle** (backend host) | `backend/` (Hasm.Api), `admin/` (Hasm.Admin), the Web bundle, `manifest.sha256`, a bundle manifest, service-registration and ACL logic | an Administrator, once per host (all-in-one Windows, central on-prem server, split backend/PostgreSQL host) |
| **Desktop client installer** | the Tauri shell with the shared frontend | per machine or per user; carries no database, no secrets, no service |

Keeping them apart preserves the three deployment models of the plan (E1-E3 stay model-neutral) and means the desktop installer never needs elevation to touch data or keys. The update package of Phase 4.4 already models them as separate payloads (`payload/` and `desktop/`), so this split matches the verifier.

## 3. Installer technology: options and recommendation

Options for the **server bundle** (the desktop client stays on the existing Tauri NSIS flow in every option):

| Option | Service and ACL handling | Upgrade / uninstall / rollback | Signing and update fit (4.4) | Cost and risk |
|---|---|---|---|---|
| A. NSIS script (extend the Tauri NSIS flow) | scriptable only through plugins or by shelling out to PowerShell; ACL and service logic is hand-written and hard to unit test | no native transactional rollback; uninstall logic is custom | signed as one exe | lowest tooling cost, weakest guarantees for a service and protected ACLs |
| B. WiX v4 / MSI (Windows Installer) | native service install/control, per-machine scope, repair (directory ACLs are applied by custom actions, section 4) | transactional install with automatic rollback of a failed install, major-upgrade semantics, standard uninstall that removes only components the package owns, enterprise (Group Policy) deployment | MSI is Authenticode-signable; the update package can carry the MSI or the plain published files | new tool in the repository (needs the .NET SDK the build machine already has); MSI UI is limited, so a guided wizard (E6) is a separate bootstrapper |
| C. MSIX | service and ProgramData ACL control is restricted by package containment | strict model, no arbitrary ACL on ProgramData | store/sideload signing rules | poor fit for a service that owns protected directories |
| D. Plain published folder plus `Hasm.Admin` install commands (no installer) | the admin tool registers the service and applies ACLs | custom everything | simplest to verify in a signed `.hup` | no uninstall integration, no Programs and Features entry; stays the documented preview path |

**RECOMMENDED: B for the server bundle** (WiX v4 MSI, per-machine, x64), with the existing Tauri NSIS flow kept for the desktop client and an optional later bootstrapper (E6) that only orchestrates (language, deployment model, PostgreSQL preflight, wizard steps) and calls the MSI and `Hasm.Admin`. Rationale: service registration, directory rollback of a failed install (file and service changes only; ACL custom actions need their own fail-safe, section 4), safe uninstall (an MSI removes only what it installed, which matches the preservation rules of section 6), repair and enterprise deployment are native MSI features and are the highest-risk parts of this installer; hand-writing them in NSIS script is the less safe path. Caveats: a new build dependency; MSI dialogs cannot host the Revision 6 application-language and licensing steps, so those stay in the first-run flow or the E6 bootstrapper (consistent with `INSTALLER-LANGUAGE-PLAN.md` section 3); Arabic wizard text through MSI localization is NOT VERIFIED. **Supply-chain rules for the first MSI slice (WiX is a new build dependency, so it goes through the repository dependency gate, not "owner only to object"):** the slice pins an exact WiX version (no floating range) with a lock or hash recorded in the repository; states how CI and a hosted Windows runner fetch it (package source, offline or cached path, integrity check of the fetched toolset) without any new secret; records the WiX licence (open-source, to be confirmed against the pinned version) and that it is a build-time tool only (nothing from it is redistributed inside the installed product unless the licence permits); and passes the dependency and licence review gates before merge. Any workflow addition remains an owner-instructed protected change.

Option D stays valid as the preview and as a scripted path and is the fallback if B proves unsuitable. The choice is reversible before any release because no installer has shipped and no migration is involved.

## 4. Directory split, service account and ACLs

Program files are replaced on upgrade; everything else survives it. Paths are defaults and are configurable (a separate data drive is expected at larger sites); no path is hard-coded into the program image.

| Area | Default location | Contents | ACL (least privilege) |
|---|---|---|---|
| Program | `%ProgramFiles%\HASM\` (`backend\`, `admin\`, `web\`, manifest) | published files only | read and execute for the service account and Users; write only for SYSTEM, Administrators, TrustedInstaller; never written at run time |
| Config | `%ProgramData%\HASM\config\` | operator settings (Kestrel endpoint, `Hasm:Service`, connection settings without secrets) | SYSTEM and Administrators full; service account read; no other principal |
| Secrets | `%ProgramData%\HASM\secrets\` | key ring material, protected credentials, TLS PFX if file-based | service account, SYSTEM, Administrators only; Users, Authenticated Users and Everyone get no access; never in the program directory, never logged |
| Data | `%ProgramData%\HASM\data\` | attachments, the update state directory (`Hasm__Update__StateDirectory`); local PostgreSQL data only if E7 later bundles it | SYSTEM and Administrators full; service account modify on the attachment tree |
| Logs | `%ProgramData%\HASM\logs\` | redacted logs | the rule E2 already enforces (only SYSTEM, Administrators, TrustedInstaller and the service account may write; owner SYSTEM or Administrators); no reparse points on the path |
| Backups (4.3) | operator-chosen, not under program files | backup artifacts | defined by Phase 4.3, not here |

* **MSI component rules (binding for the MSI slice):** only the Program area is made of MSI components (files, service definition, shortcuts). The config, secrets, data, logs and database locations are NEVER MSI components, never in the file table, never targets of removal, rollback cleanup or "remove on uninstall" actions, so Windows Installer can neither delete nor overwrite their contents; their directories are created and verified by the installer logic described next.
* **ACL application, verification and refusals are custom actions, not declarative MSI behaviour.** Applying and verifying ACLs, the reparse-point refusal and the foreign-content check are custom actions (or `Hasm.Admin` calls) and therefore are not covered by MSI's automatic rollback of file and service changes. Each needs its own fail-safe: it runs before any secret or data is written and aborts the install on failure; it is idempotent (safe to re-run); it records what it created in a journal so a failed install removes only directories this run created that are still empty and untouched (never a pre-existing directory or any content); on any uncertainty it fails closed (the service stays unregistered or not started) rather than leaving a weaker ACL; it never widens an ACL to recover; and its rollback and its re-run are covered by tests (section 10).
* **Stable identity:** the virtual service account has a stable SID derived from the service name; if `ServiceName` changes or a different account is configured, the new principal gets NO access until an administrator re-grants it explicitly; the installer never widens an ACL (for example to Users or Everyone) to make a changed identity work.
* **Service identity:** a virtual service account `NT SERVICE\HASM` (service name from `Hasm:Service`), no interactive logon, not an Administrator. A managed or domain account is accepted where a site needs integrated authentication to a remote PostgreSQL; the installer never creates one. The service gets only the rights in the table plus "log on as a service" and never owns program files.
* **Order of operations:** create the directory, break inheritance, set ACLs, verify the effective ACL (the same allow-list check as E2), only then write into it; a failure aborts the install before any secret exists. A reparse point on any ancestor refuses the install (as `setup-test-environment.ps1` already does for its work directory).
* **TLS:** HTTPS only, certificate by store thumbprint or a protected PFX in `secrets\`; no silent generation with a blank password; the development CA stays test-only. Custody details are part of E5 (section 9).
* **Database credentials:** the installer never invents database accounts or passwords and never stores them in clear text in the program or config tree; generation and protection are E5. Until E5 is decided, the documented `Hasm.Admin` sequence in `docs/WINDOWS-PREVIEW.md` remains the path.

## 5. Install, upgrade and uninstall: what is touched and what is preserved

| Operation | Replaced or removed | Preserved, never touched |
|---|---|---|
| Fresh install | creates program, config, secrets, data, logs; registers the service (not started until configuration is valid) | n/a. "Foreign content" means anything in `data\` or `secrets\` that is not a recognizable preserved HASM data set (no matching HASM marker or manifest written by an earlier install): that is refused. A recognizable preserved set is not foreign: it triggers the reinstall rule 5 of section 6 |
| Upgrade (major-upgrade MSI, or the apply path of 4.4) | program files and the service binary path | config, secrets, data, logs, every database, attachments, key ring, license/activation material, preferences |
| Repair | missing or altered program files | everything above |
| Uninstall | program files, service registration, Programs and Features entry, shortcuts | **config, secrets, data, logs, databases, attachments, key ring, license/activation material, recovery and backup material** |
| Version rule (all operations) | the MSI never installs a different version on its own: it performs first install, or same-version repair; any other version change (upgrade or otherwise) happens only through the verified apply path of section 7; a downgrade is blocked | n/a |
| Explicit data removal | only through a separate, documented, separately confirmed administrative step; never a default, never a silent or scriptable installer switch; it states exactly what will be destroyed and needs a named administrator | n/a |

## 6. Data-preservation rules E10/E11 (binding for every later installer slice)

1. **Uninstall never deletes company data, system data, attachments, keys, license/activation material or recovery material.** There is no "remove everything" option in the installer. (E11)
2. **PostgreSQL is never uninstalled or dropped by this installer.** An external or existing PostgreSQL is only preflighted (E3). If E7 later bundles PostgreSQL, its data directory belongs to `data\` and obeys rule 1.
3. **An upgrade or repair never changes `secrets\`, `config\`, `data\` or a database** by itself; schema changes happen only through the Phase 4.4 apply procedure (backup first, journaled, no silent rollback after normal operation resumes, D-231 Q3).
4. **A failed install or upgrade leaves existing data and secrets exactly as they were** (the MSI rolls back its own file and service changes, the ACL custom actions use the fail-safe of section 4; the installer never half-writes into protected directories).
5. **Reinstall over a preserved data set** detects it, runs the E3 preflight and the migration-prefix check, and refuses rather than overwrites when the journal does not match.
6a. **Log retention:** uninstall preserves logs (rule 1 family). Retention and removal of old logs is NOT done by the installer; a documented, separately confirmed administrator procedure or a later retention follow-up (tied to the audit and retention decisions, D-496 for records) governs it. No log rotation policy is invented here.
6. **Recovery material** (what it is, where it lives, who holds it) is defined by Phase 4.3; the installer only guarantees it is never removed and lives outside program files.
7. **E10, desktop backend address (design).** The desktop shell must not accept an arbitrary address from web content at run time. Recommended design, not implemented: a first-run dialog in the shared frontend writes the address to a per-machine configuration file read by the Rust side of the Tauri shell, which validates it (https only, well-formed host and port, no credentials in the URL) and enforces an origin allow-list in Rust (command or request proxy), so the Content-Security-Policy `connect-src` stays tight and is not widened to `https:`. Build-time only (today) is the fallback and the default until E6 is decided. If a chosen design could only work by relaxing `connect-src`, that is an owner-visible security decision (**OWNER-RESERVED**) and is not made here. Implementation follows E6, in the shared frontend plus a small isolated Tauri adapter; server-side authorization is identical for Web and Tauri.

## 7. Update and rollback hooks (tied to the Phase 4.4 verifier)

* `Hasm.Admin update-verify` (PR 694, read-only; the apply path is a later slice) checks a signed package against the installed state and the live journals. The layout supplies what it and D-175 assume: a stable program directory the apply step replaces as a unit, an update state directory under `data\` for the append-only update journal, and a quiesce point (stopping and starting the service is the service adapter that D-175 assigns to 4.5).
* **Service adapter:** stop the `HASM` service, confirm no API instance runs (`api_still_running` otherwise), place the new program directory beside the old one and switch, start the service; the previous directory is kept until the update is committed. The adapter performs no authorization: a production update needs the named MFA-verified administrator plus independent approval (D-232), enforced by `Hasm.Admin`.
* **Rollback hook:** before commit, rollback switches back to the kept program directory and restores database state per D-176; the installer contributes only the directory switch-back and service restart. After business operation resumes there is no automatic rollback (D-231 Q3) and the installer offers none.
* **MSI and `.hup`:** the MSI is for first install and same-version repair only. It can never install a different version except through the verified apply path: the named MFA-verified administrator plus independent approval (D-232), the update verifier, the update journal, database schema compatibility checks (D-173) and downgrade protection (a package older than the installed version is refused). A major-upgrade MSI run by hand, outside that path, is blocked by design (the MSI checks the installed version and refuses). Routine updates use the signed `.hup` path. An MSI carried inside a `.hup` is verified (hash and signature) by the update verifier before it is run; the MSI never replaces the verifier. The exact packaging is a later slice and must be confirmed against the D-171 entry rules.
* Installer code signing (Authenticode) is separate from the update-signing key (D-231) and is an owner matter (E9); not decided here.

## 8. Keyless Trial path and licensing material (no licensing decided)

* The installer works without any license key and never blocks installation on licensing: the first start yields the keyless Trial state through the 3.13/4.2 mechanism (Trial counter, D-273). The installer neither creates, fakes nor bypasses a Trial or license; it only provides places.
* **Placement only (not format, issuer or validation):** private or activation secrets under `%ProgramData%\HASM\secrets\` (service-account-only ACL) and non-secret entitlement files for an offline import under `%ProgramData%\HASM\config\license\`. Both are inside the preserved set of section 5. The online and offline activation workflows, perpetual versus subscription entitlement, renewal, revocation and what happens when the Trial ends are **OWNER-RESERVED** and belong to Phase 4.2 (prerequisite 3.17). The wizard licensing step (E8) is not part of E4 or any early slice: no placeholder, no bypass.
* License and Trial state is shown by the shared frontend from the server (security-critical logic is never frontend-only), identically on Web and Tauri.

## 9. Key custody (E5): design-only, decision points listed, nothing decided

E5 sits on the protected key ring that Phase 4.1 (D-240..D-247) hardens. The layout only reserves `secrets\` with the ACL of section 4. OPEN decision points (not decided here; Phase 4.1 owner and the named security operator):

1. Where key ring and database credentials are held on Windows: DPAPI (machine versus service-account scope), a certificate in the Windows store, a file under `secrets\` protected by ACL only, or an external vault; which survive a host move.
2. Who generates the first secrets and when (installer, first `Hasm.Admin` run, or the operator), and how they are shown once without being logged.
3. Backup and restore of key material (relationship to Phase 4.3 recovery material and D-231 offline custody; whether keys are ever part of an ordinary backup).
4. Rotation and the Phase 4.1 maintenance window; what upgrade must do when the key ring format changes.
5. Behaviour on host migration or hardware change (re-wrapping DPAPI-protected keys).
6. TLS certificate custody (store thumbprint versus protected PFX) and renewal responsibility.
7. Whether the first administrator and first-run MFA setup may be done by the installer or only by a named security operator (4.1).

Until these are decided the installer slices are limited to layout, directories, ACL creation and verification, service registration and uninstall preservation; they create no key material.

## 10. Test plan

No workflow is edited by this document.

* **Existing coverage (unchanged):** `windows-test-package.yml`, `windows-test-smoke.yml` (hosted `windows-latest`: setup-helper unit tests, disposable PostgreSQL on a non-5432 port, hostile parent ACL case, directory ACL checks, API start over HTTPS with the test CA, sign-in smoke) and `windows-upgrade-rehearsal.yml`. They exercise the preview scripts, not an installer.
* **Pure unit tests (no Windows needed):** the ACL allow-list evaluation and path rules (present for E2) and any new path-validation helper in later slices.
* **Fail-safe tests for the custom actions:** failure injected after each custom-action step leaves pre-existing directories and contents untouched and the service unregistered or stopped; re-running is idempotent; no ACL is ever wider after a failure than before.
* **Per later slice (own PR; any workflow addition needs the owner's explicit instruction because workflows are protected):** build the MSI on a hosted Windows runner; silent install into a temporary root; assert directories and effective ACLs (secrets reachable only by SYSTEM, Administrators, service account); assert the service is registered with the intended account and does not start on an invalid configuration; upgrade over the installed version with sentinel files in `config\`, `secrets\`, `data\`, logs and assert they are byte-identical; uninstall and assert every sentinel still exists (E11); a failed-install case showing rollback leaves data untouched; a reparse-point ancestor case that must refuse; the update verifier against a built `.hup`.
* **NOT VERIFIED until done on a clean Windows VM:** Arabic RTL wizard rendering, SmartScreen and signing behaviour, an existing real PostgreSQL on a VM (scenario 2 of the plan), a real domain-account service identity, Group Policy deployment. No scenario is reported as passed before it is executed.

## 11. Open owner questions (genuinely unresolved)

1. **Installer technology:** WiX MSI for the server bundle plus Tauri NSIS for the desktop client is a routine D-048 decision; the new build dependency is governed by the dependency gate and supply-chain rules of section 3, not by an owner question. Default: proceed as recommended.
2. **Authenticode certificate** (acquisition, custody, timestamping): owner matter per E9.
3. **Key custody (E5)** decision points 1 to 7 of section 9: Phase 4.1 owner and security operator.
4. **Licensing and Trial details** (online/offline activation, perpetual/subscription, behaviour at Trial end): Phase 4.2, OWNER-RESERVED; only placement is given here.
5. **E10:** an owner decision is needed only if the chosen desktop address design would relax the CSP `connect-src`; the recommended design avoids it.
6. **Explicit data-removal step:** wording, who may authorize it, and whether it is offered at all in Release 1.
7. **Default install and data drive policy:** default is `%ProgramFiles%` and `%ProgramData%`, configurable; confirm only if a different default is wanted.

Not asked again: update-signing key custody (D-231), who applies a production update (D-232), update entitlement (D-233), and that the final wizard supports licensing (D-273).

## 12. Slices this document unblocks (none started)

**S1, layout and ACL path helper with verification tests: DELIVERED as pure code, not yet wired to any installer** (`src/backend/Hasm.Infrastructure/Installer/`: `WindowsPathRules`, `InstallLayout`, `AclPolicy` allow-list evaluator on plain-data ACEs, `PreservationRules`, and the read-only `Hasm.Admin layout-check --root <data-root> [--program-root <dir>] [--service-name N] [--service-account A] [--acl-json <file>]`; unit tests `Installer*Tests`; it makes no OS call, reads no ACL itself, writes nothing, handles no key material and decides nothing reserved to E5 or licensing). Nothing was run on Windows: effective-ACL reading, reparse-point probing and the real directory creation order stay NOT VERIFIED until the later slice that applies and reads real ACLs. Items the design is silent on, kept fail-closed and listed for the owner (S1 open questions):

1. Owner rule outside Logs: the helper requires the directory owner to be SYSTEM or Administrators (TrustedInstaller also on Program) for every area, because an owner holds WRITE_DAC implicitly; the design states it only for logs.
2. Service-account maximum on `secrets\` is Modify (never WRITE_DAC/WRITE_OWNER); `data\` requires Modify on the data root (design: "modify on the attachment tree"; narrower scoping needs the subdirectory names, not defined); `config\` read only; `logs\` Modify.
3. Minimum levels for SYSTEM and Administrators on the Program tree are Modify (design says they are the only writers).
4. CREATOR OWNER and the app-package groups (ALL APPLICATION PACKAGES, ALL RESTRICTED APP PACKAGES) that Program Files normally inherits are reported as non-compliant; whether the installer breaks inheritance on the program tree or accepts them is undecided.
5. A per-user profile directory as a root (`C:\Users\<name>\...`) is REFUSED (`user_profile_root`, `layout-check` exits 1) until the owner decides; `C:\Users\Public` is refused (`world_writable_root`).
6. The marker or manifest that makes an existing `data\` or `secrets\` a "recognizable preserved set", and what "journal matches" means, are not defined; the helper consumes them as facts (`ExistingAreaFacts`) and refuses on unknown.
7. Reparse points cannot be proven by name: the helper refuses 8.3 aliases, trailing dots and spaces, devices, streams and confusable characters, and takes reparse-point findings from a later OS probe as data.
8. Explicit data removal (question 6 above) is not offered by any helper decision: there is no input that authorises removing preserved data.
9. Data root and ancestors (E2 checks every ancestor of its log directory; section 4 says "the same allow-list check as E2"): the helper now requires an ACL snapshot of the data root (SYSTEM and Administrators Full, inheritance protected, service account and Users at most Read) and of every ancestor of the data root below the drive root (only SYSTEM, Administrators, TrustedInstaller and the service account may write; Users and Authenticated Users at most Read; only ACEs that apply to the folder itself count). The exact rights are not stated by the design, so this applies the allow-list principle. A stock `%ProgramData%` normally lets Users create folders: the helper reports it as non-compliant (fail closed); whether to accept create-folder-only for Users on an ancestor is an owner question. Ancestors of the program root are not checked.
10. Service-account SID: for `NT SERVICE\<name>` the trusted SID is derived from the service name (S-1-5-80 plus SHA-1 of the upper-case name, the documented virtual-account derivation), never read from the snapshot under evaluation; a snapshot or `--service-account-sid` that disagrees is refused. For a domain or machine account the SID must be configured with `--service-account-sid` and must be one specific account (`S-1-5-21-a-b-c-RID`, RID at least 1000); privileged account names (Administrator, Domain Admins and similar) are refused by name, and group membership needs a real SID lookup in the later slice that reads real ACLs (NOT VERIFIED on Windows, including the derivation itself against a live host).
11. The Logs rule is stricter than E2 (E2 tolerates CREATOR OWNER and a service-account owner; this helper refuses both); the data root is never removed on rollback even when this run created it and it is empty; and every write into `config\` on a fresh install (an initial settings file, `config\license\`) is refused until the MSI slice defines an explicit rule. All three are fail-closed and documented here rather than decided.
12. `PathFacts` has no defaults: an unknown probe fact (directory-ness, leaf or ancestor reparse point) refuses the decision. The installer must also act by handle opened without reparse traversal (a probe followed by a path-based delete can be raced); the pure function cannot enforce that.

Next slices: WiX MSI skeleton with service registration and preservation-first uninstall (first slice that needs a Windows CI job, so an owner instruction for the workflow); program-directory switch adapter for the 4.4 apply path; E10 design review and implementation after E6. E6, E7 and E8 stay at their roadmap positions.
