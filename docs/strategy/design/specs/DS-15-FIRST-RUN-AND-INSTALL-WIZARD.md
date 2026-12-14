# DS-15 First-run dialog and integrated install/configuration wizard content

Label: PHASE-DERIVED (`docs/QA/design-enhancement/revision-6/INSTALLER-LANGUAGE-PLAN.md` slices I-2/B, `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` E6/E10, DP-23), NEEDS FIDELITY REVIEW. Revision 6 is design input, "not approved scope" per its own plan; installer language selection needs owner approval. Tasks: T-WIN-002 (E6 wizard), T-WIN-004 (licensing step), first-run dialog. Honest limit: the NSIS/MSI pages are native installer UI and CANNOT use HASM components or tokens; this spec covers only (a) the shared-frontend first-run dialogs (Web and Tauri) and (b) the content/flow contract an installer or bootstrapper page must follow.

## 1. First-run language step (shared frontend, before sign-in, once)
Bounded dialog (no navigation shell). Contents: application languages list from the registry (`languageRegistry.ts`): native names, English locked on, Arabic core, optional others (no German while `de` unbundled), required/core/optional status, measured size or "size unavailable"; initial default language `Combobox` S (must be one of the enabled; replacement required if the default is deselected); Save and continue. Stored through the existing device key `hasm.locale`; no installer change. Keyboard order, visible focus, announcements; RTL/LTR by the chosen language immediately (preview before commit).

## 2. First-run desktop backend address dialog (E10, Tauri only; PROPOSED by design)
Field: server address `L` (https only; host and port well-formed; no credentials in the URL; validated again in Rust). Test connection button; result text. Web has no such dialog (same-origin). The address is written to a per-machine configuration read by the Tauri Rust side with an origin allow-list; widening the CSP `connect-src` is an OWNER-RESERVED decision and not specified. Adapter isolated; business behaviour identical afterwards.

## 3. Install/configuration wizard content contract (for T-WIN-002; rendered by the bootstrapper, not by HASM tokens)
Step order: 1 installer language (wizard resources only) 2 deployment model (standalone, central server, separate application and database servers) 3 application languages and initial default 4 PostgreSQL preflight and space (typed acknowledgement when remote) 5 service account and secrets placement (placement only; secrets never shown after creation) 6 licensing: keyless Trial initialization or activation (online/offline; see DS-11) 7 summary and install 8 result with the Arabic/English recovery copy that works without central resources. Each step: title, one-sentence purpose, fields with defaults, validation errors with stable codes, back/next.
Terms must come from the R6 terminology list; installer language and application language can differ and copy must not imply otherwise.

## 4. Acceptance
Arabic RTL wizard rendering at 960x600 is NOT VERIFIED until a real Windows run (named risk). First-run dialogs: both locales at three sizes, keyboard only, no widened CSP, address validation tests (rejects http, credentials, malformed). Traceability: D-273, D-544, E6/E10, Revision 6 INSTALLER-LANGUAGE-PLAN slice I-2.
