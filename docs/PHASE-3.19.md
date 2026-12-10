# Phase 3.19 Cheques: plan and owner-authorization needs (slices a, b-core)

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
