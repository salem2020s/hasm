# Mobile web browser compatibility (owner-authorized Web enhancement)

Status: slice 1 (audit, app shell and main navigation) merged; slice 2 (authentication and company selection) below. This is a responsive-layout enhancement of the EXISTING Web app. It is not a native mobile app, not a separate frontend and changes no business rule. The architecture is unchanged: browser -> HTTPS -> ASP.NET Core -> PostgreSQL; a browser never talks to the database. Authentication/MFA, RBAC, company and branch isolation, session security, CSRF, segregation of duties and audit are unchanged; there is no offline posting and no persistent credential storage. The Windows Desktop (Tauri) client and desktop browsers keep their experience: the shell below the breakpoint is the only thing that changed.

## Supported browsers (statement)
Target: current Chrome on Android, current Safari on iPhone and iPad (tablet layouts), plus current desktop Chrome, Edge, Firefox and Safari. "Target" is the design goal; the verification status per screen is in the table below and is NOT yet a certification.

Supported minimum for the navigation drawer: Safari 15.4 (iOS/iPadOS 15.4), Chrome 102, Firefox 112, because the drawer uses the `inert` attribute. On an older engine (for example Safari 15.0 to 15.3) `inert` is ignored: the page behind the open drawer is not made inert (it stays reachable by assistive technology and Tab order outside the trap is not blocked by `inert`). The keyboard focus trap, `aria-modal="true"` on the dialog and the backdrop still apply, and the closed drawer is still hidden (`visibility: hidden`), so navigation keeps working there with a weaker modal isolation. This fallback was not exercised on a real old Safari.

## Emulation vs real devices
| Coverage | State |
|----------|-------|
| vitest (jsdom) interaction tests of the shared drawer | done in slice 1 (jsdom has no layout engine; `matchMedia` is mocked) |
| Chromium mobile EMULATION (Pixel 7 profile: touch, mobile user agent; 360, 412 and 768/820 px viewports) in the mocked Playwright smoke suite, `e2e/mobile-shell.spec.ts` | done in slice 1, shell and navigation only |
| Same emulation, `e2e/mobile-auth.spec.ts` (360, 412, 820 px; English and Arabic) | done in slice 2: login, second factor, company selection, logout notice, safe area |
| Real-backend (API + PostgreSQL, no mock) Chromium Pixel 7 EMULATION, `e2e-fullstack/specs/e2e-007-mobile-web.spec.ts` | done in slice 2: login, TOTP, drawer navigation, logout, forbidden-company refusal, Arabic RTL |
| WebKit / iPhone Safari emulation | BLOCKED / NOT VERIFIED: the WebKit browser is not installed in the development environment and the CI jobs install Chromium only (`npx playwright install --with-deps chromium`); adding WebKit needs a change to a workflow, which is outside this slice. No iPhone or iPad coverage is claimed. |
| Real Android phone, real iPhone, real iPad | NOT VERIFIED (no device testing has been done) |
| Tauri compile check | cannot run in this environment (no webkit2gtk); the shell change is shared React/CSS with no platform code |

Emulation proves layout and event behavior in a desktop Chromium engine; it does not prove iOS Safari rendering (dynamic toolbar, safe areas, input zoom, virtual keyboard), touch scrolling feel or performance on a device.

