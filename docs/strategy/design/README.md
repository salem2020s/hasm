# Design continuity: index, rules and remaining deliverables

Status: documentation only (2026-12-14). Not an owner approval, not production code. Codex is no longer a blocking dependency: the owner-approved Revision 4/5 package (`docs/QA/design-enhancement/`), `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` and `docs/DESIGN-FIDELITY-DOD.md` remain the binding visual and interaction baseline; this folder only adds MISSING screen specifications on the existing design system (`packages/ui`, shared `Tabs`, tokens, side-docked calculator, adaptive workspace at 1920x1080 / 1366x768 / 960x600, Arabic RTL + English LTR, WCAG 2.2 AA). No new design system, tool or mechanism is introduced; no approved screen is redesigned; no fidelity to an uninspected reference is claimed.

## Index
- [DESIGN-GAP-INVENTORY.md](DESIGN-GAP-INVENTORY.md): every remaining screen/workflow, its task and milestone, and whether an approved reference exists.
- [specs/DS-00-COMMON-PATTERNS.md](specs/DS-00-COMMON-PATTERNS.md): layout at three sizes, component mapping, mandatory states, keyboard/RTL, acceptance template (read first).
- Specs: DS-01 [report screens](specs/DS-01-REPORT-SCREENS.md); DS-02 [purchasing](specs/DS-02-PURCHASING.md); DS-03 [sales and tracked lines](specs/DS-03-SALES-AND-TRACKED-LINES.md); DS-04 [cheques and settlement](specs/DS-04-CHEQUES-AND-SETTLEMENT.md); DS-05 [bank reconciliation](specs/DS-05-BANK-RECONCILIATION.md); DS-06 [recurring documents](specs/DS-06-RECURRING-DOCUMENTS.md); DS-07 [allocation and inter-branch](specs/DS-07-ALLOCATION-AND-INTER-BRANCH.md); DS-08 [FX](specs/DS-08-FX.md); DS-09 [report designer](specs/DS-09-REPORT-DESIGNER.md); DS-10 [print designer and preview](specs/DS-10-PRINT-TEMPLATE-DESIGNER-AND-PREVIEW.md); DS-11 [licensing](specs/DS-11-LICENSING.md); DS-12 [update](specs/DS-12-UPDATE.md); DS-13 [security notices and approval inbox](specs/DS-13-SECURITY-NOTICES-AND-APPROVAL-INBOX.md); DS-14 [data migration wizard](specs/DS-14-DATA-MIGRATION-WIZARD.md); DS-15 [first-run and install wizard](specs/DS-15-FIRST-RUN-AND-INSTALL-WIZARD.md); DS-16 [access administration](specs/DS-16-ACCESS-ADMINISTRATION.md).
- No HTML prototypes were added: the only prototype convention in the repository is the Revision 5/6 interactive lab (`revision-6/Lab/`, `HASM-Revision-5.zip`: it covers more than shell and import, see the gap inventory, but is not a per-screen convention), so specs only.

## The single baseline rules
1. Approved references win: Revision 4/5 and owner decisions D-446/D-447 override any spec here; a conflict is reported once, not resolved silently.
2. Every spec is labelled `derived, needs fidelity review` unless stated. Design gate G1 (DoD: approved reference image and production screenshot side by side) is measured against the NEAREST APPROVED ANALOGUE named in each spec header; for a region no approved reference covers the rule is: derived spec + a Cloud Opus fidelity review of the production screenshots (both locales, three sizes, DoD tool states) + the spec's measurable acceptance criteria, G1 recorded OPEN with a tracker row, and the UI PR is never merged as design-complete on a derived spec alone (DS-00 section 7). A documented derivation is not an accepted design.
3. Shared components and tokens only. Components absent from `packages/ui` are listed in DS-00 section 2 as `NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui)` with a composition fallback; the Local worker MAY NOT create, fork or modify a shared component or add one-off CSS (it uses the fallback or reports the need as a request); width policy declared per screen; Tabs per the permanent standard; every state of DS-00 section 3 implemented.
4. Server decides: no money, status, entitlement or permission logic in the client; refusal codes enumerated against both message catalogs.
5. Gated or inert backends (D-214 closed, D-569, 501 not-enabled) render the gated state, never a fake working screen.
6. Built once for Web and Tauri; platform adapters only for the cases the CLAUDE.md architecture section allows.

## How Claude Local uses the specs
Batch 1 (Local) contains no UI screens (BATCH-1-PLAN: "Frontend: none"); Local uses the specs to keep its API contracts (`docs/api-contracts/*`) sufficient for the screens (every field, filter, refusal code and permission a spec cites must exist in the contract) and to name UI-facing error codes and message keys when it adds route groups. Local never edits these specs, never opens a UI PR from them, and reports a contract gap as a request. The UI units themselves (`T-UI-002..007`) are BATCH-2 and start against contracts.

## Remaining deliverables and the milestone that needs each
| Deliverable | Needed by | Blocked on |
|---|---|---|
| Fidelity review of DS-01..DS-16 against the opened Revision 5/6 labs and, when available, any Codex screen designs | before each UI slice starts (BATCH-2 P4) | a Cloud Opus fidelity review (lab sources and evidence images are readable in the repository, so this is not blocked on tooling; it has not been done for the derived specs) |
| Update HTTP contract (T-UPD-003), then confirm DS-12 | BATCH-2 P3/P4 (T-UI-007) | T-UPD-002/003 |
| FX API contract for 3.18 (c)-(f) and answer Q-FX-008, then finalise DS-08 | T-UI-006 | slices 3.18 c-f |
| Cheque write/settle and allocation write contracts and permission codes (R-1), then finalise DS-04/DS-07 | T-UI-005/006 | owner D-214 gates, T-CASH-004/005, T-AR-001..003 |
| Backup/restore operations UI specification | RELEASE1-ACCEPTANCE G, T-BKP-001..003 | HTTP contract, DP-16/DP-25 (MISSING) |
| Offline drafts / queue specification | T-DSK-001..003 | Q-DSK-001 (MISSING) |
| Tax screens beyond `Taxes.tsx` | T-TAX-001 | owner Q-TAX answers (MISSING) |
| Role/preset administration scheduling (DS-16 has no owning task) | before Release 1 acceptance of access administration | lead assigns a task; Sitting A owner answers for preset content |
| Interactive lab screenshots of the three sizes for each new screen | each UI PR (DOD) | implementation |
