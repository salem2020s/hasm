# V-F-221 Validation of F-221 (user, membership, role and role-assignment administration has no UI)

- **Finding validated:** F-221 (High, "Confirmed defect")
- **Source commit:** audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2; code 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Method:** read-only; re-read the endpoints, the api-client, the Windows preview and test documents, ROADMAP, SRS, PHASE-4.1, DECISIONS, the Revision 4 tracker and the Hasm.Admin command table. No code run.

## Verdict: Partly correct (facts confirmed; "Confirmed defect / High" is overstated; it is a documented, deferred gap with NO owning roadmap phase, plus one real documentation gap)

1. Fact "no UI and no api-client functions": CONFIRMED. `src/frontend/packages/api-client/src/index.ts:1138` has only `listAccessRoles` for the whole `/access/roles|members|assignments|permissions` and `/admin/users` surface (`grep -nE "access/(members|assignments|roles|permissions)|admin/users"` returns that one line). No route in the web app uses it for administration (it is used only by the MFA-policy role picker, `mfaPolicy.test.tsx:32`).
2. "Unknown or forgotten": NOT correct. The gap is already recorded in four places the finding did not cite:
   - `docs/WINDOWS-PREVIEW-2026-12-05.md` section 8.2 (about line 169): "No frontend roles-editor screen exists in `src/frontend/apps` (only the API client), so there is no UI path either." (Slightly inaccurate: the client has one read function, no editor functions.)
   - `docs/QA/design-enhancement/revision-4-tracker/IMPLEMENTATION-TRACKER.md:67` row R4-F14: "Invoice designs, user/role admin, backup/restore screens ... DEF ... No such routes in `App.tsx` ... Wait for workflows/routes"; same wording in `revision-4/IMPLEMENTATION-CHECKLIST.md:20` ("Later | Deferred | ... general user/role administration and backup/restore screens without corresponding routes").
   - `docs/X4-PRESET-ROLES-PLAN.md:90`: "if the roles screen lists preset keys..." (conditional; presumes none yet).
   - ROADMAP.md:595 lists only the cost-center scope assignment screen as open.
3. "SRS requires a UI": NOT established. SRS section 4 (`docs/SRS.md:38-44`) requires local users, optional AD/Kerberos, TOTP MFA, protected emergency account, "RBAC with roles and detailed permissions and company/branch/warehouse scopes" and audit of administrative operations. It names no administration screen. The SRS section 21 acceptance scenarios (21.1-21.10) and `docs/RELEASE1-ACCEPTANCE.md` contain no scenario "an administrator creates a user / assigns a role in the UI". The release scope line (SRS:12) says Windows app + Web "with all accounting and inventory capabilities below", so a UI is arguable only through the general "shared frontend for every business function" rule in CLAUDE.md and the general "Web interface" scope, not through an explicit requirement.
4. "Roadmap phase plans the UI": NO. ROADMAP Phase 4.1 (lines 418-427) is MFA, AD/Kerberos, emergency account, second approval; its UI slices are MFA screens only (PHASE-4.1.md S3 row: "login second step, enrolment, step-up, security settings, policy screen"; S5 "recovery inbox UI"). Phase 4.8 ("menu completeness", ROADMAP:491-500) and Phase 5.3 (final acceptance) are generic and would only catch it if someone interprets "menu completeness" as including it. Therefore the finding's ask "record it in ROADMAP" is valid: today no phase owns it.
5. "CLI/offline administration is the documented intended path for Release 1": PARTLY. It is the documented path for the FIRST administrator and for privileged grants (`Hasm.Admin bootstrap-admin`, `grant-company-admin`, `grant-*-approver`, `grant-cash-account-*`; Program.cs lines 20-28; PHASE-4.1.md:85 even routes those grants through the S4 approval framework). It is NOT documented as the intended path for ordinary staff onboarding: there is no `Hasm.Admin` command that creates a second user (the command table has `bootstrap-admin`, which refuses when an administrator exists, and every `grant-*` command requires an existing login). The only way is the HTTP API.

## Reproduction scenario (what an owner can actually do today on a Windows preview install)

State after `setup-test-environment.ps1` (`docs/WINDOWS-TEST-GUIDE.md:29`): one identity administrator (`bootstrap-admin`), one company, that administrator holds membership + Company Administrator role in it (`grant-company-admin`). Nothing else.