## Current responsive state (audit, before slice 1)
- Viewport meta was `width=device-width, initial-scale=1.0` (zoom allowed). Slice 1 sets `width=device-width, initial-scale=1, viewport-fit=cover` (zoom still allowed) and adds safe-area padding in the shell and the pre-sign-in pages with the physical `env(safe-area-inset-left/right/top/bottom)` variables (`env()` has no inline-start/end insets; an earlier draft used them and the padding computed to 0, review finding F1, fixed). Side padding is `max(<base>, env(safe-area-inset-left))` / `max(<base>, env(safe-area-inset-right))`: left/right are physical, which is right for a notch in both LTR and RTL, and the base is symmetric. The drawer clears the inset at its own edge (left in LTR, right in RTL). With no safe area `env()` is 0, so desktop, Tauri and non-notched phones compute exactly the pre-change padding (16px `.auth-page`, 16px `.content` and `.app-topbar` above the breakpoint; 12px at and below it).
- One breakpoint convention exists: `max-width: 48rem` in `apps/web/src/app.css`. Tokens (`packages/ui/src/tokens.css`) define `--touch-target: 2.25rem` (36px), `--control-height: 2.375rem` (38px), `--control-height-lg: 2.5rem` (40px).
- Before slice 1 the sidebar collapsed below 48rem into a STACKED block above the content: the full menu pushed the page content down the screen on every page.
- Field grids (`.fields`, `auto-fit minmax(14rem, 1fr)`), notices, toolbars, page headers and the Tabs strip already wrap or scroll without a media query. Tables are wrapped in `.table-wrap` (`overflow-x: auto`), so a wide table scrolls inside its box instead of widening the page. Dialogs use `width: calc(100% - 2rem)`.

## Issues found
| Area | Issue | Severity | Slice |
|------|-------|----------|-------|
| Navigation | Stacked full-height sidebar on narrow screens (content pushed below the menu) | High | 1 (fixed) |
| Header | Company, user, security, language and sign-out controls wrapped freely; buttons 36px high (below 44px touch size) | Medium | 1 (fixed: drawer layout, 44px on narrow and on `pointer: coarse`) |
| Safe areas | No `viewport-fit=cover`/insets: notch and home-indicator clearance not handled | Low | 1 (fixed for shell and auth page; measured with an emulated inset in Chromium, not on a real device) |
| Login, MFA, company selection | Text controls were 15px: iOS Safari zooms on focus below 16px | High | 2 (fixed for the `.auth-card` controls only; Chromium computed style 16px; the zoom itself was NOT observed, no iOS) |
| All other forms (every screen after sign-in) | Text controls are 14px (`--text-ui`): same focus-zoom risk | High | 3 (shared form controls) |
| All screens | Buttons, inputs, table-row buttons are 28 to 40px high; 44px is only applied to the shell in slice 1 | Medium | 3 |
| Login / MFA / step-up | Card layout is fluid (max 26rem, 40px controls). OTP fields already use `inputMode="numeric"` and `autoComplete="one-time-code"`; password handling must not be weakened | Low | 2 (verified, see below) |
| Company selection | Fluid list of full-width buttons; long names wrap (`overflow-wrap: anywhere`) | Low | 2 (verified, see below) |
| Tables / reports (about 38 files use `<table>`; ledger, journal, stock, parties, cash lists) | Horizontal scroll inside `.table-wrap`; no sticky first column or priority columns; scroll hint absent; row buttons 28px | Medium | 3 and 4 |
| Dialogs (confirm, step-up, re-authentication) | Centered card with fluid width; tall dialogs and the virtual keyboard are not verified | Medium | 3 |
| Tabs | Strip scrolls horizontally (good); tab height 40px | Low | 3 |
| Unsaved changes | Guard exists for navigation inside the app (`unsaved.tsx`); the drawer calls the same `navigate`, so the same guard applies; browser back/refresh on mobile not verified | Medium | 3 and 5 |
| Dashboard, chart of accounts (606 lines), inventory/warehouse, parties, approvals/notifications, cash/bank | Not audited screen by screen | n/a | 4 |

