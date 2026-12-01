# W4 lightweight guided walkthroughs: implementation plan

Status: PLAN ONLY (docs, no code). Prepared 2026-12-01 on the owner's instruction because W4-S1 and W4-S2 were insufficiently defined in `tools/roadmap/workspace.md`. Everything under section 1 is quoted from approved text; sections 2 onward are proposals (routine design choices recorded as D-316 under D-048) except section 8, which lists the consequential open questions for the owner. No requirement is invented here.

## 1. What the approved requirements say
| Source | Statement |
|---|---|
| `docs/WORKSPACE-AND-LEARNING-PLAN.md` 2.5 (owner direction D-285) | "Step overlays anchored to stable `data-tour` ids, keyboard and screen-reader accessible, RTL aware, dismissible at every step; they may focus or highlight a control but **never click, submit, post, approve or delete**; content in the same W3 content store." |
| same, section 3 slice table | W4-S1 "Walkthrough engine (overlay, keyboard, RTL, never executes)", size M, depends on W3 stable (W3-S4 merged), no migration. W4-S2 "Walkthroughs: create and post a journal entry; add an account", size S, depends on W4-S1, no migration. |
| same, section 5 | W4 "After W3 is stable; Release 1 only if capacity allows without delaying the critical path". |
| same, section 2.2a | Contextual assistance (Learning Mode, walkthroughs, panel labels) follows the interface language; switching language never loses input. |
| same, section 0 / D-285 / `tools/roadmap/workspace.md` "Excluded permanently" | No Academy, courses, exams or quizzes, **progress tracking**, sandbox, simulations, learning-management functionality; no W5/W6. |
| acceptance A17 | Walkthroughs never execute a sensitive operation (test: no mutating request during a tour). |
| A26 | Every walkthrough step reachable and operable by keyboard; focus order and return; ARIA roles and names; visible focus; reduced motion. |
| A29 | Every content slice (explicitly including W4-S2) has a recorded independent accounting-content review in `docs/review-records/`, citing SRS sections or decision ids. |
| A30 | Walkthrough targets open only pages the server authorizes; a crafted link to a forbidden page is refused by the API. |
| A15/A16/A24, A20, A32, A28 | Offline content (no network), Trial/commercial availability, instant language switch, typecheck/build/Tauri check and Web/Desktop parity, no polling and lazy-loaded chunks. |
| `tools/roadmap/workspace.md` table | W4 Risk Low, migration implications none. |
| `docs/LEARNING-CONTENT-GUIDE.md` | Content checklist (accuracy, balanced examples, permission-aware links, AR/EN parity); lists walkthroughs as out of scope of W3. |

What the approved requirements do NOT define: the number, steps and wording of tours beyond the two named in W4-S2; how a tour is started; whether any "seen/dismissed" state may be remembered; the exact meaning of "post" for a tour (see section 8).

## 2. What already exists (reuse, do not rebuild)
| Need | Existing piece |
|---|---|
| Content store, AR/EN `L<T>` type, page-id registry (`PAGES` with route and permission), feature map, content checks | W3-S1 `src/frontend/apps/web/src/learning/` (`types.ts`, `registry.ts`, `pages/*.ts`, `content.test.ts`) |
| Where to start a tour | Learning panel (W3-S2, `LearningPanel.tsx`), secondary region |
| Permission checks | `can()` / `canAny` already used for Learning links |
| Per-user storage | server-backed `PreferenceStore` (D-301): registry keys `language`, `focusMode`, `statusBar`, `columns`, `filters`, `favorites`, `widgets` in `UserPreferenceRegistry.cs`; device-local-only keys `workspace.panels/bottom/widgets/display` |
| Tabs, reduced-motion and RTL tokens | `packages/ui` `Tabs`, UI-1 tokens |
| Server-side authorization of every page and write | existing ASP.NET Core APIs (the tour adds none) |

## 3. Slice breakdown
All slices are frontend only, no backend change, no migration, no new preference key.

### W4-S0 (gate, not code): stability and content-review prerequisites
Scope: W3-S3 and W3-S4 merged (they currently await the A29 content review per `workspace.md`). Tour text is derived from their reviewed `how` steps, so W4-S2 content cannot be finalised before they merge. W4-S1 (engine) uses no real content and could start earlier only with the engine's own test fixtures; the plan keeps the approved dependency (W3-S4 merged) and treats earlier start as a lead scheduling choice.

