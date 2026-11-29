# HASM - Phase 3.13: the "exactly one inventory movement per delivered quantity" invariant (DESIGN, docs only)

**Status: TEAM PROPOSAL for the consolidated owner decision package. It is NOT owner-approved and decides nothing.** Documentation only: no code, no schema, no migration, no activation. Written 2026-11-29 on `origin/main` `3e832fab`. It answers the owner's business invariant of 2026-11-29 (quoted in section 1) and the open findings M1, M2 and M3 of the independent review of PR #271 (3.13-S3d, draft, branch `feature/3-13-s3d-separate-outbound`, record `docs/review-records/PR-271-separate-outbound-s3d-review.md` on that branch, reviewed head `67f71349`; that branch is not modified by this document). Labels: **[APPROVED: source]** settled by the SRS, the ROADMAP or a recorded owner decision; **[AS BUILT: file]** read in the code on `main`; **[TEAM]** a routine technical proposal under D-048 (binds nobody until a slice records it in `docs/DECISIONS.md`); **[OWNER]** a business-workflow or accounting question reserved to the owner (section 7; each has a fail-closed default); **[PROVISIONAL]** a labelled proposal on a business point that the owner must confirm; **[UNVERIFIED]** not confirmed in the code. No decision ID, audit code or migration number is allocated here (numbers follow merge order, `docs/INTEGRATION-STATUS.md`).

## 0. Answer in one paragraph

Both are necessary. A **pre-approval document relationship** is necessary because S2 links only two APPROVED documents (D-075), so at the moment a direct-mode invoice or a delivery executes its movement no relation to the other document exists, and the system cannot know that two movements concern the same goods (D-272 (4) on the S3d branch). A **schema change** (one additive company migration) is necessary because the duplicate and missing cases can be written by paths that the service does not control, and because the present guards do not see them: the S2 caps are per link kind, so an order line can be both "fulfilled" by a delivery and "invoiced" by a direct-mode invoice and move twice (finding F-4 below); the S3b event guard does not bind the event-line quantity to the document line, so a second or an oversized event of a separate-mode document is not refused (F-2); and the generic stock reversal route can undo the movement of a commercial document behind its back (F-1). The recommended solution (option D, section 5) is: a per-document **physical role** fixed at creation, a **draft-time source reference** that becomes the S2 link inside the approving transaction (the in-transaction link entry point already planned by `docs/PHASE-3.15.md` section 7.1, delivered once), and **derived-sum guards** in PostgreSQL (no stored counter), with S3c/S3d and every flagged type kept inert until all of it is merged and the owner has answered the questions of section 7 that shape the migration.

## 1. Sources read, verified facts and new findings

**Owner business invariant (2026-11-29, as given to the team):** each physically delivered quantity generates EXACTLY ONE inventory movement, never a duplicate and never a missing one; direct-mode invoices and separate-mode deliveries must not produce conflicting inventory effects for the same delivered quantity; conflicting document combinations are rejected safely; partial deliveries, quantities, reversals, concurrency and audit integrity are considered; the invariant is enforced at the appropriate approval and posting boundaries; S3d cannot be activated until it is satisfied.

