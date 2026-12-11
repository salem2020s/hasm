# HASM central licensing service on Azure: options, cost model, recommendation (PROPOSAL)

Status: PROPOSAL for the licensing architect (licarch) and the owner. NOT DEPLOYED. No Azure resource exists, nothing was provisioned, no credentials were used. Scope: the separate central License Management and Activation Service (API) and the License Administration Portal. The service holds licensing data only (licences, activation slots, installations, codes, admin audit); it never receives customer accounting data. Client-side format is fixed by `docs/PHASE-4.2.md` (HLIC1, ECDSA P-256 / SHA-256, IEEE P1363 r||s, LOW-S only, `keyId` registry).

IaC technology: no approved IaC technology exists in `docs/` (grep `Terraform|Bicep|IaC` matched only two design zip archives). Terraform (`azurerm`, `azuread`) is used here as an ENGINEERING proposal (D-048 routine, reversible: templates only); Bicep is an equivalent alternative if the owner prefers a Microsoft-only toolchain.

## 1. Compute

| Criterion | Azure Functions Flex Consumption | Linux App Service plan (B1 / B2 / P0v3) |
|---|---|---|
| Security | Managed Identity, HTTPS-only, VNet integration, Easy Auth | Same; plus always-on single host, deployment slots on P0v3 |
| SLA | Published Functions SLA (UNVERIFIED value for Flex) | 99.95 % for Basic and above (UNVERIFIED: read the current SLA page) |
| Cold start | Scale-to-zero: first activation after idle waits seconds; avoid only with paid always-ready instances | None with Always On (B1+) |
| Scaling / concurrency | Many short-lived instances in parallel | 1..n instances (manual/auto on P0v3) |
| Operational complexity | Function model, host.json, trigger bindings; second programming model next to ASP.NET Core | Plain ASP.NET Core, same as the HASM backend |
| DR | Redeploy from IaC to a second region | Same |

Atomic activation does not depend on compute: with either option several instances may run concurrently, so correctness MUST come from the database (constraints plus a single transaction with row locks or conditional writes). No in-process lock, singleton or "one instance" assumption is allowed.

Admin portal: (a) a second Linux web app in the SAME App Service plan (no extra plan cost; Entra Easy Auth in front, role checks repeated server-side); (b) Static Web Apps Standard (UNVERIFIED price) plus API; (c) Static Web Apps Free (no SLA, limited custom auth: unsuitable for an owner admin plane). Recommendation: (a). The portal is a separate host name and separate app registration from the public activation API; it calls the same service layer and never exposes admin endpoints on the public API host.

## 2. Storage and the invariants

Invariants: I1 `active activations <= purchased limit` per licence; I2 an activation code is redeemed at most once (single use); I3 activation is idempotent (the same installation + request id returns the same result and consumes one slot); I4 every admin change is audited append-only.

**Azure Table Storage (can be made safe, with conditions).** Entity group transactions are atomic only within one PartitionKey (max 100 entities, 4 MiB); ETag `If-Match` gives optimistic concurrency; there is no cross-partition transaction. Safe design: PartitionKey = `licenceId` for EVERYTHING whose state changes together: row `L` (limit, `activeCount`), rows `A|<installationId>` (activation), rows `R|<requestId>` (idempotency record), rows `C|<codeHash>` (code state). Activation = one batch: `Update L` with `If-Match: <etag>` and `activeCount+1` (refused in code when `activeCount == limit`), `Insert A|inst` (fails if exists), `Insert R|req`, `Update C|code` with `If-Match` (state `issued` -> `redeemed`). Any concurrent writer changes `L`'s ETag, so exactly one batch commits and the others retry (412) or see the existing `A`/`R` row (idempotent replay). This proves I1-I3 only if (i) the code embeds or resolves immutably to its `licenceId` (a separate `codeHash -> licenceId` index row is written once at issuance and never mutated), (ii) no operation ever needs two licences atomically (transfer between licences, a customer-level pool, a merge would break the proof), and (iii) deactivation decrements in the same partition. Weaknesses: invariants live only in application code (no declarative CHECK/UNIQUE), no append-only guarantee for I4 (needs a separate immutable blob container), weak querying for the portal, and no local parity with the project's PostgreSQL test infrastructure. Viable, not the simplest to prove.

