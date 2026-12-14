# Design continuity: pattern baseline, index and effort

Status: documentation only (2026-12-14). Not an owner approval, not production code. OWNER DIRECTIVE (binding): no independent visual specification per screen. The owner-approved Revision 4/5 design system, the shared shell and `packages/ui` components, tokens, typography, spacing, layout and interaction patterns are the single authoritative baseline for Local and Cloud (`docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md`, `docs/DESIGN-FIDELITY-DOD.md`, `docs/QA/design-enhancement/revision-{4,5,6}`). A screen is an instance of a reusable page pattern, adapted to its functional needs; an individual reference exists only for a genuinely new interaction or large contract-specific content. No new design system, component library or process is introduced; AR RTL and EN LTR, responsive resizing, keyboard navigation, scrollbar behaviour and the approved calculator side panel are inherited from the baseline. Codex is not a blocking dependency.

## Index
- [PAGE-PATTERNS.md](PAGE-PATTERNS.md): the 13 reusable patterns (PP-1..PP-13) with production instances, composition and pattern rules, and the MAPPING TABLE of every remaining screen to pattern(s), screen-specific delta and task. Start here.
- [DESIGN-GAP-INVENTORY.md](DESIGN-GAP-INVENTORY.md): the 26 remaining screens/workflows and whether an approved reference exists.
- [specs/DS-00-COMMON-PATTERNS.md](specs/DS-00-COMMON-PATTERNS.md): common rules every pattern inherits (layout at three sizes, component mapping and the register of NEW SHARED COMPONENT REQUESTs, mandatory states, keyboard, RTL, acceptance template A1-A11, G1 handling, route status).
- Delta references (kept only where justified in the mapping table): DS-01 [report registry](specs/DS-01-REPORT-REGISTRY.md); DS-02 [purchasing](specs/DS-02-PURCHASING.md); DS-03 [sales and tracked lines](specs/DS-03-SALES-AND-TRACKED-LINES.md); DS-05 [bank reconciliation](specs/DS-05-BANK-RECONCILIATION.md); DS-09 [report designer](specs/DS-09-REPORT-DESIGNER.md); DS-10 [print designer and preview](specs/DS-10-PRINT-TEMPLATE-DESIGNER-AND-PREVIEW.md); DS-14 [data migration wizard](specs/DS-14-DATA-MIGRATION-WIZARD.md); DS-15 [first-run and install wizard](specs/DS-15-FIRST-RUN-AND-INSTALL-WIZARD.md). Deleted and folded into the mapping rows: DS-04, 06, 07, 08, 11, 12, 13, 16.
- [REVIEW-DESIGN-SPECS.md](REVIEW-DESIGN-SPECS.md): historical independent review of the earlier per-screen specs.
- No HTML prototypes: the only prototype convention is the Revision 5/6 interactive lab.

## Rules (unchanged and binding)
1. Approved references win (Revision 4/5, D-446/D-447/D-477); a conflict is reported once, not resolved silently. Fidelity is claimed only to references actually opened (PAGE-PATTERNS section 1 lists them).
2. G1 for a region with no approved analogue: pattern parity with the production instances + Cloud Opus fidelity review of the production screenshots (both locales, three sizes, DoD tool states) + the acceptance criteria; recorded OPEN with a tracker row; never merged as design-complete on a derived spec alone (DS-00 section 7). Independent design-fidelity review by an Opus agent is part of integration of every UI slice; Cloud stays responsible for design consistency.
3. Shared components and tokens only. A needed control that does not exist is a Cloud-owned request (DS-00 section 2, corrected: report parameter bars use `CollapsibleFilters`, no Disclosure request); Local never creates, forks or modifies a shared component or adds one-off CSS.
4. Server decides money, status, entitlement and permission; refusal codes enumerated against both message catalogs. Gated or inert backends render the gated state. Built once for Web and Tauri.

