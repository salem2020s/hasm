# DS-13 Security notices and approval inbox (system approvals, privileged-change inputs)

Label: CONTRACT-DERIVED (`security-notices.md`, `privileged-access-approval.md`, `notification-center.md`), BASELINE-DERIVED from the built Notification Center (`apps/web/src/notifications/NotificationCenter.tsx`), derived, needs fidelity review. Nearest approved analogue: the built Notification Center (production). Route status: security-notice READ side wired, mark-read NOT built (`security-notices.md` line 3); system-approval sources have no adapter. Task: T-UI-007 (CT-2-F6). Not inspected: branch `origin/codex/privileged-approval-read-design` beyond its file list (it contains the MFA-policy approval-id field).

## 1. Security notices (me-scoped)
Entry from the user menu / notification panel section "Security". `GET /api/v1/me/security-notices?unread=&take=` newest first (default 50, max 200), `unread-count` badge with `capped` ("200+"). List item: time, translated text (`textAr`/`textEn` supplied by the server; client picks the UI language, never composes text), `aboutYou`/`forAdministrators` chip, read state. Mark-read is NOT built (runtime role lacks grants, D-597): no mark-read control; unread state is display only, and the panel says nothing implying acknowledgement.

## 2. Approval inbox
Existing NC inbox (waiting for my decision, 13 source keys) is the pattern; system-level sources (party proposals, privileged access, legal-hold release) are not covered by an adapter yet: spec only the presentation: same list columns (source, kind, number/date, requested by, amount, age, stage), same deep links, decisions only through the source's own route with `If-Match` revision; the inbox never decides. System approvals appear in a separate section "System" visible only to identity administrators; the offline approval framework (`Hasm.Admin approval-*`) is NOT operable from the UI.

## 3. Privileged-change dialogs (MFA policy, role create, role permissions, membership grant, role assign)
Conditional field "Approval request id" (GUID shape check only, `M`, `autocomplete=off`) shown only in those dialogs; on `approval_required` / `approval_unavailable` show the existing localized refusals and keep the whole form state; never log or echo the id into URLs; helper text states the id is created and approved offline by two different administrators (the UI does not create or approve).

## 4. Acceptance
No decision control in the inbox for items the server did not offer; notices never expose other users' identity; AR/EN; keyboard operable list with Enter = open; 960x600 panel is a drawer that preserves the underlying form.