**Azure SQL Database serverless.** Full ACID, UNIQUE, CHECK, `SERIALIZABLE`/`UPDLOCK`. Free offer (UNVERIFIED limits: about 100,000 vCore-seconds and 32 GB per month per database, limited databases per subscription) with auto-pause: resuming takes tens of seconds, i.e. a cold start on the activation path. T-SQL dialect differs from the project's PostgreSQL migrations and tests.

**Azure Database for PostgreSQL Flexible Server, Burstable (B1ms).** Full ACID; invariants declared: `UNIQUE (licence_id, installation_id)`, `UNIQUE (request_id)`, `UNIQUE (code_hash)`, code state CHECK, and activation as one transaction `SELECT ... FROM licence WHERE id=$1 FOR UPDATE; count; INSERT activation ... ON CONFLICT DO NOTHING` (or a counter column with `CHECK (active_count <= seat_limit)`). Append-only audit by grants (INSERT/SELECT only) plus an update/delete-refusing trigger and a hash chain (the 4.6-s3 chain verifier can be reused). Same engine family as the 5433 test cluster and CI `postgres:16`, so the concurrency tests (N parallel activations against a limit of k) run locally and in CI unchanged. Entra-only authentication (password auth disabled) with Managed Identity. Burstable has no zone-redundant HA (UNVERIFIED for current SKUs); single-zone with automated backups (PITR) fits Release 1.

**Cosmos DB (serverless or free tier).** Transactional batch is per logical partition key (max 100 operations), ETag concurrency; same proof shape and same cross-partition limitation as Table Storage, more cost dimensions (RU), no declarative constraints. Free tier is one account per subscription. No advantage over Table Storage here.

Pick: **PostgreSQL Flexible Server Burstable B1ms** (simplest to PROVE: the invariants are database constraints, tested with the existing PostgreSQL infrastructure). Cheaper fallback: Azure SQL serverless free offer (accept auto-pause cold start and a second SQL dialect). Table Storage is the lowest-cost viable option only if the owner accepts the single-licence partition restriction above.

## 3. Key Vault managed signing

* Key: `EC-HSM` P-256 in a Premium vault (HSM-protected, non-exportable) or `EC` in Standard (software-protected); operations `sign`, `verify`. Algorithm `ES256`: the service computes SHA-256 over `"HASM-LICENSE-v1" 0x00 payload` and calls `sign` with the 32-byte digest; Key Vault returns the 64-byte r||s. Key Vault does NOT guarantee LOW-S, so the service MUST normalise `s -> n - s` when `s > n/2` and verify the result locally with the public key before issuing (the client refuses high-S).
* Pricing is per 10,000 operations, with a higher rate for "advanced" key types (EC) and a per-key monthly charge for HSM-protected keys (all UNVERIFIED, section 6). Managed HSM is a dedicated pool billed per hour (UNVERIFIED, on the order of thousands of USD per month): not justified for Release 1.
* RBAC mode only (no access policies). API Managed Identity: a custom role with only `keys/sign/action` and `keys/read` scoped to the one key. Deployer/owner: `Key Vault Crypto Officer` only during key creation/rotation (PIM if available). Soft delete 90 days + purge protection ON (irreversible; required).
* Key id mapping: HASM `keyId` (e.g. `k2027a`) is a stable label in the HLIC1 string; the service config maps `keyId -> {vault, keyName, keyVersion}` and pins an exact version. Never use Key Vault auto-rotation: a new version is a new key that clients do not trust yet.
* Public-key distribution: trusted SPKI keys are EMBEDDED in each client release (registry of `keyId -> SPKI`, fingerprint pinned), current plus next key. Rotation: create the new version, export its public key, ship it in a client release, wait until supported versions carry it, then switch the service mapping; old keys remain trusted for existing licences until their retirement release.
* Backup/recovery: HSM keys are non-exportable; Key Vault "backup key" blobs restore only inside the same subscription and geography. Loss of the vault therefore means "cannot sign new licences", never "existing licences stop working". Break-glass (OWNER-controlled): an offline P-256 key generated on an owner-held hardware token, its public key embedded in every release as a reserve `keyId`, private key never online; used only to sign recovery licences/an emergency key-rotation release when the vault is unavailable.

