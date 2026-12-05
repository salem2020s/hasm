# F-240: Company MFA policy is judged for the SELECTED company only; `/api/v1/me/notes` and `/api/v1/me/preferences` serve data scoped to ANOTHER company named in the request

- **Finding ID:** F-240
- **Title:** Company MFA policy (D-167) bypass for company-scoped personal notes and preferences addressed by an explicit `companyId`
- **Severity:** Low
- **Classification:** Suspected issue (the enforcement behaves as coded; the gap is between the company-MFA-policy intent and the company scope these two routes accept)
- **Area:** 8, company isolation / session and authn (MFA enforcement paths)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Api/Auth/MfaPolicies.cs:30-35` (`MfaCompanyPolicyHandler`: evaluates only `s.SelectedCompanyId`)
- `src/backend/Hasm.Api/Notes/PersonalNoteEndpoints.cs:44` (default policy), `:76-94` (`companyId` taken from the query), `:107` (`body.CompanyId` on create)
- `src/backend/Hasm.Infrastructure/Notes/PersonalNoteService.cs:90-100, 137-143` (only an active-membership check for the named company)
- `src/backend/Hasm.Api/Preferences/PreferenceEndpoints.cs:42, 75-118` (same pattern; doc comment at :32 states the default policy applies to the SELECTED company and the named `companyId` is only membership-checked)

## Evidence
`MfaPolicies.cs:30-35`:
```csharp
if (s.MfaState != MfaState.None && s.MfaVerifiedAtUtc is not null) { context.Succeed(requirement); return; }
http.Items[MfaEnforcement.EvaluatedCompanyItemKey] = new MfaEnforcement.EvaluatedCompany(s.SelectedCompanyId);
if (s.SelectedCompanyId is not { } company) { context.Succeed(requirement); return; }   // no company selected: no company policy applies
if (!await policies.RequiresMfaAsync(s.UserId, company, http.RequestAborted)) { context.Succeed(requirement); return; }
```
The `company_selection_changed` guard that protects company endpoints lives in `AccessEndpoints.ResolveActor` (`AccessEndpoints.cs:113`), which the notes/preferences routes do not use; they read the company from the request instead:

`PersonalNoteEndpoints.cs:93-94`:
```csharp
if (!TryScope(http, out var companyId, out var globalOnly)) return Error(400, "invalid_scope");
return Map(await svc.ListAsync(userId, new PersonalNoteFilter(companyId, globalOnly), ...
```
`PersonalNoteService.cs:90-91,100`:
```csharp
private static async Task<bool> MemberAsync(... Guid? companyId ...) => companyId is not { } c || await AccessService.IsActiveMemberAsync(conn, tx, userId, c, ct);
...
if (!await MemberAsync(conn, null, userId, filter.CompanyId, ct)) return ...Forbidden...
```
`GET /api/v1/me/notes/{id}` (`:97-101`) and the unfiltered list return company-B notes too (visibility is membership only, `PersonalNoteService.cs:53-55`).

Scenario: user U is a member of companies A (MFA policy off) and B (policy `all`), and has no authenticator (MfaState None). `SelectCompanyAsync` correctly refuses B (`mfa_enrolment_required`). But a password-only session with A or no company selected passes the default policy and can list, read, create, change and delete U's notes and preferences tied to company B (`?companyId=<B>` or by id).

## Impact
Company B's owner has mandated a second factor for every member; a password-only session (for example after a stolen password) still reads free-text notes the user wrote about company B (body up to 15000 characters, D-306) and changes B-scoped preferences. Notes are "not company data" by D-306, so impact is limited to what users write in them; no ledger, inventory or other company-database data is reachable (those routes go through `ResolveActor` and the selected company). Hence Low.

## Recommended action
For a request that names a company scope (query `companyId`, body `CompanyId`, or a stored note/preference row whose `company_id` is non-null), evaluate `ICompanyMfaPolicyEvaluator.RequiresMfaAsync(userId, thatCompany)` and refuse with the same `mfa_enrolment_required` / `mfa_step_up_required` answers when unmet; for unfiltered lists, hide rows of companies whose policy the session does not satisfy (same treatment as rows of a company the user has left). Alternatively record an explicit decision that personal notes/preferences are exempt from the company MFA policy.

## Owner approval required
No for the fix (it tightens an existing owner-approved policy, D-167, on routes added later by D-297/D-306). Yes only if the team prefers to record an exemption instead.

## Confidence
High that the code behaves as described (read end to end); medium on severity/intent (D-306 calls notes "not company data").

## Proposed verification tests
- API test: user member of A (policy off) and B (policy all), MfaState None, session with A selected: `GET /api/v1/me/notes?companyId=B`, `POST /api/v1/me/notes {companyId:B}`, `GET /api/v1/me/notes/{idOfBNote}`, `PUT /api/v1/me/preferences/columns?companyId=B&screen=x` must be refused (403 `mfa_enrolment_required`), and the unfiltered list must not contain B notes.
- Same with no company selected.

## Duplicate check
Grepped `docs/DECISIONS.md` (D-167, D-297, D-306), `docs/INTEGRATION-STATUS.md`, `docs/ROADMAP.md`, `docs/RESTART-HANDOFF.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for note/preference + MFA: D-297(6) and D-306(6) state the routes run under the DEFAULT policy ("the selected company's MFA policy"); no decision or known limitation addresses a named non-selected company. No existing finding in `docs/QA/findings/2026-12-05/`.
