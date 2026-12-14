# T-WIN-007 state (branch claude/win-007)
- Done: shared validation (backendAddress.ts), shared gate/dialog (BackendAddressGate.tsx), desktop adapter (desktopBackend.ts), AR/EN catalog (messages.backend.ts), native storage + CSP rebuild (src/desktop/src-tauri/src/lib.rs, backend_origin.rs), tests.
- In progress: full frontend gates, cargo check, screenshots, then T-QA-008.
- T-QA-008 done: evidence refreshed (roadmap-evidence.json, requirements.js, generated docs, reconciliation section 18).
- Screenshots (browser, mocked Tauri invoke; functional-only visual QA, not native): backend-address-{ar,en}-{1920x1080,1366x768,960x600}.png, opened and inspected: dir rtl/ltr correct, no page horizontal scroll, validation error visible. Observation: the https:// literal inside Arabic text reorders slightly (bidi), acceptable, not isolated.
- cargo check: NOT VERIFIED here (gdk-3.0 system libs missing for tauri on this VM); backend_origin.rs unit tests (3) pass with rustc --test; lib.rs read against tauri 2.12.5 sources (Csp::Policy, config_mut, AppHandle::restart).
