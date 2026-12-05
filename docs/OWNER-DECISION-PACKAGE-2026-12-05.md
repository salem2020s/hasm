# Consolidated owner-decision package (prepared 2026-12-05; NOTHING here is approved or decided)

**Status.** DRAFT for the owner. Every recommendation is a PROPOSAL of the preparing agent, labelled "Proposal". No item is decided by this document; items stay open (and only the slices they name stay blocked) until the owner answers once, after which the answer is recorded once in `docs/INTEGRATION-STATUS.md` and `docs/DECISIONS.md`. Decisions already recorded by the owner are cited, not re-asked.

**Relation to the package of 2026-12-04.** `docs/OWNER-DECISION-PACKAGE-2026-12-04-CONSOLIDATED.md` (Decisions 1 to 4) has no recorded answer in `docs/INTEGRATION-STATUS.md` or `docs/DECISIONS.md` as read on 2026-12-05. Its four items are carried forward below (items 3, 4, 5, 6) in short form, with the full options in that file, so one reply can cover everything. Items marked NEW are not in the earlier package.

**How to answer.** Reply per item number, for example "1 proposal; 2 B; 7 defer". Unanswered items block only the slices named under "Stays blocked meanwhile"; independent work continues.

**Facts are cited from the repository at `origin/main` as read on 2026-12-05; where a fact comes from the lead's report and is not yet in a repository document, it is marked "reported".**

| # | Topic | Kind | Blocks |
|---|---|---|---|
| 1 | Preset roles exclude whole feature families (bootstrap admin cannot use them) NEW | security/product | purchasing, cash vouchers and transfers, flow mode, commercial accounting, reconciliation, stock export usability |
| 2 | Merge-gate early failure and the backend/frontend path-filter gap (protected workflow change) NEW | protected CI | reliability of ordinary merges |
| 3 | Protect operational documentation and agent configuration (CODEOWNERS, ci-guard PROTECTED list, 1B) | protected policy | none directly |
| 4 | Standing authorization framework for additive migrations (4B) | governance | idle migration capacity |
| 5 | Attachment quota, alert and scanner defaults (2) | product policy | Phase 3.12 quota/scan slice |
| 6 | Historical inventory valuation, D-319 versus OD-4 (3B) | accounting definition | RR-2 informational columns |
| 7 | Zero-amount accounting operations (S3e receipt, S4d-6 zero-value follow-ups) NEW | accounting | S3e activation, S4d-6c reading |
| 8 | Data migration and opening balances (R5-OD3, OD4, OD5; roadmap 3.27) | migration policy | 3.27 and R5-C |
| 9 | Revision 4 display and pagination decisions D1 to D3 | UI policy | R4-F12, R4-F13 |
| 10 | Revision 6: German, language-pack trust, preference contract NEW | schema/security/review | any German work |
| 11 | S4d3 blockers: 5i, 5j, 5k/OQ-A, D-353 reading | accounting/safeguards | S4d3-5i, 5j, 5k |
| 12 | Release blockers V-10 and V-11 (stay open) | release | HASM 1.0 acceptance |
| 13 | Operational limitation: lost scheduled runs, cause unknown NEW | operations | none (monitoring) |
| 14 | Shared `.field-row` layout defect follow-up (D-431) NEW | UI shared component | sized rows on the tax rule form |
| 15 | Known flake of `errorCodes.test.ts` and the recurring red-main cause NEW | notes | none |

---

## 1. Preset roles exclude whole feature families (NEW)

