# DS-16 Role, permission and membership administration

Label: DERIVED, derived, needs fidelity review (no approved analogue; G1 OPEN) and OWNER-BLOCKED in part. Route status: the `access/*` routes exist in `AccessEndpoints.cs`; no task owns the screen. Gap: no frontend page for roles/permissions exists on this base (no match in `apps/web/src/pages`), no task of the batch plans owns it, and preset-role content waits for owner Sitting A (`docs/X4-PRESET-ROLES-PLAN.md`; D-254: no widening of existing roles; D-096 privileged when in doubt). Backend routes exist (`access/*`: role create, role permissions set, membership grant, role assign, MFA policy; see `privileged-access-approval.md`). This spec fixes the screen so it can be scheduled; it adds NO permission and NO role.

## 1. Screens (Tabs: Roles, Members, Policy)
**Roles tab:** `DataTable` of roles (name, preset key or "custom", privileged flag; a member count is NOT returned by `GET /access/roles` today, so it is shown only if the contract adds it); preset roles read-only with a lock icon and text (immutable by DB trigger). Detail panel: permission catalog as a grouped, searchable checklist (group by module, scope badge company/branch/warehouse, privileged marker text), changes staged locally and saved as ONE request; privileged changes show the conditional "Approval request id" field (DS-13 section 3).
**Members tab:** membership grant and role assign dialogs (user `SearchPicker` L, role `Combobox` L, scope selector for branch/warehouse permissions); revoke with confirmation; self-lockout is refused by the server: the codes `cannot_modify_self` and `last_administrator` (`AccessService.cs`) are shown translated and enumerated by the A8 catalog test.
**Policy tab:** existing MFA policy page content (`MfaPolicy.tsx`) is reused, not redesigned.
Sticky bar: Save/Cancel; tab `dirty`/`invalid` indicators; identity of the selected role visible from every tab.

## 2. Rules
Server decides effective permissions; the UI shows a read-only "effective access preview" returned by the server if/when an endpoint exists (not designed: MISSING-CONTRACT). Privileged and cross-company roles are never auto-selected (D-096).

## 3. Acceptance
No client-side permission inference; a caller without the admin permission gets a denial page; unsaved selection survives tab switch; AR/EN; keyboard-operable checklist with group expand/collapse; 960x600 detail becomes a stacked section.