Create a second user (e.g. a clerk) with the UI-less path:
1. Sign in to the app as the bootstrap administrator; enrol TOTP when asked (WIN-005). (Users with `mfa_state=None` skip the freshness requirement, `MfaFreshness.cs:18`; enrolled ones need a step-up within the freshness window for step 4.)
2. Obtain an authenticated HTTP session outside the app: `POST https://localhost:7241/api/v1/auth/login` (cookie jar, header `X-Hasm-Request`, plus the MFA verify call when enrolled), e.g. with PowerShell `Invoke-RestMethod -SessionVariable s`. No shipped script, doc or UI describes this for the Windows preview; the only code that does it is the Playwright harness (`e2e-fullstack`, `e2e-002-authentication.spec.ts:74`).
3. `POST /api/v1/admin/users` body `{"login":"clerk1","displayName":"Clerk One","password":"<14+ chars>","isIdentityAdministrator":false}` (identity-administrator only, `AuthEndpoints.cs:35-36`; response 201 with the new user id). Trial limit of two users is NOT enforced (DEVELOPMENT.md:582).
4. `POST /api/v1/access/members` body `{"login":"clerk1"}` (needs the company selected in the session, `POST /api/v1/session/company`), then `GET /api/v1/access/roles` to find a role id and `POST /api/v1/access/assignments` body `{"userId":"<id>","roleId":"<role id>","scope":"company"|...,"scopeId":null}` (`AccessEndpoints.cs:284-291`; MFA-fresh policy; the grantor must already hold every permission of the role, `cannot_grant_permission` otherwise). Scope strings are those of `TryParseScope`; branch/warehouse scope needs the scope id.
5. Offline alternative for the privileged presets only (needs the user to exist from step 3 and the admin DB environment): `Hasm.Admin grant-company-admin|grant-import-approver|grant-cash-account-manager <login> <company-id>`.

Result: workable for a technical operator, not for an end-user owner. Custom roles: `POST /api/v1/access/roles` and `PUT /roles/{id}/permissions` (If-Match), bounded by the grantor's own permissions.

## Evidence (file:line)
- Endpoints without client or UI: `src/backend/Hasm.Api/Access/AccessEndpoints.cs:70-82`; `src/backend/Hasm.Api/Auth/AuthEndpoints.cs:35-37`.
- Only client function: `src/frontend/packages/api-client/src/index.ts:1138`.
- No offline create-user: `src/backend/Hasm.Admin/Program.cs:20-28` (command table), `:100` (`bootstrap-admin` takes login and optional display name only, refuses when one exists).
- Known/deferred: WINDOWS-PREVIEW-2026-12-05.md:169; IMPLEMENTATION-TRACKER.md:67; IMPLEMENTATION-CHECKLIST.md:20.
- Test-guide gap: `docs/WINDOWS-TEST-GUIDE.md:77` says the import test "needs a second user holding the import-approver role (granted with `Hasm.Admin grant-import-approver`, not done by the script)" but no document says how that second user is created (grant-import-approver requires an existing login). WINDOWS-PREVIEW-2026-12-05.md:126 lists "a second user session" as NOT RUN.

## Business impact
Release 1 cannot be handed to a customer whose second staff member must be created with hand-written HTTP calls; per-branch/warehouse RBAC is unusable without it, and the preview testers cannot exercise separation of duties (import approver, second approver) without API scripting. It does not break accounting integrity or security (all server rules apply to the API path; nothing is bypassed).

## Severity re-assessment
Keep as a Release-1 acceptance blocker candidate but reclassify: **Medium now** as a "Known limitation / unplanned roadmap item" for the internal preview (documented, deferred by the design tracker, backend complete and tested); **High at Phase 5.3** if still absent, because Release 1 cannot be operated by an owner without it. Separate **Low/Medium documentation defect** (new in this validation, not given a new F-ID because it is the same root cause): no document explains how to create the second user on the preview.

## Recommended regression tests (when a screen is built)
As F-221 lists, plus: (a) api-client tests for `createUser`, `listMembers`, `grantMembership`, `assignRole` incl. 428/412, 401 `mfa_step_up_required` retry; (b) component tests AR RTL/EN LTR for the refusal codes `cannot_grant_permission`, `cannot_modify_self`, `preset_role_immutable`, `login_taken`, `weak_password`; (c) full-stack: administrator creates user, membership and branch-scoped role, the user signs in and sees only permitted menu entries and gets 403 on another branch.
Interim documentation fix (no code): a PowerShell snippet in `docs/WINDOWS-PREVIEW-2026-12-05.md` or `WINDOWS-TEST-GUIDE.md` for steps 2-4 above, labelled as technical-operator only.

## Owner approval required
Yes for the sequencing and for adding a roadmap slice (ROADMAP is owner-reserved; the screen adds no accounting rule). A documentation-only snippet for the existing API path needs no owner decision.

## Duplicate check
Searched OWNER-DECISION-PACKAGE-2026-12-05.md, INTEGRATION-STATUS.md, DECISIONS.md, ROADMAP.md, PHASE-4.1*.md, SRS.md, RELEASE1-ACCEPTANCE.md, UI-DESIGN-IMPLEMENTATION-ROADMAP.md, Revision 4 tracker/checklist, WINDOWS-* docs and Hasm.Admin Program.cs for user administration, role editor, roles screen, access administration, admin/users, second user. No further finding recorded; no distinct new issue found, so no F-305..F-309 used.