## How Claude Local uses this
Local may implement its assigned UI from the patterns plus the mapping delta, with the Local UI tests it can run; tests Local cannot run (screenshots at three sizes, browser/geometry, native Windows/Tauri) are run by Cloud without reassigning the scope. Local keeps its API contracts (`docs/api-contracts/*`) sufficient for each row's fields, filters, codes and permissions, never edits the shared catalogue, and reports a contract or component gap as a request. Batch 1 contains no UI (BATCH-1-PLAN: "Frontend: none"); the UI units `T-UI-002..007` are BATCH-2.

## Remaining deliverables
| Deliverable | Needed by | Blocked on |
|---|---|---|
| Opus fidelity review of the 13 patterns against their production instances and the opened Revision 4/5/6 references (once, not per screen) | before the first UI slice of each pattern (BATCH-2 P4) | none (sources are in the repository) |
| Cloud build of the NEW SHARED COMPONENT REQUESTs (MultiSelectPicker, ChartView, OutlineTree, ProgressList/StepTimeline; Disclosure only for a non-filter region) | T-UI-003 (OutlineTree, ChartView), T-UI-005/006 (MultiSelectPicker), T-UI-007 (ProgressList); fallbacks exist for all | Cloud assignment |
| Update HTTP contract (T-UPD-003), FX API contract and Q-FX-008, cheque/allocation write contracts and permission codes (R-1), Q-DSK-001, Q-TAX | mapping rows 12, 10, 9, 18, 21 | named owner/contract items |
| Backup/restore operations UI (row 17), role administration scheduling (row 16, no owning task) | release acceptance | contract and DP-16/DP-25; lead assigns a task and owner Sitting A answers |
| Glossary entries for the FX terms (row 10) | before the FX screens | independent review |
| Screenshots of the three sizes in both locales for each new screen | each UI PR (DoD) | implementation |

## Design effort and critical path (ESTIMATE; recomputed on the pattern basis)
Scope: design-side work remaining before and around the UI slices, NOT the implementation or its tests (those are the T-UI-001..007 and T-WIN rows of BATCH-2-PLAN). Human-equivalent = a senior designer/reviewer working alone; expected AI = agent time at an assumed ratio of about 1:3 (an assumption, not a measurement; the BATCH-2 plan hours are agent-hours on a different basis and are not comparable). No effort figure existed before this pass; the "previous" column is the per-screen model this directive replaces (16 specs, each needing its own fidelity review and finalisation: 3 h review + 2 h finalisation human-equivalent per spec).
| Item | Previous per-screen model (h, human / AI) | Pattern model (h, human / AI) |
|---|---|---|
| Fidelity review: 16 per-screen reviews vs 13 patterns reviewed once (about 2.5 h each; 11 patterns have production instances, so the review is a comparison) | 48 / 16 | 33 / 11 |
| Finalising specs: 16 per-screen vs 8 delta references (about 2 h each; mapping rows need no separate finalisation, only the contract updates tracked in the table above) | 32 / 11 | 16 / 5 |
| New shared components (Cloud): MultiSelectPicker 8, ChartView 12, OutlineTree 10, ProgressList 4, Disclosure 2 | 36 / 12 | 36 / 12 |
| Total | 116 / 39 | 85 / 28 |
Saving: about 31 h human-equivalent (27 percent) and 11 h expected AI time, plus no per-screen review cycle for the 8 folded screens. The pattern review is a one-time cost recovered by every later instance.
Critical path of design: (1) review of PP-4 (about 2.5 h human, under 1 h AI) before T-UI-002 starts; (2) OutlineTree and ChartView requests (about 22 h human, about 7 h AI, or the documented fallbacks at no cost) before the full T-UI-003 designers; (3) PP-12 review before T-UI-004. These chains are at most about one working day of AI time and never longer than the BATCH-2 chains that gate the UI tasks (`T-UI-003` AFTER RPT-006/PRT-001, `T-UI-002` AFTER RPT-004/RPT-001, `T-UI-005` AFTER PUR-002/SAL-003/CASH-005, `T-UI-007` AFTER LIC-003/UPD-003/IDN-006/MIG-008). Design is therefore no longer a critical-path item for any T-UI task; contract wiring, owner decisions (D-214, D-569, Sitting A) and the Revision 5/6 owner items remain the binding constraints. Native Windows/Tauri evidence (rows 12, 15) is NOT VERIFIED until a real Windows run.