## 4. Portal authentication and service identity

* Entra ID app registration for the portal (single tenant, owner's tenant), app roles `License.Admin` (issue, revoke, reset slots), `License.Auditor` (read-only, audit export), `License.Support` (look up, approve transfer/replacement per support workflow, no key or limit changes). Assignment required; group-based assignment.
* MFA: Conditional Access policy requiring MFA (and ideally phishing-resistant auth) for the portal app; Conditional Access needs Entra ID P1 (owner-reserved licence cost). Without P1, Security Defaults give MFA for all users but no per-app policy.
* Least privilege: roles checked on every server endpoint (Easy Auth is defence in depth, not the authorisation layer); destructive actions (revoke, slot reset, limit change) need a reason text and are audited.
* Managed Identity from API and portal to Key Vault (custom sign role, API only) and PostgreSQL (Entra principal, DB role with least grants). No connection-string passwords, no secrets in app settings.
* Audit: append-only `admin_audit` table (INSERT-only role, trigger refuses UPDATE/DELETE, hash chain), actor object id, role, action, target, reason, UTC time; periodic export to an immutable (WORM) blob container is a later option.

## 5. Monitoring (minimal, privacy-conscious)

Workspace-based Application Insights + Log Analytics, 30-day retention, daily ingestion cap, adaptive sampling for requests (never for audit, which lives in the DB). Logs carry only stable result codes, HTTP status, latency, a hashed licence serial and `keyId`; never activation codes, licence strings, installation fingerprints in clear, IP addresses (disable client IP collection) or names/emails (apply the 4.6 redactor). Alerts: 5xx rate, availability test on `/health`, Key Vault sign failures, DB CPU/storage. Alert rules and availability tests carry small monthly charges (UNVERIFIED).

## 6. Cost model

PRICES COULD NOT BE FETCHED: `prices.azure.com` (Retail Prices API) and `azure.microsoft.com/pricing` are outside this session's allowed network domains (read attempt 2026-12-11). Every figure below is an INDICATIVE recollection, marked UNVERIFIED; the owner or a later session with network access must replace them with list prices (cite URL, date, region, currency) before any budget decision. Assumptions: region West Europe or Sweden Central (owner-reserved), USD, pay-as-you-go, no reservations, VAT excluded.

Load model (configurable): installations N; activations/month = 10 % of N; renewals = N/12; subscription verification interval V (default daily: 30 N/month); signing operations = activations + renewals + refreshed entitlements returned by verification (worst case 30 N); portal: 1-3 admins, a few hundred requests/month.

| Scenario | Requests/month | Signing ops/month (worst) |
|---|---|---|
| 100 installs | ~3,000 | ~3,000 |
| 1,000 installs | ~30,000 | ~30,000 |
| 10,000 installs | ~300,000 | ~300,000 |

Unit prices (ALL UNVERIFIED): App Service Linux B1 ~13 USD/month, B2 ~26, P0v3 ~60; Functions Flex ~0.40 USD per million executions + GB-s with a monthly free grant; PostgreSQL Flexible B1ms ~13-15 USD/month compute + ~0.12 USD per GB-month storage + backup beyond 100 % of storage; Azure SQL serverless free offer 0 USD within its limits; Table Storage cents per GB and per 10,000 transactions; Key Vault Standard ~0.03 USD per 10,000 software-key operations, ~0.15 USD per 10,000 advanced-key (EC) operations, HSM-protected key ~1 USD per key per month; Managed HSM ~3 USD/hour per pool; Log Analytics first 5 GB/month free then ~2.3-2.8 USD per GB.

| Architecture (monthly, UNVERIFIED) | 100 | 1,000 | 10,000 |
|---|---|---|---|
| A. App Service B1 (API + portal) + PostgreSQL B1ms 32 GB + KV Premium + monitoring | ~35-45 USD | ~35-45 USD | ~45-60 USD (B2 advisable) |
| B. Functions Flex + portal on Static Web Apps Std + Table Storage + KV | ~10-20 USD | ~10-20 USD | ~15-30 USD (plus always-ready if cold start unacceptable) |
| C. App Service B1 + Azure SQL serverless free offer + KV | ~15-20 USD | ~15-20 USD | ~15-25 USD if within free limits |
| P0v3 instead of B1 (slots, autoscale) | +~45 USD | +~45 USD | +~45 USD |
| Managed HSM instead of Key Vault | +~2,300 USD | same | same (not recommended) |

Free-tier caveats: free offers are per subscription and can change; Azure SQL free offer auto-pauses (cold start) or bills when limits are exceeded by choice; Cosmos free tier is one account per subscription; Static Web Apps Free and App Service Free/Shared have no SLA. Egress is negligible at these volumes.

## 7. Availability and DR

* Customer impact of an outage: perpetual installations are unaffected (signed licence verified offline); subscriptions continue for the client grace period (owner-set value); new activations and online renewals wait; offline activation files issued by support remain a fallback. The service is therefore not on the customers' critical accounting path.
* Targets (proposal): RTO 24 h, RPO 15 min for the licence DB (PostgreSQL PITR, 7-35 day retention; geo-redundant backup storage optional at extra cost, enables restore to the paired region).
* Region: one region with geo-redundant backups for Release 1; a second region only by redeploying IaC and restoring the backup. Key Vault contents are replicated by the platform within the geography; the break-glass key covers vault loss.
* Restore drill: quarterly restore of the DB to a scratch server, run the invariant checks (no licence over its limit, no doubly redeemed code, audit chain verifies).

## 8. Recommendation and decision record

Recommended Release 1 architecture: one Linux App Service plan B1 (upgrade to B2/P0v3 when needed) hosting two web apps (activation API, admin portal with Entra Easy Auth); Azure Database for PostgreSQL Flexible Server Burstable B1ms with Entra-only auth and PITR; Key Vault Premium with one `EC-HSM` P-256 signing key, RBAC, purge protection; system-assigned Managed Identities; workspace-based Application Insights with sampling, 30-day retention and a daily cap; Terraform templates in `infra/licensing/`. Indicative 35-60 USD/month across all three scenarios (UNVERIFIED).

| ID | Proposal | Class |
|---|---|---|
| LA-1 | App Service over Functions (no cold start, same ASP.NET Core model) | ENGINEERING (D-048) |
| LA-2 | PostgreSQL Flexible over Table/Cosmos/SQL (declarative invariants, test parity) | ENGINEERING (D-048) |
| LA-3 | Invariants enforced by DB constraints + single transaction; no in-process locking | ENGINEERING (D-048) |
| LA-4 | Key Vault Premium EC-HSM P-256, LOW-S normalisation in the signer, no auto-rotation, pinned key versions | ENGINEERING (D-048), subject to the 4.2 security review |
| LA-5 | Portal as second web app in the same plan, Entra app roles Admin/Auditor/Support | ENGINEERING (D-048) |
| LA-6 | Terraform as IaC (no approved IaC exists) | ENGINEERING (D-048) |
| LA-7 | Azure subscription and tenant, region, monthly budget, Entra ID P1 for Conditional Access | OWNER-RESERVED |
| LA-8 | Domain/DNS names and TLS certificates, deployment authorization (any `terraform apply`) | OWNER-RESERVED |
| LA-9 | Break-glass key custody (hardware token, who holds it), subscription grace period value | OWNER-RESERVED |
| LA-10 | Whether a HASM-side online service exists in Release 1 at all (4.2-Q2) | OWNER-RESERVED (open) |

## 9. Infrastructure as Code

`infra/licensing/` holds a Terraform skeleton: root module (resource group, wiring, tags) and modules `keyvault` (including the signer role for the API identity), `database`, `compute`, `monitoring`, `entra`. Variables carry no secrets and no defaults for owner-reserved values; `.gitignore` excludes state and real tfvars. `terraform fmt`/`validate` were NOT run: Terraform is not installed in this environment and the provider registry was not reachable; run `terraform init -backend=false && terraform validate` before review. Runbooks (deploy, key rotation, backup/restore, monitoring) are outlined in `infra/licensing/README.md`. Everything is labelled NOT DEPLOYED, requires owner authorization.
