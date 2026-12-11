# Key Vault (RBAC mode, purge protection) with one non-exportable P-256 signing key.
variable "name_prefix" { type = string }
variable "resource_group_name" { type = string }
variable "location" { type = string }
variable "tenant_id" { type = string }
variable "sku_name" { type = string }
variable "signing_key_name" { type = string }
variable "signer_principal_id" { type = string }
variable "tags" { type = map(string) }

resource "azurerm_key_vault" "kv" {
  name                       = "kv-${var.name_prefix}-lic"
  resource_group_name        = var.resource_group_name
  location                   = var.location
  tenant_id                  = var.tenant_id
  sku_name                   = var.sku_name
  enable_rbac_authorization  = true # attribute renamed in later azurerm 4.x releases; adjust at validate time
  purge_protection_enabled   = true # irreversible by design
  soft_delete_retention_days = 90
  tags                       = var.tags
}

# The deployer needs Key Vault Crypto Officer on this vault (time-bound, PIM) to create the key.
resource "azurerm_key_vault_key" "signing" {
  name         = var.signing_key_name
  key_vault_id = azurerm_key_vault.kv.id
  key_type     = var.sku_name == "premium" ? "EC-HSM" : "EC"
  curve        = "P-256"
  key_opts     = ["sign", "verify"]
  # No rotation_policy: a new version is a new HASM keyId that clients must trust first (manual runbook).
  lifecycle {
    prevent_destroy = true
    ignore_changes  = [tags]
  }
}

# Least privilege for the API identity: sign with, and read the public part of, this one key.
resource "azurerm_role_definition" "signer" {
  name        = "HASM License Signer (${var.name_prefix})"
  scope       = azurerm_key_vault.kv.id
  description = "Sign with the licence signing key and read its public key; nothing else."
  permissions {
    data_actions = [
      "Microsoft.KeyVault/vaults/keys/read",
      "Microsoft.KeyVault/vaults/keys/sign/action",
    ]
  }
  assignable_scopes = [azurerm_key_vault.kv.id]
}

resource "azurerm_role_assignment" "api_signer" {
  scope              = "${azurerm_key_vault.kv.id}/keys/${azurerm_key_vault_key.signing.name}"
  role_definition_id = azurerm_role_definition.signer.role_definition_resource_id
  principal_id       = var.signer_principal_id
}

output "vault_uri" { value = azurerm_key_vault.kv.vault_uri }
output "signing_key_versionless_id" { value = azurerm_key_vault_key.signing.versionless_id }