### W4-S1 Walkthrough engine (M)
Scope:
- Types in the learning content model: `Tour { id, featureId, pageId, contentVersion, appliesFrom, sources[], title: L<string>, steps: TourStep[] }`; `TourStep { target: TourTargetId, title: L<string>, body: L<string>, requiresPermission?: string }`. Tours live in `apps/web/src/learning/tours/<pageId>.ts` (the same store, lazy-loaded chunk).
- Stable anchors: a typed registry `TOUR_TARGETS` of ids; screens add `data-tour="<id>"` attributes only (no behaviour change, no props drilling of logic).
- `TourProvider`/`TourOverlay` in the web app (shared by Web and Tauri): a non-modal step popover (`role="dialog"`, `aria-modal="false"`, labelled by the step title, described by the body) plus a highlight ring on the target. The overlay never captures the target's pointer events and the engine never calls `click()`, dispatches events, submits forms or touches field values. It may call `scrollIntoView` and `focus()` on the target (allowed by 2.5).
- Controls: Next, Back, "Skip this tour" / Close at every step; Esc closes; Left/Right arrows (mirrored in RTL: inline-start = Back); step counter "n of N" announced via a polite live region; focus moves to the popover on each step and returns to the element that launched the tour on close; Tab order stays natural (popover first, page remains operable).
- Missing or hidden target, or a step whose `requiresPermission` the user lacks: the step is skipped; if no step remains the tour does not start and the launcher is not shown. A tour for a page the user cannot open is not offered (A30; the server still decides).
- Lifecycle: tour state is in memory only; it ends on route change, company switch, sign-out and language-neutral (language switch re-renders the same step in the new language without losing position).
- Start point: a "Show me how" list inside the Learning panel for the current page (no new View-menu entry, no new panel region). Tabs are not needed.
- Reduced motion: no animated transitions when `prefers-reduced-motion`; highlight is a static outline with sufficient contrast in light/dark and forced-colors.
- Safety net for A17: the engine imports no API client; the test harness spies `fetch`/XHR and asserts zero non-GET requests, and zero requests at all from the engine itself.
Dependencies: W3-S2 (Learning panel), W3-S1 (content model), W3-S4 merged (approved gate).
Out of scope: persistence, analytics, any content beyond a fixture tour used in tests.

### W4-S2 Tours: create and post a journal entry; add an account (S)
Scope: two tours in the content store plus `data-tour` anchors on the journal entry form and the chart-of-accounts add dialog.
- Journal tour: where to open a new entry, date and description, adding lines (account, debit, credit), the balance indicator, saving as a draft, and where the Post action is and what it needs. The tour **points at** the Post button and explains it; it never presses it. Step texts reuse the reviewed W3-S3 `how` wording and cite the same sources (SRS sections, decision ids).
- Add-account tour: where "new account" is, code/name AR/EN, parent, type and the fields the form shows today (read from the implemented form, nothing invented).
- Steps whose control requires a permission the user lacks are skipped (for example no Post permission: the Post step is not shown, never described as available).
- Content review (A29): independent accounting-content review recorded in `docs/review-records/`; AR/EN parity; checks in `content.test.ts` extended to tours (target ids exist in `TOUR_TARGETS`, every target is present in the rendered screen in a component test, every referenced `pageId` and `featureId` exists and is implemented, AR and EN present for all fields, no HTML).
Dependencies: W4-S1, W3-S3 merged (journal and chart content) and its A29 review.

### Further slices (only if the owner approves more tours; none is planned or approved)
No additional slice is proposed. Any extra tour (for example vouchers, stock documents) would be a content-only slice "W4-S3+" needing the same A29 review and an owner statement of which scenarios are wanted (section 8, Q1).

## 4. Per-user progress and preference storage
| Item | Decision | Backend change? |
|---|---|---|
| Tour completion, "seen" flags, progress percentage, resume position | NOT stored. "Progress tracking" is permanently excluded (D-285). Tours are stateless and restartable | none |
| Last open step | In memory only | none |
| Launch state / panel layout | none: the Learning panel's existing `workspace.panels` (device-local) already covers panel visibility | none |
| "Do not offer again" / dismissed hints | Not built (it is a form of per-user progress state; see Q2) | none |
| IF the owner approved Q2 | A NEW server registry key (for example `tours`: object with `dismissed: string[]` of tour ids, size cap 2 KB, global scope, no company) in `UserPreferenceRegistry.cs`, plus the schema/contract tests and the frontend `PreferenceKeys` entry. This needs a backend change and a reviewed PR; no new migration is expected (the `user_preference` table is generic) | yes (registry only), NOT part of this plan's slices |
Existing keys cannot be reused for this (`favorites` and `widgets` have different schemas).

