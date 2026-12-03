# UI slice 7a-1: interactive assistant infrastructure (typed event bus + procedure engine)

Decision record: D-369 (`docs/DECISIONS.md`). Baseline: the Codex "HASM Revision 3 Final" package (`ASSISTANT-CONTRACT.txt`, `LEARNING-PREFERENCES.txt`), reimplemented on the HASM architecture (no prototype code copied). Scope of this PR: the ENGINE and the EVENTS of roadmap slice 7a. The assistant UI (7a-2) and the journal pilot (7b) are separate. Status: implemented, NOT MERGED; an independent adversarial and security review is required before merge.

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
- `pause` keeps the cursor; while paused every event is inert (hidden activity never completes a step). `resume` revalidates the status (a posted document ends the procedure), refuses an older revision, and stays paused with `blocked: target_missing` when the target is absent.
- `skip` marks the step skipped and advances. Finishing with any skip gives `completedWithSkips`, distinct from `completed` (all verified), even if every other step was verified.
- `restart` resets only the guidance cursor, outcomes and seen ids after revalidating the status; it never replays a business operation; it is refused after dismissal.
- `dismiss` ends the procedure for that document; the session keeps the dismissed document keys of the host and refuses to start it again. `end(reason)` is used for teardown and never overwrites a finished outcome.

## Session lifecycle (`session.ts`)
Active = subscribed + highlight applied from a cancellable `setTimeout(0)` (never inline in the publisher's stack). Paused, finished, dismissed or torn down = subscription detached, pending callback cancelled, highlight removed (`held === 0`, tested). `enabled()` is checked at start and on every action: switching Interactive guided assistance off ends the procedure (`assistance_disabled`) and detaches everything. `scopeChanged(companyId)` ends a session of another company; `teardown(reason)` (sign-out, company switch, document close) is idempotent. A document that is no longer open (adapter snapshot undefined) ends the procedure. A throwing highlight (visual layer) never breaks guidance. `GuidedHost` unmounting clears the bus as a safety net.

## No mutation (lint rule)
The repository has no ESLint, so the rule is the automated test `learningAssistantPurity.test.ts`: it walks `src/learning/**` (engine, session, host, tours, lesson content; test files excluded) and fails on any import form (static, type-only, `export from`, dynamic `import()`, `require`) of `@hasm/api-client`, an API module, a business screen or form controller, and on calls to `fetch`, `XMLHttpRequest`, `WebSocket`, `sendBeacon`, `.submit()`/`.requestSubmit()` and `api.`/`client.` write verbs (comments and strings are ignored). Self-tests prove the scanner fails under each kind of mutation. A second rule: business screens may import only `learning/assistant/events` from the assistant (the engine stays behind the lazy chunk).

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
