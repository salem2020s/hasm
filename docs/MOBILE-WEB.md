# Mobile web browser compatibility (owner-authorized Web enhancement)

Status: slice 1 of the programme (audit, app shell and main navigation). This is a responsive-layout enhancement of the EXISTING Web app. It is not a native mobile app, not a separate frontend and changes no business rule. The architecture is unchanged: browser -> HTTPS -> ASP.NET Core -> PostgreSQL; a browser never talks to the database. Authentication/MFA, RBAC, company and branch isolation, session security, CSRF, segregation of duties and audit are unchanged; there is no offline posting and no persistent credential storage. The Windows Desktop (Tauri) client and desktop browsers keep their experience: the shell below the breakpoint is the only thing that changed.

## Supported browsers (statement)
Target: current Chrome on Android, current Safari on iPhone and iPad (tablet layouts), plus current desktop Chrome, Edge, Firefox and Safari. "Target" is the design goal; the verification status per screen is in the table below and is NOT yet a certification.

Supported minimum for the navigation drawer: Safari 15.4 (iOS/iPadOS 15.4), Chrome 102, Firefox 112, because the drawer uses the `inert` attribute. On an older engine (for example Safari 15.0 to 15.3) `inert` is ignored: the page behind the open drawer is not made inert (it stays reachable by assistive technology and Tab order outside the trap is not blocked by `inert`). The keyboard focus trap, `aria-modal="true"` on the dialog and the backdrop still apply, and the closed drawer is still hidden (`visibility: hidden`), so navigation keeps working there with a weaker modal isolation. This fallback was not exercised on a real old Safari.

## Emulation vs real devices
| Coverage | State |
|----------|-------|
| vitest (jsdom) interaction tests of the shared drawer | done in slice 1 (jsdom has no layout engine; `matchMedia` is mocked) |
| Chromium mobile EMULATION (Pixel 7 profile: touch, mobile user agent; 360, 412 and 768/820 px viewports) in the mocked Playwright smoke suite, `e2e/mobile-shell.spec.ts` | done in slice 1, shell and navigation only |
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
| All forms (login, MFA, company, every screen) | Text controls are 14px (`--text-ui`) / 15px: iOS Safari zooms the page when a field under 16px gets focus | High | 3 (shared form controls) |
| All screens | Buttons, inputs, table-row buttons are 28 to 40px high; 44px is only applied to the shell in slice 1 | Medium | 3 |
| Login / MFA / step-up | Card layout is fluid (max 26rem, 40px controls). OTP fields already use `inputMode="numeric"` and `autoComplete="one-time-code"`; password handling must not be weakened | Low | 2 (verify) |
| Company selection | Fluid list of full-width buttons; long names wrap (`overflow-wrap: anywhere`) | Low | 2 (verify) |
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

## Screen status (everything is UNVERIFIED unless tested)
| Screen / area | Status | Evidence |
|---------------|--------|----------|
| App shell and main navigation (360, 412, 768 px, Arabic and English) | PARTIAL | vitest plus Chromium emulation; no WebKit, no real device |
| Header, company and user controls at 360px | PARTIAL | Chromium emulation (inside viewport, height at least 44px, no sideways scroll) |
| Login | UNVERIFIED | |
| MFA enrolment / verification / step-up | UNVERIFIED | |
| Company selection | UNVERIFIED | |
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
2. Authentication and company selection (login, MFA, step-up, re-authentication, company list), including keyboard and autofill checks that do not weaken password or one-time-code handling.
3. Shared forms, tables and dialogs: 16px text controls on touch, 44px targets, table behavior (priority columns, scroll affordance), dialog sizing with the virtual keyboard, safe unsaved-changes handling.
4. Core screens: dashboard, chart of accounts, inventory/warehouse, parties, approvals/notifications, cash/bank, reports.
5. Automated mobile regression: mobile projects in the mocked suite, mobile scenarios in the real-backend harness (`docs/E2E-FULLSTACK.md`), WebKit when a CI job can install it, and a real-device checklist. Real devices stay NOT VERIFIED until someone tests them.