**Decision needed.** How the permission codes that exist in the catalog but are in no preset role become obtainable (or stay unobtainable) in a real installation.
**Why.** Verified in code (read-only audit for the Windows preview): the Company Administrator preset is computed as all catalog codes `.Except(...)` the purchasing, cash accounts, cash vouchers, cash transfers, flowmode, commercialaccounting, reconciliation and stockbalance.export families plus approval codes (`src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` line 449). Preset roles are immutable (`preset_role_immutable`, `AccessService.cs` lines 433, 473). Creating or editing a custom role needs the actor to hold every code company-wide (`cannot_grant_permission`, `AccessService.cs` lines 386-387 and 436-437; `PermissionCatalog.cs` `CanGrant`, lines 514-522). Consequence: through the roles API and the UI no user, including the bootstrap administrator, can obtain these codes; there is no frontend roles editor in `src/frontend/apps`. **Exceptions that exist (review PR-509 M-1):** system migration 0036 (`SystemDatabase/Migrations/0036_cash_account_presets.sql`) added the dedicated presets Cash Account Manager (cash accounts view, create, update, activate) and Cash Account Sensitive Viewer (view, sensitive view) (`PermissionCatalog.cs` lines 464-466), assigned OFFLINE by `Hasm.Admin grant-cash-account-manager` and `grant-cash-account-sensitive-viewer <login> <company-id>` (`Hasm.Admin/Program.cs` lines 25-26, 110), and likewise the Commercial Document Closer preset (`grant-commercial-document-closer`, migration 0041). So the cash ACCOUNTS family (and the cash account movement report, which checks `CashAccountsView`, `Cash/CashMovementReport.cs` lines 33-35) is obtainable by an operator; cash vouchers, cash transfers, purchasing, flow mode, commercial accounting, reconciliation and stock export have no preset and no grant command, so they cannot be obtained at all. The comment on `company.stockbalance.export` (a company administrator "may assign it explicitly through the ordinary role model") is not true under the rule above. Source: `docs/WINDOWS-PREVIEW-2026-12-05.md` section 8.2 (on the unmerged branch `docs/windows-preview-2026-12-05`, no PR; not on `main`); D-254 (preset roles need a reviewed paired-trigger migration).
**Options.**
- A. Keep fail-closed for Release 1 and until each module is accepted; document that these modules are not usable (status quo; no migration).
- B. Widen the Company Administrator preset itself with a family when it is accepted (reviewed migration, D-254 paired-trigger pattern); every company administrator then holds the family and the roles API can pass it on to custom roles. Simple for testers, but each widening is an owner-visible permission change and enlarges the most privileged role.
- C. Follow the existing pattern for the other families: a dedicated preset per family (system migration, D-254 paired trigger) with an offline `Hasm.Admin grant-<family>-...` command, exactly as migration 0036 did for cash accounts (`grant-cash-account-manager`), so an operator can delegate a family without widening the Company Administrator; audited; no UI change. This needs a new preset migration (as in B, but a separate preset instead of widening the Company Administrator) plus the offline command; a command without a preset does not exist today.
- D. Change `CanGrant` so a company administrator may grant any catalog code (not recommended: weakens the escalation guard that the roles API relies on).
**Proposal: C (the established 0036 pattern) for families accepted for Release 1, A for the rest; B (widening the Company Administrator preset) only for a family the owner explicitly wants every administrator to hold.** D is not recommended.
**Implications.** Security: B and C keep the escalation guard; D removes it. Accounting: none directly (these codes gate access, not postings). Usability: cash accounts and the cash movement report are testable today after `grant-cash-account-manager`; until B or C, cash vouchers and transfers, purchase orders, the flow-mode policy screen, commercial accounting setup, the reconciliation report and the stock export button cannot be exercised by acceptance testers.
**Stays blocked meanwhile.** Acceptance testing of the families without a preset; nothing else.

## 2. Merge-gate early failure and the path-filter gap (NEW; PROTECTED workflow change)

