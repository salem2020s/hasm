# Phase 4.2 L3a: licensing SERVICE database schema, authorization package (service migration 0001)

Status: **PACKAGE FOR THE OWNER'S AUTHORIZATION OF THE EXACT SQL. NOT AUTHORIZED. NOT FOR MERGE.** Revision 4 (adds, after the integrated review: the runtime role cannot move an activation to lost/revoked/superseded nor reject a transfer case, enforced by the guard triggers through the admin capability `has_table_privilege(current_user, 'licence', 'INSERT')`; Revision 3 adds, after the delta review: the activation state guard trigger and the deferred slot-counter consistency constraint triggers; Revision 2 = after the independent review round 1: product CHECK `HASM`, numeric bounds CHECKs, subscription update/support dates NULL, `pepper_id`, unique public key per key id, `entitlement_issue.key_id` foreign key, unambiguous audit hash, transfer-case guard trigger; the SQL and its hash changed, present ONLY this hash). Branch `feature/4.2-l3a-local` / fixes on `feature/4.2-l3a-fix` (base `origin/docs/licensing-architecture` at `11a5479f`). The file exists only on this branch and is applied only to throwaway databases of the disposable 5433 test cluster. No PR is open, nothing is deployed, nothing is activated.

## 1. Does the owner authorization apply? (stated, not assumed)
* The SERVICE database is a separate database owned by the central licensing service. It is NOT a HASM company or system database: the company/system migration loaders, the contiguous company/system numbering in `docs/INTEGRATION-STATUS.md` and `CompanySchema`/`SystemSchema` do not apply and are not touched. The service has its OWN track (`0001`, `0002`, ...), its own loader (`ServiceSchema`: contiguous numbers from 0001, content hash recorded in `schema_migration` and re-checked, DROP refused).
* The authorization rule DOES apply: architecture `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` 5.1 says every schema change of the service is **[P] exact-SQL authorized**, and slice L3b ("CLS persistent schema", migration "CLS track [P] exact SQL") requires the owner's authorization before the schema is applied to any non-test database. This package is therefore the L3b authorization package for the exact SQL below. Until it is authorized: the SQL is a DRAFT used only by tests; no production, staging or development database gets it.

## 2. Identity of the diff
| Item | Value |
|---|---|
| Exact SQL file | `src/licensing/Hasm.Licensing.Service/Schema/0001_service_core.sql` (217 lines, 13769 bytes) |
| sha256 of the file | `6db66a897846edfadbb988b4897df2392ff2d5742ab0f395e84022b5f66b9ed2` |
| Loader | `src/licensing/Hasm.Licensing.Service/Core/Infrastructure.cs` (`ServiceSchema`): embedded resource, contiguous numbering, recorded hash, forward-only |
| The diff is | purely additive (new database; the whole file is new) |

## 3. What it does (impact)
* 10 tables: `licence`, `activation_code`, `activation`, `challenge`, `request_log`, `entitlement_issue`, `signing_key`, `transfer_case`, `abuse_signal`, `audit_log` (+ `schema_migration` created by the loader). Licensing data only; a schema scan test pins the column set and refuses names such as e-mail, company, user, invoice, host, IP, amount.
* Invariants as DATABASE constraints: `licence_slots` CHECK (0 <= active_count <= max_activations); `code_use_within_limit` CHECK; UNIQUE code hash; partial UNIQUE index (licence, installation key thumbprint) WHERE state = 'active'; model/field consistency CHECK (perpetual has no subscription fields, subscription has permanent_major 0 and all grace fields); transfer two-person CHECK; one active signing key partial unique index; request-id primary key.
* State and counter guards: `activation_state_guard` (states only move forward, never back to active) and two DEFERRED constraint triggers (`licence_slot_consistency_*`: `active_count` equals the number of ACTIVE activations at commit).
* Append-only: `audit_log` (BEFORE INSERT trigger computes chain number and SHA-256 hash under an advisory lock; BEFORE UPDATE/DELETE/TRUNCATE refused; `audit_chain_first_bad()` verifies the chain) and `entitlement_issue` (UPDATE/DELETE refused).
* No data is seeded. No grant in the migration; two roles are granted by the loader code (`GrantRuntimeAsync`: column-level, cannot change licences, limits, keys, codes or transfer approvals; `GrantAdminAsync`: management, no DELETE, audit INSERT/SELECT only), both tested with REAL LOGIN roles.
* Forward-only: the loader refuses DROP; undoing needs a new authorized migration. Nothing depends on it before activation.
* Residual (stated): a database owner can disable the audit triggers and rewrite rows; the chain DETECTS this at the first altered row (tested) but the truncation of the newest rows is not detectable by the chain alone (an external periodic export of the head hash is the mitigation, a later slice).

