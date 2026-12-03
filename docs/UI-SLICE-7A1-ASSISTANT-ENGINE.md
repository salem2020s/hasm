# UI slice 7a-1: interactive assistant infrastructure (typed event bus + procedure engine)

Decision record: D-370 (`docs/DECISIONS.md`). Baseline: the Codex "HASM Revision 3 Final" package (`ASSISTANT-CONTRACT.txt`, `LEARNING-PREFERENCES.txt`), reimplemented on the HASM architecture (no prototype code copied). Scope of this PR: the ENGINE and the EVENTS of roadmap slice 7a. The assistant UI (7a-2) and the journal pilot (7b) are separate. Status: implemented, NOT MERGED; an independent adversarial and security review is required before merge.

## What exists now
No visible feature change. With "Interactive guided assistance" ON the existing panel loads one small lazy chunk (`GuidedHost`, about 6 kB, 2 kB gzip) that holds the engine; with it OFF nothing is requested, subscribed or constructed. No procedure is registered yet (`procedures.ts` is empty), so the panel text is unchanged ("none is available on this page yet").

Files (all under `apps/web/src/learning/assistant/`, extending the existing `learning/` module and its preference gate; no parallel assistance system):

| File | Role |
|---|---|
| `events.ts` | Typed document-scoped event bus, `assistantBus`, and the `AssistantAdapter` interface (read-only projection + highlight). Dependency-free; the only file a business screen may import (to publish). |
| `procedure.ts` | The pure reducer: `ProcedureDef`/`StepDef`, `State`, `start`, `reduce`. No timers, DOM or I/O. |
| `session.ts` | Binds one procedure to one document through the adapter and bus; owns subscription, the pending highlight callback and the highlight; `teardown`. |
| `procedures.ts`, `engine.ts`, `GuidedHost.tsx` | Empty registry, the lazy engine entry, the minimal host. |
| `src/test-support/assistantPurity.ts` | Import-purity scanner used by the purity test. |

## Events (`events.ts`)
Kinds (closed list): `fieldCommitted`, `validationRejected`, `recordOpened`, `draftSaveSucceeded`, `submitSucceeded`, `postConfirmed`, `reportCompleted`, `recordInspected`, `contextChanged`, `revisionConflict`. Every event carries `companyId` and `documentId` (opaque record id or unsaved-draft instance id) and optionally `target` (a stable registered id such as `journal.date`), `code` (domain outcome or error code, never translated text), `status`, `revision`, `requestId`.
- `publish(build, scope?)` takes a FACTORY: with no subscriber (for that document) the factory is never called, so disabled assistance constructs nothing. A throwing factory or subscriber never reaches the publisher; delivery is synchronous and re-entrant publishes are queued in order; subscribers receive a frozen copy.
- `subscribe(doc, handler)` routes only that company and document; `clear()` drops everything (sign-out, company switch).
- Producers publish only AFTER their own validation and a confirmed result. A click on Save, a focus change or the absence of an error is never an event (contract item 3).

## Procedure engine (`procedure.ts`)
A step names a registered `target`, the single event kind (and optional target) that verifies it (`accepts`), the document statuses in which it applies (`statuses`), an optional pure `verify(event)` and `requiresRequestId` (a save step). Transitions (every non-applying transition returns the SAME state object):
- `event`: acts only while ACTIVE and only for the same company and document. Ignored: wrong document, duplicate `requestId` (bounded list of 64), stale revision (older than the known one; newer ones are accepted and update the revision), unrelated kind/target, a save without request identity, a verifying event whose status is not allowed for the step, a failing `verify`. `validationRejected` keeps the step and records the code for recovery text. `contextChanged` updates status/revision and ENDS the procedure when the current step no longer applies; `revisionConflict` ends it (`revision_conflict`).
- Revision rule: an event WITH a revision older than the known one is stale; an event WITHOUT a revision is not stale-checked and leaves the known revision unchanged (tested). Duplicates are keyed by kind AND request id, so a rejection or context change carrying the same id never swallows the real success.
- `pause` keeps the cursor; while paused every event is inert (hidden activity never completes a step). `resume` and `restart` revalidate status and a closed document (a closed document ENDS the procedure with `document_closed`; a posted one ends it with `status_not_applicable`), refuses an older revision, and stays paused with `blocked: target_missing` when the target is absent.
- `skip` marks the step skipped and advances. Finishing with any skip gives `completedWithSkips`, distinct from `completed` (all verified), even if every other step was verified.
- `restart` resets only the guidance cursor, outcomes and seen ids after revalidating status, closed document and the presence of the FIRST target (a missing target or closed document ENDS the procedure: `target_missing` / `document_closed`; `start` also refuses without the first target); it never replays a business operation; it is refused after dismissal.
- `dismiss` ends an active or paused procedure for that document (it never overwrites a finished completion); the session keeps the dismissed document keys of the host and refuses to start it again. `end(reason)` is used for teardown and never overwrites a finished outcome.