**Decision needed.** Authorization to change protected CI files (`.github/workflows/**`, `.github/required-checks.json`, `tools/verify/**`) to fix three defects, under the CI-change rule (one consolidated owner instruction; reversible, independently reviewed PR; no check weakened).
**Why.** (a) Main CI went red twice on 2026-12-05: after PR 497 and after PR 500 (repository evidence: PR 502, subject `fix(i18n): AR/EN text for invoice_link_after_accounting (main Frontend red after PR 497)`; the Frontend run of PR 500's merge commit `a9337a7f` concluded `failure`, run 47497585492, repaired by PR 508, reported). Both PRs added backend error codes without Arabic and English text; the frontend test that checks error-code parity did not run on those PRs because `.github/workflows/frontend.yml` runs on pull requests only for `src/frontend/**`, `assets/branding/**` and the two frontend workflow files (lines 9-11), so a backend-only PR skips it, while `push` to main runs it. (b) Reported: for backend PRs the skipped self-hosted twin of `postgres-integration` makes `merge-gate` fail early (before the hosted job finishes). (c) Reported: a cancelled duplicate `merge-gate` run is counted by the ruleset as a failure of the required check. Sources: `.github/workflows/merge-gate.yml`, `.github/required-checks.json`, `docs/CI-GATE-HARDENING.md`, OWNER-2026-12-04-CI-GATE-HARDENING (authorized F-1..F-9 only; this is a new defect class).
**Options.**
- A. No CI change; rely on authors and reviewers to run the frontend parity test locally (status quo; red main will recur whenever a backend PR adds an error code).
- B. Add the parity test (error codes in `src/backend` versus `src/frontend` catalogs) to the backend PR path as an additional always-run check or extend `required-checks.json` so backend-code changes also require `frontend-build-test`; fix the merge-gate twin handling so a skipped self-hosted twin is a legitimate conditional skip, not a failure, and make duplicate/cancelled `merge-gate` runs not count. One reversible PR, measured against `docs/CI-BASELINE.md`.
- C. B plus run the full frontend suite on every PR (simplest, costs minutes on backend-only PRs).
**Proposal: B**, delivered as one PR with regression tests for the early-failure and cancelled-duplicate cases and an independent review; C only if B proves hard to scope.
**Implications.** Security/gates: strengthens (more required checks apply); risk is a mis-scoped path filter that leaves a required status pending, which the PR's tests must cover. Cost: some extra CI minutes.
**Stays blocked meanwhile.** Nothing is blocked; until fixed, authors must include AR/EN texts for every new error code and reviewers must check it manually.

## 3. Protect operational documentation and agent configuration (carried forward, Decision 1B of 2026-12-04)

**Decision needed.** Whether `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `.claude/agents/**` and `.claude/settings*.json` are added to `.github/CODEOWNERS` and to the `ci-guard` PROTECTED list (so a PR touching them fails until the owner approval label is set). Reported low finding: `scripts/ops/classify-changes.sh` does not classify the reference file as security-sensitive (PR 479 L-8).
**Why.** Obligations moved verbatim into the reference file stay binding, but only a sentence in `CLAUDE.md` and agent discipline protect that file today. Source: `docs/OWNER-DECISION-PACKAGE-2026-12-04-CONSOLIDATED.md` Decision 1 (options A to C there).
**Options.** A. CODEOWNERS entry only (intent, no mechanical effect); B. CODEOWNERS plus the `ci-guard` PROTECTED list for those paths; C. B plus `scripts/session/**` and `scripts/ops/**`.
**Proposal: B** (closes the real gap at the cost of a rare label step; it is not an independent control while V-10 is open).
**Implications.** Security: B/C make silent weakening of binding rules require an explicit approval step. No accounting effect. Editing the PROTECTED list is itself a protected change (needs this instruction).
**Stays blocked meanwhile.** Nothing; the sentence in `CLAUDE.md` stays the only protection.

## 4. Standing authorization framework for additive migrations (carried forward, Decision 4B)

**Decision needed.** Whether additive company-database migrations inside an already approved design may proceed under a standing two-class framework instead of one owner authorization each.
**Why.** Each additive migration currently stops for authorization; D-354 covers only S4d-6 and S4d3-5. Source: package of 2026-12-04 Decision 4 (class definitions there); D-354; `docs/OWNER-DECISIONS-2026-12-02.md` Addendum 2 B1.
**Options.** A. Status quo; B. standing framework with Class A (non-accounting additive, e.g. an index or scan-result table) and Class B (accounting, security, permission, audit, guard functions: always owner-approved), each entered in the Migration authorization ledger and reviewed; C. broad authorization (not recommended).
**Proposal: B**, with the reviewer's class confirmation recorded in every migration review and D-354 left exactly as written.
**Implications.** Accounting/security protections unchanged (Class B). Migrations remain forward-only and permanent (the loader refuses DROP; generated names are never reused).
**Stays blocked meanwhile.** Each Class A migration waits for its own authorization.

## 5. Attachment quota, alert thresholds and scanner defaults (carried forward, Decision 2)

**Decision needed.** Confirm the defaults of the Phase 3.12 slice, already merged to `main` by PR 488 (merge commit `73de0e25`, D-412), which the lead chose under D-223: quota per company **10 GiB**, warning **80%** and critical **95%**, scanner timeout **30 s**, all configurable; antivirus scanning fail-closed (an unscanned file is never treated as clean), quarantine encrypted, scanner on loopback only.
**Why.** D-223 (owner) delegated safe operational defaults to the lead, so the numbers are in force as the lead's choice; this item asks the owner only to CONFIRM them or name other values, and alerts exist only as the level returned by the usage endpoint (no screen, not editable in the application). Sources: package of 2026-12-04 Decision 2; D-223; D-412; ROADMAP OD-10 (Trial quota is a licence-policy value, Phase 4.2). Note for installers: since PR 488 the settings `Hasm:Attachments:Quota:*` (default 10 GiB) and `Hasm:Attachments:Scanner:*` exist on `main`; the scanner mode defaults to Off (files stored unscanned, stated in the audit record and usage view), so a Windows preview performs no malware scan unless an operator installs and configures a ClamAV daemon.
**Options.** Quota 5 / **10** / 25 GiB / by licence tier; thresholds 70/90, **80/95**, 90/98; timeout 10 / **30** / 60 / 120 s.
**Proposal: 10 GiB, 80%/95%, 30 s**, then administrator screen and per-company persisted limits as follow-up slices.
**Implications.** Accounting: none (attachments are evidence, not postings). Security: fail-closed scanning, audited refusals; an Off mode must stay development-only.
**Stays blocked meanwhile.** Any release claim about malware scanning (the quota/scan slice is merged, PR 488 `73de0e25`; the scanner defaults to Off).

## 6. Historical inventory valuation, D-319 versus OD-4 (carried forward, Decision 3B; Phase 3.8E RR-2)

**Decision needed.** The definition of informational "last purchase price" and "average cost as of a past date" in the stocktaking/valuation-as-of-date report.
**Why.** `docs/REPORTING-REQUIREMENTS.md` leaves them open; `docs/ROADMAP.md` OD-4 records a DEFAULT that is not an owner decision and is not implementable as written (price entries have no validity history); D-319 records the question as open. Source: package of 2026-12-04 Decision 3 (contradiction and options there).
**Options.** A. Adopt OD-4 as written (needs an additive migration for price validity history and waits for purchasing); B. data-available definitions now (last purchase price from the latest posted receipt on or before the date; informational running average from the ledger; labelled informational); C. ship quantities and official book value only, add columns later.
**Proposal: B**, recorded as the owner definition replacing OD-4's default, with C as fallback per column. The official accounting valuation stays the only figure feeding statements, postings and stored costs in every option.
**Implications.** Accounting: official value untouched; informational columns have no posting effect.
**Stays blocked meanwhile.** RR-2 informational columns only.

## 7. Zero-amount accounting operations (NEW consolidation)

**Decision needed.** (a) Whether a goods receipt with no amount (S3e) may be approved, and under what valuation source; (b) whether the S4d-6 zero-value mandate already recorded needs any further decision.
**Why.** (a) The S3e inbound effect takes its amounts only from an explicit `IReceiptValuationSource`; production registers neither the effect nor a source, and the only shipped source values nothing, so every line would be refused `receipt_amount_required` (fail-closed; pinned by `tests/integration/Hasm.Api.Tests/PhysicalTrackProductionGateTests.cs`; PR 500, D-422). A receipt of free goods or a receipt before the purchase price is known is therefore refused rather than valued at zero. (b) For S4d-6 the owner answered 2026-12-03 (OWNER-S4D-6-ZERO-VALUE, OPTION 2): record zero-value recognition and reconciliation events WITHOUT a journal entry when no financial posting is genuinely required, with mandatory conditions (complete quantity tracking, see the register row `OWNER-S4D-6-ZERO-VALUE ANSWER` in `docs/INTEGRATION-STATUS.md` lines 425 to 429); PR 458 (migration 0053) and PR 471 are merged inert. Remaining open reading: whether the same "record without journal" rule extends to receipts.
**Options for (a).** A. Keep refusal (current behaviour, D-422): a receipt line without an amount from a valuation source is REFUSED `receipt_amount_required`, and a zero receipt amount is refused too; there is no explicit-zero path today, so free goods cannot be received until a decision. B. Allow an explicit zero amount with an audited reason code and no journal (consistent with Option 2). C. Value from the purchase order price when present, refuse otherwise.
**Proposal: A until purchasing (3.15 S3 onward) supplies a real valuation source, then C; B (a new, deliberate explicit-zero path, which does not exist today) only for a documented free-of-charge receipt class.** (a) is a proposal only; the S3e effect is inert in production regardless.
**Implications.** Accounting: stock cost layers must never be created without a defensible value; zero-cost layers distort average cost. Usability: free goods need a deliberate path.
**Stays blocked meanwhile.** Activation of the S3e inbound effect (it is unreachable in production anyway).

## 8. Data migration and opening balances (R5-OD3, R5-OD4, R5-OD5; roadmap 3.27)

**Decision needed.** The twelve topics of `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md`: scope, cutoff and timezone, historical modes, opening versus control balances, FX tolerance, references, trial semantics (opening-only loads versus the Trial limit), post-cutover adjustment (R5-OD3, topics 1 to 12); authorization, separation of duties, retention and legal hold, evidence access, backup ownership (R5-OD4, topics 9 to 11); per-format approval and the confirmed deferral of update, merge, overwrite and automatic posting (R5-OD5).
**Why.** Roadmap 3.27 (Critical, "Blocked, owner items R5-OD3..OD5, no code; design pilot PR #477 open") cannot start without them; overwrite and automatic posting stay unauthorized. Sources: `docs/ROADMAP.md` line 70; `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md` lines 28, 85 to 87; the package file (options and recommendations per topic there).
**Options.** Per topic in the package; the package states that "accept all recommendations" is sufficient for topics 1 to 12 except topics 6 and 8 (which need their own choice).
**Proposal: accept the package's recommended options for topics 1 to 5, 7, 9 to 12, and answer 6 and 8 separately** (read the package before answering; this summary does not replace it).
**Implications.** Accounting: opening balances and cutoff define the first posted history of every migrated company; wrong choices are expensive after go-live. Migration tooling will need migrations (item 4 framework applies).
**Stays blocked meanwhile.** Roadmap 3.27 and the R5-C migration wizard beyond the isolated read-only pilot.

## 9. Revision 4 display and pagination decisions D1 to D3

**Decision needed.** D1 density (add "Standard" to Compact/Comfortable; migration of stored legacy "compact"); D2 page-size allow-list and clamps (O-3); D3 remembering the last tab for read-only report families.
**Why.** They block R4-F12 and R4-F13 only. Source: `docs/QA/design-enhancement/revision-4-tracker/IMPLEMENTATION-TRACKER.md` lines 33, 65-66, 95-97, 113.
**Options.** D1: (a) keep two densities; (b) three, legacy compact maps to Standard; (c) three, legacy compact becomes the new Compact. D2: (a) keep 25/50/100/200 and all clamps; (b) one global maximum; (c) add 10. D3: (a) ephemeral only; (b) per-user/company/screen preference.
**Proposal: D1 (b), D2 (a), D3 (a)** as the tracker recommends (no visual change for existing users; nothing changes in paging; editors stay ephemeral).
**Implications.** UI only; D1 (b) adds a per-user preference value (the server preference contract is touched only if values are added, see item 10).
**Stays blocked meanwhile.** R4-F12 and R4-F13.

## 10. Revision 6: German, language-pack trust, preference contract (NEW; German is not part of the current preview)

**Decision needed.** (a) Approval to widen the server per-user language preference contract to accept a third language (schema-owner approval); (b) the trust model for managed, signed language packs; (c) who performs the German terminology and accounting-language review.
**Why.** `main` now holds the Revision 6 owner-review package (PR 503, merge `ecb54cca`: `docs/QA/design-enhancement/revision-6/`, with `Master-review.md` describing the typed language registry, the untrusted-until-validated signed pack model and the financial-invariant rule) and the Revision 6 foundation slice 1, language registry and effective-language resolution (PR 505, merge `7d65852a`); the branch `feature/r6-l10n-german-pilot` records the team decisions D-424 (`contentLanguageOf`) and D-426 (three inert German preparation slices, German stays `bundled: false`), routine D-048 frontend decisions; PR 510 (German bundling plan, installer language) was not merged when this was written and was not read by the author of this package; the per-user language preference is stored server-side (system migration 0043, `/api/v1/me/preferences`, PR 326/328), so widening its accepted values is a schema/contract change owned by the schema owner, not a UI change. Signed packs add a trust boundary (key custody, revocation, update channel), which touches Phase 4.5 signing. German accounting terms need independent review: the glossary and terminology rules of `docs/VISUAL-LOCALIZATION-QA.md` and the Arabic terminology slice (D-338) show the standard; no human sign-off may be claimed without it (`docs/VERIFICATION-BACKLOG.md`).
**Options.** (a) A. widen the contract by a reviewed additive change when German work is approved; B. keep two languages until a language-pack design exists (status quo). (b) A. built-in languages only for Release 1; B. managed signed packs with a published trust model (needs its own design and security review); C. unsigned local packs (not recommended). (c) A. an external accounting/editorial reviewer named by the owner; B. defer German.
**Proposal: (a) A when German is scheduled, (b) A for Release 1 and B designed afterwards, (c) A (owner names the reviewer).** Nothing about German is built or claimed now.
**Implications.** Security: signed packs are code-adjacent content; unsigned ones are not acceptable. Accounting: German terms must not change meaning of postings or reports.
**Stays blocked meanwhile.** Widening the server language contract, managed language packs, and any claim that German is bundled, reviewed or accepted. Unbundled German pilot work behind the registry may continue (owner directive of 2026-12-05, as reported), without any production use of German.

## 11. S4d3 blockers (Phase 3.13 COGS clearing)

**Decision needed.** The four open readings recorded for slices 5i, 5j, 5k and S4d-5b. Sources: `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` (slices at lines 39-41, 72-80; OQ-A at line 92); `docs/RESTART-HANDOFF.md` line 30 (register entry S4D3-BLOCKERS-2026-12-04 on the 5j branch); `docs/PHASE-3.13-S4D-6A-REACHABILITY-REPORT.md`; DECISIONS D-353, D-375.
- **11.1 (5i) shape-2 carrier rule.** Separate mode, invoice-based revenue: which (K, C) holder pair the invoice header names where deliveries were issued under different holders. Proposal: the plan's rule (header names one pair, the per-line holder stays in the 0051 issue-line records) with the choice stated in the slice. Blocks 5i.
- **11.2 (5j) re-creation permission code.** The manual re-creation of a cancelled reclass journal needs its own permission (OQ-7, approved: "separate permission and audit evidence"). Corrected fact (reported by the lead, matches the code structure): a new permission code is a code-catalog entry in `PermissionCatalog.cs` and needs no migration; the earlier register wording ("system migration outside the D-354 ledger", `docs/RESTART-HANDOFF.md` line 30) is proposed here to be corrected in the register once the owner confirms; only a PRESET assignment would need a migration (item 1). Options: A. new dedicated code `company.commercialaccounting.recreate` (privileged resource, in no preset, like its siblings); B. reuse `approve`. Proposal: A (separate duty, per OQ-7). Blocks 5j.
- **11.3 (5k / OQ-A) lift of the COGS refusals.** Whether D-354 L5 covers BOTH step 1 of the allowlist procedure (explicit approval of the replacement body of guard function `f_8b49ace7`) and step 5 (the explicit merge instruction), plus the interim state (database guard lifted, service flag closed). Plan default: NO; request all three once, consolidated, when slice k is ready. Proposal: keep NO now and answer when 5k is ready, with a line-by-line second review of the new body. Blocks 5k only.
- **11.4 (S4d-5b / D-353) open reading and rounding.** D-353 open item (b): each partial delivery is prorated from the line total, so a non-final delivery can be refused (`accounting_residual_negative`) and stay Pending with later deliveries of that line; the measurement in the reachability report found 399 of 5,670 (band 1) and 124 of 25,830 (band 2) delivery compositions refused, all on non-final events, in a deliberately small enumeration (worst-case stress, not a production frequency). Options: A. accept (document the Pending state; the recovery path needs its own design, D-351); B. change the allocation method (new owner decision, planner change); C. add an operator override with audit. Proposal: A now, with the Pending-document recovery design as follow-up. Blocks S4d-5b and S4d-8 activation.
**Implications (all).** Accounting: COGS clearing remains OFF (`ClearingEnabled` false in production); nothing here activates posting. Safeguards: guard-function changes are permanent (no DROP; additive correction only adds refusals).

## 12. Release blockers V-10 and V-11 (stay open)

**Decision needed.** None now; recorded so the owner sees them in one place and so they are not mistaken for resolved.
**Why.** V-10: independent approver identity for protected changes (agent PRs are authored as the owner, so GitHub cannot require an approval the author cannot give; the independent-review rule rests on process and the agent-settable `ci-change-approved` label). V-11: protection of workflow files and `tools/verify/**` against deliberate modification by the development identity (the Claude GitHub App holds Workflows and Checks write; permissions managed by Anthropic). Both are HASM 1.0 release acceptance blockers, accepted by the owner for INTERNAL development only (OWNER-2026-12-04-IDENTITY-RISK). Source: `docs/VERIFICATION-BACKLOG.md` lines 16-17; `docs/review-records/CI-GATE-AUDIT-2026-12-04.md`.
**Options.** Remain open (required). Closing needs a distinct author or approver identity or reduced App permissions, verified by throwaway PRs. A question to Anthropic (can Cloud push or author PRs with an App installation token) is open and reported; it needs the owner to ask, not an agent.
**Proposal: keep both open and release-blocking; the owner asks the Anthropic question.**
**Stays blocked meanwhile.** HASM 1.0 release acceptance (not internal development, not the internal Windows preview).

## 13. Operational limitation: lost scheduled runs, cause unknown (NEW; reported)

**Decision needed.** None; acceptance of a documented limitation, or a request for investigation.
**Why.** Reported by the lead: scheduled executions (watchdog/rotation style schedules) were lost at least once and the cause is not known; the repository contains the external watchdog package (`docs/SESSION-WATCHDOG-SETUP.md`) and session-rotation tooling, but no root-cause record. The preparing agent has no evidence beyond the report and states none. Consequence: schedule-dependent steps (session rotation, shutdown deadlines) cannot be assumed to fire; the durable state in the repository and `scripts/session/session-lock.sh` are the recovery means.
**Options.** A. Accept and document: do not depend on any schedule for correctness; humans or the lead check state at session start (status quo). B. Ask for an investigation with logs once the owner supplies access to the scheduler (an owner-side or privileged step). C. Add a repository-side heartbeat check at session start that reports a missed schedule.
**Proposal: A now, C as a small non-protected follow-up, B if it recurs.**
**Stays blocked meanwhile.** Nothing.

---

## 14. Follow-up for the owner or the next session: shared `.field-row` layout defect (NEW; proposed)

**What.** PR 513 (field-size adoption batch 2, merged as `0adf5dd4`) records D-431: on the tax rule form, a sized row exposed a Chromium layout defect tied to `container-type: inline-size` on the shared `.field-row` (after the tax select changed a second time the row and its fields had no layout box until a forced reflow; removing the container type made it disappear). The tax rule form therefore keeps its previous layout. D-431 records the probe result: a local observer over 175 existing QA tests in AR and EN at 1920x1080, 1366x768 and 960x600 found no `.field-row` collapse on any screen on `main` or in PR 512; the positive control (the tax rule form at `a28f4803`) reproduced it. The exposure is a form with a re-rendering sibling next to the row. Chromium only (Firefox and WebKit not installed). Proposed shared fix recorded in D-431: replace the container type with wrapping that does not depend on a container (flex-wrap), or restrict the container to a wrapper without siblings, and add the probe as a guard spec. Source: D-431 on `main`.
**Proposal.** The next session assesses all `.field-row` users in Chromium and the Tauri WebView2 and either changes the shared rule (a `packages/ui` token/CSS change under the UI standard, independent review, screenshots in both locales) or documents a restriction. No owner decision on accounting or security is involved; listed here because a shared-component change is cross-screen.
**Stays blocked meanwhile.** Sized rows on the tax rule form only.

## 15. Known flake and a recurring red-main cause (NEW; notes, no decision)

* `errorCodes.test.ts` (frontend) is a heavy scan with a 5-second timeout: reported to fail under load but pass when run alone; it is the test that catches untranslated backend error codes (see item 2). Proposal: raise its explicit timeout or split the scan in a normal test PR (not a protected file); until then a failure under load must be re-run alone before it is read as a defect, and must never be skipped.
* Main went red twice on 2026-12-05 (PR 497, PR 500) because backend error codes were added without Arabic and English text while the frontend test did not run on backend-only pull requests: this is item 2 (protected workflow change), stated there with the evidence.

## What is NOT in this package
Decisions already recorded (OWNER-2026-12-02, -03, -04 rows of `docs/INTEGRATION-STATUS.md`); OQ-9 and the tax slice S4d-7; undo of zero-value records; Q-A for S4d3-5k beyond item 11.3; the P1/P2/P3 pilot storage choice; `.claude/agents/**` protection beyond item 3; anything concerning the Windows preview build (see `docs/WINDOWS-PREVIEW-2026-12-05.md`; its only owner-visible finding is item 1).
