# PostgreSQL Flexible Server, Burstable, Entra-only authentication, PITR backups.
variable "name_prefix" { type = string }
variable "resource_group_name" { type = string }
variable "location" { type = string }
variable "tenant_id" { type = string }
variable "sku_name" { type = string }
variable "storage_mb" { type = number }
variable "backup_retention_days" { type = number }
variable "geo_redundant_backup" { type = bool }
variable "admin_group_object_id" { type = string }
variable "admin_group_name" { type = string }
variable "tags" { type = map(string) }

resource "azurerm_postgresql_flexible_server" "db" {
  name                          = "psql-${var.name_prefix}-lic"
  resource_group_name           = var.resource_group_name
  location                      = var.location
  version                       = "16"
  sku_name                      = var.sku_name
  storage_mb                    = var.storage_mb
  backup_retention_days         = var.backup_retention_days
  geo_redundant_backup_enabled  = var.geo_redundant_backup
  public_network_access_enabled = true # restricted by firewall rules below; VNet integration is a later hardening option
  authentication {
    active_directory_auth_enabled = true
    password_auth_enabled         = false # no database password exists anywhere
    tenant_id                     = var.tenant_id
  }
  tags = var.tags
  lifecycle {
    prevent_destroy = true
    ignore_changes  = [zone]
  }
}

resource "azurerm_postgresql_flexible_server_active_directory_administrator" "admins" {
  server_name         = azurerm_postgresql_flexible_server.db.name
  resource_group_name = var.resource_group_name
  tenant_id           = var.tenant_id
  object_id           = var.admin_group_object_id
  principal_name      = var.admin_group_name
  principal_type      = "Group"
}

resource "azurerm_postgresql_flexible_server_configuration" "tls" {
  name      = "require_secure_transport"
  server_id = azurerm_postgresql_flexible_server.db.id
  value     = "on"
}

# Allows Azure-hosted sources; safe only because password auth is disabled and only
# granted Entra principals can log in. Replace with VNet integration when hardening.
resource "azurerm_postgresql_flexible_server_firewall_rule" "azure_services" {
  name             = "allow-azure-services"
  server_id        = azurerm_postgresql_flexible_server.db.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_postgresql_flexible_server_database" "licensing" {
  name      = "licensing"
  server_id = azurerm_postgresql_flexible_server.db.id
  charset   = "UTF8"
  collation = "en_US.utf8"
  lifecycle { prevent_destroy = true }
}

output "fqdn" { value = azurerm_postgresql_flexible_server.db.fqdn }