## Session lifecycle (`session.ts`)
Active = subscribed + highlight applied from a cancellable `setTimeout(0)` (never inline in the publisher's stack). Paused, finished, dismissed or torn down = subscription detached, pending callback cancelled, highlight removed (`held === 0`, tested). `enabled()` is checked at start and on every action: switching Interactive guided assistance off ends the procedure (`assistance_disabled`) and detaches everything. `scopeChanged(companyId)` ends a session of another company; `teardown(reason)` (sign-out, company switch, document close) is idempotent. A document that is no longer open (adapter snapshot undefined) ends the procedure. A throwing highlight (visual layer) never breaks guidance. `GuidedHost` unmounting clears the bus as a safety net; `bus.clear()` notifies every subscriber (`onDropped`), so a live session ends and releases instead of staying deaf. Events are deep-copied and deep-frozen.

## No mutation (lint rule)
The repository has no ESLint, so the rule is the automated test `learningAssistantPurity.test.ts` with the checker `test-support/assistantPurity.ts` (hardened after reviews 427-1 and 427-2). It is an ALLOWLIST over `src/learning/**` (test files excluded):
1. Import specifiers: bare `react` and `@hasm/ui`; relative paths that resolve inside `learning/`; and the documented boundary modules `readOnlyAuth` (only `useReadOnlyAuth`) and `router` (only `navigate`, `useRoute`). `import *`, a default import or an unlisted member fails. `learning/assistant/**` is stricter: only `react` and its own files. Everything else fails.
2. `import()` and `require()` must take a plain string literal.
3. The relative import graph is walked transitively (extensions, `index`, barrels, `export ... from`); an unresolvable import fails. Boundary modules are not walked: they are the explicit, member-restricted allowlist.
4. Session access is NARROW: learning code uses `useReadOnlyAuth()` (`src/readOnlyAuth.ts`, outside `learning/`): `can`, `canAny`, user id and display name, `companyId`, as a fresh frozen object with no reference to the auth value. `useAuth`, `AuthContext`, `AuthProvider`, `attachUnsaved` (the unsaved-changes safeguard), `discardLocked` and the identifiers `api`/`client` are banned in learning code.
5. Reflection is banned: `Object.values/entries/keys/getOwn*/getPrototypeOf/defineProperty`, `Reflect`, `Proxy`, `.prototype`, `__proto__`.
6. Guidance may not press, type into or dispatch on a host control: `.click()`, `dispatchEvent`, `new *Event`, `createEvent`, `execCommand`, `.requestSubmit/.submit`, string-keyed forms (`x["click"]`), and assignments to `.value/.checked/.innerHTML/.textContent/...` fail. ALLOWED DOM API (explicit): `document.querySelector(All)`, `closest`, `getAttribute`/`setAttribute`/`removeAttribute` of `data-assist-*` marks, `focus`, `scrollIntoView`, `classList`, `addEventListener`/`removeEventListener` to OBSERVE.
7. Network and dynamic code identifiers (`fetch`, `XMLHttpRequest`, `WebSocket`, `EventSource`, `sendBeacon`, `eval`, `Function(`), `window[`/`globalThis[`/`self[`/`document[` computed access and string-keyed write verbs are banned.
Tests: one per reproduced bypass (template/concatenated import, module outside `learning/`, screen not on a name list, `api["post"]`, aliased `fetch`, `attachUnsaved(null)`, `discardLocked()`, `Object.values`, `Reflect.get`, `.click()`, `dispatchEvent`, synthetic events, `HTMLElement.prototype.click`, `requestSubmit`, `form.submit`, barrel re-export) must FAIL the scan; the explicit allowed DOM API must pass. A second rule: business screens may import only `learning/assistant/events` from the assistant.
HONEST LIMIT: a static scanner cannot be complete against deliberate obfuscation (a member key computed at run time, code smuggled through a boundary module). Defense in depth: (a) small named allowlist; (b) `readOnlyAuth` keeps the API client and the safeguards out of reach; (c) the runtime test `noInteraction.test.ts` runs a full procedure against a real DOM and fails if any click, submit, input or dispatched event reaches a host control or if a value or focus changes; (d) the highlight layer only sets a `data-assist-target` mark and the later overlay must be `pointer-events: none` and never forward events; (e) the review rule: every change under `src/learning/**` is reviewed against this list.

## Journal pilot integration points (defined, not wired)
Typed event names and the `AssistantAdapter` interface exist for slice 7b. NO business form controller is modified in this PR and no publish hook was added anywhere (none was strictly required). Slice 7b will publish from the journal controller after its own validation and server-confirmed results, implement the adapter (snapshot of status/revision/target presence, highlight), and register the first procedure against the target ids of `learning/tours/targets.ts`.

## Deviations and limits
- The context snapshot of the contract is limited to the adapter's `snapshot()` (status, revision, target presence); the rest of the snapshot (capabilities, validation codes, locale, active field) arrives with the UI/pilot slices.
- The engine is not yet wired to any screen; the minimal host only proves lazy loading.
- State is session memory only: nothing about progress is stored in preferences (unchanged rule of D-368).
- Highlight rendering (CSS, `data-` attribute) is slice 7a-2; the adapter's `highlight` is the seam.
- Safe placement, step text, controls (pause/resume/skip/restart/dismiss buttons) are slice 7a-2.

## Tests
`events.test.ts` (bus), `procedure.test.ts` (every transition, idempotency, ordering, stale/duplicate/wrong-document events, a seeded property test of 400 random 40-action sequences), `session.test.ts` (lifecycle, disabled assistance constructs nothing, pause/resume revalidation, teardown, 2000 open/close cycles leave no subscription, timer or highlight), `learningAssistantPurity.test.ts`, `learningGuidedLazyOn/Off.test.tsx` (engine chunk requested only with guided assistance on). The production build shows `GuidedHost-*.js` as a separate lazy chunk that is absent from the entry chunk.
