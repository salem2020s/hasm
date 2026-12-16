# LB-MASTER-03-FULL — preparation and runtime handoff, 2026-12-16

Status PREPARED_NOT_ADMITTED / HOLD PENDING INDEPENDENT REVIEW, M2 INTEGRATION AND OWNER TARGET CHECK. ChatGPT has completed candidate preparation and candidate runtime changes on existing claude/lb-master-03-full-prep; no product changes, PR, launch, merge, or active installation.

## Delivered
- Unified both Cloud preparation halves, full 19-candidate inventory, slice specifications, reconciliation, dependency map, file scope, review/launch package.
- Reusable new-only backend/docs package console and task-aware Windows owner bridge, regression tests. Original lb-next and V4 unchanged. Exact runtime candidate at 587530cdedc5829d1412d78d1e5933e4d6080ff6, identities/results in RUNTIME-VALIDATION.md.
- Backend first-admission proposal: 11 candidate slices, 23 exact new paths + separate evidence wildcard; 8 held (B-5, B-7, two E2E and four UI). No active admission. BACKEND-PACKAGE-ADMISSION-TEMPLATE.json explicitly unapproved.
- Eight targeted test groups pass against SHA256-matched excerpts, incl disposable real git delivery. Full console test suite, independent review and Windows/WSL not executed here. No exact candidate paths exist on the inspected Cloud, Local and six active branch heads; final reservations still must be verified.

## External gates
1. M2 independent review is now published: claude/lbm-02full-review @ 1c64aaeba14a36d98ef6ac4613eb8b015313ecd9, REQUEST CHANGES (0C/0H/4M/10L). Cloud owns resolution, integration and final base. M-01/02 need Local-scope tests or honest disposition; M-03/04 Cloud defects and partial disposition. No direct merge from divergent branches. Local can continue authorized M2 corrections if lead assigns them; don't start M3 on unreviewed base.
2. Independent runtime/bridge/package review and exact-head offline full tests; Windows/WSL target validation. See RUNTIME-VALIDATION and REVIEW-REQUEST. No installation before approval.
3. Lead final source/ownership/permission/contract checks, final admission and exact pin; actual owner phase-check/readiness and owner-mediated launch. See OWNER-LAUNCH.

No further preliminary planning needed. Next action is lead review/validation and M2 integration, then final pin and owner launch; do not silently bypass gates.

## Latest owner directive — preserve established workflow and tools
Owner explicitly requires no change to the working mechanism or procedure used in previous packages, and no new tools. This takes precedence over earlier candidate installation proposals. Existing deployed console, bridge, setup, delivery, protections and agent workflow remain unchanged. The alternate console/bridge files previously authored on this preparation branch are uninstalled review candidates, not an authorized replacement or additional deployed tool. Do not install, activate, merge or adopt them as a new mechanism. No further runtime tooling additions under this directive. The lead must identify a compatible already-approved existing route for the final scope, without bypasses or weakening protections; if none exists, report that precise incompatibility instead of launching. Any narrowly scoped compatibility change to an existing tool requires explicit clarification/approval before adoption.

R2 candidate source corrections were pushed before this directive: 5b75d4f9 (console), a53d2479 (bridge), cc10c649 (tests). They address independent review findings structurally; the new bytes have NOT been tested or independently re-reviewed. Earlier SHA256 and test results apply only to the original R1 candidate, not R2. Mandatory semantic content and secret review remains; the lexical tripwires are not a C# security parser. Two Linux runbook candidates held for reservation overlap; reduced planning template contains 9 phases, 21 proposed exact paths plus evidence, still NOT admitted. Cloud owns every M2 post-delivery correction; do not send Local corrections. Final base, approved existing route and target verification remain open. No launch ref or installation authorized.


## Latest stable-base reconciliation — supersedes older full-M2-integration startup gate

Cloud proposed main e1da178973991a8bea7467e3de24829a9cf6ba94. Exact tree inspected. Unrelated M2/PG work need not delay independent Local slices. See updated RECONCILIATION.md for source details and direct dependencies. Full final review/integration requirements unchanged.

LB-2 and LB-3 are NOT available new work: already implemented on local/lb-launch 3a9ee7f0, ancestor of Cloud integration 17232b50, with all implementation/test files present in both that integration and local/lb-next. Do not reassign any LB-1/2/3 implementation. Current main omits those files; that is not proof of remaining work. Cloud owns residual integration, reviews and corrections.

On main, B-3/B-4/B-6 are conditionally eligible components; B-4 finality remains held. QA-03 existing test coverage already extensive, no verified gap; LNX-02 lacks fixtures on main. B-1/2 full scope needs ReportDefinitionCatalog, not on main. DOC guides held. The 9-phase/21-path template is a broader unapproved planning record, not an actual admission on this base. Exact path absence verified on four trees; final reservations and contract checks remain.

No installed runtime/bridge change, no additional tools. The pre-existing LB console is fixed to a completed historical assignment and base; LB-NEXT fixed profile also incompatible. No approved launch route found. Prior alternate runtime remains an uninstalled candidate, not adoption authority. Need genuinely substantial deduplicated scope, existing-route compatibility decision and final exact pin. No independent task should wait on unrelated Cloud PG failures. No changes to product code, no launch.


## Latest five-slice scope — 2026-12-16
Supersedes historical 19/11/9-phase planning counts and the earlier full-M2 integration gate. Cloud base record at 4bc400410da4477ef0576ba29763aedf2a046eab, proposed code tip b83fc1f6c8d79fff322954a01633900af378f6b1, tree 0edfeed8fc05e8e7e33cbca85869305cba7a9ca1. Base builder reports four byte-identical prerequisite copies (three source and one test), 0 build errors, 238 pre-existing warnings, filtered 517/0/0. Full unit/API/PG/CI not run; independent prerequisite review pending. No final launch pin.
Inactive template now 5 slices B-1/2/3/4/6, 17 exact new paths + evidence glob (18 entries). Removed QA-03, DOC-01/02 four files, LNX-02; added OperationalAlertSnapshots.cs and OperationalAlertSnapshotsTests.cs. B-4 IsFinal false; B-6 adapters over existing replica/licence/disk readers, no audit-age reader. No E2E, Linux, UI or prior delivered work. Scope/template and assignment aligned with actual BASE-RECORD; previous documents are historical, not authority.
ChatGPT independently verified untruncated exact tree listings: no exact path/ancestor/subtree or evidence-prefix collision on candidate b83fc1f6, integration 5397751d3dd923332eb04289ea4d5dd424cb729b, local/lb-next 5f152374. Actual final reservations and scope still lead-owned. This is preparation only. No new runtime or adoption, no modification of existing tools. Existing checker compatibility remains unresolved and owner approval required for any minimal existing-tool change. No launch, merge, PR, migration, protected file or installed-tool change. M2 corrections and unrelated PG tests remain Cloud work, not startup conditions.