**Approved rules relied on (not re-decided):** SRS 7.2/7.3 (two modes; direct: stock moves once at invoice approval; separate: at delivery/receipt approval, the invoice moves nothing; never duplicated), SRS 19.2 (one effect per business event), 19.3, 19.7. D-051 (cancel of an approved document only before any stock or ledger effect). D-052 (mode chosen per document at draft creation, frozen at approval). D-075 (LEAD, owner-reviewable: links need both documents approved; linked documents stay approved). D-076/D-201 (tolerance 0, partial fulfilment, short close without invented movements). D-200 (orders and quotes: no physical effect, no automatic reservation). D-203 (returns need an original and a remaining returnable quantity). D-205, D-206, D-215 (counting), D-216 (separate execution and accounting states), D-257 (no silent reservation). TEAM readings D-270 (S3b), D-271 (S3c, including the activation condition (9)), D-272 (S3d, on the PR #271 branch only).

**Verified on `main` `3e832fab` [AS BUILT]:**
* `DocumentLinkService.CreateAsync` (`src/backend/Hasm.Infrastructure/Commercial/DocumentLinkService.cs`, about lines 62-140) checks approval, party, currency, branch, the registered type pair, the line caps and the per-kind sums; it does not look at the mode or at physical events (review M1). It opens its own transaction (`Mutate`), so it cannot be called inside another document's approval.
* The S2 guard (`tools/schema/company-0030-document-links.cjs`, function `FnGuard`) caps the sum **per kind**: links of kind 1 from a source line never exceed its quantity, links of kind 2 from the same line never exceed it either, independently.
* The S3b guards (`tools/schema/company-0044-physical-event.cjs`): event only for an approved document of the same mode, one event for a direct document (ordinal 1), unique event key, unique stock document and costing operation per event, `LineCount` exact at commit, one event line per document line **per event**, event-line quantity `> 0 AND < 1000000000`. There is **no** cap of event-line quantity against the document line, and **no** rule across events of a separate-mode document.
* `StockPostingManagementService.ReverseAsync` and `StockPostingService.ReverseAsync` (`Inventory/StockPosting.cs` about line 463, `Inventory/StockPosting.Reversal.cs` line 33) reverse any executed stock document for a holder of `company.stockdocs.reverse`; nothing in `Inventory/` refers to `DocumentPhysicalEvent` (searched).
* `CommercialDocumentService.HasEffectsAsync` returns `false` (a hook for later slices); the cancel of a document with an event is refused by the 0044 document guard.
* S3c (`CommercialDirectOutboundEffect`, merged by #261) is inert: no production type is flagged (`PhysicalTrackProductionGateTests`).

**Findings (all inert today because production flags no type; each must be closed before activation):**

| Id | Kind | Finding | Where it is closed (section 6) |
|---|---|---|---|
| M1 (review PR 271) | duplicate | a kind-2 link from an executed delivery line into a DIRECT-mode invoice that executed its own event is accepted; the "invoiced" quantity hides two movements | G2 + code refusal at link time and at reference validation |
| M2 (review PR 271) | **missing** | a document of a delivery type approved in DIRECT mode returns `None` and moves nothing; with a separate-mode invoice the goods are delivered and invoiced with zero movement | role 2 forces separate mode (CHECK) + G5 completeness |
| M3 (review PR 271) | process | the S3d plan rows still promise "loser refused"; no explicit activation condition | section 6.7 activation conditions; plan rows re-cut by the S3d PR |
| F-1 (new) | **missing** | the generic stock reversal route can reverse the stock document of a commercial physical event; the commercial document still reads "delivered" with a net-zero stock effect, and a later commercial return would reverse a second time | G6 + service refusal |
| F-2 (new) | duplicate and missing | the event-line quantity is not bound to the document line: a second event of a separate-mode document for the same line, an event line larger than the line, or an event covering only part of the lines with a matching `LineCount` is not refused by PostgreSQL | G1 + G5 |
| F-3 (new) | consistency | the event-line quantity (commercial unit, D-271 (6)) is not bound by PostgreSQL to the base quantity of the stock document line that moved | tested reconciliation; optional guard (RR-6) |
| F-4 (new) | duplicate | because S2 caps are per kind, an order line of 10 can be fulfilled 10 by a delivery (kind 1) AND invoiced 10 by a direct-mode invoice (kind 2): 20 units move for 10 ordered | G3 cross-kind execution cap |
| F-5 (new) | **missing** | a type that should execute (an invoice or a delivery type) but is registered without its effect approves silently with no movement; nothing at composition or in PostgreSQL notices | registry role + composition validation + G5 |

## 2. The invariant, stated per quantity unit

### 2.1 Definitions [TEAM]

* **Stock-bearing line:** a commercial line whose item is a stock item (the S3a mapping refuses non-stock items with `non_stock_item`; mixed service lines are RR-5).
* **Physical role of a document**, fixed at creation from the type registry and immutable: **0 none** (quote, order: D-200; never an event), **1 executes in direct mode** (invoice: one movement at approval in direct mode, none in separate mode), **2 executes always** (delivery note, goods receipt: always separate mode, one movement at approval), **3 return** (sales or purchase return: the reverse movement, S3f).
* **Executing document:** role 2, or role 1 in direct mode. **Executing line:** a stock-bearing line of an executing document.
* **Executed quantity** `E(l)` of an executing line: the sum of its outbound or inbound (kind 1 or 2) event-line quantities. **Returned quantity** `R(l)`: the sum of return event lines (kind 3 or 4) of return documents linked (S2 kind 3) to `l`.
* **Source line:** the line a link starts from. **Execution allocated to a non-executing source line** `X(s)`: the sum of links of kind 1 or 2 from `s` into executing lines.
* **Coverage** `C(t)` of a stock-bearing line `t` of a separate-mode invoice: the sum of kind-2 links into `t` from executing lines.

### 2.2 Invariants (each is a PostgreSQL commit-time truth, section 6.2, and a property test, section 6.4)

* **I1 exactly once per executing line:** every executing line of an APPROVED executing document has exactly one outbound or inbound event line, and `E(l)` equals the line quantity (whole-line execution, D-272 (2)). Neither `E(l) = 0` (missing) nor `E(l) > qty` or two event lines (duplicate) can commit.
* **I2 no execution on non-executing documents:** a role-0 document, a role-1 document in separate mode, and any document that is not approved, has no outbound or inbound event (D-200, SRS 7.3).
* **I3 no movement for the same goods twice through a relation:** no link of kind 1, 2 or 4 connects two executing lines (closes M1).
* **I4 the source is never over-executed:** for every non-executing source line `s`, `X(s) <= qty(s) - shortClosed(s)` across kinds (closes F-4; tolerance 0, D-076/D-201).
* **I5 every invoiced stock quantity has its movement (separate mode):** for every stock-bearing line `t` of an approved separate-mode invoice, `C(t) = qty(t)` (delivery-first default; if the owner allows invoice-before-delivery, OQ-1, I5 becomes the derived open item "invoiced, not delivered" instead of a commit rule, and the migration is written accordingly).
* **I6 coverage never exceeds what moved and stayed out:** for every executing line `l`, the sum of kind-2 links from `l` plus `R(l)` never exceeds `E(l)` (a returned unit is not invoiced again in separate mode; a credit after invoicing is the accounting side of D-203, S4).
* **I7 returns are bounded:** `R(l) <= E(l)` per original executing line (S3f1, D-203 "remaining returnable quantity").
* **I8 a movement is undone only by its commercial return:** the stock document of a physical event is never reversed by the generic stock reversal path, and a document with an event is never cancelled, sent back to draft or materially edited (D-051, 0044; closes F-1).

### 2.3 Per unit, per situation

| Situation | Rule |
|---|---|
| One line, one document | I1: one event line, quantity equal to the line, in the approving transaction; a refusal rolls back the whole approval (S3c atomicity). |
| Partial delivery | one delivery document per shipment, each line executed wholly (D-272 (2)); the order line's remainder is `qty - X(s) - shortClosed(s)`; several deliveries against one order line are serialized by I4. |
| Partial invoicing (separate) | the invoice line takes kind-2 links from one or more delivery lines; I6 keeps each delivery line's invoiced plus returned within what moved; residual amounts are D-204 (S4). |
| Over-delivery or over-invoicing | refused (I4, I6, the 0030 per-kind caps), tolerance 0. |
| Return or reversal | a return document (role 3) linked by kind 3 to the original executing line moves the goods back (S3f); I7 bounds it; the original movement stays (append-only); I8 forbids the side door. Whether a return reopens the order line is OQ-4 (default: no). |
| Cancellation | draft or submitted: no effect exists, nothing to undo. Approved without effect: D-051 cancel; approved with an event: refused (0044 guard). A source document with links stays approved (D-075). A cancelled source referenced by a draft makes that draft's approval fail (`source_not_approved`), never move. |
| Correction of a wrong executed document | only by a linked return (and, for the price side, the S4 correction path); never by edit, cancel or generic stock reversal (I8). |

## 3. Document-mode combinations: who creates the one movement, what is rejected

Proposed behaviour (TEAM, built on SRS 7.2/7.3; the rows marked OQ depend on an owner answer and show the fail-closed default). "Order" means an approved role-0 document (D-200: it never moves).

| # | Combination (same goods) | The ONE movement is created by | Result |
|---|---|---|---|
| 1 | direct-mode invoice alone | the invoice's approval | allowed |
| 2 | order -> direct-mode invoice (kind 2) | the invoice's approval | allowed; I4 caps the invoice against the order line |
| 3 | separate-mode delivery alone (no invoice yet) | the delivery's approval | allowed; the line is "delivered, not invoiced" (derived) |
| 4 | delivery -> separate-mode invoice (kind 2) | the delivery's approval; the invoice moves nothing | allowed; I5 requires full coverage at the invoice's approval |
| 5 | order -> delivery (kind 1) -> separate invoice (kind 2) | the delivery | allowed |
| 6 | separate-mode invoice with no delivery reference | nobody (would be a missing movement) | **REJECTED** at approval (`invoice_not_covered_by_delivery`) unless OQ-1 allows invoice-before-delivery |
| 7 | delivery -> DIRECT-mode invoice (kind 2) (M1) | would be two | **REJECTED** at reference validation, at approval and at the public link route (`link_between_executing_documents`); PostgreSQL I3 |
| 8 | order 10 -> delivery 10 (kind 1) and the same order -> direct invoice 10 (kind 2) (F-4) | would be two | **REJECTED**: the second to approve is refused (`quantity_already_executed`); PostgreSQL I4 |
| 9 | order 10 -> delivery 6 and order -> direct invoice 4 | delivery for 6, invoice for 4 | allowed by the invariant only if OQ-3 allows both modes in the company; the 6 delivered are then invoiced by a separate invoice (row 4) |
| 10 | document of a delivery type in DIRECT mode (M2) | nobody | **REJECTED** at create, update, submit and approval (`mode_not_allowed_for_type`); PostgreSQL CHECK role 2 => separate |
| 11 | flagged/executing type registered without its effect (F-5) | nobody | **REJECTED** at composition (the application refuses to start) and at commit (I1) |
| 12 | delivery of 12 for an order line of 10 | - | **REJECTED** (I4, tolerance 0) |
| 13 | second event for the same delivery line (F-2) | - | **REJECTED** (I1) |
| 14 | return of 4 against a delivery of 10 (kind 3) | the return document (reverse movement, S3f) | allowed, `R <= E` (I7); valuation per D-203/S3f2 |
| 15 | generic stock reversal of the stock document of an invoice or delivery (F-1) | - | **REJECTED** (`stock_document_owned_by_commercial_document`), I8 |
| 16 | direct-mode invoice and an UNRELATED delivery for the same goods (no shared order, no link) | would be two | NOT detectable by any relation (RR-1); prevented only by the company mode policy of OQ-3 (default: one mode per flow) |
| 17 | invoice before delivery (OQ-1 = allowed) -> delivery referencing the invoice (kind 1) | the delivery | only if OQ-1 allows it; then I4 caps deliveries against the invoice line and "invoiced, not delivered" is an open item |
| 18 | purchase side (receipt, supplier invoice, purchase return) | the receipt (separate) or the direct supplier invoice | the same rules with inbound kinds; the 3.15 plan's GRNI clearing (S6) already needs the receipt reference at invoice approval |

## 4. Enforcement points

### 4.1 Boundaries

| Boundary | What is checked | Why there |
|---|---|---|
| Draft save and submit (service) | type role and allowed mode (M2); each source reference: the source document is approved, same party, currency and branch, the type pair is registered, the kind is allowed for the pair of roles (no executing-to-executing, M1), the quantity is within what is left NOW (advisory, not a reservation: D-200, D-257); references are part of the submit fingerprint (material, like the lines, D-064) | early, readable refusals; no lock is held and nothing is reserved |
| **Approval boundary (decisive)** | inside ONE transaction: the status becomes approved, the references become S2 links through the in-transaction link entry point, the movement (event, stock document, costing) is created for an executing document, the counting hook (O-4) and the audit; PostgreSQL I1-I7 are evaluated by the guards and at commit | the only moment when the movement is created, so the only moment where duplicate and missing can both be refused atomically |
| Link boundary (public route, after approval) | the same guards (I3, I4, I6); no link can add a second movement or hide one | the route stays for relations made later (for example order -> delivery after the fact), but it can never be the place where a conflict is resolved, because by then the movement exists |
| Posting boundary (S4, accounting) | one ledger effect per event key; a separate invoice posts no stock value for covered quantities; explicit accounting-pending state (D-202, D-216) | the ledger half of "exactly one stock and one ledger effect"; not part of this design except that it reads the same relations |
| Reversal boundary | generic stock reversal refused for commercial stock documents (I8); returns through S3f only | closes F-1 |

### 4.2 Lock order and concurrency (extends the S3 breakdown's "Lock order" paragraph and D-271)

Required order for the approval of a document whose role is not 0 [TEAM]:
1. the company branch advisory lock (`CompanyBranchService.LockKey1/LockKey2`, as S3c);
2. `FOR UPDATE` of the approving commercial document;
3. the referenced SOURCE documents `FOR SHARE` in id order (as the 0030 guard);
4. all commercial lines involved (the approving document's lines and every source line) `FOR NO KEY UPDATE` in id order, BEFORE any sum is read;
5. **pre-lock phase** (resolution proposed for D-271 (9)): the rows the in-work stock steps will lock (items, warehouses and branch `FOR SHARE`, stock positions `FOR UPDATE` in id order, inventory accounts `FOR SHARE`) are locked here, before the first audit append;
6. writes: status, links, stock document, costing, event and its lines (the guards re-take the locks of steps 3-4 themselves, which is re-entrant, so they do not depend on PostgreSQL's alphabetical firing order of triggers with generated names);
7. audit LAST: the commercial Approved event, the link events (1909), the stock events and the physical event (1911) are appended after every row lock (today the Approved event precedes the effect: D-271 (9)).

Hazards and how they are contained:
* **Two approvals referencing the same source line** (row 8 of section 3, or 16 drafts against the last 5 units): serialized twice, by the company-wide advisory lock and by the source line lock; the second sees the first's committed links (READ COMMITTED) and is refused. No deadlock between two flagged approvals is possible because both take the advisory lock first.
* **Public link versus approval:** the link route takes documents `FOR SHARE` then lines; an approval holds its own document `FOR UPDATE` and then takes the source documents only `FOR SHARE` (compatible). Cycle analysis in the S3d plan slice must confirm no cycle with the material-edit path (document row first, lines second, as 0030); a stress test is mandatory (section 6.4).
* **Standard-order writers** (row locks first, audit last, for example the item update): the D-271 (9) deadlock disappears only with the pre-lock phase of step 5; until it is built and tested, the activation condition of D-271 stays.
* **Isolation level:** every new guard reads sums after taking locks, which is race-free only at READ COMMITTED; like 0039 and 0044 it refuses any other level (`CompanyAuditedTransactions` already opens READ COMMITTED).
* **Throughput:** the advisory key is company-wide, so all flagged approvals of a company are serialized (RR-2); accepted for Release 1 as S3c did.

### 4.3 Audit integrity

One transaction per approval, so the business audit (Approved, links 1909, stock document events, physical event 1911) and the facts commit together or not at all; the audit chain is appended last under the stream lock (step 7). A refusal writes no audit event (as every refusal today). References written on a draft are audited by the existing draft update event (`lines=N` style, no quantities beyond the existing detail format). The audit-chain verification is part of the concurrency tests (section 6.4).

## 5. Options compared

| | A. Mode fixed per company or document type, code checks only | B. Pre-approval relation only (draft-to-draft link or order-line reference) via an S2 guard change | C. Stored allocation table `quantity_executed` per source line with unique/check constraints | **D. Combination: draft references + roles + derived-sum guards (recommended)** |
|---|---|---|---|---|
| Closes duplicate? | partly: rows 7, 8 and 16 disappear only when a company may use ONE mode per flow (no direct invoice beside deliveries); NOT F-2 (two events of one delivery, a code or SQL path), and nothing in PostgreSQL backs the rule | rows 7 and 8 at approval, if the guard is right; F-2 not addressed | rows 7, 8, 12 by a counter under a CHECK; F-2 only if the counter is also per executing line | rows 7, 8, 12, 13 (I1, I3, I4), plus row 16 through the OQ-3 mode policy |
| Closes missing? | M2 only if the type's mode is fixed; NOT row 6, NOT F-1, NOT F-5 | row 6 only if the reference is mandatory and checked at commit | NOT by itself (a counter proves no excess, not presence) | M2, F-5, row 6 (I1, I5 at commit), F-1 (I8) |
| Partial deliveries and reversals | unaffected (no relation logic) | partial yes; returns need S3f anyway | partial yes; reversals need a negative row and drift handling; a stored balance contradicts principle 6 of the plan ("derived, never stored") | partial yes (derived sums, I4/I6); returns bounded (I7) and the side door closed (I8) |
| Migration? | none if per type (registry); a small one if per company | **yes, and it REPLACES the 0030 guard function** (needs an entry in `MigrationGuard.ApprovedFunctionReplacements`, re-review of the merged guard) or relaxes D-075 for drafts | yes, a new table plus triggers that must maintain it on every link, event and return | yes, one ADDITIVE company migration: a column, one table, new triggers; no function of a merged migration replaced, nothing dropped |
| Risk and rework | low effort but restricts D-052 (owner text: per document) and leaves F-1, F-2, F-4 (within mixed companies), F-5 open | draft links visible as "links" before approval would change the meaning of every derived quantity (fulfilled, invoiced) and of D-075's "linked documents stay approved"; a draft could block a source | counter drift, a second source of truth beside the links and events, extra lock contention on the counter row | moderate: one migration slice and one code slice; reuses the 3.15 C1 entry point instead of building it twice |
| 3.15/3.16 | must be decided per flow anyway | conflicts with 3.15 C1 (which keeps D-075 and links inside the approval) | 3.15 GRNI matching would read a second structure | matches 3.15 C1 and the S6 GRNI matching (receipt references at invoice approval); 3.16 registers roles with its types |
| 4.2 counting (OD-12/D-215, hook) | no help | the chain exists only for referenced documents | the counter is not a transaction identity | every movement belongs to one chain (source -> executing line -> invoice), so 4.2 can count one transaction per chain without double counting through stock, invoice and ledger effects (O-4) |

Option C's useful idea (a uniqueness constraint instead of a sum) is kept where it is exact: I1 is "exactly one outbound or inbound event line per executing line", which is enforced by a trigger because the event kind lives on the event row, not on the line.

## 6. Recommendation (option D) [TEAM, except where marked OWNER or PROVISIONAL]

### 6.1 Schema: one additive company migration, slice **3.13-S3g "execution integrity"** (number = next free at merge; generator `tools/schema/company-<n>-execution-integrity.cjs` with `--check` and derivation tests, as for 0044)

* **`CommercialDocument.PhysicalRole`** smallint NOT NULL DEFAULT 0, CHECK in (0, 1, 2, 3), CHECK `PhysicalRole <> 2 OR Mode = 2` (role 2 is separate mode only: M2 at the database). Written by the service at creation from the registry; a new BEFORE UPDATE trigger refuses any change; a new BEFORE INSERT trigger refuses a document whose role differs from an existing document of the same `DocType` (type-role consistency). Existing rows get 0 (production has no commercial type; test rows have no events).
* **`CommercialLineSource`** (the pre-approval relationship): id; target document; target line number (draft lines are replaced by DELETE + INSERT, D-055, so the number, not the line id, is the key); source line id (FK to a commercial line); kind (1, 2, 3); quantity (positive, at most 10 decimals); creator and time. UNIQUE (target document, target line number, source line, kind). Writable and deletable ONLY while the target is a draft (the 0028 pattern: the trigger reads the target status `FOR SHARE`), immutable from submit on, never TRUNCATE; runtime role SELECT, INSERT and DELETE (DELETE only as the draft-replacement exception, refused by the trigger otherwise). It is **not** a reservation and not a link: derived quantities ignore it.
* **New guards (new functions and triggers only; each refuses any isolation level other than READ COMMITTED and takes its own document and line locks in id order):**
  * **G1** (event line, BEFORE INSERT): for kinds 1 and 2, at most one event line per document line across all events of the document, and its quantity equals the document line's quantity (I1, F-2).
  * **G2** (link, BEFORE INSERT, kinds 1, 2, 4): refused when both the source and the target document are executing (role 2, or role 1 with mode direct) (I3, M1). Kind 4 (amends) never touches an executing line (fail closed).
  * **G3** (link, BEFORE INSERT, kinds 1 and 2): for a non-executing source line, the sum of its links into executing documents plus the new link never exceeds its quantity minus its short-closed quantity (I4, F-4).
  * **G4** (link, BEFORE INSERT, kind 2 from an executing line): kind-2 links from that line plus its returned quantity never exceed its executed quantity (I6).
  * **G5** (DEFERRED constraint trigger on the commercial document's transition to approved, and on event-line insert): at commit, an approved executing document has an event line for every stock-bearing line (I1); a role-0 document and a separate-mode role-1 document have none (I2); a separate-mode role-1 document has `C(t) = qty(t)` for every stock-bearing line (I5, delivery-first; the shape of this rule waits for OQ-1). Stock-bearing is read from the item master's item type [UNVERIFIED: column name].
  * **G6** (stock posting reversal, BEFORE INSERT on the 3.7C reversal table): refused when the posting's stock document is named by a `DocumentPhysicalEvent` (I8, F-1).
  * **G7** (optional, only if OQ-3 is answered (a)): an append-only, versioned company mode policy per flow (sales outbound, purchase inbound) and a check at approval that the document's mode is allowed.
* **Not in the migration:** no stored executed or invoiced quantity (principle 6 of the plan); no change to 0030 or 0044 functions; no DROP; S3f1's return cap (I7) stays in S3f1's own migration, which reuses G4's shape.

### 6.2 Code: slice **3.13-S3h "execution relations"** (no migration; after S3g)

* Registry: each type declares its `PhysicalRole`; composition validation refuses to start when an executing role has no effect, an effect has a role-0 type, or role 2 is offered in direct mode (F-5). `mode_not_allowed_for_type` at create, update, submit and approval (M2).
* Draft API: `sources` per line (source document and line number, kind, quantity) on create and update; validated with stable codes (`source_not_approved`, `source_party_mismatch`, `link_not_allowed`, `link_between_executing_documents`, `quantity_already_executed`, `exceeds_line_quantity`); part of the submit fingerprint.
* `DocumentLinkService.CreateInWorkAsync(work, ...)`: the in-transaction entry point (not exposed over HTTP), called after the status update; it is the SAME entry point `docs/PHASE-3.15.md` section 7.1 plans for 3.15 S3, delivered once here and reused there.
* Approval of a role-1/2 document: lock order of section 4.2 (with the pre-lock phase), references -> links -> effect -> audit last; a refusal rolls back everything (number counter included, as S3c).
* Public link route: the same refusals as G2-G4 with the codes above (M1 at the link boundary).
* `StockPostingService.ReverseAsync`: refusal `stock_document_owned_by_commercial_document` before any write (mirror of G6).
* `HasEffectsAsync`: true when an event exists (service mirror of the 0044 guard).

### 6.3 State machine (derived, never stored)

* **Executing line:** `pending` (document not approved) -> `executed` (one event line, at approval) -> `partly returned` -> `fully returned` (S3f). No transition back to pending.
* **Non-executing source line (order):** `open` -> `partly executed` -> `executed` (`X = qty - shortClosed`) or `short closed` (D-201); never above `qty`.
* **Separate-mode invoice line:** `covered` at approval (I5). Under OQ-1 "allowed": `not delivered` -> `partly delivered` -> `delivered`.
* **Document physical state:** none / executed / partly returned / fully returned, from the line states. Commercial status (stored) is unchanged.

### 6.4 Test plan (PostgreSQL unless marked; names are proposals; the registry rises by exactly the slice's count)

* **Property test (`ExecutionInvariantPropertyTests`):** random sequences (seeded, reproducible, at least 200 sequences of 20-40 steps) of draft, reference, submit, approve, public link, short close, return, cancel and generic stock reversal over orders, direct and separate invoices and deliveries; after every committed step a model checker asserts I1-I8 and the stock reconciliation: for every item and warehouse, the net movement of the stock ledger caused by commercial stock documents equals the sum of event lines minus return event lines (converted to the base unit; covers F-3).
* **Duplicate:** rows 7, 8, 12, 13 of section 3 through the service AND by direct SQL (owner path and the real runtime role); replay of an approval returns the original and writes nothing.
* **Missing (fail-open hunted explicitly):** row 6 (uncovered separate invoice refused at commit even by direct SQL that inserts no links), row 10 (direct-mode delivery refused at every step), row 11 (composition refusal; a hand-built approval of an executing role without an event refused at commit), row 13 inverse (an event for only some lines with a matching `LineCount` refused), row 15 (stock reversal refused by service and SQL), a role change by direct SQL refused.
* **Partial:** three deliveries against one order line; partial invoicing across two deliveries; the last unit; short close then delivery refused.
* **Reversal:** return then invoice of the remainder only (I6); return above executed refused (I7, with S3f1).
* **Concurrency:** 16 concurrent approvals (mixed deliveries and direct invoices) referencing the last remaining quantity of one order line create exactly the allowed ones; delivery approval versus direct-invoice approval on one order line (the real race of the S3d plan, replacing the structurally trivial race test, review L1); public link versus approval; cancel of a source versus approval of a referencing draft; stock reversal versus return; deadlock stress with standard-order writers (item update, stock posting, branch change) under the pre-lock phase: no 40P01 that leaves a partial effect, every operation completes or is cleanly refused; isolation levels other than READ COMMITTED refused for every new guard.
* **Atomicity:** forced failure at every new step (reference read, each link insert, each guard, the effect, the audit appends) leaves no link, event, stock document, costing operation, number or audit residue.
* **Audit chain:** after the concurrency tests the company audit chain verifies end to end and each committed approval has exactly its expected events in order (Approved, links, stock events, 1911) and each refusal none.
* **Migration:** the migration on a database with existing documents (role 0) and links (no change in derived quantities); derivation unit tests; production gate (no type has a role other than 0 in production; no effect registered).

### 6.5 Slices and sizing (estimates; each PR states the real count)

| Slice | Content | Migration | Estimate |
|---|---|---|---|
| S3d fix round (PR #271, or a follow-up 3.13-S3d1) | code-only: `mode_not_allowed_for_type` (M2), the link-time refusal of M1 in `DocumentLinkService`, the explicit activation condition and the re-cut plan rows (M3), L1 rename, L2 gate symmetry | none | +4 to +8 |
| **3.13-S3g** execution integrity | section 6.1 schema and guards G1-G6 (G7 only on OQ-3 (a)), generator, derivation tests, direct-SQL guard tests; nothing wired | company (next at merge) | +16 to +22 |
| **3.13-S3h** execution relations | section 6.2 code, the in-transaction link entry point, the pre-lock phase, the tests of 6.4 | none | +28 to +40 |
| then S3e, S3f1, S3f2 | as planned; S3f1 reuses G4's pattern for I7 | as planned | as planned |

### 6.6 Roadmap position

* After PR #271 merges inert (with the fix round above). S3g is the next migration of the 3.13 track; it integrates alone (one migration PR at a time; renumbered at merge by merging `main`), behind or ahead of any other migration-bearing PR strictly by merge order.
* It does not disturb the critical path: nothing on `main` activates a commercial type before 3.15/3.16, so no other phase waits for S3g/S3h except their own activation; 3.14 and other tracks continue. 3.15 Block A (S1-S3) is unaffected; 3.15 S3's in-transaction link entry point is taken from S3h instead of being built twice (coordination note for the 3.15 S3 author); 3.15 S5-S7 and 3.16 activation depend on S3g and S3h.
* **The migration is written only after the owner has answered OQ-1 and OQ-3** (they change G5 and G7). A merged migration is permanent (no DROP, no reused names), so writing it on an assumption would be irreversible.

### 6.7 Activation conditions (TEAM proposal; to be recorded with the S3d merge and pinned by a production-gate test)

No production document type may be given a physical role other than 0 or a physical effect (S3c direct invoices, S3d deliveries, S3e receipts, S3f returns) until ALL of the following hold:
* **AC-1** the owner has answered OQ-1 to OQ-5 (OQ-6 and O-4 may follow, with the fail-closed defaults);
* **AC-2** S3g is merged and its guards are green on the exact head;
* **AC-3** S3h is merged with every test of section 6.4 green on the exact head, including the property, concurrency and audit-chain tests;
* **AC-4** D-271 (9) is resolved by the pre-lock phase (or the hazard is accepted by the owner or an independent review as documented);
* **AC-5** M1, M2, F-1, F-2, F-4 and F-5 are closed by service AND database;
* **AC-6** for scenario 21.1 in full, the S4 accounting track exists (one ledger effect per event; explicit pending state, D-202, D-216);
* **AC-7** the production-gate tests assert the registry/role/effect consistency for every production type.

### 6.8 Residual risks

* **RR-1** two unrelated executing documents for the same goods (no shared source, no link) cannot be recognised by any relation; contained only by the mode policy of OQ-3 and by operating practice. Honest limit, not closable by schema.
* **RR-2** all flagged approvals of a company are serialized by one advisory key (throughput).
* **RR-3** a reference does not reserve (D-200, D-257): a submitted draft can be refused at approval when another document took the quantity first (a readable refusal, never a second movement).
* **RR-4** whole-line execution: a partial quantity inside one delivery line is not supported (D-272 (2)); a second shipment is a second document.
* **RR-5** non-stock (service) lines on invoices: refused today by the S3a mapping (`non_stock_item`); allowing them needs G1/G5 to skip non-stock lines (the guard reads the item type) and is a 3.16 item.
* **RR-6** the event-line quantity and the stock document's base quantity are reconciled by tests and by the property checker, not by a guard (F-3); an optional guard can be added to S3g if the review asks for it.
* **RR-7** a writer holding the runtime role could create the FIRST document of a new type with a wrong role; the type-role consistency trigger protects only later documents; the composition validation and the production gate cover the application path.
* **RR-8** the owner answers shape a permanent migration; an answer changed after S3g merges needs a further additive migration.

## 7. Owner questions (business workflow; ready to paste into the consolidated owner package)

Each question lists the recommended answer and the fail-closed default used until it is answered. None is decided here.

| Id | Question | Recommended answer [PROVISIONAL] | Fail-closed default until answered | Blocks |
|---|---|---|---|---|
| OQ-1 | In SEPARATE mode, may an invoice be approved before the goods are delivered (sales), or a supplier invoice before the goods are received (purchases)? | No for Release 1: a separate-mode invoice must reference approved delivery (receipt) lines covering its whole stock quantity at approval. Advance billing, if needed later, becomes a defined workflow with an "invoiced, not delivered" open item. | refused (`invoice_not_covered_by_delivery`) | S3g (shape of G5) |
| OQ-2 | May a sales delivery be approved without an order line reference? | Yes: the order is optional for sales deliveries; the invariant does not need it, because the invoice references the delivery. For purchase receipts, Q-P8 of `docs/PHASE-3.15.md` already asks the same question (default refused); not asked twice. | delivery references are optional; nothing executes twice because I3-I6 apply to every reference that exists | S3h |
| OQ-3 | May one company use BOTH direct-mode invoices and separate-mode deliveries for the same flow? D-052 keeps the mode per document; this asks whether the company may restrict the allowed modes. | (a) A company mode policy per flow (direct only, separate only, or both), chosen and audited when the flow is activated; default for activation: ONE mode per flow. "Both" only by an explicit audited setting, and then every relational rule of section 3 still applies (rows 8, 9). The mode stays chosen per document within the allowed set (D-052 unchanged). | both modes allowed per document (D-052), but no production type is activated (AC-1) | S3g (G7), activation |
| OQ-4 | Does a return of delivered goods reopen the order line, so that a replacement can be delivered against the same order? | No for Release 1: a replacement is a new order line or document; a return reduces only the returnable and the invoiceable quantity (I6, I7). | not reopened | S3f1 |
| OQ-5 | Confirm that a delivery note and a goods receipt are ALWAYS separate-mode documents (a direct-mode delivery is refused). | Confirm: "direct mode" is a property of the invoice in SRS 7.2/7.3; a delivery is the separate-mode document by definition. | refused (`mode_not_allowed_for_type`) | S3d fix round |
| OQ-6 | Should open items of the physical track ("delivered, not invoiced"; "invoiced, not delivered" if OQ-1 allows it) block period close? | Report them always; do not block close on the physical track. The ledger side is S4's pending-accounting probe (D-202 already blocks the affected close while accounting is pending). | reported only | S4 |
| O-4 (existing, restated) | For the Trial counter (D-215): when a delivery and its separate-mode invoice both post, which one is the single counted transaction? | Count the INVOICE as the user's sale or purchase transaction (direct mode at its approval; separate mode at its first successful posting), never the delivery separately, so the same goods are not counted through their stock and invoice effects; decide finally with the 4.2 plan. Note for the owner: under this answer a delivery that is never invoiced is not counted. | the hook stays a no-op; only the S3c call site exists | 4.2 |

## 8. Not decided, not verified

* Not decided here: every OQ above, O-4, the accounting track (S4, D-202, D-204), return valuation (S3f2, O-3), receipt valuation (S3e, O-2, O-5).
* [UNVERIFIED] the item-master column that marks stock items (read by G5); the exact 3.7C reversal table name for G6 (the service writes `StockPosting.Reversal` rows through `RV.Table`); whether the in-work stock steps can take all their row locks up front without a change to the merged stock services (the pre-lock phase may need an internal "lock set" method in `StockDocumentInWork`/`StockPostingService`, a Critical change with its own review); the full deadlock cycle analysis of section 4.2 (to be proven by the stress test).
* The review findings M1-M3 and L1-L4 are cited from the review record on the PR #271 branch at `cadb49ac`, not from `main`.