## 4. Evidence (executed), all on the isolated PostgreSQL 5433 cluster via `scripts/test-pg/run-isolated.sh` with `HASM_TEST_PROJECT=tests/licensing/Hasm.Licensing.Service.Tests`
| Check | Result |
|---|---|
| Licensing service tests (`--filter FullyQualifiedName~Hasm.Licensing`, unit + PostgreSQL + golden vectors) | 72 passed, 0 failed, 0 skipped (final tree; the app-side suite also runs the same golden vectors, 139 entitlement/redactor tests passed) |
| Mutations (each applied alone, tests rerun, then reverted) | the 10 original, the 3 reviewer mutations MU5/MU6/MU8 and 9 more: all killed, see `docs/PHASE-4.2-L3A-NOTES.md` sections 6 and 8 |
| NOT RUN | the full HASM PostgreSQL suite (HASM code untouched except a 2-line optional project override in `scripts/test-pg/run-pg-tests.sh`); hosted CI (no PR, no workflow covers `src/licensing`/`tests/licensing` yet: a protected-workflow change needing the owner); the independent Opus security review |

## 5. Registry / CI delta (not applied)
`backend.yml` does not build or run `tests/licensing`; adding a job, or registry lines, is a workflow edit under the CI-change rule (owner instruction). Nothing is edited here.