## 5. Accessibility, RTL and platform parity
- Logical CSS properties only (inline-start/end); popover placement flips in RTL; arrow-key mapping mirrors; AR and EN content for every step; digits follow the existing Arabic-digit policy; numbers in tour text come only from the reviewed content.
- Keyboard: every step operable without a mouse; Esc closes; focus return; no focus trap (non-modal) so the user can interact with the page they are learning; visible focus ring.
- Screen readers: step title and counter announced on change (polite live region), target referenced through `aria-describedby` only while highlighted and removed afterwards.
- Contrast and forced-colors checked for the highlight ring; reduced-motion honoured; minimum window 960 px and narrow width: popover repositions or becomes a bottom sheet below 48rem (like the secondary region).
- One shared implementation for Web and Tauri; no platform adapter needed.

## 6. Test plan
W4-S1: vitest/RTL component tests (step navigation, skip, Esc, RTL arrow mirroring, focus move and return, live region, missing target and permission skipping, language switch keeps position, route change/company switch/sign-out end the tour); **A17 test**: fetch/XHR spy proves no non-GET request and no engine request during a complete tour, and no `click`/`submit` event dispatched on the target (event listeners on the fixture); axe checks on the popover; reduced-motion test; content-check extension; offline test (no network); bundle-size record (tour chunk lazy-loaded, A28). Frontend typecheck, production build, Tauri compilation check, existing mobile-emulation suites.
W4-S2: content checks (ids, AR/EN parity, sources), per-screen test that each `data-tour` target is rendered (so a refactor cannot silently orphan a tour), permission-reduced grants test (Post step skipped without the permission; page not offered without view permission; A30), recorded A29 review. Regression: existing journal and chart-of-accounts tests unchanged and green (A19/A21 untouched: no behaviour change).

## 7. Acceptance criteria, risks
Acceptance: A17, A26, A29, A30 as above; A15/A16/A24/A28/A20/A32 hold; a tour never changes any data (verified by the spy test and by the absence of any mutation code in the engine); steps and permissions described exactly as the UI shows them; no excluded concept (A18: no progress, no course, no quiz); no backend, migration or registry change.
Risks:
- Content drift: a UI refactor removes an anchor or changes a label. Mitigation: per-screen anchor tests and the feature map check.
- Accounting wording on the journal tour (posting rules, period state): mitigated by reusing reviewed W3-S3 text and the A29 review; nothing is added that the screen does not show.
- Highlight ring or popover covering form controls on small widths: mitigated by non-modal placement and bottom-sheet fallback.
- W3-S3/S4 review lag delays W4-S2 (scheduling only).
- Scope creep into "training": any request for scoring, completion or sandbox is excluded by D-285.

## 8. Routine design choices (D-316, under D-048) and open questions
Routine choices made in this plan (reversible, no accounting effect, recorded as D-316 in `docs/DECISIONS.md`): (1) tours live as typed data in the existing learning content store (`learning/tours/`), lazy-loaded; (2) `data-tour` ids are a typed registry with per-screen render tests; (3) non-modal popover with a highlight ring, no focus trap, no pointer capture, and no programmatic click/submit/value change ever; (4) the engine has no API-client import; (5) start only from the Learning panel, no new View-menu entry, no new region, no Tabs; (6) tour state is in-memory and ends on route/company/sign-out change; (7) a step with a missing target or missing permission is skipped; a tour with no remaining step is not offered; (8) no persistence and therefore no preference key (the stricter reading of the exclusion of progress tracking); (9) the slice split W4-S1 engine / W4-S2 content, with W3-S3/S4 merge as the gate for content; (10) tour text reuses the reviewed W3 `how` steps and `sources`.

Consequential open questions, to be escalated ONCE (nothing is built until answered where it matters):
- Q1 (business content, blocks only W4-S2 final text and any tour beyond the two): the approved text names only "create and post a journal entry" and "add an account". The step content is not defined by any approved requirement. Proposed answer: the tours cover exactly the steps of the implemented screens as already described in the reviewed W3-S3 content (no new accounting rules), and the A29 reviewer checks them. The owner confirms this approach or supplies the wanted scenarios and wording. If the journal tour must also cover approval workflows or period-closed behaviour, the owner states whether that is wanted.
- Q2 (policy: does a "dismissed/seen" marker count as the excluded progress tracking?): recommendation is NO storage (fail-closed, as built here). If the owner wants a per-user "do not offer again", it needs a new server registry key (section 4) and an explicit statement that this is not progress tracking.
- Q3 (priority, not a blocker): W4 is Release 1 "only if capacity allows". The lead schedules it after W3-S3/S4 merge; the owner may confirm that it stays optional for Release 1.

No security, licensing or accounting-policy change is requested: tours add no API, grant nothing and execute nothing.
