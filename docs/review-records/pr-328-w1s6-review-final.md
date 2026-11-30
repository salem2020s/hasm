# Independent review record

* **Pull request:** #328 (feature/w1-s6-server-preferences)
* **Head SHA reviewed (full 40 characters):** d9c5e9658248472673a04ae749019342587be10e
* **Reviewer context:** separate agent (Claude, Anthropic model family, Opus 5.5), not the author's context; adversarial final round. Prompt: "Independent adversarial reviewer for PR 328 ... full diff vs origin/main; security/authz (cookie vs bearer parity, cross-user/company leakage on sign-out/switch), races, RTL/AR-EN strings, vacuous tests (mutation checks)".
* **Scope read:** full `git diff origin/main...origin/feature/w1-s6-server-preferences` (29 files); plus api-client `request`/`gateClient` and `WorkspaceLayoutProvider` context.
* **Checks run (commands and results):** detached worktree at head, `npm ci`; `vitest run` ServerPreferenceStore/Consumers (36 passed), web serverPreferences (18 passed). Repro test (not committed) for the M-1 scenario: confirmed. Seven mutations: 4 killed (owner wipe, shell gate, detach on session end, pending-uid check); 3 survived (see L-2, L-3).
* **Findings:**
  * **M-1 (Medium)** `packages/ui/src/WorkspaceLayout.tsx:109,137`, `apps/web/src/auth.tsx:166-167`, `packages/ui/src/ServerPreferenceStore.ts:322,387`: sign-out clears the cache through a separate local store and `detach()` does not notify subscribers, so `WorkspaceLayoutProvider` (mounted above `App`) keeps user A's status bar / Focus Mode in React state. User B signing in on the same page sees A's status bar, and B's first layout change persists the whole layout: repro observed `putPreference("statusBar", {visible:true})` under B. Sign-out also removes the owner marker, so B's attach sets `__import` (canImport) and any value written between the two sessions would be imported into B's account. This contradicts the stated contract "never visible, never written to this user's account". Fix: reset or notify on detach/session end (e.g. detach wipes `local` and calls `notify()`), keep the owner marker or do not grant import after a sign-out, and add the A→B regression test.
  * **L-1 (Low)** `apps/web/src/PreferenceSync.tsx:69,72`: A's applied language remains in memory after sign-out. B, who has no saved language, keeps A's language, which is treated as "known" for B. Presentation only.
  * **L-2 (Low, test gap)** `ServerPreferenceStore.ts:276`: deleting the post-await `mine !== token` guard survives all tests. A late ack from A could edit B's pending list.
  * **L-3 (Low, test gap)** `PreferenceSync.tsx:69`: dropping `{ remember: false }` for the saved language survives the tests (only the company-default rule is asserted).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** E2E/Playwright and the Tauri build were not run locally (hosted CI reported green). Backend authz is out of scope (PR 326).
* **Verdict:** request changes (M-1 must be fixed under the per-task rule; no Critical/High)

Cookie/bearer parity: OK (`anonymous` only suppresses session-end/enrolment hooks; the bearer token and `X-Hasm-Request` are still sent; gated client). Company switch: OK (only rows without a company are used). Locked session: OK (401 `session_locked` is transient, flushed when the gate reopens). No new UI strings (RTL/AR-EN unaffected). parity.spec expected requests extended, not weakened.

## Resolution (author, after head d9c5e965)

* **M-1 fixed.** `ServerPreferenceStore.detach()` now wipes the device cache and notifies subscribers, so the mounted `WorkspaceLayoutProvider` re-reads (status bar and Focus Mode of the previous user disappear without a reload). The owner marker is kept as an empty-string sentinel: the next `attach` wipes again and never grants the one-time device-local import after a sign-out. `auth.tsx` `endSession` uses `detach()` for server stores (the separate local clear remains only for non-server stores). Regression tests: store A->B (listener notified, cache empty, nothing written to B), consumer test with a mounted `WorkspaceLayoutProvider` (A visible -> detach -> hidden -> B attach, no put), web test relaxed only where the provider legitimately re-stores the default layout (A's status bar still asserted gone). One existing test used `detach()` to mimic an app reload; it now simulates the reload without a sign-out (same assertions).
* **L-1 fixed.** `PreferenceSync` restores the device/initial language at sign-out (rule-applied, `remember: false`); test added.
* **L-2 fixed (test).** Late ack of A's write cannot clear B's pending list; mutation (guard deleted) now fails.
* **L-3 fixed (test).** The saved-language test asserts the device key `hasm.locale` is not overwritten.