## 6. The exact SQL (the whole new file)
```sql
-- CLS migration 0001 (L3a DRAFT, branch-only, NOT AUTHORIZED for any deployed database): licensing data only. No customer accounting, inventory, user or usage data exists in this schema.
-- Forward-only. Invariants are DATABASE constraints (slot count, one active activation per key, single-use challenge, unique code hash, append-only hash-chained audit).

CREATE TABLE licence (
  id uuid PRIMARY KEY,
  customer_id uuid NOT NULL,
  product text NOT NULL CHECK (product = 'HASM'),
  model text NOT NULL CHECK (model IN ('perpetual','subscription')),
  deployment text NOT NULL CHECK (deployment IN ('standalone','server')),
  status text NOT NULL DEFAULT 'active' CHECK (status IN ('active','suspended','cancelled')),
  max_activations integer NOT NULL CHECK (max_activations BETWEEN 1 AND 10000),
  active_count integer NOT NULL DEFAULT 0,
  edition text NOT NULL CHECK (edition ~ '^[a-z0-9_-]{1,32}$'),
  features text NOT NULL CHECK (char_length(features) <= 1024 AND features ~ '^([a-z0-9_]{1,32}(,[a-z0-9_]{1,32}){0,63})?$'),
  max_companies integer NOT NULL CHECK (max_companies BETWEEN 1 AND 10000),
  seat_mode text NOT NULL CHECK (seat_mode IN ('named','concurrent')),
  seats integer NOT NULL CHECK (seats BETWEEN 1 AND 100000),
  client_activation text NOT NULL DEFAULT 'none' CHECK (client_activation IN ('none','required')),
  permanent_major integer NOT NULL CHECK (permanent_major BETWEEN 0 AND 99),
  updates_until timestamptz NULL,
  support_until timestamptz NULL,
  paid_through timestamptz NULL,
  expiry_grace_days integer NULL CHECK (expiry_grace_days BETWEEN 0 AND 3650),
  verify_interval_days integer NULL CHECK (verify_interval_days BETWEEN 1 AND 3650),
  offline_grace_days integer NULL CHECK (offline_grace_days BETWEEN 0 AND 3650),
  renewal_notice_days integer NULL CHECK (renewal_notice_days BETWEEN 0 AND 3650),
  version integer NOT NULL DEFAULT 1,
  created_at timestamptz NOT NULL,
  CONSTRAINT licence_slots CHECK (active_count >= 0 AND active_count <= max_activations),
  CONSTRAINT licence_model_fields CHECK (
    (model = 'perpetual' AND permanent_major >= 1 AND updates_until IS NOT NULL AND support_until IS NOT NULL
       AND paid_through IS NULL AND expiry_grace_days IS NULL AND verify_interval_days IS NULL AND offline_grace_days IS NULL AND renewal_notice_days IS NULL)
    OR
    (model = 'subscription' AND permanent_major = 0 AND paid_through IS NOT NULL AND updates_until IS NULL AND support_until IS NULL
       AND expiry_grace_days IS NOT NULL AND verify_interval_days IS NOT NULL AND offline_grace_days IS NOT NULL AND renewal_notice_days IS NOT NULL)
  )
);

CREATE TABLE activation_code (
  id uuid PRIMARY KEY,
  licence_id uuid NOT NULL REFERENCES licence(id),
  code_hash bytea NOT NULL UNIQUE CHECK (octet_length(code_hash) = 32),
  pepper_id text NOT NULL CHECK (pepper_id ~ '^[A-Za-z0-9_-]{1,32}$'),
  state text NOT NULL DEFAULT 'active' CHECK (state IN ('active','invalidated')),
  use_limit integer NOT NULL DEFAULT 1 CHECK (use_limit >= 1),
  use_count integer NOT NULL DEFAULT 0,
  created_at timestamptz NOT NULL,
  invalidated_at timestamptz NULL,
  replaced_by uuid NULL REFERENCES activation_code(id),
  CONSTRAINT code_use_within_limit CHECK (use_count >= 0 AND use_count <= use_limit),
  CONSTRAINT code_invalidated_time CHECK ((state = 'invalidated') = (invalidated_at IS NOT NULL))
);
CREATE INDEX activation_code_licence ON activation_code (licence_id);

CREATE TABLE activation (
  id uuid PRIMARY KEY,
  licence_id uuid NOT NULL REFERENCES licence(id),
  code_id uuid NOT NULL REFERENCES activation_code(id),
  installation_id text NOT NULL CHECK (installation_id ~ '^[A-Za-z0-9-]{8,64}$'),
  key_thumbprint bytea NOT NULL CHECK (octet_length(key_thumbprint) = 32),
  public_key_spki bytea NOT NULL CHECK (octet_length(public_key_spki) BETWEEN 60 AND 200),
  key_protection text NOT NULL CHECK (key_protection IN ('tpm','os','file')),
  deployment text NOT NULL CHECK (deployment IN ('standalone','server')),
  state text NOT NULL DEFAULT 'active' CHECK (state IN ('active','released','lost','revoked','superseded')),
  serial_counter integer NOT NULL DEFAULT 0 CHECK (serial_counter >= 0),
  build_version text NOT NULL CHECK (char_length(build_version) <= 32),
  first_seen timestamptz NOT NULL,
  last_seen timestamptz NOT NULL,
  state_changed_at timestamptz NOT NULL
);
-- One ACTIVE activation per licence and installation key: the retry/reinstall/restore reuse of a slot is backed by the database.
CREATE UNIQUE INDEX activation_one_active_per_key ON activation (licence_id, key_thumbprint) WHERE state = 'active';
CREATE INDEX activation_licence ON activation (licence_id);
CREATE INDEX activation_by_code ON activation (code_id);
CREATE INDEX activation_thumbprint ON activation (key_thumbprint);

CREATE TABLE challenge (
  id uuid PRIMARY KEY,
  installation_id text NOT NULL,
  nonce bytea NOT NULL CHECK (octet_length(nonce) = 32),
  created_at timestamptz NOT NULL,
  expires_at timestamptz NOT NULL,
  consumed_at timestamptz NULL
);

CREATE TABLE request_log (
  request_id text PRIMARY KEY CHECK (request_id ~ '^[A-Za-z0-9-]{8,64}$'),
  request_hash bytea NOT NULL CHECK (octet_length(request_hash) = 32),
  response jsonb NULL,
  created_at timestamptz NOT NULL
);

CREATE TABLE signing_key (
  key_id text PRIMARY KEY CHECK (key_id ~ '^[A-Za-z0-9_-]{1,64}$'),
  public_key_spki bytea NOT NULL UNIQUE,
  state text NOT NULL CHECK (state IN ('active','retired','compromised')),
  created_at timestamptz NOT NULL,
  state_changed_at timestamptz NOT NULL
);
CREATE UNIQUE INDEX signing_key_one_active ON signing_key ((true)) WHERE state = 'active';

CREATE TABLE entitlement_issue (
  activation_id uuid NOT NULL REFERENCES activation(id),
  serial integer NOT NULL CHECK (serial >= 1),
  key_id text NOT NULL REFERENCES signing_key(key_id),
  issued_at timestamptz NOT NULL,
  payload_sha256 bytea NOT NULL CHECK (octet_length(payload_sha256) = 32),
  PRIMARY KEY (activation_id, serial)
);

CREATE TABLE transfer_case (
  id uuid PRIMARY KEY,
  licence_id uuid NOT NULL REFERENCES licence(id),
  state text NOT NULL DEFAULT 'open' CHECK (state IN ('open','approved','completed','rejected')),
  opened_by text NOT NULL CHECK (char_length(opened_by) BETWEEN 1 AND 128),
  approved_by text NULL CHECK (char_length(approved_by) BETWEEN 1 AND 128),
  created_at timestamptz NOT NULL,
  resolved_at timestamptz NULL,
  CONSTRAINT transfer_two_person CHECK (approved_by IS NULL OR approved_by <> opened_by),
  CONSTRAINT transfer_approved_has_approver CHECK ((state IN ('approved','completed')) = (approved_by IS NOT NULL))
);

CREATE TABLE abuse_signal (
  id bigserial PRIMARY KEY,
  kind text NOT NULL CHECK (kind IN ('lost_activation_contact','code_attempts','transfer_rate')),
  licence_id uuid NULL,
  activation_id uuid NULL,
  at timestamptz NOT NULL
);

-- Append-only, hash-chained admin/activation audit (tamper evident). chain_no is assigned UNDER an advisory lock so the chain order is the commit-safe order.
CREATE TABLE audit_log (
  chain_no bigint PRIMARY KEY,
  at timestamptz NOT NULL,
  actor text NOT NULL CHECK (char_length(actor) BETWEEN 1 AND 128),
  action text NOT NULL CHECK (char_length(action) BETWEEN 1 AND 64),
  target text NOT NULL CHECK (char_length(target) <= 128),
  details jsonb NOT NULL DEFAULT '{}'::jsonb,
  prev_hash bytea NOT NULL,
  hash bytea NOT NULL
);

CREATE FUNCTION audit_chain_hash(p_chain_no bigint, p_prev bytea, p_at timestamptz, p_actor text, p_action text, p_target text, p_details jsonb) RETURNS bytea
LANGUAGE sql IMMUTABLE AS $$
  -- unambiguous encoding: a JSON array of typed values (a field boundary cannot be shifted) covering the details
  SELECT sha256(convert_to(jsonb_build_array(p_chain_no, encode(p_prev, 'hex'), to_char(p_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US'), p_actor, p_action, p_target, p_details)::text, 'UTF8'))
$$;

CREATE FUNCTION audit_log_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE last_no bigint; last_hash bytea;
BEGIN
  PERFORM pg_advisory_xact_lock(7449123001);
  SELECT chain_no, hash INTO last_no, last_hash FROM audit_log ORDER BY chain_no DESC LIMIT 1;
  IF last_no IS NULL THEN NEW.chain_no := 1; NEW.prev_hash := '\x0000000000000000000000000000000000000000000000000000000000000000'::bytea;
  ELSE NEW.chain_no := last_no + 1; NEW.prev_hash := last_hash; END IF;
  NEW.hash := audit_chain_hash(NEW.chain_no, NEW.prev_hash, NEW.at, NEW.actor, NEW.action, NEW.target, NEW.details);
  RETURN NEW;
END $$;
CREATE TRIGGER audit_log_chain BEFORE INSERT ON audit_log FOR EACH ROW EXECUTE FUNCTION audit_log_before_insert();

CREATE FUNCTION audit_log_refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'audit_log is append-only' USING ERRCODE = 'P0001'; END $$;
CREATE TRIGGER audit_log_no_update_delete BEFORE UPDATE OR DELETE ON audit_log FOR EACH ROW EXECUTE FUNCTION audit_log_refuse_change();
CREATE TRIGGER audit_log_no_truncate BEFORE TRUNCATE ON audit_log FOR EACH STATEMENT EXECUTE FUNCTION audit_log_refuse_change();

-- Returns the chain_no of the first broken link, or NULL when the whole chain verifies.
CREATE FUNCTION audit_chain_first_bad() RETURNS bigint LANGUAGE plpgsql STABLE AS $$
DECLARE r record; expected_no bigint := 1; expected_prev bytea := '\x0000000000000000000000000000000000000000000000000000000000000000'::bytea;
BEGIN
  FOR r IN SELECT * FROM audit_log ORDER BY chain_no LOOP
    IF r.chain_no <> expected_no OR r.prev_hash <> expected_prev
       OR r.hash <> audit_chain_hash(r.chain_no, r.prev_hash, r.at, r.actor, r.action, r.target, r.details) THEN RETURN r.chain_no; END IF;
    expected_no := r.chain_no + 1; expected_prev := r.hash;
  END LOOP;
  RETURN NULL;
END $$;

-- Signed entitlements are never altered: issued rows are immutable.
CREATE FUNCTION entitlement_issue_refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'entitlement_issue is append-only' USING ERRCODE = 'P0001'; END $$;
CREATE TRIGGER entitlement_issue_append_only BEFORE UPDATE OR DELETE ON entitlement_issue FOR EACH ROW EXECUTE FUNCTION entitlement_issue_refuse_change();

-- A transfer case moves only forward (open -> approved|rejected, approved -> completed|rejected) and its identity fields never change; approval is therefore only ever written together with an approver.
CREATE FUNCTION transfer_case_guard() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.id <> OLD.id OR NEW.licence_id <> OLD.licence_id OR NEW.opened_by <> OLD.opened_by OR NEW.created_at <> OLD.created_at THEN RAISE EXCEPTION 'transfer_case identity is immutable'; END IF;
  IF OLD.approved_by IS NOT NULL AND NEW.approved_by IS DISTINCT FROM OLD.approved_by THEN RAISE EXCEPTION 'transfer_case approver is immutable'; END IF;
  IF NEW.state = 'rejected' AND OLD.state <> 'rejected' AND NOT has_table_privilege(current_user, 'licence', 'INSERT') THEN RAISE EXCEPTION 'transfer_case rejection needs the admin role'; END IF;
  IF NOT ((OLD.state = 'open' AND NEW.state IN ('open','approved','rejected')) OR (OLD.state = 'approved' AND NEW.state IN ('approved','completed','rejected')) OR OLD.state = NEW.state) THEN RAISE EXCEPTION 'transfer_case state transition refused'; END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER transfer_case_guard_update BEFORE UPDATE ON transfer_case FOR EACH ROW EXECUTE FUNCTION transfer_case_guard();

-- Activation states only move forward: active -> released|lost|revoked|superseded, and an admin re-authorization lost|revoked|released -> superseded. Never back to active (a revoked key cannot be re-enabled by a write).
CREATE FUNCTION activation_state_guard() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.state = OLD.state THEN RETURN NEW; END IF;
  -- Only the ADMIN capability (it may create licences: the admin role and the owner, never the runtime role) may lose, revoke or supersede an activation. The runtime role can only release an active one (proof-signed transfer).
  IF NEW.state IN ('lost','revoked','superseded') AND NOT has_table_privilege(current_user, 'licence', 'INSERT') THEN RAISE EXCEPTION 'activation state transition to % needs the admin role', NEW.state; END IF;
  IF OLD.state = 'active' AND NEW.state IN ('released','lost','revoked','superseded') THEN RETURN NEW; END IF;
  IF OLD.state IN ('released','lost','revoked') AND NEW.state = 'superseded' THEN RETURN NEW; END IF;
  RAISE EXCEPTION 'activation state transition % -> % refused', OLD.state, NEW.state;
END $$;
CREATE TRIGGER activation_state_guard_update BEFORE UPDATE OF state ON activation FOR EACH ROW EXECUTE FUNCTION activation_state_guard();

-- The slot counter always equals the number of ACTIVE activations of the licence (checked at commit, so the protocol may change both in one transaction); a direct write that lowers or raises it alone is refused.
CREATE FUNCTION licence_slot_consistency() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE lic uuid; cnt integer; actual bigint;
BEGIN
  IF TG_TABLE_NAME = 'licence' THEN lic := NEW.id; ELSE lic := NEW.licence_id; END IF;
  SELECT active_count INTO cnt FROM licence WHERE id = lic;
  SELECT count(*) INTO actual FROM activation WHERE licence_id = lic AND state = 'active';
  IF cnt IS DISTINCT FROM actual THEN RAISE EXCEPTION 'licence slot counter % differs from % active activations', cnt, actual; END IF;
  RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER licence_slot_consistency_licence AFTER UPDATE OF active_count ON licence DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION licence_slot_consistency();
CREATE CONSTRAINT TRIGGER licence_slot_consistency_activation AFTER INSERT OR UPDATE OF state, licence_id ON activation DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION licence_slot_consistency();
```
