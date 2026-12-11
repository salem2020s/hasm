# HASM licensing service infrastructure (Terraform skeleton)

**NOT DEPLOYED. Requires owner authorization.** No Azure resource exists. Do not run `terraform plan` or `terraform apply` against any subscription until the owner has approved the subscription, tenant, region, budget, DNS names and deployment (see `docs/LICENSING-AZURE-OPTIONS.md`, LA-7 to LA-10). Design rationale, cost model and decision proposals live in that document.

Scope: central License Management and Activation Service (public API) and License Administration Portal. Licensing data only; never customer accounting data.

## Layout

| Path | Contents |
|---|---|
| `versions.tf` | Terraform and provider pins (azurerm 4.x, azuread 3.x, random) |
| `variables.tf` | Inputs; no secrets; owner-reserved inputs have no default |
| `main.tf` | Resource group and module wiring |
| `modules/keyvault` | Key Vault (RBAC, purge protection), EC P-256 signing key, least-privilege signer role for the API identity |
| `modules/database` | PostgreSQL Flexible Server (Burstable), Entra-only auth, TLS required, PITR backups |
| `modules/compute` | Linux App Service plan, API web app, portal web app (Easy Auth), system-assigned identities |
| `modules/monitoring` | Log Analytics (30 days, daily cap), Application Insights (sampling, IP masking), 5xx alert |
| `modules/entra` | Portal app registration with app roles License.Admin / License.Auditor / License.Support |

Validation status: `terraform fmt` / `terraform validate` have NOT been run (Terraform is not installed in the authoring environment). First step for a reviewer: `terraform init -backend=false && terraform fmt -check -recursive && terraform validate` (needs no Azure credentials). Attribute names marked in comments may need adjustment to the pinned provider version.

## Runbook outlines

### Deploy (owner-authorized only)
1. Owner creates or chooses the subscription and tenant; sets a budget alert in Cost Management.
2. Configure a remote state backend (storage account with versioning, Entra auth) via `-backend-config`; never commit it.
3. Copy `terraform.tfvars.example` to `terraform.tfvars` (git-ignored) and fill the owner-reserved values.
4. Deployer obtains `Key Vault Crypto Officer` time-bound (PIM) for key creation; `terraform plan`, review, `terraform apply`.
5. As the DB Entra admin group: create the API and portal Managed Identity roles (`pgaadauth_create_principal`), grant least privileges (audit table INSERT/SELECT only), run the licensing schema migrations.
6. Owner creates the Conditional Access policy requiring MFA for the portal app (Entra ID P1) and assigns users/groups to app roles.
7. Bind custom domains and managed certificates (owner DNS). Verify `/health`, an end-to-end activation against a test licence, and the concurrency test (N parallel activations, limit k, exactly k succeed).

### Signing key rotation
1. Create a new key version (Crypto Officer, PIM). Export only its public key (SPKI DER), record its SHA-256 fingerprint.
2. Assign a new HASM `keyId`; add it to the client trusted-key registry in a client release.
3. When supported client versions carry the key, set `Licensing__Signing__KeyVersion` and the `keyId` mapping on the API; issue a test licence and verify it with the client verifier.
4. Keep the previous key enabled for verification history; retire it only in a later client release. Never enable Key Vault auto-rotation.

### Break-glass
Owner-held offline P-256 key on a hardware token; public key embedded as a reserve `keyId` in every client release. Used only when the vault is unusable, to sign recovery licences or the emergency rotation release. Custody and procedure are owner-reserved.

### Backup and restore
PostgreSQL PITR (35 days, optional geo-redundant backup). Quarterly drill: restore to a scratch server, run invariant checks (no licence above its limit, no code redeemed twice, audit hash chain verifies), delete the scratch server. Key Vault: soft delete 90 days and purge protection; a deleted vault or key is recovered, not recreated.

### Monitoring
Alerts: failed requests, availability of `/health`, Key Vault sign failures, DB CPU and storage. Logs carry stable result codes, hashed licence serials and `keyId` only; never codes, licence strings, IP addresses or personal data. Review ingestion against the daily cap monthly.
