# Phase 3.19 Cheques: plan and owner-authorization needs (slices a, b-core)

ANSWERED (canonical): Q-CASH-004..007 ACCEPTED-CONDITIONAL (= Q-CHQ-1..5: Q-CASH-004=Q-CHQ-1, Q-CASH-005=Q-CHQ-2, Q-CASH-006=Q-CHQ-3, Q-CASH-007=Q-CHQ-4 and Q-CHQ-5), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Status: PLAN + one pure, unwired, migration-free core. No posting, no migration file, no preset account codes. Sources: ROADMAP 3.19 and OD-13 (APPROVED: per-company policy, no legislation rule hard-coded), playbook AR-32 (ENG/LAW), execution plan 3.19.

## 1. Slices and status
| Slice | Content | Status |
|---|---|---|
| a | this plan | done |
| b-core | pure transition table `ChequeStateMachine` + unit tests | done, unwired, PROPOSED table (section 4) |
| b | register, draft/transition/audit/idempotency | BLOCKED: needs company migration (section 2) |
| c | per-company policy settings (OD-13), validated against the chart, inert | BLOCKED: needs company migration + Opus review (section 3) |
| d, e, f, g | links, entries (D-214, 3.17 B), notices/reports, screens | after 3.17 R1/R3, owner policy answers |

## 2. Slice b: migration need (owner authorization requested; no file written)
Class A likely (no entries). Sketch only, numbering to be allocated in `docs/INTEGRATION-STATUS.md`:
```sql
CREATE TABLE cheques (
  id uuid PRIMARY KEY, company_id uuid NOT NULL, branch_id uuid NOT NULL,
  direction smallint NOT NULL CHECK (direction IN (1,2)),
  state smallint NOT NULL, cheque_number text NOT NULL, bank_name text,
  party_id uuid, currency_code char(3) NOT NULL, amount numeric(28,8) NOT NULL CHECK (amount > 0),
  issue_date date NOT NULL, due_date date NOT NULL, row_version bigint NOT NULL DEFAULT 1,
  created_at timestamptz NOT NULL, created_by uuid NOT NULL,
  UNIQUE (company_id, direction, bank_name, cheque_number));
CREATE TABLE cheque_transitions (
  id uuid PRIMARY KEY, cheque_id uuid NOT NULL REFERENCES cheques(id),
  from_state smallint NOT NULL, to_state smallint NOT NULL, idempotency_key text NOT NULL,
  actor_id uuid NOT NULL, occurred_at timestamptz NOT NULL, note text,
  UNIQUE (cheque_id, idempotency_key), UNIQUE (cheque_id, from_state));  -- a state is left at most once
```
Decisions needed: uniqueness key for a cheque, whether partial/dated cheques are separate rows, append-only protection (trigger pattern as in existing audit tables), RBAC permission names.

## 3. Slice c: migration and accounting need
Per-company policy rows mapping each transition to optional account ids (receivable-cheques, under-collection, returned handling), validated to exist and be postable in the company chart; inert until slice e. Needs owner authorization for the migration and the AR-32 legal evidence (R-01, D-550) before any default is proposed. No account codes are preset here.

## 4. Proposed transition table (implemented in b-core; needs ENG/LAW confirmation)
Incoming: Portfolio to Deposited | Cancelled; Deposited to UnderCollection | Collected | Returned; UnderCollection to Collected | Returned. Outgoing: Portfolio (issued) to Collected (cleared) | Cancelled. Collected, Returned, Cancelled are terminal. Endorsed is refused from every state (R-01 pending). Open: re-presentation after return, outgoing returned/stop-payment, post-dated (deferred) handling is a due-date attribute only, "receipt equals settlement" is PENDING-EVIDENCE, repeated bank notification idempotency (needs slice b).

## 5. Slices b and c: built locally (branch `feature/3.19-register-local`, NOT AUTHORIZED, NOT MERGED)
Status: slice b (register, transitions, audit, idempotency) and slice c (per-company policy, inert, disabled) are IMPLEMENTED as services plus a company migration DRAFT (provisional 0071, generator `tools/schema/company-0071-cheque-register.cjs`, package `docs/PHASE-3.19-REGISTER-MIGRATION-AUTHORIZATION-PACKAGE.md`). Nothing is registered or activated: no endpoint, no permission, no posting (slice e, D-214 stays closed), no preset account code. The policy service REFUSES to enable (R-01/D-550 legal evidence PENDING-EVIDENCE); an empty policy means disabled.
Decisions taken inside the approved plan (reversible, recorded here): states are the existing enum (Endorsed cannot exist in the register: CHECK and rule function); a state is left at most once (no second deposit or collection); idempotency per (actor, key) for a registration and per (cheque, key) for a transition with a payload hash (replay returns the original, a reused key with another payload is refused); the cheque state changes only together with its transition row of the same transaction; the state machine is enforced in the service and again in PostgreSQL (SQL rule function compared with the C# table by a test); policy versions are append-only and contiguous, an enabled version needs an evidence reference in the database as well.
Open questions (owner or accounting/legal, none answered by this branch):
* Q-CHQ-1: is (direction, bank name, cheque number) the right identity? Banks may reuse numbers across accounts; an account or branch of the bank may be needed. Case and spacing are not normalised beyond trimming.
* Q-CHQ-2: re-presentation after return (a returned incoming cheque is terminal today, no re-deposit); partial-amount or split cheques are not modelled.
* Q-CHQ-3: outgoing cheques: returned or stop-payment states are not modelled; outgoing Portfolio goes only to Collected (cleared) or Cancelled.
* Q-CHQ-4: permission codes and the management wrapper (RBAC and branch scope) are not defined; the services carry no authorization by design.
* Q-CHQ-5: does a policy version need the maker-checker approval used by the other mappings (D-206)? Only append-only versions with an actor are built.
* R-01 / D-550: legal evidence for endorsement, "receipt equals settlement" and the deferred-cheque treatment is PENDING-EVIDENCE: endorsement stays refused and the policy cannot be enabled.

## Read surface (branch `feature/3.17-3.19-read-local`, migration-free)

Added: `ChequeReadService` (list, due-soon, detail; `company.cheques.view`, branch-scoped, catalog only, in no preset) and the routes `GET /api/v1/company/cheques`, `/due-soon`, `/{id}`. No change to `ChequeRegisterService`, no write route, no posting. Contract: `docs/api-contracts/cheques-receivables-read.md`. Tests: `ChequeReceivablesReadTests` (PostgreSQL, 5 tests) and `ChequeReceivablesReadUnitTests`.

Open choice for the independent reviewer: the ordinary-versus-privileged classification of the new view permission(s) (`PrivilegedAccess.cs`, pinned in `PrivilegedAccessTests`) is a TEAM decision, not settled by this phase document.