## Slice 1 implementation (shared components only)
- `packages/ui/src/AppShell.tsx`: below 48rem (`matchMedia`, same query as the CSS) the sidebar is an off-canvas drawer opened by a menu button in the top bar. While open it is a modal dialog named "Menu": focus moves in, Tab/Shift+Tab are trapped, the page behind is `inert`, body scroll is locked; Escape, the close button, the backdrop and choosing a destination close it; focus returns to the menu button (after a navigation the page's own focus-the-content behavior is kept). While closed the drawer is `inert` (unreachable by keyboard and screen readers). It slides in from the inline-start edge: left in English, right in Arabic, using the document direction (logical properties, `:root[dir="rtl"]`). Submenus open inline inside the drawer. No navigation item is removed.
- Above 48rem the shell renders exactly as before: no button, no backdrop, no new attributes; the only addition is 44px menu and header targets under `@media (pointer: coarse) and (hover: none)`, i.e. touch-primary devices with no hover (tablets in landscape). Touch laptops and Tauri windows whose primary input is a mouse or trackpad (`pointer: fine` or `hover: hover`) do not match and keep the desktop density; a hybrid device whose browser reports touch as the primary input would match, which is the intended behavior for tablet use. Verified in Chromium: a desktop profile without touch keeps sub-44px menu items.
- Escape: inside an open submenu the first Escape closes only the submenu (the shared `CascadingMenu` handles it) and a second Escape closes the drawer and returns focus to the menu button; with no submenu open one Escape closes the drawer.
- Unsaved changes: choosing a destination closes the drawer even if the unsaved-changes guard then holds the navigation. No data is lost: the drawer is only a navigation surface, the guard dialog still appears over the unchanged page and the form state is untouched; cancelling the guard leaves the user on the page with the drawer closed (the menu button reopens it).
- Body scroll lock is `overflow: hidden` on `body` plus `overscroll-behavior: contain` on the drawer. On iOS Safari older than 16 the page behind may still rubber-band or scroll while the drawer is open (the standard `position: fixed` body workaround was not added: it resets the scroll position and was judged out of proportion for this slice). Not verified on a real iPhone.
- New strings `nav.menu` and `nav.close_menu` in both languages (`messages.base.ts`).
- Tests: `packages/ui/src/AppShell.test.tsx` (wide layout unchanged, closed/open state, roles and names, Escape, focus return, backdrop, close on navigation but not on a submenu opener, focus trap, Arabic labels, closing on resize, plus two tests with the REAL `CascadingMenu` for the submenu-first Escape) and `e2e/mobile-shell.spec.ts` (mocked API, Chromium emulation). Spacing guard: computed side padding of `.auth-page`, `.app-topbar`, `.app-main .content` and the drawer at 360 and 412 px (mobile profile) and 1280 px (desktop, asserted as the literal pre-change `main` values), plus a Chromium safe-area override (`Emulation.setSafeAreaInsetsOverride` over CDP, left 40px / right 24px) in LTR and RTL. These specs fail (7 of 7) against the F1 version of the CSS and pass against the fix.
- Safe-area claim status: TRUE in Chromium with an emulated inset (measured); NOT VERIFIED on a real notched iPhone or WebKit.
- Finding by the browser test (not visible in jsdom): focus could not return to the menu button while the page was still `inert`; fixed by restoring focus after the commit.

## Slice 2 implementation (authentication and company selection, shared components only)
- CSS (`apps/web/src/app.css`), only under `@media (pointer: coarse) and (hover: none)` (the slice 1 touch condition): `.auth-card input, select` get `font-size: 1rem` (16px; no iOS focus-zoom) and `.auth-card input/button/select` plus the pre-sign-in language button get `min-height: 2.75rem` (44px). The scope is the pre-sign-in card only (login, second factor, enrolment, company list, add-company, logout/back buttons); the general `.field` controls used on every other screen stay for slice 3. Limit stated: the same shared `Field`/`.field input` classes are NOT changed globally, because that would alter every signed-in screen (slice 3).
- Desktop and Tauri: unchanged. Measured with the same script on `origin/main` and on the branch (Chromium, 1280 px, mocked API): login input 15px/40px/padding 0 12px, password 15px/40px, submit 15px/40px, language button 14px/38px, card padding 32px 24px, company choice 15px (min-height 40px; text-sized height 60px here), add-company min-height 40px (52px here), logout 40px; identical, and asserted as literals in `mobile-auth.spec.ts`. At 360 px on the Pixel 7 profile `main` measured 15px/40px (inputs, submit), 38px (language button) and 60px (company choice); the branch measures 16px/44px, 44px and 60px.
- Form semantics: the shared `Banner` takes an optional `id` and `Field` an optional `describedBy`, so the form-level error (wrong credentials, wrong or throttled code) is referenced by `aria-describedby` from the fields it concerns, next to the existing per-field required message. The username gets `autocapitalize="none"`, `autocorrect="off"`, `spellcheck=false` (mobile keyboards must not alter a login name). Unchanged and asserted: `autocomplete="username"` / `current-password`, `type=password`, the code field `inputmode="numeric"`, `autocomplete="one-time-code"`, `maxlength=6`, `dir="ltr"` (digits stay left-to-right in the RTL page); no `inputmode` on username/password; no remember-me, no storage, the password and refused codes are still cleared; the authentication, MFA, CSRF, cookie, throttling-message and company-selection code paths are untouched.
- Tests: vitest `apps/web/src/authFormSemantics.test.tsx` (4); mocked `e2e/mobile-auth.spec.ts` (21: 360/412/820 px x English/Arabic x login, second factor, company selection and logout notice; emulated safe area in both directions; desktop 1280 literals); `e2e/mockApi.ts` gained an opt-in second factor (`mfaCode`) used only by that spec. 18 of the 21 fail against `origin/main` (16px/44px/aria assertions), the safe-area and desktop ones pass there as intended. Real backend: `e2e-fullstack/specs/e2e-007-mobile-web.spec.ts` (Pixel 7: password + TOTP, drawer, protected screen, logout and server-side session revocation, forbidden company refused identically to an unknown one, empty company list, Arabic RTL incl. the drawer from the right edge). The harness has no user with two companies, so the multi-company list is covered by the mocked suite only.
- WebKit: not added. WebKit is not installed here and the CI jobs install Chromium only; adding it needs a workflow change (protected). BLOCKED / NOT VERIFIED; no iPhone claim.
- Not covered: session-expiry banner and the re-authentication dialog at phone width (UNVERIFIED, slice 3 dialogs), long company-name fixtures, a real keyboard overlay.

## Screen status (everything is UNVERIFIED unless tested)
| Screen / area | Status | Evidence |
|---------------|--------|----------|
| App shell and main navigation (360, 412, 768 px, Arabic and English) | PARTIAL | vitest plus Chromium emulation; no WebKit, no real device |
| Header, company and user controls at 360px | PARTIAL | Chromium emulation (inside viewport, height at least 44px, no sideways scroll) |
| Login | PARTIAL | Chromium emulation (mocked and real backend), vitest; 360/412/820 px, English and Arabic; no WebKit, no real device |
| MFA verification (login second step) | PARTIAL | Chromium emulation (mocked and real backend TOTP), vitest; no WebKit, no real device |
| MFA enrolment, step-up and re-authentication dialogs | UNVERIFIED | enrolment shares the same card and classes (so the 16px/44px rules apply) but was not exercised at phone width; the dialogs are slice 3 |
| Company selection | PARTIAL | Chromium emulation (mocked, two companies; real backend: empty list, forbidden company refused); no WebKit, no real device. Long company names rely on the existing `overflow-wrap: anywhere` and were not asserted with a long fixture |
| Dashboard (Home) | UNVERIFIED | rendered in the slice 1 screenshot only, not asserted |
| Chart of accounts | UNVERIFIED | |
| Inventory / warehouse | UNVERIFIED | |
| Parties | UNVERIFIED | |
| Approvals / notifications | UNVERIFIED | |
| Cash / bank | UNVERIFIED | |
| Reports and shared tables | UNVERIFIED | |
| Shared forms, dialogs, Tabs | UNVERIFIED | |

## Slice plan
1. Shell and navigation (this slice).
2. Authentication and company selection (login, MFA, company list): DONE (PR for `feature/mobile-web-auth-company`); step-up and re-authentication dialogs move to slice 3.
3. Shared forms, tables and dialogs: 16px text controls on touch, 44px targets, table behavior (priority columns, scroll affordance), dialog sizing with the virtual keyboard, safe unsaved-changes handling.
4. Core screens: dashboard, chart of accounts, inventory/warehouse, parties, approvals/notifications, cash/bank, reports.
5. Automated mobile regression: mobile projects in the mocked suite, mobile scenarios in the real-backend harness (`docs/E2E-FULLSTACK.md`), WebKit when a CI job can install it, and a real-device checklist. Real devices stay NOT VERIFIED until someone tests them.
